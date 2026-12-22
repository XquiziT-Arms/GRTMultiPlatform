// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Ballistic calculator (ours): the bullet from the open load, the muzzle velocity simulated or
/// measured, the rifle and conditions kept in BallisticPrefs.</summary>
public class BallisticViewModelTests
{
    static readonly Settings S = new();
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const string Measured = "035 6.5 CM Hybrid 130 ELD-M VV N550 39.5 to 45.5 gr 2.800 COAL 10 Step Ladder (Chrono vs Sim";

    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(S, TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly FakeDialogs Dialogs = new();
        public readonly BallisticPrefs Prefs = new();

        public Fx(string sample = Samples.Ladder, UnitSet? units = null)
        {
            Doc = Ws.Open(Samples.Load(sample));
            Ws.SetUnits(units ?? UnitSet.Metric);
        }

        public BallisticViewModel Vm(double? stepKg = null) => new(Doc, Ws.Units, S, stepKg, Prefs, Dialogs);

        public void Dispose() => Ws.Dispose();
    }

    static double Num(string s) => double.Parse(s.Split(' ')[0], Inv);

    [SampleFact]
    public void WindNote_ShownWhileSpinDriftOrCoriolisIsOn()
    {
        // wind drift isn't zero in still air; the note under the table says why
        using var fx = new Fx();
        var vm = fx.Vm();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.SpinDrift = true; vm.Coriolis = false;
        Assert.True(vm.WindNoteShown);
        vm.SpinDrift = false;
        Assert.False(vm.WindNoteShown);
        vm.Coriolis = true;
        Assert.True(vm.WindNoteShown);
        Assert.Contains(nameof(BallisticViewModel.WindNoteShown), changed);
        Assert.Contains("spin drift", Strings.Get("Ballistic_WindNote"));
    }

    [SampleFact]
    public void Prefill_FromTheLoad_SimulatedVelocity_G7_TableToThousandMetres()
    {
        using var fx = new Fx();
        string before = fx.Doc.Snapshot().ToString();
        var vm = fx.Vm();
        Assert.Equal("0.68", vm.G1.Text);
        Assert.Equal("0.349", vm.G7.Text);
        Assert.True(vm.UseG7);
        Assert.Equal(11.6638, vm.Weight.Value!.Value, 2);
        Assert.Equal(7.2136, vm.Diameter.Value!.Value, 2);
        Assert.Equal(38.6588, vm.Length.Value!.Value, 2);
        Assert.Equal(215.9, vm.Twist.Value!.Value, 1);
        Assert.Equal(21.1, vm.PowderTemp.Value!.Value, 1);

        Assert.Equal(2, vm.Sources.Count);   // no measurements: Simulated, Custom
        Assert.StartsWith("Simulated: ", vm.Sources[0].Text);
        Assert.Same(vm.Sources[0], vm.SelectedSource);
        double sim = ObtTool.Run(fx.Doc.Snapshot(), S).MuzzleVelocity;
        Assert.Equal(sim, vm.Velocity.Value!.Value, 0);

        Assert.Equal(10, vm.Rows.Count);
        Assert.Equal(("100", "1000"), (vm.Rows[0].Range, vm.Rows[^1].Range));
        Assert.Equal("m", vm.RangeUnit);
        Assert.Equal("mm", vm.DropUnit);
        Assert.InRange(Num(vm.Rows[0].Drop), -1, 1);   // zeroed at 100 m
        Assert.True(Num(vm.Rows[^1].Drop) < -5000);
        Assert.True(Num(vm.Rows[^1].ElevationMil) > 5);
        Assert.Contains("Sg", vm.Summary);
        Assert.Equal("", vm.Message);
        Assert.Equal(10, vm.Points.Count);
        Assert.Equal(before, fx.Doc.Snapshot().ToString());   // never written back
    }

