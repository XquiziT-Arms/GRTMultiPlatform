// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Xml;
using Grt.Core;

namespace Grt.PluginHost;

public sealed class PluginHostOptions
{
    /// <summary>Runs a workspace mutation (Load_File) on the owner's UI thread; inline by default.</summary>
    public Func<Action, Task> Invoke { get; init; } = a => { a(); return Task.CompletedTask; };

    /// <summary>Starts a plugin process. Tests replace it and connect as the plugin themselves.</summary>
    public Func<ProcessStartInfo, Process?> Start { get; init; } = Process.Start;

    /// <summary>Makes each plugin's listener.</summary>
    public Func<PluginListener> Transport { get; init; } = PluginListener.DefaultTransport;

    /// <summary>The "windowhandle" every event and Get_WindowSize carry. GRT sends its main window's handle;
    /// plugins only echo it back, so any stable number works. Defaults to this process's id.</summary>
    public long WindowHandle { get; init; } = Environment.ProcessId;

    /// <summary>The main window's bounds for Get_WindowSize; all zero when there is no window.</summary>
    public Func<(int Left, int Top, int Width, int Height)>? WindowBounds { get; init; }
    public string LanguageCode { get; init; } = "en";

    /// <summary>GRT's fixed tool port: commands only, no events. Null turns it off.</summary>
    public int? ToolPort { get; init; } = 32035;
}

/// <summary>Runs GRT plugins against a Workspace. It handles discovery, launch, one listener per plugin
/// plus the tool port, event fan-out filtered by each manifest, and shutdown. Problems are reported
/// through Error and are never thrown.</summary>
public sealed class PluginHost : IDisposable
{
    sealed class Plugin
    {
        public required PluginManifest Manifest;
        public required PluginListener Listener;
        public readonly List<PluginConnection> Connections = new();
        public readonly List<byte[]> Pending = new();   // actions waiting for the plugin to connect
        public Process? Process;                          // the latest launch
        public readonly List<Process> Launched = new();   // every launch, so Dispose kills them all
        public bool Starting;
        public bool ConnectedSinceLaunch;                 // the latest launch has connected at least once
        public bool Reported;
    }

    static readonly HashSet<string> WindowEvents = new(StringComparer.Ordinal)
    {
        "WindowActivate", "WindowDeactivate", "WindowMinimize", "WindowMaximize",
        "WindowRestore", "WindowResized", "WindowMoved", "WindowClosed",
    };

    static readonly TimeSpan FlushDeadline = TimeSpan.FromMilliseconds(500);

    /// <summary>Concurrent connections per listener. A plugin uses one; the tool port is shared
    /// by plugins started on their own.</summary>
    public const int MaxConnections = 8;

    readonly Workspace _ws;
    readonly ColorPresets _colors;
    readonly PluginHostOptions _o;
    readonly CancellationTokenSource _cts = new();
    readonly CancellationToken _ct;   // read after Dispose, when _cts.Token would throw
    readonly object _gate = new();
    readonly List<Plugin> _plugins = new();
    PluginListener? _tool;
    bool _disposed;

    public PluginHost(Workspace ws, ColorPresets colors, PluginHostOptions? options = null)
    {
        _ws = ws;
        _colors = colors;
        _o = options ?? new PluginHostOptions();
        _ct = _cts.Token;
        _ws.Switched += OnSwitched;
        _ws.DataChanged += OnDataChanged;
        _ws.UnitChanged += OnUnitChanged;
        _ws.Computed += OnComputed;
        _ws.Closed += OnClosed;
        _colors.Changed += OnColorChanged;
    }

    /// <summary>A problem worth showing the user (bad manifest, failed launch, busy tool port).</summary>
    public event Action<string>? Error;

    /// <summary>A plugin (by id) connected.</summary>
    public event Action<string>? Connected;

    /// <summary>A plugin's connection (by id) closed.</summary>
    public event Action<string>? Disconnected;

    public IReadOnlyList<PluginManifest> Plugins { get { lock (_gate) return _plugins.Select(p => p.Manifest).ToList(); } }

