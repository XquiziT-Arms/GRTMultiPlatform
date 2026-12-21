// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class PcdViewModelTests
{
    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly FieldViewModel Pcd, Mc, CaseVol;

        public Fx(UnitSet units)
        {
            Doc = Ws.Open(Samples.Load(Samples.Ladder));
            Ws.SetUnits(units);
            Pcd = Field("propellant", "pcd"); Mc = Field("propellant", "mc"); CaseVol = Field("caliber", "casevol");
        }

        FieldViewModel Field(string section, string name) => new(Doc,
            FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == section && f.Name == name), () => Ws.Units);

        public PcdViewModel Vm() => new(Pcd, Mc, CaseVol);

        public void Dispose() => Ws.Dispose();
    }

    /// <summary>The window's order: empty, with powder, then with water (no powder in a wet case).</summary>
    static void Weigh(PcdCase c, string empty, string powder, string water) =>
        (c.EmptyText, c.PowderFilledText, c.WaterFilledText) = (empty, powder, water);

    [SampleFact]
    public void TheSpecsExample_45grPowder_52grWater_IsAbout864()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        Assert.Equal("gr", vm.MassUnit);
        Assert.Equal(10, vm.Cases.Count);
        Assert.False(vm.CanApply);
        Weigh(vm.Cases[0], "180", "225", "232");
        Assert.Equal(45.0 / 52.0 * 998, vm.Result!.Value, 9);
        Assert.Equal(863.65, vm.Result.Value, 2);
        Assert.Equal(("45", "52"), (vm.Cases[0].PowderNetText, vm.Cases[0].WaterNetText));
        Assert.Equal(("45", "52"), (vm.PowderText, vm.WaterText));
        Assert.Equal("Average of 1 cases", vm.CountText);
        Assert.True(vm.CanApply);
    }

    [SampleFact]
    public void SeveralCases_AverageTheWeights_ACommaWorksAsDecimalPoint()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        Weigh(vm.Cases[0], "180", "225", "232");
        Weigh(vm.Cases[3], "181,5", "226,5", "231,5");   // water 50, powder 45
        Assert.Equal(45.0 / 51.0 * 998, vm.Result!.Value, 9);
        Assert.Equal(("45", "51"), (vm.PowderText, vm.WaterText));
        Assert.Equal("Average of 2 cases", vm.CountText);
    }

    [SampleFact]
    public void Metric_WeighsInGrams()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        Assert.Equal("g", vm.MassUnit);
        Weigh(vm.Cases[0], "11.66", "14.58", "15.03");   // 2.92 g powder, 3.37 g water
        Assert.Equal(2.92 / 3.37 * 998, vm.Result!.Value, 6);
    }

    [SampleFact]
    public void AHalfWeighedOrWrongCase_IsRedAndBlocksApply()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        Weigh(vm.Cases[0], "180", "225", "232");
        var c = vm.Cases[1];
        c.EmptyText = "180";
        Assert.True((c.EmptyValid, c.PowderValid, c.WaterValid) == (true, false, false));
        Assert.False(vm.CanApply);
        Assert.Null(vm.Result);
        Weigh(c, "180", "x", "175");   // powder not a number, water lighter than empty
        Assert.False(c.WaterValid || c.PowderValid);
        Assert.False(vm.CanApply);
        Weigh(c, "", "", "");   // cleared: left out again
        Assert.True(c.EmptyValid && c.PowderValid && c.WaterValid);
        Assert.True(vm.CanApply);
        Assert.False(vm.Cases[2].IsBad);
    }

    [SampleFact]
    public void TheWaterWeight_IsTheCaseVolume_52grWater_Is52grH2O()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        Assert.Equal("gr H₂O", vm.VolumeUnit);
        Weigh(vm.Cases[0], "180", "225", "232");
        Weigh(vm.Cases[1], "181", "226", "234");   // water 53
        Assert.Equal(52.5, UnitCatalog.GrainH2O.FromBase(vm.CaseVolume!.Value), 9);
        Assert.Equal("52.5", vm.CaseVolumeText);
        vm.Cases[2].EmptyText = "180";   // a half-weighed case: no results
        Assert.Null(vm.CaseVolume);
        Assert.Equal("", vm.CaseVolumeText);
    }

    [SampleFact]
    public void Metric_CaseVolume_ShowsInTheLoadsUnit()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        Weigh(vm.Cases[0], "11.66", "14.58", "15.03");   // 3.37 g water
        Assert.Equal(3.37 * 0.001 * UnitCatalog.GrainH2O.Factor / Grt.Engine.Units.Grain, vm.CaseVolume!.Value, 12);
        Assert.Equal(fx.CaseVol.DisplayUnit!.FromBase(vm.CaseVolume.Value),
            double.Parse(vm.CaseVolumeText, System.Globalization.CultureInfo.InvariantCulture), 2);
    }

    [SampleFact]
    public void Apply_WritesPcdAndCaseVolume_MarksThemVerified_InOneUndoStep()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var (pcd, vol) = (fx.Pcd.BaseValue, fx.CaseVol.BaseValue);
        Assert.Equal(MeasureState.Unverified, fx.Pcd.MeasureState);
        var vm = fx.Vm();
        Assert.True(vm.ApplyPcd);
        vm.ApplyCaseVolume = true;
        Weigh(vm.Cases[0], "180", "225", "232");
        Assert.True(vm.Apply());
        Assert.Equal(45.0 / 52.0 * 998, fx.Pcd.BaseValue!.Value, 6);
        Assert.Equal(52, UnitCatalog.GrainH2O.FromBase(fx.CaseVol.BaseValue!.Value), 6);
        Assert.Equal(MeasureState.Verified, fx.Pcd.MeasureState);
        Assert.Equal(MeasureState.Verified, Measured.State(fx.Doc, "caliber", "casevol"));
        fx.Doc.Undo();
        Assert.False(fx.Doc.CanUndo);
        Assert.Equal((pcd, vol), (fx.Pcd.BaseValue, fx.CaseVol.BaseValue));
        Assert.Equal(MeasureState.Unverified, Measured.State(fx.Doc, "propellant", "pcd"));
        Assert.NotEqual(MeasureState.Verified, Measured.State(fx.Doc, "caliber", "casevol"));
    }

    [SampleFact]
    public void ByDefault_ApplyWritesOnlyPcd_TheVerifiedCaseVolumeStays()
    {
        using var fx = new Fx(UnitSet.Imperial);
        fx.CaseVol.ConfirmMeasureCommand.Execute(null);
        var vol = fx.CaseVol.BaseValue;
        Assert.Equal(MeasureState.Verified, Measured.State(fx.Doc, "caliber", "casevol"));
        var vm = fx.Vm();
        Assert.False(vm.ApplyCaseVolume);
        Weigh(vm.Cases[0], "100", "145", "169");   // A tester's known 69 gr H2O case
        Assert.Equal(45.0 / 69.0 * 998, vm.Result!.Value, 6);
        Assert.True(vm.Apply());
        Assert.Equal(vol, fx.CaseVol.BaseValue);
        Assert.Equal(MeasureState.Verified, Measured.State(fx.Doc, "caliber", "casevol"));
        Assert.Equal(MeasureState.Verified, fx.Pcd.MeasureState);
    }

    [SampleFact]
    public void VerifiedCaseVolume_TickIsOffAndLocked_ApplyNeverWritesIt()
    {
        using var fx = new Fx(UnitSet.Imperial);
        fx.CaseVol.ConfirmMeasureCommand.Execute(null);
        var vol = fx.CaseVol.BaseValue;
        var vm = fx.Vm();
        Assert.False(vm.CanApplyCaseVolume);
        vm.ApplyCaseVolume = true;   // refused: the verified Case volume stays
        Assert.False(vm.ApplyCaseVolume);
        Weigh(vm.Cases[0], "100", "145", "169");
        Assert.NotNull(vm.CaseVolume);
        vm.ApplyPcd = false;
        Assert.False(vm.CanApply);
        vm.ApplyPcd = true;
        Assert.True(vm.Apply());
        Assert.Equal(vol, fx.CaseVol.BaseValue);
        Assert.Equal(MeasureState.Verified, Measured.State(fx.Doc, "caliber", "casevol"));
    }

    [SampleFact]
    public void UnverifiedCaseVolume_TickCanBeSet()
    {
        using var fx = new Fx(UnitSet.Imperial);
        Assert.NotEqual(MeasureState.Verified, Measured.State(fx.Doc, "caliber", "casevol"));
        var vm = fx.Vm();
        Assert.True(vm.CanApplyCaseVolume);
        vm.ApplyCaseVolume = true;
        Assert.True(vm.ApplyCaseVolume);
    }

    [SampleFact]
    public void Apply_WritesOnlyTheTickedOnes_NoTickNoApply()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var (pcd, vol) = (fx.Pcd.BaseValue, fx.CaseVol.BaseValue);
        var vm = fx.Vm();
        Weigh(vm.Cases[0], "180", "225", "232");
        vm.ApplyCaseVolume = true;
        vm.ApplyPcd = false;
        Assert.True(vm.CanApply);
        vm.ApplyCaseVolume = false;
        Assert.False(vm.CanApply);
        Assert.False(vm.Apply());
        vm.ApplyCaseVolume = true;
        Assert.True(vm.Apply());
        Assert.Equal(pcd, fx.Pcd.BaseValue);
        Assert.NotEqual(vol, fx.CaseVol.BaseValue);
        fx.Doc.Undo();
        Assert.Equal(vol, fx.CaseVol.BaseValue);

        vm.ApplyCaseVolume = false;
        vm.ApplyPcd = true;
        Assert.True(vm.Apply());
        Assert.NotEqual(pcd, fx.Pcd.BaseValue);
        Assert.Equal(vol, fx.CaseVol.BaseValue);
    }

    [SampleFact]
    public void ShowsTheLoadsPcdNow()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        Assert.StartsWith("Pcd in the load now: ", vm.CurrentText);
        Assert.StartsWith("Case volume in the load now: ", vm.CurrentCaseVolumeText);
        Assert.EndsWith(" gr H₂O", vm.CurrentCaseVolumeText);
        Assert.Equal(Strings.Format("Assist_Pcd_Units", "gr"), vm.UnitsText);
    }
}