    [SampleFact]
    public void DragModel_G1WhenTheLoadHasNoG7()
    {
        using var fx = new Fx();
        fx.Doc.Set("projectile", "g7bc", "0", "", "decimal");
        var vm = fx.Vm();
        Assert.False(vm.UseG7);
        Assert.True(vm.UseG1);
        Assert.Equal("", vm.G7.Text);
        Assert.NotEmpty(vm.Rows);

        var g1Drop = vm.Rows[^1].Drop;
        vm.UseG7 = true;   // no G7 BC: says so
        Assert.Empty(vm.Rows);
        Assert.Equal(Strings.Get("Ballistic_NeedBc"), vm.Message);
        vm.G7.Text = "0.349";
        Assert.NotEmpty(vm.Rows);
        Assert.NotEqual(g1Drop, vm.Rows[^1].Drop);
    }

    [SampleFact]
    public void Sources_MeasuredCharges_TheSameChargeIsPicked()
    {
        using var fx = new Fx(Measured);
        var vm = fx.Vm();
        Assert.StartsWith("Simulated: ", vm.Sources[0].Text);
        Assert.Null(vm.Sources[^1].VelocityMs);   // Custom last
        var measured = vm.Sources.Skip(1).SkipLast(1).ToList();
        Assert.True(measured.Count > 1);
        Assert.All(measured, m => Assert.Contains(" – ", m.Text));
        Assert.Contains(vm.SelectedSource, measured);   // 45.5 gr was shot
        Assert.Equal(vm.SelectedSource.VelocityMs!.Value, vm.Velocity.Value!.Value, 0);

        vm.SelectedSource = vm.Sources[0];
        Assert.Equal(vm.Sources[0].VelocityMs!.Value, vm.Velocity.Value!.Value, 0);
    }

    [SampleFact]
    public void SelectedLadderBox_ChargeIsTheSimulatedOne()
    {
        using var fx = new Fx();
        double kg = GrtLoad.Parse(fx.Doc.Snapshot()).P.mc * 0.95;
        var whole = fx.Vm();
        var step = fx.Vm(kg);
        Assert.NotEqual(whole.Sources[0].Text, step.Sources[0].Text);
        Assert.True(step.Sources[0].VelocityMs < whole.Sources[0].VelocityMs);
    }

