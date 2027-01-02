// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Grt.Core;
using Xunit;
using static Grt.PluginHost.Tests.TestClient;

namespace Grt.PluginHost.Tests;

public class PluginHostTests
{
    const string Exe = "plugin.exe";

    /// <summary>A plugins folder, a fake workspace and a host whose Start records the launch instead of
    /// running anything; the test then connects as the plugin.</summary>
    sealed class Rig : IDisposable
    {
        public readonly TempDir Dir = new();
        public readonly Workspace Ws = Fakes.Workspace();
        public readonly ColorPresets Colors = ColorPresets.Default();
        public readonly List<string> Errors = new();
        public readonly List<string> Disconnected = new();
        public readonly Channel<ProcessStartInfo> Started = Channel.CreateUnbounded<ProcessStartInfo>();
        public PluginHost Host = null!;

        public string Add(string folder, string id, string attrs = "", string body = "", bool exe = true)
        {
            var path = Dir.File($"{folder}/com.grt.plugin.xml", $$"""
                <GordonsReloadingTool>
                  <plugin name="{{id}}" id="{{id}}" version="1" provider="t" description="d"
                          launch-windows="{{Exe}}" launch-linux="{{Exe}}" {{attrs}}>
                    {{body}}
                  </plugin>
                </GordonsReloadingTool>
                """);
            if (exe) Dir.File($"{folder}/{Exe}", "");
            return path;
        }

        public void Start(int? toolPort = null, Func<PluginListener>? transport = null, Func<ProcessStartInfo, Process?>? start = null)
        {
            Host = new PluginHost(Ws, Colors, new PluginHostOptions
            {
                Start = start ?? (psi => { Started.Writer.TryWrite(psi); return null; }),
                Transport = transport ?? (() => PluginListener.Tcp()),
                WindowHandle = 42,
                ToolPort = toolPort,
            });
            Host.Error += e => { lock (Errors) Errors.Add(e); };
            Host.Disconnected += id => { lock (Disconnected) Disconnected.Add(id); };
            Host.Start(Dir.Path);
        }

        public async Task<ProcessStartInfo> NextLaunch()
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            return await Started.Reader.ReadAsync(cts.Token);
        }

        /// <summary>Waits for the next launch and connects the way the plugin would.</summary>
        public async Task<TestClient> Launched() => await Connect((await NextLaunch()).Arguments);

        public static Task<TestClient> Connect(string args)
        {
            var m = Regex.Match(args, "--ipcport (\\d+)|--ipcfile \"([^\"]+)\"");
            Assert.True(m.Success, args);
            return m.Groups[1].Success ? TestClient.Tcp(int.Parse(m.Groups[1].Value)) : TestClient.Unix(m.Groups[2].Value);
        }