    public int? ToolPort => _tool?.Port;

    /// <summary>Tests: launched processes of a plugin that have not exited.</summary>
    internal int LaunchedCount(string id)
    {
        lock (_gate) return _plugins.FirstOrDefault(p => p.Manifest.Id == id)?.Launched.Count ?? 0;
    }

    string Handle => _o.WindowHandle.ToString(CultureInfo.InvariantCulture);

    static string S(int v) => v.ToString(CultureInfo.InvariantCulture);

    /// <summary>Plugin folders older zips shipped that GMP no longer offers (check_zip.py RETIRED_PLUGINS keeps them
    /// out of the zips). Unzipping a new version over an old folder leaves them behind, so they are skipped quietly
    /// (FREESHOTER's Reloading Toolkit, no longer shipped). The ShotMarker Import plugin
    /// is retired too: GMP imports ShotMarker exports itself.</summary>
    public static readonly IReadOnlySet<string> RetiredFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ReloadingToolkit", "ShotMarker" };

    /// <summary>Opens the tool port, reads every <c>&lt;folder&gt;/com.grt.plugin.xml</c> in pluginsDir
    /// and starts the continuous plugins.</summary>
    public void Start(string pluginsDir)
    {
        if (_o.ToolPort is int port)
        {
            try
            {
                _tool = PluginListener.Tcp(port);
                _ = AcceptLoop(_tool, null);
            }
            catch (SocketException)
            {
                Error?.Invoke($"Port {port} is in use, probably by Gordon's Reloading Tool. Plugins started on their own "
                    + "(not from the toolbar) will reach Gordon's Reloading Tool instead of GRTMultiPlatform. "
                    + "Close Gordon's Reloading Tool and restart GRTMultiPlatform to use them.");
            }
        }
        string[] dirs;
        try
        {
            if (File.Exists(pluginsDir)) throw new IOException("not a folder");
            if (!Directory.Exists(pluginsDir)) return;
            dirs = Directory.GetDirectories(pluginsDir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error?.Invoke($"{pluginsDir}: {e.Message}");
            return;
        }

        foreach (var dir in dirs.Order(StringComparer.Ordinal))
        {
            if (RetiredFolders.Contains(Path.GetFileName(dir))) continue;   // left by an older zip unpacked over this one
            var path = Path.Combine(dir, "com.grt.plugin.xml");
            if (!File.Exists(path)) continue;
            PluginManifest m;
            try { m = PluginManifest.Load(path); }
            catch (FormatException e) { Error?.Invoke(e.Message); continue; }   // the message names the path
            catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException)
            {
                Error?.Invoke($"{path}: {e.Message}");
                continue;
            }
            if (!m.Enabled) continue;
            if (m.Executable() == null) continue;   // no program for this system: skipped quietly
            string? first;
            lock (_gate) first = _plugins.FirstOrDefault(q => q.Manifest.Id == m.Id)?.Manifest.Path;
            if (first != null)
            {
                // Two folders with one id (SeatingDepth and SeatingDepth-old) would show twice and both launch the first.
                Error?.Invoke($"{m.Path}: skipped, plugin id {m.Id} is already used by {first}");
                continue;
            }
            PluginListener listener;
            try { listener = _o.Transport(); }
            catch (Exception e) when (e is SocketException or IOException)
            {
                Error?.Invoke($"{m.Path}: {e.Message}");
                continue;
            }
            var p = new Plugin { Manifest = m, Listener = listener };
            lock (_gate) _plugins.Add(p);
            _ = AcceptLoop(listener, p);
            if (!m.OnDemand) Launch(p);
        }
    }

