// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Screens, wording, units and display; no change to the maths.</summary>
public sealed class GuiScreensTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    public void Dispose() { _ws.Dispose(); _noDb.Dispose(); }

    DocumentViewModel Vm(LoadDocument doc) => new(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());

    static FieldViewModel Field(DocumentViewModel vm, string section, string name) =>
        vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == section && f.Def.Name == name);

    /// <summary>N1: the results header's optimal barrel time takes the OBT tool's "Include half-nodes" from the
    /// session, on unless saved off, as GRT's OBTHalfNodes.</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Startup_TakesHalfNodesFromTheSession_MissingIsOn(bool? saved, bool expected)
    {
        Assert.Equal(expected, Bnp1Startup.HalfNodes(new LastOpen([], 0, ObtHalfNodes: saved)));
    }

    /// <summary>N1: ticking "Include half-nodes" in the OBT tool changes the setting the results use, so the header
    /// picks its node from the same list as the tool.</summary>
    [Fact]
    public void ObtHalfNodes_Toggle_ReachesTheSolverSettings()
    {
        _ws.UseSettings(_ws.Settings with { HalfNodes = true });
        var vm = Vm(_ws.New());
        var obt = vm.NewObt(new ObtPrefs());
        obt.HalfNodes = false;
        Assert.False(_ws.Settings.HalfNodes);
        obt.HalfNodes = true;
        Assert.True(_ws.Settings.HalfNodes);
    }

    /// <summary>U5: inch fields show 4 decimals as GRT does (2.8601, 0.1299), not 3 with the rest cut.</summary>
    [Fact]
    public void InchFields_ShowFourDecimals()
    {
        var vm = Vm(_ws.New());
        vm.IsImperial = true;
        var caselen = Field(vm, "caliber", "oal");
        caselen.Text = "2.8601";
        Assert.Equal("2.8601", caselen.Text);
        var tail = Field(vm, "projectile", "gtailh");
        tail.Text = "0.1299";
        Assert.Equal("0.1299", tail.Text);
        vm.IsImperial = false;
        Assert.Equal("72.65", caselen.Text);   // mm keep 2
    }

    /// <summary>Case volume in g H2O shows 4 decimals: 3.5651 stayed 3.5651, not 3.57 (grain H2O keeps 2).</summary>
    [Fact]
    public void CaseVolumeInGramsOfWater_ShowsFourDecimals()
    {
        var vm = Vm(_ws.New());
        _ws.SetUnits(UnitSet.Metric.With("casevol", UnitCatalog.GramH2O));
        var casevol = Field(vm, "caliber", "casevol");
        casevol.Text = "3.5651";
        Assert.Equal("3.5651", casevol.Text);
        _ws.SetUnits(UnitSet.Metric.With("casevol", UnitCatalog.GrainH2O));
        Assert.Equal("55.02", casevol.Text);
    }

    /// <summary>U4: switching units changes no load (units are an app preference, as in Gordon's Reloading Tool), so
    /// Refresh straight after reloads without asking about changes.</summary>
    [SampleFact]
    public async Task UnitSwitch_LeavesTheLoadUnchanged_RefreshDoesNotAsk()
    {
        var dir = Directory.CreateTempSubdirectory("grt244-").FullName;
        try
        {
            var path = Path.Combine(dir, "load.grtload");
            File.Copy(Samples.First, path);
            var dialogs = new FakeDialogs();
            using var vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), dialogs, a => a());
            await vm.OpenPathAsync(path);
            var doc = vm.Selected!.Document;
            vm.UseImperialCommand.Execute(null);
            vm.UseMetricCommand.Execute(null);
            Assert.False(doc.Changed);
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Empty(dialogs.Asked);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    /// <summary>U9: Choose a projectile's diameter filter line in the load's unit: inches on an inch load.</summary>
    [Fact]
    public void ProjectileFilterLine_InTheLoadsDiameterUnit()
    {
        var tmp = Directory.CreateTempSubdirectory("grt244-").FullName;
        using var user = new TempUserDb();
        try
        {
            using var db = ReloadingDb.Open(GrtTestDb.Create(tmp,
                "INSERT INTO projectile(id,mname,pname,lotid,caliber,gdia,glen,gmass,mode) VALUES(7,'Sierra','MatchKing','','.338',8.59,40,200,'');"));
            var units = UnitSet.Imperial;
            var vm = DbPickerViewModel.Create(db, user.Db, "projectile", new FakeDialogs(), () => units);
            vm.DiameterFilter = 8.59;
            Assert.Equal("Only projectiles with ∅ 0.3382 in (±0.0012 in)", vm.DiameterFilterText);
            units = UnitSet.Metric;
            Assert.Equal("Only projectiles with ∅ 8.59 mm (±0.03 mm)", vm.DiameterFilterText);
        }
        finally { Directory.Delete(tmp, recursive: true); }
    }

    /// <summary>U8: the chooser's details write units as the panel does: "in²", not "in2".</summary>
    [Fact]
    public void ChooserDetails_WriteSuperscriptUnits()
    {
        var vm = Vm(_ws.New());
        vm.IsImperial = true;
        var aeff = Field(vm, "caliber", "Aeff");
        aeff.Text = "0.0882";
        Assert.Equal("0.0882 in²", DetailRow.From(aeff).Value);
    }

    /// <summary>R1: the report and help windows' text buttons show "Back", not "_Back": the label is an AccessText.</summary>
    [AvaloniaFact]
    public void ToolbarTextButtons_ShowNoAccessKeyUnderscore()
    {
        Help.Install(new FakeDialogs());
        var w = Help.Open("doku:start");
        var back = w.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == Strings.Get("Report_Back"));
        Assert.IsType<AccessText>(back);
        w.Close();
    }

    /// <summary>R4: the chart inside the report is a picture, as in GRT: no hover crosshair or readout on it.</summary>
    [AvaloniaFact]
    public void ReportChart_HasNoHoverReadout()
    {
        var vm = Vm(_ws.New());
        var chart = Assert.IsType<ChartView>(ReportImages.Create(
            new DokuImage("result.diagram.png", null, null, null, DokuAlign.None, ""), vm, 900));
        Assert.False(chart.Hover);
        Assert.True(new ChartView().Hover);   // the results column's chart keeps it
    }
}
