// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class InitialPressureViewModelTests
{
    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly FieldViewModel Ps, Gp;
        public readonly InitialPressureViewModel Vm;

        public Fx(UnitSet units)
        {
            Doc = Ws.Open(Samples.Load(Samples.Ladder));   // 006: ps = gpressure = 250.0039 bar, ciptype "1 rimless"
            Ws.SetUnits(units);
            Ps = Field("caliber", "ps");
            Gp = Field("projectile", "gpressure");
            Vm = new InitialPressureViewModel(Ps, Gp, Doc);
        }

        FieldViewModel Field(string section, string name) => new(Doc,
            FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == section && f.Name == name), () => Ws.Units);

        public void Dispose() => Ws.Dispose();
    }

    [SampleFact]
    public void Opens_WithBaseValue_NothingPicked_ApplyDisabled()
    {
        using var fx = new Fx(UnitSet.Metric);
        Assert.Equal("250", fx.Vm.BaseValueText);
        Assert.Equal("bar", fx.Vm.Unit);
        Assert.Equal(-1, fx.Vm.CaliberIndex);
        Assert.False(fx.Vm.HasCaliber);
        Assert.Empty(fx.Vm.Projectiles);
        Assert.Equal("", fx.Vm.ResultText);
        Assert.False(fx.Vm.CanApply);
        Assert.Equal(["Pistol/Revolver", "Rifle", "Shotgun"], fx.Vm.Calibers);
        Assert.Equal(["Standard", "Magnum"], fx.Vm.Primers);
    }

    /// <summary>Gordon's Reloading Tool's base value is the bullet's gpressure, which it keeps equal to ps: a file's
    /// other gpressure (validation load 002 has 172 bar beside ps 250) is not it.</summary>
    [SampleFact]
    public void BaseValue_IsThePs_NotAnotherBulletPressure()
    {
        using var fx = new Fx(UnitSet.Metric);
        fx.Doc.SetNumber("projectile", "gpressure", 172, "bar");
        Assert.Equal("250", new InitialPressureViewModel(fx.Ps, fx.Gp, fx.Doc).BaseValueText);
        fx.Doc.SetNumber("caliber", "ps", 0, "bar");   // none: GRT's default for ciptype 1
        Assert.Equal("250", new InitialPressureViewModel(fx.Ps, fx.Gp, fx.Doc).BaseValueText);
    }

    [SampleFact]
    public void BaseValue_InPsi()
    {
        using var fx = new Fx(UnitSet.Imperial);
        Assert.Equal("3626", fx.Vm.BaseValueText);   // 250.0039 bar
        Assert.Equal("psi", fx.Vm.Unit);
    }

    [SampleFact]
    public void RifleJacketedMagnum_Metric_FillsBoxesAndResult()
    {
        using var fx = new Fx(UnitSet.Metric);
        fx.Vm.CaliberIndex = 1;   // Rifle
        Assert.True(fx.Vm.HasCaliber);
        Assert.Equal(6, fx.Vm.Projectiles.Count);
        Assert.Equal("Jacketed bullet", fx.Vm.Projectiles[0]);
        fx.Vm.ProjectileIndex = 0;
        fx.Vm.PrimerIndex = 1;    // Magnum
        Assert.Equal("250", fx.Vm.ProjectileText);
        Assert.Equal("110", fx.Vm.PrimerText);
        Assert.Equal("360", fx.Vm.ResultText);
        Assert.True(fx.Vm.CanApply);
    }

    [SampleFact]
    public void RifleJacketedMagnum_Imperial_RoundsEachBox()
    {
        using var fx = new Fx(UnitSet.Imperial);
        fx.Vm.CaliberIndex = 1;
        fx.Vm.ProjectileIndex = 0;
        fx.Vm.PrimerIndex = 1;
        Assert.Equal("3626", fx.Vm.ProjectileText);   // 250 bar
        Assert.Equal("1595", fx.Vm.PrimerText);       // 110 bar
        Assert.Equal("5221", fx.Vm.ResultText);
    }

    [SampleFact]
    public void CaliberChange_WithMagnum_RefreshesPrimer_ClearsProjectile()
    {
        using var fx = new Fx(UnitSet.Metric);
        fx.Vm.CaliberIndex = 1;
        fx.Vm.ProjectileIndex = 0;
        fx.Vm.PrimerIndex = 1;
        fx.Vm.CaliberIndex = 0;   // Pistol
        Assert.Equal(-1, fx.Vm.ProjectileIndex);
        Assert.Equal("", fx.Vm.ProjectileText);
        Assert.Equal("50", fx.Vm.PrimerText);
        Assert.Equal("50", fx.Vm.ResultText);
        Assert.Equal(3, fx.Vm.Projectiles.Count);
    }

    [SampleFact]
    public void CaliberChange_ClearsProjectile_KeepsStandardPrimer()
    {
        using var fx = new Fx(UnitSet.Metric);
        fx.Vm.CaliberIndex = 1;
        fx.Vm.ProjectileIndex = 3;   // 450
        fx.Vm.PrimerIndex = 0;       // Standard
        Assert.Equal("450", fx.Vm.ResultText);
        fx.Vm.CaliberIndex = 2;      // Shotgun
        Assert.Equal("0", fx.Vm.PrimerText);
        Assert.Equal("0", fx.Vm.ResultText);
        Assert.False(fx.Vm.CanApply);
    }

    [SampleFact]
    public void TypedBoxes_Recalculate_EmptyIsZero_NonNumberClears()
    {
        using var fx = new Fx(UnitSet.Metric);
        fx.Vm.ProjectileText = "200";
        Assert.Equal("200", fx.Vm.ResultText);         // empty primer counts as 0
        fx.Vm.PrimerText = "20.6";
        Assert.Equal("221", fx.Vm.ResultText);         // round(220.6)
        fx.Vm.PrimerText = "abc";
        Assert.Equal("", fx.Vm.ResultText);
        Assert.False(fx.Vm.CanApply);
    }

    [SampleFact]
    public void TypedResult_IsWhatApplyWrites()
    {
        using var fx = new Fx(UnitSet.Metric);
        fx.Vm.ResultText = "abc";
        Assert.False(fx.Vm.CanApply);
        Assert.False(fx.Vm.Apply());
        fx.Vm.ResultText = "300";
        Assert.True(fx.Vm.CanApply);
        Assert.True(fx.Vm.Apply());
        Assert.Equal(300, fx.Ps.BaseValue!.Value, 9);
        Assert.Equal(300, fx.Gp.BaseValue!.Value, 9);
    }

    [SampleFact]
    public void Apply_Metric_WritesPsAndGpressure()
    {
        using var fx = new Fx(UnitSet.Metric);
        fx.Vm.CaliberIndex = 1;
        fx.Vm.ProjectileIndex = 0;
        fx.Vm.PrimerIndex = 1;
        Assert.True(fx.Vm.Apply());
        Assert.Equal(360, fx.Ps.BaseValue!.Value, 9);
        Assert.Equal(360, fx.Gp.BaseValue!.Value, 9);
        Assert.Equal(360, fx.Doc.GetNumber("caliber", "ps"), 6);
        Assert.Equal(360, fx.Doc.GetNumber("projectile", "gpressure"), 6);
    }

    [SampleFact]
    public void Apply_Imperial_StoresTheShownPsi()
    {
        using var fx = new Fx(UnitSet.Imperial);
        fx.Vm.CaliberIndex = 1;
        fx.Vm.ProjectileIndex = 0;
        fx.Vm.PrimerIndex = 1;
        Assert.True(fx.Vm.Apply());
        double bar = UnitSet.Imperial[Quantity.Pressure].ToBase(5221);
        Assert.Equal(bar, fx.Ps.BaseValue!.Value, 9);
        Assert.Equal(bar, fx.Gp.BaseValue!.Value, 9);
    }

    [SampleFact]
    public void ZeroOrEmptyResult_ApplyDoesNothing()
    {
        using var fx = new Fx(UnitSet.Metric);
        double before = fx.Ps.BaseValue!.Value;
        fx.Vm.ResultText = "0";
        Assert.False(fx.Vm.CanApply);
        Assert.False(fx.Vm.Apply());
        fx.Vm.ResultText = "";
        Assert.False(fx.Vm.Apply());
        Assert.Equal(before, fx.Ps.BaseValue!.Value);
    }

    /// <summary>One UI text per row of GRT's table. Review (03b A): the shown texts are reworded
    /// ("Jacketed bullet"), while the Core names stay GRT's, so only the rows are matched.</summary>
    [Fact]
    public void ProjectileStrings_MatchCoreTables()
    {
        foreach (var kind in Enum.GetValues<CaliberKind>())
        {
            var list = InitialPressureAssist.Projectiles(kind);
            for (int i = 0; i < list.Count; i++) Assert.False(string.IsNullOrWhiteSpace(Strings.Find($"Assist_Ps_{kind}{i}")));
            Assert.Null(Strings.Find($"Assist_Ps_{kind}{list.Count}"));
        }
    }

    [SampleFact]
    public void Apply_IsOneUndoStep()
    {
        using var fx = new Fx(UnitSet.Metric);
        fx.Vm.ResultText = "300";
        Assert.True(fx.Vm.Apply());
        fx.Doc.Undo();
        Assert.False(fx.Doc.CanUndo);
        Assert.Equal(250.0039, fx.Doc.GetNumber("caliber", "ps"), 4);
        Assert.Equal(250.0039, fx.Doc.GetNumber("projectile", "gpressure"), 4);
    }
}
