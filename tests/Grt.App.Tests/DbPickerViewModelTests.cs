// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Real-DB tests need GordonsReloadingTool.db at the repo root (gitignored); without it they
/// return early and say so.</summary>
public sealed class DbPickerViewModelTests
{
    readonly ITestOutputHelper _out;
    public DbPickerViewModelTests(ITestOutputHelper output) => _out = output;

    static string RealDbPath => Path.Combine(Samples.Root, "GordonsReloadingTool.db");

    ReloadingDb? Real()
    {
        if (File.Exists(RealDbPath) && Grt.DbCodec.GrtKey.HasGrtPassphrase) return ReloadingDb.Open(RealDbPath);
        _out.WriteLine($"skipped: {RealDbPath} not present");
        return null;
    }

    [Fact]
    public void NoDb_EmptyResults_NoThrow()
    {
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var vm = new DbPickerViewModel(db, TestUserDb.Unused(), "propellant") { SearchText = "h4831" };
        Assert.Empty(vm.Results);
        Assert.False(vm.CanChoose);
    }

    [Fact]
    public void UnknownTable_Throws()
    {
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        Assert.Throws<ArgumentException>(() => new DbPickerViewModel(db, TestUserDb.Unused(), "gun"));
    }

    [Fact]
    public void Propellant_Search_FindsH4831()
    {
        using var db = Real();
        if (db == null) return;
        var vm = new DbPickerViewModel(db, TestUserDb.Unused(), "propellant") { SearchText = "H4831" };
        Assert.Contains(vm.Results, r => r.Name.Contains("H4831", StringComparison.OrdinalIgnoreCase));
        vm.Selected = vm.Results[0];
        Assert.True(vm.CanChoose);
    }

    [Fact]
    public void EmptySearch_ListsRows()
    {
        using var db = Real();
        if (db == null) return;
        Assert.NotEmpty(new DbPickerViewModel(db, TestUserDb.Unused(), "caliber").Results);
    }
    static readonly DbItem H1 = new(1, "Hodgdon", "H4350", "", ""), H2 = new(2, "Hodgdon", "H4831", "", ""),
        V1 = new(3, "Vihtavuori", "N550", "", "");

    /// <summary>GRT's count line comes from the list's own empty search: no second query of the whole table.</summary>
    [Fact]
    public void CountText_FromTheEmptySearch_NoSecondQuery()
    {
        var calls = new List<string>();
        var vm = new DbPickerViewModel(t => { calls.Add(t); return t.Length == 0 ? [H1, H2, V1] : [H2]; }, null, "propellant", "Powders");
        Assert.Equal([""], calls);
        Assert.Equal(Strings.Format("Db_Count_propellant", 3), vm.CountText);
        Assert.Equal([""], calls);
        vm.SearchText = "H4831";
        Assert.Equal(["", "H4831"], calls);
        Assert.Single(vm.Results);
        Assert.Equal(Strings.Format("Db_Count_propellant", 3), vm.CountText);   // whatever is searched
        Assert.Equal(["", "H4831"], calls);
    }

    static DbPickerViewModel Fake() => new(t => new[] { H1, H2, V1 }
        .Where(i => (i.Maker + " " + i.Name).Contains(t, StringComparison.OrdinalIgnoreCase)).ToList(), "Pick");

    static string Show(DbPickerViewModel vm) => string.Join(" | ", vm.Rows.Select(r =>
        r.Item == null ? $"{(r.IsExpanded ? "-" : "+")}{r.Maker} {r.Count}" : r.Item.Name));

    static DbItem Cal(long id, string org, string name) => new(id, org, name, "", name);

    [Fact]
    public void Calibers_AreOneFlatList_SortedByName_UserEntriesAmongThem()
    {
        using var user = new TempUserDb();
        user.Db.Add("caliber", DbEntry.Blank("caliber").With("cipname", "6.5 Test").With("standard", "WildCat"));
        var grt = new[] { Cal(1, "CIP", "7 mm-08"), Cal(2, "SAAMI", "6 mm PPC"), Cal(3, "CIP", "6.5 Creedmoor") };
        var vm = new DbPickerViewModel(_ => grt, user.Db, "caliber", "Pick");
        Assert.Equal("6 mm PPC | 6.5 Creedmoor | 6.5 Test | 7 mm-08", Show(vm));
        Assert.True(vm.Rows[2].Item!.IsUser);
        Assert.True(vm.IsCaliber);
        vm.Tab = 1;
        Assert.Equal("6.5 Test", Show(vm));
    }

