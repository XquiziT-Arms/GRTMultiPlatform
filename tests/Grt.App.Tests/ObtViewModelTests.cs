// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Optimal Barrel Time on sample load 006 (xe 800.1 mm, G1 BC 0.68).</summary>
public class ObtViewModelTests
{
    static readonly Settings S = new();
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(S, TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly FakeDialogs Dialogs = new();
        public readonly ObtPrefs Prefs = new();

        public Fx(UnitSet? units = null)
        {
            Doc = Ws.Open(Samples.Load(Samples.Ladder));
            Ws.SetUnits(units ?? UnitSet.Metric);
        }

        /// <summary>The copies the OBT window asked the main window to open.</summary>
        public readonly List<string> Opened = [];

        public ObtViewModel Vm(double? stepKg = null) =>
            new(Doc, Ws.Units, S, stepKg, Prefs, Dialogs, p => { Opened.Add(p); return Task.CompletedTask; });

        public void Dispose() => Ws.Dispose();
    }

    /// <summary>The load's own run (ladder off) at its charge.</summary>
    static Result Run(LoadDocument doc) => ObtTool.Run(doc.Snapshot(), S);

    /// <summary>A velocity (m/s) the engine gives with the powder scaled by <paramref name="f"/>, as a measured one.</summary>
    static double Measured(LoadDocument doc, double f) => ObtTool.Run(ObtTool.WithPowder(doc.Snapshot(), f), S).MuzzleVelocity;

    static async Task<ObtViewModel> Computed(Fx fx, double f = 0.02)
    {
        var vm = fx.Vm();
        vm.VelocityText = Measured(fx.Doc, f).ToString("0.0", Inv);
        vm.ChronoText = "0";
        await vm.ComputeCommand.ExecuteAsync(null);
        return vm;
    }

