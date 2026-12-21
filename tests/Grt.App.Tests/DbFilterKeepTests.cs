// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The database filters stay as the user set them for the run of GMP (a window closed and
/// opened again, the same database opened from another place); a new start is All, unless "Remember my settings" is ticked.</summary>
public sealed class DbFilterKeepTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtapp-dbfilterkeep-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly TempUserDb _user = new();
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose()
    {
        _ws.Dispose();
        _noDb.Dispose();
        _user.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    ReloadingDb Db() => ReloadingDb.Open(TestSupport.GrtTestDb.Create(_dir,
        "INSERT INTO projectile(id,mname,pname,lotid,caliber,gdia,gmass,mode) VALUES" +
        "(1,'Sierra','MatchKing','','.308',7.82,168,'')," +
        "(2,'Hornady','ELD-M','','.308',7.82,178,'')," +
        "(3,'Berger','Hybrid','','.284',7.21,180,'');" +
        "INSERT INTO propellant(id,mname,pname,lotid,mode) VALUES(1,'Hodgdon','H4350','',''),(2,'Hodgdon','H4831SC','','')," +
        "(3,'Vihtavuori','N150','','');" +
        "INSERT INTO caliber(id,cipname,standard,ciptype,ciporigin,mode) VALUES" +
        "(1,'.308 Win','CIP','2 Rifle','US',''),(2,'9 mm Luger','SAAMI','4 Pistol','DE','');"));

    // a database window from Extras, or a load's picker
    DbPickerViewModel Open(ReloadingDb db, string table, DbFilterPrefs? prefs, bool standalone = true) =>
        DbPickerViewModel.Create(db, _user.Db, table, _dialogs, () => UnitSet.Imperial, standalone: standalone, filterPrefs: prefs);

    static FilterChoice Choice(DbPickerViewModel vm, int filter, string name) =>
        vm.ColumnFilters[filter].Choices.Single(c => c.Name == name);

    static IEnumerable<long> Ids(DbPickerViewModel vm) => vm.Results.Where(r => r.User == null).Select(r => r.Id).Order();

    MainWindowViewModel NewApp() => new(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a());

    [Fact]
    public void ClosedAndOpenedAgain_KeepsTheFilters_AlsoFromAnotherPlace()
    {
        using var db = Db();
        var prefs = new DbFilterPrefs();
        var first = Open(db, "projectile", prefs);
        Choice(first, 0, "Sierra").IsOn = false;
        Choice(first, 2, "180 gr").IsOn = false;
        Assert.Equal([2L], Ids(first));
        first.Detach();

        var again = Open(db, "projectile", prefs);
        Assert.Equal([2L], Ids(again));
        Assert.False(Choice(again, 0, "Sierra").IsOn);
        Assert.Equal("Manufacturer: 2 / 3", again.ColumnFilters[0].ButtonText);
        Assert.True(again.ColumnFilters[0].IsActive);
        again.Detach();

        var picker = Open(db, "projectile", prefs, standalone: false);   // the load's picker: the same table, the same filters
        Assert.Equal([2L], Ids(picker));

        // per table: the propellant list's Manufacturer is a filter of its own
        var powders = Open(db, "propellant", prefs);
        Assert.True(powders.ColumnFilters[0].All);
        Assert.Equal([1L, 2L, 3L], Ids(powders));
    }

    [Fact]
    public void WithoutKeptFilters_EveryOpeningStartsAtAll()   // a picker made without the app's filters, as before
    {
        using var db = Db();
        var first = Open(db, "caliber", null);
        Choice(first, 0, "CIP").IsOn = false;
        Assert.Equal([2L], Ids(first));
        var again = Open(db, "caliber", null);
        Assert.True(again.ColumnFilters.All(f => f.All == true));
        Assert.False(again.HasRememberFilters);
    }

    [Fact]
    public void ANewStart_IsAll_AndRememberIsOffAtFirst()
    {
        using var db = Db();
        using var app = NewApp();
        app.LoadDrawingFlags(LastOpen.None);
        Assert.False(app.DbFilters.Remember);
        Choice(Open(db, "caliber", app.DbFilters), 0, "CIP").IsOn = false;
        Assert.Null(app.LastOpen().DbFilters);
        Assert.Null(app.LastOpen().DbFiltersRemember);

        using var next = NewApp();   // the next start
        next.LoadDrawingFlags(app.LastOpen());
        var vm = Open(db, "caliber", next.DbFilters);
        Assert.True(vm.ColumnFilters.All(f => f.All == true));
        Assert.Equal([1L, 2L], Ids(vm));
    }

    [Fact]
    public void RememberTicked_BringsTheFiltersBack_AtTheNextStart()
    {
        using var db = Db();
        using var app = NewApp();
        var vm = Open(db, "propellant", app.DbFilters);
        vm.FilterPrefs!.Remember = true;
        Choice(vm, 0, "Vihtavuori").IsOn = false;
        var file = Path.Combine(_dir, "session.json");
        LastOpen.Write(file, app.LastOpen());
        var saved = LastOpen.Read(file);
        Assert.True(saved.DbFiltersRemember);
        Assert.Equal(["VIHTAVUORI"], saved.DbFilters!["propellant.Db_Col_Maker"]);

        using var next = NewApp();
        next.LoadDrawingFlags(saved);
        Assert.True(next.DbFilters.Remember);
        var back = Open(db, "propellant", next.DbFilters);
        Assert.Equal([1L, 2L], Ids(back));
        Assert.False(Choice(back, 0, "Vihtavuori").IsOn);
    }

    [Fact]
    public void RememberUnticked_NextStartIsAll_ThisRunKeepsItsFilters()
    {
        using var db = Db();
        using var app = NewApp();
        app.LoadDrawingFlags(new LastOpen([], 0, DbFiltersRemember: true,
            DbFilters: new Dictionary<string, IReadOnlyList<string>> { ["caliber.Picker_Col_Org"] = ["SAAMI"] }));
        var vm = Open(db, "caliber", app.DbFilters);
        Assert.Equal([1L], Ids(vm));

        vm.FilterPrefs!.Remember = false;
        Assert.Null(app.LastOpen().DbFilters);
        Assert.Null(app.LastOpen().DbFiltersRemember);
        Assert.Equal([1L], Ids(Open(db, "caliber", app.DbFilters)));   // still kept for this run

        using var next = NewApp();
        next.LoadDrawingFlags(app.LastOpen());
        Assert.Equal([1L, 2L], Ids(Open(db, "caliber", next.DbFilters)));
    }

    [Fact]
    public void TheSessionIsToldAtOnce_WhenRememberOrAKeptFilterChanges()
    {
        using var db = Db();
        var prefs = new DbFilterPrefs();
        var told = 0;
        prefs.Changed += () => told++;
        var vm = Open(db, "caliber", prefs);
        Choice(vm, 0, "CIP").IsOn = false;
        Assert.Equal(0, told);   // not remembered: nothing for the session
        prefs.Remember = true;
        Choice(vm, 0, "CIP").IsOn = true;
        Assert.Equal(2, told);
    }

    [Fact]
    public void NewEntries_ComeInTicked()
    {
        using var db = Db();
        var prefs = new DbFilterPrefs();
        var vm = Open(db, "propellant", prefs);
        Choice(vm, 0, "Vihtavuori").IsOn = false;
        vm.Detach();
        _user.Db.Add("propellant", UserEntry.FromValues([("mname", "Alliant"), ("pname", "Mine")]));

        var again = Open(db, "propellant", prefs);
        Assert.True(Choice(again, 0, "Alliant").IsOn);
        Assert.False(Choice(again, 0, "Vihtavuori").IsOn);
        Assert.Contains(again.Results, r => r.User != null && r.Name == "Mine");
        Assert.Equal([1L, 2L], Ids(again));
    }

    [Fact]
    public void All_ClearsTheKeptFilter()
    {
        using var db = Db();
        var prefs = new DbFilterPrefs { Remember = true };
        var vm = Open(db, "caliber", prefs);
        vm.ColumnFilters[1].All = false;
        vm.ColumnFilters[1].Choices[0].IsOn = true;
        Assert.NotNull(prefs.Saved(true));
        vm.ColumnFilters[1].All = true;
        Assert.Null(prefs.Saved(true));
        Assert.Empty(prefs.Get("caliber.Picker_Col_Type"));
        Assert.True(Open(db, "caliber", prefs).ColumnFilters.All(f => f.All == true));
    }

    [Fact]
    public void Saved_OnlyWhenKept_ForGmpsOwnRestartToo()
    {
        var prefs = new DbFilterPrefs();
        prefs.Set("projectile.Db_Col_Maker", ["SIERRA"]);
        Assert.Null(prefs.Saved(prefs.Remember));
        Assert.Equal(["SIERRA"], prefs.Saved(true)!["projectile.Db_Col_Maker"]);   // a restart keeps them
        prefs.Load(null, prefs.Saved(true));
        Assert.Equal(["SIERRA"], prefs.Get("projectile.Db_Col_Maker"));
        Assert.False(prefs.Remember);
    }

    [Fact]
    public void BurnRateChart_KeepsItsMakerFilterForTheRun()
    {
        var prefs = new DbFilterPrefs();
        BurnRateChartViewModel Chart() => new(BurnRateChartViewModelTests.Props.Select(p => new PowderRow(p, false, _ => "")).ToList(),
            new BurnRatePrefs(), _dialogs, filters: prefs);
        Chart().MakerFilter.Choices.Single(c => c.Name == "Alliant").IsOn = false;
        var again = Chart();
        Assert.False(again.MakerFilter.Choices.Single(c => c.Name == "Alliant").IsOn);
        Assert.Equal(2, again.Listed.Count);
        Assert.Empty(prefs.Get("propellant.Db_Col_Maker"));   // not the propellant database's filter
    }

    [Fact]
    public void Siblings_ShareTheFilters()   // a second main window opens the same kept filters
    {
        using var app = NewApp();
        using var other = app.Sibling();
        Assert.Same(app.DbFilters, other.DbFilters);
    }

    [AvaloniaFact]
    public void TheWindow_HasTheRememberTick_NextToTheFilters()
    {
        using var db = Db();
        var prefs = new DbFilterPrefs();
        foreach (var table in new[] { "caliber", "projectile", "propellant" })
        {
            var w = new DbWindow { DataContext = Open(db, table, prefs) };
            w.Show();
            Dispatcher.UIThread.RunJobs();
            var tick = w.FindControl<CheckBox>("RememberFilters")!;
            Assert.True(tick.IsEffectivelyVisible);
            Assert.Equal("Remember my settings", tick.Content);
            Assert.False(tick.IsChecked);
            tick.IsChecked = true;
            Assert.True(prefs.Remember);
            tick.IsChecked = false;
            w.Close();
        }
        var none = new DbWindow { DataContext = Open(db, "caliber", null) };
        none.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.False(none.FindControl<CheckBox>("RememberFilters")!.IsVisible);
        none.Close();
    }
}
