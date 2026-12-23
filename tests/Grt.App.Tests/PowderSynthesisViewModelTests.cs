// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Parametric powder search on sample load 006.</summary>
public class PowderSynthesisViewModelTests
{
    static readonly Settings S = new();
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(S, TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly FakeDialogs Dialogs = new();

        public Fx(UnitSet? units = null)
        {
            Doc = Ws.Open(Samples.Load(Samples.Ladder));
            Ws.SetUnits(units ?? UnitSet.Metric);
        }

        /// <summary>The load's own powder as a DB row, with some columns changed.</summary>
        public PowderRow Own(params (string Column, string Value)[] change)
        {
            var cols = DbEntry.FromLoad("propellant", Doc).ToDictionary(c => c.Column, c => c.Value, StringComparer.OrdinalIgnoreCase);
            foreach (var c in new[] { "Br", "Bp", "Brp" }) cols[c] = "";   // computed from the constants, as OfLoad
            foreach (var (c, v) in change) cols[c] = v;
            return PowderSearch.Rows([cols], []).Single();
        }

        public readonly PowderSynthesisPrefs Prefs = new();
        public PowderSynthesisViewModel Vm(params PowderRow[] rows) => new(Doc, () => Ws.Units, S, rows, Dialogs, Prefs);

        public void Dispose() => Ws.Dispose();
    }

    static string Num(double v) => v.ToString("0.###", Inv);

    // ---- opening --------------------------------------------------------------------------------------------