    /// <summary>Closing the window cancels a running calibration: no results page, no error, the button comes back.</summary>
    [SampleFact]
    public async Task Cancel_StopsTheCalibration_Quietly()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.VelocityText = Measured(fx.Doc, 0.02).ToString("0.0", Inv);
        vm.ChronoText = "0";
        vm.Cancel();   // as the window's Closing does; a calibration started after it stops at once
        await vm.ComputeCommand.ExecuteAsync(null);
        Assert.False(vm.IsResults);
        Assert.False(vm.Busy);
        Assert.Empty(fx.Dialogs.Errors);
        Assert.True(vm.ComputeCommand.CanExecute(null));
    }

    [SampleFact]
    public void Opens_Metric_TheLoadsValues()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        Assert.Equal(Samples.Ladder + ".grtload", vm.FileName);
        Assert.Equal(("800.10", "mm"), (vm.BarrelLengthText, vm.BarrelLengthUnit));
        Assert.Equal(Run(fx.Doc).BulletLeadTime10Pmax.ToString("0.0000", Inv), vm.BltText);
        double mc = GrtLoad.Parse(fx.Doc.Snapshot()).P.mc;
        Assert.Equal($"Measured velocity for selected load ({ResultView.Charge(mc, UnitSet.Metric)})", vm.VelocityLabel);
        Assert.Equal(("m/s", "m"), (vm.VelocityUnit, vm.ChronoUnit));
        Assert.Equal(("", "0", "0.68"), (vm.VelocityText, vm.ChronoText, vm.BcText));   // 0 until a distance is saved
        Assert.False(vm.VelocityValid);
        Assert.True(vm.ChronoValid);
        Assert.True(vm.BcValid);
        Assert.Equal("-", vm.MuzzleVelocityText);
        Assert.False(vm.ComputeCommand.CanExecute(null));
        Assert.False(vm.IsResults);
    }

    [SampleFact]
    public void Opens_Imperial_ChronoInFeet_FromTheSession()
    {
        using var fx = new Fx(UnitSet.Imperial);
        fx.Prefs.ChronoDistance = 3 * Units.Foot;
        var vm = fx.Vm();
        Assert.Equal(("ft/s", "ft", "in"), (vm.VelocityUnit, vm.ChronoUnit, vm.BarrelLengthUnit));
        Assert.Equal("3", vm.ChronoText);
        Assert.StartsWith("Measured velocity for selected load (", vm.VelocityLabel);
        Assert.EndsWith(" gr)", vm.VelocityLabel);
    }

    /// <summary>A result unit picked on its own over the diagram (the velocity ruler) is the one
    /// the tool shows, not the View ▸ Units system's.</summary>
    [SampleTheory]
    [InlineData(false, "m/s")]
    [InlineData(true, "ft/s")]
    public void Velocity_InTheUnitPickedOverTheDiagram(bool metric, string unit)
    {
        var units = metric ? UnitSet.Metric.With("velocity", UnitCatalog.FootPerSecond) : UnitSet.Imperial.With("velocity", UnitCatalog.MetrePerSecond);
        using var fx = new Fx(units);
        Assert.Equal(unit, fx.Vm().VelocityUnit);
    }

    [SampleFact]
    public async Task Summary_PressureInTheUnitPickedOverTheDiagram()
    {
        using var fx = new Fx(UnitSet.Metric.With("pressure", UnitCatalog.Psi));
        var vm = await Computed(fx);
        Assert.EndsWith(" " + UnitCatalog.Psi.Label, vm.Summary.Single(r => r.Label == "Maximum pressure").Value);
    }

    /// <summary>The selected ladder box's charge is the one measured, and the one calibrated.</summary>
    [SampleFact]
    public void LadderStep_ItsChargeIsTheLoads()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm(stepKg: 57.5 * Units.Grain);
        Assert.Equal("Measured velocity for selected load (57.50 gr)", vm.VelocityLabel);
        Assert.Equal(ChargeSearch.Trial(fx.Doc.Snapshot(), S, 57.5 * Units.Grain).BulletLeadTime10Pmax.ToString("0.0000", Inv), vm.BltText);
    }

    /// <summary>GRT's screenshot: 2699 ft/s, 0.3 m, BC 0.217 → "= 2700 ft/s"; "," as the decimal mark too.</summary>
    [SampleFact]
    public void MuzzleVelocity_LiveFromTheInputs()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        vm.VelocityText = "2699";
        vm.BcText = "0,217";
        vm.ChronoText = (0.3 / Units.Foot).ToString("R", Inv);
        Assert.Equal("2700", vm.MuzzleVelocityText);
        Assert.True(vm.ComputeCommand.CanExecute(null));
        vm.ChronoText = "0";   // at the muzzle: the measured velocity
        Assert.Equal("2699", vm.MuzzleVelocityText);
    }

    [SampleTheory]
    [InlineData("VelocityText", "abc")]
    [InlineData("VelocityText", "0")]
    [InlineData("ChronoText", "")]
    [InlineData("ChronoText", "-1")]
    [InlineData("BcText", "")]
    [InlineData("BcText", "0")]
    [InlineData("G7Text", "abc")]
    public void InvalidField_Marked_NoCompute(string field, string text)
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.G7Text = "";
        vm.VelocityText = "880";
        vm.ChronoText = "4.5";
        Assert.True(vm.ComputeCommand.CanExecute(null));
        typeof(ObtViewModel).GetProperty(field)!.SetValue(vm, text);
        Assert.False(vm.ComputeCommand.CanExecute(null));
        Assert.False(field switch
        {
            "VelocityText" => vm.VelocityValid, "ChronoText" => vm.ChronoValid, "G7Text" => vm.G7Valid, _ => vm.BcValid
        });
        Assert.Equal("-", vm.MuzzleVelocityText);
    }

    /// <summary>A projectile with only a G7 BC: the G7 box has it and the muzzle velocity uses it; a G1
    /// BC, when there is one, comes first.</summary>
    [SampleFact]
    public void MuzzleVelocity_UsesG7_WhenThereIsNoG1()
    {
        using var fx = new Fx();
        fx.Doc.Set("projectile", "g1bc", "0", "", "decimal");
        fx.Doc.Set("projectile", "g7bc", "0.33", "", "decimal");
        var vm = fx.Vm();
        Assert.Equal(("", "0.33"), (vm.BcText, vm.G7Text));
        Assert.True(vm.BcValid && vm.G7Valid);
        vm.VelocityText = "880";
        vm.ChronoText = "4.5";
        Assert.Equal(ObtTool.MuzzleVelocityG7(880, 4.5, 0.33).ToString("0.0", Inv), vm.MuzzleVelocityText);
        Assert.NotEqual("880.0", vm.MuzzleVelocityText);
        Assert.True(vm.ComputeCommand.CanExecute(null));
        vm.BcText = "0.68";   // G1 first
        Assert.Equal(ObtTool.MuzzleVelocity(880, 4.5 / Units.Foot, 0.68).ToString("0.0", Inv), vm.MuzzleVelocityText);
    }

    /// <summary>Chronograph distance 0: no BC is needed and the measured velocity goes on as it is.</summary>
    [SampleFact]
    public void ChronoAtTheMuzzle_NeedsNoBc()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.BcText = "";
        vm.G7Text = "";
        vm.VelocityText = "880";
        vm.ChronoText = "4.5";
        Assert.False(vm.BcValid || vm.G7Valid);
        Assert.False(vm.ComputeCommand.CanExecute(null));
        vm.ChronoText = "0";
        Assert.True(vm.BcValid && vm.G7Valid);
        Assert.Equal("880.0", vm.MuzzleVelocityText);
        Assert.True(vm.ComputeCommand.CanExecute(null));
    }

    [SampleFact]
    public void ChronoDistance_KeptInTheSession_InMetres()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        vm.ChronoText = "15";
        Assert.Equal(15 * Units.Foot, fx.Prefs.ChronoDistance!.Value, 12);
        vm.ChronoText = "x";
        Assert.Equal(15 * Units.Foot, fx.Prefs.ChronoDistance!.Value, 12);   // only valid distances are kept
    }

    [SampleFact]
    public async Task Compute_CalibratesAndListsTheNodes_NearestSelected()
    {
        using var fx = new Fx();
        var vm = await Computed(fx);
        Assert.True(vm.IsResults);
        Assert.Equal(["Powder model calibrated to the velocity."], vm.Messages.Select(m => m.Text));
        // Node #3 is nearest, so node 1 … 5 ½ (cut short at node 1, 5 above)
        Assert.Equal(new[] { 1, 1.5, 2, 2.5, 3, 3.5, 4, 4.5, 5, 5.5 }, vm.Nodes.Select(n => n.Node.Number));
        var nearest = Obt.Nearest(vm.Nodes.Select(n => n.Node).ToList())!;
        Assert.Equal(3, nearest.Number);
        Assert.Same(vm.Nodes.Single(n => n.Node == nearest), vm.SelectedNode);
        Assert.Equal($"[node {nearest.Name}]: {nearest.Time.ToString("0.0000", Inv)} ms ({ObtTool.DeviationText(nearest.Deviation)})",
            vm.SelectedNode!.Text);
        var before = vm.Nodes[vm.Nodes.IndexOf(vm.SelectedNode) - 1];
        var after = vm.Nodes[vm.Nodes.IndexOf(vm.SelectedNode) + 1];
        Assert.EndsWith(" - more powder", before.Text);
        Assert.EndsWith(" - less powder", after.Text);
        Assert.Equal(vm.SelectedNode.Node.Time.ToString("0.0000", Inv) + " ms", vm.TargetObtText);
        Assert.Equal("-", vm.ChargeText);
        foreach (var label in new[] { "Deviation (k)", "Deviation (Ba)" })   // GRT: "-0.747 %"
        {
            var value = vm.Summary.Single(r => r.Label == label).Value;
            Assert.Matches(@"^[+-]\d+\.\d{3} %$", value);
            Assert.InRange(double.Parse(value[..^2], Inv), 1.9, 2.1);
        }
        Assert.Equal(vm.CurrentBltText, vm.Summary.Single(r => r.Label == "Bullet lead time from 10% Pmax (BLT)").Value);
        Assert.Equal(["Powder mass", "Maximum pressure", "Muzzle velocity", "Bullet lead time from 10% Pmax (BLT)", "Load ratio",
            "Burnt propellant", "Isentropic exponent (κ)", "Combustion coefficient (Ba)", "Deviation (k)", "Deviation (Ba)"],
            vm.Summary.Select(r => r.Label));
    }

    /// <summary>GRT's CheckErrors (kTextErrFactorDeviation): a calibration that moves k or Ba 4.5 % or more off the
    /// propellant's own value is listed as an error, k first.</summary>
    [SampleFact]
    public async Task Compute_FarFromThePowdersValues_ErrorsForKAndBa()
    {
        using var fx = new Fx();
        var vm = await Computed(fx, 0.06);
        Assert.Equal(
        [
            ("Powder model calibrated to the velocity.", false),
            ("Error: \"k\" moved more than 4.5% from its starting value.", true),
            ("Error: \"Ba\" moved more than 4.5% from its starting value.", true),
        ], vm.Messages.Select(m => (m.Text, m.IsError)));
    }

    [SampleFact]
    public async Task HalfNodes_Off_ListsWholeNodes_KeptInTheSession()
    {
        using var fx = new Fx();
        var vm = await Computed(fx);
        vm.HalfNodes = false;
        Assert.InRange(vm.Nodes.Count, 6, 11);
        Assert.DoesNotContain(vm.Nodes, n => n.Node.IsHalf);
        Assert.NotNull(vm.SelectedNode);
        Assert.False(fx.Prefs.HalfNodes);
        Assert.False(fx.Vm().HalfNodes);
    }

    /// <summary>The list starts at node 1 with 5 entries each side of the nearest (cut short at node 1),
    /// nodes above 7 are coloured, and a node above 7 the user picks brings up a note; the tool's own pick does not.</summary>
    [SampleFact]
    public async Task Nodes_FromNode1_FiveEachSide_PickingAbove7_WarnsTheUser()
    {
        using var fx = new Fx();
        var vm = await Computed(fx);
        foreach (bool half in new[] { true, false })
        {
            vm.HalfNodes = half;
            Assert.All(vm.Nodes, n => Assert.True(n.Node.Number >= 1));
            double step = half ? 0.5 : 1, centre = vm.SelectedNode!.Node.Number;
            Assert.Equal(Math.Max(1, centre - 5 * step), vm.Nodes[0].Node.Number);
            Assert.Equal(Math.Min(25, centre + 5 * step), vm.Nodes[^1].Node.Number);
            Assert.Equal(step, vm.Nodes[1].Node.Number - vm.Nodes[0].Node.Number);
        }
        Assert.Empty(fx.Dialogs.Infos);   // the tool picked the node itself

        var high = vm.Nodes.First(n => n.Node.Number > 7);
        Assert.True(high.IsDoubtful || high.IsUnreliable);
        Assert.All(vm.Nodes.Where(n => n.Node.Number <= 7), n => Assert.False(n.IsDoubtful || n.IsUnreliable));
        vm.SelectedNode = high;
        Assert.Equal(["Results past node 7 are doubtful: the barrel's vibration energy dies away and the echoes mix."],
            fx.Dialogs.Infos);
        vm.SelectedNode = vm.Nodes.First(n => n.Node.Number <= 7);
        Assert.Single(fx.Dialogs.Infos);
    }

    [SampleFact]
    public async Task Compute_ImpossibleVelocity_GrtsError()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.VelocityText = "5000";
        vm.ChronoText = "0";
        await vm.ComputeCommand.ExecuteAsync(null);
        Assert.True(vm.IsResults);
        var m = Assert.Single(vm.Messages);
        Assert.Equal(("Error: the model cannot be calibrated to this velocity.", true), (m.Text, m.IsError));
        Assert.Empty(vm.Nodes);
        Assert.False(vm.CreateCopyCommand.CanExecute(null));
    }

    [SampleFact]
    public async Task ChargeAdjustment_ShowsTheCharge_NodeChangeClearsIt()
    {
        using var fx = new Fx();
        var vm = await Computed(fx);
        await vm.ComputeChargeCommand.ExecuteAsync(null);
        Assert.NotEqual("-", vm.ChargeText);
        Assert.EndsWith(" g", vm.ChargeText);
        Assert.Equal("Powder charge adjusted to the OBT.", vm.Messages[^1].Text);
        Assert.Equal(vm.ChargeText, vm.Summary.Single(r => r.Label == "Powder mass").Value);

        vm.SelectedNode = vm.Nodes[0];
        Assert.Equal("-", vm.ChargeText);
        Assert.Equal(["Powder model calibrated to the velocity."], vm.Messages.Select(m => m.Text));
    }

    [SampleFact]
    public async Task Back_ReturnsToTheInputs()
    {
        using var fx = new Fx();
        var vm = await Computed(fx);
        vm.BackCommand.Execute(null);
        Assert.False(vm.IsResults);
    }

    [SampleFact]
    public async Task TheOpenLoadIsNeverChanged()
    {
        using var fx = new Fx();
        string before = fx.Doc.Snapshot().ToString();
        var vm = await Computed(fx);
        await vm.ComputeChargeCommand.ExecuteAsync(null);
        Assert.Equal(before, fx.Doc.Snapshot().ToString());
        Assert.False(fx.Doc.Changed);
    }

    [SampleFact]
    public async Task CreateCopy_SuggestsTheNameWithOBT_WritesCalibratedPowderAndCharge()
    {
        using var fx = new Fx();
        var dir = Directory.CreateTempSubdirectory("grt-obt-").FullName;
        try
        {
            var vm = await Computed(fx);
            await vm.ComputeChargeCommand.ExecuteAsync(null);
            var path = Path.Combine(dir, "copy.grtload");
            fx.Dialogs.SaveAnswers.Enqueue(path);
            await vm.CreateCopyCommand.ExecuteAsync(null);
            Assert.Equal(Samples.Ladder + "-OBT.grtload", fx.Dialogs.SuggestedNames.Single());
            Assert.Equal(Path.GetDirectoryName(Samples.Load(Samples.Ladder)), fx.Dialogs.StartFolders.Single());
            var (_, p) = GrtLoad.Parse(XDocument.Load(path));
            var (_, p0) = GrtLoad.Parse(fx.Doc.Snapshot());
            Assert.Equal(p0.Ba * 1.02, p.Ba, 4);
            Assert.Equal(p0.k * 1.02, p.k, 4);
            Assert.NotEqual(p0.mc, p.mc);
            Assert.Equal(vm.ChargeText, ResultView.Charge(p.mc, fx.Ws.Units));

            fx.Dialogs.SaveAnswers.Enqueue(null);   // cancelled: nothing written
            File.Delete(path);
            await vm.CreateCopyCommand.ExecuteAsync(null);
            Assert.False(File.Exists(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>GRT makes the new copy the active load: once written, it is opened in the main window.</summary>
    [SampleFact]
    public async Task CreateCopy_OpensTheNewFile()
    {
        using var fx = new Fx();
        var dir = Directory.CreateTempSubdirectory("grt-obt-").FullName;
        try
        {
            var vm = await Computed(fx);
            var path = Path.Combine(dir, "copy.grtload");
            fx.Dialogs.SaveAnswers.Enqueue(path);
            await vm.CreateCopyCommand.ExecuteAsync(null);
            Assert.Equal([path], fx.Opened);

            fx.Dialogs.SaveAnswers.Enqueue(null);   // cancelled: nothing opened
            await vm.CreateCopyCommand.ExecuteAsync(null);
            Assert.Single(fx.Opened);
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>View ▸ Units while the window is open: every box, label and result shows the new units, the same
    /// text as a window opened in them; back again gives the very same text (the values are kept in SI).</summary>
    [SampleFact]
    public async Task RefreshUnits_FollowsTheAppsUnits_BackAgainIsTheSameText()
    {
        using var fx = new Fx();
        fx.Prefs.ChronoDistance = 0;
        // a velocity on both display grids (whole ft/s, one decimal m/s): both windows calibrate to the same target
        double mv = Math.Round(Measured(fx.Doc, 0.02) / Units.Foot / 125) * 125 * Units.Foot;
        var units = UnitSet.Metric;
        var vm = new ObtViewModel(fx.Doc, units, S, null, fx.Prefs, fx.Dialogs, null, mv) { UnitsSource = () => units };
        await vm.ComputeCommand.ExecuteAsync(null);
        Assert.True(vm.IsResults);
        Assert.Equal(("m/s", "m", "mm"), (vm.VelocityUnit, vm.ChronoUnit, vm.BarrelLengthUnit));
        var metric = Shown(vm);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        units = UnitSet.Imperial;
        vm.RefreshUnits();
        var fresh = new ObtViewModel(fx.Doc, UnitSet.Imperial, S, null, fx.Prefs, fx.Dialogs, null, mv);
        await fresh.ComputeCommand.ExecuteAsync(null);
        Assert.Equal(("ft/s", "ft", "in"), (vm.VelocityUnit, vm.ChronoUnit, vm.BarrelLengthUnit));
        Assert.Equal(Shown(fresh), Shown(vm));
        Assert.NotEqual(metric, Shown(vm));
        foreach (var name in new[] { nameof(vm.BarrelLengthText), nameof(vm.VelocityLabel), nameof(vm.VelocityText),
                     nameof(vm.MuzzleVelocityText), nameof(vm.Summary) })
            Assert.Contains(name, changed);

        units = UnitSet.Metric;
        vm.RefreshUnits();
        Assert.Equal(metric, Shown(vm));
    }

    /// <summary>A typed box converts from the value typed and comes back to it; a refused (red) box keeps its
    /// text; the chronograph distance converts from the metres kept, not from its rounded text.</summary>
    [SampleFact]
    public void RefreshUnits_TypedBoxesConvert_RefusedOnesStay()
    {
        using var fx = new Fx();
        fx.Prefs.ChronoDistance = 3 * Units.Foot;
        var units = UnitSet.Metric;
        var vm = new ObtViewModel(fx.Doc, units, S, null, fx.Prefs, fx.Dialogs) { UnitsSource = () => units };
        Assert.Equal("0.914", vm.ChronoText);
        vm.VelocityText = "abc";

        units = UnitSet.Imperial;
        vm.RefreshUnits();
        Assert.Equal("3", vm.ChronoText);
        Assert.Equal(("abc", false), (vm.VelocityText, vm.VelocityValid));
        vm.VelocityText = "2800";

        units = UnitSet.Metric;
        vm.RefreshUnits();
        Assert.Equal(("853.4", "0.914"), (vm.VelocityText, vm.ChronoText));
        units = UnitSet.Imperial;
        vm.RefreshUnits();
        Assert.Equal(("2800", "3"), (vm.VelocityText, vm.ChronoText));
        Assert.Equal(3 * Units.Foot, fx.Prefs.ChronoDistance!.Value, 12);
    }

    /// <summary>Everything the window shows that has a unit, as one text.</summary>
    static string Shown(ObtViewModel vm) => string.Join("\n",
        vm.BarrelLengthText, vm.BarrelLengthUnit, vm.VelocityLabel, vm.VelocityText, vm.VelocityUnit, vm.ChronoText,
        vm.ChronoUnit, vm.MuzzleVelocityText, vm.ChargeText, vm.CurrentBltText, vm.TargetObtText,
        string.Join("|", vm.Summary.Select(r => r.Label + "=" + r.Value)));

    /// <summary>A folder the user may not write to is an error message, not a crash (GrtLoadFile.Save reports
    /// access denied as an IOException).</summary>
    [SampleFact]
    public async Task CreateCopy_ReadOnlyFolder_IsAnError()
    {
        if (OperatingSystem.IsWindows()) return;   // no Unix mode bits
        using var fx = new Fx();
        var dir = Directory.CreateTempSubdirectory("grt-obt-").FullName;
        File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var vm = await Computed(fx);
            fx.Dialogs.SaveAnswers.Enqueue(Path.Combine(dir, "copy.grtload"));
            await vm.CreateCopyCommand.ExecuteAsync(null);
            Assert.Single(fx.Dialogs.Errors);
            Assert.Empty(fx.Opened);   // nothing written: nothing to open
            Assert.Empty(Directory.GetFiles(dir));
        }
        finally
        {
            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(dir, true);
        }
    }
}
