// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Text.Json.Nodes;
using Grt.Core;
using Xunit;

namespace Grt.PluginHost.Tests;

public class CommandHandlerTests
{
    static JsonObject Result(byte[] reply) => (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(reply))!["Result"]!;
    static string Status(JsonObject r) => (string)r["status"]!;
    static string Message(JsonObject r) => (string)r["message"]!;
    static JsonObject P(string json) => (JsonObject)JsonNode.Parse(json)!;

    static async Task<(Workspace ws, CommandHandler h, LoadDocument doc)> Computed(int points = 60)
    {
        var ws = Fakes.Workspace(points);
        var computed = Fakes.NextComputed(ws);
        var doc = ws.New();
        await Fakes.Within(computed);
        return (ws, new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline), doc);
    }

    [Fact]
    public async Task GetTab_ReturnsStringFields()
    {
        var (ws, h, doc) = await Computed();
        using var _ = ws;
        var v = Result(await h.Handle("Get_Tab", P($$"""{"tabhandle":"{{doc.Handle}}"}""")))["values"]!;
        Assert.Equal(doc.Handle.ToString(), (string?)v["tabhandle"]);
        Assert.Equal("true", (string?)v["ontop"]);
        Assert.Equal("false", (string?)v["changed"]);
        Assert.Equal("false", (string?)v["locked"]);
        Assert.Equal("noname", (string?)v["caption"]);
        Assert.Equal("", (string?)v["file"]);
    }

    [SampleFact]
    public async Task GetTab_AcceptsIntHandle_AndFileUsesForwardSlashes()
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var doc = ws.Open(Refs.LoadPath(Refs.Names().First()[0].ToString()!));
        var v = Result(await h.Handle("Get_Tab", P($$"""{"tabhandle":{{doc.Handle}}}""")))["values"]!;
        Assert.Equal(Path.GetFullPath(doc.Path!).Replace('\\', '/'), (string?)v["file"]);
        Assert.Equal(doc.Caption, (string?)v["caption"]);
    }

    [Fact]
    public async Task TabListAndOnTop()
    {
        var (ws, h, doc) = await Computed();
        using var _ = ws;
        var second = ws.New();
        var list = Result(await h.Handle("Get_TabList", null))["values"]!.AsArray();
        Assert.Equal(new[] { doc.Handle.ToString(), second.Handle.ToString() }, list.Select(t => (string)t!["tabhandle"]!));
        Assert.Equal(second.Handle.ToString(), (string?)Result(await h.Handle("Get_TabOnTop", null))["values"]!["tabhandle"]);
    }

    [Fact]
    public async Task TabOnTop_NoTabs_IsError()
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var r = Result(await h.Handle("Get_TabOnTop", null));
        Assert.Equal("error", Status(r));
        Assert.Equal("no tab", Message(r));
    }

    // Review Focus 5
    [Fact]
    public async Task TabResults_BeforeCompute_IsError_ThenSuccess()
    {
        using var ws = new Workspace(Fakes.S, TimeSpan.FromMilliseconds(30), (x, s) => { Thread.Sleep(300); return Fakes.Points(10)(x, s); });
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var computed = Fakes.NextComputed(ws);
        var doc = ws.New();
        var ask = P($$"""{"tabhandle":"{{doc.Handle}}"}""");

        var early = Result(await h.Handle("Get_TabResults", ask));
        Assert.Equal("error", Status(early));
        Assert.Equal("no results yet", Message(early));

        await Fakes.Within(computed);
        var late = Result(await h.Handle("Get_TabResults", ask));
        Assert.Equal("success", Status(late));
        Assert.Equal("1", (string?)late["values"]!["chunkCount"]);
    }

    [Fact]
    public async Task TabResults_ComputeError_IsErrorWithItsMessage()
    {
        using var ws = new Workspace(Fakes.S, TimeSpan.FromMilliseconds(30), (_, _) => throw new InvalidOperationException("bore too small"));
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var computed = Fakes.NextComputed(ws);
        var doc = ws.New();
        await Fakes.Within(computed);
        var r = Result(await h.Handle("Get_TabResults", P($$"""{"tabhandle":"{{doc.Handle}}"}""")));
        Assert.Equal("error", Status(r));
        Assert.Equal("bore too small", Message(r));
    }

    [Fact]
    public async Task TabResults_HasSummaryAndStreamFields()
    {
        var (ws, h, doc) = await Computed(60);
        using var _ = ws;
        var v = Result(await h.Handle("Get_TabResults", P($$"""{"tabhandle":"{{doc.Handle}}"}""")))["values"]!;
        Assert.Equal(new[] { "tabhandle", "chunked", "chunkStreamHandle", "chunkCount", "data" }, v.AsObject().Select(kv => kv.Key));
        Assert.Equal("true", (string?)v["chunked"]);
        Assert.Equal("3", (string?)v["chunkCount"]);
        Assert.Equal(48, v["data"]!.AsObject().Count);
    }

    [Fact]
    public async Task Chunks_PageBy24_LastIsEof()
    {
        var (ws, h, doc) = await Computed(60);
        using var _ = ws;
        var sh = (string)Result(await h.Handle("Get_TabResults", P($$"""{"tabhandle":"{{doc.Handle}}"}""")))["values"]!["chunkStreamHandle"]!;

        var counts = new List<int>();
        var eofs = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            var v = Result(await h.Handle("Get_Chunk", P($$"""{"chunkStreamHandle":"{{sh}}","chunkIndex":"{{i}}"}""")))["values"]!;
            Assert.Equal(sh, (string?)v["chunkStreamHandle"]);
            Assert.Equal(i.ToString(), (string?)v["chunkIndex"]);
            counts.Add(v["data"]!.AsArray().Count);
            eofs.Add((string)v["EOF"]!);
        }
        Assert.Equal(new[] { 24, 24, 12 }, counts);
        Assert.Equal(new[] { "false", "false", "true" }, eofs);

        var first = Result(await h.Handle("Get_Chunk", P($$"""{"chunkStreamHandle":{{sh}},"chunkIndex":2}""")))["values"]!["data"]![0]!;
        Assert.Equal("48", (string?)first["t"]);
    }

    [Fact]
    public async Task TabList_EntriesCarryWindowHandle_ButSingleTabDoesNot()
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline, windowHandle: 133062);
        var doc = ws.New();
        var list = Result(await h.Handle("Get_TabList", null))["values"]!.AsArray();
        var entry = Assert.Single(list)!.AsObject();
        Assert.Equal(new[] { "windowhandle", "tabhandle", "ontop", "changed", "locked", "caption", "file" }, entry.Select(kv => kv.Key));
        Assert.Equal("133062", (string?)entry["windowhandle"]);
        Assert.False(Result(await h.Handle("Get_Tab", P($$"""{"tabhandle":"{{doc.Handle}}"}""")))["values"]!.AsObject().ContainsKey("windowhandle"));
        Assert.False(Result(await h.Handle("Get_TabOnTop", null))["values"]!.AsObject().ContainsKey("windowhandle"));
    }

    [Fact]
    public async Task ChunkStreams_AreCapped_OldestEvicted()
    {
        var (ws, h, doc) = await Computed(60);
        using var _ = ws;
        var handles = new List<string>();
        for (int i = 0; i < CommandHandler.MaxOpenStreams + 1; i++)
            handles.Add((string)Result(await h.Handle("Get_TabResults", P($$"""{"tabhandle":"{{doc.Handle}}"}""")))["values"]!["chunkStreamHandle"]!);

        async Task<JsonObject> Get(string sh) => Result(await h.Handle("Get_Chunk", P($$"""{"chunkStreamHandle":"{{sh}}","chunkIndex":"0"}""")));
        var evicted = await Get(handles[0]);
        Assert.Equal("error", Status(evicted));
        Assert.Equal("invalid chunk stream handle", Message(evicted));
        Assert.Equal("success", Status(await Get(handles[1])));
        Assert.Equal("success", Status(await Get(handles[^1])));
    }

    [Fact]
    public async Task Chunk_Errors()
    {
        var (ws, h, doc) = await Computed(60);
        using var _ = ws;
        var sh = (string)Result(await h.Handle("Get_TabResults", P($$"""{"tabhandle":"{{doc.Handle}}"}""")))["values"]!["chunkStreamHandle"]!;

        async Task Fails(string cmd, string json, string message)
        {
            var r = Result(await h.Handle(cmd, P(json)));
            Assert.Equal("error", Status(r));
            Assert.Equal(message, Message(r));
        }

        await Fails("Get_Chunk", $$"""{"chunkStreamHandle":"{{sh}}","chunkIndex":"3"}""", "invalid chunk index 3");
        await Fails("Get_Chunk", $$"""{"chunkStreamHandle":"{{sh}}","chunkIndex":"-1"}""", "invalid chunk index -1");
        await Fails("Get_Chunk", $$"""{"chunkStreamHandle":"{{sh}}"}""", "invalid chunk index");
        await Fails("Get_Chunk", """{"chunkStreamHandle":"999999","chunkIndex":"0"}""", "invalid chunk stream handle");

        var closed = Result(await h.Handle("Close_ChunkStream", P($$"""{"chunkStreamHandle":"{{sh}}"}""")));
        Assert.Equal("success", Status(closed));
        Assert.Null(closed["values"]);
        await Fails("Get_Chunk", $$"""{"chunkStreamHandle":"{{sh}}","chunkIndex":"0"}""", "invalid chunk stream handle");
        await Fails("Close_ChunkStream", $$"""{"chunkStreamHandle":"{{sh}}"}""", "invalid chunk stream handle");
    }

    // Review Focus 3
    [Fact]
    public async Task ChunkStream_SurvivesTabClose()
    {
        var (ws, h, doc) = await Computed(60);
        using var _ = ws;
        var sh = (string)Result(await h.Handle("Get_TabResults", P($$"""{"tabhandle":"{{doc.Handle}}"}""")))["values"]!["chunkStreamHandle"]!;

        ws.Close(doc);

        var v = Result(await h.Handle("Get_Chunk", P($$"""{"chunkStreamHandle":"{{sh}}","chunkIndex":"2"}""")))["values"]!;
        Assert.Equal(12, v["data"]!.AsArray().Count);
        foreach (var cmd in new[] { "Get_Tab", "Get_TabResults" })
        {
            var r = Result(await h.Handle(cmd, P($$"""{"tabhandle":"{{doc.Handle}}"}""")));
            Assert.Equal("error", Status(r));
            Assert.Equal($"invalid tabhandle {doc.Handle}", Message(r));
        }
    }

    [Fact]
    public async Task ChunkStream_IsASnapshot()
    {
        int calls = 0;
        using var ws = new Workspace(Fakes.S, TimeSpan.FromMilliseconds(30), (x, st) =>
            Interlocked.Increment(ref calls) == 1 ? Fakes.Points(60)(x, st) : Fakes.Points(5)(x, st));
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var first = Fakes.NextComputed(ws);
        var doc = ws.New();
        await Fakes.Within(first);
        var sh = (string)Result(await h.Handle("Get_TabResults", P($$"""{"tabhandle":"{{doc.Handle}}"}""")))["values"]!["chunkStreamHandle"]!;

        var again = Fakes.NextComputed(ws);
        doc.SetNumber("propellant", "mc", 3);
        await Fakes.Within(again);
        // the tab now holds 5 points
        var fresh = Result(await h.Handle("Get_TabResults", P($$"""{"tabhandle":"{{doc.Handle}}"}""")))["values"]!;
        Assert.Equal("1", (string?)fresh["chunkCount"]);

        var v = Result(await h.Handle("Get_Chunk", P($$"""{"chunkStreamHandle":"{{sh}}","chunkIndex":"2"}""")))["values"]!;
        Assert.Equal(12, v["data"]!.AsArray().Count);
        Assert.Equal("48", (string?)v["data"]![0]!["t"]);
        Assert.Equal("true", (string?)v["EOF"]);
    }

    [Theory]
    [InlineData("Get_Tab", """{"tabhandle":"1"}""", "invalid tabhandle 1")]
    [InlineData("Get_Tab", """{}""", "invalid tabhandle")]
    [InlineData("Get_Tab", null, "invalid tabhandle")]
    [InlineData("Get_TabResults", """{"tabhandle":"abc"}""", "invalid tabhandle")]
    [InlineData("Get_ColorPreset", """{"ColorPresetId":9}""", "invalid ColorPresetId")]
    [InlineData("Load_File", """{}""", "filepath missing")]
    [InlineData("Get_Nope", null, "unknown command, class or method")]
    [InlineData("Get_Chunk", """{}""", "invalid chunk stream handle")]
    [InlineData("Close_ChunkStream", null, "invalid chunk stream handle")]
    public async Task BadInput_IsErrorEchoingTheName(string name, string? payload, string message)
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var r = Result(await h.Handle(name, payload == null ? null : P(payload)));
        Assert.Equal("error", Status(r));
        Assert.Equal(name, (string?)r["command"]);
        Assert.Equal(message, Message(r));
    }

    [Fact]
    public async Task Names_AreCaseInsensitive_AndEchoedAsSent()
    {
        var (ws, h, _) = await Computed();
        using var __ = ws;
        var r = Result(await h.Handle("get_tabontop", null));
        Assert.Equal("success", Status(r));
        Assert.Equal("get_tabontop", (string?)r["command"]);
    }

    [Fact]
    public async Task ColorPresets_ListAndCurrent()
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);

        var list = Result(await h.Handle("Get_ColorPresets", P("{}")))["values"]!.AsArray();
        Assert.Equal(2, list.Count);
        Assert.Equal("1", (string?)list[1]!["ColorPresetId"]);
        Assert.Equal("DefaultDark", (string?)list[1]!["ColorPresetName"]);

        var cur = Result(await h.Handle("Get_ColorPreset", P("""{"ColorPresetId":-1}""")))["values"]!;
        Assert.Equal(new[] { "Name", "ColoredTabPanel", "ColoredScrollbars", "ColoredWindowBg", "ColorValues" }, cur.AsObject().Select(kv => kv.Key));
        Assert.Equal("DefaultDark", (string?)cur["Name"]);
        Assert.Equal("true", (string?)cur["ColoredTabPanel"]);
        Assert.Equal(ColorPresets.Default().All[1].Values.First(kv => kv.Key == "color_bar_bg").Value,
            (string?)cur["ColorValues"]!["color_bar_bg"]);
        Assert.Equal("Default", (string?)Result(await h.Handle("Get_ColorPreset", P("""{"ColorPresetId":"0"}""")))["values"]!["Name"]);
    }

    [SampleFact]
    public async Task LoadFile_RunsThroughInvoke_AndPutsTheTabOnTop()
    {
        using var ws = Fakes.Workspace();
        int invoked = 0;
        var h = new CommandHandler(ws, ColorPresets.Default(), a => { invoked++; a(); return Task.CompletedTask; });
        var path = Refs.LoadPath(Refs.Names().First()[0].ToString()!).Replace('\\', '/');

        var r = Result(await h.Handle("Load_File", P(new JsonObject { ["filepath"] = path }.ToJsonString())));

        Assert.Equal("success", Status(r));
        Assert.Null(r["values"]);
        Assert.Equal(1, invoked);
        Assert.Equal(Path.GetFullPath(path), Path.GetFullPath(ws.OnTop!.Path!));
    }

    [Fact]
    public async Task LoadFile_MissingFile_IsError()
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var r = Result(await h.Handle("Load_File", P("""{"filepath":"/nope/missing.grtload"}""")));
        Assert.Equal("error", Status(r));
        Assert.Empty(ws.Documents);
    }

    /// <summary>A network or device path is refused before any file check: on Windows, touching \\server\share
    /// sends the user's login hash to that server.</summary>
    [Theory]
    [InlineData(@"\\evil\share\x.grtload")]
    [InlineData("//evil/share/x.grtload")]
    [InlineData(@"\\?\UNC\evil\share\x.grtload")]
    [InlineData(@"\\.\pipe\x.grtload")]
    public async Task LoadFile_NetworkOrDevicePath_IsRefused(string path)
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var r = Result(await h.Handle("Load_File", P(new JsonObject { ["filepath"] = path }.ToJsonString())));
        Assert.Equal("error", Status(r));
        Assert.Contains("network", r.ToJsonString());
        Assert.Empty(ws.Documents);
    }

    /// <summary>Review3 M3: the App runs Handle on the UI thread, so the existence check (which can stall on a dead network
    /// share) runs on the thread pool, not on the caller's thread.</summary>
    [Fact]
    public async Task LoadFile_ChecksTheFileOffTheCallersThread()
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        bool? onPool = null;
        h.FileExists = _ => { onPool = Thread.CurrentThread.IsThreadPoolThread; return false; };
        Task<byte[]>? reply = null;
        var t = new Thread(() => reply = h.Handle("Load_File", P("""{"filepath":"/nope/missing.grtload"}""")));
        t.Start();
        t.Join();
        var r = Result(await reply!);
        Assert.Equal("error", Status(r));
        Assert.StartsWith("file not found", Message(r));
        Assert.True(onPool);
    }

    static string SampleLoad() => Refs.LoadPath(Refs.Names().First()[0].ToString()!);

    static async Task<JsonObject> LoadFile(CommandHandler h, string path) =>
        Result(await h.Handle("Load_File", P(new JsonObject { ["filepath"] = path }.ToJsonString())));

    /// <summary>GRT's Load_File loads a "grtload-Datei" only (doku plugin-api-cmd-load_file).</summary>
    [SampleFact]
    public async Task LoadFile_NotAGrtload_IsError()
    {
        using var ws = Fakes.Workspace();
        using var dir = new TempDir();
        var path = dir.File("load.xml", File.ReadAllText(SampleLoad()));
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);

        var r = await LoadFile(h, path);

        Assert.Equal("error", Status(r));
        Assert.Equal("Load_File", (string?)r["command"]);
        Assert.Equal($"not a .grtload or .gmpload file: {Path.GetFullPath(path)}", Message(r));
        Assert.Empty(ws.Documents);
    }

    [SampleFact]
    public async Task LoadFile_ExtensionIsCaseInsensitive()
    {
        using var ws = Fakes.Workspace();
        using var dir = new TempDir();
        var path = dir.File("LOAD.GRTLOAD", File.ReadAllText(SampleLoad()));
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);

        Assert.Equal("success", Status(await LoadFile(h, path)));
        Assert.Single(ws.Documents);
    }

    [SampleFact]
    public async Task LoadFile_TakesAGmpload()
    {
        using var ws = Fakes.Workspace();
        using var dir = new TempDir();
        var path = dir.File("load.gmpload", File.ReadAllText(SampleLoad()));
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);

        Assert.Equal("success", Status(await LoadFile(h, path)));
        Assert.Single(ws.Documents);
    }

    /// <summary>A relative path is made full before anything else, and errors name the full path.</summary>
    [SampleFact]
    public async Task LoadFile_RelativePath_ResolvesToFull()
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var full = Path.GetFullPath(SampleLoad());
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, full);
        Assert.False(Path.IsPathRooted(relative));

        Assert.Equal("success", Status(await LoadFile(h, relative)));
        Assert.Equal(full, ws.OnTop!.Path);

        var missing = await LoadFile(h, "nope/missing.grtload");
        Assert.Equal($"file not found: {Path.GetFullPath("nope/missing.grtload")}", Message(missing));
    }

    /// <summary>A DTD is refused, so no entity is ever expanded (no billion laughs, no external entities).</summary>
    [SampleFact]
    public async Task LoadFile_WithDtd_IsRejected_EntitiesNotExpanded()
    {
        using var ws = Fakes.Workspace();
        using var dir = new TempDir();
        var xml = File.ReadAllText(SampleLoad());
        int body = xml.IndexOf("?>", StringComparison.Ordinal) + 2;
        xml = xml[..body] + "\n<!DOCTYPE GordonsReloadingTool [<!ENTITY e \"EXPANDED\">]>" + xml[body..];
        xml = System.Text.RegularExpressions.Regex.Replace(xml, "<title>[^<]*</title>", "<title>&e;</title>");
        Assert.Contains("&e;", xml);
        var path = dir.File("dtd.grtload", xml);
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);

        var r = await LoadFile(h, path);

        Assert.Equal("error", Status(r));
        Assert.Empty(ws.Documents);
    }
}
