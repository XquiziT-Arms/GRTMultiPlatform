// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The projectile list filtered by Manufacturer, then ∅ Caliber, then
/// Bullet weight, each narrowing the next, in the user's units; the propellant list by Manufacturer. As the caliber list's
/// filter buttons.</summary>
public sealed class Issue282Tests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtapp-282-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly TempUserDb _user = new();

    public void Dispose()
    {
        _user.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    ReloadingDb Db() => ReloadingDb.Open(TestSupport.GrtTestDb.Create(_dir,
        "INSERT INTO projectile(id,mname,pname,lotid,caliber,gdia,gmass,mode) VALUES" +
        "(1,'Sierra','MatchKing','','.308',7.82,168,'')," +
        "(2,'Sierra','MatchKing','','.308',7.82,175,'')," +
        "(3,'Sierra','GameKing','','.264',6.71,140,'')," +
        "(4,'Hornady','ELD-M','','.308',7.82,178,'')," +
        "(5,'Hornady','ELD-M','','.264',6.71,140,'')," +
        "(6,'Berger','Hybrid','','.284',7.21,180,'');" +
        "INSERT INTO propellant(id,mname,pname,lotid,mode) VALUES(1,'Hodgdon','H4350','',''),(2,'Hodgdon','H4831SC','','')," +
        "(3,'Vihtavuori','N150','','');"));

    DbPickerViewModel Window(ReloadingDb db, string table, UnitSet units) =>
        DbPickerViewModel.Create(db, _user.Db, table, _dialogs, () => units, standalone: true);

    static void Only(DbPickerViewModel vm, int filter, params string[] names)
    {
        vm.ColumnFilters[filter].All = false;
        foreach (var n in names) vm.ColumnFilters[filter].Choices.Single(c => c.Name == n).IsOn = true;
    }

    static IEnumerable<long> Ids(DbPickerViewModel vm) => vm.Results.Select(r => r.Id).Order();
    static IEnumerable<string> Names(DbPickerViewModel vm, int filter) => vm.ColumnFilters[filter].Choices.Select(c => c.Text);

    [Fact]
    public void Projectiles_FilterByMaker_ThenCaliber_ThenWeight_InImperial()
    {
        using var db = Db();
        var vm = Window(db, "projectile", UnitSet.Imperial);
        Assert.Equal(["Manufacturer: All", "∅ Caliber: All", "Bullet weight: All"], vm.ColumnFilters.Select(f => f.ButtonText));
        Assert.Equal(["Berger (1)", "Hornady (2)", "Sierra (3)"], Names(vm, 0));
        Assert.Equal(["0.264 in (2)", "0.284 in (1)", "0.308 in (3)"], Names(vm, 1));   // by size
        Assert.Equal(["140 gr (2)", "168 gr (1)", "175 gr (1)", "178 gr (1)", "180 gr (1)"], Names(vm, 2));

        Only(vm, 0, "Sierra");
        Assert.Equal([1L, 2L, 3L], Ids(vm));
        Assert.Equal(["0.264 in (1)", "0.308 in (2)"], Names(vm, 1));   // only Sierra's calibers
        Assert.Equal(["140 gr (1)", "168 gr (1)", "175 gr (1)"], Names(vm, 2));

        Only(vm, 1, "0.308 in");
        Assert.Equal([1L, 2L], Ids(vm));
        Assert.Equal(["168 gr (1)", "175 gr (1)"], Names(vm, 2));   // only Sierra's .308 weights
        Only(vm, 2, "175 gr");
        Assert.Equal([2L], Ids(vm));
        Assert.Equal("1 listed", vm.ListedText);

        // all makers again: Berger's .284 was never unticked, so it is in, and so are the weights that come in with
        // Hornady and Berger (as the caliber list's filters: only what was unticked stays out); 168 gr stays out
        vm.ColumnFilters[0].All = true;
        Assert.Equal(["0.264 in (2)", "0.284 in (1)", "0.308 in (3)"], Names(vm, 1));
        Assert.Equal(["168 gr (1)", "175 gr (1)", "178 gr (1)", "180 gr (1)"], Names(vm, 2));
        Assert.Equal([2L, 4L, 6L], Ids(vm));
        foreach (var f in vm.ColumnFilters) f.All = true;
        Assert.Equal(6, vm.Results.Count);
    }

    [Fact]
    public void Projectiles_CaliberAndWeight_InMetric()
    {
        using var db = Db();
        var vm = Window(db, "projectile", UnitSet.Metric);
        Assert.Equal(["6.71 mm (2)", "7.21 mm (1)", "7.82 mm (3)"], Names(vm, 1));
        Assert.Equal("9.07 g (2)", Names(vm, 2).First());   // 140 gr
        Only(vm, 2, "11.66 g");   // 180 gr
        Assert.Equal([6L], Ids(vm));
    }

    [Fact]
    public void Propellants_FilterByMaker()
    {
        using var db = Db();
        var vm = Window(db, "propellant", UnitSet.Imperial);
        Assert.Equal(["Hodgdon (2)", "Vihtavuori (1)"], Names(vm, 0));
        Only(vm, 0, "Vihtavuori");
        Assert.Equal([3L], Ids(vm));
        Assert.Equal("Manufacturer: Vihtavuori", vm.ColumnFilters[0].ButtonText);
    }

    [AvaloniaFact]
    public void TheWindow_ShowsTheFilterButtons_ForProjectilesAndPropellants()
    {
        using var db = Db();
        foreach (var (table, count) in new[] { ("projectile", 3), ("propellant", 1) })
        {
            var w = new DbWindow { DataContext = Window(db, table, UnitSet.Imperial) };
            w.Show();
            Dispatcher.UIThread.RunJobs();
            var bar = w.FindControl<WrapPanel>("FilterBar")!;
            Assert.True(bar.IsEffectivelyVisible);
            Assert.Equal(count, bar.GetVisualDescendants().OfType<Button>().Count(b => b is not CheckBox));   // not the Remember tick
            w.Close();
        }
    }
}
