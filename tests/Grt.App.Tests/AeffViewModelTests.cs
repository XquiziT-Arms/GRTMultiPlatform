// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class AeffViewModelTests
{
    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly FieldViewModel Aeff, Dz;

        public Fx(UnitSet units)
        {
            Doc = Ws.Open(Samples.Load(Samples.Ladder));
            Ws.SetUnits(units);
            Aeff = Field("Aeff"); Dz = Field("Dz");
        }

        FieldViewModel Field(string name) => new(Doc,
            FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == "caliber" && f.Name == name), () => Ws.Units);

        public AeffViewModel Vm() => new(Doc, Aeff, Dz);

        public string? Var(string name) => Doc.GetVar("caliberfile", name);

        public void Dispose() => Ws.Dispose();
    }

    [SampleFact]
    public void Opens_Metric_FromTheLoadsBoreValues()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        Assert.Equal(("mm", "mm²"), (vm.LengthUnit, vm.AreaUnit));
        Assert.Equal(("7.21", "7.03", "2.79", "4"), (vm.ZText, vm.FText, vm.BText, vm.NText));
        Assert.Equal("39.871", vm.ResultText);   // the load's Aeff, not recomputed (that would be 39.832)
        Assert.Equal(("45.48 °", "2.73", "0.09"), (vm.AngleText, vm.LandWidthText, vm.LandHeightText));
        Assert.Equal("(Specification value: 39.87 mm²)", vm.SpecText);
        Assert.True(vm.HasSpec);
        Assert.Equal(BoreShape.Standard, vm.Shape);
        Assert.Equal(3, vm.Shapes.Count);
        Assert.True(vm.CanApply);
        Assert.Null(vm.Error);
    }

    [SampleFact]
    public void Opens_Imperial_LikeGrtsScreenshot()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        Assert.Equal(("in", "in²"), (vm.LengthUnit, vm.AreaUnit));
        Assert.Equal(("0.2839", "0.2768", "0.1098", "4"), (vm.ZText, vm.FText, vm.BText, vm.NText));
        Assert.Equal("0.0618", vm.ResultText);
        Assert.Equal(("45.46 °", "0.1076", "0.0035"), (vm.AngleText, vm.LandWidthText, vm.LandHeightText));
        Assert.Equal("(Specification value: 0.0618 in²)", vm.SpecText);
    }

    [SampleFact]
    public void Opens_ZeroBoreValues_AsBlankBoxes_ZFromDz_NoSpec()
    {
        using var fx = new Fx(UnitSet.Metric);
        foreach (var n in new[] { "c_Z", "c_F", "c_b_", "c_N", "c_Q" }) fx.Doc.SetVar("caliberfile", n, "0");
        fx.Doc.SetNumber("caliber", "Dz", 7.5, "mm");
        var vm = fx.Vm();
        Assert.Equal(("7.5", "", "", ""), (vm.ZText, vm.FText, vm.BText, vm.NText));
        Assert.Equal(("", "", ""), (vm.AngleText, vm.LandWidthText, vm.LandHeightText));
        Assert.Null(vm.SpecText);
        Assert.False(vm.HasSpec);
        Assert.False(vm.CanApply);
        Assert.Equal("39.871", vm.ResultText);   // incomplete inputs leave the result alone
    }

    [SampleFact]
    public void Opens_WithoutCaliberfile_BlankBoxesZFromDz_ApplyAddsThem()
    {
        using var fx = new Fx(UnitSet.Metric);
        fx.Doc.Xml.Root!.Element("InnerBallistikInput")!.Element("caliberfile")!.Remove();
        var vm = fx.Vm();
        Assert.Equal(("7.21", "", "", ""), (vm.ZText, vm.FText, vm.BText, vm.NText));   // Dz 7.2136
        vm.FText = "7.03"; vm.BText = "2.79"; vm.NText = "4";
        Assert.True(vm.Apply());
        Assert.Equal(("7.21", "7.03", "2.79", "4"), (fx.Var("c_Z"), fx.Var("c_F"), fx.Var("c_b_"), fx.Var("c_N")));
    }

    [SampleFact]
    public void ChangingAnInput_RecomputesTheResultAndLabels()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.ZText = "6.71"; vm.FText = "6.5"; vm.BText = "2.29"; vm.NText = "6";   // 6.5 Creedmoor CIP
        Assert.Equal("34.649", vm.ResultText);
        Assert.Equal(("40.37 °", "1.11"), (vm.AngleText, vm.LandWidthText));   // land height 0.105 is a rounding tie; not asserted
    }

    [SampleFact]
    public void ChangingTheShape_Recomputes()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.ShapeIndex = 1;
        Assert.Equal("40.313", vm.ResultText);
        vm.ShapeIndex = 2;
        Assert.Equal("25.992", vm.ResultText);   // 7.21² / 2
        vm.ShapeIndex = 0;
        Assert.Equal("39.832", vm.ResultText);
    }

    [SampleFact]
    public void ShapeIndexOutOfRange_ComputesAsStandard()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.ShapeIndex = -1;
        Assert.Equal(BoreShape.Standard, vm.Shape);
        Assert.Equal("39.832", vm.ResultText);
    }

    [SampleFact]
    public void TypedResult_IsKept_UntilAnInputChanges()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.ResultText = "40";
        Assert.Equal("40", vm.ResultText);
        Assert.True(vm.Apply());
        Assert.Equal(40, fx.Doc.GetNumber("caliber", "Aeff"), 6);
        vm.ZText = "7.22";
        Assert.NotEqual("40", vm.ResultText);
    }

    [SampleFact]
    public void FNotBelowZ_MarksBoth()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.FText = "7.21";
        Assert.False(vm.ZValid);
        Assert.False(vm.FValid);
        Assert.True(vm.BValid && vm.NValid);
        Assert.False(vm.CanApply);
    }

    [SampleTheory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("")]
    [InlineData("abc")]
    public void ZFAndB_MustBeNumbersAboveZero(string bad)
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.ZText = bad;
        Assert.False(vm.ZValid); Assert.True(vm.FValid); Assert.False(vm.CanApply);
        vm.ZText = "7.21"; vm.FText = bad;
        Assert.False(vm.FValid); Assert.True(vm.ZValid); Assert.False(vm.CanApply);
        vm.FText = "7.03"; vm.BText = bad;
        Assert.False(vm.BValid); Assert.False(vm.CanApply);
        vm.BText = "2.79";
        Assert.True(vm.CanApply);
    }

    [SampleTheory]
    [InlineData("4.5")]
    [InlineData("0")]
    [InlineData("-4")]
    [InlineData("")]
    public void GrooveCount_MustBeAWholeNumberAtLeastOne(string bad)
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.NText = bad;
        Assert.False(vm.NValid);
        Assert.False(vm.CanApply);
        Assert.Equal("", vm.AngleText);
    }

    [SampleFact]
    public void LandsWidthNotAboveZero_MarksBAndN()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.BText = "6";   // π·7.03 − 4·6 < 0
        Assert.False(vm.BValid);
        Assert.False(vm.NValid);
        Assert.True(vm.ZValid && vm.FValid);
        Assert.False(vm.CanApply);
    }

    [SampleTheory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("x")]
    [InlineData("")]
    public void Result_MustBeANumberAboveZero(string bad)
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.ResultText = bad;
        Assert.False(vm.ResultValid);
        Assert.False(vm.CanApply);
        Assert.False(vm.Apply());
    }

    [SampleFact]
    public void ManySided_WithTwoGrooves_ResultIsRed()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.BText = "1"; vm.NText = "2"; vm.ShapeIndex = 2;   // sin(π) ≈ 1e-16
        Assert.Equal("0", vm.ResultText);
        Assert.False(vm.ResultValid);
        Assert.False(vm.CanApply);
    }

    [SampleFact]
    public void Apply_Metric_WritesAeffAndBoreInMm()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.ZText = "6.71"; vm.FText = "6.5"; vm.BText = "2.29"; vm.NText = "6";
        Assert.True(vm.Apply());
        Assert.Equal(34.649, fx.Doc.GetNumber("caliber", "Aeff"), 6);
        Assert.Equal(("6.71", "6.5", "2.29", "6"), (fx.Var("c_Z"), fx.Var("c_F"), fx.Var("c_b_"), fx.Var("c_N")));
        Assert.Equal("39.87", fx.Var("c_Q"));   // the CIP value is not ours to change
        Assert.True(fx.Doc.Changed);
    }

    [SampleFact]
    public void Apply_Imperial_WritesAeffAndBoreInMm()
    {
        using var fx = new Fx(UnitSet.Imperial);
        fx.Doc.SetVar("caliberfile", "c_Z", "7.2");   // opens as 0.2835, so typing 0.2839 is a change to write
        var vm = fx.Vm();
        vm.ZText = "0.2839";   // the result is recomputed: 0.061755 → 0.0618
        Assert.Equal("0.0618", vm.ResultText);
        Assert.True(vm.Apply());
        Assert.Equal(39.870888, fx.Doc.GetNumber("caliber", "Aeff"), 6);   // 0.0618 in², as GRT stored it
        Assert.Equal(("7.2111", "7.03", "2.79", "4.00"), (fx.Var("c_Z"), fx.Var("c_F"), fx.Var("c_b_"), fx.Var("c_N")));
    }

    [SampleTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Apply_KeepsTheStoredBoreValuesOfUntouchedBoxes(bool imperial)
    {
        using var fx = new Fx(imperial ? UnitSet.Imperial : UnitSet.Metric);
        fx.Doc.SetVar("caliberfile", "c_b_", "2.786");   // 3 places: the metric box shows 2.79
        var vm = fx.Vm();
        vm.ShapeIndex = 1;
        Assert.True(vm.Apply());
        Assert.Equal(("7.21", "7.03", "2.786", "4.00"), (fx.Var("c_Z"), fx.Var("c_F"), fx.Var("c_b_"), fx.Var("c_N")));
    }

    [SampleFact]
    public void Opens_WithNoAeff_ShowsTheComputedResult()
    {
        using var fx = new Fx(UnitSet.Metric);
        fx.Doc.Set("caliber", "Aeff", "0");
        var vm = fx.Vm();
        Assert.Equal("39.832", vm.ResultText);
        Assert.True(vm.CanApply);
    }

    [SampleFact]
    public void Apply_OnALockedLoad_ShowsTheErrorAndWritesNothing()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.ZText = "7.25";
        fx.Doc.Locked = true;
        Assert.False(vm.Apply());
        Assert.NotNull(vm.Error);
        fx.Doc.Locked = false;
        Assert.Equal("7.21", fx.Var("c_Z"));
        Assert.Equal(39.870888, fx.Doc.GetNumber("caliber", "Aeff"), 6);
    }

    [SampleFact]
    public void Picture_FollowsTheInputs()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        var p = vm.Picture!;
        Assert.Equal((BoreShape.Standard, 4), (p.Shape, p.N));
        Assert.Equal(0.00721, p.Z, 9);
        Assert.Equal(0.00703, p.F, 9);
        Assert.Equal(0.00279, p.B, 9);
        vm.ShapeIndex = 2;
        Assert.Equal(BoreShape.PolygonalSided, vm.Picture!.Shape);
        vm.NText = "x";
        Assert.Equal(0, vm.Picture!.N);   // invalid input: only the Z circle
        vm.ZText = "";
        Assert.Null(vm.Picture);
    }

    [SampleFact]
    public void InputChanges_RaisePropertyChanged_ForTheDerivedValues()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        var seen = new List<string?>();
        vm.PropertyChanged += (_, e) => seen.Add(e.PropertyName);
        vm.NText = "6";
        Assert.Contains(nameof(vm.ResultText), seen);
        foreach (var n in new[] { nameof(vm.AngleText), nameof(vm.LandWidthText), nameof(vm.LandHeightText), nameof(vm.Picture),
                     nameof(vm.ZValid), nameof(vm.FValid), nameof(vm.BValid), nameof(vm.NValid), nameof(vm.ResultValid), nameof(vm.CanApply) })
            Assert.Contains(n, seen);
    }

    [SampleFact]
    public void Apply_IsOneUndoStep()
    {
        using var fx = new Fx(UnitSet.Metric);
        var aeff = fx.Doc.GetNumber("caliber", "Aeff");
        var (z, f) = (fx.Var("c_Z"), fx.Var("c_F"));
        var vm = fx.Vm();
        vm.ZText = "7.3"; vm.FText = "7.1";
        Assert.True(vm.Apply());
        Assert.NotEqual(z, fx.Var("c_Z"));
        fx.Doc.Undo();
        Assert.False(fx.Doc.CanUndo);
        Assert.Equal(aeff, fx.Doc.GetNumber("caliber", "Aeff"));
        Assert.Equal((z, f), (fx.Var("c_Z"), fx.Var("c_F")));
    }
}
