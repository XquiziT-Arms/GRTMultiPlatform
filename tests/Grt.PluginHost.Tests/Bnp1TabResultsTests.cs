// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Text.Json.Nodes;
using Grt.Core;
using Xunit;

namespace Grt.PluginHost.Tests;

/// <summary>Get_TabResults says "model" for a BNP1 result; a GRT result's reply is as before (no such key).</summary>
public class Bnp1TabResultsTests
{
    static JsonObject Values(byte[] reply) => (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(reply))!["Result"]!["values"]!;

    static async Task<JsonObject> TabResults(string label)
    {
        using var ws = new Workspace(Fakes.S, TimeSpan.FromMilliseconds(30), (x, s) =>
        {
            var o = Fakes.Points(30)(x, s);
            o.Main.ModelLabel = label;
            return o;
        });
        var computed = Fakes.NextComputed(ws);
        var doc = ws.New();
        await Fakes.Within(computed);
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        return Values(await h.Handle("Get_TabResults", (JsonObject)JsonNode.Parse($$"""{"tabhandle":"{{doc.Handle}}"}""")!));
    }

    [Fact]
    public async Task Bnp1Result_HasModel()
    {
        var v = await TabResults("BNP1 model, Ba seeded from GRT");
        Assert.Equal("BNP1 model, Ba seeded from GRT", (string?)v["model"]);
        Assert.Equal(new[] { "tabhandle", "chunked", "chunkStreamHandle", "chunkCount", "data", "model" }, v.Select(kv => kv.Key));
    }

    [Fact]
    public async Task GrtResult_HasNoModel()
    {
        var v = await TabResults("");
        Assert.Equal(new[] { "tabhandle", "chunked", "chunkStreamHandle", "chunkCount", "data" }, v.Select(kv => kv.Key));
    }
}
