// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Text.Json.Nodes;
using Grt.Core;
using Xunit;

namespace Grt.PluginHost.Tests;

/// <summary>Get_TabData and Get_WindowSize against the GRT capture in validation/ipc-commands.json. Load 006 is the
/// same caliber and bullet as the captured tab.</summary>
public class TabDataTests
{
    const string Load = "006 Brux-01 284 Shehane 180 H4831sc-Lapua 8.5T";

    static JsonObject Result(byte[] reply) => (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(reply))!["Result"]!;
    static JsonObject P(string json) => (JsonObject)JsonNode.Parse(json)!;

    static JsonObject Captured(string label) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Refs.Root, "validation", "ipc-commands.json")))!.AsArray()
            .Select(e => e!.AsObject()).First(e => (string?)e["sent"] == label)["messages"]![0]!["Result"]!.AsObject();

    static async Task<JsonObject> TabData(Workspace ws, LoadDocument doc)
    {
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var r = Result(await h.Handle("Get_TabData", P($$"""{"tabhandle":"{{doc.Handle}}"}""")));
        Assert.Equal("success", (string?)r["status"]);
        var v = r["values"]!.AsObject();
        Assert.Equal(doc.Handle.ToString(), (string?)v["tabhandle"]);
        return v["data"]!.AsObject();
    }

    [SampleFact]
    public async Task Sections_HaveGrtsKeysInGrtsOrder()
    {
        using var ws = Fakes.Workspace();
        var data = await TabData(ws, ws.Open(Refs.LoadPath(Load)));
        var grt = Captured("Get_TabData")["values"]!["data"]!.AsObject();
        Assert.Equal(grt.Select(kv => kv.Key), data.Select(kv => kv.Key));
        foreach (var (section, keys) in grt)
            Assert.Equal(keys!.AsObject().Select(kv => kv.Key), data[section]!.AsObject().Select(kv => kv.Key));
    }

    [SampleFact]
    public async Task Caliberspec_MatchesGrt()
    {
        using var ws = Fakes.Workspace();
        var spec = (await TabData(ws, ws.Open(Refs.LoadPath(Load))))["caliberspec"]!.AsObject();
        var grt = Captured("Get_TabData")["values"]!["data"]!["caliberspec"]!.AsObject();
        foreach (var (k, v) in grt)
            if (k != "cdate")   // the file was saved after the capture
                Assert.True((string?)v == (string?)spec[k], $"{k}: GRT {v}, ours {spec[k]}");
    }

    [SampleTheory]
    [InlineData("caliber", "CaliberName", ".284%20Shehane%2FKMR")]
    [InlineData("caliber", "oal", "0.084328 m")]
    [InlineData("caliber", "caselenL2", "0.0479 m")]
    [InlineData("caliber", "casevol", "0.00000453206885 m³")]
    [InlineData("caliber", "sebert", "0.4")]
    [InlineData("caliber", "shotshell", "false")]
    [InlineData("gun", "GunName", "")]
    [InlineData("gun", "xe", "0.8001 m")]
    [InlineData("gun", "xeEff", "0.7544308 m")]
    [InlineData("gun", "twistlen", "215.89999999999998 mm")]
    [InlineData("gun", "gjump", "0.0 m")]
    [InlineData("projectile", "BulletName", "Berger%2C%20Hybrid%20Target%2028407%20Current%20Lot%2C%200.284%2C%20180.00%20grain")]
    [InlineData("projectile", "descr", "")]
    [InlineData("projectile", "mp", "0.01166380379996 kg")]
    [InlineData("projectile", "gdepthmax", "0.0 mm")]
    [InlineData("projectile", "gsd", "0.22414863181655 g/mm²")]
    [InlineData("projectile", "gTailType", "2")]
    [InlineData("propellant", "pname", "H4831")]
    [InlineData("propellant", "Qex", "3850.0 kJ/kg")]
    [InlineData("propellant", "eta", "1.0 cm³/g")]
    [InlineData("propellant", "pt", "21.11111111111111 °C")]
    [InlineData("propellant", "mc", "0.00376481667099 kg")]
    [InlineData("propellant", "laddercnt", "5")]
    public async Task Values_AreGrtStrings(string section, string key, string expected)
    {
        using var ws = Fakes.Workspace();
        var data = await TabData(ws, ws.Open(Refs.LoadPath(Load)));
        Assert.Equal(expected, (string?)data[section]![key]);
    }

    [SampleFact]
    public async Task Vb_IsTheSeatedCaseVolume()
    {
        using var ws = Fakes.Workspace();
        var doc = ws.Open(Refs.LoadPath(Load));
        var (w, _) = doc.ToEngineInputs();
        var vb = Grt.Engine.Geometry.VbSeated(w.casevol, w.Dbul, w.gdepth, w.gtaildiaA, w.gtaildiaB, w.gtailh, w.gtailtype);
        var s = (string)(await TabData(ws, doc))["caliber"]!["Vb"]!;
        Assert.EndsWith(" m³", s);
        Assert.Equal(vb, double.Parse(s[..^3], System.Globalization.CultureInfo.InvariantCulture), 5e-15);   // 14 decimals, as GRT
    }

    [SampleFact]
    public async Task Edits_ShowUp()
    {
        using var ws = Fakes.Workspace();
        var doc = ws.Open(Refs.LoadPath(Load));
        doc.SetNumber("propellant", "mc", 4);
        doc.Set("gun", "GunName", "My Rifle/1");
        var data = await TabData(ws, doc);
        Assert.Equal("0.004 kg", (string?)data["propellant"]!["mc"]);
        Assert.Equal("My%20Rifle%2F1", (string?)data["gun"]!["GunName"]);
    }

    /// <summary>GMP's CBTO and BBTO (not GRT's): in metres like the other lengths, only when entered, so a load
    /// without them sends GRT's keys alone.</summary>
    [SampleFact]
    public async Task CbtoBbto_OnlyWhenEntered()
    {
        using var ws = Fakes.Workspace();
        var doc = ws.Open(Refs.LoadPath(Load));
        var before = (await TabData(ws, doc))["projectile"]!.AsObject();
        Assert.False(before.ContainsKey("cbto"));
        Assert.False(before.ContainsKey("bbto"));
        doc.SetNumber("projectile", "cbto", 56.5);
        var after = (await TabData(ws, doc))["projectile"]!.AsObject();
        Assert.Equal("0.0565 m", (string?)after["cbto"]);
        Assert.False(after.ContainsKey("bbto"));
        doc.SetNumber("projectile", "bbto", 25.4);
        Assert.Equal("0.0254 m", (string?)(await TabData(ws, doc))["projectile"]!["bbto"]);
    }

    [Theory]
    [InlineData("""{"tabhandle":"1"}""", "invalid tabhandle 1")]
    [InlineData("""{}""", "invalid tab handle")]
    [InlineData(null, "invalid tab handle")]
    public async Task GetTabData_BadHandle_IsGrtsError(string? payload, string message)
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var r = Result(await h.Handle("Get_TabData", payload == null ? null : P(payload)));
        Assert.Equal("error", (string?)r["status"]);
        Assert.Equal(message, (string?)r["message"]);
    }

    [SampleFact]
    public async Task GetWindowSize_HasGrtsKeys()
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline, 77, () => (-5, 10, 800, 600));
        var v = Result(await h.Handle("Get_WindowSize", null))["values"]!.AsObject();
        Assert.Equal(Captured("Get_WindowSize null")["values"]!.AsObject().Select(kv => kv.Key), v.Select(kv => kv.Key));
        Assert.Equal(new[] { "77", "-5", "10", "800", "600" }, v.Select(kv => (string?)kv.Value));
    }

    [Fact]
    public async Task GetWindowSize_WithoutAWindow_IsZero()
    {
        using var ws = Fakes.Workspace();
        var h = new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline);
        var v = Result(await h.Handle("Get_WindowSize", P("{}")))["values"]!.AsObject();
        Assert.Equal(new[] { "0", "0", "0", "0", "0" }, v.Select(kv => (string?)kv.Value));
    }
}
