// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Grt.App;

/// <summary>One running app per session folder: a second start hands its files to the first one (which opens them
/// on top and comes to the front) and ends, so two processes never write the same session.json over each other.
/// A mutex says whether another instance runs; a pipe that only the same user can reach carries the file paths.
/// The first one answers whether it took them (it has a window and isn't quitting); without that answer (still
/// starting, hung, quitting, or another build of GMP) the second one starts as before (a new version clicked
/// while an older one was open handed itself to the old one and ended, so "nothing happened").</summary>
public sealed class SingleInstance : IDisposable
{
    const int MaxLines = 1000;
    const string Taken = "ok";
    readonly string _pipe;
    readonly Mutex _mutex;
    readonly Thread _owner = Thread.CurrentThread;
    CancellationTokenSource? _stop;

    /// <summary>The app's own instance, made in Program.Main; null when this start doesn't take part (options given).</summary>
    public static SingleInstance? Current { get; set; }

    /// <summary>True when no other instance holds the name: this one is the first.</summary>
    public bool First { get; }

    /// <param name="name">One per session folder (<see cref="NameFor"/>): the guard.</param>
    /// <param name="build">This build (<see cref="BuildInfo.Text"/>): starts only hand over to the same build, so a new
    /// version is never handed to an older one still open. Null: the bare name (tests).</param>
    public SingleInstance(string name, string? build = null)
    {
        _pipe = PipeName(name, build);
        // Linux/macOS: an unprefixed name is per Unix session (a dock launch and a double-click can be two), Global\
        // is every session; the name is per user already (it hashes the user's own session folder)
        _mutex = new Mutex(false, OperatingSystem.IsWindows() ? name : "Global\\" + name);
        try { First = _mutex.WaitOne(0); }
        catch (AbandonedMutexException) { First = true; }   // the first one was killed: this one takes over
    }

    /// <summary>The name for a session folder: the same folder (any spelling of its case) gives the same name.</summary>
    public static string NameFor(string sessionFolder) => "GMP-" + Hash(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(sessionFolder)).ToUpperInvariant())[..16];

    /// <summary>The hand-over pipe: the guard's name plus the build, short enough for a Unix socket path.</summary>
    public static string PipeName(string name, string? build) => build == null ? name : name + "-" + Hash(build)[..8];

    static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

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
        try { return new SingleInstance(NameFor(SessionFolder(baseDir)), BuildInfo.Text); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException or ArgumentException)
        {
            return null;   // no guard is no reason not to start
        }
    }

    /// <summary>Second start: gives the files (made absolute) to the first instance; true only when it answered that it
    /// took them (within <paramref name="answerMs"/>), else this start goes on.</summary>
    public bool TrySend(IEnumerable<string> files, int timeoutMs = 3000, int answerMs = 10000)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            pipe.Connect(timeoutMs);
            if (OperatingSystem.IsWindows()) AllowSetForegroundWindow(-1);   // the first one may come to the front
            using var w = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true);
            foreach (var f in files) w.WriteLine(Path.GetFullPath(f));
            w.WriteLine();   // the end of the list
            w.Flush();
            using var answer = new CancellationTokenSource(answerMs);
            using var r = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
            return r.ReadLineAsync(answer.Token).AsTask().GetAwaiter().GetResult() == Taken;
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException or ArgumentException or OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>First instance: each later start's files (none = "come to the front") go to <paramref name="received"/>,
    /// on a background thread; its answer (true = taken, it will open them) goes back to that start. A pipe that can't be
    /// made only means no hand-over.</summary>
    public void Listen(Func<IReadOnlyList<string>, Task<bool>> received)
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

    NamedPipeServerStream NewServer() => new(_pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    static async Task ReadAsync(NamedPipeServerStream pipe, Func<IReadOnlyList<string>, Task<bool>> received, CancellationToken stop)
    {
        using (pipe)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var files = new List<string>();
            try
            {
                using var r = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                while (files.Count < MaxLines && await r.ReadLineAsync(timeout.Token) is { Length: > 0 } line)
                    if (Path.IsPathFullyQualified(line)) files.Add(line);
            }
            catch (Exception e) when (e is OperationCanceledException or IOException)
            {
                if (stop.IsCancellationRequested) return;
            }
            bool taken;
            try { taken = await received(files); }
            catch (Exception) { taken = false; }   // the start goes on by itself
            try
            {
                using var w = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true);
                await w.WriteLineAsync(taken ? Taken : "no");
                await w.FlushAsync(CancellationToken.None);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { }   // that start gave up already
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
