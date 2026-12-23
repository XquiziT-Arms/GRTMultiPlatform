// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class PtViewModelTests
{
    static readonly Settings S = new();
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(S, TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly FieldViewModel Tcc, Tch;
        readonly bool _outcome;

        public Fx(UnitSet units, bool withOutcome = true)
        {
            Doc = Ws.Open(Samples.Load(Samples.Ladder));
            Ws.SetUnits(units);
            Tcc = Field("tcc"); Tch = Field("tch");
            _outcome = withOutcome;
        }

        FieldViewModel Field(string name) => new(Doc,
            FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == "propellant" && f.Name == name), () => Ws.Units);

        public PtViewModel Vm() => new(Tcc, Tch, Doc, S, _outcome ? LadderDriver.Compute(Doc.Snapshot(), S) : null);

        /// <summary>The engine's velocity at t °C with these coefficients, in m/s.</summary>
        public double V(double t, double tcc, double tch) => TempCoeffSearch.Trial(Doc.Snapshot(), S, t, tcc, tch).MuzzleVelocity;

        public void Dispose() => Ws.Dispose();
    }

    static string Fps(double ms) => (ms / Units.Foot).ToString("0.###", Inv);
    static string Ms(double ms) => ms.ToString("0.###", Inv);

    [SampleFact]
    public void Opens_Metric()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        Assert.Equal(("°C", "m/s"), (vm.TempUnit, vm.VelocityUnit));
        Assert.Equal(("-20", "21", "60"), (vm.ColdTempText, vm.NormalTempText, vm.HotTempText));
        Assert.Equal(("", "", ""), (vm.ColdVText, vm.NormalVText, vm.HotVText));
        Assert.Equal(("", ""), (vm.TccText, vm.TchText));
        Assert.False(vm.ColdVValid);
        Assert.False(vm.CalculateCommand.CanExecute(null));
        Assert.False(vm.CanApply);
    }

    [SampleFact]
    public void Opens_Imperial()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        Assert.Equal(("°F", "ft/s"), (vm.TempUnit, vm.VelocityUnit));
        Assert.Equal(("-4", "70", "140"), (vm.ColdTempText, vm.NormalTempText, vm.HotTempText));
    }

    /// <summary>The velocity in the unit picked on its own over the diagram, not the system's.</summary>
    [SampleFact]
    public void Velocity_InTheUnitPickedOverTheDiagram()
    {
        using var fx = new Fx(UnitSet.Imperial.With("velocity", UnitCatalog.MetrePerSecond));
        Assert.Equal(("°F", "m/s"), (fx.Vm().TempUnit, fx.Vm().VelocityUnit));
    }

    [SampleFact]
    public void RedRules_Velocity()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.ColdVText = "0"; Assert.False(vm.ColdVValid);
        vm.ColdVText = "3000"; Assert.False(vm.ColdVValid);
        vm.ColdVText = "2999"; Assert.True(vm.ColdVValid);
        vm.ColdVText = "abc"; Assert.False(vm.ColdVValid);
        vm.ColdVText = "850,5"; Assert.True(vm.ColdVValid);   // comma decimal
    }

    [SampleFact]
    public void RedRules_Temperatures_Metric()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.ColdTempText = "20.4"; Assert.True(vm.ColdTempValid);    // rounds to 20
        vm.ColdTempText = "20.5"; Assert.False(vm.ColdTempValid);   // rounds to 21
        vm.ColdTempText = ""; Assert.False(vm.ColdTempValid);
        vm.HotTempText = "21.4"; Assert.False(vm.HotTempValid);     // rounds to 21
        vm.HotTempText = "22"; Assert.True(vm.HotTempValid);
        vm.HotTempText = "60.4"; Assert.True(vm.HotTempValid);
        vm.HotTempText = "61"; Assert.False(vm.HotTempValid);
    }

    [SampleFact]
    public void RedRules_Temperatures_Imperial()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        vm.ColdTempText = "70"; Assert.False(vm.ColdTempValid);   // 21.1 °C rounds to 21
        vm.ColdTempText = "68"; Assert.True(vm.ColdTempValid);    // 20 °C
        vm.HotTempText = "141"; Assert.False(vm.HotTempValid);    // 60.6 °C rounds to 61
    }

    void Fill(Fx fx, PtViewModel vm, Func<double, string> show)
    {
        vm.ColdVText = show(fx.V(-20, -0.03, 0.05));
        vm.NormalVText = show(fx.V(21, -0.03, 0.05));
        vm.HotVText = show(fx.V(60, -0.03, 0.05));
    }

    [SampleFact]
    public async Task Calculate_FillsTheBoxes_Imperial()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        Fill(fx, vm, Fps);
        Assert.True(vm.CalculateCommand.CanExecute(null));
        await vm.CalculateCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal("-0.0300", vm.TccText);
        Assert.Equal("0.0500", vm.TchText);
        Assert.True(vm.CanApply);
    }

    [SampleFact]
    public async Task EditingAnInput_ClearsTheResult()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        Fill(fx, vm, Ms);
        await vm.CalculateCommand.ExecuteAsync(null);
        Assert.NotEqual("", vm.TccText);
        vm.HotTempText = "55";
        Assert.Equal(("", ""), (vm.TccText, vm.TchText));
        Assert.False(vm.CanApply);
    }

    [SampleFact]
    public async Task EditingDuringCalculate_DropsTheLateResult()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        Fill(fx, vm, Ms);
        var run = vm.CalculateCommand.ExecuteAsync(null);
        vm.HotTempText = "55";
        await run;
        Assert.Equal(("", ""), (vm.TccText, vm.TchText));
    }

    [SampleFact]
    public async Task Unreachable_ShowsError_ApplyDisabled()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        Fill(fx, vm, Ms);
        vm.ColdVText = "10";
        await vm.CalculateCommand.ExecuteAsync(null);
        Assert.Equal("No cold coefficient matches the cold velocity.", vm.Error);
        Assert.False(vm.CanApply);
    }

    [SampleFact]
    public void NoOutcome_CalculateDisabled()
    {
        using var fx = new Fx(UnitSet.Metric, withOutcome: false);
        var vm = fx.Vm();
        Fill(fx, vm, Ms);
        Assert.False(vm.CalculateCommand.CanExecute(null));
        Assert.Equal(Strings.Get("Assist_Pt_NeedResult"), vm.CalcHint);
    }

    [SampleFact]
    public void Hint_AsksForNumbers_ThenGoesAway()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        Assert.Equal(Strings.Get("Assist_Pt_NeedValues"), vm.CalcHint);
        Fill(fx, vm, Ms);
        Assert.Equal("", vm.CalcHint);
    }

    [SampleFact]
    public void ResultBoxes_TypedValues()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.TccText = "abc"; Assert.False(vm.TccValid);
        vm.TccText = ""; Assert.True(vm.TccValid);   // empty is not red, but OK needs a number
        vm.TccText = "0"; vm.TchText = "0";
        Assert.False(vm.CanApply);                  // both 0 would mean the engine's defaults
        vm.TccText = "-0,025"; vm.TchText = "0.04";
        Assert.True(vm.CanApply);
    }

    [SampleFact]
    public void Apply_WritesBoth()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.TccText = "-0.025"; vm.TchText = "0.04";
        Assert.True(vm.Apply());
        Assert.Equal(-0.025, fx.Doc.GetNumber("propellant", "tcc"), 9);
        Assert.Equal(0.04, fx.Doc.GetNumber("propellant", "tch"), 9);
    }

    [SampleFact]
    public void Apply_IsOneUndoStep()
    {
        using var fx = new Fx(UnitSet.Metric);
        var (tcc, tch) = (fx.Doc.Get("propellant", "tcc"), fx.Doc.Get("propellant", "tch"));
        var vm = fx.Vm();
        vm.TccText = "-0.025"; vm.TchText = "0.04";
        Assert.True(vm.Apply());
        fx.Doc.Undo();
        Assert.False(fx.Doc.CanUndo);
        Assert.Equal((tcc, tch), (fx.Doc.Get("propellant", "tcc"), fx.Doc.Get("propellant", "tch")));
    }

    /// <summary>An engine failure shows Compute_Failed in the window instead of escaping the command.</summary>
    [SampleFact]
    public async Task EngineFailure_ShowsTheError()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = new PtViewModel(fx.Tcc, fx.Tch, fx.Doc, S, LadderDriver.Compute(fx.Doc.Snapshot(), S))
            { SettingsSource = () => throw new InvalidDataException("boom") };
        Fill(fx, vm, Ms);
        await vm.CalculateCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format("Compute_Failed", "boom"), vm.Error);
        Assert.False(vm.CanApply);
    }
}
