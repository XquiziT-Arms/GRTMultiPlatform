// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Grt.Core;
using Grt.Engine;
using Xunit;
using static Grt.PluginHost.Tests.TestClient;

namespace Grt.PluginHost.Tests;

public class CompatTests
{
    readonly ITestOutputHelper _out;

    public CompatTests(ITestOutputHelper output) => _out = output;

    static int FreePort()
    {
        using var l = PluginListener.Tcp();
        return l.Port;
    }

    [SampleTheory]
    [MemberData(nameof(Refs.Names), MemberType = typeof(Refs))]
    public async Task ToolPort_ReplaysGrtCaptures(string name)
    {
        var re = Refs.Load(name);
        using var dir = new TempDir();
        using var ws = new Workspace(new Settings { HalfNodes = true }, TimeSpan.FromMilliseconds(30));
        int port = FreePort();
        using var host = new PluginHost(ws, ColorPresets.Default(), new PluginHostOptions { ToolPort = port });
        host.Start(dir.Path);
        using var c = await TestClient.Tcp(port);

        var load = Path.GetFullPath(Refs.LoadPath(name)).Replace('\\', '/');
        Assert.Equal("success", Str(await c.Call("Load_File", new JsonObject { ["filepath"] = load }), "status"));
        var tab = (await c.Call("Get_TabOnTop"))["values"]!.AsObject();
        Assert.Equal(name, Str(tab, "caption"));
        Assert.Equal(load, Str(tab, "file"));

        JsonObject results;
        var end = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            results = await c.Call("Get_TabResults", new JsonObject { ["tabhandle"] = Str(tab, "tabhandle") });
            if (Str(results, "status") == "success") break;
            Assert.Equal("no results yet", Str(results, "message"));
            Assert.True(DateTime.UtcNow < end, "no results within 10 s");
            await Task.Delay(50);
        }
        var v = results["values"]!.AsObject();
        var fails = Refs.CompareSummary(re["summary"]!.AsObject(), v["data"]!.AsObject());

        var points = new List<JsonObject>();
        int count = int.Parse(Str(v, "chunkCount"));
        for (int i = 0; i < count; i++)
        {
            var chunk = (await c.Call("Get_Chunk", new JsonObject
            {
                ["chunkStreamHandle"] = Str(v, "chunkStreamHandle"), ["chunkIndex"] = i.ToString(),
            }))["values"]!.AsObject();
            points.AddRange(chunk["data"]!.AsArray().Select(p => p!.AsObject()));
        }
        Assert.Equal("success", Str(await c.Call("Close_ChunkStream", new JsonObject { ["chunkStreamHandle"] = Str(v, "chunkStreamHandle") }), "status"));
        fails.AddRange(Refs.ComparePoints(re["points"]!.AsArray(), points));

