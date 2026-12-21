// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class PowderMassViewModelTests
{
    static readonly Settings S = new();

    static (LoadDocument Doc, FieldViewModel Mc, PowderMassViewModel Vm) Make(UnitSet units, bool withOutcome = true)
    {
        var ws = new Workspace(S, TimeSpan.FromMilliseconds(20));
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        ws.SetUnits(units);
        var def = FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == "propellant" && f.Name == "mc");
        var mc = new FieldViewModel(doc, def, () => ws.Units);
        var outcome = withOutcome ? LadderDriver.Compute(doc.Snapshot(), S) : null;
        return (doc, mc, new PowderMassViewModel(mc, doc, S, outcome));
    }

    [SampleFact]
    public void NoTargets_CalculateDisabled()
    {
        var (_, _, vm) = Make(UnitSet.Imperial);
        Assert.False(vm.CalculateCommand.CanExecute(null));
        vm.MuzzleVelocity.Text = "2950";
        Assert.True(vm.CalculateCommand.CanExecute(null));
    }

    [SampleFact]
    public void Target_CommaDecimal_And_Junk()
    {
        var (_, _, vm) = Make(UnitSet.Imperial);
        vm.MuzzleVelocity.Text = "2950,5";
        Assert.Equal(2950.5 * Units.Foot, vm.MuzzleVelocity.EngineValue!.Value, 9);
        vm.BarrelTime.Text = "abc";
        Assert.True(vm.BarrelTime.IsInvalid);
        Assert.False(vm.CalculateCommand.CanExecute(null));
    }

    /// <summary>GRT: a target of 0 is off; only a positive value is a target.</summary>
    [SampleFact]
    public void ZeroOrNegativeTarget_IsNoTarget()
    {
        var (_, _, vm) = Make(UnitSet.Imperial);
        vm.MaxPressure.Text = "0";
        Assert.Null(vm.MaxPressure.EngineValue);
        Assert.False(vm.MaxPressure.IsInvalid);
        Assert.False(vm.CalculateCommand.CanExecute(null));
        vm.MuzzleVelocity.Text = "-100";
        Assert.Null(vm.MuzzleVelocity.EngineValue);
        Assert.False(vm.CalculateCommand.CanExecute(null));
        vm.MuzzleVelocity.Text = "2950";
        Assert.True(vm.CalculateCommand.CanExecute(null));
    }

    [SampleFact]
    public void TakeCurrent_FillsFromTheLastResult()
    {
        var (doc, _, vm) = Make(UnitSet.Imperial);
        var main = LadderDriver.Compute(doc.Snapshot(), S).Main;
        vm.MuzzleVelocity.TakeCurrentCommand.Execute(null);
        vm.LoadRatio.TakeCurrentCommand.Execute(null);
        Assert.Equal((main.MuzzleVelocity / Units.Foot).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), vm.MuzzleVelocity.Text);
        Assert.Equal((main.LoadRatio * 100).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture), vm.LoadRatio.Text);
    }

    [SampleFact]
    public void TakeCurrent_WithoutResult_LeavesBoxEmpty()
    {
        var (_, _, vm) = Make(UnitSet.Imperial, withOutcome: false);
        vm.MaxPressure.TakeCurrentCommand.Execute(null);
        Assert.Equal("", vm.MaxPressure.Text);
    }

    [SampleFact]
    public void PmaxMinus15_FromTheCaliberLimit()   // GRT: 54244 psi on load 006
    {
        var (_, _, vm) = Make(UnitSet.Imperial);
        vm.PmaxMinus15Command.Execute(null);
        Assert.Equal("54244", vm.MaxPressure.Text);
    }

    [SampleFact]
    public async Task Charge_ShowsInTheChargeFieldsUnit()
    {
        var (_, _, vm) = Make(UnitSet.Metric.With("mc", UnitCatalog.Grain));
        vm.MuzzleVelocity.Text = "899";   // 2950 ft/s
        vm.BarrelTime.Text = "1.5";
        await vm.CalculateCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.EndsWith(" gr", vm.ResultText);
    }

    [SampleFact]
    public async Task Calculate_ShowsCharge_AndMarksReached()
    {
        var (_, _, vm) = Make(UnitSet.Imperial);
        vm.MuzzleVelocity.Text = "2950";
        vm.BarrelTime.Text = "1.5";
        await vm.CalculateCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal("58.68 gr", vm.ResultText);
        Assert.True(vm.MuzzleVelocity.IsReached);
        Assert.False(vm.BarrelTime.IsReached);
    }

    /// <summary>Every reason the search can fail for has a translatable text.</summary>
    [Fact]
    public void EveryFailure_HasAText()
    {
        foreach (var f in Enum.GetValues<ChargeSearchFailure>().Where(f => f != ChargeSearchFailure.None))
            Assert.NotNull(Strings.Find("Assist_Mc_" + f));
        foreach (var f in Enum.GetValues<TempCoeffFailure>().Where(f => f != TempCoeffFailure.None))
            Assert.NotNull(Strings.Find("Assist_Pt_" + f));
    }

    [SampleFact]
    public async Task Calculate_Error_Shows()
    {
        var (_, _, vm) = Make(UnitSet.Imperial);
        vm.MuzzleVelocity.Text = "99999";
        await vm.CalculateCommand.ExecuteAsync(null);
        Assert.Equal("No target is reached with this load.", vm.Error);
        Assert.False(vm.HasResult);
    }

    [SampleFact]
    public async Task EditingATarget_ClearsTheResult()
    {
        var (_, _, vm) = Make(UnitSet.Imperial);
        vm.MuzzleVelocity.Text = "2950";
        await vm.CalculateCommand.ExecuteAsync(null);
        Assert.True(vm.HasResult);
        vm.MuzzleVelocity.Text = "2900";
        Assert.False(vm.HasResult);
        Assert.Null(vm.ResultText);
        Assert.False(vm.MuzzleVelocity.IsReached);
    }

    [SampleFact]
    public async Task Apply_InGrams_KeepsFullPrecision()
    {
        var (doc, mc, vm) = Make(UnitSet.Metric);
        vm.MuzzleVelocity.Text = (2950 * Units.Foot).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        await vm.CalculateCommand.ExecuteAsync(null);
        Assert.True(vm.Apply());
        Assert.Equal(vm.ChargeKg!.Value, mc.BaseValue!.Value, 15);
        Assert.True(doc.Changed);
    }

    [SampleFact]
    public async Task Apply_OnLockedDocument_KeepsWindowOpenWithError()
    {
        var (doc, mc, vm) = Make(UnitSet.Imperial);
        double before = mc.BaseValue!.Value;
        vm.MuzzleVelocity.Text = "2950";
        await vm.CalculateCommand.ExecuteAsync(null);
        doc.Locked = true;
        Assert.False(vm.Apply());
        Assert.NotNull(vm.Error);
        Assert.Equal(before, mc.BaseValue!.Value);
    }

    /// <summary>An engine failure shows Compute_Failed in the window instead of escaping the command.</summary>
    [SampleFact]
    public async Task EngineFailure_ShowsTheError()
    {
        var (doc, mc, _) = Make(UnitSet.Imperial);
        var vm = new PowderMassViewModel(mc, doc, S, null) { SettingsSource = () => throw new InvalidDataException("boom") };
        vm.MuzzleVelocity.Text = "2950";
        await vm.CalculateCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format("Compute_Failed", "boom"), vm.Error);
    }
}
