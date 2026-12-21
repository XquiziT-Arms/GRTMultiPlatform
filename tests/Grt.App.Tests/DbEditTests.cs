// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Edit database… behind a password; with it on, the database
/// windows move or copy user entries to Gordon's side and edit or delete Gordon's entries in the plain files.</summary>
public sealed class DbEditTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtapp-dbedit-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly FakeDialogs _dialogs = new();
    readonly TempUserDb _user = new();

    public void Dispose()
    {
        _ws.Dispose();
        _user.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    string Plain => ReloadingDb.PlainFolder(_user.Dir);

    /// <summary>The test's own password check (the real hash is never tested against its password).</summary>
    static DbEditMode Mode(bool on = false) => new() { Check = p => p == "test pass", On = on };

    string TestDb() => TestSupport.GrtTestDb.Create(_dir,
        "INSERT INTO caliber(id,cipname,mode) VALUES(1,'.308 Win','');" +
        "INSERT INTO projectile(id,mname,pname,mode) VALUES(3,'Sierra','MatchKing','');" +
        "INSERT INTO propellant(id,mname,pname,mode,Ba) VALUES(4,'Hodgdon','H4831','',0.43),(8,'Hodgdon','H4350','',0.5);");

    /// <summary>Gordon's side as Edit database's copy writes it, opened from the user folder.</summary>
    ReloadingDb PlainDb(string? from = null)
    {
        using (var db = ReloadingDb.Open(from ?? TestDb())) db.SavePlainFiles(Plain);
        return ReloadingDb.Open(Plain);
    }

    MainWindowViewModel Vm(ReloadingDb db, DbEditMode? mode = null) =>
        new(_ws, db, _user.Db, _dialogs, a => a()) { DbEdit = mode ?? Mode(), Datasheets = new(_dialogs, Path.Combine(_dir, "sheets")) };

    DbPickerViewModel Window(ReloadingDb db, DbEditMode mode, string table = "propellant") =>
        DbPickerViewModel.Create(db, _user.Db, table, _dialogs, () => UnitSet.Metric, standalone: true, edit: mode);

    static void Select(DbPickerViewModel vm, string name)
    {
        vm.SearchText = name;
        vm.SelectedRow = vm.Rows.First(r => r.Item?.Name == name);
    }

    [AvaloniaFact]
    public async Task Password_WrongSaysSo_RightTurnsTheModeOn_AndIsAskedEveryTime()
    {
        using var db = PlainDb();
        using var vm = Vm(db);

        _dialogs.PasswordAnswers.Enqueue("nope");
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.False(vm.DbEdit.On);
        Assert.Equal(Strings.Get("DbEdit_Wrong"), Assert.Single(_dialogs.Errors));

        _dialogs.PasswordAnswers.Enqueue("test pass");
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.True(vm.DbEdit.On);
        Assert.Null(vm.LastOpen().DbEditOn);   // not kept by a plain quit

        await vm.ToggleDbEditCommand.ExecuteAsync(null);   // the ticked toggle turns it off, and says so
        Assert.False(vm.DbEdit.On);
        Assert.Equal(Strings.Get("DbEdit_Off"), Assert.Single(_dialogs.Infos));
        Assert.Equal(2, _dialogs.PasswordAsked);

        await vm.ToggleDbEditCommand.ExecuteAsync(null);   // on again: asked again (cancelled: stays off)
        Assert.False(vm.DbEdit.On);
        Assert.Equal(3, _dialogs.PasswordAsked);
        _dialogs.PasswordAnswers.Enqueue("test pass");
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.True(vm.DbEdit.On);
        Assert.Equal(4, _dialogs.PasswordAsked);
        Assert.Single(_dialogs.Errors);

        using var next = Vm(db, new DbEditMode { Check = _ => false });
        next.LoadDrawingFlags(vm.LastOpen());   // the next start: off, it asks again
        Assert.False(next.DbEdit.On);
    }

    [AvaloniaFact]
    public void TheMainWindow_ShowsARedBar_WhileTheModeIsOn()
    {
        using var db = PlainDb();
        var mode = Mode();
        using var vm = Vm(db, mode);
        var w = new MainWindow(vm, host: null);
        var bar = w.FindControl<Border>("DbEditBanner")!;
        Assert.False(bar.IsVisible);
        mode.On = true;
        Assert.True(bar.IsVisible);
        mode.On = false;
        Assert.False(bar.IsVisible);
    }

    [AvaloniaFact]
    public async Task OnAnEncryptedDb_TheModeMakesThePlainFiles_ThenRestartsWithItOn()
    {
        var group = new MainWindows();
        var closed = 0;
        group.Close = _ => { closed++; return true; };
        using var db = ReloadingDb.Open(TestDb());
        using var vm = new MainWindowViewModel(_ws, db, _user.Db, _dialogs, a => a(), group: group)
            { DbEdit = Mode(), Datasheets = new(_dialogs, Path.Combine(_dir, "sheets")) };

        _dialogs.PasswordAnswers.Enqueue("test pass");
        _dialogs.AlertAnswers.Enqueue(true);
        await vm.ToggleDbEditCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.Errors);
        var ask = Assert.Single(_dialogs.AlertAsks);
        Assert.Equal("Edit database", ask.Title);
        Assert.Contains("Make that copy from " + Path.GetFileName(db.Source) + " now?", ask.Message);
        Assert.True(ReloadingDb.HasPlainFiles(Plain));
        Assert.True(vm.DbEdit.On);
        Assert.True(vm.LastOpen().DbEditOn);
        Assert.True(group.Restarting);
        Assert.Equal(1, closed);

        using var plain = ReloadingDb.Open(Plain);   // the next start: the plain files, and the mode stays on
        Assert.True(GordonsSide.CanEdit(plain, _user.Dir));
        using var next = Vm(plain, new DbEditMode { Check = _ => false });
        next.LoadDrawingFlags(vm.LastOpen());
        Assert.True(next.DbEdit.On);
    }

    /// <summary>The database that ships with GMP (a tester's) is never edited in place: the mode copies it to the
    /// plain files in the user folder, then restarts on them.</summary>
    [AvaloniaFact]
    public async Task OnTheShippedDatabase_TheModeCopiesIt_ThenRestartsWithItOn()
    {
        var shipped = Path.Combine(_dir, "app", ReloadingDb.PlainFolderName);
        using (var gordon = ReloadingDb.Open(TestDb())) gordon.SavePlainFiles(shipped);
        var before = File.ReadAllBytes(Path.Combine(shipped, "caliber.xml"));
        var group = new MainWindows();
        group.Close = _ => true;
        using var db = ReloadingDb.Open(shipped);
        Assert.False(GordonsSide.CanEdit(db, _user.Dir));
        using var vm = new MainWindowViewModel(_ws, db, _user.Db, _dialogs, a => a(), group: group)
            { DbEdit = Mode(), Datasheets = new(_dialogs, Path.Combine(_dir, "sheets")) };

        _dialogs.PasswordAnswers.Enqueue("test pass");
        _dialogs.AlertAnswers.Enqueue(true);
        await vm.ToggleDbEditCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.Errors);
        Assert.Contains("Make that copy from " + shipped + " now?", Assert.Single(_dialogs.AlertAsks).Message);
        Assert.True(ReloadingDb.HasPlainFiles(Plain));
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(Plain, "caliber.xml")));
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(shipped, "caliber.xml")));   // the shipped copy is only read
        Assert.True(vm.DbEdit.On);
        Assert.True(group.Restarting);
    }

    [AvaloniaFact]
    public async Task OnAnEncryptedDb_CancelMakesNoCopy_AndLeavesTheModeOff()
    {
        using var db = ReloadingDb.Open(TestDb());
        using var vm = Vm(db);
        _dialogs.PasswordAnswers.Enqueue("test pass");
        await vm.ToggleDbEditCommand.ExecuteAsync(null);   // Cancel: the fake's default answer
        Assert.False(vm.DbEdit.On);
        Assert.False(Directory.Exists(Plain));

        var mode = Mode(on: true);   // left on (a restart cancelled): a window on the .db turns it off
        var w = Window(db, mode);
        Assert.False(mode.On);
        Assert.False(w.IsEditing);
    }

    [AvaloniaFact]
    public async Task TheModeIsRefused_WithADatabaseThatCantBeRead()
    {
        using var db = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        using var vm = Vm(db);
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.False(vm.DbEdit.On);
        Assert.Equal(0, _dialogs.PasswordAsked);
        Assert.Equal(Strings.Get("DbEdit_NeedPlain"), Assert.Single(_dialogs.Errors));
        Assert.DoesNotContain("GRT", Strings.Get("DbEdit_NeedPlain"));
    }

    MainWindowViewModel NoDbVm(ReloadingDb db, MainWindows group) =>
        new(_ws, db, _user.Db, _dialogs, a => a(), group: group)
            { DbEdit = Mode(), NoDatabase = true, Datasheets = new(_dialogs, Path.Combine(_dir, "sheets")) };

    /// <summary>A caliber.xml of their own and no database: Edit database starts an empty one,
    /// and all listed calibers move to it in one step.</summary>
    [AvaloniaFact]
    public async Task WithNoDatabase_TheModeStartsAnEmptyOne_ThenAllListedEntriesMoveToIt()
    {
        foreach (var n in new[] { ".300 Own", ".308 Own", "6 mm Other" })
            _user.Db.Add("caliber", DbEntry.Blank("caliber").With("cipname", n));
        var userFile = File.ReadAllBytes(_user.Db.PathOf("caliber"));
        var group = new MainWindows();
        var closed = 0;
        group.Close = _ => { closed++; return true; };
        using var none = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        using var vm = NoDbVm(none, group);

        _dialogs.PasswordAnswers.Enqueue("test pass");
        _dialogs.AlertAnswers.Enqueue(true);
        await vm.ToggleDbEditCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.Errors);
        Assert.Equal(Strings.Get("DbEdit_StartEmpty"), Assert.Single(_dialogs.AlertAsks).Message);
        Assert.True(vm.DbEdit.On);
        Assert.True(vm.LastOpen().DbEditOn);
        Assert.True(group.Restarting);
        Assert.Equal(1, closed);
        Assert.Equal(userFile, File.ReadAllBytes(_user.Db.PathOf("caliber")));

        using var db = ReloadingDb.Open(Plain);   // the next start
        Assert.True(GordonsSide.CanEdit(db, _user.Dir));
        var empty = File.ReadAllBytes(Path.Combine(Plain, "caliber.xml"));
        var w = Window(db, Mode(on: true), "caliber");
        Assert.True(w.MoveListedToGordonsCommand.CanExecute(null));
        w.SearchText = "Own";   // only what is listed
        _dialogs.Confirms.Enqueue(true);
        await w.MoveListedToGordonsCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.Errors);
        Assert.StartsWith("Move all 2 of your own entries", Assert.Single(_dialogs.Asked));
        Assert.Equal([".300 Own", ".308 Own"], db.SearchCalibers("").Select(c => c.Name).Order());
        Assert.Equal("6 mm Other", Assert.Single(_user.Db.Entries("caliber")).Get("cipname"));
        Assert.False(w.MoveListedToGordonsCommand.CanExecute(null));   // nothing of their own is listed any more

        _dialogs.Confirms.Enqueue(true);   // one step of Undo takes the whole move back
        await w.UndoGordonsCommand.ExecuteAsync(null);
        Assert.Equal(empty, File.ReadAllBytes(Path.Combine(Plain, "caliber.xml")));
        Assert.Equal(userFile, File.ReadAllBytes(_user.Db.PathOf("caliber")));
        Assert.False(w.UndoGordonsCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task WithNoDatabase_AWrongPasswordOrCancel_StartsNone()
    {
        var group = new MainWindows();
        using var none = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        using var vm = NoDbVm(none, group);
        _dialogs.PasswordAnswers.Enqueue("nope");
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Get("DbEdit_Wrong"), Assert.Single(_dialogs.Errors));
        Assert.Empty(_dialogs.AlertAsks);

        _dialogs.PasswordAnswers.Enqueue("test pass");
        await vm.ToggleDbEditCommand.ExecuteAsync(null);   // Cancel: the fake's default answer
        Assert.Single(_dialogs.AlertAsks);
        Assert.False(vm.DbEdit.On);
        Assert.False(group.Restarting);
        Assert.False(Directory.Exists(Plain));
    }

    [Fact]
    public async Task MoveListed_NoChangesNothing_NamesTakenNames_AndNeedsTheModeAndTheFirstTab()
    {
        using var db = PlainDb();
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Hodgdon").With("pname", "H4350"));
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "Lot A"));
        var mode = Mode();
        var vm = Window(db, mode);
        Assert.False(vm.MoveListedToGordonsCommand.CanExecute(null));
        mode.On = true;
        Assert.True(vm.MoveListedToGordonsCommand.CanExecute(null));

        _dialogs.Confirms.Enqueue(false);
        await vm.MoveListedToGordonsCommand.ExecuteAsync(null);
        var asked = Assert.Single(_dialogs.Asked);
        Assert.Contains("Move all 2 of your own entries", asked);
        Assert.Contains("1 of them have the same name as an entry on Gordon's side", asked);
        Assert.Equal(2, _user.Db.Entries("propellant").Count);
        Assert.Single(db.SearchPropellants("H4350"));

        vm.SearchText = "H4831";   // only Gordon's entry is listed
        Assert.False(vm.MoveListedToGordonsCommand.CanExecute(null));
        vm.SearchText = "";
        vm.Tab = 1;
        Assert.False(vm.MoveListedToGordonsCommand.CanExecute(null));
    }

    /// <summary>The first tab of the propellant, projectile and caliber windows reads "GMP Database" (now that GMP
    /// ships its own database; was "User Selected Database"); the second stays "User database".</summary>
    [Theory]
    [InlineData("propellant")]
    [InlineData("projectile")]
    [InlineData("caliber")]
    public void FirstTab_ReadsGmpDatabase_InAllThreeDatabases(string table)
    {
        using var db = PlainDb();
        Assert.Equal("GMP Database", Window(db, Mode(), table).GrtTabText);
        Assert.Equal("GMP Database (editing)", Window(db, Mode(on: true), table).GrtTabText);
        Assert.Equal("User database", Strings.Get("Picker_Tab_User"));
    }

    [Fact]
    public async Task Move_PutsAUserEntryOnGordonsSide_WithANewId_AndTakesItFromTheUserFile()
    {
        using var db = PlainDb();
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "Lot A").With("Ba", "0.6"));
        var mode = Mode(on: true);
        var vm = Window(db, mode);
        var other = Window(db, mode);
        Assert.True(vm.IsEditing);
        Assert.EndsWith(" (editing)", vm.Title);
        Assert.EndsWith(" (editing)", vm.GrtTabText);

        Select(vm, "Lot A");
        Assert.True(vm.MoveToGordonsCommand.CanExecute(null));
        Assert.False(vm.DeleteGordonsCommand.CanExecute(null));   // a user entry is not Gordon's
        await vm.MoveToGordonsCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.Errors);
        Assert.Empty(_user.Db.Entries("propellant"));
        var moved = Assert.Single(db.SearchPropellants("Lot A"));
        Assert.Equal(9, moved.Id);   // above Gordon's 4 and 8
        Assert.Equal("0.6", db.Entry("propellant", 9).Get("Ba"));
        Assert.Equal(9, vm.Selected?.Id);   // selected where it now is
        Assert.Contains(other.Results, r => r.Name == "Lot A" && !r.IsUser);   // the other window follows
        using (var fresh = ReloadingDb.Open(Plain)) Assert.Single(fresh.SearchPropellants("Lot A"));   // in the files
        Assert.True(File.Exists(Path.Combine(Plain, "propellant.xml.bak")));
    }

    [Fact]
    public async Task Copy_KeepsTheUserEntry()
    {
        using var db = PlainDb();
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "Lot B"));
        var vm = Window(db, Mode(on: true));
        Select(vm, "Lot B");
        await vm.CopyToGordonsCommand.ExecuteAsync(null);
        Assert.Single(_user.Db.Entries("propellant"));
        Assert.Single(db.SearchPropellants("Lot B"));
    }

    [Fact]
    public async Task EditAndDelete_ChangeGordonsEntries()
    {
        using var db = PlainDb();
        _dialogs.OnEdit = e => { e.Fields.Single(f => f.Def.Name == "pname").Text = "H4831 SC"; return true; };
        var vm = Window(db, Mode(on: true));
        Select(vm, "H4831");
        Assert.True(vm.EditGordonsCommand.CanExecute(null));
        Assert.False(vm.MoveToGordonsCommand.CanExecute(null));

        await vm.EditGordonsCommand.ExecuteAsync(null);
        Assert.Equal("H4831 SC", db.Entry("propellant", 4).Get("pname"));
        Assert.Empty(_user.Db.Entries("propellant"));   // Gordon's side, not a user copy

        Select(vm, "H4350");
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteGordonsCommand.ExecuteAsync(null);
        Assert.Equal(["H4831 SC"], db.SearchPropellants("").Select(i => i.Name));
        Assert.Contains("H4350", Assert.Single(_dialogs.Asked));
    }

    /// <summary>In Gordon's Reloading Tool, Delete on a projectile maker of the User tab also deletes that
    /// maker on Gordon's side. In GMP the plain Delete of a group (either tab, Edit database off or on, plain files
    /// or the encrypted .db) takes only the user's own entries; Gordon's entries stay, in the list and in the files.</summary>
    [Theory]
    [InlineData(1, false, true)]
    [InlineData(1, true, true)]
    [InlineData(0, false, true)]
    [InlineData(0, true, true)]
    [InlineData(1, false, false)]
    [InlineData(0, false, false)]
    public async Task DeletingAMakerGroup_TakesOnlyTheUsersEntries_NeverGordons(int tab, bool on, bool plain)
    {
        using var db = plain ? PlainDb() : ReloadingDb.Open(TestDb());
        var gordonsFile = plain ? File.ReadAllBytes(Path.Combine(Plain, "projectile.xml")) : null;
        _user.Db.Add("projectile", DbEntry.Blank("projectile").With("mname", "Sierra").With("pname", "My Bullet"));
        _user.Db.Add("projectile", DbEntry.Blank("projectile").With("mname", "Hornady").With("pname", "Kept"));
        var vm = Window(db, Mode(on), "projectile");
        vm.Tab = tab;
        vm.SelectedRow = vm.Rows.Single(r => r is { IsMaker: true, Level: 0, Maker: "Sierra" });
        Assert.True(vm.DeleteCommand.CanExecute(null));
        if (tab == 1) Assert.False(vm.DeleteGordonsCommand.CanExecute(null));   // never Gordon's from the User tab

        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.Errors);
        Assert.Contains("(1)", Assert.Single(_dialogs.Asked));   // the one user entry is counted, not Gordon's
        Assert.Equal(["Kept"], _user.Db.Entries("projectile").Select(e => e.Get("pname")));
        Assert.Single(db.SearchProjectiles("MatchKing"));
        if (gordonsFile != null)
        {
            Assert.Equal(gordonsFile, File.ReadAllBytes(Path.Combine(Plain, "projectile.xml")));   // not rewritten
            Assert.False(File.Exists(Path.Combine(Plain, "projectile.xml.bak")));
            using var fresh = ReloadingDb.Open(Plain);
            Assert.Single(fresh.SearchProjectiles("MatchKing"));
        }
    }

    /// <summary>"Is there a oops reversal command?" Undo last change on Gordon's side names the change, puts
    /// its files back, and is there again after a restart (a new window).</summary>
    [Fact]
    public async Task Undo_TakesBackADelete_ThenAMove_NewestFirst()
    {
        using var db = PlainDb();
        var gordons = File.ReadAllBytes(Path.Combine(Plain, "propellant.xml"));
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "Lot A"));
        var userFile = File.ReadAllBytes(_user.Db.PathOf("propellant"));
        var mode = Mode(on: true);
        var vm = Window(db, mode);
        Assert.False(vm.UndoGordonsCommand.CanExecute(null));   // nothing to undo yet

        Select(vm, "Lot A");
        await vm.MoveToGordonsCommand.ExecuteAsync(null);
        Select(vm, "H4350");
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteGordonsCommand.ExecuteAsync(null);
        Assert.Empty(db.SearchPropellants("H4350"));

        var later = Window(db, mode);   // a new window: the history is in the files
        Assert.True(later.UndoGordonsCommand.CanExecute(null));
        _dialogs.Asked.Clear();
        _dialogs.Confirms.Enqueue(true);
        await later.UndoGordonsCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.Errors);
        var asked = Assert.Single(_dialogs.Asked);
        Assert.Contains("Delete from Gordon's side: H4350", asked);
        Assert.DoesNotContain("Changed since", asked);
        Assert.Single(db.SearchPropellants("H4350"));
        Assert.Contains(vm.Results, r => r.Name == "H4350");   // the other window re-reads too

        _dialogs.Asked.Clear();
        _dialogs.Confirms.Enqueue(true);
        await later.UndoGordonsCommand.ExecuteAsync(null);
        Assert.Contains("Move to Gordon's side: Lot A", Assert.Single(_dialogs.Asked));
        Assert.Empty(db.SearchPropellants("Lot A"));
        Assert.Equal("Lot A", Assert.Single(_user.Db.Entries("propellant")).Get("pname"));
        Assert.Equal(gordons, File.ReadAllBytes(Path.Combine(Plain, "propellant.xml")));
        Assert.Equal(userFile, File.ReadAllBytes(_user.Db.PathOf("propellant")));
        Assert.False(later.UndoGordonsCommand.CanExecute(null));
    }

    [Fact]
    public async Task Undo_No_ChangesNothing_AndAFileChangedSince_IsNamed()
    {
        using var db = PlainDb();
        var vm = Window(db, Mode(on: true));
        Select(vm, "H4350");
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteGordonsCommand.ExecuteAsync(null);
        File.AppendAllText(Path.Combine(Plain, "propellant.xml"), "\n");
        _dialogs.Asked.Clear();

        _dialogs.Confirms.Enqueue(false);
        await vm.UndoGordonsCommand.ExecuteAsync(null);
        Assert.Contains("Changed since", Assert.Single(_dialogs.Asked));
        Assert.Contains("propellant.xml", _dialogs.Asked[0]);
        Assert.Empty(db.SearchPropellants("H4350"));
        Assert.True(vm.UndoGordonsCommand.CanExecute(null));   // still there
    }

    /// <summary>Export all… gives only the user's side, so Edit database mode adds Export all of Gordon's
    /// side…: every row of Gordon's side of the table, from either tab, never over one of his own files.</summary>
    [Fact]
    public async Task ExportGordons_WritesAllOfGordonsSide_OnlyInTheMode()
    {
        using var db = PlainDb();
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "Lot A"));
        var mode = Mode(on: true);
        var vm = Window(db, mode);
        var path = Path.Combine(_dir, "all.propellant");
        foreach (var tab in new[] { 0, 1 })
        {
            vm.Tab = tab;
            Assert.True(vm.ExportGordonsCommand.CanExecute(null));
            _dialogs.UserFileSaves.Enqueue(path);
            await vm.ExportGordonsCommand.ExecuteAsync(null);
            var rows = UserDbFile.Read(path);
            Assert.All(rows, r => Assert.Equal("propellant", r.Table));
            Assert.Equal(["H4350", "H4831"], rows.Select(r => r.Entry.Get("pname")).Order());
            Assert.Equal("0.43", rows.Single(r => r.Entry.Get("pname") == "H4831").Entry.Get("Ba"));
            Assert.All(rows, r => Assert.False(r.Entry.Has("id")));
        }
        Assert.Equal(["Gordon's propellant", "Gordon's propellant"], _dialogs.UserFileNames);

        var gordons = File.ReadAllBytes(Path.Combine(Plain, "propellant.xml"));
        _dialogs.UserFileSaves.Enqueue(Path.Combine(Plain, "propellant.xml"));
        await vm.ExportGordonsCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format("Db_ExportLive", "propellant.xml"), Assert.Single(_dialogs.Errors));
        Assert.Equal(gordons, File.ReadAllBytes(Path.Combine(Plain, "propellant.xml")));

        _dialogs.UserFileSaves.Enqueue(path);
        await vm.ExportAllCommand.ExecuteAsync(null);   // Export all… stays the user's side
        Assert.Equal(["Lot A"], UserDbFile.Read(path).Select(r => r.Entry.Get("pname")));
        Assert.Equal("Export all of Gordon's side…", _dialogs.UserFileTitles[0]);   // the two save windows differ
        Assert.Null(_dialogs.UserFileTitles[^1]);

        mode.On = false;
        Assert.False(vm.ExportGordonsCommand.CanExecute(null));
    }

    /// <summary>With Edit database on, Export selected… takes Gordon's entries too: one entry, a manufacturer or
    /// one of its calibers, only what the search lists; Delete stays with the user's own entries.</summary>
    [Fact]
    public async Task ExportSelected_TakesGordonsEntryOrGroup_OnlyInTheMode()
    {
        using var db = PlainDb(TestSupport.GrtTestDb.Create(_dir,
            "INSERT INTO projectile(id,mname,pname,mode,caliber) VALUES(1,'Sierra','MK 168','',.308),(2,'Sierra','MK 175','',.308)," +
            "(3,'Sierra','MK 140','',.264),(4,'Hornady','ELD 178','',.308);"));
        _user.Db.Add("projectile", DbEntry.Blank("projectile").With("mname", "Sierra").With("pname", "Mine").With("caliber", ".308"));
        var mode = Mode(on: true);
        var vm = Window(db, mode, "projectile");
        var path = Path.Combine(_dir, "some.projectile");
        async Task<string[]> Exported(PickerRow row)
        {
            vm.SelectedRow = row;
            Assert.True(vm.ExportSelectedCommand.CanExecute(null));
            _dialogs.UserFileSaves.Enqueue(path);
            await vm.ExportSelectedCommand.ExecuteAsync(null);
            var rows = UserDbFile.Read(path);
            Assert.All(rows, r => Assert.False(r.Entry.Has("id")));
            return [.. rows.Select(r => r.Entry.Get("pname")).Order(StringComparer.Ordinal)];
        }
        PickerRow Maker(string name) => vm.Rows.First(r => r is { IsMaker: true, Level: 0 } && r.Maker == name);

        Assert.Equal(["ELD 178"], await Exported(Maker("Hornady")));
        Assert.False(vm.DeleteCommand.CanExecute(null));   // Gordon's only: nothing of the user's to delete
        Assert.Equal(["MK 140", "MK 168", "MK 175", "Mine"], await Exported(Maker("Sierra")));
        vm.Toggle(Maker("Sierra"));
        var caliber = vm.Rows.First(r => r is { IsMaker: true, Level: 1 } && r.Group == "0.264");
        Assert.Equal(["MK 140"], await Exported(caliber));
        vm.SearchText = "MK 17";
        Assert.Equal(["MK 175"], await Exported(Maker("Sierra")));
        var one = vm.Rows.First(r => r.Item?.Name == "MK 175");
        Assert.Equal(["MK 175"], await Exported(one));
        Assert.False(vm.DeleteCommand.CanExecute(null));
        Assert.Equal(["Hornady", "Sierra", $"Sierra {caliber.Group}", "Sierra", "Sierra MK 175"], _dialogs.UserFileNames);

        mode.On = false;
        vm.SelectedRow = vm.Rows.First(r => r.Item?.Name == "MK 175");
        Assert.False(vm.ExportSelectedCommand.CanExecute(null));
    }

    /// <summary>A tester sent an exported caliber file without an entry in it: the changes were on Gordon's side.
    /// Export all… with nothing of the user's own asks for no file name and writes nothing; it says so, and in Edit
    /// database mode names the export of Gordon's side.</summary>
    [Fact]
    public async Task ExportAll_WithNoEntriesOfYourOwn_WritesNothing_AndSaysWhere()
    {
        using var db = PlainDb();
        var mode = Mode(on: true);
        var vm = Window(db, mode);
        var path = Path.Combine(_dir, "none.propellant");
        _dialogs.UserFileSaves.Enqueue(path);
        await vm.ExportAllCommand.ExecuteAsync(null);
        mode.On = false;
        await vm.ExportAllCommand.ExecuteAsync(null);
        Assert.False(File.Exists(path));
        Assert.Empty(_dialogs.UserFileNames);
        Assert.Equal(2, _dialogs.Infos.Count);
        Assert.Contains("File ▸ Export all of Gordon's side…", _dialogs.Infos[0]);
        Assert.Equal(Strings.Get("Db_ExportNone"), _dialogs.Infos[1]);
    }

    [Fact]
    public async Task Undo_NeedsTheModeOn()
    {
        using var db = PlainDb();
        var mode = Mode(on: true);
        var vm = Window(db, mode);
        Select(vm, "H4350");
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteGordonsCommand.ExecuteAsync(null);
        Assert.True(vm.UndoGordonsCommand.CanExecute(null));
        vm.Tab = 1;
        Assert.True(vm.UndoGordonsCommand.CanExecute(null));   // from either tab
        mode.On = false;
        Assert.False(vm.UndoGordonsCommand.CanExecute(null));
    }

    [Fact]
    public void ModeOff_OffersNoGordonsCommands()
    {
        using var db = PlainDb();
        var mode = Mode();
        var vm = Window(db, mode);
        Select(vm, "H4831");
        Assert.False(vm.IsEditing);
        Assert.False(vm.EditGordonsCommand.CanExecute(null));
        Assert.False(vm.DeleteGordonsCommand.CanExecute(null));
        Assert.DoesNotContain("editing", vm.Title);
        mode.On = true;
        Assert.True(vm.EditGordonsCommand.CanExecute(null));
        Assert.EndsWith(" (editing)", vm.Title);
    }

    [AvaloniaFact]
    public void TheMenuItem_IsInExtras_AndTickedWhileOn()
    {
        using var db = PlainDb();
        using var vm = Vm(db, Mode(on: true));
        var w = new MainWindow(vm, host: null);
        var item = w.Part<MenuItem>("DbEditItem");
        Assert.Equal("Edit database…", AltText.Plain(item.Header));
        Assert.Same(vm.ToggleDbEditCommand, item.Command);
        Assert.True(item.IsChecked);
        vm.DbEdit.On = false;
        Assert.False(item.IsChecked);
    }

    [AvaloniaFact]
    public async Task AClickWithAWrongPassword_LeavesTheTickOff()
    {
        using var db = PlainDb();
        using var vm = Vm(db);
        var w = new MainWindow(vm, host: null);
        var item = w.Part<MenuItem>("DbEditItem");
        _dialogs.PasswordAnswers.Enqueue("nope");
        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        while (vm.ToggleDbEditCommand.IsRunning) await Task.Delay(10);
        Assert.False(vm.DbEdit.On);
        Assert.False(item.IsChecked);
    }

    [AvaloniaFact]
    public void ALoadsPicker_EditsGordonsSide_TooWhileOn()
    {
        using var db = PlainDb();
        _ws.New();   // the tab is made before the window's switch is set (as at start-up)
        using var vm = Vm(db, Mode(on: true));
        var picker = Assert.Single(vm.Tabs).NewPicker("caliber");
        Assert.Same(vm.DbEdit, picker.Edit);
        Assert.True(picker.IsEditing);
        vm.DbEdit.On = false;
        Assert.False(picker.IsEditing);
        picker.Detach();
    }

    /// <summary>The designer the selected entry opens in, from the Caliber Database.</summary>
    CartridgeDesignerViewModel Design(DbPickerViewModel vm)
    {
        vm.DesignCaliber!(vm.Selected);
        return _dialogs.CartridgeDesigners[^1].Vm;
    }

    /// <summary>"I should be able to edit directly the Gordon's side just by opening the Cartridge Designer
    /// option": the same name, every field, no user entry; Undo takes the last save back.</summary>
    [AvaloniaFact]
    public async Task Designer_SavesGordonsCaliberInPlace_AndUndoTakesItBack()
    {
        using var db = PlainDb();
        var mode = Mode(on: true);
        var vm = Window(db, mode, "caliber");
        Select(vm, ".308 Win");
        var d = Design(vm);
        Assert.Equal(Strings.Get("Cd_InfoGordons"), d.Info);
        Assert.Equal("Edit caliber (Gordon's side): .308 Win", d.Status);
        Assert.True(await d.SaveAsync());   // nothing changed: nothing written
        Assert.False(vm.UndoGordonsCommand.CanExecute(null));

        d.Design.Set("cippdf", "https://example.com/308.pdf");
        Assert.True(await d.SaveAsync());
        Assert.False(d.Changed);
        Assert.Equal("https://example.com/308.pdf", db.Entry("caliber", 1).Get("cippdf"));
        Assert.Equal(".308 Win", Assert.Single(db.Search("caliber", "", 9)).Name);
        Assert.Empty(_user.Db.Entries("caliber"));
        Assert.Equal(1, vm.Selected?.Id);   // still selected in the re-read list
        Assert.Equal("https://example.com/308.pdf", vm.Selected!.Info!.Pdf);

        d.Design.Set("cipname", ".308 Winchester");   // a second save, with a new name
        Assert.True(await d.SaveAsync());
        Assert.Equal(".308 Winchester", Assert.Single(db.Search("caliber", "", 9)).Name);
        Assert.Empty(_dialogs.Errors);
        Assert.Empty(_dialogs.Asked);

        _dialogs.Confirms.Enqueue(true);
        await vm.UndoGordonsCommand.ExecuteAsync(null);
        Assert.Contains("Edit Gordon's entry: .308 Winchester", Assert.Single(_dialogs.Asked));
        Assert.Equal(".308 Win", db.Entry("caliber", 1).Get("cipname"));
        Assert.Equal("https://example.com/308.pdf", db.Entry("caliber", 1).Get("cippdf"));
    }

    [AvaloniaFact]
    public async Task Designer_AsksBeforeSavingOverAChangeMadeElsewhere()
    {
        using var db = PlainDb();
        var vm = Window(db, Mode(on: true), "caliber");
        Select(vm, ".308 Win");
        var d = Design(vm);
        d.Design.Set("altname", "7.62x51");
        Assert.True(await d.SaveAsync());
        _dialogs.Confirms.Enqueue(true);
        await vm.UndoGordonsCommand.ExecuteAsync(null);
        Assert.Equal("", db.Entry("caliber", 1).Get("altname"));

        _dialogs.Asked.Clear();
        _dialogs.Confirms.Enqueue(false);
        Assert.False(await d.SaveAsync());
        Assert.Equal(Strings.Format("Cd_GordonsChanged", ".308 Win"), Assert.Single(_dialogs.Asked));
        Assert.Equal("", db.Entry("caliber", 1).Get("altname"));
        _dialogs.Confirms.Enqueue(true);
        Assert.True(await d.SaveAsync());
        Assert.Equal("7.62x51", db.Entry("caliber", 1).Get("altname"));

        Select(vm, ".308 Win");
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteGordonsCommand.ExecuteAsync(null);   // gone: said, nothing written
        d.Design.Set("altname", "x");
        Assert.False(await d.SaveAsync());
        Assert.Single(_dialogs.Errors);
        Assert.Empty(db.Search("caliber", "", 9));
        Assert.True(d.Changed);
    }

    [AvaloniaFact]
    public async Task Designer_RefusesATakenName_AndOnceTheModeIsOff()
    {
        using var db = PlainDb();
        _user.Db.Add("caliber", DbEntry.Blank("caliber").With("cipname", "Mine"));
        var mode = Mode(on: true);
        var vm = Window(db, mode, "caliber");
        Select(vm, ".308 Win");
        var d = Design(vm);
        d.Design.Set("cipname", "Mine");
        Assert.False(await d.SaveAsync());
        Assert.Equal(Strings.Format("Cd_Duplicate", "Mine"), Assert.Single(_dialogs.Errors));

        _dialogs.Errors.Clear();
        d.Design.Set("cipname", "Other");
        mode.On = false;
        Assert.False(await d.SaveAsync());
        Assert.Equal(Strings.Get("DbEdit_Off"), Assert.Single(_dialogs.Errors));
        Assert.Equal(".308 Win", db.Entry("caliber", 1).Get("cipname"));
        Assert.Single(_user.Db.Entries("caliber"));
        Assert.True(d.Changed);   // kept in the window
    }

    /// <summary>With Edit database off, and for the user's own entries, the designer saves as before: in its own
    /// window, so one opened before the mode was turned on still makes a copy.</summary>
    [AvaloniaFact]
    public async Task Designer_WithTheModeOff_StillSavesACopy()
    {
        using var db = PlainDb();
        var mode = Mode();
        var vm = Window(db, mode, "caliber");
        Select(vm, ".308 Win");
        var copy = Design(vm);
        Assert.Equal(Strings.Get("Cd_InfoDb"), copy.Info);
        mode.On = true;
        Assert.NotSame(copy, Design(vm));
        Assert.Equal(2, _dialogs.CartridgeDesigners.Count);

        Assert.True(await copy.SaveAsync());
        Assert.Equal(".308 Win Copy1", Assert.Single(_user.Db.Entries("caliber")).Get("cipname"));
        Assert.Equal(".308 Win", Assert.Single(db.Search("caliber", "", 9)).Name);

        Select(vm, ".308 Win Copy1");
        var own = Design(vm);
        Assert.Equal(Strings.Get("Cd_InfoDb"), own.Info);
        own.Design.Set("altname", "mine");
        Assert.True(await own.SaveAsync());
        Assert.Equal("mine", Assert.Single(_user.Db.Entries("caliber")).Get("altname"));
        Assert.Equal("", db.Entry("caliber", 1).Get("altname"));
    }

    [AvaloniaFact]
    public void TheDatabaseWindow_ShowsTheGordonsButtons_OnlyWhileEditing()
    {
        using var db = PlainDb();
        var mode = Mode();
        var w = new DbWindow { DataContext = Window(db, mode) };
        var buttons = w.FindControl<StackPanel>("GordonsButtons")!;
        var bar = w.FindControl<Border>("DbEditBanner")!;
        Assert.False(buttons.IsVisible);
        Assert.False(bar.IsVisible);
        mode.On = true;
        Assert.True(buttons.IsVisible);
        Assert.True(bar.IsVisible);
        Assert.EndsWith(" (editing)", (string?)w.FindControl<TabStripItem>("GrtTab")!.Content);
        Assert.EndsWith(" (editing)", w.Title);
    }
}