    [SampleFact]
    public void Opens_FileName_AndTheLoadsPowderFactor()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        Assert.Equal(Samples.Ladder + ".grtload", vm.FileName);
        Assert.Equal(PowderFactor.Combined, vm.Factor);
        Assert.Equal(PowderSearch.OfLoad(fx.Doc).Brp.ToString("0.0000", Inv), vm.LoadFactorText);
        vm.Factor = PowderFactor.Brisance;
        Assert.Equal(PowderSearch.OfLoad(fx.Doc).Br.ToString("0.0000", Inv), vm.LoadFactorText);
        Assert.Empty(vm.Powders);
        Assert.Empty(vm.Results);
    }

    /// <summary>The target rows use the result units (the per-key pressure and velocity units GRT converts with),
    /// not the unit system's defaults.</summary>
    [SampleFact]
    public void Targets_UseTheResultUnits()
    {
        using var fx = new Fx(UnitSet.Metric.CycleResult(Quantity.Pressure).CycleResult(Quantity.Velocity));
        var vm = fx.Vm(fx.Own());
        Assert.Equal(("psi", "ft/s"), (vm.P.Unit, vm.V.Unit));
        vm.P.Enabled = vm.V.Enabled = true;
        vm.P.TargetText = "50000";
        vm.V.TargetText = "2800";
        Assert.Equal(50000 * UnitCatalog.Psi.Factor, vm.P.Band().Target, 6);
        Assert.Equal(2800 * UnitCatalog.FootPerSecond.Factor, vm.V.Band().Target, 6);
    }

    // ---- via powder data -----------------------------------------------------------------------------------

    [SampleFact]
    public void Find_ListsPowdersNearTheLoads_ThenAddPutsOneOnTheShotList()
    {
        using var fx = new Fx();
        var own = fx.Own();
        var far = fx.Own(("pname", "Far"), ("Ba", "9.9"));
        var vm = fx.Vm(own, far);
        vm.ToleranceText = "10";
        vm.FindCommand.Execute(null);
        var hit = Assert.Single(vm.Found);
        Assert.Same(own, hit.Row);
        Assert.Equal(Strings.Format("Synth_FindStatus", 1), vm.FindStatus);

        vm.SelectedFound = hit;
        vm.AddCommand.Execute(null);
        vm.AddCommand.Execute(null);   // no duplicates
        Assert.Same(own, Assert.Single(vm.Powders).Row);
    }

    /// <summary>Find searches only the manufacturers ticked in the Propellant Database's
    /// Manufacturer filter (whatever their case), and says so; with nothing unticked it searches them all.</summary>
    [SampleFact]
    public void Find_LeavesOutTheMakersUntickedInThePropellantDatabase()
    {
        using var fx = new Fx();
        var own = fx.Own();
        var other = fx.Own(("mname", "Other Maker"), ("pname", "Twin"));   // the same powder data: found too
        var filters = new DbFilterPrefs();
        var vm = new PowderSynthesisViewModel(fx.Doc, () => fx.Ws.Units, S, [own, other], fx.Dialogs, fx.Prefs) { DbFilters = filters };
        vm.ToleranceText = "10";
        Assert.Equal("", vm.MakersText);
        Assert.False(vm.HasMakersText);
        vm.FindCommand.Execute(null);
        Assert.Equal(2, vm.Found.Count);

        filters.Set(PowderSynthesisViewModel.MakerFilterKey, ["OTHER MAKER"]);
        vm.FindCommand.Execute(null);
        Assert.Same(own, Assert.Single(vm.Found).Row);
        Assert.Equal(Strings.Format("Synth_MakersFiltered", 1, 2), vm.MakersText);
        Assert.True(vm.HasMakersText);

        filters.Set(PowderSynthesisViewModel.MakerFilterKey, []);
        vm.FindCommand.Execute(null);
        Assert.Equal(2, vm.Found.Count);
        Assert.False(vm.HasMakersText);
    }

    [SampleFact]
    public void Opens_SayingWhichMakersTheDatabaseFilterLeavesOut()
    {
        using var fx = new Fx();
        var filters = new DbFilterPrefs();
        filters.Set(PowderSynthesisViewModel.MakerFilterKey, ["NOT HERE"]);   // a maker this list doesn't have
        var vm = new PowderSynthesisViewModel(fx.Doc, () => fx.Ws.Units, S, [fx.Own()], fx.Dialogs, fx.Prefs) { DbFilters = filters };
        Assert.False(vm.HasMakersText);

        var off = new DbFilterPrefs();
        off.Set(PowderSynthesisViewModel.MakerFilterKey, [fx.Own().Info.Maker.Trim().ToUpperInvariant()]);
        vm = new PowderSynthesisViewModel(fx.Doc, () => fx.Ws.Units, S, [fx.Own()], fx.Dialogs, fx.Prefs) { DbFilters = off };
        Assert.Equal(Strings.Format("Synth_MakersFiltered", 0, 1), vm.MakersText);
    }

    [SampleFact]
    public void Find_BadTolerance_FindsNothing()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        vm.ToleranceText = "x";
        Assert.False(vm.FindCommand.CanExecute(null));
    }

    [SampleFact]
    public void Delete_TakesThePowderOffTheList()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        vm.FindCommand.Execute(null);
        vm.SelectedFound = vm.Found[0];
        vm.AddCommand.Execute(null);
        vm.SelectedPowder = vm.Powders[0];
        vm.DeleteCommand.Execute(null);
        Assert.Empty(vm.Powders);
    }

    // ---- targets ---------------------------------------------------------------------------------------------

    [SampleFact]
    public void Targets_FromDisplayUnits_OnlyEnabledRows()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        Assert.Equal("psi", vm.P.Unit);
        Assert.Equal("ft/s", vm.V.Unit);
        vm.P.Enabled = true; vm.P.TargetText = "54244"; vm.P.MinText = "50000"; vm.P.MaxText = "56000";
        vm.V.Enabled = false; vm.V.TargetText = "2900";
        vm.Bt.Enabled = true; vm.Bt.TargetText = "1.2";
        vm.LvEnabled = true; vm.LvMinText = "80"; vm.LvMaxText = "105";
        var t = vm.Targets();
        double psi = UnitCatalog.Psi.Factor;
        Assert.Equal(54244 * psi, t.P.Target, 6);
        Assert.Equal(50000 * psi, t.P.Min, 6);
        Assert.Equal(56000 * psi, t.P.Max, 6);
        Assert.Equal(default, t.V);
        Assert.Equal(1.2, t.Bt.Target);
        Assert.Equal((0.8, 1.05), (t.LvMin, t.LvMax));
    }

    [SampleFact]
    public async Task Start_NoTarget_SaysSo_RunsNothing()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        AddAll(vm);
        await vm.StartCommand.ExecuteAsync(null);
        Assert.Equal([Strings.Get("Synth_NoTarget")], fx.Dialogs.Errors);
        Assert.Empty(vm.Results);
    }

    [SampleFact]
    public async Task Start_Shotshell_IsRefused()
    {
        using var fx = new Fx();
        fx.Doc.Set("caliber", "shotshell", "true", type: "boolean");
        var vm = fx.Vm(fx.Own());
        AddAll(vm);
        SetPressure(vm, 3700);
        await vm.StartCommand.ExecuteAsync(null);
        Assert.Equal([Strings.Get("Synth_Shotshell")], fx.Dialogs.Errors);
        Assert.Empty(vm.Results);
    }

    [SampleFact]
    public async Task Start_OverTwentyPowders_AsksFirst()
    {
        using var fx = new Fx();
        var rows = Enumerable.Range(0, 21).Select(i => fx.Own(("pname", "P" + i))).ToArray();
        var vm = fx.Vm(rows);
        AddAll(vm);
        Assert.Equal(21, vm.Powders.Count);
        SetPressure(vm, 3700);
        fx.Dialogs.Confirms.Enqueue(false);
        await vm.StartCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format("Synth_Many", 20), Assert.Single(fx.Dialogs.Asked));
        Assert.Empty(vm.Results);
    }

    // ---- the run -------------------------------------------------------------------------------------------

    static void AddAll(PowderSynthesisViewModel vm)
    {
        vm.ToleranceText = "1000";
        vm.Source = PowderSource.All;
        vm.FindCommand.Execute(null);
        foreach (var f in vm.Found.ToList()) { vm.SelectedFound = f; vm.AddCommand.Execute(null); }
    }

    /// <summary>A pressure target; GRT drops a target without both a min and a max, so the window defaults to ±500 bar.</summary>
    static void SetPressure(PowderSynthesisViewModel vm, double bar, double min = 0, double max = 0)
    {
        vm.P.Enabled = true;
        vm.P.TargetText = Num(bar);
        vm.P.MinText = Num(min > 0 ? min : bar - 500);
        vm.P.MaxText = Num(max > 0 ? max : bar + 500);
    }

    [SampleFact]
    public async Task Start_ChargePerPowder_AsTheEngine_FailuresDiscarded()
    {
        using var fx = new Fx();
        var own = fx.Own();
        var bad = fx.Own(("pname", "Bad"), ("pcd", "0"));
        var vm = fx.Vm(own, bad);
        AddAll(vm);
        Assert.Equal(2, vm.Powders.Count);
        double pTarget = 54244 * UnitCatalog.Psi.Factor;
        SetPressure(vm, pTarget);

        await vm.StartCommand.ExecuteAsync(null);

        var r = Assert.Single(vm.Results);
        var expect = PowderSynthesis.Compute(PowderSynthesis.WithPropellant(fx.Doc.Snapshot(), own.Get), S, vm.Targets());
        Assert.Equal(expect.ChargeKg, r.ChargeKg, 12);
        Assert.Equal(57.37, Math.Round(r.ChargeKg / Units.Grain, 2));
        Assert.Equal(new SynthCell(ResultView.Charge(r.ChargeKg, UnitSet.Metric) + ", ", true, -1), r.Cells[0]);
        Assert.Contains(own.Info.Name, r.Name);
        Assert.False(r.Marks.P.Out);
        Assert.Equal(1, vm.Discarded);
        Assert.Equal(Strings.Format("Synth_Finished", 1, 1), vm.ProgressText);
        Assert.False(vm.Busy);
        Assert.Equal(Strings.Get("Synth_Start"), vm.StartCaption);
    }

    /// <summary>A case with no room for powder fails every powder; the window says why instead of only
    /// counting them as discarded.</summary>
    [SampleFact]
    public async Task Start_CaseWithoutVolume_SaysWhy()
    {
        using var fx = new Fx();
        fx.Doc.SetNumber("caliber", "casevol", 0);
        var vm = fx.Vm(fx.Own(), fx.Own(("pname", "Other")));
        AddAll(vm);
        SetPressure(vm, 54244 * UnitCatalog.Psi.Factor);

        await vm.StartCommand.ExecuteAsync(null);

        Assert.Empty(vm.Results);
        Assert.Equal(2, vm.Discarded);
        Assert.Equal(Strings.Get("Synth_NoCaseVolume"), vm.ProgressText);
    }

    [SampleFact]
    public async Task Start_OutOfTolerance_IsFlaggedNotDropped()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        AddAll(vm);
        double pTarget = 54244 * UnitCatalog.Psi.Factor;
        SetPressure(vm, pTarget, pTarget + 1000, pTarget + 2000);   // the answer sits under the window
        vm.LvEnabled = true; vm.LvMinText = "1"; vm.LvMaxText = "200";
        vm.ZEnabled = true; vm.ZMinText = "101";                      // z can never reach it

        await vm.StartCommand.ExecuteAsync(null);

        var r = Assert.Single(vm.Results);
        Assert.True(r.Marks.P.Out);
        Assert.False(r.Marks.Lv.Out);
        Assert.True(r.Marks.Z.Out);
        Assert.True(r.Warn);
        Assert.StartsWith("✘", r.Cells[1].Text);
        Assert.Equal(SynthCell.OutTone, r.Cells[1].Tone);
        Assert.Equal(0, vm.Discarded);
    }

    [SampleFact]
    public async Task Start_ResultLine_AsGrtsItems()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        AddAll(vm);
        SetPressure(vm, 54244 * UnitCatalog.Psi.Factor);
        await vm.StartCommand.ExecuteAsync(null);

        var r = Assert.Single(vm.Results);
        var res = r.Result;
        Assert.Equal(9, r.Cells.Count);   // charge, p, v, BT, BLT, fill, burnt, eff., energy
        Assert.Equal("✔" + Math.Round(res.MaxPressure).ToString("0", Inv) + " bar, ", r.Cells[1].Text);
        Assert.Equal(PowderSynthesis.DeviationBand(r.Marks.P.Deviation), r.Cells[1].Tone);
        Assert.Equal(res.MuzzleVelocity.ToString("0", Inv) + " m/s, ", r.Cells[2].Text);   // no target: no mark
        Assert.Equal(-1, r.Cells[2].Tone);
        Assert.EndsWith(" ms (BT), ", r.Cells[3].Text);
        Assert.Equal((res.LoadRatio * 100).ToString("0.0", Inv) + "% (fill), ", r.Cells[5].Text);
        Assert.Equal((res.z * 100).ToString("0.0", Inv) + "% (burnt), ", r.Cells[6].Text);
        Assert.Equal((res.Efficiency * 100).ToString("0.0", Inv) + "% (eff.), ", r.Cells[7].Text);
        Assert.EndsWith(" J", r.Cells[8].Text);
        Assert.False(r.Hazard);
    }

    [SampleFact]
    public async Task Start_TargetWithoutAWindow_IsNoTarget()   // GRT drops a target without both min and max
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        AddAll(vm);
        vm.P.Enabled = true; vm.P.TargetText = "3700";
        await vm.StartCommand.ExecuteAsync(null);
        Assert.Equal([Strings.Get("Synth_NoTarget")], fx.Dialogs.Errors);
    }

    [SampleFact]
    public async Task Filter_DiscardsAResultUnderItsMin()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        AddAll(vm);
        double pTarget = 54244 * UnitCatalog.Psi.Factor;
        SetPressure(vm, pTarget, pTarget + 1000, pTarget + 2000);   // the answer sits under the window
        vm.Filters[0].Max = true;
        await vm.StartCommand.ExecuteAsync(null);
        Assert.Single(vm.Results);

        vm.Filters[0].Min = true;
        await vm.StartCommand.ExecuteAsync(null);
        Assert.Empty(vm.Results);
        Assert.Equal(1, vm.Discarded);
    }

    [SampleFact]
    public void Filters_SixRows_FollowTheTargetRows_KeptForTheSession()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        Assert.Equal(["Drop results where pressure is", "Drop results where velocity is", "Drop results where BT is",
            "Drop results where BLT is", "Drop results where load ratio is", "Drop results where burnt powder is"],
            vm.Filters.Select(f => f.Label));
        Assert.All(vm.Filters, f => Assert.False(f.Enabled));
        Assert.False(vm.Filters[5].HasMax);
        vm.P.Enabled = true; vm.ZEnabled = true;
        Assert.True(vm.Filters[0].Enabled);
        Assert.True(vm.Filters[5].Enabled);

        vm.Filters[3].Max = true; vm.Filters[5].Min = true;
        var again = fx.Vm(fx.Own());
        Assert.Equal(new SynthFilters(BltMax: true, ZMin: true), again.CurrentFilters());
        Assert.True(again.Filters[3].Max);
    }

    /// <summary>GRT keeps the window's values as prefs: the next window opens with them, but not with the shot list
    /// (GRT's prefs have none).</summary>
    [SampleFact]
    public void Settings_KeptForTheNextWindow_ButNotTheShotList()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        vm.FactorIndex = 2; vm.RangeIndex = 1; vm.SourceIndex = 2; vm.ToleranceText = "75";
        vm.P.Enabled = true; vm.P.TargetText = "3800"; vm.P.MinText = "3700"; vm.P.MaxText = "3900";
        vm.Blt.Enabled = true; vm.Blt.MaxText = "0.5";
        vm.LvEnabled = true; vm.LvMinText = "95"; vm.LvMaxText = "105";
        vm.ZEnabled = true; vm.ZMinText = "98";
        vm.Filters[0].Max = true;
        vm.SortBy = SynthSort.VDown;
        AddAll(vm);

        var again = fx.Vm(fx.Own());
        Assert.Equal((vm.ToConfig() with { Powders = [] }).ToXml(), again.ToConfig().ToXml());
        Assert.Equal("3800", again.P.TargetText);
        Assert.Equal(SynthSort.VDown, again.SortBy);
        Assert.Empty(again.Powders);
        Assert.Empty(fx.Prefs.Config!.Powders);
    }

    [SampleFact]
    public void Settings_NoneKept_GrtsDefaults()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        Assert.Equal(PowderSearchConfig.Default.ToXml(), vm.ToConfig().ToXml());
        Assert.Equal("50", vm.ToleranceText);
    }

    [SampleFact]
    public async Task Sort_ByVelocity_UpAndDown()
    {
        using var fx = new Fx();
        double ba = fx.Doc.GetNumber("propellant", "Ba");
        var slow = fx.Own(("pname", "Slow"));
        var fast = fx.Own(("pname", "Fast"), ("Ba", Num(ba * 1.15)));
        var vm = fx.Vm(slow, fast);
        AddAll(vm);
        SetPressure(vm, 54244 * UnitCatalog.Psi.Factor);
        await vm.StartCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Results.Count);

        vm.SortBy = SynthSort.VUp;
        Assert.True(vm.Results[0].Velocity <= vm.Results[1].Velocity);
        vm.SortBy = SynthSort.VDown;
        Assert.True(vm.Results[0].Velocity >= vm.Results[1].Velocity);
        Assert.NotEqual(vm.Results[0].Velocity, vm.Results[1].Velocity);
    }

    [SampleFact]
    public async Task Start_Again_WhileRunning_Cancels()
    {
        using var fx = new Fx();
        var rows = Enumerable.Range(0, 4).Select(i => fx.Own(("pname", "P" + i))).ToArray();
        var vm = fx.Vm(rows);
        AddAll(vm);
        SetPressure(vm, 3700);

        var run = vm.StartCommand.ExecuteAsync(null);
        Assert.True(vm.Busy);
        Assert.Equal(Strings.Get("Synth_Cancel"), vm.StartCaption);
        await vm.StartCommand.ExecuteAsync(null);
        await run;

        Assert.True(vm.Results.Count < 4);
        Assert.False(vm.Busy);
        Assert.Equal(Strings.Get("Synth_Cancelled"), vm.ProgressText);
    }

    [SampleFact]
    public async Task Start_NeverChangesTheLoad()
    {
        using var fx = new Fx();
        string before = fx.Doc.Xml.ToString();
        var vm = fx.Vm(fx.Own(("pname", "Other"), ("Ba", "1.5")));
        AddAll(vm);
        SetPressure(vm, 3700);
        await vm.StartCommand.ExecuteAsync(null);
        Assert.Equal(before, fx.Doc.Xml.ToString());
    }

    // ---- results list ----------------------------------------------------------------------------------------

    [SampleFact]
    public async Task Report_TheRunsTargets_TheLoadsHeader_TheTypedWindows()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        AddAll(vm);
        double pTarget = 54244 * UnitCatalog.Psi.Factor;
        SetPressure(vm, pTarget);
        await vm.StartCommand.ExecuteAsync(null);
        var runTargets = vm.Targets().Normalized();
        vm.P.TargetText = "1";   // edited after the run: the arrows still follow the run's window

        var rep = vm.Report();
        Assert.Equal(runTargets, rep.Targets);
        Assert.Same(vm.Results, rep.Results);
        Assert.Equal(vm.FileName, rep.Header.FileName);
        Assert.Equal(fx.Doc.Get("caliber", "CaliberName"), rep.Header.Caliber);
        Assert.EndsWith(" bar", rep.Header.Ps);
        Assert.Equal(SynthTolRow.From("1", vm.P.MinText, vm.P.MaxText, "bar"), rep.Tolerances[0]);
        Assert.Equal(new SynthTolRow("-", "-", "-", "m/s"), rep.Tolerances[1]);
        Assert.Equal(6, rep.Tolerances.Count);
        Assert.Equal(BuildInfo.WindowTitle, rep.Version);
    }

    [SampleFact]
    public async Task ShowResults_WritesTheListToTheTempFolder_AndOpensIt()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        var opened = new List<string>();
        vm.PrintFolder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        vm.Opener = path => { opened.Add(path); return true; };
        try
        {
            await vm.ShowResultsTextCommand.ExecuteAsync(null);
            await vm.ShowResultsHtmlCommand.ExecuteAsync(null);
            Assert.Equal([Path.Combine(vm.PrintFolder, vm.Report().Title + ".txt"),
                Path.Combine(vm.PrintFolder, vm.Report().Title + ".html")], opened);
            Assert.Equal(vm.Report().ToText(), File.ReadAllText(opened[0]));
            Assert.Equal(vm.Report().ToHtml(), File.ReadAllText(opened[1]));
            Assert.Empty(fx.Dialogs.Errors);

            vm.Opener = _ => false;
            await vm.ShowResultsTextCommand.ExecuteAsync(null);
            Assert.Equal([Strings.Format("Help_OpenFailed", opened[0])], fx.Dialogs.Errors);
        }
        finally { Directory.Delete(vm.PrintFolder, true); }
    }

    // ---- results diagram -----------------------------------------------------------------------------------

    async Task<PowderSynthesisViewModel> Ran(Fx fx, bool live = false)
    {
        var vm = fx.Vm(fx.Own(("pname", "A/B")));
        AddAll(vm);
        SetPressure(vm, 54244 * UnitCatalog.Psi.Factor);
        vm.LiveDiagram = live;
        await vm.StartCommand.ExecuteAsync(null);
        return vm;
    }

    [SampleFact]
    public async Task SelectingAResult_ShowsItInTheDiagram()
    {
        using var fx = new Fx();
        var vm = await Ran(fx);
        Assert.Empty(vm.Chart.Curves);
        var r = Assert.Single(vm.Results);
        vm.SelectedResult = r;
        Assert.Equal(r.Name, vm.Chart.Title);
        Assert.Single(vm.Chart.Curves);
        Assert.Equal(ResultView.Charge(r.ChargeKg, UnitSet.Metric), vm.Chart.Values[0].Text);
        vm.SelectedResult = null;
        Assert.Empty(vm.Chart.Curves);
    }

    [SampleFact]
    public async Task LiveDiagram_ShowsEachTrial_KeptForTheSession()
    {
        using var fx = new Fx();
        Assert.False(fx.Vm().LiveDiagram);
        int shown = 0;
        var vm = fx.Vm(fx.Own());
        vm.Chart.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SynthChart.Curves)) shown++; };
        AddAll(vm);
        SetPressure(vm, 54244 * UnitCatalog.Psi.Factor);
        await vm.StartCommand.ExecuteAsync(null);
        Assert.Equal(0, shown);

        vm.LiveDiagram = true;
        Assert.True(fx.Vm().LiveDiagram);
        await vm.StartCommand.ExecuteAsync(null);
        Assert.True(shown > 2);
    }

    [SampleFact]
    public async Task ShowDiagram_WritesAPngNamedForThePowder_AndOpensIt()
    {
        using var fx = new Fx();
        var vm = await Ran(fx);
        Assert.False(vm.ShowDiagramCommand.CanExecute(null));
        vm.SelectedResult = vm.Results[0];
        Assert.True(vm.ShowDiagramCommand.CanExecute(null));
        var opened = new List<string>();
        vm.PrintFolder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        vm.Opener = path => { opened.Add(path); return true; };
        try
        {
            await vm.ShowDiagramCommand.ExecuteAsync(null);
            var path = Assert.Single(opened);
            Assert.Equal(vm.PrintFolder, Path.GetDirectoryName(path));
            Assert.Equal(Datasheet.Safe(vm.Results[0].Name) + " - Results diagram.png", Path.GetFileName(path));
            Assert.DoesNotContain("/", Path.GetFileName(path));
            var png = File.ReadAllBytes(path);
            Assert.Equal(1400, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
            Assert.Equal(1000, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
        }
        finally { Directory.Delete(vm.PrintFolder, true); }
    }

    [SampleFact]
    public async Task Report_HtmlHasEachResultsDiagram()
    {
        using var fx = new Fx();
        var vm = await Ran(fx);
        Assert.Contains("data:image/png;base64,", vm.Report().ToHtml());
    }

    [SampleFact]
    public async Task ExportResults_SavesWhereThePickerSays_SuggestsTheLoadsName()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        string txt = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
        string html = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".html");
        fx.Dialogs.ResultsSaves.Enqueue(txt);
        fx.Dialogs.ResultsSaves.Enqueue(html);
        fx.Dialogs.ResultsSaves.Enqueue(null);
        try
        {
            await vm.ExportResultsTextCommand.ExecuteAsync(null);
            await vm.ExportResultsHtmlCommand.ExecuteAsync(null);
            await vm.ExportResultsTextCommand.ExecuteAsync(null);   // cancelled
            var bad = Path.Combine(txt, "no", "such.txt");
            fx.Dialogs.ResultsSaves.Enqueue(bad);
            await vm.ExportResultsTextCommand.ExecuteAsync(null);   // a folder that isn't there: says which file
            Assert.StartsWith("Could not save " + bad + ": ", Assert.Single(fx.Dialogs.Errors));
            fx.Dialogs.Errors.Clear();
            fx.Dialogs.ResultsSaveNames.RemoveAt(3);
            string name = Samples.Ladder + " - " + Strings.Get("Synth_ResultsName");
            Assert.Equal([(name, false), (name, true), (name, false)], fx.Dialogs.ResultsSaveNames);
            Assert.Equal(vm.Report().ToText(), File.ReadAllText(txt));
            Assert.Equal(vm.Report().ToHtml(), File.ReadAllText(html));
            Assert.Empty(fx.Dialogs.Errors);
        }
        finally { File.Delete(txt); File.Delete(html); }
    }

    // ---- configuration file ---------------------------------------------------------------------------------

    [SampleFact]
    public async Task SaveConfig_WritesBaseUnits_SuggestsTheLoadsName()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var own = fx.Own();
        var vm = fx.Vm(own);
        vm.Source = PowderSource.Db; vm.ToleranceText = "75";
        vm.P.Enabled = true; vm.P.TargetText = "54000"; vm.P.MinText = "53500"; vm.P.MaxText = "54500";
        vm.Bt.Enabled = true; vm.Bt.TargetText = "1.25";
        vm.LvEnabled = true; vm.LvMinText = "95"; vm.LvMaxText = "105";
        vm.Filters[0].Min = true;
        vm.SortBy = SynthSort.BltDown;
        vm.Powders.Add(new(own));

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xml");
        fx.Dialogs.SearchConfigSaves.Enqueue(path);
        try
        {
            await vm.SaveConfigCommand.ExecuteAsync(null);
            Assert.Equal(Samples.Ladder, Assert.Single(fx.Dialogs.SearchConfigSaveNames));
            var c = PowderSearchConfig.Parse(File.ReadAllText(path), PowderSearchConfig.Default);
            Assert.Equal(PowderSource.Db, c.Source);
            Assert.Equal(75, c.Tolerance);
            Assert.Equal(54000 * UnitCatalog.Psi.Factor, c.P.Target, 6);
            Assert.Equal(53500 * UnitCatalog.Psi.Factor, c.P.Min, 6);
            Assert.Equal(new SynthConfigRow(true, 1.25), c.Bt);
            Assert.Equal((true, 95.0, 105.0), (c.LvEnabled, c.LvMin, c.LvMax));
            Assert.Equal(new SynthFilters(PMin: true), c.Filters);
            Assert.Equal("blt_down", c.SortBy);
            Assert.Equal([new PowderKey(own.Info.Maker, own.Info.Name, own.Info.LotId)], c.Powders);
        }
        finally { File.Delete(path); }
    }

    [SampleFact]
    public async Task OpenConfig_FillsTheWindow_InDisplayUnits_SkipsUnknownPowders()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var own = fx.Own();
        var vm = fx.Vm(own);
        vm.Powders.Add(new(fx.Own(("pname", "Gone"))));
        var config = PowderSearchConfig.Default with
        {
            Factor = PowderFactor.Progressivity, Range = PowderRange.Below, Tolerance = 20,
            V = new(true, 2800 * UnitCatalog.FootPerSecond.Factor, 2750 * UnitCatalog.FootPerSecond.Factor, 0),
            ZEnabled = true, ZMin = 99,
            Filters = new(VMax: true, ZMin: true),
            SortBy = "p_up",
            Powders = [new(own.Info.Maker, own.Info.Name, own.Info.LotId), new("Nobody", "X", "")],
        };
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xml");
        File.WriteAllText(path, config.ToXml());
        fx.Dialogs.SearchConfigOpens.Enqueue(path);
        try
        {
            await vm.OpenConfigCommand.ExecuteAsync(null);
            Assert.Empty(fx.Dialogs.Errors);
            Assert.Equal((PowderFactor.Progressivity, PowderRange.Below, "20"), (vm.Factor, vm.Range, vm.ToleranceText));
            Assert.Equal((true, "2800", "2750", ""), (vm.V.Enabled, vm.V.TargetText, vm.V.MinText, vm.V.MaxText));
            Assert.False(vm.P.Enabled);
            Assert.Equal((true, "99"), (vm.ZEnabled, vm.ZMinText));
            Assert.Equal(new SynthFilters(VMax: true, ZMin: true), vm.CurrentFilters());
            Assert.Equal(SynthSort.PUp, vm.SortBy);
            Assert.Same(own, Assert.Single(vm.Powders).Row);
        }
        finally { File.Delete(path); }
    }

    [SampleFact]
    public async Task OpenConfig_NotAConfig_ShowsGrtsError_ChangesNothing()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        vm.ToleranceText = "33";
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xml");
        File.WriteAllText(path, "<GordonsReloadingTool />");
        fx.Dialogs.SearchConfigOpens.Enqueue(path);
        try
        {
            await vm.OpenConfigCommand.ExecuteAsync(null);
            Assert.Equal(Strings.Format("Synth_ConfigError", path, "can't find node <ParametricPropellantSearchConfig>"),
                Assert.Single(fx.Dialogs.Errors));
            Assert.Equal("33", vm.ToleranceText);
        }
        finally { File.Delete(path); }
    }

    // review3 M4: a huge file is refused with the usual error, not read whole into memory.
    [SampleFact]
    public async Task OpenConfig_HugeFile_ShowsError_ChangesNothing()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        vm.ToleranceText = "33";
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xml");
        using (var fs = File.Create(path)) fs.SetLength(BoundedFile.MaxBytes + 1);
        fx.Dialogs.SearchConfigOpens.Enqueue(path);
        try
        {
            await vm.OpenConfigCommand.ExecuteAsync(null);
            Assert.Equal(Strings.Format("Synth_ConfigError", path, new FileTooLargeException(path, BoundedFile.MaxBytes).Message),
                Assert.Single(fx.Dialogs.Errors));
            Assert.Equal("33", vm.ToleranceText);
        }
        finally { File.Delete(path); }
    }

    // ---- units ----------------------------------------------------------------------------------------

    /// <summary>What the window shows in units: the target rows, the result lines, the diagram and the report.</summary>
    static List<string> Shown(PowderSynthesisViewModel vm) =>
    [
        vm.P.Unit, vm.P.TargetText, vm.P.MinText, vm.P.MaxText, vm.V.Unit, vm.V.TargetText, vm.V.MinText,
        string.Join("|", vm.Results.Select(r => string.Join("", r.Cells.Select(c => c.Text + c.Tone)))),
        vm.Chart.Title, string.Join("|", vm.Chart.Values.Select(v => v.Label + "=" + v.Text)),
        vm.Chart.XLabel, vm.Chart.PressureLabel, vm.Chart.VelocityLabel,
        string.Join("|", vm.Chart.Markers.Select(m => m.Label)),
        vm.Report().ToText(),
    ];

    /// <summary>A unit change in the main window shows the open window as one opened in the new units would (same
    /// engine values, same run); back again gives every text exactly as it was. A box holding text that is no number
    /// keeps it.</summary>
    [SampleFact]
    public async Task RefreshUnits_ShowsWhatAWindowOpenedInThoseUnitsShows_AndBackExactly()
    {
        using var fx = new Fx();
        var vm = await Ran(fx);
        vm.V.Enabled = true;
        vm.V.TargetText = "800";
        vm.V.MaxText = "x";   // refused: no value behind it
        vm.SelectedResult = vm.Results[0];
        var first = Shown(vm);
        Assert.Equal(("bar", "m/s"), (vm.P.Unit, vm.V.Unit));
        var changed = new List<string?>();
        vm.P.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        fx.Ws.SetUnits(UnitSet.Imperial);
        vm.RefreshUnits();
        var fresh = fx.Vm(fx.Own(("pname", "A/B")));   // opened now: the same prefs (targets in engine units)
        AddAll(fresh);
        await fresh.StartCommand.ExecuteAsync(null);
        fresh.SelectedResult = fresh.Results[0];
        Assert.Equal(Shown(fresh), Shown(vm));
        Assert.Equal(("psi", "ft/s", "x"), (vm.P.Unit, vm.V.Unit, vm.V.MaxText));
        Assert.Equal(Num(vm.P.Band().Target / UnitCatalog.Psi.Factor), vm.P.TargetText);
        Assert.Equal(Num(800 / 0.3048), vm.V.TargetText);
        Assert.Contains(nameof(vm.P.Unit), changed);
        Assert.Contains(nameof(vm.P.TargetText), changed);
        Assert.Same(vm.Results[0], vm.SelectedResult);
        Assert.Contains("psi", vm.Chart.PressureLabel);

        fx.Ws.SetUnits(UnitSet.Metric);
        vm.RefreshUnits();
        Assert.Equal(first, Shown(vm));
        Assert.Same(vm.Results[0], vm.SelectedResult);
    }

    /// <summary>A box edited after the change keeps the new value when the units come back: its engine value is the
    /// edited one, formatted in the old unit.</summary>
    [SampleFact]
    public void RefreshUnits_ABoxEditedInTheNewUnits_IsFormattedFromThatValueOnTheWayBack()
    {
        using var fx = new Fx();
        var vm = fx.Vm(fx.Own());
        vm.P.Enabled = true;
        vm.P.TargetText = "3000";
        fx.Ws.SetUnits(UnitSet.Imperial);
        vm.RefreshUnits();
        Assert.Equal(Num(3000 / UnitCatalog.Psi.Factor), vm.P.TargetText);
        vm.P.TargetText = "50000";
        Assert.Equal(50000 * UnitCatalog.Psi.Factor, vm.P.Band().Target, 6);
        fx.Ws.SetUnits(UnitSet.Metric);
        vm.RefreshUnits();
        Assert.Equal(Num(50000 * UnitCatalog.Psi.Factor), vm.P.TargetText);
        Assert.Equal(50000 * UnitCatalog.Psi.Factor, vm.P.Band().Target, 6);
        Assert.Equal(50000 * UnitCatalog.Psi.Factor, vm.ToConfig().P.Target, 6);
    }

    /// <summary>A change during a search leaves the search alone: it runs on and its later results come in the new
    /// units, as the earlier ones are shown.</summary>
    [SampleFact]
    public async Task RefreshUnits_WhileRunning_TheSearchGoesOn_LaterResultsInTheNewUnits()
    {
        using var fx = new Fx();
        var rows = Enumerable.Range(0, 3).Select(i => fx.Own(("pname", "P" + i))).ToArray();
        var vm = fx.Vm(rows);
        AddAll(vm);
        SetPressure(vm, 54244 * UnitCatalog.Psi.Factor);

        var run = vm.StartCommand.ExecuteAsync(null);
        Assert.True(vm.Busy);
        fx.Ws.SetUnits(UnitSet.Imperial);
        vm.RefreshUnits();
        Assert.True(vm.Busy);
        await run;

        Assert.Equal(Strings.Format("Synth_Finished", vm.Results.Count, vm.Discarded), vm.ProgressText);
        Assert.Equal(3, vm.Results.Count);
        Assert.All(vm.Results, r => Assert.Contains(" psi, ", r.Cells[1].Text));
        Assert.All(vm.Results, r => Assert.Contains(" gr, ", r.Cells[0].Text));
    }

    // M12: the same comma-tolerant parse as every other editor (FieldViewModel.TryParse).
    [Theory]
    [InlineData("7,62", 7.62)]
    [InlineData(" 7.62 ", 7.62)]
    [InlineData("1,234.5", null)]
    [InlineData("1,2,3", null)]
    [InlineData("abc", null)]
    public void Number_ParsesAsOtherEditors(string text, double? want) => Assert.Equal(want, PowderSynthesisViewModel.Number(text));

    /// <summary>A powder the engine throws on is discarded and the search goes on to the next one.</summary>
    [SampleFact]
    public async Task Start_PowderThatThrows_IsDiscarded()
    {
        using var fx = new Fx();
        var own = fx.Own();
        var other = fx.Own(("pname", "Bad"));
        bool armed = false;
        var bad = other with { Get = c => armed ? throw new InvalidDataException("boom") : other.Get(c) };
        var vm = fx.Vm(bad, own);
        AddAll(vm);
        Assert.Equal(2, vm.Powders.Count);
        SetPressure(vm, 54244 * UnitCatalog.Psi.Factor);
        armed = true;

        await vm.StartCommand.ExecuteAsync(null);

        Assert.Contains(own.Info.Name, Assert.Single(vm.Results).Name);
        Assert.Equal(1, vm.Discarded);
        Assert.False(vm.Busy);
    }
}