        Assert.True(fails.Count == 0, string.Join("\n", fails));
    }

    [Fact]
    public async Task LadderTab_ServesTheLoadsOwnResultOnly()
    {
        using var ws = new Workspace(Fakes.S, TimeSpan.FromMilliseconds(30), (x, s) =>
        {
            var main = Fakes.Points(10)(x, s).Main;
            var step = Fakes.Points(999)(x, s).Main;
            return new ComputeOutcome(main, new[] { new LadderStep(0, 0.001, step) });
        });
        var computed = Fakes.NextComputed(ws);
        var doc = ws.New();
        await Fakes.Within(computed);
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var reply = JsonNode.Parse(System.Text.Encoding.UTF8.GetString(
            await h.Handle("Get_TabResults", new JsonObject { ["tabhandle"] = doc.Handle.ToString() })))!["Result"]!.AsObject();
        Assert.Equal("1", Str(reply["values"]!.AsObject(), "chunkCount"));   // 10 points, not the step's 999
    }

    /// <summary>A Python 3 interpreter's full path (python3, then the Windows launcher), or null.</summary>
    static string? Python()
    {
        foreach (var (exe, args) in new[] { ("python3", ""), ("py", "-3 ") })
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(exe, args + "-I -c \"import sys;print(sys.executable)\"")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                })!;
                var path = p.StandardOutput.ReadToEnd().Trim();
                p.WaitForExit();
                if (p.ExitCode == 0 && File.Exists(path)) return path;
            }
            catch (Win32Exception) { }
        }
        return null;
    }

    [SampleFact]
    public async Task ChronoImporterClient_AttachesAndLoads()
    {
        var python = Python();
        if (python == null)
        {
            _out.WriteLine("SKIPPED: no Python 3 (python3 or py -3) on PATH");
            return;
        }
        using var dir = new TempDir();
        var harness = Path.Combine(Refs.Root, "tests", "Grt.PluginHost.Tests", "Compat", "harness.py");
        var name = Refs.Names().First()[0].ToString()!;
        var load = Path.GetFullPath(Refs.LoadPath(name));
        var outFile = Path.Combine(dir.Path, "out.json");
        var pluginDir = Path.Combine(dir.Path, "plugins", "compat");
        Directory.CreateDirectory(pluginDir);
        new XDocument(new XElement("GordonsReloadingTool", new XElement("plugin",
            new XAttribute("name", "compat"), new XAttribute("id", "com.grtnextgen.test.compat"),
            new XAttribute("version", "1"), new XAttribute("provider", "t"), new XAttribute("description", "d"),
            new XAttribute("launch-windows", python), new XAttribute("launch-linux", python),
            new XAttribute("launch-type", "continuous"),
            new XAttribute("launch-args", $"-I \"{harness}\" {{PLUGIN_COMMANDLINE}} \"{load}\" \"{outFile}\""),
            new XAttribute("start-timeout", "10"))))
            .Save(Path.Combine(pluginDir, "com.grt.plugin.xml"));

        using var ws = new Workspace(new Settings { HalfNodes = true }, TimeSpan.FromMilliseconds(30));
        Process? proc = null;
        using var host = new PluginHost(ws, ColorPresets.Default(), new PluginHostOptions
        {
            Transport = () => PluginListener.Tcp(),   // grt_ipc.py speaks --ipcport only
            ToolPort = null,
            Start = psi => proc = Process.Start(psi),
        });
        var errors = new List<string>();
        host.Error += e => { lock (errors) errors.Add(e); };
        host.Start(Path.Combine(dir.Path, "plugins"));
        Assert.Empty(errors);
        Assert.NotNull(proc);
        using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
            await proc!.WaitForExitAsync(cts.Token);

        var result = JsonNode.Parse(File.ReadAllText(outFile))!.AsObject();
        Assert.Null((string?)result["error"]);
        Assert.Equal(Environment.ProcessId.ToString(), (string?)result["attached"]!["windowhandle"]);
        Assert.Equal("success", (string?)result["load"]!["status"]);
        Assert.Equal("success", (string?)result["tab"]!["status"]);
        Assert.Equal(name, (string?)result["tab"]!["values"]!["caption"]);
        Assert.Equal(load.Replace('\\', '/'), (string?)result["tab"]!["values"]!["file"]);
    }

    // The bundled Xojo Miller Stability plugin is left out: it fails with a DLL error on Windows 11 (in GRT too).
    static readonly string[] Bundled = { "com.grt.plugin.grtrace", "com.grt.plugin.extbal" };

    /// <summary>Run by hand at the Windows PC's desktop (the plugins open windows; never over SSH):
    /// set GRT_PLUGIN_DESKTOP=1 and GRT_PLUGINS_DIR=&lt;GRT install&gt;\plugins.</summary>
    [Fact]
    public async Task BundledPlugins_Attach()
    {
        if (Environment.GetEnvironmentVariable("GRT_PLUGIN_DESKTOP") != "1" || !OperatingSystem.IsWindows())
        {
            _out.WriteLine("SKIPPED: needs GRT_PLUGIN_DESKTOP=1 on a Windows desktop session");
            return;
        }
        var dir = Environment.GetEnvironmentVariable("GRT_PLUGINS_DIR") ?? Path.Combine(Refs.Root, "plugins");
        using var ws = Fakes.Workspace();   // the spec asks for a fake workspace here
        using var host = new PluginHost(ws, ColorPresets.Default(), new PluginHostOptions { ToolPort = null });   // GRT may hold 32035
        var errors = new List<string>();
        var connected = new List<string>();
        host.Error += e => { lock (errors) errors.Add(e); };
        host.Connected += id => { lock (connected) connected.Add(id); };
        host.Start(dir);

        foreach (var id in Bundled)
        {
            var m = host.Plugins.SingleOrDefault(p => p.Id == id);
            Assert.True(m != null, $"{id} not found in {dir}; errors: {string.Join("; ", errors)}");
            var item = m!.MenuItems.Concat(m.ToolbarItems).First();
            Assert.True(host.Invoke(item.FullId));
            await Fakes.Eventually(() => { lock (connected) return connected.Contains(id); });
            _out.WriteLine($"{id} attached");
        }
        Assert.Empty(errors);
    }
}
