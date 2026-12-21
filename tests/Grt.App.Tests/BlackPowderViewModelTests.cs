// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Black Powder Calculator (GRT's SpCalcWin).</summary>
public class BlackPowderViewModelTests
{
    // Cartridge, Goex FFg, 32 in, 493 gr round nose, 65 gr
    static readonly BlackPowderState Screenshot = new("Cartridge", "Goex FFg", "RoundNose", 32, 493, 65);

    [Fact]
    public void Lists_GrtsItems_InGrtsOrder()
    {
        var vm = new BlackPowderViewModel(null);
        Assert.Equal(["Muzzle loader", "Black Powder Cartridge"], vm.Formulas);
        Assert.Equal(BlackPowderCalculator.Powders.Select(p => p.Name), vm.Powders);
        Assert.Equal(["Round ball", "Round nose", "Minié ball"], vm.BulletTypes);
    }

    /// <summary>GRT's first run: Muzzle loader, nothing else set, no result.</summary>
    [Fact]
    public void NoSession_MuzzleLoader_NoResult()
    {
        var vm = new BlackPowderViewModel(null);
        Assert.Equal((0, -1, -1), (vm.FormulaIndex, vm.PowderIndex, vm.BulletTypeIndex));
        Assert.Equal(("", "", ""), (vm.BarrelLengthText, vm.BulletWeightText, vm.PowderChargeText));
        Assert.Equal("", vm.ResultText);
        Assert.Equal(BlackPowderState.Default, vm.State);
    }

    [Fact]
    public void Session_Restored_AndCalculated()
    {
        var vm = new BlackPowderViewModel(Screenshot);
        Assert.Equal((1, 1, 1), (vm.FormulaIndex, vm.PowderIndex, vm.BulletTypeIndex));
        Assert.Equal(("32", "493", "65"), (vm.BarrelLengthText, vm.BulletWeightText, vm.PowderChargeText));
        Assert.Equal("380 m/s (1248 ft/s)", vm.ResultText);
        Assert.Equal(Screenshot, vm.State);
    }

    /// <summary>Every change recalculates, no button.</summary>
    [Fact]
    public void EveryChange_Recalculates()
    {
        var vm = new BlackPowderViewModel(Screenshot);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.BulletTypeIndex = 0;
        Assert.Equal("348 m/s (1141 ft/s)", vm.ResultText);
        vm.BulletTypeIndex = 2;
        Assert.Equal("385 m/s (1263 ft/s)", vm.ResultText);
        vm.FormulaIndex = 0;
        Assert.Equal("333 m/s (1094 ft/s)", vm.ResultText);
        vm.PowderIndex = 0;
        Assert.Equal(Fps(BlackPowderFormula.MuzzleLoader, 1463, 32, 493, BlackPowderBullet.Minie, 65), vm.ResultText);
        vm.BarrelLengthText = "28";
        Assert.Equal(Fps(BlackPowderFormula.MuzzleLoader, 1463, 28, 493, BlackPowderBullet.Minie, 65), vm.ResultText);
        vm.BulletWeightText = "230";
        Assert.Equal(Fps(BlackPowderFormula.MuzzleLoader, 1463, 28, 230, BlackPowderBullet.Minie, 65), vm.ResultText);
        vm.PowderChargeText = "70";
        Assert.Equal(Fps(BlackPowderFormula.MuzzleLoader, 1463, 28, 230, BlackPowderBullet.Minie, 70), vm.ResultText);
        Assert.Contains(nameof(BlackPowderViewModel.ResultText), changed);
        Assert.Contains(nameof(BlackPowderViewModel.State), changed);
        Assert.Equal(new BlackPowderState("MuzzleLoader", "Goex Fg", "Minie", 28, 230, 70), vm.State);
    }

    static string Fps(BlackPowderFormula f, double p, double l, double b, BlackPowderBullet t, double c)
    {
        var (mps, fps) = BlackPowderCalculator.Rounded(BlackPowderCalculator.Velocity(f, p, l, b, t, c)!.Value);
        return $"{mps} m/s ({fps} ft/s)";
    }

    /// <summary>GRT's text fields take ',' for '.'.</summary>
    [Fact]
    public void Comma_IsADecimalPoint()
    {
        var vm = new BlackPowderViewModel(Screenshot);
        vm.PowderChargeText = "65,5";
        Assert.Equal(65.5, vm.State.PowderCharge);
        Assert.Equal(Fps(BlackPowderFormula.Cartridge, 1602, 32, 493, BlackPowderBullet.RoundNose, 65.5), vm.ResultText);
    }

