// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Barrel ∅ (grooves) and Projectile ∅ more than 0.001" apart get a warning on both rows,
/// and both rows carry the measure outline (red, orange, green) and the ✓.</summary>
public sealed class GrooveDiameterWarningTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    public void Dispose() { _ws.Dispose(); _noDb.Dispose(); }

    static void Inline(Action a) => a();

    static FieldViewModel F(DocumentViewModel vm, string section, string name) =>
        vm.Groups.Single(g => g.Def.Section == section).Fields.Single(f => f.Def.Name == name);

    DocumentViewModel New(double groovesIn, double projectileIn, out LoadDocument doc)
    {
        doc = _ws.New();
        doc.SetNumber("caliber", "Dz", groovesIn * 25.4, "mm");
        doc.SetNumber("projectile", "Dbul", projectileIn * 25.4, "mm");
        return new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
    }

    [Fact]
    public void DiameterMismatch_WarnsOnBothRows_OnlyWhenMoreThanAThousandthApart()
    {
        var vm = New(0.308, 0.308, out var doc);
        var dz = F(vm, "caliber", "Dz");
        var dbul = F(vm, "projectile", "Dbul");
        Assert.Null(dz.LoadError);
        Assert.Null(dbul.LoadError);

        doc.SetNumber("projectile", "Dbul", 0.309 * 25.4, "mm");   // exactly 0.001": within
        Assert.Null(dbul.LoadError);

        doc.SetNumber("projectile", "Dbul", 0.311 * 25.4, "mm");   // 0.003": a .311 bullet in a .308 barrel
        Assert.Equal(Strings.Get("Field_DiameterMismatch"), dbul.LoadError);
        Assert.Equal(Strings.Get("Field_DiameterMismatch"), dz.LoadError);
        Assert.True(dbul.IsFlagged);
        Assert.False(dbul.IsInvalid);   // a warning: the value still writes
        Assert.Equal(Strings.Get("Field_DiameterMismatch"), dbul.Tip);

        doc.SetNumber("caliber", "Dz", 0.3105 * 25.4, "mm");   // the barrel fixed instead
        Assert.Null(dz.LoadError);
        Assert.Null(dbul.LoadError);
    }

    [Fact]
    public void DiameterMismatch_ShowsOnOpen_AndNotForAMissingValueOrAShotshell()
    {
        var vm = New(0.264, 0.243, out var doc);
        Assert.NotNull(F(vm, "projectile", "Dbul").LoadError);
        doc.Set("caliber", "shotshell", "true", "", "boolean");
        Assert.Null(F(vm, "projectile", "Dbul").LoadError);
        doc.Set("caliber", "shotshell", "false", "", "boolean");
        Assert.NotNull(F(vm, "projectile", "Dbul").LoadError);
        doc.SetNumber("caliber", "Dz", 0, "mm");
        Assert.Null(F(vm, "projectile", "Dbul").LoadError);
    }

    [Fact]
    public void BothDiameters_AreMeasured_WithTheTick()
    {
        var vm = New(0.308, 0.308, out _);
        foreach (var f in new[] { F(vm, "caliber", "Dz"), F(vm, "projectile", "Dbul") })
        {
            Assert.True(f.CanMeasure);
            Assert.True(f.IsMeasureUnverified);
            f.ConfirmMeasureCommand.Execute(null);
            Assert.True(f.IsMeasureVerified);
        }
    }

    [Fact]
    public void DiametersDiffer_UsesAThousandthOfAnInch()
    {
        Assert.False(DocumentViewModel.DiametersDiffer(7.8232e-3, 7.8486e-3));   // .308 / .309
        Assert.True(DocumentViewModel.DiametersDiffer(7.8232e-3, 7.8740e-3));    // .308 / .310
        Assert.False(DocumentViewModel.DiametersDiffer(null, 7.8740e-3));
        Assert.False(DocumentViewModel.DiametersDiffer(7.8232e-3, 0));
    }
}
