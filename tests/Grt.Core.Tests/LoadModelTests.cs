// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>With "Model applies to: This tab only" each load computes with its own model
/// (Workspace.SetModel) and keeps it in its .grtload (LoadModel), through Gordon's Reloading Tool by the GMP fields note.</summary>
public sealed class LoadModelTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "grt-test-" + Guid.NewGuid().ToString("N"));

    public LoadModelTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    [Fact]
    public void SetModel_OverlaysOneLoad_TheOthersKeepTheWorkspaces()
    {
        using var ws = new Workspace(new Settings { HalfNodes = true }, TimeSpan.Zero,
            (Func<XDocument, Settings, ComputeOutcome>)((_, _) => throw new InvalidOperationException("no compute")));
        var a = ws.New();
        var b = ws.New();
        ws.SetModel(b, new ModelChoice(InteriorModel.Bnp1, CompareGrt: true, Bnp1HeatLoss: 0.5, Bnp1Covolume: false));
        var sb = ws.SettingsOf(b);
        Assert.Equal(InteriorModel.Bnp1, sb.Model);
        Assert.True(sb.CompareGrt);
        Assert.Equal(0.5, sb.Bnp1HeatLoss);
        Assert.False(sb.Bnp1Covolume);
        Assert.True(sb.HalfNodes);   // the rest stays the workspace's
        Assert.Same(ws.Settings, ws.SettingsOf(a));
        Assert.Equal(InteriorModel.Grt, ws.Settings.Model);

        ws.UseSettings(ws.Settings with { HalfNodes = false });   // a shared change reaches the load with its own model
        Assert.False(ws.SettingsOf(b).HalfNodes);
        Assert.Equal(InteriorModel.Bnp1, ws.SettingsOf(b).Model);

        ws.SetModel(b, null);
        Assert.Same(ws.Settings, ws.SettingsOf(b));
        Assert.Null(ws.ModelOf(b));
    }

    [SampleFact]
    public void LoadModel_SavedAndOpened_ThroughGordonsReloadingTool()
    {
        var doc = GrtLoadFile.Open(Write("load.grtload"));
        Assert.Null(LoadModel.Read(doc.Snapshot()));
        var m = new ModelChoice(InteriorModel.Bnp1, false, 0.25, false);
        Assert.True(LoadModel.WriteQuiet(doc, m));
        Assert.False(LoadModel.WriteQuiet(doc, m));   // already there
        Assert.False(doc.Changed);
        Assert.Equal(m, LoadModel.Read(doc.Snapshot()));

        var path = Path.Combine(dir, "saved.grtload");
        GrtLoadFile.Save(doc, path);
        var x = XDocument.Load(path);
        var note = x.Descendants("note").Single(n => Uri.UnescapeDataString((string?)n.Attribute("title") ?? "") == GmpFields.NoteTitle);
        Assert.Contains("Load's model: kolbe", Uri.UnescapeDataString((string?)note.Attribute("text") ?? ""));
        x.Descendants("input").Where(i => ((string?)i.Attribute("name"))?.StartsWith("gmp", StringComparison.Ordinal) == true).Remove();
        x.Save(path);   // as Gordon's Reloading Tool saves it

        var opened = GrtLoadFile.Open(path);
        Assert.Equal(m, LoadModel.Read(opened.Snapshot()));
    }

    [SampleFact]
    public void LoadModel_IsNoEngineInput_GordonsResultsAreBitForBit()
    {
        var doc = GrtLoadFile.Open(Write("bits.grtload"));
        var before = LadderDriver.Compute(doc.Snapshot(), new Settings());
        LoadModel.WriteQuiet(doc, new ModelChoice(InteriorModel.Bnp1));
        var after = LadderDriver.Compute(doc.Snapshot(), new Settings());
        Assert.Equal(BitConverter.DoubleToInt64Bits(before.Main.MuzzleVelocity), BitConverter.DoubleToInt64Bits(after.Main.MuzzleVelocity));
    }

    [SampleFact]
    public void LoadModel_ReadsNothingFromJunk()
    {
        var doc = GrtLoadFile.Open(Write("junk.grtload"));
        doc.Set(LoadModel.Section, LoadModel.ModelName, "other", "", "string");
        Assert.Null(LoadModel.Read(doc.Snapshot()));
        doc.Set(LoadModel.Section, LoadModel.ModelName, "grt", "", "string");
        doc.Set(LoadModel.Section, LoadModel.HeatLossName, "7", "", "decimal");
        Assert.Equal(new ModelChoice(InteriorModel.Grt), LoadModel.Read(doc.Snapshot()));   // a heat loss off 0..1 is 1
    }

    string Write(string name)
    {
        var path = Path.Combine(dir, name);
        GrtLoadFile.Write(XDocument.Load(Repo.Load("006 ")), path);
        return path;
    }
}