    /// <summary>GRT: a missing or zero input leaves the result blank; the field that is not a number above zero is
    /// marked (an empty one is not).</summary>
    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("abc")]
    [InlineData("")]
    public void BadInput_BlankResult(string text)
    {
        var vm = new BlackPowderViewModel(Screenshot);
        vm.BarrelLengthText = text;
        Assert.Equal("", vm.ResultText);
        Assert.Equal(text.Length == 0, vm.BarrelLengthValid);
        Assert.True(vm.BulletWeightValid && vm.PowderChargeValid);
        Assert.Equal(0, vm.State.BarrelLength);
        vm.BarrelLengthText = "32";
        Assert.Equal("380 m/s (1248 ft/s)", vm.ResultText);
        Assert.True(vm.BarrelLengthValid);
    }

    /// <summary>A session saved by an earlier version with a powder that is no longer listed opens with the powder
    /// of its grade selected and a result, not with no powder and a blank.</summary>
    [Fact]
    public void APowderNoLongerListed_OpensAsTheOneOfItsGrade()
    {
        var vm = new BlackPowderViewModel(Screenshot with { Powder = "Swiss FFFg" });
        Assert.Equal(2, vm.PowderIndex);
        Assert.Equal("Goex FFFg", vm.State.Powder);
        Assert.NotEqual("", vm.ResultText);
        vm.Load(Screenshot with { Powder = "Wano PP" });
        Assert.Equal((1, "380 m/s (1248 ft/s)"), (vm.PowderIndex, vm.ResultText));   // Goex FFg, as the screenshot session
    }

    [Fact]
    public void NoPowderOrBulletType_BlankResult()
    {
        var vm = new BlackPowderViewModel(Screenshot with { Powder = "" });
        Assert.Equal("", vm.ResultText);
        vm = new BlackPowderViewModel(Screenshot with { BulletType = "" });
        Assert.Equal("", vm.ResultText);
        vm.BulletTypeIndex = 1;
        Assert.Equal("380 m/s (1248 ft/s)", vm.ResultText);
    }

    [Fact]
    public void Load_ReplacesEverything_BadSessionIsTheDefault()
    {
        var vm = new BlackPowderViewModel(Screenshot);
        vm.Load(new BlackPowderState("Laser", "Goex FFFFg", "Sabot", double.NaN, 12.25, -1));
        Assert.Equal((0, -1, -1), (vm.FormulaIndex, vm.PowderIndex, vm.BulletTypeIndex));
        Assert.Equal(("", "12.25", ""), (vm.BarrelLengthText, vm.BulletWeightText, vm.PowderChargeText));
        Assert.Equal("", vm.ResultText);
        vm.Load(null);
        Assert.Equal(BlackPowderState.Default, vm.State);
    }

    // ---- Kolbe's numerical model (ours, BNP1) ---------------------------------------------------------------------

    static string Kolbe(string powder, double bore, double barrel, double bullet, double charge)
    {
        var k = BlackPowderCalculator.Kolbe(BlackPowderCalculator.Find(powder), bore, barrel, bullet, charge)!.Value;
        var (mps, fps) = BlackPowderCalculator.Rounded(k.Fps);
        return $"Kolbe model: {mps} m/s ({fps} ft/s), peak {Math.Round(k.Psi * 0.0689475729316836, MidpointRounding.AwayFromZero)} bar " +
               $"({Math.Round(k.Psi, MidpointRounding.AwayFromZero)} psi)";
    }

    /// <summary>Without a bore there is no Kolbe line; GRT's result is unchanged either way.</summary>
    [Fact]
    public async Task Kolbe_NeedsTheBore()
    {
        var vm = new BlackPowderViewModel(Screenshot);
        Assert.Equal("", vm.BoreDiameterText);
        Assert.Equal("", vm.KolbeText);
        Assert.True(vm.KolbeTask.IsCompleted);
        vm.BoreDiameterText = "0.45";
        await vm.KolbeTask;
        Assert.Equal(Kolbe("Goex FFg", 0.45, 32, 493, 65), vm.KolbeText);
        Assert.Equal("380 m/s (1248 ft/s)", vm.ResultText);
        Assert.Equal(Screenshot with { BoreDiameter = 0.45 }, vm.State);
    }

    /// <summary>The model takes powder, bore, barrel, bullet and charge; formula and bullet type do not enter it.</summary>
    [Fact]
    public async Task Kolbe_FollowsTheInputs_NotFormulaOrBulletType()
    {
        var vm = new BlackPowderViewModel(Screenshot with { BoreDiameter = 0.45 });
        Assert.Equal("0.45", vm.BoreDiameterText);
        await vm.KolbeTask;
        string first = vm.KolbeText;
        Assert.Equal(Kolbe("Goex FFg", 0.45, 32, 493, 65), first);
        vm.FormulaIndex = 0;
        vm.BulletTypeIndex = -1;
        await vm.KolbeTask;
        Assert.Equal(first, vm.KolbeText);
        Assert.Equal("", vm.ResultText);
        vm.PowderIndex = 2;
        await vm.KolbeTask;
        Assert.Equal(Kolbe("Goex FFFg", 0.45, 32, 493, 65), vm.KolbeText);
        vm.PowderChargeText = "70";
        await vm.KolbeTask;
        Assert.Equal(Kolbe("Goex FFFg", 0.45, 32, 493, 70), vm.KolbeText);
        vm.BoreDiameterText = "abc";
        Assert.Equal("", vm.KolbeText);
        Assert.False(vm.BoreDiameterValid);
        vm.BoreDiameterText = "0,5";
        Assert.True(vm.BoreDiameterValid);
        await vm.KolbeTask;
        Assert.Equal(Kolbe("Goex FFFg", 0.5, 32, 493, 70), vm.KolbeText);
    }

    /// <summary>Kolbe's model runs off the UI thread after a pause; GRT's result is immediate. Typing on cancels the
    /// pending run, and the latest inputs win.</summary>
    [Fact]
    public async Task Kolbe_RunsLater_LatestInputsWin()
    {
        var vm = new BlackPowderViewModel(Screenshot);
        vm.BoreDiameterText = "0.45";
        Assert.False(vm.KolbeTask.IsCompleted);
        Assert.Equal("", vm.KolbeText);
        Assert.Equal("380 m/s (1248 ft/s)", vm.ResultText);
        var first = vm.KolbeTask;
        vm.BoreDiameterText = "0.5";
        var second = vm.KolbeTask;
        Assert.NotSame(first, second);
        await first;
        await second;
        Assert.Equal(Kolbe("Goex FFg", 0.5, 32, 493, 65), vm.KolbeText);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        vm.PowderChargeText = "66";
        Assert.True(sw.ElapsedMilliseconds < BlackPowderViewModel.Debounce.TotalMilliseconds);   // the setter does not run the model
        await vm.KolbeTask;
        Assert.Equal(Kolbe("Goex FFg", 0.5, 32, 493, 66), vm.KolbeText);
    }

    /// <summary>The Graphs button and window follow the Kolbe line: a run while it shows, none without a bore.</summary>
    [Fact]
    public async Task KolbeTrace_FollowsTheKolbeLine()
    {
        var vm = new BlackPowderViewModel(Screenshot);
        Assert.Null(vm.KolbeTrace);
        Assert.False(vm.HasKolbe);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        vm.BoreDiameterText = "0.45";
        await vm.KolbeTask;
        Assert.NotNull(vm.KolbeTrace);
        Assert.True(vm.HasKolbe);
        Assert.Contains(nameof(vm.HasKolbe), raised);
        var k = BlackPowderCalculator.Kolbe(BlackPowderCalculator.Find("Goex FFg"), 0.45, 32, 493, 65)!.Value;
        Assert.Equal(k.Trace.Count, vm.KolbeTrace!.Count);
        vm.BoreDiameterText = "";
        Assert.Null(vm.KolbeTrace);
        Assert.False(vm.HasKolbe);
    }

    /// <summary>The graphs in the app's units: ms, mm/bar/m/s metric, in/psi/ft/s imperial; the pointer's step.</summary>
    [Fact]
    public void Graphs_UseTheAppsUnits_AndFindTheStep()
    {
        var trace = new Grt.Engine.BlackPowderPoint[] { new(0, 0, 0, 1e5), new(0.001, 0.1, 100, 500e5), new(0.002, 0.5, 400, 100e5) };
        var m = new BlackPowderGraphs(trace, UnitSet.Metric);
        Assert.Equal([0, 1, 2], m.TimeMs);
        Assert.Equal(100, m.Travel[1], 1e-9);
        Assert.Equal(500, m.Pressure[1], 1e-9);
        Assert.Equal(400, m.Velocity[2], 1e-9);
        Assert.Equal("t = 1 ms   x = 100 mm   v = 100.0 m/s   p = 500 bar", m.Readout(1));
        var i = new BlackPowderGraphs(trace, UnitSet.Imperial);
        Assert.Equal(0.5 / 0.0254, i.Travel[2], 1e-9);
        Assert.Equal(500 * 14.503773773, i.Pressure[1], 0.01);
        Assert.Equal(400 / 0.3048, i.Velocity[2], 1e-9);

        Assert.Equal(-1, BlackPowderGraphs.Nearest(m.TimeMs, -0.1));
        Assert.Equal(-1, BlackPowderGraphs.Nearest(m.TimeMs, 2.1));
        Assert.Equal(0, BlackPowderGraphs.Nearest(m.TimeMs, 0.4));
        Assert.Equal(1, BlackPowderGraphs.Nearest(m.TimeMs, 0.6));
        Assert.Equal(2, BlackPowderGraphs.Nearest(m.TimeMs, 2));
        Assert.Equal(-1, BlackPowderGraphs.Nearest([], 0));
    }
}