    async Task AcceptLoop(PluginListener listener, Plugin? plugin)
    {
        var who = plugin?.Manifest.Id ?? "tool port";
        int open = 0;
        // Each kind of connection problem shows one dialog per listener (review3 M5): a plugin that leaks
        // connections or reconnects in a loop would otherwise raise one per attempt.
        int refusedReported = 0, closedReported = 0, acceptReported = 0;
        while (true)
        {
            Stream stream;
            try { stream = await listener.Accept(_ct); }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
            catch (SocketException) when (_ct.IsCancellationRequested) { return; }
            catch (SocketException e)
            {
                // transient (a client that reset before accept, out of file handles): keep listening (review4 M1)
                if (Interlocked.Exchange(ref acceptReported, 1) == 0)
                    Notify(Error, $"{who}: could not accept a connection: {e.Message}");
                try { await Task.Delay(100, _ct); }
                catch (OperationCanceledException) { return; }
                continue;
            }
            catch (Exception e)
            {
                Notify(Error, $"{who}: no longer accepting connections: {e.Message}");
                return;
            }
            bool counted = false;
            try
            {
                if (Interlocked.Increment(ref open) > MaxConnections)
                {
                    Interlocked.Decrement(ref open);
                    stream.Dispose();
                    if (Interlocked.Exchange(ref refusedReported, 1) == 0)
                        Notify(Error, $"{who}: connection refused, already {MaxConnections} open");
                    continue;
                }
                var c = new PluginConnection(stream, new CommandHandler(_ws, _colors, _o.Invoke, _o.WindowHandle, _o.WindowBounds),
                    message =>
                    {
                        if (Interlocked.Exchange(ref closedReported, 1) == 0) Notify(Error, $"{who}: {message}");
                    });
                c.Closed += _ => Interlocked.Decrement(ref open);
                counted = true;
                if (plugin != null) Attach(plugin, c);   // the tool port (plugin == null) gets no events
                _ = c.Run(_ct);
            }
            catch (Exception e)   // one bad connection must not end the loop
            {
                if (!counted) Interlocked.Decrement(ref open);
                try { stream.Dispose(); } catch (Exception) { }   // the connection already failed; its error is the one reported
                Notify(Error, $"{who}: connection failed: {e.Message}");
            }
        }
    }

    void Attach(Plugin p, PluginConnection c)
    {
        lock (_gate)   // Attached and queued actions go before any event Broadcast sends
        {
            // Registered and listed before the first Send (review3 M4): a full queue closes the connection from the
            // thread pool, and that close must find the handler; it waits for this lock, so it runs after the Add.
            c.Closed += _ =>
            {
                lock (_gate) p.Connections.Remove(c);
                Notify(Disconnected, p.Manifest.Id);
            };
            p.Connections.Add(c);
            if (p.Manifest.Wants("Attached"))
                c.Send(Wire.Event("Attached", new JsonObject
                {
                    ["windowhandle"] = Handle, ["LanguageCode"] = _o.LanguageCode, ["ColorPresetId"] = S(_colors.CurrentId),
                }));
            foreach (var m in p.Pending) c.Send(m);
            p.Pending.Clear();
            p.Starting = false;
            p.ConnectedSinceLaunch = true;
            p.Reported = false;   // a later launch failure is reported again
        }
        Notify(Connected, p.Manifest.Id);
    }

