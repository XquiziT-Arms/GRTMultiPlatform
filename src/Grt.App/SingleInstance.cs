// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Grt.App;

/// <summary>One running app per session folder: a second start hands its files to the first one (which opens them
/// on top and comes to the front) and ends, so two processes never write the same session.json over each other.
/// A mutex says whether another instance runs; a pipe that only the same user can reach carries the file paths.
/// When the first one can't be reached (still starting, hung), the second one starts as before.</summary>
public sealed class SingleInstance : IDisposable
{
    const int MaxLines = 1000;
    readonly string _name;
    readonly Mutex _mutex;
    readonly Thread _owner = Thread.CurrentThread;
    CancellationTokenSource? _stop;

    /// <summary>The app's own instance, made in Program.Main; null when this start doesn't take part (options given).</summary>
    public static SingleInstance? Current { get; set; }

    /// <summary>True when no other instance holds the name: this one is the first.</summary>
    public bool First { get; }

    public SingleInstance(string name)
    {
        _name = name;
        // Linux/macOS: an unprefixed name is per Unix session (a dock launch and a double-click can be two), Global\
        // is every session; the name is per user already (it hashes the user's own session folder)
        _mutex = new Mutex(false, OperatingSystem.IsWindows() ? name : "Global\\" + name);
        try { First = _mutex.WaitOne(0); }
        catch (AbandonedMutexException) { First = true; }   // the first one was killed: this one takes over
    }

    /// <summary>The name for a session folder: the same folder (any spelling of its case) gives the same name.</summary>
    public static string NameFor(string sessionFolder) => "GMP-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(sessionFolder)).ToUpperInvariant())))[..16];

    /// <summary>The session folder Compose will use (the portable folder when there is one), without turning portable
    /// mode on yet. Portable mode chosen at the very first start is not seen here: until that first copy closes, a
    /// second start may run beside it.</summary>
    public static string SessionFolder(string baseDir) =>
        Grt.Core.UserDb.PortableFolderIn(AppArgs.DataDir(baseDir)) ?? Grt.Core.UserDb.DefaultFolder();

    /// <summary>Program.Main: null when the start has options (another DB, plugins or user folder is a setup of its
    /// own), else this start's instance.</summary>
    public static SingleInstance? ForArgs(string[] args, string baseDir)
    {
        if (args.Any(a => a is "--db" or "--plugins" or "--userdb")) return null;
        try { return new SingleInstance(NameFor(SessionFolder(baseDir))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException or ArgumentException)
        {
            return null;   // no guard is no reason not to start
        }
    }

    /// <summary>Second start: gives the files (made absolute) to the first instance; false when it can't be reached.</summary>
    public bool TrySend(IEnumerable<string> files, int timeoutMs = 3000)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", _name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(timeoutMs);
            if (OperatingSystem.IsWindows()) AllowSetForegroundWindow(-1);   // the first one may come to the front
            using var w = new StreamWriter(pipe, new UTF8Encoding(false));
            foreach (var f in files) w.WriteLine(Path.GetFullPath(f));
            w.Flush();
            return true;
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>First instance: each later start's files (none = "come to the front") go to <paramref name="received"/>,
    /// on a background thread. A pipe that can't be made only means no hand-over.</summary>
    public void Listen(Action<IReadOnlyList<string>> received)
    {
        if (!First || _stop != null) return;
        _stop = new CancellationTokenSource();
        var stop = _stop.Token;
        _ = Task.Run(async () =>
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = NewServer();
                while (!stop.IsCancellationRequested)
                {
                    await server.WaitForConnectionAsync(stop);
                    var got = server;
                    server = NewServer();   // the next start can connect while this one is read
                    _ = Task.Run(() => ReadAsync(got, received, stop));
                }
            }
            catch (Exception e) when (e is OperationCanceledException or IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
            }
            finally { server?.Dispose(); }
        });
    }

    NamedPipeServerStream NewServer() => new(_name, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    static async Task ReadAsync(NamedPipeServerStream pipe, Action<IReadOnlyList<string>> received, CancellationToken stop)
    {
        using (pipe)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var files = new List<string>();
            try
            {
                using var r = new StreamReader(pipe, Encoding.UTF8);
                while (files.Count < MaxLines && await r.ReadLineAsync(timeout.Token) is { } line)
                    if (Path.IsPathFullyQualified(line)) files.Add(line);
            }
            catch (Exception e) when (e is OperationCanceledException or IOException)
            {
                if (stop.IsCancellationRequested) return;
            }
            received(files);
        }
    }

    public void Dispose()
    {
        _stop?.Cancel();
        if (First && Thread.CurrentThread == _owner)
            try { _mutex.ReleaseMutex(); }
            catch (ApplicationException) { }
        _mutex.Dispose();
    }

    [DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int processId);
}