        public void Dispose()
        {
            Host?.Dispose();
            Ws.Dispose();
            Dir.Dispose();
        }
    }

    static string Events(params string[] on) =>
        "<registerevent>" + string.Concat(on.Select(e => $"<event name=\"{e}\" enabled=\"true\"/>")) + "</registerevent>";

    static int FreePort()
    {
        using var l = PluginListener.Tcp();
        return l.Port;
    }

    [Fact]
    public async Task Attached_IsTheFirstMessage()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"", Events("TabSwitch"));
        r.Colors.Select(0);   // the shipped config starts on preset 1
        r.Start();
        using var c = await r.Launched();
        var first = await c.Next() ?? throw new IOException("closed by host");
        var v = first["Event_Attached"]!.AsObject();
        // Field names as the bundled Trajectory plugin reads them, case-sensitively
        Assert.Equal(new[] { "windowhandle", "LanguageCode", "ColorPresetId" }, v.Select(kv => kv.Key));
        Assert.Equal("42", Str(v, "windowhandle"));
        Assert.Equal("en", Str(v, "LanguageCode"));
        Assert.Equal("0", Str(v, "ColorPresetId"));
    }

    [Fact]
    public async Task Attached_Disabled_IsNotSent()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"", """<registerevent><event name="Attached" enabled="false"/></registerevent>""");
        r.Start();
        using var c = await r.Launched();
        await c.Call("Get_TabList");
        Assert.Empty(c.Events);
    }

    [Fact]
    public async Task TabEvents_FollowRegisterevent()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"",
            Events("TabSwitch", "TabDataChange", "TabUnitChange", "TabComputed")
                .Replace("</registerevent>", "<event name=\"TabClosed\" enabled=\"false\"/></registerevent>"));
        r.Start();
        using var c = await r.Launched();
        await c.Call("Get_TabList");

        var doc = r.Ws.New();
        var handle = doc.Handle.ToString();
        Assert.Equal(handle, Str(await c.NextEvent("TabSwitch"), "tabhandle"));
        Assert.Equal(handle, Str(await c.NextEvent("TabComputed"), "tabhandle"));

        doc.SetNumber("propellant", "mc", 2);
        var data = await c.NextEvent("TabDataChange");
        Assert.Equal(new[] { "windowhandle", "tabhandle", "varname" }, data.Select(kv => kv.Key));
        Assert.Equal("42", Str(data, "windowhandle"));
        Assert.Equal("mc", Str(data, "varname"));

        r.Ws.SetUnits(UnitSet.Imperial);
        Assert.Equal("", Str(await c.NextEvent("TabUnitChange"), "varname"));

        r.Ws.Close(doc);
        await c.Call("Get_TabList");
        Assert.DoesNotContain(c.Events, e => e.ContainsKey("Event_TabClosed"));
    }

    [Fact]
    public async Task UnitChange_SendsTabUnitChange_ForEveryTab()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"", Events("TabUnitChange"));
        r.Start();
        using var c = await r.Launched();
        await c.Call("Get_TabList");
        var a = r.Ws.New();
        var b = r.Ws.New();

        r.Ws.SetUnits(UnitSet.Imperial);

        Assert.Equal(a.Handle.ToString(), Str(await c.NextEvent("TabUnitChange"), "tabhandle"));
        Assert.Equal(b.Handle.ToString(), Str(await c.NextEvent("TabUnitChange"), "tabhandle"));
    }

    [Fact]
    public async Task ColorPresetChange_SendsIntId()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"", Events("ColorPresetChange"));
        r.Start();
        using var c = await r.Launched();
        await c.Call("Get_TabList");
        r.Colors.Select(0);   // the shipped config starts on preset 1, so 1 would be no change
        var v = await c.NextEvent("ColorPresetChange");
        Assert.Equal("0", (string?)v["ColorPresetId"]);
    }

    [Fact]
    public async Task OnDemand_ActionWaitsForTheLaunch()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"ondemand\"", """<menu><menuitem id="go" label="Go" checked="true"/></menu>""");
        r.Start();
        Assert.False(r.Started.Reader.TryRead(out _));

        Assert.True(r.Host.Invoke("com.t.a.go"));
        using var c = await r.Launched();
        Assert.True((await c.Next())!.ContainsKey("Event_Attached"));
        var v = (await c.Next())!["Event_MenuAction"]!.AsObject();
        Assert.Equal(new[] { "windowhandle", "id", "label", "checked" }, v.Select(kv => kv.Key));
        Assert.Equal("42", Str(v, "windowhandle"));
        Assert.Equal("com.t.a.go", Str(v, "id"));
        Assert.Equal("Go", Str(v, "label"));
        Assert.Equal("true", Str(v, "checked"));

        Assert.True(r.Host.Invoke("com.t.a.go"));
        await c.NextEvent("MenuAction");
        Assert.False(r.Started.Reader.TryRead(out _));   // connected: no second launch
        Assert.False(r.Host.Invoke("com.t.a.nope"));
    }

    [Fact]
    public async Task ToolbarAction_HasNoChecked()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"", """<toolbar><toolbaritem id="tb" label="Run" tooltip="t"/></toolbar>""");
        r.Start();
        using var c = await r.Launched();
        await c.Call("Get_TabList");
        Assert.True(r.Host.Invoke("com.t.a.tb"));
        var v = await c.NextEvent("ToolbarAction");
        Assert.Equal(new[] { "windowhandle", "id", "label" }, v.Select(kv => kv.Key));
        Assert.Equal("com.t.a.tb", Str(v, "id"));
    }

    [Fact]
    public async Task LaunchArgs_PlaceholderIsReplaced_EmptyMeansListenerArgs()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\" launch-args=\"--before {PLUGIN_COMMANDLINE} --after\"");
        r.Add("b", "com.t.b", "launch-type=\"continuous\"");
        r.Start();
        var a = await r.NextLaunch();
        Assert.Matches("^--before --ipcport \\d+ --after$", a.Arguments);
        Assert.Equal(Path.Combine(r.Dir.Path, "a"), a.WorkingDirectory);
        Assert.Equal(Path.Combine(r.Dir.Path, "a", Exe), a.FileName);
        Assert.False(a.UseShellExecute);
        Assert.Matches("^--ipcport \\d+$", (await r.NextLaunch()).Arguments);
    }

    [Fact]
    public void NoProgramForThisSystem_IsSkippedQuietly()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"", """<menu><menuitem id="go" label="Go"/></menu>""", exe: false);
        r.Start();
        Assert.Empty(r.Host.Plugins);
        Assert.False(r.Host.Invoke("com.t.a.go"));
        Assert.Empty(r.Errors);
    }

    [Fact]
    public async Task StartTimeout_ReportedOnce()
    {
        using var r = new Rig();
        var manifest = r.Add("a", "com.t.a", "launch-type=\"ondemand\" start-timeout=\"0.2\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        r.Start();
        r.Host.Invoke("com.t.a.go");
        await r.NextLaunch();   // never connects
        await Fakes.Eventually(() => { lock (r.Errors) return r.Errors.Count == 1; });
        Assert.Contains(manifest, r.Errors[0]);

        r.Host.Invoke("com.t.a.go");
        await r.NextLaunch();
        await Task.Delay(600, TestContext.Current.CancellationToken);
        Assert.Single(r.Errors);
    }

    [Fact]
    public void PluginsDirThatIsAFile_IsReported_NotThrown()
    {
        using var r = new Rig();
        var file = r.Dir.File("not-a-dir.txt", "x");
        r.Host = new PluginHost(r.Ws, r.Colors, new PluginHostOptions { Start = _ => null, ToolPort = null });
        r.Host.Error += e => r.Errors.Add(e);
        r.Host.Start(file);
        Assert.Empty(r.Host.Plugins);
        Assert.Contains(file, Assert.Single(r.Errors));
    }

    [Fact]
    public void DisabledPlugin_IsSkipped()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\" enabled=\"false\"");
        r.Start();
        Assert.Empty(r.Host.Plugins);
        Assert.Empty(r.Errors);
        Assert.False(r.Started.Reader.TryRead(out _));
    }

    [Fact]
    public void BadManifest_ReportedWithThePath_OthersStillLoad()
    {
        using var r = new Rig();
        var bad = r.Dir.File("a/com.grt.plugin.xml", "<GordonsReloadingTool><plugin");
        r.Add("b", "com.t.b", "launch-type=\"ondemand\"");
        r.Start();
        Assert.Contains(bad, Assert.Single(r.Errors));
        Assert.Equal("com.t.b", Assert.Single(r.Host.Plugins).Id);
    }

    [Fact]
    public async Task ToolPort_AnswersCommands_GetsNoEvents()
    {
        using var r = new Rig();
        int port = FreePort();
        r.Start(toolPort: port);
        Assert.Equal(port, r.Host.ToolPort);
        using var c = await TestClient.Tcp(port);
        Assert.Equal("success", Str(await c.Call("Get_TabList"), "status"));

        var computed = Fakes.NextComputed(r.Ws);
        r.Ws.New();
        await Fakes.Within(computed);
        r.Colors.Select(0);
        r.Host.RaiseWindowEvent("WindowActivate");
        await c.Call("Get_TabList");
        Assert.Empty(c.Events);
    }

    [Fact]
    public async Task ToolPortInUse_IsReported_PluginsStillRun()
    {
        using var busy = PluginListener.Tcp();
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"");
        r.Start(toolPort: busy.Port);
        var e = Assert.Single(r.Errors);
        Assert.Contains($"Port {busy.Port} is in use", e);
        Assert.Contains("probably by Gordon's Reloading Tool", e);
        Assert.DoesNotContain("socket address", e);
        Assert.Null(r.Host.ToolPort);
        using var c = await r.Launched();
        Assert.True((await c.Next())!.ContainsKey("Event_Attached"));
    }

    [SampleFact]
    public async Task WindowEvents_AndFileSave()
    {
        using var r = new Rig();
        var doc = r.Ws.Open(Refs.LoadPath(Refs.Names().First()[0].ToString()!));
        r.Add("a", "com.t.a", "launch-type=\"continuous\"", Events("WindowActivate", "WindowResized", "FileSave"));
        r.Start();
        using var c = await r.Launched();
        await c.Call("Get_TabList");

        r.Host.RaiseWindowEvent("WindowActivate");
        var act = await c.NextEvent("WindowActivate");
        Assert.Equal("42", Str(act, "windowhandle"));
        Assert.Equal(doc.Handle.ToString(), Str(act, "tabhandle"));

        r.Host.RaiseWindowEvent("WindowResized", (1, 2, 300, 400));
        var rs = await c.NextEvent("WindowResized");
        Assert.Equal(new[] { "windowhandle", "left", "top", "width", "height" }, rs.Select(kv => kv.Key));
        Assert.Equal(new[] { "42", "1", "2", "300", "400" }, rs.Select(kv => (string)kv.Value!));

        r.Host.FileSaved(doc);
        var fs = await c.NextEvent("FileSave");
        Assert.Equal(doc.Handle.ToString(), Str(fs, "tabhandle"));
        Assert.Equal(Path.GetFullPath(doc.Path!).Replace('\\', '/'), Str(fs, "file"));

        r.Host.RaiseWindowEvent("WindowMinimize");   // not registered
        await c.Call("Get_TabList");
        Assert.DoesNotContain(c.Events, e => e.ContainsKey("Event_WindowMinimize"));
        Assert.Throws<ArgumentException>(() => r.Host.RaiseWindowEvent("Bogus"));
    }

    [Fact]
    public async Task Dispose_ClosesPluginConnections()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"");
        r.Start();
        using var c = await r.Launched();
        await c.NextEvent("Attached");
        r.Host.Dispose();
        await Fakes.Within(c.ClosedByHost());
        await Fakes.Eventually(() => { lock (r.Disconnected) return r.Disconnected.Contains("com.t.a"); });
    }

    static ProcessStartInfo SleepPsi() => OperatingSystem.IsWindows()
        ? new ProcessStartInfo("ping", "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }
        : new ProcessStartInfo("sleep", "30") { UseShellExecute = false };

    static ProcessStartInfo ExitPsi() => OperatingSystem.IsWindows()
        ? new ProcessStartInfo("cmd", "/c exit 0") { UseShellExecute = false, CreateNoWindow = true }
        : new ProcessStartInfo("true") { UseShellExecute = false };

    /// <summary>The host disposes a process once it has exited (review3 M2), and a disposed one has no state to ask.</summary>
    static bool Exited(Process? p)
    {
        if (p == null) return false;
        try { return p.HasExited; }
        catch (InvalidOperationException) { return true; }
    }

    static bool Gone(int pid)
    {
        try { return Process.GetProcessById(pid).HasExited; }
        catch (ArgumentException) { return true; }
    }

    [Fact]
    public async Task SlowPlugin_IsNotRelaunchedWhileItsProcessLives_AndGetsQueuedActionsWhenItConnects()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"ondemand\" start-timeout=\"0.2\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        int launches = 0;
        ProcessStartInfo? first = null;
        int pid = 0;
        r.Start(start: psi =>
        {
            Interlocked.Increment(ref launches);
            first ??= psi;
            var p = Process.Start(SleepPsi());
            pid = p!.Id;
            return p;
        });
        r.Host.Invoke("com.t.a.go");
        await Fakes.Eventually(() => { lock (r.Errors) return r.Errors.Count == 1; });   // timed out, still alive

        r.Host.Invoke("com.t.a.go");
        Assert.Equal(1, Volatile.Read(ref launches));

        using var c = await Rig.Connect(first!.Arguments);   // connects late
        Assert.True((await c.Next())!.ContainsKey("Event_Attached"));
        await c.NextEvent("MenuAction");
        await c.NextEvent("MenuAction");
        Assert.Single(r.Errors);
        r.Host.Dispose();
        await Fakes.Eventually(() => Gone(pid));
    }

    [Fact]
    public async Task PluginThatExitsWithoutConnecting_IsRelaunchedEvenWithNoTimeout()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"ondemand\" start-timeout=\"Infinity\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        int launches = 0;
        r.Start(start: _ => { Interlocked.Increment(ref launches); return Process.Start(ExitPsi()); });
        r.Host.Invoke("com.t.a.go");
        Assert.Equal(1, Volatile.Read(ref launches));
        await Fakes.Eventually(() =>
        {
            r.Host.Invoke("com.t.a.go");   // refused while the process lives, relaunches once it has exited
            return Volatile.Read(ref launches) >= 2;
        });
    }

    [Fact]
    public async Task StarterThatExits_IsNotRelaunchedBeforeItsStartTimeout()
    {
        // GRTrace's starter launches the real app and exits; the app connects later on the same arguments.
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"ondemand\" start-timeout=\"30\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        int launches = 0;
        ProcessStartInfo? first = null;
        Process? starter = null;
        r.Start(start: psi =>
        {
            Interlocked.Increment(ref launches);
            first ??= psi;
            return starter = Process.Start(ExitPsi());
        });
        r.Host.Invoke("com.t.a.go");
        await Fakes.Eventually(() => Exited(starter));
        await Task.Delay(100, TestContext.Current.CancellationToken);   // let the host see the exit

        r.Host.Invoke("com.t.a.go");
        Assert.Equal(1, Volatile.Read(ref launches));

        using var c = await Rig.Connect(first!.Arguments);
        Assert.True((await c.Next())!.ContainsKey("Event_Attached"));
        await c.NextEvent("MenuAction");
        await c.NextEvent("MenuAction");
    }

    [Fact]
    public async Task LivePluginWhoseConnectionDropped_IsRelaunched()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"ondemand\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        int launches = 0;
        ProcessStartInfo? first = null;
        r.Start(start: psi =>
        {
            Interlocked.Increment(ref launches);
            first ??= psi;
            return Process.Start(SleepPsi());
        });
        r.Host.Invoke("com.t.a.go");
        var c = await Rig.Connect(first!.Arguments);
        await c.NextEvent("MenuAction");
        c.Dispose();
        await Fakes.Eventually(() => { lock (r.Disconnected) return r.Disconnected.Count == 1; });

        r.Host.Invoke("com.t.a.go");
        Assert.Equal(2, Volatile.Read(ref launches));
    }

    [Fact]
    public async Task PluginThatConnectsBeforeStartReturns_ThenDrops_IsRelaunched()
    {
        // Launch cleared ConnectedSinceLaunch after Attach had set it, so a dropped live plugin sat in Pending.
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"ondemand\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        int launches = 0;
        TestClient? c = null;
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        r.Start(start: psi =>
        {
            if (Interlocked.Increment(ref launches) == 1)
            {
                c = Rig.Connect(psi.Arguments).GetAwaiter().GetResult();
                connected.Task.Wait(TimeSpan.FromSeconds(10));   // attached before Start returns
            }
            return Process.Start(SleepPsi());
        });
        r.Host.Connected += _ => connected.TrySetResult();
        r.Host.Invoke("com.t.a.go");
        await c!.NextEvent("MenuAction");
        c.Dispose();
        await Fakes.Eventually(() => { lock (r.Disconnected) return r.Disconnected.Count == 1; });

        r.Host.Invoke("com.t.a.go");
        Assert.Equal(2, Volatile.Read(ref launches));
    }

    [Fact]
    public async Task StartTimeout_ReportedAgainAfterTheLaunchThatConnected()
    {
        // One timeout (a Gatekeeper prompt) must not silence every later launch failure.
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"ondemand\" start-timeout=\"0.2\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        r.Start();
        r.Host.Invoke("com.t.a.go");
        var first = await r.NextLaunch();
        await Fakes.Eventually(() => { lock (r.Errors) return r.Errors.Count == 1; });

        var c = await Rig.Connect(first.Arguments);   // connects late, then drops
        await c.NextEvent("MenuAction");
        c.Dispose();
        await Fakes.Eventually(() => { lock (r.Disconnected) return r.Disconnected.Count == 1; });

        r.Host.Invoke("com.t.a.go");
        await r.NextLaunch();   // never connects
        await Fakes.Eventually(() => { lock (r.Errors) return r.Errors.Count == 2; });
    }

    [Fact]
    public async Task ExitedProcess_LeavesLaunched_WithAFiniteTimeout()
    {
        // Exit events were wired only for start-timeout="Infinity".
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"ondemand\" start-timeout=\"30\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        Process? proc = null;
        r.Start(start: _ => proc = Process.Start(ExitPsi()));
        r.Host.Invoke("com.t.a.go");
        await Fakes.Eventually(() => Exited(proc));
        await Fakes.Eventually(() => r.Host.LaunchedCount("com.t.a") == 0);
    }

    /// <summary>Review3 M1: a start timeout beyond Task.Delay's limit (~49.7 days) means "never"; it threw in Watch and
    /// left the plugin starting for good, so a plugin that exited without connecting was never launched again.</summary>
    [Theory]
    [InlineData("1e9")]
    [InlineData("4294968")]
    public async Task HugeStartTimeout_IsNoTimeout_AndAnExitedPluginIsRelaunched(string timeout)
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", $"launch-type=\"ondemand\" start-timeout=\"{timeout}\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        int launches = 0;
        r.Start(start: _ => { Interlocked.Increment(ref launches); return Process.Start(ExitPsi()); });
        r.Host.Invoke("com.t.a.go");
        await Fakes.Eventually(() =>
        {
            r.Host.Invoke("com.t.a.go");   // refused while the process lives, relaunches once it has exited
            return Volatile.Read(ref launches) >= 2;
        });
        lock (r.Errors) Assert.Empty(r.Errors);
    }

    /// <summary>Review3 M2: an exited plugin process is disposed when it leaves Launched, not kept until the finalizer.</summary>
    [Fact]
    public async Task ExitedProcess_IsDisposed()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"ondemand\" start-timeout=\"30\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        Process? proc = null;
        r.Start(start: _ => proc = Process.Start(ExitPsi()));
        r.Host.Invoke("com.t.a.go");
        await Fakes.Eventually(() => r.Host.LaunchedCount("com.t.a") == 0);
        await Fakes.Eventually(() =>
        {
            try { _ = proc!.HasExited; return false; }
            catch (InvalidOperationException) { return true; }   // disposed: no process is associated
        });
    }

    /// <summary>Review3 M6: on Windows the tool port is bound exclusively, so another local process cannot take it over
    /// with SO_REUSEADDR and receive plugin connections. Other systems refuse a second bind already.</summary>
    [Fact]
    public void TcpListener_CannotBeReboundWithReuseAddress()
    {
        using var l = PluginListener.Tcp();
        using var s = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork,
            System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
        s.SetSocketOption(System.Net.Sockets.SocketOptionLevel.Socket, System.Net.Sockets.SocketOptionName.ReuseAddress, true);
        Assert.Throws<System.Net.Sockets.SocketException>(() =>
            s.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, l.Port)));
    }

    [Fact]
    public void RetiredFolder_LeftByAnOlderZip_IsSkippedQuietly()
    {
        // 1.0.0 unzipped over an October folder still listed Reloading Toolkit.
        using var r = new Rig();
        r.Add("ReloadingToolkit", "com.t.kit", "launch-type=\"ondemand\"", """<menu><menuitem id="go" label="Kit"/></menu>""");
        r.Add("ShotMarker", "com.t.sm", "launch-type=\"ondemand\"", """<menu><menuitem id="go" label="Marker"/></menu>""");
        r.Add("MillerStabilityPy", "com.t.miller", "launch-type=\"ondemand\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        r.Start();
        var p = Assert.Single(r.Host.Plugins);
        Assert.Equal("Go", p.MenuItems[0].Label);
        Assert.Empty(r.Errors);
    }

    [Fact]
    public void DuplicateId_SecondFolderIsSkipped_AndReported()
    {
        // SeatingDepth and SeatingDepth-old would both show and both launch the first.
        using var r = new Rig();
        r.Add("SeatingDepth", "com.t.a", "launch-type=\"ondemand\"", """<menu><menuitem id="go" label="Go"/></menu>""");
        var old = r.Add("SeatingDepth-old", "com.t.a", "launch-type=\"ondemand\"", """<menu><menuitem id="go" label="Old"/></menu>""");
        r.Start();
        var p = Assert.Single(r.Host.Plugins);
        Assert.Equal("Go", p.MenuItems[0].Label);
        var e = Assert.Single(r.Errors);
        Assert.Contains(old, e);
        Assert.Contains("com.t.a", e);
    }

    [Fact]
    public async Task ConnectionsPerListener_AreCapped()
    {
        using var r = new Rig();
        int port = FreePort();
        r.Start(toolPort: port);
        var clients = new List<TestClient>();
        try
        {
            for (int i = 0; i < PluginHost.MaxConnections; i++)
            {
                var c = await TestClient.Tcp(port);
                clients.Add(c);
                Assert.Equal("success", Str(await c.Call("Get_TabList"), "status"));
            }
            var extra = await TestClient.Tcp(port);
            clients.Add(extra);
            await Fakes.Within(extra.ClosedByHost());
            // the host closes the socket before it reports, so under load the error can land just after the close
            await Fakes.Eventually(() => { lock (r.Errors) return r.Errors.Count > 0; });
            lock (r.Errors) Assert.Contains("connection refused", Assert.Single(r.Errors));
            var second = await TestClient.Tcp(port);   // review3 M5: refused again, but no second dialog
            clients.Add(second);
            await Fakes.Within(second.ClosedByHost());
            lock (r.Errors) Assert.Single(r.Errors);

            clients[0].Dispose();   // a closed slot is free again
            await Fakes.Eventually(() =>
            {
                using var again = TestClient.Tcp(port).GetAwaiter().GetResult();
                try { return Str(again.Call("Get_TabList").WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult(), "status") == "success"; }
                catch (Exception e) when (e is IOException or TimeoutException) { return false; }
            });
        }
        finally
        {
            foreach (var c in clients) c.Dispose();
        }
    }

    [Fact]
    public async Task Dispose_FlushesQueuedEvents()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"", Events("WindowClosed"));
        r.Start();
        using var c = await r.Launched();
        await c.Call("Get_TabList");   // attached
        const int n = PluginConnection.MaxQueued / 2;   // ~300 KB, more than a socket buffers; under the queue cap so a busy test machine cannot trip it
        // Read while the host writes, so the flush never depends on how much the socket buffers.
        var read = Task.Run(async () =>
        {
            for (int i = 0; i < n; i++) Assert.Equal("42", Str(await c.NextEvent("WindowClosed"), "windowhandle"));
        }, TestContext.Current.CancellationToken);
        for (int i = 0; i < n; i++) r.Host.RaiseWindowEvent("WindowClosed");
        r.Host.Dispose();
        await read;
    }

    [Fact]
    public async Task Dispose_KillsOnlyThePluginProcess_NotItsChildren()
    {
        if (OperatingSystem.IsWindows()) return;   // the POSIX shell child is the probe
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"");
        Process? proc = null;
        r.Start(start: _ => proc = Process.Start(new ProcessStartInfo("sh") { UseShellExecute = false, RedirectStandardOutput = true,
            ArgumentList = { "-c", "sleep 60 & echo $!; wait" } }));
        int child = int.Parse((await proc!.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken))!);
        int pid = proc.Id;
        try
        {
            r.Host.Dispose();
            await Fakes.Eventually(() => Gone(pid));
            Assert.False(Gone(child));
        }
        finally
        {
            try { Process.GetProcessById(child).Kill(); } catch (ArgumentException) { }
        }
    }

    [Fact]
    public async Task Dispose_KillsPluginProcesses()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"");
        Process? proc = null;
        r.Start(start: _ => proc = Process.Start(OperatingSystem.IsWindows()
            ? new ProcessStartInfo("ping", "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }
            : new ProcessStartInfo("sleep", "30") { UseShellExecute = false }));
        Assert.NotNull(proc);
        Assert.False(proc!.HasExited);
        int pid = proc.Id;
        r.Host.Dispose();   // disposes the Process object too, so watch the pid instead
        await Fakes.Eventually(() =>
        {
            try { return Process.GetProcessById(pid).HasExited; }
            catch (ArgumentException) { return true; }
        });
    }

    /// <summary>Only the user who runs GMP may talk to its plugins: the socket file is owner read/write.</summary>
    [Fact]
    public void UnixTransport_SocketFileIsOwnerOnly()
    {
        if (OperatingSystem.IsWindows()) return;
        var path = Path.Combine(Path.GetTempPath(), "grt-" + Guid.NewGuid().ToString("N")[..8] + ".sock");
        using (var l = PluginListener.Unix(path))
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
    }

    /// <summary>The default Linux socket lives in its own 0700 directory, which goes with the listener.</summary>
    [Fact]
    public void UnixTransport_DefaultSocketIsInAPrivateDirectory()
    {
        if (OperatingSystem.IsWindows()) return;
        string path;
        using (var l = PluginListener.PrivateUnix())
        {
            path = l.Arguments["--ipcfile \"".Length..^1];
            Assert.True(File.Exists(path));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(Path.GetDirectoryName(path)!));
        }
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
    }

    [Fact]
    public async Task UnixTransport_PassesIpcfile()
    {
        var path = Path.Combine(Path.GetTempPath(), "grt-" + Guid.NewGuid().ToString("N")[..8] + ".sock");
        using (var r = new Rig())
        {
            r.Add("a", "com.t.a", "launch-type=\"continuous\"");
            r.Start(transport: () => PluginListener.Unix(path));
            var psi = await r.NextLaunch();
            Assert.Equal($"--ipcfile \"{path}\"", psi.Arguments);
            using var c = await Rig.Connect(psi.Arguments);
            Assert.True((await c.Next())!.ContainsKey("Event_Attached"));
        }
        Assert.False(File.Exists(path));
    }

    /// <summary>Review4 M1: a transient accept error (a client that reset before accept, out of file handles)
    /// is reported once and the listener keeps accepting; only shutdown ends the loop.</summary>
    [Fact]
    public async Task AcceptLoop_SurvivesATransientSocketError()
    {
        using var r = new Rig();
        r.Add("a", "com.t.a", "launch-type=\"continuous\"");
        int fails = 2;
        r.Start(transport: () =>
        {
            var l = PluginListener.Tcp();
            l.BeforeAccept = () =>
            {
                if (Interlocked.Decrement(ref fails) >= 0) throw new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.ConnectionAborted);
            };
            return l;
        });
        using var c = await r.Launched();
        var reply = c.Call("Get_TabList");
        await Fakes.Within(reply);
        Assert.Equal("success", Str(await reply, "status"));
        lock (r.Errors) Assert.Single(r.Errors, e => e.Contains("com.t.a") && e.Contains("accept"));
    }
}
