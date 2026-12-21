// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class TailViewModelTests
{
    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly FieldViewModel Type, L, A, B;

        public Fx(UnitSet units)
        {
            Doc = Ws.Open(Samples.Load(Samples.Ladder));   // 006: gTailType 2, gtailh 6.2, gTailDiaA 7.2, gTailDiaB 5.8 mm
            Ws.SetUnits(units);
            Type = Field("gTailType"); L = Field("gtailh"); A = Field("gTailDiaA"); B = Field("gTailDiaB");
        }

        FieldViewModel Field(string name) => new(Doc,
            FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == "projectile" && f.Name == name), () => Ws.Units);

        public TailViewModel Vm() => new(Type, L, A, B);

        public double Get(string name) => Doc.GetNumber("projectile", name);

        public void Dispose() => Ws.Dispose();
    }

    [SampleFact]
    public void Opens_OnTheLoadsCard_WithItsValues()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        Assert.Equal(3, vm.CardIndex);
        Assert.Equal(TailCard.Boattail, vm.Card);
        Assert.Equal("Boattail", vm.CardName);
        Assert.Equal("mm", vm.Unit);
        Assert.Equal(("6.2", "7.2", "5.8"), (vm.LText, vm.AText, vm.BText));
        Assert.True(vm.UsesL && vm.UsesA && vm.UsesB);
        Assert.True(vm.CanApply);
        Assert.Null(vm.Error);
    }

    [SampleFact]
    public void Opens_DomeLoad_OnTheSemiSphericalCard()
    {
        using var fx = new Fx(UnitSet.Metric);
        fx.Doc.SetNumber("projectile", "gTailType", 1);
        fx.Doc.SetNumber("projectile", "gTailDiaB", 0, "mm");
        Assert.Equal(TailCard.HollowbaseRound, fx.Vm().Card);
    }

    [SampleFact]
    public void Flatbase_HidesAllBoxes_ApplyZeroesTheTail()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.CardIndex = 0;
        Assert.Equal("Flatbase", vm.CardName);
        Assert.False(vm.UsesL || vm.UsesA || vm.UsesB);
        Assert.True(vm.Apply());
        Assert.Equal((0.0, 0.0, 0.0, 0.0), (fx.Get("gTailType"), fx.Get("gtailh"), fx.Get("gTailDiaA"), fx.Get("gTailDiaB")));
    }

    [SampleFact]
    public void SemiSpherical_HidesB_ApplySavesTypeOneWithBZero()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.CardIndex = 2;
        Assert.True(vm.UsesL && vm.UsesA);
        Assert.False(vm.UsesB);
        Assert.True(vm.Apply());
        Assert.Equal(1.0, fx.Get("gTailType"));
        Assert.Equal(6.2, fx.Get("gtailh"), 6);
        Assert.Equal(7.2, fx.Get("gTailDiaA"), 6);
        Assert.Equal(0.0, fx.Get("gTailDiaB"));
    }

    [SampleFact]
    public void Hollowbase_TypedValues_AreSaved()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.CardIndex = 1;
        vm.LText = "3"; vm.AText = "5"; vm.BText = "4";
        Assert.True(vm.Apply());
        Assert.Equal(1.0, fx.Get("gTailType"));
        Assert.Equal(3.0, fx.Get("gtailh"), 6);
        Assert.Equal(5.0, fx.Get("gTailDiaA"), 6);
        Assert.Equal(4.0, fx.Get("gTailDiaB"), 6);
    }

    [SampleTheory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    public void ShownBox_NotAPositiveNumber_IsInvalid_ApplyRefused(string bad)
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.LText = bad;
        Assert.False(vm.LValid);
        Assert.True(vm.AValid && vm.BValid);
        Assert.False(vm.CanApply);
        Assert.False(vm.Apply());
        Assert.Equal(6.2, fx.Get("gtailh"), 6);   // nothing written
    }

    [SampleTheory]
    [InlineData("7.2")]
    [InlineData("8")]
    public void BNotBelowA_MakesBothInvalid(string b)
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.BText = b;
        Assert.False(vm.AValid);
        Assert.False(vm.BValid);
        Assert.True(vm.LValid);
        Assert.False(vm.CanApply);
    }

    [SampleFact]
    public void HiddenBoxes_DoNotBlockApply_AndAreNotWritten()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.CardIndex = 2;
        vm.BText = "abc";
        Assert.True(vm.BValid);
        Assert.True(vm.CanApply);
        Assert.True(vm.Apply());
        Assert.Equal(0.0, fx.Get("gTailDiaB"));

        var flat = fx.Vm();
        flat.CardIndex = 0;
        flat.LText = ""; flat.AText = "x"; flat.BText = "99";
        Assert.True(flat.CanApply);
        Assert.True(flat.Apply());
        Assert.Equal(0.0, fx.Get("gtailh"));
    }

    [SampleFact]
    public void TailUnit_FollowsTheServedField()
    {
        using var fx = new Fx(UnitSet.Metric.With("gtailh", UnitCatalog.Inch));
        var vm = fx.Vm();
        Assert.Equal("in", vm.Unit);
    }

    [SampleFact]
    public void Imperial_ShowsInches_ApplyConverts()
    {
        using var fx = new Fx(UnitSet.Imperial);
        var vm = fx.Vm();
        Assert.Equal("in", vm.Unit);
        Assert.Equal(("0.2441", "0.2835", "0.2283"), (vm.LText, vm.AText, vm.BText));   // 6.2, 7.2, 5.8 mm; GRT shows 4 places
        vm.LText = "0.25";
        Assert.True(vm.Apply());
        Assert.Equal(6.35, fx.Get("gtailh"), 6);
    }

    [SampleFact]
    public void SwitchingCards_KeepsTheBoxTexts()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.CardIndex = 0;
        vm.CardIndex = 1;
        Assert.Equal(("6.2", "7.2", "5.8"), (vm.LText, vm.AText, vm.BText));
    }

    [SampleFact]
    public void CardIndex_OutOfRange_IsClamped()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.CardIndex = -1;
        Assert.Equal(TailCard.Boattail, vm.Card);   // keeps the last valid card
        Assert.Equal(3, vm.CardIndex);
    }

    [SampleFact]
    public void CardChange_RaisesTheDependentProperties()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        vm.CardIndex = 2;
        foreach (var p in new[] { "Card", "CardName", "UsesB", "BValid", "CanApply" }) Assert.Contains(p, raised);
        raised.Clear();
        vm.AText = "1";
        foreach (var p in new[] { "AValid", "BValid", "CanApply" }) Assert.Contains(p, raised);
    }

    [SampleFact]
    public void Apply_IsOneUndoStep()
    {
        using var fx = new Fx(UnitSet.Metric);
        var vm = fx.Vm();
        vm.CardIndex = 0;   // Flatbase: zeroes the tail
        Assert.True(vm.Apply());
        fx.Doc.Undo();
        Assert.False(fx.Doc.CanUndo);
        Assert.Equal((2, 6.2, 7.2, 5.8), (fx.Get("gTailType"), fx.Get("gtailh"), fx.Get("gTailDiaA"), fx.Get("gTailDiaB")));
    }
}
