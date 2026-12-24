// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.Views;
using System.Xml.Linq;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Compare with GRT: in BNP1 mode the main result also carries GRT's answer, drawn dashed on the chart and
/// listed in a GRT column; each ladder step carries GRT's answer at its charge. Tools never run GRT twice.</summary>
[Collection("IconSet")]
public sealed class Bnp1CompareTests : IDisposable
{
    // the load's own Ba, so BNP1 gives numbers (a made-up Ba may not)
    static Settings Bnp1(bool compare = false) => new()
    {
        Model = InteriorModel.Bnp1, CompareGrt = compare,
        Bnp1Powder = d => new Bnp1Powder(Bnp1Base.Single, GrtLoad.Parse(d).P.Ba),
    };
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); }

    static XDocument Load() => XDocument.Load(Samples.Load(Samples.Ladder));

    [SampleFact]
    public void Compare_OffByDefault_NoGrtResult()
    {
        Assert.False(new Settings().CompareGrt);
        var o = LadderDriver.Compute(Load(), Bnp1());
        Assert.Null(o.Compare);
    }

    [SampleFact]
    public void Compare_On_FillsCompareWithGrtResult_MainStaysBnp1()
    {
        var o = LadderDriver.Compute(Load(), Bnp1(true));
        Assert.NotNull(o.Compare);
        Assert.Equal("", o.Compare!.ModelLabel);
        Assert.Equal("BNP1 model", o.Main.ModelLabel);
        Assert.Equal(LadderDriver.Compute(Load(), new Settings()).Main.MaxPressure, o.Compare.MaxPressure);
        Assert.Equal(LadderDriver.Compute(Load(), Bnp1()).Main.MaxPressure, o.Main.MaxPressure);
    }

    [SampleFact]
    public void Compare_IgnoredInGrtMode()
    {
        var o = LadderDriver.Compute(Load(), new Settings { CompareGrt = true });
        Assert.Null(o.Compare);
    }

    [SampleFact]
    public void Compare_EveryLadderStep_HasGrtsResultAtItsCharge()
    {
        // Ctrl+Shift+B compared only the ladder's top charge (the load); now every step is compared
        var doc = Load();
        var o = LadderDriver.Compute(doc, Bnp1(true));
        Assert.NotEmpty(o.Steps);
        foreach (var s in o.Steps)
        {
            Assert.Equal("BNP1 model", s.Result.ModelLabel);
            Assert.NotNull(s.Compare);
            Assert.Equal("", s.Compare!.ModelLabel);
            Assert.Equal(LadderDriver.RunAt(doc, new Settings(), s.ChargeKg).MaxPressure, s.Compare.MaxPressure);
            Assert.Equal(LadderDriver.RunAt(doc, Bnp1(), s.ChargeKg).MaxPressure, s.Result.MaxPressure);
        }
        Assert.All(LadderDriver.Compute(doc, Bnp1()).Steps, s => Assert.Null(s.Compare));   // compare off
        Assert.All(LadderDriver.Compute(doc, new Settings { CompareGrt = true }).Steps, s => Assert.Null(s.Compare));   // GRT mode
    }

    [SampleFact]
    public void Compare_LadderStepShown_ChartDrawsGrtCurveForThatStep()
    {
        var o = LadderDriver.Compute(Load(), Bnp1(true));
        var step = o.Steps[^1];
        var grt = Assert.Single(ChartSeries.Build(o, UnitSet.Metric, ChartAxis.Travel, step.Index), c => c.IsCompare);
        Assert.Equal(step.Compare!.Points.Count, grt.X.Length);
        Assert.Equal(step.Compare.Points[^1].velocity, grt.Velocity[^1], 1e-9);
    }

    [SampleFact]
    public async Task Compare_DocumentViewModel_LadderStepSelected_ShowsThatStepsGrtColumnAndCurve()
    {
        var ws = new Workspace(Bnp1(true), TimeSpan.FromMilliseconds(20));
        _own.Add(ws);
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        var vm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(vm);
        for (int i = 0; i < 500 && vm.Curves.Count == 0; i++) await Task.Delay(20);
        var o = LadderDriver.Compute(doc.Snapshot(), Bnp1(true));
        var step = o.Steps[^1];
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == step.Index);
        Assert.Contains(vm.Curves, c => c.IsCompare && c.X.Length == step.Compare!.Points.Count);
        var u = ws.Units;
        var row = Assert.Single(vm.Summary, r => r.Label.StartsWith("Gordon's ") && r.Kind == ResultKind.Velocity);
        Assert.Equal(ResultView.Value("muzzlevelocity", step.Compare!, u), row.Value);
        Assert.NotEqual(ResultView.Value("muzzlevelocity", o.Compare!, u), row.Value);   // not the load's
    }

    [SampleFact]
    public void Compare_GrtSideInvalid_CompareIsNull_Bnp1ResultStays()
    {
        var doc = Load();
        var o = LadderDriver.Compute(doc, Bnp1(true));
        Assert.NotNull(o.Compare);
        // a GRT side that cannot run: RunBoth reports an invalid result, the driver drops it
        var (bnp1, grt) = Interior.RunBoth(doc, Bnp1(true), (_, _) => throw new InvalidOperationException("boom"));
        Assert.False(ResultView.HasNumbers(grt));
        Assert.True(ResultView.HasNumbers(bnp1), $"{bnp1.invalidData} {bnp1.invalidPressure} {bnp1.invalidPropellant} {bnp1.MaxPressure}");
        var broken = LadderDriver.Compute(doc, Bnp1(true), (_, _) => throw new InvalidOperationException("boom"));
        Assert.Null(broken.Compare);
        Assert.True(ResultView.HasNumbers(broken.Main));
    }

    [SampleFact]
    public void Compare_On_ChartHasDashedGrtSeries()
    {
        var o = LadderDriver.Compute(Load(), Bnp1(true));
        var curves = ChartSeries.Build(o, UnitSet.Metric, ChartAxis.Travel);
        var grt = Assert.Single(curves, c => c.IsCompare);
        Assert.Equal("Gordon's", grt.Label);
        Assert.False(grt.IsMain);
        Assert.Equal(o.Compare!.Points.Count, grt.X.Length);
        Assert.Equal(o.Compare.Points[^1].velocity, grt.Velocity[^1], 1e-9);
        Assert.True(curves[^1].IsMain);   // the load stays the last (top) curve
        Assert.Equal(o.Main.Points.Count, curves[^1].X.Length);
        Assert.DoesNotContain(ChartSeries.Build(LadderDriver.Compute(Load(), Bnp1()), UnitSet.Metric, ChartAxis.Travel), c => c.IsCompare);
    }

    [SampleFact]
    public void Compare_On_TableHasGrtColumn_PeakSpeedBurnout_SameFormatting()
    {
        var o = LadderDriver.Compute(Load(), Bnp1(true));
        var u = UnitSet.Metric;
        var rows = ResultView.CompareRows(o.Compare!, u, column: 2);
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r => Assert.Equal(2, r.Column));
        Assert.All(rows, r => Assert.StartsWith("Gordon's ", r.Label));
        Assert.Equal(ResultView.Value("maxpressure", o.Compare!, u), rows[0].Value);
        Assert.Equal(ResultView.Value("muzzlevelocity", o.Compare!, u), rows[1].Value);
        Assert.Equal(ResultView.Value("burnratio", o.Compare!, u), rows[2].Value);
        Assert.Equal([ResultKind.Pressure, ResultKind.Velocity, ResultKind.Plain], rows.Select(r => r.Kind));
    }

    [SampleFact]
    public async Task Compare_DocumentViewModel_ShowsColumnAndCurve_OnlyWhenOn()
    {
        foreach (var on in new[] { false, true })
        {
            var ws = new Workspace(Bnp1(on), TimeSpan.FromMilliseconds(20));
            _own.Add(ws);
            var doc = ws.Open(Samples.Load(Samples.Ladder));
            var vm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
            _own.Add(vm);
            for (int i = 0; i < 500 && vm.Curves.Count == 0; i++) await Task.Delay(20);
            Assert.NotEmpty(vm.Curves);
            Assert.Equal(on, vm.Curves.Any(c => c.IsCompare));
            Assert.Equal(on, vm.Summary.Any(r => r.Label.StartsWith("Gordon's ")));
            Assert.Equal(on, vm.SummaryColumns.Count == 3);
        }
    }

    Workspace Ws() { var w = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20)); _own.Add(w); return w; }

    MainWindowViewModel Vm(Workspace ws, Bnp1PowderStore? store = null)
    {
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a()) { Bnp1Store = store };
        _own.Add(vm);
        return vm;
    }

    [Fact]
    public void Toggle_SetsSettings_OnlyChangesCompare_KeepsModel()
    {
        var ws = Ws();
        var vm = Vm(ws);
        vm.ModelPerTab = false;   // All load tabs: the workspace's settings
        Assert.False(vm.CompareGrt);
        vm.Bnp1Model = true;
        vm.ToggleCompareGrtCommand.Execute(null);
        Assert.True(vm.CompareGrt);
        Assert.True(ws.Settings.CompareGrt);
        Assert.Equal(InteriorModel.Bnp1, ws.Settings.Model);
        vm.Bnp1Model = false;   // the choice is kept, only ignored
        Assert.True(vm.CompareGrt);
        Assert.True(ws.Settings.CompareGrt);
        Assert.Equal(InteriorModel.Grt, ws.Settings.Model);
    }

    /// <summary>Initial pressure and Bullet resistance do nothing in the BNP1 model, so they grey out while it
    /// runs alone; GRT mode and Compare with GRT (whose GRT run reads them) keep them open.</summary>
    [SampleFact]
    public async Task Bnp1Mode_GreysInitialPressureAndBulletResistance_UnlessComparingWithGrt()
    {
        var vm = Vm(Ws());
        vm.ModelPerTab = false;   // All load tabs: the workspace's settings
        await vm.OpenPathAsync(Samples.First);
        var tab = Assert.Single(vm.Tabs);
        var fields = tab.Groups.SelectMany(g => g.Fields)
            .Where(f => f.Def is { Section: "caliber", Name: "ps" } or { Section: "projectile", Name: "gfriction" }).ToList();
        Assert.Equal(2, fields.Count);
        var other = tab.Groups.SelectMany(g => g.Fields).Single(f => f.Def is { Section: "projectile", Name: "mp" });
        Assert.All(fields, f => Assert.False(f.IsMuted));
        vm.Bnp1Model = true;
        Assert.All(fields, f => Assert.True(f.IsMuted));
        Assert.All(fields, f => Assert.Equal(Strings.Get("Field_Bnp1NotUsed"), f.Tip));
        Assert.False(other.IsMuted);
        vm.CompareGrt = true;
        Assert.All(fields, f => Assert.False(f.IsMuted));
        Assert.All(fields, f => Assert.Null(f.UnavailableTip));
        vm.CompareGrt = false;
        Assert.All(fields, f => Assert.True(f.IsMuted));
        await vm.OpenPathAsync(Samples.Load(Samples.Ladder));   // a tab opened while BNP1 mode is on
        Assert.All(vm.Tabs.Last().Groups.SelectMany(g => g.Fields)
                .Where(f => f.Def is { Section: "caliber", Name: "ps" } or { Section: "projectile", Name: "gfriction" }),
            f => Assert.True(f.IsMuted));
        vm.Bnp1Model = false;
        Assert.All(fields, f => Assert.False(f.IsMuted));
        Assert.All(fields, f => Assert.Null(f.UnavailableTip));
    }

    [Fact]
    public void Compare_IsNotKept_EveryStartIsOff()
    {
        var ws = Ws();
        var vm = Vm(ws);
        Assert.Null(vm.LastOpen().CompareGrt);
        vm.Bnp1Model = true;
        vm.CompareGrt = true;
        var saved = vm.LastOpen();
        Assert.Null(saved.CompareGrt);
        var vm2 = Vm(Ws());
        vm2.LoadDrawingFlags(saved with { Bnp1Model = true, CompareGrt = true });   // an older session
        Assert.False(vm2.CompareGrt);
        Assert.False(vm2.Bnp1Model);
        vm2.LoadDrawingFlags(new LastOpen([], 0));
        Assert.False(vm2.CompareGrt);
        Assert.False(vm2.Bnp1Model);
    }

    [Fact]
    public void Startup_CompareIsOff_EvenFromACompareSession()
    {
        var dir = Directory.CreateTempSubdirectory("grt-bnp1-").FullName;
        var store = Bnp1PowderStore.Load(Path.Combine(dir, "bnp1-powders.json"));
        var s = Bnp1Startup.Settings(new LastOpen([], 0, Bnp1Model: true, CompareGrt: true), store);
        Assert.False(s.CompareGrt);
        Assert.Equal(InteriorModel.Grt, s.Model);
        Assert.False(Bnp1Startup.Settings(new LastOpen([], 0, Bnp1Model: true), store).CompareGrt);
    }

    [Fact]
    public void Switch_IsSharedByAllWindows_AndKeepsOtherFlag()
    {
        var ws = Ws();
        var group = new MainWindows();
        var a = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), x => x(), group: group);
        var b = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), x => x(), group: group);
        _own.Add(a); _own.Add(b);
        a.ModelPerTab = false;   // All load tabs: the workspace's settings
        a.CompareGrt = true;
        Assert.True(b.CompareGrt);
        b.Bnp1Model = true;
        Assert.True(ws.Settings.CompareGrt);   // the two flags cannot drift apart
        Assert.Equal(InteriorModel.Bnp1, ws.Settings.Model);
    }

    [SampleFact]
    public async Task Compare_Bnp1Invalid_GrtValid_NoCompareData_StatusAndLabelStay()
    {
        var bad = Bnp1(true) with { Bnp1Powder = _ => new Bnp1Powder(Bnp1Base.Single, 1.0e-8) };   // a Ba BNP1 cannot burn
        var o = LadderDriver.Compute(Load(), bad);
        Assert.False(ResultView.HasNumbers(o.Main));
        Assert.True(ResultView.HasNumbers(LadderDriver.Compute(Load(), new Settings()).Main));
        Assert.Null(o.Compare);
        Assert.DoesNotContain(ChartSeries.Build(o, UnitSet.Metric, ChartAxis.Travel), c => c.IsCompare);

        var ws = new Workspace(bad, TimeSpan.FromMilliseconds(20));
        _own.Add(ws);
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        var vm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(vm);
        for (int i = 0; i < 500 && !vm.HasModelLabel; i++) await Task.Delay(20);
        for (int i = 0; i < 500 && vm.Messages.Count == 0; i++) await Task.Delay(20);
        Assert.Equal("Kolbe's model", vm.ModelLabel);
        Assert.NotEmpty(vm.Messages);
        Assert.Empty(vm.Summary);
        Assert.Empty(vm.Curves);
    }
}