    [Fact]
    public void Calibers_SelectCurrent_SelectsTheRow()
    {
        var grt = new[] { Cal(1, "CIP", "7 mm-08"), Cal(2, "SAAMI", "6 mm PPC") };
        var vm = new DbPickerViewModel(_ => grt, TestUserDb.Unused(), "caliber", "Pick");
        vm.SelectCurrent("", "7 mm-08", "");
        Assert.Same(grt[0], vm.Selected);
        Assert.Same(vm.Rows[1], vm.SelectedRow);
    }

    [Fact]
    public void Calibers_FromTheRealDb_ComeInNameOrder()
    {
        using var db = Real();
        if (db == null) return;
        var vm = new DbPickerViewModel(db, TestUserDb.Unused(), "caliber");
        Assert.All(vm.Rows, r => Assert.False(r.IsMaker));
        var names = vm.Rows.Select(r => r.Item!.Name).ToList();
        Assert.Equal(names.Order(StringComparer.OrdinalIgnoreCase), names);
        Assert.False(new DbPickerViewModel(db, TestUserDb.Unused(), "propellant").IsCaliber);
    }

    [Fact]
    public void EmptySearch_RollsUpEachMaker()
    {
        Assert.Equal("+Hodgdon 2 | +Vihtavuori 1", Show(Fake()));
    }

    [Fact]
    public void MakersDifferingOnlyInCase_AreOneMaker_UnderTheCommonerSpelling()
    {
        // The DB's binary sort puts "WildCat Dave Kiff" between "WildCat" and "Wildcat".
        var items = new DbItem[] { new(1, "WildCat", "A", "", ""), new(2, "WildCat", "B", "", ""),
            new(3, "WildCat Dave Kiff", "C", "", ""), new(4, "Wildcat", "D", "", "") };
        var vm = new DbPickerViewModel(_ => items, "Pick");
        Assert.Equal("+WildCat 3 | +WildCat Dave Kiff 1", Show(vm));
        vm.Toggle(vm.Rows[0]);
        Assert.Equal("-WildCat 3 | A | B | D | +WildCat Dave Kiff 1", Show(vm));
    }

    [Fact]
    public void TogglingAMaker_OpensAndClosesIt_AndKeepsItSelected()
    {
        var vm = Fake();
        vm.Toggle(vm.Rows[0]);
        Assert.Equal("-Hodgdon 2 | H4350 | H4831 | +Vihtavuori 1", Show(vm));
        Assert.Same(vm.Rows[0], vm.SelectedRow);
        vm.Toggle(vm.Rows[0]);
        Assert.Equal("+Hodgdon 2 | +Vihtavuori 1", Show(vm));
    }

    [Fact]
    public void SelectingAMaker_OnlySelectsIt_SoArrowKeysDoNotOpenMakers()
    {
        var vm = Fake();
        vm.SelectedRow = vm.Rows[1];
        Assert.Equal("+Hodgdon 2 | +Vihtavuori 1", Show(vm));
        Assert.False(vm.CanChoose);
    }

    [Fact]
    public void ChoosingAnItem_SelectsIt()
    {
        var vm = Fake();
        vm.Toggle(vm.Rows[0]);
        vm.SelectedRow = vm.Rows[2];
        Assert.Same(H2, vm.Selected);
        Assert.True(vm.CanChoose);
        vm.SelectedRow = vm.Rows[0];
        Assert.False(vm.CanChoose);
    }

    [Fact]
    public void SelectCurrent_OpensItsMaker_AndSelectsIt()
    {
        var vm = Fake();
        vm.SelectCurrent("hodgdon", "h4831", "");
        Assert.Equal("-Hodgdon 2 | H4350 | H4831 | +Vihtavuori 1", Show(vm));
        Assert.Same(H2, vm.Selected);
        Assert.Same(vm.Rows[2], vm.SelectedRow);
    }

    [Fact]
    public void SelectCurrent_NotListed_LeavesTheListRolledUp()
    {
        var vm = Fake();
        vm.SelectCurrent("Hodgdon", "H1000", "");
        Assert.Equal("+Hodgdon 2 | +Vihtavuori 1", Show(vm));
        Assert.Null(vm.Selected);
    }

