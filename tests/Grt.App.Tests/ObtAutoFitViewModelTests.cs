// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>OBT ▸ Auto Fit…: the guided three-step window. Step 1 checks the original powder and
/// suggests the strings, step 2 fits, step 3 shows before and after; nothing is used until Use this powder.</summary>
public class ObtAutoFitViewModelTests
{
    static readonly Settings S = new();
    static readonly DateTime Day = new(2026, 12, 2);

    /// <summary>Load 006 with one Measurement tab: each charge "shot" at the speed <paramref name="truth"/> gives.</summary>
    static XDocument Measured(PowderModel truth, double[] chargesKg, Settings? settings = null)
    {
        var load = XDocument.Load(Samples.Load(Samples.Ladder));
        var sim = truth.ApplyTo(load);
        var tab = new XElement("measurement", new XAttribute("index", 5), new XAttribute("title", "Measurement"));
        int i = 0;
        foreach (var kg in chargesKg)
        {
            var r = LadderDriver.RunAt(sim, settings ?? S, kg);
            tab.Add(new XElement("charge", new XAttribute("name", $"C{++i}"),
                new XAttribute("value", kg.ToString("R", CultureInfo.InvariantCulture)),
                new XElement("shot", new XAttribute("name", "Shot #1"),
                    new XAttribute("velocity", r.MuzzleVelocity.ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("pressure", "0"))));
        }
        load.Descendants("appendix").Single().Add(tab);
        return load;
    }

    sealed record Fx(ObtAutoFitViewModel Vm, List<AutoFitAccept> Accepted, PowderModel Truth, double KolbeShotBa = 0);

    /// <summary>Strings shot with the load's powder; the "original" is that powder with Ba 8 % off. With
    /// <paramref name="kolbe"/> the strings are shot in Kolbe's model with Ba 20 % above the original Kolbe Ba (the
    /// load's own Ba), so both fits have something to find.</summary>
    static Fx Make(Settings? settings = null, bool accept = true, bool kolbe = false)
    {
        var load = XDocument.Load(Samples.Load(Samples.Ladder));
        var truth = PowderModel.From(load);
        var (mc, ba) = (GrtLoad.Parse(load).P.mc, GrtLoad.Parse(load).P.Ba);
        var start = new Bnp1Powder(Bnp1Base.Single, ba);
        var shot = start with { Ba = ba * 1.2 };
        var m = kolbe ? Measured(truth, [mc * 0.96, mc, mc * 1.03], S with { Model = InteriorModel.Bnp1, Bnp1Powder = _ => shot })
            : Measured(truth, [mc * 0.96, mc, mc * 1.03]);
        var off = truth.With("Ba", truth.Get("Ba") * 1.08);
        var accepted = new List<AutoFitAccept>();
        var vm = new ObtAutoFitViewModel(m, off, AutoFitOrigin.Database, ObtAutoFit.Strings(m, 0, 0, 0),
            () => settings ?? S, UnitSet.Metric, a => { accepted.Add(a); return Task.FromResult(accept); },
            kolbe ? new AutoFitKolbe(m, _ => start) : null, () => Day);
        return new(vm, accepted, truth, shot.Ba);
    }

    [SampleFact]
    public async Task Step1_ChecksTheOriginal_AndTicksTheSuggestion()
    {
        var f = Make();
        await f.Vm.Ready;
        Assert.True(f.Vm.IsPick);
        Assert.False(f.Vm.Checking);
        Assert.Equal(3, f.Vm.Rows.Count);
        Assert.All(f.Vm.Rows, r => Assert.NotEqual("", r.Sim));
        Assert.All(f.Vm.Rows, r => Assert.True(r.IsTicked));
        Assert.Contains("1", f.Vm.StepTitle);
        Assert.NotEqual("", f.Vm.SuggestionText);
        Assert.NotEqual("", f.Vm.PickText);
        Assert.Equal(3, f.Vm.Points.Count);
        Assert.True(f.Vm.FitCommand.CanExecute(null));
    }

    [SampleFact]
    public async Task OneString_IsNotEnough()
    {
        var f = Make();
        await f.Vm.Ready;
        f.Vm.Rows[0].IsTicked = false;
        f.Vm.Rows[1].IsTicked = false;
        Assert.True(f.Vm.HasWarning);
        Assert.False(f.Vm.FitCommand.CanExecute(null));
        f.Vm.Rows[1].IsTicked = true;
        Assert.True(f.Vm.FitCommand.CanExecute(null));
    }

    [SampleFact]
    public async Task NoKolbe_OnlyGordons_AndNoModelTicked_CantFit()
    {
        var f = Make();
        await f.Vm.Ready;
        Assert.True(f.Vm.FitGordons);
        Assert.False(f.Vm.KolbeAvailable);
        Assert.False(f.Vm.FitKolbe);
        Assert.False(f.Vm.CanShowBoth);
        Assert.Equal(Strings.Get("AutoFit_NoKolbe"), f.Vm.KolbeNote);
        f.Vm.FitGordons = false;
        Assert.False(f.Vm.FitCommand.CanExecute(null));
        Assert.Equal(Strings.Get("AutoFit_NeedModel"), f.Vm.Warning);
        f.Vm.FitGordons = true;
        Assert.True(f.Vm.FitCommand.CanExecute(null));
    }

    /// <summary>Both models ticked at first, the table shows the load's model.</summary>
    [SampleFact]
    public async Task WithKolbe_BothTicked_AndTheLoadsModelShown()
    {
        var f = Make(new Settings { Model = InteriorModel.Bnp1 }, kolbe: true);
        await f.Vm.Ready;
        Assert.True(f.Vm.FitGordons);
        Assert.True(f.Vm.FitKolbe);
        Assert.True(f.Vm.KolbeAvailable);
        Assert.True(f.Vm.CanShowBoth);
        Assert.True(f.Vm.ShowKolbe);
        var kolbeSim = f.Vm.Rows.Select(r => r.Sim).ToList();
        f.Vm.ShowGordons = true;
        Assert.NotEqual(kolbeSim, f.Vm.Rows.Select(r => r.Sim).ToList());
    }

    /// <summary>Kolbe's model alone: Ba fitted, Use saves an "Auto Fit date" line and no Gordon's powder.</summary>
    [SampleFact(Timeout = 180000)]
    public async Task KolbeOnly_FitsBa_AndUseSavesTheLine()
    {
        var f = Make(new Settings { Model = InteriorModel.Bnp1 }, kolbe: true);
        await f.Vm.Ready;
        f.Vm.FitGordons = false;
        await f.Vm.FitCommand.ExecuteAsync(null);
        Assert.True(f.Vm.IsResult, f.Vm.Warning);
        Assert.True(f.Vm.ShowKolbe);
        Assert.False(f.Vm.CanShowBoth);
        Assert.True(f.Vm.CanUse, f.Vm.Verdict);
        Assert.Contains("Ba", Assert.Single(f.Vm.Changes));
        Assert.Contains("Auto Fit 2026-12-02", f.Vm.SaveText);
        await f.Vm.UseCommand.ExecuteAsync(null);
        var a = Assert.Single(f.Accepted);
        Assert.Null(a.Gordons);
        Assert.NotNull(a.Kolbe);
        Assert.Equal("Auto Fit 2026-12-02", a.Kolbe!.Name);
        Assert.Equal("fitted", a.Kolbe.Source);
        Assert.Equal(f.KolbeShotBa, a.Kolbe.Ba, f.KolbeShotBa * 0.03);
        Assert.Null(f.Vm.Used);
        Assert.NotNull(f.Vm.UsedKolbe);
    }

    /// <summary>Gordon's fit runs in Gordon's model even when the load runs in Kolbe's.</summary>
    [SampleFact(Timeout = 180000)]
    public async Task GordonsOnly_InKolbesModel_StillFitsGordons()
    {
        var f = Make(new Settings { Model = InteriorModel.Bnp1 });
        await f.Vm.Ready;
        await f.Vm.FitCommand.ExecuteAsync(null);
        Assert.True(f.Vm.IsResult, f.Vm.Warning);
        Assert.True(f.Vm.VerdictGood, f.Vm.Verdict);
    }

    [SampleFact(Timeout = 180000)]
    public async Task Fit_ShowsBeforeAndAfter_ThenUseSavesTheDatedName()
    {
        var f = Make();
        await f.Vm.Ready;
        await f.Vm.FitCommand.ExecuteAsync(null);
        Assert.True(f.Vm.IsResult, f.Vm.Warning);
        Assert.True(f.Vm.VerdictGood, f.Vm.Verdict);
        Assert.True(f.Vm.CanUse);
        Assert.All(f.Vm.Rows, r => Assert.NotEqual("", r.SimAfter));
        Assert.All(f.Vm.Rows, r => Assert.NotEqual("", r.Peak));
        Assert.All(f.Vm.Rows, r => Assert.NotEqual("", r.PeakAfter));
        Assert.False(f.Vm.Cautioned);   // a small fit: no guard
        Assert.NotEqual("", f.Vm.PressureText);
        Assert.All(f.Vm.Rows, r => Assert.False(r.CanTick));
        Assert.NotEmpty(f.Vm.Changes);
        Assert.Contains("(fitted 2026-12-02)", f.Vm.SaveText);
        Assert.Empty(f.Accepted);   // nothing used before the user says so

        bool closed = false;
        f.Vm.CloseRequested += (_, _) => closed = true;
        await f.Vm.UseCommand.ExecuteAsync(null);
        var a = Assert.Single(f.Accepted);
        Assert.Equal(f.Truth.Key.Name + " (fitted 2026-12-02)", a.GordonsName);
        Assert.Null(a.Kolbe);
        Assert.Same(a.Gordons, f.Vm.Used);
        Assert.True(closed);
    }

    /// <summary>The outside review's 7 Creedmoor: the suggested strings fit to within the goal only by
    /// moving Ba and a0 a long way, and the peak pressure falls as the speed rises. The verdict is the caution, never
    /// "Good fit" or "You can use it"; Use stays, the user decides.</summary>
    [SampleFact(Timeout = 300000)]
    public async Task SevenCreedmoor_RunawayFit_ShowsTheCaution_NotGoodFit()
    {
        var load = SevenCreedmoorFixture.Load(Samples.Load("000 6.5 CM 144 H4350"));
        var vm = new ObtAutoFitViewModel(load, PowderModel.From(load), AutoFitOrigin.Database, ObtAutoFit.Strings(load, 0, 0, 0),
            () => S, UnitSet.Metric, _ => Task.FromResult(true), null, () => Day);
        await vm.Ready;
        Assert.All(vm.Rows, r => Assert.NotEqual("", r.Peak));
        await vm.FitCommand.ExecuteAsync(null);
        Assert.True(vm.IsResult, vm.Warning);
        Assert.True(vm.Cautioned);
        Assert.False(vm.VerdictGood, vm.Verdict);
        Assert.True(vm.CanUse);
        var head = Strings.Get("AutoFit_Caution");
        Assert.StartsWith(head[..head.IndexOf('{')], vm.Verdict);
        Assert.DoesNotContain(Strings.Get("AutoFit_Close")[..8], vm.Verdict);
        var pressureLine = Strings.Get("AutoFit_CautionPressure");
        Assert.Contains(pressureLine[pressureLine.LastIndexOf('}')..][1..], vm.Verdict);
        Assert.Contains("a0 +", vm.Verdict);
        Assert.NotEqual("", vm.PressureText);
    }

    [SampleFact(Timeout = 180000)]
    public async Task Back_GoesToStep1_WithTheTicksFree_AndARefusedSaveKeepsTheWindowOpen()
    {
        var f = Make(accept: false);
        await f.Vm.Ready;
        await f.Vm.FitCommand.ExecuteAsync(null);
        Assert.True(f.Vm.IsResult, f.Vm.Warning);

        bool closed = false;
        f.Vm.CloseRequested += (_, _) => closed = true;
        await f.Vm.UseCommand.ExecuteAsync(null);
        Assert.Single(f.Accepted);
        Assert.Null(f.Vm.Used);
        Assert.False(closed);

        f.Vm.BackCommand.Execute(null);
        Assert.True(f.Vm.IsPick);
        Assert.All(f.Vm.Rows, r => Assert.True(r.CanTick));
        Assert.All(f.Vm.Rows, r => Assert.Equal("", r.SimAfter));
    }

    [SampleAvaloniaFact]
    public void Window_ShowsStep1_AndCancelCloses()
    {
        var f = Make();
        var w = new ObtAutoFitWindow { DataContext = f.Vm };
        w.Show();
        Worker.Wait(f.Vm.Ready);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(3, w.FindControl<ItemsControl>("RowList")!.ItemCount);
        Assert.True(w.FindControl<Button>("FitButton")!.IsEffectivelyVisible);
        Assert.False(w.FindControl<Button>("UseButton")!.IsEffectivelyVisible);
        Assert.False(string.IsNullOrEmpty(w.FindControl<TextBlock>("StepHelp")!.Text));

        w.FindControl<Button>("CancelButton")!.Command!.Execute(null);   // a raised Click event alone does not run the command
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
        Assert.Null(f.Vm.Used);
    }

    /// <summary>Each string's row has the header's columns, so every value sits under its own heading: two extra
    /// pressure columns in the row put "Peak after" under "Gap after" and pushed the gap past the right edge.</summary>
    [SampleAvaloniaFact]
    public void Window_RowColumns_MatchTheHeader()
    {
        var f = Make();
        var w = new ObtAutoFitWindow { DataContext = f.Vm };
        w.Show();
        Worker.Wait(f.Vm.Ready);
        Dispatcher.UIThread.RunJobs();

        var grids = w.GetVisualDescendants().OfType<Grid>().Where(g => g.Classes.Contains("row")).ToList();
        var head = Assert.Single(grids, g => g.Classes.Contains("head"));
        var rows = grids.Where(g => !g.Classes.Contains("head")).ToList();
        Assert.Equal(3, rows.Count);
        static string Groups(Grid g) => string.Join(",", g.ColumnDefinitions.Select(c => c.SharedSizeGroup ?? "*"));
        foreach (var row in rows)
        {
            Assert.Equal(Groups(head), Groups(row));
            for (int i = 0; i < head.ColumnDefinitions.Count; i++)
                Assert.Equal(head.ColumnDefinitions[i].ActualWidth, row.ColumnDefinitions[i].ActualWidth, 0.5);
        }
        w.Close();
    }

    [SampleFact]
    public async Task Obt_AutoFit_NoStrings_SaysHowToAddThem()
    {
        var ws = new Workspace(S, TimeSpan.FromMilliseconds(20));
        try
        {
            var doc = ws.Open(Samples.Load(Samples.Ladder));
            var dialogs = new FakeDialogs();
            var obt = new ObtViewModel(doc, UnitSet.Metric, S, null, new ObtPrefs { ChronoDistance = 0 }, dialogs)
            { NewAutoFit = (d, g1, g7) => throw new InvalidDataException("no strings") };
            Assert.True(obt.HasAutoFit);
            Assert.True(obt.AutoFitCommand.CanExecute(null));
            await obt.AutoFitCommand.ExecuteAsync(null);
            Assert.Equal(Strings.Get("AutoFit_NoStrings"), Assert.Single(dialogs.Infos));
            Assert.Empty(dialogs.ObtAutoFits);
        }
        finally { ws.Dispose(); }
    }

    [SampleFact]
    public async Task Obt_AutoFit_UsedPowder_IsWhatTheWindowWorksOnAfter()
    {
        var ws = new Workspace(S, TimeSpan.FromMilliseconds(20));
        try
        {
            var doc = ws.Open(Samples.Load(Samples.Ladder));
            var dialogs = new FakeDialogs();
            var f = Make();
            var obt = new ObtViewModel(doc, UnitSet.Metric, S, null, new ObtPrefs { ChronoDistance = 0 }, dialogs)
            { NewAutoFit = (_, _, _) => f.Vm };
            var blt = obt.BltText;
            var faster = f.Truth.With("Ba", f.Truth.Get("Ba") * 1.2);
            dialogs.ObtAutoFitDoes = vm => { vm.Used = faster; return Task.CompletedTask; };
            await obt.AutoFitCommand.ExecuteAsync(null);
            Assert.Same(f.Vm, Assert.Single(dialogs.ObtAutoFits));
            Assert.NotEqual(blt, obt.BltText);
        }
        finally { ws.Dispose(); }
    }

    [SampleFact]
    public async Task Document_StartsFromTheLoad_WhenNoDbHasThePowder_AndUseSavesToTheUserDb()
    {
        var dir = Directory.CreateTempSubdirectory("grt-autofit-");
        var ws = new Workspace(S, TimeSpan.FromMilliseconds(20));
        try
        {
            var load = XDocument.Load(Samples.Load(Samples.Ladder));
            var truth = PowderModel.From(load);
            var mc = GrtLoad.Parse(load).P.mc;
            var path = Path.Combine(dir.FullName, "strings.grtload");
            Measured(truth, [mc * 0.97, mc * 1.02]).Save(path);
            var user = TestUserDb.Unused();
            var dialogs = new FakeDialogs();
            var vm = new DocumentViewModel(ws, ws.Open(path), ReloadingDb.Open(Path.Combine(dir.FullName, "no-such.db")), user, dialogs, a => a());

            var fit = vm.NewAutoFit(0, 0, 0);
            Assert.Equal(2, fit.Rows.Count);
            Assert.Equal(Strings.Format("AutoFit_FromLoad", $"{truth.Key.Maker} {truth.Key.Name}"), fit.OriginText);

            var fitted = truth.With("Ba", truth.Get("Ba") * 1.05);
            var name = ObtAutoFit.FittedName(truth.Key.Name, Day);
            Assert.True(await vm.AcceptFitAsync(new AutoFitAccept(fitted, name, null, truth.Key)));
            Assert.Contains(user.Entries("propellant"), e => e.Get("pname") == name);
            Assert.Equal(name, PowderModel.From(vm.Document.Snapshot()).Key.Name);
            Assert.Single(dialogs.Infos);

            vm.Document.Undo();
            Assert.Equal(truth.Key.Name, PowderModel.From(vm.Document.Snapshot()).Key.Name);
        }
        finally { ws.Dispose(); dir.Delete(true); }
    }
    /// <summary>Use with both fits: Gordon's copy in the user DB and the load, Kolbe's Ba as a User line of the original
    /// powder and as the load's own Ba; one Undo takes both out of the load.</summary>
    [SampleFact]
    public async Task Document_UseBoth_SavesTheKolbeLineUnderTheOriginal_InOneUndoStep()
    {
        var dir = Directory.CreateTempSubdirectory("grt-autofit-");
        var ws = new Workspace(S, TimeSpan.FromMilliseconds(20));
        try
        {
            var load = XDocument.Load(Samples.Load(Samples.Ladder));
            var truth = PowderModel.From(load);
            var mc = GrtLoad.Parse(load).P.mc;
            var path = Path.Combine(dir.FullName, "strings.grtload");
            Measured(truth, [mc * 0.97, mc * 1.02]).Save(path);
            var user = TestUserDb.Unused();
            var dialogs = new FakeDialogs();
            var store = Bnp1PowderStore.Load(Path.Combine(dir.FullName, "bnp1-powders.json"));
            var vm = new DocumentViewModel(ws, ws.Open(path), ReloadingDb.Open(Path.Combine(dir.FullName, "no-such.db")), user, dialogs, a => a())
            { Bnp1Store = store };

            var name = ObtAutoFit.FittedName(truth.Key.Name, Day);
            var line = new Bnp1Entry(Bnp1Base.Single, 0.5, "fitted", "Auto Fit", DateTime.UtcNow) { Name = ObtAutoFit.KolbeLineName(Day) };
            Assert.True(await vm.AcceptFitAsync(new AutoFitAccept(truth.With("Ba", truth.Get("Ba") * 1.05), name, line, truth.Key)));
            var saved = Assert.Single(store.Lines(truth.Key));
            Assert.Equal("Auto Fit 2026-12-02", saved.Name);
            Assert.Equal(name, PowderModel.From(vm.Document.Snapshot()).Key.Name);
            Assert.Equal(0.5, Bnp1LoadBa.Read(vm.Document.Snapshot())!.Ba);
            Assert.Single(dialogs.Infos);

            vm.Document.Undo();
            Assert.Equal(truth.Key.Name, PowderModel.From(vm.Document.Snapshot()).Key.Name);
            Assert.Null(Bnp1LoadBa.Read(vm.Document.Snapshot()));
            Assert.Single(store.Lines(truth.Key));   // the saved line stays, like the user DB entry
        }
        finally { ws.Dispose(); dir.Delete(true); }
    }
}