    [SampleFact]
    public void TypingAVelocity_MakesItCustom()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        var drop = vm.Rows[^1].Drop;
        vm.Velocity.Text = "700";
        Assert.Same(vm.Sources[^1], vm.SelectedSource);
        Assert.Equal("700", vm.Velocity.Text);
        Assert.NotEqual(drop, vm.Rows[^1].Drop);
        Assert.Contains("700.0", vm.Summary);
    }

    [SampleFact]
    public void InvalidInput_EmptyTableAndAMessage_NeverACrash()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        Assert.True(vm.CopyTableCommand.CanExecute(null));
        vm.Zero.Text = "abc";
        Assert.False(vm.Zero.Valid);
        Assert.Empty(vm.Rows);
        Assert.Empty(vm.Points);
        Assert.Equal(Strings.Get("Ballistic_Invalid"), vm.Message);
        Assert.False(vm.CopyTableCommand.CanExecute(null));
        Assert.False(vm.ExportCsvCommand.CanExecute(null));
        vm.Zero.Text = "200";
        Assert.Equal(10, vm.Rows.Count);
        Assert.Equal("", vm.Message);

        vm.RangeStep.Text = "0.5";   // 1,800 rows
        Assert.Equal(Strings.Get("Ballistic_TooManyRows"), vm.Message);
        vm.RangeStep.Text = "100";
        vm.Zero.Text = "60000";   // out of reach
        Assert.Empty(vm.Rows);
        Assert.NotEqual("", vm.Message);
        vm.Zero.Text = "100";
        vm.Weight.Text = "-3";
        Assert.Empty(vm.Rows);
        vm.Weight.Text = "11.66";
        Assert.NotEmpty(vm.Rows);

        vm.Latitude.Text = "200";   // not used while Coriolis is off
        Assert.NotEmpty(vm.Rows);
        vm.Coriolis = true;
        Assert.Empty(vm.Rows);
    }

    [SampleFact]
    public void HugeRangeStart_DoesNotHang()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        var run = Task.Run(() =>
        {
            vm.RangeMax.Text = "1e300";
            vm.RangeStart.Text = "1e300";   // start + i*step never moves past max in floating point
        });
        Assert.True(run.Wait(TimeSpan.FromSeconds(20)), "range loop hung");
        Assert.Null(run.Exception);
    }

    [SampleFact]
    public void Subsonic_RowsMarked_InTextNotOnlyColour()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.RangeMax.Text = "2500";
        var sub = vm.Rows.Where(r => r.Subsonic).ToList();
        Assert.NotEmpty(sub);
        Assert.All(sub, r => Assert.EndsWith(" subsonic", r.Mach));
        Assert.False(vm.Rows[0].Subsonic);
        Assert.True(vm.Points[^1].Subsonic);
    }

    [SampleFact]
    public void Inputs_SavedInThePrefs_TheNextWindowStartsWithThem()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.SightHeight.Text = "50";
        vm.Zero.Text = "300";
        vm.WindSpeed.Text = "4";
        vm.TwistRightHand = false;
        vm.UseAltitude = true;
        vm.Altitude.Text = "1500";
        vm.PowderTempCorrection = true;
        var s = fx.Prefs.State!;
        Assert.Equal((0.05, 300.0, 4.0, false, true, 1500.0, true),
            (Math.Round(s.SightHeightM, 6), s.ZeroRangeM, s.WindSpeedMs, s.TwistRightHand, s.UseAltitude, s.AltitudeM, s.PowderTempCorrection));

        vm.Zero.Text = "x";   // a bad box keeps the last good value
        Assert.Equal(300, fx.Prefs.State!.ZeroRangeM);

        var next = fx.Vm();
        Assert.Equal(("50", "300", "4"), (next.SightHeight.Text, next.Zero.Text, next.WindSpeed.Text));
        Assert.False(next.TwistRightHand);
        Assert.True(next.UseAltitude);
        Assert.Equal("1500", next.Altitude.Text);
    }

    /// <summary>The drop at the zero range rounds to nothing; it shows 0.0, never "-0.0".</summary>
    [SampleFact]
    public void ZeroRangeDrop_NoMinusZero()
    {
        using var fx = new Fx(units: UnitSet.Imperial);
        var vm = fx.Vm();
        Assert.Equal("100", vm.Rows[0].Range);
        Assert.Equal("0.0", vm.Rows[0].Drop);
        Assert.DoesNotContain(vm.Rows, r => new[] { r.Drop, r.ElevationMil, r.ElevationMoa, r.Wind, r.WindageMil, r.WindageMoa }
            .Any(c => c.StartsWith('-') && double.Parse(c, Inv) == 0));
    }

    [SampleFact]
    public void Imperial_YardsInchesMph()
    {
        using var fx = new Fx(units: UnitSet.Imperial);
        var vm = fx.Vm();
        Assert.Equal(("yd", "in"), (vm.RangeUnit, vm.DropUnit));
        Assert.Equal("1.5", vm.SightHeight.Text);
        Assert.Equal(("100", "1000"), (vm.Rows[0].Range, vm.Rows[^1].Range));
        Assert.Equal("mph", vm.WindSpeed.Unit);
        Assert.Equal("inHg", vm.Pressure.Unit);
        Assert.Equal(29.92, vm.Pressure.Value!.Value, 2);
        Assert.Contains("yd", vm.Headers[0]);
        Assert.Null(fx.Prefs.State);   // untouched
        vm.Zero.Text = "200";   // the rounded boxes keep their exact values
        Assert.Equal((101325.0, BallisticCalcState.Default(true).SightHeightM, 182.88), (fx.Prefs.State!.PressurePa, fx.Prefs.State.SightHeightM, Math.Round(fx.Prefs.State.ZeroRangeM, 6)));
    }

    [SampleFact]
    public void Wind_ClockAndDegrees_ConvertAndPushTheBullet()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        Assert.Equal("3", vm.WindDirection.Text);   // from the right
        vm.WindSpeed.Text = "5";
        Assert.True(Num(vm.Rows[^1].Wind) < -100);   // from the right: pushed left
        var wind = vm.Rows[^1].Wind;
        vm.WindClock = false;
        Assert.Equal("90", vm.WindDirection.Text);
        Assert.Equal(wind, vm.Rows[^1].Wind);
        vm.WindDirection.Text = "270";
        Assert.True(Num(vm.Rows[^1].Wind) > 100);
    }

    [SampleFact]
    public void PowderTemperature_CorrectsTheVelocity_WhenTicked()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        var summary = vm.Summary;
        vm.PowderTemp.Text = "40";
        Assert.Equal(summary, vm.Summary);   // off: unused
        vm.PowderTempCorrection = true;
        Assert.NotEqual(summary, vm.Summary);
        double hot = ObtTool.Run(Hot(fx.Doc, 40), S).MuzzleVelocity;
        Assert.Contains(hot.ToString("0.0", Inv), vm.Summary);
    }

    static System.Xml.Linq.XDocument Hot(LoadDocument doc, double c)
    {
        var d = new LoadDocument(doc.Snapshot());
        d.Set("propellant", "pt", LoadDocument.Format(c), "Cel", "decimal");
        return d.Xml;
    }

    /// <summary>badger.106: hide the columns you don't use, for a tidy table and print-out. An unticked
    /// column is 0 wide, left out of Copy table and the CSV, and the next window remembers it; Range can't be hidden.</summary>
    [SampleFact]
    public async Task Columns_Unticked_LeftOutOfTheTableAndCopy_RememberedForTheNextWindow()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        Assert.Equal(BallisticViewModel.ColumnKeys, vm.Columns.Select(c => c.Key));
        Assert.Equal(10, vm.ColumnChoices.Count());
        Assert.DoesNotContain(vm.Columns[0], vm.ColumnChoices);
        Assert.Equal("58,62,56,58,62,56,58,62,62,52,*", vm.TableColumns);
        Assert.Equal("Range (m)", vm.Columns[0].Name);
        Assert.Equal("Drop (mm)", vm.Columns[1].Name);

        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        foreach (var key in new[] { "drop", "elevMoa", "wind", "windMoa", "energy" })
            vm.Columns.Single(c => c.Key == key).IsShown = false;
        Assert.Contains(nameof(vm.TableColumns), changed);
        Assert.Equal("58,0,56,0,0,56,0,62,0,52,*", vm.TableColumns);
        Assert.Equal(["drop", "elevMoa", "energy", "wind", "windMoa"], fx.Prefs.HiddenColumns.Order(StringComparer.Ordinal));

        string? copied = null;
        vm.CopyText = t => { copied = t; return Task.CompletedTask; };
        await vm.CopyTableCommand.ExecuteAsync(null);
        var lines = copied!.TrimEnd('\n').Split('\n');
        Assert.Equal(["Range (m)", "Elev. (mil)", "Wind (mil)", "Velocity (m/s)", "Time (s)", "Mach"], lines[0].Split('\t'));
        Assert.All(lines, l => Assert.Equal(6, l.Split('\t').Length));

        var next = fx.Vm();   // the same prefs: the next window opens with them hidden
        Assert.Equal(vm.TableColumns, next.TableColumns);
        Assert.False(next.Columns.Single(c => c.Key == "energy").IsShown);
        next.Columns.Single(c => c.Key == "energy").IsShown = true;
        Assert.DoesNotContain("energy", fx.Prefs.HiddenColumns);

        fx.Prefs.HiddenColumns.Add("range");   // a hand-edited session can't hide Range
        Assert.True(fx.Vm().Columns[0].IsShown);
    }

    [SampleFact]
    public async Task CopyAndExport_TheTableAsText()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        string? copied = null;
        vm.CopyText = t => { copied = t; return Task.CompletedTask; };
        await vm.CopyTableCommand.ExecuteAsync(null);
        var lines = copied!.TrimEnd('\n').Split('\n');
        Assert.Equal(11, lines.Length);
        Assert.Equal(11, lines[0].Split('\t').Length);
        Assert.StartsWith("Range (m)\tDrop (mm)", lines[0]);
        Assert.StartsWith("1000\t", lines[^1]);

        var path = Path.Combine(Path.GetTempPath(), $"grt-ballistic-{Guid.NewGuid():N}.csv");
        try
        {
            fx.Dialogs.ExportSaves.Enqueue(path);
            await vm.ExportCsvCommand.ExecuteAsync(null);
            Assert.Equal((Samples.Ladder + " ballistics.csv", "csv"), Assert.Single(fx.Dialogs.ExportNames));
            var csv = File.ReadAllLines(path);
            Assert.Equal(11, csv.Length);
            Assert.Equal(11, csv[5].Split(',').Length);

            var bad = Path.Combine(path, "no", "such.csv");
            fx.Dialogs.ExportSaves.Enqueue(bad);
            await vm.ExportCsvCommand.ExecuteAsync(null);
            Assert.StartsWith("Could not save " + bad + ": ", Assert.Single(fx.Dialogs.Errors));   // says which file

            fx.Dialogs.ExportSaves.Enqueue(path + "\0bad.csv");   // a path the system refuses outright: a message too
            await vm.ExportCsvCommand.ExecuteAsync(null);
            Assert.Equal(2, fx.Dialogs.Errors.Count);
        }
        finally { File.Delete(path); }
    }

    [SampleFact]
    public void ImpossibleAir_VapourAbovePressure_MessageNotANegativeDensityTable()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.UseAltitude = false;
        vm.Temperature.Text = "45";
        vm.Humidity.Text = "100";
        vm.Pressure.Text = "29.92";   // inHg typed into the hPa box
        Assert.Empty(vm.Rows);
        Assert.Equal(Strings.Get("Ballistic_NoSolution"), vm.Message);
    }

    [SampleFact]
    public void NullSelectedSource_FallsBackToCustom_NoCrash()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        string velocity = vm.Velocity.Text;
        vm.SelectedSource = null!;
        Assert.Same(vm.Sources[^1], vm.SelectedSource);
        Assert.Equal(velocity, vm.Velocity.Text);
        Assert.NotEmpty(vm.Rows);
    }

    [SampleFact]
    public void ResultsChangeUnits_VelocityAndEnergy_FollowTheResults()
    {
        // metric system, but Results ▸ Change units set velocity to ft/s and energy to ft-lb: the calculator shows those too
        var units = UnitSet.Metric.With("velocity", UnitCatalog.FootPerSecond).With("energy", UnitCatalog.FootPound);
        using var fx = new Fx(units: units);
        var vm = fx.Vm();
        Assert.Equal(UnitCatalog.FootPerSecond.Label, vm.VelocityUnit);
        Assert.Equal(UnitCatalog.FootPound.Label, vm.EnergyUnit);
        double sim = ObtTool.Run(fx.Doc.Snapshot(), S).MuzzleVelocity;
        Assert.Equal(UnitCatalog.FootPerSecond.FromBase(sim), vm.Velocity.Value!.Value, 0);
    }

    /// <summary>View ▸ Units while the window is open: boxes, unit labels, table, chart and summary show the new
    /// units, the same text as a window opened in them; back again gives the very same text (the values are kept in
    /// SI); the solver still gets the source's exact velocity.</summary>
    [SampleFact]
    public void RefreshUnits_FollowsTheAppsUnits_BackAgainIsTheSameText()
    {
        using var fx = new Fx();
        fx.Prefs.State = BallisticCalcState.Default(false);   // the same rifle and conditions for every window below
        var units = UnitSet.Metric;
        var vm = new BallisticViewModel(fx.Doc, units, S, null, fx.Prefs, fx.Dialogs) { UnitsSource = () => units };
        Assert.NotEmpty(vm.Rows);
        var metric = Shown(vm);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        units = UnitSet.Imperial;
        vm.RefreshUnits();
        var fresh = new BallisticViewModel(fx.Doc, UnitSet.Imperial, S, null, fx.Prefs, fx.Dialogs);
        Assert.Equal(("yd", "in", "ft/s", "ft-lb", "mph", "inHg", "°F", "gr"), (vm.RangeUnit, vm.DropUnit, vm.VelocityUnit,
            vm.EnergyUnit, vm.WindSpeed.Unit, vm.Pressure.Unit, vm.Temperature.Unit, vm.Weight.Unit));
        Assert.Equal(Shown(fresh), Shown(vm));
        Assert.NotEqual(metric, Shown(vm));
        Assert.Equal(vm.Sources[0].VelocityMs!.Value, vm.MuzzleVelocityMs, 12);
        Assert.Same(vm.Sources[0], vm.SelectedSource);
        foreach (var name in new[] { nameof(vm.RangeUnit), nameof(vm.DropUnit), nameof(vm.VelocityUnit), nameof(vm.EnergyUnit),
                     nameof(vm.Headers), nameof(vm.Rows), nameof(vm.Points), nameof(vm.Summary) })
            Assert.Contains(name, changed);

        units = UnitSet.Metric;
        vm.RefreshUnits();
        Assert.Equal(metric, Shown(vm));
    }

    /// <summary>A typed box converts from the value typed and comes back to it, the solver keeping that value
    /// exactly; an empty optional box stays empty and a refused (red) one keeps its text.</summary>
    [SampleFact]
    public void RefreshUnits_TypedBoxesConvert_RefusedAndEmptyOnesStay()
    {
        using var fx = new Fx();
        var units = UnitSet.Metric;
        var vm = new BallisticViewModel(fx.Doc, units, S, null, fx.Prefs, fx.Dialogs) { UnitsSource = () => units };
        vm.Zero.Text = "200";
        vm.Diameter.Text = "";
        vm.Velocity.Text = "800";   // Custom
        vm.WindSpeed.Text = "abc";
        Assert.Empty(vm.Rows);

        units = UnitSet.Imperial;
        vm.RefreshUnits();
        Assert.Equal(("219", "", "2625"), (vm.Zero.Text, vm.Diameter.Text, vm.Velocity.Text));
        Assert.Equal(("abc", false), (vm.WindSpeed.Text, vm.WindSpeed.Valid));
        Assert.Same(vm.Sources[^1], vm.SelectedSource);
        Assert.Empty(vm.Rows);
        vm.WindSpeed.Text = "10";
        Assert.NotEmpty(vm.Rows);
        Assert.Equal(800, vm.MuzzleVelocityMs, 9);   // the typed 800 m/s, not the 2625 ft/s shown
        Assert.Equal(200, fx.Prefs.State!.ZeroRangeM, 9);

        units = UnitSet.Metric;
        vm.RefreshUnits();
        Assert.Equal(("200", "", "800.0", "4.5"), (vm.Zero.Text, vm.Diameter.Text, vm.Velocity.Text, vm.WindSpeed.Text));
    }

    /// <summary>A tester and Hackstock | Stefan: a click on a box's unit switches that box only; the value
    /// behind it stays exact (round trip gives the same text, the solver the same table), the choice is kept for the next
    /// window and survives View ▸ Units; back at the app's unit it follows the app again.</summary>
    [SampleFact]
    public void ChangeUnit_SwitchesThatBoxOnly_ValueKept_RememberedForTheNextWindow()
    {
        using var fx = new Fx();
        fx.Prefs.State = BallisticCalcState.Default(true);
        var units = UnitSet.Imperial;
        var vm = new BallisticViewModel(fx.Doc, units, S, null, fx.Prefs, fx.Dialogs) { UnitsSource = () => units };
        var before = Shown(vm);
        var rows = vm.Rows.Select(r => (r.ElevationMil, r.Velocity)).ToList();
        Assert.Equal(("in", "yd", "yd", "yd", "yd", "inHg"), (vm.Length.Unit, vm.Zero.Unit, vm.RangeStart.Unit, vm.RangeStep.Unit,
            vm.RangeMax.Unit, vm.Pressure.Unit));

        vm.Length.ChangeUnit!.Execute(null);
        vm.Zero.ChangeUnit!.Execute(null);
        vm.Pressure.ChangeUnit!.Execute(null);
        Assert.Equal(("mm", "m", "yd", "hPa", "ft"), (vm.Length.Unit, vm.Zero.Unit, vm.RangeStart.Unit, vm.Pressure.Unit, vm.Altitude.Unit));
        Assert.Equal(("91", "1013.3", "yd"), (vm.Zero.Text, vm.Pressure.Text, vm.RangeUnit));   // 100 yd; only Step moves the table
        Assert.Equal(rows, vm.Rows.Select(r => (r.ElevationMil, r.Velocity)).ToList());   // the same values solved
        Assert.Equal(100 * 0.9144, fx.Prefs.State!.ZeroRangeM, 9);

        vm.RangeStep.ChangeUnit!.Execute(null);
        Assert.Equal(("m", "m"), (vm.RangeStep.Unit, vm.RangeUnit));

        var next = new BallisticViewModel(fx.Doc, UnitSet.Imperial, S, null, fx.Prefs, fx.Dialogs);
        Assert.Equal(("mm", "m", "hPa", "m"), (next.Length.Unit, next.Zero.Unit, next.Pressure.Unit, next.RangeStep.Unit));

        units = UnitSet.Metric;   // a clicked box keeps its unit; the others follow the app
        vm.RefreshUnits();
        Assert.Equal(("m", "hPa", "m", "m/s"), (vm.Zero.Unit, vm.Pressure.Unit, vm.Altitude.Unit, vm.WindSpeed.Unit));
        units = UnitSet.Imperial;
        vm.RefreshUnits();

        vm.Pressure.ChangeUnit!.Execute(null);   // hPa → mmHg → inHg, the app's again
        Assert.Equal("mmHg", vm.Pressure.Unit);
        vm.Pressure.ChangeUnit!.Execute(null);
        foreach (var box in new[] { vm.Length, vm.Zero, vm.RangeStep })
            box.ChangeUnit!.Execute(null);
        Assert.Empty(fx.Prefs.Units);
        Assert.Equal(before, Shown(vm));
        Assert.Null(vm.G1.ChangeUnit);
        Assert.Null(vm.Humidity.ChangeUnit);
    }

    /// <summary>Everything the window shows, as one text.</summary>
    static string Shown(BallisticViewModel vm) => string.Join("\n",
        new[] { vm.Velocity, vm.G1, vm.G7, vm.Weight, vm.Diameter, vm.Length, vm.Twist, vm.PowderTemp, vm.SightHeight, vm.Zero,
                vm.RangeStart, vm.RangeStep, vm.RangeMax, vm.Temperature, vm.Pressure, vm.Altitude, vm.Humidity, vm.WindSpeed,
                vm.WindDirection, vm.Inclination, vm.Latitude, vm.Azimuth }.Select(i => i.Text + " " + i.Unit)
            .Concat(vm.Headers).Concat(vm.Rows.Select(r => r.ToString())).Concat(vm.Points.Select(p => p.ToString()))
            .Append(vm.Summary).Append(vm.Message));

    /// <summary>The Simulated/measured source feeds the solver its exact velocity; the box shows it rounded.</summary>
    [SampleFact]
    public void SourceVelocity_SolvedExact_ShownRounded()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        double exact = vm.Sources[0].VelocityMs!.Value;
        Assert.NotEqual(exact, Math.Round(exact, 1));   // the sample's velocity is not on the display grid
        Assert.Equal(exact, vm.MuzzleVelocityMs, 12);
        Assert.Equal(Math.Round(exact, 1), vm.Velocity.Value!.Value, 9);
        vm.Velocity.Text = "800";   // typed: Custom, taken as typed
        Assert.Equal(800, vm.MuzzleVelocityMs, 9);
    }
}