    [Fact]
    public void Searching_OpensEveryMatchingMaker()
    {
        var vm = Fake();
        vm.SearchText = "h4";
        Assert.Equal("-Hodgdon 2 | H4350 | H4831", Show(vm));
        vm.SearchText = "";
        Assert.Equal("+Hodgdon 2 | +Vihtavuori 1", Show(vm));
    }

    [Fact]
    public void EmptySearch_RollsUpEveryMakerInTheTable_NotOnlyTheFirstRows()
    {
        using var db = Real();
        if (db == null) return;
        var makers = db.SearchProjectiles("", limit: int.MaxValue).Select(i => i.Maker).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        Assert.Equal(makers, new DbPickerViewModel(db, TestUserDb.Unused(), "projectile").Rows.Count);
    }

    static UserEntry Powder(string maker, string name) =>
        DbEntry.Blank("propellant").With("mname", maker).With("pname", name);

    [Fact]
    public void NoMainDb_UserEntriesListed_AndPickable()
    {
        using var u = new TempUserDb();
        u.Db.Add("propellant", Powder("Mine", "Special"));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var vm = new DbPickerViewModel(db, u.Db, "propellant") { SearchText = "spec" };
        var item = Assert.Single(vm.Results);
        Assert.True(item.IsUser);
        vm.SelectedRow = vm.Rows.Single(r => r.Item != null);
        Assert.True(vm.CanChoose);
    }

    [Fact]
    public void GrtTab_MergesMainAndUser_Sorted_UserTab_OnlyUser()
    {
        using var u = new TempUserDb();
        u.Db.Add("propellant", Powder("Bravo", "Mine"));
        IReadOnlyList<DbItem> Grt(string _) => [new(1, "alpha", "A1", "", ""), new(2, "Charlie", "C1", "", "")];
        var vm = new DbPickerViewModel(Grt, u.Db, "propellant", "t");
        Assert.Equal(new[] { "alpha", "Bravo", "Charlie" }, vm.Results.Select(r => r.Maker));
        vm.Tab = 1;
        Assert.Equal(new[] { "Bravo" }, vm.Results.Select(r => r.Maker));
        vm.Tab = 0;
        Assert.Equal(3, vm.Results.Count);
    }

    [Fact]
    public void UnreadableUserFile_ShowsError_GrtEntriesStillListed()
    {
        using var u = new TempUserDb();
        File.WriteAllText(u.Db.PathOf("propellant"), "garbage");
        var vm = new DbPickerViewModel(_ => [new DbItem(1, "A", "B", "", "")], u.Db, "propellant", "t");
        Assert.NotNull(vm.UserError);
        Assert.Single(vm.Results);
    }

    [Fact]
    public void Refresh_RereadsTheFile()
    {
        using var u = new TempUserDb();
        var vm = new DbPickerViewModel(_ => [], u.Db, "propellant", "t") { Tab = 1 };
        Assert.Empty(vm.Results);
        u.Db.Add("propellant", Powder("M", "Later"));
        vm.Refresh();
        Assert.Single(vm.Results);
    }

    static DbPickerViewModel UserPicker(TempUserDb u, FakeDialogs d, int tab = 1) =>
        new(_ => [], u.Db, "propellant", "t", d, () => UnitSet.Metric) { Tab = tab };

    static void SelectUser(DbPickerViewModel vm, string name)
    {
        var item = vm.Results.Single(r => r.Name == name);
        vm.Refresh(item.User);
    }

    [Fact]
    public async Task New_OnUserTab_AddsTheEditedEntry_AndSelectsIt()
    {
        using var u = new TempUserDb();
        var d = new FakeDialogs
        {
            OnEdit = e =>
            {
                e.Fields.Single(f => f.Def.Name == "mname").Text = "Mk";
                e.Fields.Single(f => f.Def.Name == "pname").Text = "Fresh";
                return true;
            },
        };
        var vm = UserPicker(u, d);
        await vm.NewCommand.ExecuteAsync(null);
        var e = Assert.Single(u.Db.Entries("propellant"));
        Assert.Equal("Fresh", e.Get("pname"));
        Assert.Equal("grtuser", e.Get("cby"));
        Assert.Equal("Fresh", vm.Selected?.Name);
    }

