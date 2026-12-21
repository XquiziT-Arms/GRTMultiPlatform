// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The caliber list filtered by Org., Type and Origin, one datasheet link for all listed, and
/// "(SAAMI)" off the names.</summary>
public sealed class CaliberFilterTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtapp-calfilter-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly FakeDialogs _dialogs = new();
    readonly TempUserDb _user = new();

    public void Dispose()
    {
        _ws.Dispose();
        _user.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    const string Link = "https://example.org/rifle.pdf";
    string Plain => ReloadingDb.PlainFolder(_user.Dir);

    ReloadingDb PlainDb()
    {
        using (var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(_dir,
            "INSERT INTO caliber(id,cipname,standard,ciptype,ciporigin,cippdf,mode) VALUES" +
            "(1,'.308 Win','CIP','2 Rifle','US','https://example.org/cip.pdf','')," +
            "(2,'.308 Win (SAAMI)','SAAMI','2 Rifle','US','https://example.org/old.pdf','')," +
            "(3,'9 mm Luger (SAAMI)','SAAMI','4 Pistol','DE','','')," +
            "(4,'6 mm Wild','WildCat','2 Rifle','','','')," +
            "(5,'7 mm Wild','WildCat','2 Rifle','','','')," +
            "(6,'8 mm Wild','Wildcat','2 Rifle','','','');")))
            db.SavePlainFiles(Plain);
        return ReloadingDb.Open(Plain);
    }

    DbPickerViewModel Window(ReloadingDb db, bool editing = true, string table = "caliber") =>
        DbPickerViewModel.Create(db, _user.Db, table, _dialogs, () => UnitSet.Metric, standalone: true, edit: new DbEditMode { On = editing });

    static FilterChoice Choice(DbPickerViewModel vm, int filter, string name) => vm.ColumnFilters[filter].Choices.Single(c => c.Name == name);
    static void Only(DbPickerViewModel vm, int filter, params string[] names)
    {
        vm.ColumnFilters[filter].All = false;
        foreach (var n in names) Choice(vm, filter, n).IsOn = true;
    }
    static IEnumerable<long> Ids(DbPickerViewModel vm) => vm.Results.Where(r => r.User == null).Select(r => r.Id).Order();

    [Fact]
    public void Filters_ShowAllFirst_ThenOneOrSeveralGroups_TogetherWithTheSearch()
    {
        using var db = PlainDb();
        var vm = Window(db, editing: false);
        Assert.Equal(["CIP (1)", "SAAMI (2)", "WildCat (3)"], vm.ColumnFilters[0].Choices.Select(c => c.Text));   // Wildcat is WildCat
        Assert.Equal(["DE", "US", "(blank)"], vm.ColumnFilters[2].Choices.Select(c => c.Name));
        Assert.Equal((true, false, "Org.: All"), (vm.ColumnFilters[0].All, vm.ColumnFilters[0].IsActive, vm.ColumnFilters[0].ButtonText));
        Assert.Equal("6 listed", vm.ListedText);

        Only(vm, 0, "SAAMI");
        Assert.Equal([2L, 3L], Ids(vm));
        Assert.Equal(("2 listed", "Org.: SAAMI", (bool?)null), (vm.ListedText, vm.ColumnFilters[0].ButtonText, vm.ColumnFilters[0].All));
        Assert.Equal("6 Calibers", vm.CountText);   // Gordon's count stays the table's

        Choice(vm, 0, "CIP").IsOn = true;
        Assert.Equal([1L, 2L, 3L], Ids(vm));
        Assert.Equal("Org.: 2 / 3", vm.ColumnFilters[0].ButtonText);
        Only(vm, 1, "Rifle");
        Assert.Equal([1L, 2L], Ids(vm));
        vm.SearchText = "saami";
        Assert.Equal([2L], Ids(vm));
        vm.Tab = 1;   // and kept on the other tab
        vm.Tab = 0;
        Assert.Equal([2L], Ids(vm));

        vm.SearchText = "";
        foreach (var f in vm.ColumnFilters) f.All = true;
        Assert.Equal(6, vm.Results.Count);
        Assert.Single(Window(db, table: "propellant").ColumnFilters);   // The maker
    }

    [Fact]
    public async Task SetLink_AllListed_GordonsAndTheUsers_OneUndo()
    {
        using var db = PlainDb();
        _user.Db.Add("caliber", DbEntry.Blank("caliber").With("cipname", "Mine").With("standard", "SAAMI"));
        _user.Db.Add("caliber", DbEntry.Blank("caliber").With("cipname", "Other").With("standard", "CIP"));
        var vm = Window(db);
        Only(vm, 0, "SAAMI");
        _dialogs.TextAnswers.Enqueue(" " + Link + " ");
        _dialogs.Confirms.Enqueue(true);
        await vm.SetLinkCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.Errors);
        var asked = Assert.Single(_dialogs.Asked);
        Assert.Contains("on 3 calibers", asked);
        Assert.Contains("1 of them have another link", asked);
        Assert.Equal([Link, Link, Link], vm.Results.Select(r => r.Info!.Pdf));   // still filtered, and read again
        Assert.Equal("https://example.org/cip.pdf", db.Search("caliber", "").Single(i => i.Id == 1).Info!.Pdf);
        Assert.Equal([Link, ""], _user.Db.Entries("caliber").Select(e => e.Get("cippdf")));

        _dialogs.Confirms.Enqueue(true);
        await vm.UndoGordonsCommand.ExecuteAsync(null);
        Assert.Contains("(3)", _dialogs.Asked[^1]);
        Assert.Equal(["", "", "https://example.org/old.pdf"], vm.Results.Select(r => r.Info!.Pdf).Order());
        Assert.Equal(["", ""], _user.Db.Entries("caliber").Select(e => e.Get("cippdf")));
    }

    [Theory]
    [InlineData("www.saami.org/rifle.pdf")]   // would be kept as a file name
    [InlineData("ftp://example.org/a.pdf")]
    [InlineData("")]
    public async Task SetLink_NoDatasheetLink_SaysSo_AndChangesNothing(string text)
    {
        using var db = PlainDb();
        var vm = Window(db);
        _dialogs.TextAnswers.Enqueue(text);
        await vm.SetLinkCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Get("Db_SetLinkBad"), Assert.Single(_dialogs.Errors));
        Assert.Empty(_dialogs.Asked);
        await vm.SetLinkCommand.ExecuteAsync(null);   // cancelled
        _dialogs.TextAnswers.Enqueue(Link);
        await vm.SetLinkCommand.ExecuteAsync(null);   // and answered No
        Assert.Single(_dialogs.Asked);
        Assert.False(GordonsSide.WasEdited(Plain));
    }

    [Fact]
    public async Task SetLink_WithoutTheMode_OnlyTheUsersOwn()
    {
        using var db = PlainDb();
        Assert.False(Window(db, editing: false).SetLinkCommand.CanExecute(null));
        _user.Db.Add("caliber", DbEntry.Blank("caliber").With("cipname", "Mine").With("standard", "SAAMI"));
        var vm = Window(db, editing: false);
        _dialogs.TextAnswers.Enqueue(Link);
        _dialogs.Confirms.Enqueue(true);
        await vm.SetLinkCommand.ExecuteAsync(null);
        Assert.Contains("on 1 calibers", Assert.Single(_dialogs.Asked));
        Assert.Equal(Link, Assert.Single(_user.Db.Entries("caliber")).Get("cippdf"));
        Assert.False(GordonsSide.WasEdited(Plain));
        Only(vm, 0, "CIP");
        Assert.False(vm.SetLinkCommand.CanExecute(null));
    }

    [Fact]
    public async Task RemoveSuffix_OffTheSaamiNames_ATakenNameStays()
    {
        using var db = PlainDb();
        _user.Db.Add("caliber", DbEntry.Blank("caliber").With("cipname", "9 mm Luger").With("standard", "SAAMI"));
        var vm = Window(db);
        _dialogs.Confirms.Enqueue(true);
        await vm.RemoveSuffixCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.Errors);
        Assert.Contains("1 names stay as they are", Assert.Single(_dialogs.Asked));
        Assert.Equal([".308 Win", ".308 Win", "9 mm Luger (SAAMI)"], db.Search("caliber", "").Where(i => i.Id <= 3).OrderBy(i => i.Id).Select(i => i.Name));

        await vm.RemoveSuffixCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Get("Db_NothingToChange"), Assert.Single(_dialogs.Infos));
    }

    /// <summary>The promise to a tester: the CIP and the SAAMI cartridge have one name now, and a load opens the list on
    /// its own, also one saved while the name still had "(SAAMI)".</summary>
    [Theory]
    [InlineData(".308 Win", "CIP", 1)]
    [InlineData(".308 Win", "SAAMI", 2)]
    [InlineData(".308 Win (SAAMI)", "SAAMI", 2)]
    public async Task ALoad_OpensTheListOnItsOwnOrg(string name, string org, long id)
    {
        using var db = PlainDb();
        new GordonsSide(Plain).Change("caliber", [2], e => e.With("cipname", ".308 Win"));
        Assert.True(db.ReloadFolder());
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", db.Entry("caliber", id).Get, doc);
        doc.Set("caliber", "CaliberName", name);
        Assert.Equal((name, org), (DbEntry.EntryFromLoad("caliber", doc).Get("cipname"), doc.GetVar("caliberfile", "standard")));
        using var vm = new DocumentViewModel(_ws, doc, db, _user.Db, _dialogs, a => a());
        await vm.PickCommand.ExecuteAsync(vm.Groups.Single(g => g.Def.Section == "caliber"));
        Assert.Empty(_dialogs.Asked);   // no "No exact match"
        Assert.Equal(id, _dialogs.LastPicker!.Selected?.Id);
    }

    [AvaloniaFact]
    public void TheWindow_HasAFilterPerColumn_ForCalibers()
    {
        using var db = PlainDb();
        var vm = Window(db);
        var w = new DbWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var bar = w.FindControl<WrapPanel>("FilterBar")!;
        Assert.True(bar.IsEffectivelyVisible);
        var buttons = bar.GetVisualDescendants().OfType<Button>().Where(b => b is not CheckBox).ToList();   // not the Remember tick
        Assert.Equal(3, buttons.Count);
        buttons[0].Flyout!.ShowAt(buttons[0]);
        Dispatcher.UIThread.RunJobs();
        var ticks = ((Control)((Flyout)buttons[0].Flyout!).Content!).GetVisualDescendants().OfType<CheckBox>().ToList();
        Assert.Equal(4, ticks.Count);   // All and the three groups
        ticks[0].IsChecked = false;
        Assert.Empty(vm.Results);
        ticks[2].IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([2L, 3L], Ids(vm));
        Assert.Null(ticks[0].IsChecked);
        Assert.Equal("2 listed", w.FindControl<TextBlock>("Listed")!.Text);
        Assert.Contains("accent", buttons[0].Classes);
        w.Close();
    }
}
