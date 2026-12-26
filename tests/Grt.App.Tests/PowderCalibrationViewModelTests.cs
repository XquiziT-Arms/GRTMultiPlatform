// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Powder Calibration..: the file list, the offsets, fit, save, apply.</summary>
public sealed class PowderCalibrationViewModelTests : IDisposable
{
    static readonly Settings S = new();
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("gmp-calvm-");
    readonly FakeDialogs _dialogs = new();
    readonly List<LoadDocument> _open = new();
    readonly List<LoadDocument> _reloaded = new();
    readonly CalibrationPrefs _prefs = new();
    readonly UserDb _user;

    public PowderCalibrationViewModelTests() => _user = new UserDb(Directory.CreateDirectory(Path.Combine(_dir.FullName, "user")).FullName);

    public void Dispose() => _dir.Delete(true);

    PowderCalibrationViewModel Vm(string? current = null, UnitSet? units = null) =>
        new(S, _user, _dialogs, () => _open, d => _reloaded.Add(d), _prefs, current, units == null ? null : () => units);

    /// <summary>The ladder sample with a Measurement tab of two charges measured 3 % under the model, saved as name.grtload.</summary>
    string Saved(string name, string? powder = null, bool pressure = false)
    {
        var doc = new LoadDocument(XDocument.Load(Samples.Load(Samples.Ladder)));
        if (powder != null) doc.Set("propellant", "pname", powder);
        var load = doc.Xml;
        var mc = GrtLoad.Parse(load).P.mc;
        var tab = new XElement("measurement", new XAttribute("index", 5), new XAttribute("title", "Measurement"));
        int i = 0;
        foreach (var kg in new[] { mc * 0.98, mc })
        {
            var r = LadderDriver.RunAt(load, S, kg);
            tab.Add(new XElement("charge", new XAttribute("name", $"C{++i}"), new XAttribute("value", kg.ToString("R", Inv)),
                new XElement("shot", new XAttribute("name", "Shot #1"),
                    new XAttribute("velocity", (0.97 * r.MuzzleVelocity).ToString("R", Inv)),
                    new XAttribute("pressure", (pressure ? r.MaxPressure : 0).ToString("R", Inv)))));
        }
        load.Descendants("appendix").Single().Add(tab);
        var path = Path.Combine(_dir.FullName, name + ".grtload");
        GrtLoadFile.Save(new LoadDocument(load), path);
        return path;
    }

    static double Ba(string path) => PowderModel.From(GrtLoadFile.Open(path).Xml).Get("Ba");

    [SampleFact]
    public async Task AddFiles_GroupsByPowder()
    {
        var (a, b, c) = (Saved("a"), Saved("b"), Saved("c", "H4350"));
        var vm = Vm();
        await vm.AddFilesAsync([a, b, c, a]);
        Assert.Equal(2, vm.Powders.Count);
        var first = vm.Powders.Single(p => p.Key.Name == "H4831");
        Assert.Equal(["a", "b"], first.Files.Select(f => f.Name));
        Assert.Equal(["c"], vm.Powders.Single(p => p.Key.Name == "H4350").Files.Select(f => f.Name));
        Assert.All(vm.Powders.SelectMany(p => p.Files), f => Assert.True(f.IsChecked));
    }

    [SampleFact]
    public async Task AddFiles_BadFile_LogsAndSkips()
    {
        var bad = Path.Combine(_dir.FullName, "bad.grtload");
        File.WriteAllText(bad, "not xml");
        var vm = Vm();
        await vm.AddFilesAsync([bad, Saved("a")]);
        Assert.Equal(["a"], Assert.Single(vm.Powders).Files.Select(f => f.Name));
        Assert.Contains(vm.Log, l => l.Contains("bad.grtload"));
        Assert.DoesNotContain(bad, _prefs.Files);
    }

    // Fit, Reset, Save and Apply were left grey after Add files; the buttons were never told the
    // powder's model had come in. Every command that needs a model must say so when the model comes or goes.
    [SampleFact]
    public async Task ModelChange_RefreshesTheButtons()
    {
        var vm = Vm();
        var commands = new[] { vm.FitCommand, vm.ResetCommand, vm.SaveToUserDbCommand, vm.ApplyToFilesCommand };
        var told = new HashSet<object>();
        foreach (var c in commands) c.CanExecuteChanged += (s, _) => told.Add(s!);
        Assert.All(commands, c => Assert.False(c.CanExecute(null)));
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        Assert.Equal(commands.Length, told.Count);
        Assert.All(commands, c => Assert.True(c.CanExecute(null)));
        told.Clear();
        vm.SelectedPowder = null;
        Assert.Equal(commands.Length, told.Count);
        Assert.All(commands, c => Assert.False(c.CanExecute(null)));
    }