    [Fact]
    public void New_Edit_Delete_OnAnyTab_ForUserEntries()
    {
        using var u = new TempUserDb();
        u.Db.Add("propellant", Powder("M", "P"));
        var vm = UserPicker(u, new FakeDialogs(), tab: 0);
        SelectUser(vm, "P");
        Assert.True(vm.NewCommand.CanExecute(null));
        Assert.True(vm.EditCommand.CanExecute(null));
        Assert.True(vm.DeleteCommand.CanExecute(null));
        Assert.True(vm.CopyCommand.CanExecute(null));
        vm.Tab = 1;
        SelectUser(vm, "P");
        Assert.True(vm.EditCommand.CanExecute(null));
    }

    [Fact]
    public async Task Copy_UserEntry_AddsCopy1()
    {
        using var u = new TempUserDb();
        u.Db.Add("propellant", Powder("M", "P"));
        var vm = UserPicker(u, new FakeDialogs());
        SelectUser(vm, "P");
        await vm.CopyCommand.ExecuteAsync(null);
        Assert.Equal(new[] { "P", "P Copy1" }, u.Db.Entries("propellant").Select(e => e.Get("pname")));
    }

    [Fact]
    public async Task Copy_GrtEntry_IntoUserDb_AsCopy1()
    {
        var dir = Directory.CreateTempSubdirectory("grtpick-").FullName;
        try
        {
            using var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(dir,
                "INSERT INTO propellant(id,mname,pname,lotid,Qex,mode) VALUES(5,'Maker','Grt Powder','',4000,'');"));
            using var u = new TempUserDb();
            var vm = new DbPickerViewModel(db, u.Db, "propellant", new FakeDialogs(), () => UnitSet.Metric) { SearchText = "grt" };
            vm.SelectedRow = vm.Rows.Single(r => r.Item != null);
            await vm.CopyCommand.ExecuteAsync(null);
            var e = Assert.Single(u.Db.Entries("propellant"));
            Assert.Equal("Grt Powder Copy1", e.Get("pname"));
            Assert.Equal("4000", e.Get("Qex"));
            Assert.Equal("userfile", e.Get("mode"));
            Assert.Equal(1, vm.Tab);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    /// <summary>A cartridge copied from Gordon's side comes without its Description/Note.</summary>
    [Fact]
    public async Task Copy_GrtCaliber_LeavesTheNoteBehind()
    {
        var dir = Directory.CreateTempSubdirectory("grtpick-").FullName;
        try
        {
            using var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(dir,
                "INSERT INTO caliber(id,cipname,standard,L6,descr,mode) VALUES(7,'6.5 Grt','CIP',70,'Database note: checked','');"));
            using var u = new TempUserDb();
            var vm = new DbPickerViewModel(db, u.Db, "caliber", new FakeDialogs(), () => UnitSet.Metric) { SearchText = "grt" };
            vm.SelectedRow = vm.Rows.Single(r => r.Item != null);
            await vm.CopyCommand.ExecuteAsync(null);
            var e = Assert.Single(u.Db.Entries("caliber"));
            Assert.Equal("6.5 Grt Copy1", e.Get("cipname"));
            Assert.Equal("70", e.Get("L6"));
            Assert.Equal("", e.Get("descr"));

        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    /// <summary>An imported entry with a GRT entry's maker + name + lot is renamed "… Copy1", as Copy does.</summary>
    [Fact]
    public async Task Import_AnEntryWithAGrtKey_IsRenamed()
    {
        var dir = Directory.CreateTempSubdirectory("grtpick-").FullName;
        try
        {
            using var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(dir,
                "INSERT INTO propellant(id,mname,pname,lotid,Qex,mode) VALUES(5,'Maker','Grt Powder','',4000,'');"));
            using var u = new TempUserDb();
            var path = Path.Combine(dir, "friend.propellant");
            UserDb.WriteFile("propellant", [Powder("Maker", "Grt Powder")], path);
            var d = new FakeDialogs();
            var vm = new DbPickerViewModel(db, u.Db, "propellant", d, () => UnitSet.Metric);
            d.UserFileOpens.Enqueue(path);
            await vm.ImportCommand.ExecuteAsync(null);
            Assert.Equal(Strings.Format("UserDb_Imported", 1, 0, 1), Assert.Single(d.Infos));
            Assert.Equal("Grt Powder Copy1", Assert.Single(u.Db.Entries("propellant")).Get("pname"));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public async Task Edit_SavesThroughTheEditor()
    {
        using var u = new TempUserDb();
        u.Db.Add("propellant", Powder("M", "P"));
        var d = new FakeDialogs { OnEdit = e => { e.Fields.Single(f => f.Def.Name == "pname").Text = "P2"; return true; } };
        var vm = UserPicker(u, d);
        SelectUser(vm, "P");
        await vm.EditCommand.ExecuteAsync(null);
        var e = Assert.Single(u.Db.Entries("propellant"));
        Assert.Equal("P2", e.Get("pname"));
        Assert.Equal("2026-10-09", e.Get("mdate"));
    }

    // A user N550 with GRT's maker, name and date could never be picked; New and Edit now refuse a
    // maker + name + lot that another entry has, and reopen the editor with the edits kept.

    static string F(EntryEditorViewModel e, string name) => e.Fields.Single(f => f.Def.Name == name).Text;
    static void Set(EntryEditorViewModel e, string name, string text) => e.Fields.Single(f => f.Def.Name == name).Text = text;

    [Fact]
    public async Task New_WithAGrtEntrysMakerNameLot_IsRefused_TheEditorReopensWithTheEdits()
    {
        var dir = Directory.CreateTempSubdirectory("grtpick-").FullName;
        try
        {
            using var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(dir,
                "INSERT INTO propellant(id,mname,pname,lotid,Qex,mode) VALUES(5,'Vihtavuori','N550','2021-09-27',3950,'');"));
            using var u = new TempUserDb();
            int calls = 0;
            var d = new FakeDialogs
            {
                OnEdit = e =>
                {
                    if (++calls == 1)
                    {
                        Set(e, "mname", "Vihtavuori"); Set(e, "pname", "N550"); Set(e, "lotid", "2021-09-27"); Set(e, "Qex", "4000");
                        return true;
                    }
                    Assert.Equal("N550", F(e, "pname"));
                    Assert.Equal("4000", F(e, "Qex"));
                    Set(e, "lotid", "2021-09-27 mine");
                    return true;
                },
            };
            var vm = new DbPickerViewModel(db, u.Db, "propellant", d, () => UnitSet.Metric);
            await vm.NewCommand.ExecuteAsync(null);
            Assert.Equal(Strings.Format("Db_DuplicateEntry", "N550"), Assert.Single(d.Errors));
            var e = Assert.Single(u.Db.Entries("propellant"));
            Assert.Equal("2021-09-27 mine", e.Get("lotid"));
            Assert.Equal("4000", e.Get("Qex"));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public async Task Edit_OntoAnotherUserEntrysName_IsRefused_CancelLeavesBoth()
    {
        using var u = new TempUserDb();
        u.Db.Add("propellant", Powder("M", "P"));
        u.Db.Add("propellant", Powder("M", "Q"));
        int calls = 0;
        var d = new FakeDialogs { OnEdit = e => { if (++calls > 1) return false; Set(e, "pname", "p"); return true; } };
        var vm = UserPicker(u, d);
        SelectUser(vm, "Q");
        await vm.EditCommand.ExecuteAsync(null);
        Assert.Equal(2, calls);
        Assert.Single(d.Errors);
        Assert.Equal(["P", "Q"], u.Db.Entries("propellant").Select(e => e.Get("pname")));
    }

    [Fact]
    public async Task Edit_KeepingItsOwnName_Saves()
    {
        using var u = new TempUserDb();
        u.Db.Add("propellant", Powder("M", "P"));
        var d = new FakeDialogs { OnEdit = e => { Set(e, "Qex", "4000"); return true; } };
        var vm = UserPicker(u, d);
        SelectUser(vm, "P");
        await vm.EditCommand.ExecuteAsync(null);
        Assert.Empty(d.Errors);
        Assert.Equal("4000", Assert.Single(u.Db.Entries("propellant")).Get("Qex"));
    }

    [Fact]
    public async Task Edit_EntryGone_AsksThenAddsAgain()
    {
        using var u = new TempUserDb();
        var p = u.Db.Add("propellant", Powder("M", "P"));
        var d = new FakeDialogs
        {
            OnEdit = e =>
            {
                u.Db.Delete("propellant", p);   // GRT saved without it meanwhile
                e.Fields.Single(f => f.Def.Name == "pname").Text = "P2";
                return true;
            },
        };
        d.Confirms.Enqueue(true);
        var vm = UserPicker(u, d);
        SelectUser(vm, "P");
        await vm.EditCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Get("UserDb_Gone"), Assert.Single(d.Asked));
        Assert.Equal("P2", Assert.Single(u.Db.Entries("propellant")).Get("pname"));
    }

    [Fact]
    public async Task Delete_AsksFirst()
    {
        using var u = new TempUserDb();
        u.Db.Add("propellant", Powder("M", "P"));
        var d = new FakeDialogs();
        var vm = UserPicker(u, d);
        SelectUser(vm, "P");
        d.Confirms.Enqueue(false);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Single(u.Db.Entries("propellant"));
        SelectUser(vm, "P");
        d.Confirms.Enqueue(true);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(u.Db.Entries("propellant"));
        Assert.Empty(vm.Results);
    }

    [Fact]
    public async Task Import_ShowsSummary_ExportSelected_WritesOne()
    {
        using var u = new TempUserDb();
        u.Db.Add("propellant", Powder("M", "A"));
        u.Db.Add("propellant", Powder("M", "B"));
        var d = new FakeDialogs();
        var vm = UserPicker(u, d);
        SelectUser(vm, "B");
        var path = Path.Combine(u.Dir, "one.propellant");
        d.UserFileSaves.Enqueue(path);
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        Assert.Equal("B", Assert.Single(UserDbFile.Read(path)).Entry.Get("pname"));
        d.UserFileOpens.Enqueue(path);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format("UserDb_Imported", 0, 1, 0), Assert.Single(d.Infos));
    }

    /// <summary>The import dialog takes several user files at once (Ctrl-click); each is merged in turn and one
    /// summary covers them all. A file failing after others keeps theirs, sums them up, then shows the error.</summary>
    [Fact]
    public async Task Import_SeveralFilesAtOnce_MergesAllWithOneSummary()
    {
        using var u = new TempUserDb();
        string Cal(string name)
        {
            var path = Path.Combine(u.Dir, name + ".caliber");
            UserDb.WriteFile("caliber", [DbEntry.Blank("caliber").With("cipname", name).With("standard", "WildCat")], path);
            return path;
        }
        var a = Cal("Cal A");
        var b = Cal("Cal B");
        var d = new FakeDialogs();
        var vm = new DbPickerViewModel(_ => [], u.Db, "caliber", "t", d, () => UnitSet.Metric) { Tab = 1 };
        d.UserFilesOpens.Enqueue([a, b]);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format("UserDb_Imported", 2, 0, 0), Assert.Single(d.Infos));
        Assert.Equal(["Cal A", "Cal B"], u.Db.Entries("caliber").Select(e => e.Get("cipname")).Order());

        var bad = Path.Combine(u.Dir, "bad.xml");
        File.WriteAllText(bad, "<x/>");
        var c = Cal("Cal C");
        d.UserFilesOpens.Enqueue([a, c, bad, b]);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format("UserDb_Imported", 1, 1, 0), d.Infos[1]);
        Assert.StartsWith("User database:", Assert.Single(d.Errors));
        Assert.Equal(3, u.Db.Entries("caliber").Count);
    }

