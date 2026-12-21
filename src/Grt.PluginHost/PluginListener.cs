// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Net;
using System.Net.Sockets;

namespace Grt.PluginHost;

/// <summary>Where a plugin connects: a loopback TCP port (<c>--ipcport</c>) or a Unix socket file
/// (<c>--ipcfile</c>), as GRT's plugin API documents.</summary>
public sealed class PluginListener : IDisposable
{
    readonly Socket _socket;
    readonly string? _file;
    readonly string? _dir;

    PluginListener(Socket socket, string arguments, int port, string? file, string? dir = null)
    {
        _socket = socket;
        Arguments = arguments;
        Port = port;
        _file = file;
        _dir = dir;
    }

    /// <summary>The launch arguments that tell the plugin where to connect.</summary>
    public string Arguments { get; }

    /// <summary>The TCP port; 0 for a Unix socket.</summary>
    public int Port { get; }

    public static PluginListener Tcp(int port = 0)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            // Windows lets another process bind the same port with SO_REUSEADDR unless the port is exclusive
            // (review3 M6); other systems refuse that already.
            if (OperatingSystem.IsWindows()) s.ExclusiveAddressUse = true;
            s.Bind(new IPEndPoint(IPAddress.Loopback, port));
            s.Listen();
        }
        catch
        {
            s.Dispose();
            throw;
        }
        int bound = ((IPEndPoint)s.LocalEndPoint!).Port;
        return new PluginListener(s, $"--ipcport {bound}", bound, null);
    }

    public static PluginListener Unix(string path) => Unix(path, null);

    static PluginListener Unix(string path, string? ownedDir)
    {
        File.Delete(path);   // a stale file from a crashed run blocks Bind
        var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            s.Bind(new UnixDomainSocketEndPoint(path));
            // only this user may connect: the file is owner read/write (it is created with the umask's mode)
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            s.Listen();
        }
        catch
        {
            s.Dispose();
            throw;
        }
        return new PluginListener(s, $"--ipcfile \"{path}\"", 0, path, ownedDir);
    }

    /// <summary>Unix socket on Linux (GRT's documented Linux transport), TCP elsewhere.</summary>
    public static PluginListener DefaultTransport() => OperatingSystem.IsLinux() ? PrivateUnix() : Tcp();

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    internal static PluginListener PrivateUnix()
    {
        // The socket goes in a new directory only this user may enter (0700, with an unguessable name), so it
        // is never reachable by others, not even in the moment between Bind and the socket's own mode being set.
        string dir = Path.Combine(Path.GetTempPath(), "grt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try { return Unix(Path.Combine(dir, "plugin.sock"), dir); }
        catch
        {
            try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>Tests: runs before each accept, to throw a transient accept error.</summary>
    internal Action? BeforeAccept { get; set; }

    public async Task<Stream> Accept(CancellationToken ct)
    {
        BeforeAccept?.Invoke();
        return new NetworkStream(await _socket.AcceptAsync(ct), ownsSocket: true);
    }

    public void Dispose()
    {
        _socket.Dispose();
        if (_file == null) return;
        try
        {
            File.Delete(_file);
            if (_dir != null) Directory.Delete(_dir);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