    void Launch(Plugin p)
    {
        var m = p.Manifest;
        var exe = m.Executable();
        if (exe == null)
        {
            ReportOnce(p, $"{m.Path}: the plugin's executable for this system is missing");
            return;
        }
        if (!m.IsInFolder(exe))
            System.Diagnostics.Trace.TraceWarning($"{m.Path}: launches {exe}, outside the plugin's folder");
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = m.Dir,
            UseShellExecute = false,
            Arguments = m.LaunchArgs.Length == 0
                ? p.Listener.Arguments
                : m.LaunchArgs.Replace("{PLUGIN_COMMANDLINE}", p.Listener.Arguments, StringComparison.Ordinal),
        };
        lock (_gate)   // before Start: the plugin may connect (Attach) before Start returns
        {
            p.Starting = true;
            p.ConnectedSinceLaunch = false;
        }
        try
        {
            var proc = _o.Start(psi);
            if (proc != null)
            {
                lock (_gate)
                {
                    p.Process = proc;
                    p.Launched.Add(proc);
                }
                TrackExit(p, proc);
            }
            else lock (_gate) p.Process = null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or PlatformNotSupportedException)
        {
            lock (_gate) p.Starting = false;
            ReportOnce(p, $"{m.Path}: launch failed: {e.Message}");
            return;
        }
        _ = Watch(p);
    }

    /// <summary>An exited process leaves Launched. Without a start timeout, the exit is also the only sign
    /// the launch failed, so the plugin is no longer starting and a later Invoke may launch it again. With a
    /// timeout the exit is not enough: a starter (GRTrace's) exits at once and the app it launched connects later.</summary>
    void TrackExit(Plugin p, Process proc)
    {
        bool timesOut = TimesOut(p.Manifest.StartTimeout);
        void Reset()
        {
            lock (_gate)
            {
                p.Launched.Remove(proc);
                if (!timesOut && ReferenceEquals(p.Process, proc)) p.Starting = false;
            }
            proc.Dispose();   // its handle and exit wait (review3 M2); Alive treats a disposed process as exited
        }
        try
        {
            proc.EnableRaisingEvents = true;
            proc.Exited += (_, _) => Reset();
            if (proc.HasExited) Reset();
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or NotSupportedException) { Reset(); }
    }

    static bool Alive(Process? proc)
    {
        if (proc == null) return false;
        try { return !proc.HasExited; }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or NotSupportedException) { return false; }
    }

    async Task Watch(Plugin p)
    {
        var timeout = p.Manifest.StartTimeout;
        if (!TimesOut(timeout)) return;
        try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, timeout)), _ct); }
        catch (OperationCanceledException) { return; }
        bool late;
        lock (_gate)
        {
            late = p.Starting && p.Connections.Count == 0;
            if (late) p.Starting = false;   // a later Invoke may launch again
        }
        if (late)
            ReportOnce(p, $"{p.Manifest.Path}: the plugin did not connect within "
                + $"{p.Manifest.StartTimeout.ToString(CultureInfo.InvariantCulture)} s");
    }

    /// <summary>Task.Delay's longest wait (uint.MaxValue - 1 ms, ~49.7 days); a longer timeout means "never" (review3 M1).</summary>
    const double MaxTimeoutSeconds = (uint.MaxValue - 1) / 1000.0;

    static bool TimesOut(double seconds) => double.IsFinite(seconds) && seconds <= MaxTimeoutSeconds;

    /// <summary>Subscriber exceptions must not reach the connection or accept loop.</summary>
    static void Notify(Action<string>? handler, string arg)
    {
        try { handler?.Invoke(arg); }
        catch (Exception) { /* a faulty subscriber is its own problem */ }
    }

    void ReportOnce(Plugin p, string message)
    {
        lock (_gate)
        {
            if (p.Reported) return;
            p.Reported = true;
        }
        Error?.Invoke(message);
    }

    /// <summary>Fires a menu or toolbar item by FullId and starts an on-demand plugin first; the action
    /// waits until the plugin connects. Returns false when no plugin owns the id.</summary>
    public bool Invoke(string fullId)
    {
        Plugin? owner = null;
        PluginItem? item = null;
        lock (_gate)
        {
            if (_disposed) return false;
            foreach (var p in _plugins)
                if (p.Manifest.Item(fullId) is { } i) { owner = p; item = i; break; }
        }
        if (owner == null || item == null) return false;

        var v = new JsonObject { ["windowhandle"] = Handle, ["id"] = item.FullId, ["label"] = item.Label };
        if (!item.Toolbar) v["checked"] = Wire.Bool(item.Checked);
        var msg = Wire.Event(item.Toolbar ? "ToolbarAction" : "MenuAction", v);
        bool launch;
        lock (_gate)
        {
            if (owner.Connections.Count > 0)
            {
                foreach (var c in owner.Connections) c.Send(msg);
                return true;
            }
            owner.Pending.Add(msg);
            // A launched process that has not connected yet and has not exited is never launched again,
            // even after its start timeout; it gets the queued actions when it connects. One that connected
            // and then dropped its connection is launched again.
            launch = !owner.Starting && !(Alive(owner.Process) && !owner.ConnectedSinceLaunch);
            if (launch) owner.Starting = true;
        }
        if (launch) Launch(owner);
        return true;
    }

    /// <summary>Sends a Window* event. Bounds are added when given (Maximize, Restore, Resized, Moved);
    /// WindowActivate also carries the top tab.</summary>
    public void RaiseWindowEvent(string name, (int Left, int Top, int Width, int Height)? bounds = null)
    {
        if (!WindowEvents.Contains(name)) throw new ArgumentException($"not a window event: {name}", nameof(name));
        var v = new JsonObject { ["windowhandle"] = Handle };
        if (name == "WindowActivate" && _ws.OnTop is { } top) v["tabhandle"] = S(top.Handle);
        if (bounds is { } b)
        {
            v["left"] = S(b.Left);
            v["top"] = S(b.Top);
            v["width"] = S(b.Width);
            v["height"] = S(b.Height);
        }
        Broadcast(name, v);
    }

    /// <summary>R10: the undocumented FileSave event GRTrace registers.</summary>
    public void FileSaved(LoadDocument doc)
    {
        var v = TabValues(doc);
        v["file"] = (string?)CommandHandler.Tab(_ws, doc)["file"];
        Broadcast("FileSave", v);
    }

    JsonObject TabValues(LoadDocument d) => new() { ["windowhandle"] = Handle, ["tabhandle"] = S(d.Handle) };

    void OnSwitched(LoadDocument d) => Broadcast("TabSwitch", TabValues(d));
    void OnComputed(LoadDocument d) => Broadcast("TabComputed", TabValues(d));
    void OnClosed(LoadDocument d) => Broadcast("TabClosed", TabValues(d));

    void OnDataChanged(LoadDocument d, string varname)
    {
        var v = TabValues(d);
        v["varname"] = varname;
        Broadcast("TabDataChange", v);
    }

    void OnUnitChanged(LoadDocument d)
    {
        var v = TabValues(d);
        v["varname"] = "";
        Broadcast("TabUnitChange", v);
    }

    void OnColorChanged(ColorPreset p) => Broadcast("ColorPresetChange", new JsonObject { ["ColorPresetId"] = S(p.Id) });

    void Broadcast(string name, JsonObject values)
    {
        var msg = Wire.Event(name, values);
        lock (_gate)
            foreach (var p in _plugins)
                if (p.Manifest.Wants(name))
                    foreach (var c in p.Connections) c.Send(msg);
    }

    /// <summary>Closes every connection and listener and terminates the plugin processes.</summary>
    public void Dispose()
    {
        List<Plugin> plugins;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            plugins = _plugins.ToList();
        }
        _ws.Switched -= OnSwitched;
        _ws.DataChanged -= OnDataChanged;
        _ws.UnitChanged -= OnUnitChanged;
        _ws.Computed -= OnComputed;
        _ws.Closed -= OnClosed;
        _colors.Changed -= OnColorChanged;

        var drains = new List<Task>();
        lock (_gate)
            foreach (var p in plugins)
                foreach (var c in p.Connections) drains.Add(c.Drain());
        try { Task.WaitAll(drains.ToArray(), FlushDeadline); }   // already-queued events still go out
        catch (AggregateException) { }

        _cts.Cancel();   // ends accept loops and every connection's Run, which disposes it
        _cts.Dispose();
        _tool?.Dispose();
        foreach (var p in plugins)
        {
            p.Listener.Dispose();
            List<Process> procs;
            lock (_gate) procs = p.Launched.ToList();
            foreach (var proc in procs)
            {
                try
                {
                    // Only the plugin itself: GRTrace's starter launches the capture app, which may hold unsaved data.
                    if (!proc.HasExited) proc.Kill(entireProcessTree: false);
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception or NotSupportedException) { }
                proc.Dispose();
            }
        }
    }
}