    // A file added to the powder being shown was left out of the offsets until a tick was toggled.
    [SampleFact]
    public async Task AddFiles_ToTheShownPowder_RunsItsOffsets()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        Assert.Equal(2, vm.Offsets!.Rows.Count);
        await vm.AddFilesAsync([Saved("b")]);
        await vm.Computing;
        Assert.Equal(4, vm.Offsets!.Rows.Count);
    }

    // Files can be taken off the list again. Removing a file keeps its powder while it has others.
    [SampleFact]
    public async Task Remove_File_TakesItOffTheListAndRecomputes()
    {
        var (a, b) = (Saved("a"), Saved("b"));
        var vm = Vm();
        await vm.AddFilesAsync([a, b]);
        await vm.Computing;
        vm.SelectedNode = vm.Powders[0].Files[0];
        Assert.True(vm.RemoveCommand.CanExecute(null));
        vm.RemoveCommand.Execute(null);
        await vm.Computing;
        Assert.Equal([b], vm.Powders[0].Files.Select(f => f.Path));
        Assert.Equal([b], _prefs.Files);
        Assert.Equal(2, vm.Offsets!.Rows.Count);   // only b's two charges now
        Assert.True(File.Exists(a));               // the file itself is left alone
        Assert.Null(vm.SelectedNode);
        Assert.False(vm.RemoveCommand.CanExecute(null));
    }

    // Removing a powder removes all its files; the next powder is picked.
    [SampleFact]
    public async Task Remove_Powder_RemovesItsFilesAndPicksTheNext()
    {
        var (a, c) = (Saved("a"), Saved("c", "H4350"));
        var vm = Vm();
        await vm.AddFilesAsync([a, c]);
        vm.SelectedNode = vm.Powders[0];
        vm.RemoveCommand.Execute(null);
        await vm.Computing;
        Assert.Single(vm.Powders);
        Assert.Same(vm.Powders[0], vm.SelectedPowder);
        Assert.Equal([c], _prefs.Files);
        Assert.Equal(2, vm.Offsets!.Rows.Count);
    }

    // The last file of a powder takes the powder with it.
    [SampleFact]
    public async Task Remove_LastFile_RemovesThePowder()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        vm.SelectedNode = vm.Powders[0].Files[0];
        vm.RemoveCommand.Execute(null);
        Assert.Empty(vm.Powders);
        Assert.Null(vm.SelectedPowder);
        Assert.Null(vm.Model);
        Assert.Null(vm.Offsets);
    }

    // Clear empties the list after asking; No keeps it.
    [SampleFact]
    public async Task Clear_AsksThenEmptiesTheList()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a"), Saved("c", "H4350")]);
        await vm.Computing;
        _dialogs.Confirms.Enqueue(false);
        await vm.ClearCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Powders.Count);
        _dialogs.Confirms.Enqueue(true);
        await vm.ClearCommand.ExecuteAsync(null);
        await vm.Computing;
        Assert.Empty(vm.Powders);
        Assert.Empty(_prefs.Files);
        Assert.Null(vm.Model);
        Assert.Null(vm.Offsets);
        Assert.False(vm.ClearCommand.CanExecute(null));
    }

    [SampleFact]
    public async Task SelectPowder_SetsStartAndComputes()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a"), Saved("b")]);
        Assert.Same(vm.Powders[0], vm.SelectedPowder);   // the first powder is picked when none is
        await vm.Computing;
        Assert.NotNull(vm.Model);
        Assert.Same(vm.StartModel, vm.Model);
        Assert.Equal(4, vm.Offsets!.Rows.Count);
        Assert.All(vm.Offsets.Rows, r => Assert.Equal(0.03, r.VmaxDev!.Value, 6));
    }

    // Pc, pcd and pt are shown in the app's units, with the unit beside them.
    [SampleFact]
    public async Task Parameters_InTheAppsUnits()
    {
        var vm = Vm(units: UnitSet.Imperial);
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var m = vm.Model!;
        CalibrationParam P(string n) => vm.Parameters.Single(p => p.Name == n);
        Assert.Equal(UnitCatalog.Fahrenheit.FromBase(m.Get("pt")).ToString("G6", CultureInfo.CurrentCulture), P("pt").Text);
        Assert.Equal("°F", P("pt").Unit);
        Assert.Equal(UnitCatalog.PoundPerCubicFoot.FromBase(m.Get("pc")).ToString("G6", CultureInfo.CurrentCulture), P("pc").Text);
        Assert.Equal("lb/ft3", P("pcd").Unit);
        foreach (var n in new[] { "Ba", "k", "a0", "z1", "z2" })   // At most 5 decimals
            Assert.Equal(m.Get(n).ToString("0.#####", CultureInfo.CurrentCulture), P(n).Text);
        Assert.Equal(m.Get("a1").ToString("G6", CultureInfo.CurrentCulture), P("a1").Text);
        Assert.Equal("", P("Ba").Unit);
        var metric = Vm();
        await metric.AddFilesAsync([Saved("b")]);
        await metric.Computing;
        Assert.Equal("°C", metric.Parameters.Single(p => p.Name == "pt").Unit);
    }

    // Qex, pc and pcd have sliders and lock boxes (ticked at first: Fit leaves them until unticked), and
    // pc and pcd a unit picker; their sliders move in the unit picked.
    [SampleFact]
    public async Task QexPcPcd_SlidersLockBoxesAndUnitPicker()
    {
        UnitSet? told = null;
        var units = UnitSet.Metric;
        var vm = new PowderCalibrationViewModel(S, _user, _dialogs, () => _open, d => _reloaded.Add(d), _prefs, null, () => units,
            setUnits: u => { told = u; units = u; });
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        CalibrationParam P(string n) => vm.Parameters.Single(p => p.Name == n);
        foreach (var n in new[] { "Qex", "pc", "pcd" })
        {
            Assert.True(P(n).Lockable, n);
            Assert.True(P(n).IsLocked, n);
            Assert.True(P(n).HasRange, n);
            Assert.Contains(n, vm.Locked);
        }
        Assert.True(P("pc").HasUnitChoice && P("pcd").HasUnitChoice && !P("Qex").HasUnitChoice && !P("pt").HasUnitChoice);
        Assert.False(P("pc").ShowsUnitText);
        Assert.True(P("pt").ShowsUnitText);

        // the slider moves the value
        var start = vm.Model!;
        P("Qex").SliderValue = start.Get("Qex") + 100;
        Assert.Equal(start.Get("Qex") + 100, vm.Model!.Get("Qex"), 6);

        // pc in lb/ft³: picked in the window, the app is told, the text, slider and range follow
        Assert.Equal(0, P("pc").UnitIndex);
        P("pc").UnitIndex = 1;
        Assert.Equal(UnitCatalog.PoundPerCubicFoot, told!["pc", Quantity.Density]);
        Assert.Equal(UnitCatalog.KilogramPerCubicMetre, told["pcd", Quantity.Density]);
        Assert.Equal(1, P("pc").UnitIndex);
        Assert.Equal(0, P("pcd").UnitIndex);
        var lb = UnitCatalog.PoundPerCubicFoot;
        var pc = vm.Model!.Get("pc");
        Assert.Equal(lb.FromBase(pc).ToString("G6", CultureInfo.CurrentCulture), P("pc").Text);
        Assert.Equal(lb.FromBase(pc), P("pc").SliderValue, 6);
        Assert.Equal(lb.FromBase(500), P("pc").Minimum, 6);
        Assert.Equal(1 / lb.Factor, P("pc").SmallStep, 9);
        P("pc").SliderValue = 100;   // lb/ft³
        Assert.Equal(lb.ToBase(100), vm.Model!.Get("pc"), 6);

        // locked: Fit leaves them; unticked, Fit may move Qex
        await vm.FitCommand.ExecuteAsync(null);
        Assert.Equal(lb.ToBase(100), vm.Model!.Get("pc"), 6);
        Assert.Equal(start.Get("Qex") + 100, vm.Model!.Get("Qex"), 6);
        Assert.Equal(start.Get("pcd"), vm.Model!.Get("pcd"), 6);
        P("Qex").IsLocked = false;
        Assert.DoesNotContain("Qex", vm.Locked);
        foreach (var n in new[] { "Ba", "a0", "k" }) P(n).IsLocked = true;
        vm.ResetCommand.Execute(null);   // the loads' model again: 3 % too fast, so Qex has something to fit
        await vm.Computing;
        var before = vm.Model!.Get("Qex");
        await vm.FitCommand.ExecuteAsync(null);
        Assert.NotEqual(before, vm.Model!.Get("Qex"));
    }

    /// <summary>The parameters follow a unit change in the main window while the window stays open.</summary>
    [SampleFact]
    public async Task RefreshUnits_ParametersFollowTheAppsUnits()
    {
        var units = UnitSet.Metric;
        var vm = new PowderCalibrationViewModel(S, _user, _dialogs, () => _open, d => _reloaded.Add(d), _prefs, null, () => units);
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var pt = vm.Parameters.Single(p => p.Name == "pt");
        Assert.Equal("°C", pt.Unit);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        units = UnitSet.Imperial;
        vm.RefreshUnits();
        Assert.Equal("°F", pt.Unit);
        Assert.Equal(UnitCatalog.Fahrenheit.FromBase(vm.Model!.Get("pt")).ToString("G6", CultureInfo.CurrentCulture), pt.Text);
        Assert.Contains(nameof(vm.Units), changed);
    }

    [SampleFact]
    public async Task SetModel_Twice_ShowsOnlyLatest()
    {
        var a = Saved("a");
        var vm = Vm();
        await vm.AddFilesAsync([a]);
        await vm.Computing;
        var start = vm.Model!;
        var m1 = start.With("Ba", start.Get("Ba") * 1.2);
        var m2 = start.With("Ba", start.Get("Ba") * 0.9);
        vm.SetModel(m1);
        vm.SetModel(m2);
        await vm.Computing;
        Assert.Same(m2, vm.Model);
        var expected = PowderCalibration.Compute(m2, [PowderCalibration.Read(a)], S);
        Assert.Equal(expected.Rows.Select(r => r.PredictedMs), vm.Offsets!.Rows.Select(r => r.PredictedMs));
    }

    [SampleFact]
    public async Task Reset_RestoresStart()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var start = vm.Model!;
        vm.SetModel(start.With("Ba", start.Get("Ba") * 1.2));
        await vm.Computing;
        vm.ResetCommand.Execute(null);
        await vm.Computing;
        Assert.Same(start, vm.Model);
        Assert.All(vm.Offsets!.Rows, r => Assert.Equal(0.03, r.VmaxDev!.Value, 6));
    }

    // Each charge in the offsets list can be ticked off: still listed, but not in the stats or the fit.
    [SampleFact]
    public async Task ChargeTickedOff_StaysListed_LeftOutOfStatsAndFit()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a"), Saved("b")]);
        await vm.Computing;
        Assert.Equal(4, vm.Offsets!.Vmax!.Count);
        var row = vm.Offsets.Rows[3];
        vm.SetChargeOn(row, false);
        Assert.Equal(4, vm.Offsets!.Rows.Count);
        Assert.True(vm.Offsets.Rows[3].Off);
        Assert.Equal(3, vm.Offsets.Vmax!.Count);   // at once, without a new run
        vm.EditModel(vm.Model!.With("Ba", vm.Model!.Get("Ba") * 1.01));   // a new run keeps it off
        await vm.Computing;
        Assert.True(vm.Offsets!.Rows[3].Off);
        Assert.Equal(3, vm.Offsets.Vmax!.Count);
        await vm.FitCommand.ExecuteAsync(null);
        Assert.True(vm.Offsets!.Rows[3].Off);
        Assert.Equal(3, vm.Offsets.Vmax!.Count);
        vm.SetChargeOn(vm.Offsets.Rows[3], true);
        Assert.False(vm.Offsets!.Rows[3].Off);
        Assert.Equal(4, vm.Offsets.Vmax!.Count);

        // every charge off: Fit has nothing to fit and leaves the model alone
        foreach (var r in vm.Offsets.Rows) vm.SetChargeOn(r, false);
        Assert.Null(vm.Offsets!.Vmax);
        var model = vm.Model;
        var logged = vm.Log.Count;
        await vm.FitCommand.ExecuteAsync(null);
        Assert.Same(model, vm.Model);
        Assert.Equal(logged, vm.Log.Count);
    }

    [SampleFact]
    public async Task Fit_LowersTheOffsetsAndLogs()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a"), Saved("b")]);
        await vm.Computing;
        var logged = vm.Log.Count;
        await vm.FitCommand.ExecuteAsync(null);
        Assert.False(vm.Busy);
        Assert.NotSame(vm.StartModel, vm.Model);
        Assert.True(Math.Abs(vm.Offsets!.Vmax!.Average) < 0.005);
        Assert.True(vm.Log.Count > logged);
    }

    /// <summary>Pressing Fit again on a fit's result moved pn, a0 and z1. The window anchors the fit on its
    /// start model, so the second Fit gives the first one's model back.</summary>
    [SampleTheory]
    [InlineData(0.5)]
    [InlineData(0.25)]
    public async Task Fit_Again_GivesTheSameModel(double weight)
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a"), Saved("b")]);
        await vm.Computing;
        vm.PressureWeight = weight;
        await vm.FitCommand.ExecuteAsync(null);
        var first = vm.Model!;
        await vm.FitCommand.ExecuteAsync(null);
        foreach (var n in PowderCalibrationFit.Fitted)
            Assert.Equal(first.Get(n), vm.Model!.Get(n));
    }

    /// <summary>Asking whether the window may close stops nothing: a quit cancelled later (another window's Cancel)
    /// leaves the offsets being worked out (review final m5). The window stops its work when it closes.</summary>
    [SampleFact]
    public async Task CanClose_DoesNotStopTheRunningOffsets()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a"), Saved("b")]);
        await vm.Computing;
        await vm.FitCommand.ExecuteAsync(null);
        await vm.Computing;
        Assert.True(vm.HasUnsavedFit);
        vm.SelectedNode = vm.Powders[0].Files[0];
        vm.RemoveCommand.Execute(null);   // the offsets are worked out again
        _dialogs.Confirms.Enqueue(true);
        Assert.True(await vm.CanCloseAsync());
        await vm.Computing;
        Assert.Equal(2, vm.Offsets!.Rows.Count);
    }

    /// <summary>A fit not yet saved or applied is asked about before the window closes; declining keeps it.</summary>
    [SampleFact]
    public async Task Close_AfterAnUnsavedFit_Asks_ResetForgetsIt()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a"), Saved("b")]);
        await vm.Computing;
        Assert.False(vm.HasUnsavedFit);
        Assert.True(await vm.CanCloseAsync());
        await vm.FitCommand.ExecuteAsync(null);
        Assert.True(vm.HasUnsavedFit);
        _dialogs.Confirms.Enqueue(false);
        Assert.False(await vm.CanCloseAsync());
        _dialogs.Confirms.Enqueue(true);
        Assert.True(await vm.CanCloseAsync());
        vm.ResetCommand.Execute(null);
        Assert.False(vm.HasUnsavedFit);
    }

    /// <summary>A model tuned by hand (typed or slid) is unsaved work like a fit: close asks, Save forgets it.</summary>
    [SampleFact]
    public async Task HandEdit_IsUnsaved_CloseAsks_SaveForgetsIt()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var ba = vm.Parameters.Single(p => p.Name == "Ba");
        ba.Text = "0.55";
        Assert.True(vm.HasUnsavedFit);
        Assert.False(await vm.CanCloseAsync());   // no confirm queued: No
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.False(vm.HasUnsavedFit);
        ba.SliderValue = ba.Minimum + (ba.Maximum - ba.Minimum) / 3;
        Assert.True(vm.HasUnsavedFit);
        vm.ResetCommand.Execute(null);
        Assert.False(vm.HasUnsavedFit);
    }

    /// <summary>Picking another powder with unsaved changes to the model asks first; No keeps the powder
    /// and the model, Yes shows the other powder. With nothing unsaved it does not ask.</summary>
    [SampleFact]
    public async Task SelectPowder_WithUnsavedChanges_Asks()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a"), Saved("c", "H4350")]);
        await vm.Computing;
        var first = vm.SelectedPowder!;
        var other = vm.Powders.Single(p => p != first);
        vm.Parameters.Single(p => p.Name == "Ba").Text = "0.55";
        var edited = vm.Model;
        Assert.False(await vm.SelectPowderAsync(other));   // no confirm queued: No
        Assert.Same(first, vm.SelectedPowder);
        Assert.Same(edited, vm.Model);
        Assert.Equal(Strings.Get("Calibration_SwitchUnsaved"), _dialogs.Asked.Last());
        _dialogs.Confirms.Enqueue(true);
        Assert.True(await vm.SelectPowderAsync(other));
        Assert.Same(other, vm.SelectedPowder);
        Assert.False(vm.HasUnsavedFit);
        var asked = _dialogs.Asked.Count;
        Assert.True(await vm.SelectPowderAsync(first));
        Assert.Same(first, vm.SelectedPowder);
        Assert.Equal(asked, _dialogs.Asked.Count);
    }

    [SampleFact]
    public async Task Fit_PowderChangedMidFit_DropsTheResult()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a"), Saved("c", "H4350")]);
        await vm.Computing;
        var other = vm.Powders.Single(p => p != vm.SelectedPowder);
        var fit = vm.FitCommand.ExecuteAsync(null);
        vm.SelectedPowder = other;
        await fit;
        await vm.Computing;
        Assert.Equal(other.Key, vm.Model!.Key);
        Assert.Same(vm.StartModel, vm.Model);
        Assert.Contains(vm.Log, l => l.Contains(other.Key.ToString()) || l.Contains("H4831"));
    }

    [SampleFact]
    public async Task ApplyToFiles_SkipsChangedOpenTab()
    {
        var (a, b) = (Saved("a"), Saved("b"));
        var bytes = File.ReadAllBytes(a);
        var docA = GrtLoadFile.Open(a);
        docA.SetNumber("propellant", "Ba", 0.5);   // unsaved changes
        var docB = GrtLoadFile.Open(b);
        _open.AddRange([docA, docB]);
        var vm = Vm();
        await vm.AddFilesAsync([a, b]);
        await vm.Computing;
        vm.SetModel(vm.Model!.With("Ba", 0.777));
        _dialogs.Confirms.Enqueue(true);
        await vm.ApplyToFilesCommand.ExecuteAsync(null);
        var asked = _dialogs.Asked.Last();
        Assert.Contains("a.grtload", asked);
        Assert.Contains("b.grtload", asked);
        Assert.Equal(bytes, File.ReadAllBytes(a));
        Assert.Equal(0.777, Ba(b), 12);
        Assert.Equal([docB], _reloaded);
        Assert.Contains(vm.Log, l => l.Contains("a.grtload") && l.Contains(PowderCalibrationSave.Unsaved));
    }

    /// <summary>After Apply to files the model is what the files hold: the grey start curve and Reset go
    /// to it, not to the model from before the Apply.</summary>
    [SampleFact]
    public async Task ApplyToFiles_ResetThenGoesToTheAppliedModel()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a"), Saved("b")]);
        await vm.Computing;
        vm.EditModel(vm.Model!.With("Ba", 0.777));
        var applied = vm.Model!;
        _dialogs.Confirms.Enqueue(true);
        await vm.ApplyToFilesCommand.ExecuteAsync(null);
        await vm.Computing;
        Assert.Same(applied, vm.StartModel);
        Assert.False(vm.HasUnsavedFit);
        vm.EditModel(applied.With("Ba", 0.8));
        vm.ResetCommand.Execute(null);
        await vm.Computing;
        Assert.Equal(0.777, vm.Model!.Get("Ba"), 12);
    }

    /// <summary>The offsets run each file at its own pt, so the pt row says what it does.</summary>
    [SampleFact]
    public async Task PtRow_SaysTheOffsetsUseEachFilesOwnTemperature()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        Assert.Equal(Strings.Get("Calibration_PtTip"), vm.Parameters.Single(p => p.Name == "pt").Tip);
    }

    [SampleFact]
    public async Task ApplyToFiles_NotConfirmed_WritesNothing()
    {
        var a = Saved("a");
        var bytes = File.ReadAllBytes(a);
        var vm = Vm();
        await vm.AddFilesAsync([a]);
        await vm.Computing;
        vm.SetModel(vm.Model!.With("Ba", 0.777));
        await vm.ApplyToFilesCommand.ExecuteAsync(null);   // no confirm queued: No
        Assert.Equal(bytes, File.ReadAllBytes(a));
    }

    [SampleFact]
    public async Task SaveToUserDb_NewEntryUsesCopyName()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        vm.SetModel(vm.Model!.With("Ba", 0.777));
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        var e = Assert.Single(_user.Entries("propellant"));
        Assert.Equal(PowderCalibrationSave.CopyName(vm.Model!.Key, DateTime.Today), e.Get("pname"));
        Assert.Equal(0.777, GrtLoad.Val(e.Get("Ba")), 12);
        Assert.Empty(_dialogs.CalibrationSaves);
    }

    // A second save the same day is stored as "… Copy1"; the log and the message give that name.
    [SampleFact]
    public async Task SaveToUserDb_SecondSameDay_MessageHasTheSavedName()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var name = PowderCalibrationSave.CopyName(vm.Model!.Key, DateTime.Today);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        vm.SetModel(vm.Model!.With("Ba", 0.777));
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Equal(2, _user.Entries("propellant").Count);
        Assert.Contains(_user.Entries("propellant"), e => e.Get("pname") == name + " Copy1");
        Assert.Equal(Strings.Format("UserDb_Added", name + " Copy1"), _dialogs.Infos[^1]);
        Assert.Equal(Strings.Format("Calibration_Saved", name + " Copy1"), vm.Log[^1]);
    }

    [SampleFact]
    public async Task SaveToUserDb_UserEntry_Update()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        _user.Add("propellant", PowderCalibrationSave.ToEntry(vm.Model!, vm.Model!.Key.Name));
        vm.SetModel(vm.Model!.With("Ba", 0.777));
        _dialogs.CalibrationSaves.Enqueue(CalibrationSaveChoice.Update);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        var e = Assert.Single(_user.Entries("propellant"));
        Assert.Equal(vm.Model!.Key.Name, e.Get("pname"));
        Assert.Equal(0.777, GrtLoad.Val(e.Get("Ba")), 12);
    }

    // Save to User DB ▸ Save Copy ▸ OK opens the new copy in the DB editor for notes; an Update doesn't.
    [SampleFact]
    public async Task SaveToUserDb_Copy_OpensTheCopyInTheEditor_NotesSaved()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var key = vm.Model!.Key;
        _user.Add("propellant", PowderCalibrationSave.ToEntry(vm.Model!, key.Name));
        vm.SetModel(vm.Model!.With("Ba", 0.777));
        var copyName = PowderCalibrationSave.CopyName(key, DateTime.Today);
        var edited = new List<EntryEditorViewModel>();
        _dialogs.OnEdit = e => { edited.Add(e); e.Notes = "Lot 1234, fitted to 3 loads"; return true; };

        _dialogs.CalibrationSaves.Enqueue(CalibrationSaveChoice.Update);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Empty(edited);

        _dialogs.CalibrationSaves.Enqueue(CalibrationSaveChoice.Copy);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        var editor = Assert.Single(edited);
        Assert.Equal("propellant", editor.Table);
        Assert.True(editor.HasNotes);
        Assert.Contains(Strings.Format("UserDb_Added", copyName), _dialogs.Infos);   // the OK came first
        var copy = _user.Entries("propellant").Single(e => e.Get("pname") == copyName);
        Assert.Equal("Lot 1234, fitted to 3 loads", copy.Get("descr"));
        Assert.Equal(0.777, GrtLoad.Val(copy.Get("Ba")), 12);
        Assert.Equal(2, _user.Entries("propellant").Count);
    }

    // Apply to load files and Save had no undo. Undo takes back the last one, newest first.
    [SampleFact]
    public async Task Undo_Apply_PutsTheFilesBack()
    {
        var (a, b) = (Saved("a"), Saved("b"));
        var (bytesA, bytesB) = (File.ReadAllBytes(a), File.ReadAllBytes(b));
        var docB = GrtLoadFile.Open(b);
        _open.Add(docB);
        var vm = Vm();
        await vm.AddFilesAsync([a, b]);
        await vm.Computing;
        var start = vm.StartModel;
        Assert.False(vm.UndoWriteCommand.CanExecute(null));
        vm.EditModel(vm.Model!.With("Ba", 0.777));
        _dialogs.Confirms.Enqueue(true);
        await vm.ApplyToFilesCommand.ExecuteAsync(null);
        await vm.Computing;
        Assert.Equal(0.777, Ba(a), 12);
        Assert.True(vm.UndoWriteCommand.CanExecute(null));
        _reloaded.Clear();
        await vm.UndoWriteCommand.ExecuteAsync(null);
        await vm.Computing;
        Assert.Equal(bytesA, File.ReadAllBytes(a));
        Assert.Equal(bytesB, File.ReadAllBytes(b));
        Assert.Equal([docB], _reloaded);   // the open tab shows the file as it is again
        Assert.Same(start, vm.StartModel);
        Assert.Equal(0.777, vm.Model!.Get("Ba"), 12);   // the fit on screen stays
        Assert.True(vm.HasUnsavedFit);
        Assert.Contains(Strings.Format("Calibration_UndoneFile", "a.grtload"), vm.Log);
        Assert.False(vm.UndoWriteCommand.CanExecute(null));
    }

    [SampleFact]
    public async Task Undo_Apply_FileChangedSince_IsLeftAsItIs()
    {
        var (a, b) = (Saved("a"), Saved("b"));
        var bytesB = File.ReadAllBytes(b);
        var vm = Vm();
        await vm.AddFilesAsync([a, b]);
        await vm.Computing;
        vm.SetModel(vm.Model!.With("Ba", 0.777));
        _dialogs.Confirms.Enqueue(true);
        await vm.ApplyToFilesCommand.ExecuteAsync(null);
        var doc = GrtLoadFile.Open(a);
        doc.SetNumber("propellant", "Ba", 0.5);
        GrtLoadFile.Save(doc, a);   // saved again elsewhere after the Apply
        var changed = File.ReadAllBytes(a);
        await vm.UndoWriteCommand.ExecuteAsync(null);
        Assert.Equal(changed, File.ReadAllBytes(a));
        Assert.Equal(bytesB, File.ReadAllBytes(b));
        Assert.Contains(Strings.Format("Calibration_UndoChanged", "a.grtload"), vm.Log);
    }

    [SampleFact]
    public async Task Undo_SaveCopy_TakesTheCopyOut()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        vm.EditModel(vm.Model!.With("Ba", 0.777));
        _dialogs.OnEdit = e => { e.Notes = "lot 7"; return true; };   // the copy is edited in the DB editor first
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        var name = Assert.Single(_user.Entries("propellant")).Get("pname");
        await vm.UndoWriteCommand.ExecuteAsync(null);
        Assert.Empty(_user.Entries("propellant"));
        Assert.Equal(Strings.Format("Calibration_UndoneCopy", name), vm.Log[^1]);
        Assert.True(vm.HasUnsavedFit);
    }

    [SampleFact]
    public async Task Undo_SaveUpdate_PutsTheEntryBack()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var own = _user.Add("propellant", PowderCalibrationSave.ToEntry(vm.Model!, vm.Model!.Key.Name).With("descr", "mine"));
        vm.SetModel(vm.Model!.With("Ba", 0.777));
        _dialogs.CalibrationSaves.Enqueue(CalibrationSaveChoice.Update);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Equal(0.777, GrtLoad.Val(Assert.Single(_user.Entries("propellant")).Get("Ba")), 12);
        await vm.UndoWriteCommand.ExecuteAsync(null);
        var back = Assert.Single(_user.Entries("propellant"));
        Assert.True(back.SameAs(own));
        Assert.Equal(own.Get("Ba"), back.Get("Ba"));
        Assert.Equal("mine", back.Get("descr"));
        Assert.Equal(Strings.Format("Calibration_UndoneEntry", vm.Model!.Key.Name), vm.Log[^1]);
    }

    [SampleFact]
    public async Task Undo_SaveUpdate_EntryChangedSince_IsLeftAsItIs()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        _user.Add("propellant", PowderCalibrationSave.ToEntry(vm.Model!, vm.Model!.Key.Name));
        vm.SetModel(vm.Model!.With("Ba", 0.777));
        _dialogs.CalibrationSaves.Enqueue(CalibrationSaveChoice.Update);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        var saved = Assert.Single(_user.Entries("propellant"));
        _user.Update("propellant", saved, saved.With("descr", "edited in the DB editor"));
        await vm.UndoWriteCommand.ExecuteAsync(null);
        Assert.Equal("edited in the DB editor", Assert.Single(_user.Entries("propellant")).Get("descr"));
        Assert.Equal(Strings.Format("Calibration_UndoChanged", vm.Model!.Key.Name), vm.Log[^1]);
    }

    [SampleFact]
    public async Task Undo_TakesBackTheNewestFirst()
    {
        var a = Saved("a");
        var bytes = File.ReadAllBytes(a);
        var vm = Vm();
        await vm.AddFilesAsync([a]);
        await vm.Computing;
        vm.SetModel(vm.Model!.With("Ba", 0.777));
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        _dialogs.Confirms.Enqueue(true);
        await vm.ApplyToFilesCommand.ExecuteAsync(null);
        await vm.UndoWriteCommand.ExecuteAsync(null);
        Assert.Equal(bytes, File.ReadAllBytes(a));
        Assert.Single(_user.Entries("propellant"));
        await vm.UndoWriteCommand.ExecuteAsync(null);
        Assert.Empty(_user.Entries("propellant"));
        Assert.False(vm.UndoWriteCommand.CanExecute(null));
    }

    [SampleFact]
    public async Task FileList_IsRememberedBetweenSessions()
    {
        var (a, b) = (Saved("a"), Saved("b"));
        var vm = Vm();
        await vm.AddFilesAsync([a]);
        await vm.AddFilesAsync([b]);
        var again = Vm(current: b);
        await again.Ready;
        Assert.Equal([a, b], again.Powders.SelectMany(p => p.Files).Select(f => f.Path));
        Assert.Equal([a, b], _prefs.Files);

        var file = Path.Combine(_dir.FullName, "session.json");
        LastOpen.Write(file, new LastOpen([], 0, CalibrationFiles: _prefs.Files));
        Assert.Equal([a, b], LastOpen.Read(file).CalibrationFiles);
    }

    // After Remove or Clear, the window opened again with the load open in the main window back in the
    // list. It opens with only its own list, as it was left; an emptied list stays empty.
    [SampleFact]
    public async Task Reopened_KeepsItsOwnList_TheOpenLoadIsNotAdded()
    {
        var (a, open) = (Saved("a"), Saved("open"));
        var vm = Vm();
        await vm.AddFilesAsync([a, open]);
        _dialogs.Confirms.Enqueue(true);
        await vm.ClearCommand.ExecuteAsync(null);
        var cleared = Vm(current: open);
        await cleared.Ready;
        Assert.Empty(cleared.Powders);
        Assert.Empty(_prefs.Files);

        await cleared.AddFilesAsync([a]);
        var again = Vm(current: open);
        await again.Ready;
        Assert.Equal([a], again.Powders.SelectMany(p => p.Files).Select(f => f.Path));
        Assert.Equal([a], _prefs.Files);
    }

    // A comma locale must still accept a typed ".".
    [SampleFact]
    public async Task Parameters_TypedPoint_AcceptedOnCommaLocale()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var vm = Vm();
            await vm.AddFilesAsync([Saved("a")]);
            await vm.Computing;
            var ba = vm.Parameters.Single(p => p.Name == "Ba");
            ba.Text = "0.55";
            Assert.Equal(0.55, vm.Model!.Get("Ba"), 12);
            ba.Text = "0,56";
            Assert.Equal(0.56, vm.Model!.Get("Ba"), 12);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    // GRT's grid lists 13 rows and every one can be typed; only the fit's Ba, a0, z1, z2 lock.
    [SampleFact]
    public async Task Parameters_GrtRows_AllTypeable_FitRowsLock()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        Assert.Equal(["Qex", "k", "Ba", "a0", "a1", "z1", "z2", "pn", "eta", "pc", "pcd", "pt", "tcc", "tch"],
            vm.Parameters.Select(p => p.Name));
        // Qex, pc and pcd lock too
        Assert.All(vm.Parameters, p => Assert.Equal(p.Name is "Ba" or "a0" or "z1" or "z2" or "k" or "Qex" or "pc" or "pcd" or "pn", p.Lockable));
        CalibrationParam P(string n) => vm.Parameters.Single(p => p.Name == n);
        P("Ba").Text = "55";
        Assert.Equal(20, vm.Model!.Get("Ba"), 12);
        Assert.Equal(vm.Model.Get("Ba").ToString("G6", CultureInfo.CurrentCulture), P("Ba").Text);
        P("z1").IsLocked = true;
        Assert.Contains("z1", vm.Locked);
        P("z1").IsLocked = false;
        Assert.DoesNotContain("z1", vm.Locked);
    }

    [SampleFact]
    public async Task Parameters_TypedOtherRow_ChangesModelAndRunsOffsets()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var before = vm.Offsets!;
        var qex = vm.Model!.Get("Qex") * 1.1;
        vm.Parameters.Single(p => p.Name == "Qex").Text = qex.ToString("R", CultureInfo.CurrentCulture);
        Assert.Equal(qex, vm.Model!.Get("Qex"), 9);
        await vm.Computing;
        Assert.NotSame(before, vm.Offsets);
        Assert.NotEqual(before.Rows[0].PredictedMs, vm.Offsets!.Rows[0].PredictedMs);
        vm.Parameters.Single(p => p.Name == "tch").Text = "0.25";
        Assert.Equal(0.25, vm.Model!.Get("tch"), 12);
    }

    [SampleFact]
    public async Task Parameters_TypedInAppUnits_StoredInBase()
    {
        var vm = Vm(units: UnitSet.Imperial);
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        vm.Parameters.Single(p => p.Name == "pt").Text = 77.ToString(CultureInfo.CurrentCulture);
        Assert.Equal(25, vm.Model!.Get("pt"), 6);
        vm.Parameters.Single(p => p.Name == "pc").Text = 100.ToString(CultureInfo.CurrentCulture);
        Assert.Equal(UnitCatalog.PoundPerCubicFoot.ToBase(100), vm.Model!.Get("pc"), 9);
    }

    [SampleFact]
    public async Task Parameters_BadValue_RunFailsWithoutCrash()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        vm.Parameters.Single(p => p.Name == "k").Text = "0";
        await vm.Computing;
        Assert.NotNull(vm.Offsets);
    }

    [SampleFact]
    public async Task AddFilesCommand_AddsPickedLoads()
    {
        var a = Saved("a");
        var vm = Vm();
        _dialogs.ImportFiles.Enqueue([a]);
        await vm.AddFilesCommand.ExecuteAsync(null);
        Assert.Equal(a, Assert.Single(vm.Powders).Files.Single().Path);
    }

    // Add files.. ▸ From open loads adds every load open in GMP; one never saved has no file and is logged.
    [SampleFact]
    public async Task AddOpenLoads_AddsEveryOpenSavedLoad_LogsUnsaved()
    {
        var (a, c) = (Saved("a"), Saved("c", "H4350"));
        _open.Add(GrtLoadFile.Open(a));
        _open.Add(new LoadDocument(XDocument.Load(Samples.Load(Samples.Ladder))));
        _open.Add(GrtLoadFile.Open(c));
        var vm = Vm();
        await vm.Ready;
        await vm.AddOpenLoadsCommand.ExecuteAsync(null);
        Assert.Equal(new[] { a, c }, vm.Powders.SelectMany(p => p.Files).Select(f => f.Path).Order());
        Assert.Equal(2, vm.Powders.Count);
        Assert.Contains(Strings.Get("Calibration_SaveFirst"), vm.Log);
        Assert.Equal(new[] { a, c }, _prefs.Files.Order());
        await vm.AddOpenLoadsCommand.ExecuteAsync(null);   // already listed: nothing twice
        Assert.Equal(2, vm.Powders.Sum(p => p.Files.Count));
    }

    // Hovering a value shows its limits; the fitted values (the ones the window clamps) get a slider too.
    [SampleFact]
    public async Task Parameters_LimitedValue_ShowsItsRangeAndASlider()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var ba = vm.Parameters.Single(p => p.Name == "Ba");
        Assert.True(ba.HasRange);
        Assert.Equal(0.1, ba.Minimum, 12);
        Assert.Equal(20, ba.Maximum, 12);
        Assert.Contains(0.1.ToString(CultureInfo.CurrentCulture), ba.Tip);
        Assert.Contains(20.ToString(CultureInfo.CurrentCulture), ba.Tip);
        var eta = vm.Parameters.Single(p => p.Name == "eta");   // Qex has a range
        Assert.False(eta.HasRange);
        Assert.Equal(Strings.Get("Calibration_NoRange"), eta.Tip);
    }

    // Code review: with no powder there is no range, so the old limits are not left in the tip.
    [SampleFact]
    public async Task Parameters_NoPowder_DropsTheRangeTip()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        vm.SelectedPowder = null;
        var ba = vm.Parameters.Single(p => p.Name == "Ba");
        Assert.False(ba.HasRange);
        Assert.Equal(Strings.Get("Calibration_NoRange"), ba.Tip);
    }

    [SampleFact]
    public async Task Parameters_Slider_ChangesModelAndRunsOffsets()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var before = vm.Offsets!;
        var ba = vm.Parameters.Single(p => p.Name == "Ba");
        ba.SliderValue = 2.5;
        Assert.Equal(2.5, vm.Model!.Get("Ba"), 9);
        Assert.Equal(2.5.ToString("G6", CultureInfo.CurrentCulture), ba.Text);
        await vm.Computing;
        Assert.NotSame(before, vm.Offsets);
    }

    // z2 is kept 0.05 above z1, so its slider starts there.
    [SampleFact]
    public async Task Parameters_Z2Range_FollowsZ1()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        vm.Parameters.Single(p => p.Name == "z1").Text = 0.5.ToString(CultureInfo.CurrentCulture);
        Assert.Equal(0.55, vm.Parameters.Single(p => p.Name == "z2").Minimum, 9);
    }

    /// <summary>An engine failure in the offsets run or a fit is logged; the window stays usable.</summary>
    [SampleFact]
    public async Task EngineFailure_IsLogged_NotThrown()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var files = vm.SelectedPowder!.Files;
        files[0] = new CalibrationFileNode(files[0].File with { Load = new XDocument(new XElement("x")) }, () => { });
        var failed = Strings.Format("Compute_Failed", "");

        vm.SetModel(vm.Model!);
        await vm.Computing;
        Assert.Null(vm.Offsets);
        Assert.StartsWith(failed, vm.Log.Last());

        int logged = vm.Log.Count;
        await vm.FitCommand.ExecuteAsync(null);
        Assert.True(vm.Log.Count > logged);
        Assert.StartsWith(failed, vm.Log.Last());
        Assert.False(vm.Busy);
    }

    static IEnumerable<string> RowWarnings(PowderCalibrationViewModel vm) => vm.Offsets!.Rows.Where(r => !r.Off)
        .Select(r => string.Join("; ", PowderCalibration.DataRuleWarnings(r, r.LoadRatio ?? 1).Select(Strings.Get)))
        .Where(t => t.Length > 0);

    // The data-rule warnings show in Gordon's model too, under a heading without "BNP1".
    [SampleFact]
    public async Task Warnings_GordonsModel_DataRulesUnderTheirOwnHeading()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        Assert.False(vm.ShowKolbe);
        Assert.Equal(Strings.Get("Calibration_Warnings"), vm.WarningsHeading);
        Assert.DoesNotContain("Kolbe", vm.WarningsHeading);
        var rows = vm.Warnings.Where(w => w.Label.Contains(" · ")).Select(w => w.Text).ToList();
        Assert.NotEmpty(rows);
        Assert.Equal(RowWarnings(vm), rows);
        Assert.True(vm.HasWarnings);
        Assert.True(vm.FitCommand.CanExecute(null));   // warnings never stop a fit
    }

    // Qex, pc or pcd unlocked while no load has a pressure gets a warning naming them.
    [SampleFact]
    public async Task Warnings_OptInUnlockedWithoutPressure()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        var text = Strings.Get("Calibration_WarnNoPressure");
        Assert.DoesNotContain(vm.Warnings, w => w.Text == text);   // the start: all three locked
        CalibrationParam P(string n) => vm.Parameters.Single(p => p.Name == n);
        P("Qex").IsLocked = false;
        Assert.Equal("Qex", Assert.Single(vm.Warnings, w => w.Text == text).Label);
        P("pc").IsLocked = false;
        Assert.Equal("Qex, pc", Assert.Single(vm.Warnings, w => w.Text == text).Label);
        Assert.True(vm.HasWarnings);
        Assert.True(vm.FitCommand.CanExecute(null));
        P("Qex").IsLocked = P("pc").IsLocked = true;
        Assert.DoesNotContain(vm.Warnings, w => w.Text == text);

        // with a measured pressure there is nothing to warn about
        var withP = Vm();
        await withP.AddFilesAsync([Saved("p", pressure: true)]);
        await withP.Computing;
        withP.Parameters.Single(p => p.Name == "Qex").IsLocked = false;
        Assert.DoesNotContain(withP.Warnings, w => w.Text == text);
    }

    // Pc outside smokeless powders' 1500-1700 kg/m³, in the unit shown; not for black powder.
    [SampleFact]
    public async Task Warnings_PcOutsideSmokeless_InTheShownUnit()
    {
        var vm = Vm(units: UnitSet.Imperial);
        await vm.AddFilesAsync([Saved("a")]);
        await vm.Computing;
        Assert.DoesNotContain(vm.Warnings, w => w.Label == "pc");
        var u = vm.Units["pc", Quantity.Density];
        string D(double kg) => u.FromBase(kg).ToString("G4", CultureInfo.CurrentCulture);
        var pc = vm.Parameters.Single(p => p.Name == "pc");
        pc.Text = u.FromBase(1983).ToString("R", CultureInfo.CurrentCulture);
        var w = Assert.Single(vm.Warnings, x => x.Label == "pc");
        Assert.Equal(Strings.Format("Calibration_WarnPcSmokeless", D(1500), D(1700), u.Label), w.Text);
        Assert.Equal(1983, vm.Model!.Get("pc"), 3);   // a warning only: the value stays
        var qex = vm.Parameters.Single(p => p.Name == "Qex");
        qex.Text = "2900";   // black powder's heat: no smokeless range
        Assert.DoesNotContain(vm.Warnings, x => x.Label == "pc");
        qex.Text = vm.StartModel!.Get("Qex").ToString("R", CultureInfo.CurrentCulture);
        pc.Text = u.FromBase(1600).ToString("R", CultureInfo.CurrentCulture);
        Assert.DoesNotContain(vm.Warnings, x => x.Label == "pc");
    }

    // "Ba only" locks every value but Ba. Loads with speeds only start that way.
    [SampleFact]
    public async Task BaOnly_LocksAllButBa_FitMovesBaAlone()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("a"), Saved("b")]);
        await vm.Computing;
        var lockable = vm.Parameters.Where(p => p.Lockable).Select(p => p.Name).ToList();
        Assert.Equal(lockable.Where(n => n != "Ba").Order(), vm.Locked.Order());   // speeds only: starts as Ba only
        CalibrationParam P(string n) => vm.Parameters.Single(p => p.Name == n);
        P("Ba").IsLocked = true;
        P("Qex").IsLocked = false;
        vm.BaOnlyCommand.Execute(null);
        Assert.Equal(lockable.Where(n => n != "Ba").Order(), vm.Locked.Order());
        Assert.False(P("Ba").IsLocked);

        var start = vm.Model!;
        await vm.FitCommand.ExecuteAsync(null);
        Assert.NotEqual(start.Get("Ba"), vm.Model!.Get("Ba"));
        foreach (var n in lockable.Where(n => n != "Ba")) Assert.Equal(start.Get(n), vm.Model.Get(n));
        Assert.True(Math.Abs(vm.Offsets!.Vmax!.Average) < 0.005);
    }

    // A measured pressure keeps the old start (Qex, pc, pcd and pn locked; Ba, a0, k, z1, z2 free), and
    // switching back to a speeds-only powder starts it as Ba only again.
    [SampleFact]
    public async Task StartLocks_FollowWhetherLoadsHavePressure()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("p", powder: "N140", pressure: true), Saved("s")]);
        await vm.Computing;
        var withP = vm.Powders.Single(p => p.Files.Any(f => f.File.Charges.Any(c => c.PressureBar is not null)));
        var speeds = vm.Powders.Single(p => p != withP);
        vm.SelectedPowder = withP;
        await vm.Computing;
        Assert.Equal(PowderCalibrationFit.OptIn.Order(), vm.Locked.Order());
        vm.SelectedPowder = speeds;
        await vm.Computing;
        var lockable = vm.Parameters.Where(p => p.Lockable).Select(p => p.Name).ToList();
        Assert.Equal(lockable.Where(n => n != "Ba").Order(), vm.Locked.Order());
    }
}