    /// <summary>Import turns away a plain file of Gordon's side (its entries carry Gordon's row id) with
    /// its own message; the files before it are summed up, the ones after it are not taken.</summary>
    [Fact]
    public async Task Import_GordonsSideFile_IsTurnedAway_WithItsOwnMessage()
    {
        using var u = new TempUserDb();
        var mine = Path.Combine(u.Dir, "Mine.caliber");
        UserDb.WriteFile("caliber", [DbEntry.Blank("caliber").With("cipname", "Mine").With("standard", "WildCat")], mine);
        var gordons = Path.Combine(Directory.CreateDirectory(Path.Combine(u.Dir, "Database")).FullName, "caliber.xml");
        UserDb.WriteFile("caliber", [DbEntry.Blank("caliber").With("cipname", "Gordons").With("id", "5")], gordons);
        var after = Path.Combine(u.Dir, "After.caliber");
        UserDb.WriteFile("caliber", [DbEntry.Blank("caliber").With("cipname", "After").With("standard", "WildCat")], after);
        var d = new FakeDialogs();
        var vm = new DbPickerViewModel(_ => [], u.Db, "caliber", "t", d, () => UnitSet.Metric) { Tab = 1 };
        d.UserFilesOpens.Enqueue([mine, gordons, after]);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format("UserDb_Imported", 1, 0, 0), Assert.Single(d.Infos));
        Assert.Equal(Strings.Format("UserDb_GordonsSideFile", "caliber.xml"), Assert.Single(d.Errors));
        Assert.Equal(["Mine"], u.Db.Entries("caliber").Select(e => e.Get("cipname")));
    }

    /// <summary>The Projectile Database's Import takes several user projectile files picked at once (Ctrl-click)
    /// through the same dialog; every bullet is merged and one summary covers them all.</summary>
    [Fact]
    public async Task ProjectileImport_SeveralFilesAtOnce_MergesAll()
    {
        using var u = new TempUserDb();
        string Bullet(string name)
        {
            var path = Path.Combine(u.Dir, name + ".projectile");
            UserDb.WriteFile("projectile", [DbEntry.Blank("projectile").With("pname", name)], path);
            return path;
        }
        var files = new[] { Bullet("Bullet A"), Bullet("Bullet B"), Bullet("Bullet C") };
        var d = new FakeDialogs();
        var vm = new DbPickerViewModel(_ => [], u.Db, "projectile", "t", d, () => UnitSet.Metric) { Tab = 1 };
        d.UserFilesOpens.Enqueue(files);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Empty(d.Errors);
        Assert.Equal(Strings.Format("UserDb_Imported", 3, 0, 0), Assert.Single(d.Infos));
        Assert.Equal(["Bullet A", "Bullet B", "Bullet C"], u.Db.Entries("projectile").Select(e => e.Get("pname")).Order());
    }

    /// <summary>Exporting one user caliber suggested "caliber" for every one (so "caliber.caliber"); it now
    /// suggests the caliber's own name. A powder gets maker and name, a maker group its maker, Export All the table.</summary>
    [Fact]
    public async Task Export_SuggestsTheEntrysOwnName()
    {
        using var u = new TempUserDb();
        u.Db.Add("caliber", DbEntry.Blank("caliber").With("cipname", "6.5 Creedmoor Sig Fury Conversion").With("standard", "WildCat"));
        u.Db.Add("caliber", DbEntry.Blank("caliber").With("cipname", "6mm/284 \"Imp\"").With("standard", "WildCat"));
        u.Db.Add("propellant", Powder("Hodgdon", "Varget"));
        var d = new FakeDialogs();
        var cal = new DbPickerViewModel(_ => [], u.Db, "caliber", "t", d, () => UnitSet.Metric) { Tab = 1 };
        SelectUser(cal, "6.5 Creedmoor Sig Fury Conversion");
        var path = Path.Combine(u.Dir, "out.caliber");
        d.UserFileSaves.Enqueue(path);
        await cal.ExportSelectedCommand.ExecuteAsync(null);
        SelectUser(cal, "6mm/284 \"Imp\"");
        await cal.ExportSelectedCommand.ExecuteAsync(null);
        await cal.ExportAllCommand.ExecuteAsync(null);
        var powder = UserPicker(u, d);
        SelectUser(powder, "Varget");
        await powder.ExportSelectedCommand.ExecuteAsync(null);
        powder.SelectedRow = powder.Rows.Single(r => r.IsMaker && r.Maker == "Hodgdon");
        await powder.ExportSelectedCommand.ExecuteAsync(null);
        Assert.Equal(["6.5 Creedmoor Sig Fury Conversion", "6mm-284 -Imp-", "caliber", "Hodgdon Varget", "Hodgdon"], d.UserFileNames);
        Assert.Equal("6.5 Creedmoor Sig Fury Conversion", Assert.Single(UserDbFile.Read(path)).Entry.Get("cipname"));
    }

    /// <summary>Exporting a user powder never suggests "propellant.propellant" while there is a name to give:
    /// Export selected gives "maker name", Export All of a lone user powder its name too; several keep the table's.</summary>
    [Fact]
    public async Task ExportPowder_SuggestsThePowdersName_NotPropellantPropellant()
    {
        using var u = new TempUserDb();
        u.Db.Add("propellant", Powder("Hodgdon", "H4350 lot 2.1"));
        var d = new FakeDialogs();
        var vm = UserPicker(u, d);
        SelectUser(vm, "H4350 lot 2.1");
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        await vm.ExportAllCommand.ExecuteAsync(null);
        u.Db.Add("propellant", Powder("Hodgdon", "Varget"));
        await vm.ExportAllCommand.ExecuteAsync(null);
        Assert.Equal(["Hodgdon H4350 lot 2.1", "Hodgdon H4350 lot 2.1", "propellant"], d.UserFileNames);
        Assert.Equal("Hodgdon H4350 lot 2.1.propellant", Grt.App.Services.Dialogs.UserFileName("propellant", "Hodgdon H4350 lot 2.1"));
        Assert.Equal("Hodgdon Varget.propellant", Grt.App.Services.Dialogs.UserFileName("propellant", "Hodgdon Varget.propellant"));
    }

    /// <summary>An exported user projectile is suggested under its maker and listed name, not
    /// "projectile.projectile"; a maker's caliber group under maker and caliber.</summary>
    [Fact]
    public async Task Export_UserProjectile_SuggestsItsListedName()
    {
        using var u = new TempUserDb();
        u.Db.Add("projectile", DbEntry.Blank("projectile").With("mname", "Sierra").With("pname", "MatchKing HPBT 168gr")
            .With("caliber", ".308"));
        u.Db.Add("projectile", DbEntry.Blank("projectile").With("mname", "Sierra").With("pname", "Tipped MatchKing 195gr")
            .With("caliber", ".308"));
        var d = new FakeDialogs();
        var vm = new DbPickerViewModel(_ => [], u.Db, "projectile", "t", d, () => UnitSet.Metric) { Tab = 1 };
        var path = Path.Combine(u.Dir, "out.projectile");
        d.UserFileSaves.Enqueue(path);
        SelectUser(vm, "MatchKing HPBT 168gr");
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        SelectUser(vm, "Tipped MatchKing 195gr");
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        vm.SelectedRow = vm.Rows.Single(r => r is { IsMaker: true, Level: 1 });
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        Assert.Equal(["Sierra MatchKing HPBT 168gr", "Sierra Tipped MatchKing 195gr", "Sierra 0.308"], d.UserFileNames);
        Assert.Equal("MatchKing HPBT 168gr", Assert.Single(UserDbFile.Read(path)).Entry.Get("pname"));
    }

    /// <summary>Export suggests the table's own name; saved into the user folder it would replace the live file
    /// (one entry over the whole table, no .bak). Every table's live file is refused, nothing is written.</summary>
    [Fact]
    public async Task Export_NeverOverwritesALiveUserFile_OfAnyTable()
    {
        using var u = new TempUserDb();
        u.Db.Add("propellant", Powder("M", "A"));
        u.Db.Add("propellant", Powder("M", "B"));
        u.Db.Add("projectile", DbEntry.Blank("projectile").With("pname", "Bullet"));
        var powders = File.ReadAllBytes(u.Db.PathOf("propellant"));
        var bullets = File.ReadAllBytes(u.Db.PathOf("projectile"));
        var d = new FakeDialogs();
        var vm = UserPicker(u, d);
        SelectUser(vm, "B");
        d.UserFileSaves.Enqueue(u.Db.PathOf("propellant"));
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        d.UserFileSaves.Enqueue(u.Db.PathOf("projectile"));
        await vm.ExportAllCommand.ExecuteAsync(null);
        Assert.Equal([Strings.Format("Db_ExportLive", "propellant.xml"), Strings.Format("Db_ExportLive", "projectile.xml")], d.Errors);
        Assert.Equal(powders, File.ReadAllBytes(u.Db.PathOf("propellant")));
        Assert.Equal(bullets, File.ReadAllBytes(u.Db.PathOf("projectile")));
        Assert.Equal(2, u.Db.Entries("propellant").Count);
    }

    [Fact]
    public async Task UnreadableFile_EditingDisabled_ImportFailureShown()
    {
        using var u = new TempUserDb();
        File.WriteAllText(u.Db.PathOf("propellant"), "garbage");
        var d = new FakeDialogs();
        var vm = UserPicker(u, d);
        Assert.False(vm.NewCommand.CanExecute(null));
        Assert.False(vm.ImportCommand.CanExecute(null));
        var bad = Path.Combine(u.Dir, "bad.xml");
        File.WriteAllText(bad, "<x/>");
        File.Delete(u.Db.PathOf("propellant"));
        vm.Refresh();
        d.UserFileOpens.Enqueue(bad);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.StartsWith("User database:", Assert.Single(d.Errors));
    }
}
