// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.Views;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ BNP1 model: saved per user like Expert mode, and every place that shows BNP1 numbers says so.</summary>
[Collection("IconSet")]
public sealed class Bnp1SwitchTests : IDisposable
{
    static readonly Settings Bnp1 = new() { Model = InteriorModel.Bnp1, Bnp1Powder = _ => new Bnp1Powder(Bnp1Base.Single, 1.0e-8) };
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); }

    Workspace Ws(Settings s) { var w = new Workspace(s, TimeSpan.FromMilliseconds(20)); _own.Add(w); return w; }

    static async Task Applied(DocumentViewModel vm)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void On(object? _, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(vm.Curves) && vm.Curves.Count > 0) done.TrySetResult();
        }
        vm.PropertyChanged += On;
        if (vm.Curves.Count > 0) done.TrySetResult();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        vm.PropertyChanged -= On;
    }

    static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 500 && !done(); i++) await Task.Delay(20);
        Assert.True(done());
    }

    [Fact]
    public void Bnp1Switch_Persists_OffByDefault()
    {
        var ws = Ws(new Settings());
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(vm);
        vm.ModelPerTab = false;   // All load tabs: the workspace's settings
        Assert.False(vm.Bnp1Model);
        Assert.Null(vm.LastOpen().Bnp1Model);
        vm.ToggleBnp1ModelCommand.Execute(null);
        Assert.True(vm.Bnp1Model);
        Assert.Equal(InteriorModel.Bnp1, ws.Settings.Model);
        var saved = vm.LastOpen();
        Assert.Null(saved.Bnp1Model);   // Not kept, every start is Gordon's model

        var ws2 = Ws(new Settings());
        var vm2 = new MainWindowViewModel(ws2, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(vm2);
        vm2.LoadDrawingFlags(saved with { Bnp1Model = true });   // an older session saved in Kolbe's model
        Assert.False(vm2.Bnp1Model);
        Assert.Equal(InteriorModel.Grt, ws2.Settings.Model);
        vm2.LoadDrawingFlags(new LastOpen([], 0));
        Assert.False(vm2.Bnp1Model);   // missing -> off
        Assert.Equal(InteriorModel.Grt, ws2.Settings.Model);
    }

    [SampleFact]
    public async Task Bnp1Results_CarryLabel_GrtDoesNot()
    {
        var grt = Ws(new Settings());
        var gDoc = grt.Open(Samples.First);
        var gVm = new DocumentViewModel(grt, gDoc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(gVm);
        await Applied(gVm);
        Assert.Equal("", grt.StateOf(gDoc)!.Outcome!.Main.ModelLabel);
        Assert.Equal("", gVm.ModelLabel);
        Assert.Equal(gDoc.Get("caliber", "CaliberName"), gVm.ResultTitle);

        var ws = Ws(Bnp1);
        var doc = ws.Open(Samples.First);
        var vm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(vm);
        await Until(() => vm.HasModelLabel);   // a made-up Ba may not give numbers; the label is there all the same
        Assert.Equal("BNP1 model", ws.StateOf(doc)!.Outcome!.Main.ModelLabel);
        Assert.Equal("Kolbe's model", vm.ModelLabel);   // The user sees Kolbe's model; Core keeps its BNP1 tag
        Assert.True(vm.HasModelLabel);
    }

    [Fact]
    public void ModelText_NamesSeededBa()
    {
        Assert.Equal("", ResultView.ModelText(""));
        Assert.Equal("Kolbe's model", ResultView.ModelText("BNP1 model"));
        Assert.Equal("Kolbe's model, Ba seeded from Gordon's Reloading Tool for this load", ResultView.ModelText("BNP1 model, Ba seeded from GRT"));
    }

    [SampleFact]
    public void Export_IncludesModelLabel_OnlyInBnp1Mode()
    {
        var ws = Ws(new Settings());
        var doc = ws.Open(Samples.First);
        var grt = ResultsExport.Tree(doc, LadderDriver.Compute(doc.Snapshot(), new Settings()), UnitSet.Metric, ExportResultsConfig.Default, "o.xml");
        Assert.False(grt.ContainsKey("model"));
        var bnp = ResultsExport.Tree(doc, LadderDriver.Compute(doc.Snapshot(), Bnp1), UnitSet.Metric, ExportResultsConfig.Default, "o.xml");
        Assert.Equal("Kolbe's model", (string?)bnp["model"]);
        Assert.Equal(["File", "model"], bnp.Select(kv => kv.Key).Take(2));
    }

    [SampleFact]
    public void Report_SaysBnp1Model_OnlyInBnp1Mode()
    {
        var ws = Ws(new Settings());
        var doc = ws.Open(Samples.First);
        var page = "====Report====\n";
        Assert.DoesNotContain("Kolbe's model", new ReportValues(doc, LadderDriver.Compute(doc.Snapshot(), new Settings()), UnitSet.Metric).Expand(page));
        Assert.Contains("Kolbe's model",new ReportValues(doc, LadderDriver.Compute(doc.Snapshot(), Bnp1), UnitSet.Metric).Expand(page));
    }

    Bnp1PowderStore Store()
    {
        var dir = Directory.CreateTempSubdirectory("grt-bnp1-").FullName;
        return Bnp1PowderStore.Load(Path.Combine(dir, "bnp1-powders.json"));
    }

    [Fact]
    public void Toggle_SetsTheStoresSeedSettings_AndUsesItsResolver()
    {
        var ws = Ws(new Settings());
        var store = Store();
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a()) { Bnp1Store = store };
        _own.Add(vm);
        vm.ModelPerTab = false;   // All load tabs: the workspace's settings
        vm.Bnp1Model = true;
        Assert.Equal(InteriorModel.Bnp1, store.SeedSettings.Model);
        Assert.Same(ws.Settings, store.SeedSettings);
        Assert.NotNull(ws.Settings.Bnp1Powder);
        vm.Bnp1Model = false;
        Assert.Equal(InteriorModel.Grt, store.SeedSettings.Model);
    }

    [Fact]
    public void Startup_IsGordonsModel_EvenFromAKolbeSession_AndSetsSeedSettings()
    {
        var store = Store();
        var on = Bnp1Startup.Settings(new LastOpen([], 0, Bnp1Model: true), store);
        Assert.Equal(InteriorModel.Grt, on.Model);
        Assert.NotNull(on.Bnp1Powder);
        Assert.Same(on, store.SeedSettings);
        var off = Bnp1Startup.Settings(new LastOpen([], 0), store);
        Assert.Equal(InteriorModel.Grt, off.Model);
        Assert.Same(off, store.SeedSettings);
    }

    [Fact]
    public void Switch_IsSharedByAllWindows()
    {
        var ws = Ws(new Settings());
        var group = new MainWindows();
        var a = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), x => x(), group: group);
        var b = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), x => x(), group: group);
        _own.Add(a); _own.Add(b);
        a.ModelPerTab = false;   // All load tabs: the workspace's settings
        a.Bnp1Model = true;
        Assert.True(b.Bnp1Model);
        Assert.True(a.Sibling().Bnp1Model);
        Assert.Equal(InteriorModel.Bnp1, ws.Settings.Model);
    }

    [SampleAvaloniaFact]
    public void Header_ShowsTheModelLabel_OnlyForBnp1()
    {
        foreach (var (settings, expected) in new[] { (new Settings(), ""), (Bnp1, "Kolbe's model") })
        {
            var ws = Ws(settings);
            var doc = ws.Open(Samples.First);
            var dvm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
            _own.Add(dvm);
            var header = new DiagramHeaderView { DataContext = dvm };
            var w = new Window { Content = header };
            w.Show();
            try
            {
                var deadline = DateTime.UtcNow.AddSeconds(10);
                while (dvm.IsComputing && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(20); }
                Dispatcher.UIThread.RunJobs();
                var label = header.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ModelLabel");
                Assert.Equal(expected, label.Text ?? "");
                Assert.Equal(expected.Length > 0, label.IsEffectivelyVisible);
            }
            finally { w.Close(); }
        }
    }

    [SampleFact]
    public void ToolWindows_SayBnp1Model_OnlyInBnp1Mode()
    {
        foreach (var (settings, expected) in new[] { (new Settings(), ""), (Bnp1, "Kolbe's model") })
        {
            var ws = Ws(settings);
            var doc = ws.Open(Samples.Load(Samples.Ladder));
            var dvm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
            _own.Add(dvm);
            Assert.Equal(expected, dvm.NewObt(new ObtPrefs()).ModelLabel);
            Assert.Equal(expected, dvm.NewBallistic(new BallisticPrefs()).ModelLabel);
            var mc = dvm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "propellant" && f.Def.Name == "mc");
            var pm = new PowderMassViewModel(mc, doc, ws.Settings, new ComputeOutcome(Interior.Run(doc.Snapshot(), settings), []));
            Assert.Equal(expected, pm.ModelLabel);
            Assert.Equal(expected.Length > 0, pm.HasModelLabel);
            Assert.Equal(expected, dvm.NewPt().ModelLabel);
            Assert.Equal(expected, dvm.NewPowderSynthesis([]).ModelLabel);
        }
    }

    [SampleFact]
    public async Task Obt_UsesTheCurrentSettings_AfterASwitch()
    {
        var ws = Ws(new Settings());
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        var dvm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(dvm);
        await Applied(dvm);
        var obt = dvm.NewObt(new ObtPrefs());
        Assert.Equal("", obt.ModelLabel);
        var seeded = Store();   // seeds Ba from GRT, so BNP1 gives numbers
        var settings = Bnp1 with { Bnp1Powder = seeded.Resolve };
        seeded.SeedSettings = settings;
        // seed the powder from the document first: the OBT copy below (Ba and k x1.98) is a load GRT can't run, so it
        // can't be seeded itself; without this it raced the switch's recompute for the seed (and lost on a slow machine)
        Assert.NotNull(seeded.Resolve(doc.Snapshot()));
        ws.UseSettings(settings);
        obt.VelocityText = ObtTool.Run(ObtTool.WithPowder(doc.Snapshot(), 0.98), settings).MuzzleVelocity.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        obt.ChronoText = "0";
        await obt.ComputeCommand.ExecuteAsync(null);
        // the switch reached the OBT: calibrate-to-velocity is GRT's model only, so BNP1 mode refuses it
        Assert.Contains(obt.Messages, m => m.Text == Strings.Get("Obt_CalibrationBnp1"));
    }

    [SampleFact]
    public async Task Pt_UsesTheCurrentSettings_AfterASwitch()
    {
        var ws = Ws(new Settings());
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        var dvm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(dvm);
        await Applied(dvm);
        var pt = dvm.NewPt();
        Assert.Equal("", pt.ModelLabel);
        ws.UseSettings(Bnp1);
        pt.ColdVText = "850"; pt.NormalVText = "900"; pt.HotVText = "930";
        await pt.CalculateCommand.ExecuteAsync(null);
        Assert.Equal("Kolbe's model", pt.ModelLabel);
    }

    [SampleFact]
    public async Task PowderMass_UsesTheCurrentSettings_AfterASwitch()
    {
        var ws = Ws(new Settings());
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        var dvm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(dvm);
        await Applied(dvm);
        var pm = dvm.NewPowderMass();
        Assert.Equal("", pm.ModelLabel);
        var seeded = Store();
        var settings = Bnp1 with { Bnp1Powder = seeded.Resolve };
        seeded.SeedSettings = settings;
        ws.UseSettings(settings);
        pm.LoadRatio.Text = "90";
        var run = pm.CalculateCommand.ExecuteAsync(null);
        await Until(() => pm.ModelLabel.StartsWith("Kolbe's model", StringComparison.Ordinal));   // the search is slow: stop it once it has started
        pm.CalculateCommand.Cancel();
        try { await run; } catch (OperationCanceledException) { }
    }

    [SampleFact]
    public async Task PowderSynthesis_UsesTheCurrentSettings_AfterASwitch()
    {
        var ws = Ws(new Settings());
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        var dvm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(dvm);
        var cols = DbEntry.FromLoad("propellant", doc).ToDictionary(c => c.Column, c => c.Value, StringComparer.OrdinalIgnoreCase);
        var row = new Dictionary<string, string>(cols, StringComparer.OrdinalIgnoreCase) { ["pname"] = "P0", ["Br"] = "", ["Bp"] = "", ["Brp"] = "" };
        var vm = dvm.NewPowderSynthesis(PowderSearch.Rows([row], []));
        Assert.Equal("", vm.ModelLabel);
        vm.ToleranceText = "1000";
        vm.FindCommand.Execute(null);
        vm.SelectedFound = vm.Found.First();
        vm.AddCommand.Execute(null);
        vm.P.Enabled = true;
        vm.P.TargetText = "3740"; vm.P.MinText = "3700"; vm.P.MaxText = "3780";
        ws.UseSettings(Bnp1);
        vm.StartCommand.Execute(null);
        await Until(() => !vm.Busy && vm.ProgressText.Length > 0);
        Assert.Equal("Kolbe's model", vm.ModelLabel);
    }
}
