// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using TestSupport;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>GRT's Caliber / Projectile / Propellant Database windows (Extras): the shared
/// view model standalone and as the load's picker, the apply warnings, and the window.</summary>
public sealed class DbWindowTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtdbwin-").FullName;
    readonly TempUserDb _user = new();
    public void Dispose()
    {
        _user.Dispose();
        Directory.Delete(_tmp, recursive: true);
    }

    const string Rows =
        "INSERT INTO caliber(id,cipname,standard,ciptype,ciporigin,G1,L3,L6,V,Pmax,c_Q,mode) VALUES" +
        "(1,'308 Win','SAAMI','2 Rifle','USA',7.82,51.18,71.12,3.6,4150,48.15,'')," +
        "(2,'6.5 Creedmoor','SAAMI','2 Rifle','USA',6.72,48.77,71.76,3.4,4136,34.9,'');" +
        "INSERT INTO projectile(id,mname,pname,lotid,caliber,gdia,glen,gmass,g1bc,g7bc,gUBCS,mode) VALUES" +
        "(7,'Sierra','MatchKing','','.308',7.82,31.5,168,0.462,0.218,'MSB1','')," +
        "(8,'Hornady','ELD-X','','.264',6.71,35.1,143,0.625,0.315,'HCT2','');" +
        "INSERT INTO propellant(id,mname,pname,lotid,mode) VALUES(1,'Hodgdon','H4831','',''),(2,'Hodgdon','H4350','','');";

    ReloadingDb Db() => ReloadingDb.Open(GrtTestDb.Create(_tmp, Rows));

    DbPickerViewModel Window(ReloadingDb db, string table, FakeDialogs? d = null) =>
        DbPickerViewModel.Create(db, _user.Db, table, d ?? new FakeDialogs(), () => UnitSet.Metric, standalone: true);

    [Theory]
    [InlineData("caliber", "Cartridge database", "2 Calibers")]
    [InlineData("projectile", "Projectile Database", "2 Projectiles")]
    [InlineData("propellant", "Propellant Database", "2 Propellants")]
    public void Standalone_HasGrtsTitle_AndCountsTheWholeTable(string table, string title, string count)
    {
        using var db = Db();
        var vm = Window(db, table);
        Assert.Equal((title, count), (vm.Title, vm.CountText));
        Assert.True(vm.IsStandalone);
        Assert.False(vm.IsPicker);
        vm.SearchText = "zzz";   // GRT's count is the table's, not the listed rows (Oct 29 review)
        Assert.Empty(vm.Results);
        Assert.Equal(count, vm.CountText);
        Assert.NotEqual(title, DbPickerViewModel.Create(db, _user.Db, table, new FakeDialogs(), () => UnitSet.Metric).Title);
    }

    [Fact]
    public async Task New_OnTheGrtTab_AddsAUserEntry_AndShowsTheUserTab()
    {
        using var db = Db();
        var d = new FakeDialogs
        {
            OnEdit = e =>
            {
                e.Fields.Single(f => f.Def.Name == "mname").Text = "Mine";
                e.Fields.Single(f => f.Def.Name == "pname").Text = "Fresh";
                return true;
            },
        };
        var vm = Window(db, "propellant", d);
        Assert.Equal(0, vm.Tab);
        await vm.NewCommand.ExecuteAsync(null);
        Assert.Equal("Fresh", Assert.Single(_user.Db.Entries("propellant")).Get("pname"));
        Assert.Equal(1, vm.Tab);
        Assert.Equal("Fresh", vm.Selected?.Name);
        Assert.Equal("3 Propellants", vm.CountText);   // GRT's 2 and the new one, on either tab
    }

    // Review: a cancelled New left the user on the User database tab with the selection gone.
    [Fact]
    public async Task New_Cancelled_StaysOnTheGrtTab()
    {
        using var db = Db();
        var vm = Window(db, "propellant", new FakeDialogs());
        await vm.NewCommand.ExecuteAsync(null);
        Assert.Equal(0, vm.Tab);
        Assert.Empty(_user.Db.Entries("propellant"));
    }

    [Fact]
    public async Task UserEntry_EditAndDelete_FromTheGrtTab()
    {
        using var db = Db();
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "P"));
        var d = new FakeDialogs { OnEdit = e => { e.Fields.Single(f => f.Def.Name == "pname").Text = "Q"; return true; } };
        var vm = Window(db, "propellant", d);
        vm.SearchText = "mine";
        vm.SelectedRow = vm.Rows.Single(r => r.Item?.IsUser == true);
        await vm.EditCommand.ExecuteAsync(null);
        Assert.Equal("Q", Assert.Single(_user.Db.Entries("propellant")).Get("pname"));
        d.Confirms.Enqueue(true);
        vm.SelectedRow = vm.Rows.Single(r => r.Item?.IsUser == true);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(_user.Db.Entries("propellant"));
        vm.SelectedRow = vm.Rows.FirstOrDefault(r => r.Item != null);
        Assert.False(vm.EditCommand.CanExecute(null));   // a built-in entry is never edited in place
    }

    [Fact]
    public void AWriteElsewhere_RefreshesTheList_UntilDetached()
    {
        using var db = Db();
        var vm = Window(db, "propellant");
        vm.Tab = 1;
        Assert.Empty(vm.Results);
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "M").With("pname", "From the designer"));
        Assert.Equal("From the designer", Assert.Single(vm.Results).Name);
        _user.Db.Add("projectile", DbEntry.Blank("projectile").With("mname", "M").With("pname", "Other table"));
        Assert.Single(vm.Results);
        vm.Detach();
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "M").With("pname", "After close"));
        Assert.Single(vm.Results);
    }

    [Fact]
    public void Selecting_FillsTheDetails_FromGrtsRowOrTheUserEntry()
    {
        using var db = Db();
        var vm = Window(db, "projectile");
        vm.SearchText = "matchking";
        vm.SelectedRow = vm.Rows.First(r => r.Item != null);
        Assert.Contains(vm.DetailRows, r => r.Value == "7.82 mm");
        Assert.Equal(7.82, vm.Details!.Document.GetNumber("projectile", "Dbul"), 6);
        vm.SelectedRow = null;
        Assert.Empty(vm.DetailRows);
        Assert.Null(vm.Details);
    }

    [Fact]
    public void Caliber_Selecting_DrawsTheCartridge_OtherTablesDoNot()
    {
        using var db = Db();
        var vm = Window(db, "caliber");
        vm.SelectedRow = vm.Rows.First(r => r.Item?.Name == "308 Win");
        Assert.Equal("71.12", vm.Drawing?.GetVar("caliberfile", "L6"));
        vm.SelectedRow = null;
        Assert.Null(vm.Drawing);
        var p = Window(db, "propellant");
        p.SearchText = "h4831";
        p.SelectedRow = p.Rows.First(r => r.Item != null);
        Assert.NotEmpty(p.DetailRows);
        Assert.Null(p.Drawing);
    }

    [Fact]
    public async Task Caliber_NewEditAndDesigner_GoToTheCartridgeDesigner()
    {
        using var db = Db();
        _user.Db.Add("caliber", db.Entry("caliber", 1).With("cipname", "308 Mine"));
        var d = new FakeDialogs { OnEdit = _ => throw new InvalidOperationException("no caliber editor") };
        var vm = Window(db, "caliber", d);
        var asked = new List<DbItem?>();
        vm.DesignRequested += asked.Add;
        await vm.NewCommand.ExecuteAsync(null);
        vm.SelectedRow = vm.Rows.Single(r => r.Item?.IsUser == true);
        await vm.EditCommand.ExecuteAsync(null);
        vm.SelectedRow = vm.Rows.First(r => r.Item?.IsUser == false);
        Assert.False(vm.EditCommand.CanExecute(null));
        vm.DesignCommand.Execute(null);
        Assert.Equal([null, "308 Mine", "308 Win"], asked.Select(i => i?.Name));

        vm.DesignCaliber!(null);   // what the window runs: a new caliber, saved to the user database
        var (_, designer) = Assert.Single(d.CartridgeDesigners);
        Assert.Equal(CaliberDesignMode.Db, designer.Mode);
    }

    [Fact]
    public void Open_DoubleClick_EditsAUserEntry_OrOpensABuiltInCaliberInTheDesigner()
    {
        using var db = Db();
        var vm = Window(db, "caliber");
        var asked = new List<DbItem?>();
        vm.DesignRequested += asked.Add;
        vm.SelectedRow = vm.Rows.First(r => r.Item != null);
        vm.Open();
        Assert.Equal("308 Win", Assert.Single(asked)?.Name);
    }

    // GRT's apply warnings: the stored case volume / projectile length is an average value.

    static double? Casevol(LoadDocument doc) => doc.Get("caliber", "casevol") is null ? null : doc.GetNumber("caliber", "casevol");

    [Fact]
    public async Task Apply_Caliber_AsksBeforeTheCaseVolume_NoKeepsTheLoadsOwn()
    {
        using var db = Db();
        var d = new FakeDialogs();
        d.ImportantNotes.Enqueue((false, false));
        var doc = LoadDocument.CreateEmpty();
        var prefs = new DbApplyPrefs();
        var item = db.Search("caliber", "308").Single();
        Assert.True(await DbPickerViewModel.ApplyAsync(db, d, "caliber", item, doc, prefs));
        Assert.Contains("case volume", Assert.Single(d.Asked));
        Assert.Null(Casevol(doc));
        Assert.Equal(7.82, doc.GetNumber("caliber", "Dz"), 6);
        Assert.Null(prefs.CaseVolume);   // not ticked: asked again next time

        await DbPickerViewModel.ApplyAsync(db, d, "caliber", item, doc, prefs);   // default answer Yes
        Assert.Equal(2, d.Asked.Count);
        Assert.NotNull(Casevol(doc));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Apply_DoNotShowAgain_KeepsTheAnswer(bool yes)
    {
        using var db = Db();
        var d = new FakeDialogs();
        d.ImportantNotes.Enqueue((yes, true));
        var prefs = new DbApplyPrefs();
        var item = db.Search("projectile", "matchking").Single();
        await DbPickerViewModel.ApplyAsync(db, d, "projectile", item, LoadDocument.CreateEmpty(), prefs);
        Assert.Contains("projectile length", Assert.Single(d.Asked));
        Assert.Equal(yes, prefs.ProjectileLength);
        var doc = LoadDocument.CreateEmpty();
        await DbPickerViewModel.ApplyAsync(db, d, "projectile", item, doc, prefs);
        Assert.Single(d.Asked);
        Assert.Equal(yes, doc.Get("projectile", "glen") != null);
        Assert.Equal(7.82, doc.GetNumber("projectile", "Dbul"), 6);
        Assert.Null(prefs.CaseVolume);
    }

    [Fact]
    public async Task Apply_NoStoredValue_OrPropellant_AsksNothing()
    {
        using var db = Db();
        var d = new FakeDialogs();
        var noLength = new DbItem(0, "M", "P", "", "", User: DbEntry.Blank("projectile").With("mname", "M").With("pname", "P").With("gdia", "7.82"));
        await DbPickerViewModel.ApplyAsync(db, d, "projectile", noLength, LoadDocument.CreateEmpty());
        await DbPickerViewModel.ApplyAsync(db, d, "propellant", db.Search("propellant", "h4831").Single(), LoadDocument.CreateEmpty());
        Assert.Empty(d.Asked);
    }

    [Fact]
    public void MainWindow_OpensOneDatabaseWindowPerTable_AndKeepsTheApplyAnswers()
    {
        using var db = Db();
        using var ws = new Workspace(new Grt.Engine.Settings(), TimeSpan.FromMilliseconds(20));
        var d = new FakeDialogs();
        using var main = new MainWindowViewModel(ws, db, _user.Db, d, a => a());
        main.OpenCaliberDbCommand.Execute(null);
        main.OpenProjectileDbCommand.Execute(null);
        main.OpenPropellantDbCommand.Execute(null);
        main.OpenCaliberDbCommand.Execute(null);
        Assert.Equal(["caliber", "projectile", "propellant"], d.DbWindows.Select(w => w.Table));
        Assert.All(d.DbWindows, w => Assert.True(w.Vm.IsStandalone));
        Assert.NotNull(d.DbWindows[0].Vm.DesignCaliber);

        Assert.Null(main.LastOpen().DbCaseVolume);
        main.DbApply.CaseVolume = false;
        main.DbApply.ProjectileLength = true;
        Assert.Equal((false, true), (main.LastOpen().DbCaseVolume, main.LastOpen().DbProjectileLength));
        main.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Equal((null, null), (main.DbApply.CaseVolume, main.DbApply.ProjectileLength));
        main.LoadDrawingFlags(new LastOpen([], 0, DbCaseVolume: true));
        Assert.True(main.DbApply.CaseVolume);
    }

    // Projectile Database: Manufacturer → caliber → products, GRT's columns, header sort, diameter pre-filter.

    void AddBullet(string maker, string name, string caliber, string dia, string grain) =>
        _user.Db.Add("projectile", DbEntry.Blank("projectile").With("mname", maker).With("pname", name)
            .With("caliber", caliber).With("gdia", dia).With("gmass", grain));

    static string Show(IEnumerable<PickerRow> rows) => string.Join("|", rows.Select(r => r.IsMaker ? r.MakerText : r.Item!.Name));

    [Fact]
    public void Projectile_Tree_MakerThenCaliberThenProducts()
    {
        using var db = Db();
        AddBullet("Sierra", "SMK 175", ".308", "7.82", "175");
        AddBullet("Sierra", "SMK 107", "0.243", "6.17", "107");
        var vm = Window(db, "projectile");
        Assert.Equal("Hornady (1)|Sierra (3)", Show(vm.Rows));
        vm.Toggle(vm.Rows[1]);
        Assert.Equal("Hornady (1)|Sierra (3)|0.243 (1)|0.308 (2)", Show(vm.Rows));
        Assert.Equal((1, 1), (vm.Rows[2].Level, vm.Rows[3].Level));
        vm.Toggle(vm.Rows[3]);
        Assert.Equal("Hornady (1)|Sierra (3)|0.243 (1)|0.308 (2)|MatchKing|SMK 175", Show(vm.Rows));
        Assert.Equal(vm.Rows[3], vm.SelectedRow);
        vm.Toggle(vm.Rows[1]);
        Assert.Equal("Hornady (1)|Sierra (3)", Show(vm.Rows));
        vm.SearchText = "smk";   // a search opens every level of its hits
        Assert.Equal("Sierra (2)|0.243 (1)|SMK 107|0.308 (1)|SMK 175", Show(vm.Rows));
    }

    [Fact]
    public void Projectile_SelectCurrent_OpensItsMakerAndCaliber()
    {
        using var db = Db();
        var vm = Window(db, "projectile");
        vm.SelectCurrent("Sierra", "MatchKing", "");
        Assert.Equal("Hornady (1)|Sierra (1)|0.308 (1)|MatchKing", Show(vm.Rows));
        Assert.Equal("MatchKing", vm.Selected?.Name);
    }

    [Fact]
    public void Projectile_HeaderSort_UpThenDown_WithinTheTree()
    {
        using var db = Db();
        AddBullet("Sierra", "A heavy", ".308", "7.82", "200");
        AddBullet("Sierra", "Z light", ".308", "7.82", "110");
        var vm = Window(db, "projectile");
        vm.SearchText = "sierra";
        Assert.Equal("Sierra (3)|0.308 (3)|Z light|MatchKing|A heavy", Show(vm.Rows));   // GRT: mname, gdia, gmass
        vm.SortCommand.Execute("name");
        Assert.Equal("Sierra (3)|0.308 (3)|A heavy|MatchKing|Z light", Show(vm.Rows));
        Assert.Equal("Product name ▲", vm.Headers["name"]);
        vm.SortCommand.Execute("name");
        Assert.Equal("Sierra (3)|0.308 (3)|Z light|MatchKing|A heavy", Show(vm.Rows));
        Assert.Equal("Product name ▼", vm.Headers["name"]);
        vm.SortCommand.Execute("grain");
        Assert.Equal("Sierra (3)|0.308 (3)|Z light|MatchKing|A heavy", Show(vm.Rows));
        Assert.Equal(("Product name", "Grain ▲"), (vm.Headers["name"], vm.Headers["grain"]));
        vm.SortCommand.Execute("grain");
        Assert.Equal("Sierra (3)|0.308 (3)|A heavy|MatchKing|Z light", Show(vm.Rows));
    }

    [Fact]
    public void Projectile_DiameterPreFilter_FromTheLoad_CanBeSwitchedOff()
    {
        using var db = Db();
        AddBullet("Sierra", "Near", ".308", "7.85", "150");
        AddBullet("Sierra", "Off", ".308", "7.86", "150");
        var vm = DbPickerViewModel.Create(db, _user.Db, "projectile", new FakeDialogs(), () => UnitSet.Metric);
        vm.DiameterFilter = 7.82;
        Assert.True(vm.OnlyDiameter);
        Assert.Equal("Only projectiles with ∅ 7.82 mm (±0.03 mm)", vm.DiameterFilterText);
        vm.SearchText = "sierra";
        Assert.Equal("Sierra (2)|0.308 (2)|MatchKing|Near", Show(vm.Rows));
        vm.SearchText = "";
        Assert.Equal("Sierra (2)", Show(vm.Rows));
        Assert.Equal("4 Projectiles", vm.CountText);   // the diameter filter doesn't change GRT's table count
        vm.OnlyDiameter = false;
        Assert.Equal("Hornady (1)|Sierra (3)", Show(vm.Rows));
        Assert.Equal("4 Projectiles", vm.CountText);
    }

    [SampleFact]
    public async Task Projectile_PickFromALoad_FiltersByItsDiameter_OtherTablesNot()
    {
        using var db = Db();
        using var ws = new Workspace(new Grt.Engine.Settings(), TimeSpan.FromMilliseconds(20));
        var doc = ws.Open(Samples.First);
        var d = new FakeDialogs();
        var vm = new DocumentViewModel(ws, doc, db, _user.Db, d, a => a());
        await vm.PickCommand.ExecuteAsync(vm.Groups.Single(g => g.Def.Section == "projectile"));
        Assert.Equal(doc.GetNumber("projectile", "Dbul"), d.LastPicker!.DiameterFilter, 6);
        Assert.True(d.LastPicker.DiameterFilter > 0);
        await vm.PickCommand.ExecuteAsync(vm.Groups.Single(g => g.Def.Section == "propellant"));
        Assert.Equal(0, d.LastPicker!.DiameterFilter);
        Assert.Equal(0, Window(db, "projectile").DiameterFilter);   // the standalone window lists everything
    }

    // Propellant Database: the burn rate chart and the description; a described propellant shows it on apply.

    [Fact]
    public void Selecting_ShowsTheDescription()
    {
        using var db = Db();
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "Slow")
            .With("descr", "Temperature stable."));
        var vm = Window(db, "propellant");
        vm.SearchText = "slow";
        vm.SelectedRow = vm.Rows.First(r => r.Item != null);
        Assert.Equal("Temperature stable.", vm.Description);
        vm.SelectedRow = null;
        Assert.Equal("", vm.Description);
    }

    [Fact]
    public async Task Apply_DescribedPropellant_ShowsItsDescriptionFirst()
    {
        using var db = Db();
        var d = new FakeDialogs();
        var described = _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "Slow")
            .With("descr", "Temperature stable."));
        var doc = LoadDocument.CreateEmpty();
        await DbPickerViewModel.ApplyAsync(db, d, "propellant", new DbItem(0, "Mine", "Slow", "", "", described), doc);
        Assert.Equal("Temperature stable.", Assert.Single(d.Infos));
        Assert.Equal("Slow", doc.Get("propellant", "pname"));
        await DbPickerViewModel.ApplyAsync(db, d, "propellant", db.Search("propellant", "h4831").Single(), doc);
        Assert.Single(d.Infos);
    }

    // Polish: group delete / export, header sort on every table.

    [Fact]
    public async Task GroupRow_DeletesItsUserEntries_AfterGrtsQuestion()
    {
        using var db = Db();
        AddBullet("Sierra", "SMK 175", ".308", "7.82", "175");
        AddBullet("Sierra", "SMK 155", ".308", "7.82", "155");
        AddBullet("Sierra", "SMK 107", "0.243", "6.17", "107");
        AddBullet("Nosler", "Partition", ".308", "7.82", "180");
        var d = new FakeDialogs();
        var vm = Window(db, "projectile", d);
        vm.SelectedRow = vm.Rows.Single(r => r.MakerText == "Hornady (1)");
        Assert.False(vm.DeleteCommand.CanExecute(null));   // no user entries in the group: nothing to delete
        Assert.False(vm.ExportSelectedCommand.CanExecute(null));
        vm.Toggle(vm.Rows.Single(r => r.MakerText == "Sierra (4)"));
        vm.SelectedRow = vm.Rows.Single(r => r.MakerText == "0.308 (3)");
        Assert.True(vm.DeleteCommand.CanExecute(null));
        await vm.DeleteCommand.ExecuteAsync(null);   // answered Cancel
        Assert.Equal("Delete the group \"Sierra 0.308\"? Your own entries listed in it (2) are deleted; the entries of Gordon's Reloading Tool stay.",
            Assert.Single(d.Asked));   // Says what goes (2 of the 3 listed are the user's)
        Assert.Equal(4, _user.Db.Entries("projectile").Count);
        d.Confirms.Enqueue(true);
        vm.SelectedRow = vm.Rows.Single(r => r.MakerText == "0.308 (3)");
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(["SMK 107", "Partition"], _user.Db.Entries("projectile").Select(e => e.Get("pname")).Order().Reverse());
        Assert.Contains(vm.Rows, r => r.MakerText == "0.308 (1)");   // GRT's own MatchKing stays
    }

    [Fact]
    public async Task GroupRow_ExportsItsUserEntries()
    {
        using var db = Db();
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Hodgdon").With("pname", "Mine"));
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Vihtavuori").With("pname", "N140"));
        var file = Path.Combine(_tmp, "group.xml");
        var d = new FakeDialogs();
        d.UserFileSaves.Enqueue(file);
        var vm = Window(db, "propellant", d);
        vm.SelectedRow = vm.Rows.Single(r => r.MakerText == "Hodgdon (3)");
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        Assert.Equal(["Mine"], UserDbFile.Read(file).Select(e => e.Entry.Get("pname")));
    }

    [Fact]
    public void Caliber_AndPropellant_SortByHeader()
    {
        using var db = Db();
        var c = Window(db, "caliber");
        Assert.Equal(["308 Win", "6.5 Creedmoor"], c.Rows.Select(r => r.Item!.Name));
        c.SortCommand.Execute("name");
        c.SortCommand.Execute("name");
        Assert.Equal(["6.5 Creedmoor", "308 Win"], c.Rows.Select(r => r.Item!.Name));
        Assert.Equal("Name ▼", c.Headers["name"]);
        var p = Window(db, "propellant");
        p.SearchText = "hodgdon";
        p.SortCommand.Execute("name");
        p.SortCommand.Execute("name");
        Assert.Equal("Hodgdon (2)|H4831|H4350", Show(p.Rows));
    }

    // The window

    static DbWindow Show(DbPickerViewModel vm)
    {
        var w = new DbWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    static IEnumerable<Grid> RowGrids(DbWindow w, string kind) =>
        w.FindControl<ListBox>("List")!.GetVisualDescendants().OfType<Grid>().Where(g => g.Classes.Contains(kind));

    /// <summary>Each database window opens with the cursor in its search field, also when
    /// it opens at the load's current entry (which is still selected).</summary>
    [AvaloniaFact]
    public void Opens_WithTheCursorInTheSearchField()
    {
        using var db = Db();
        foreach (var table in new[] { "caliber", "projectile", "propellant" })
        {
            var vm = Window(db, table);
            var first = vm.Rows.FirstOrDefault(r => !r.IsMaker) ?? vm.Rows.First();
            vm.SelectedRow = first;
            var w = Show(vm);
            var box = w.FindControl<TextBox>("SearchBox")!;
            Assert.True(box.IsFocused, table);
            Assert.Same(box, TopLevel.GetTopLevel(w)!.FocusManager!.GetFocusedElement());
            Assert.Same(first, vm.SelectedRow);
            w.Close();
        }
    }

    /// <summary>Opened from a filled load section that finds its entry, the picker focuses
    /// that entry as before; with similar ones (Show similar) the first is selected and has the focus; with no match, or from an
    /// empty section, the cursor is in the search field.</summary>
    [AvaloniaFact]
    public void Picker_FromAFilledLoad_FocusesTheMatch_ElseTheSearchField()
    {
        using var db = Db();
        DbPickerViewModel Picker() => DbPickerViewModel.Create(db, _user.Db, "propellant", new FakeDialogs(), () => UnitSet.Metric);
        IInputElement? Focused(DbWindow w) => TopLevel.GetTopLevel(w)!.FocusManager!.GetFocusedElement();

        var direct = Picker();
        direct.SelectCurrent("Hodgdon", "H4350", "");
        var w = Show(direct);
        Assert.Equal("H4350", direct.SelectedRow?.Item?.Name);
        var row = w.FindControl<ListBox>("List")!.ContainerFromItem(direct.SelectedRow!);
        Assert.NotNull(row);
        Assert.Same(row, Focused(w));
        w.Close();

        var near = Picker();
        near.SearchSimilar("H4");
        w = Show(near);
        var similar = near.Rows.First(r => !r.IsMaker);
        Assert.Equal("H4350", similar.Item?.Name);
        Assert.Same(w.FindControl<ListBox>("List")!.ContainerFromItem(similar), Focused(w));
        Assert.Same(similar, near.SelectedRow);
        var next = near.Rows.Where(r => !r.IsMaker).ElementAt(1);
        w.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(next, near.SelectedRow);   // Down goes on to the second similar entry; the first is not skipped
        w.Close();

        foreach (var setUp in new Action<DbPickerViewModel>[]
                 {
                     _ => { },                                   // empty load section
                     p => p.SelectCurrent("Hodgdon", "Nope", ""),  // filled, but not in the database
                     p => p.SearchSimilar("zzz"),                // Show similar finds nothing
                 })
        {
            var p = Picker();
            setUp(p);
            w = Show(p);
            Assert.Same(w.FindControl<TextBox>("SearchBox"), Focused(w));
            w.Close();
        }
    }

    /// <summary>Typing in the search box doesn't re-read and rebuild the whole list on every key; the search runs
    /// once the typing pauses (about a quarter second).</summary>
    [AvaloniaFact]
    public void Search_WaitsForAPauseInTheTyping()
    {
        using var db = Db();
        var vm = Window(db, "projectile");
        var w = Show(vm);
        var box = w.FindControl<TextBox>("SearchBox")!;
        box.Text = "m";
        Dispatcher.UIThread.RunJobs();
        box.Text = "matchking";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("", vm.SearchText);   // not yet: still typing
        var until = DateTime.UtcNow.AddSeconds(5);
        while (vm.SearchText != "matchking" && DateTime.UtcNow < until)
        {
            Thread.Sleep(20);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.Equal("matchking", vm.SearchText);
        Assert.Equal("MatchKing", Assert.Single(vm.Results).Name);
        vm.SearchText = "eld";   // a search set by the program still shows in the box
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("eld", box.Text);
        w.Close();
    }

    /// <summary>The caliber and projectile list headers have drag handles between the
    /// columns; the rows follow the header and the widths are kept for the next start (GRT's WinListColumnWidths).</summary>
    [AvaloniaTheory]
    [InlineData("caliber", "CaliberHeaders", "caliberCols")]
    [InlineData("projectile", "ProjectileHeaders", "bulletCols")]
    [InlineData("propellant", "PropellantHeaders", "plainCols")]
    public void ListColumns_CanBeDragged_RowsFollow_WidthsKept(string table, string headers, string rows)
    {
        DbColumnPrefs.Clear();
        using var db = Db();
        var vm = Window(db, table);
        if (table != "caliber") foreach (var maker in vm.Rows.Where(r => r.IsMaker).ToList()) vm.Toggle(maker);
        var w = Show(vm);
        var header = w.FindControl<Grid>(headers)!;
        var handles = header.Children.OfType<Border>().ToList();
        Assert.Equal(header.ColumnDefinitions.Count - 2, handles.Count);   // right of every column after the user mark, not the filler
        Assert.NotEmpty(RowGrids(w, rows));

        var last = header.ColumnDefinitions.Count - 2;   // the last column before the filler
        header.ColumnDefinitions[last].Width = new GridLength(150);   // what a drag on a handle does
        Dispatcher.UIThread.RunJobs();
        Assert.All(RowGrids(w, rows), g => Assert.Equal(150, g.ColumnDefinitions[last].Width.Value));
        var saved = DbColumnPrefs.Get(table);
        Assert.NotNull(saved);
        Assert.Equal("150", saved!.Split(',')[last]);
        w.Close();

        var again = Show(Window(db, table));   // the next window opens at the kept widths
        Assert.Equal(150, again.FindControl<Grid>(headers)!.ColumnDefinitions[last].Width.Value);
        again.Close();
        DbColumnPrefs.Clear();
    }

    /// <summary>The projectile window has only the selected entry's values on the right, no drawing or picture, so its
    /// list starts wider (7:3) than the caliber and propellant windows' (3:2); a divider the user moved is kept per table.</summary>
    [AvaloniaTheory]
    [InlineData("projectile", 0.7)]
    [InlineData("caliber", 0.6)]
    [InlineData("propellant", 0.6)]
    public void ListPane_StartsAtItsTablesShare_AndAMovedDividerIsKept(string table, double share)
    {
        DbColumnPrefs.Clear();
        using var db = Db();
        var w = Show(Window(db, table));
        var split = w.FindControl<Grid>("Split")!;
        double Share(Grid g) => g.ColumnDefinitions[0].ActualWidth / (g.ColumnDefinitions[0].ActualWidth + g.ColumnDefinitions[2].ActualWidth);
        Assert.Equal(share, Share(split), 2);
        w.Close();

        DbColumnPrefs.Set(table + ".split", "1*,1*");   // what a drag on the divider keeps
        var again = Show(Window(db, table));
        Assert.Equal(0.5, Share(again.FindControl<Grid>("Split")!), 2);
        again.Close();
        DbColumnPrefs.Clear();
    }

    /// <summary>Each database window opens at the size it last had (GRT's CaliberWin/ProjectileWin/
    /// PropellantWin Width and Height), kept per table in the session; the other tables keep their own.</summary>
    [AvaloniaTheory]
    [InlineData("caliber", "projectile")]
    [InlineData("projectile", "propellant")]
    [InlineData("propellant", "caliber")]
    public void WindowSize_IsKeptPerTable(string table, string other)
    {
        KeptWindowSize.Enabled = true;
        DbColumnPrefs.Clear();
        using var db = Db();
        var w = Show(Window(db, table));
        var start = w.ClientSize;
        w.Width = 900;
        w.Height = 500;
        Dispatcher.UIThread.RunJobs();
        w.Close();
        Assert.Equal("900,500", DbColumnPrefs.Get(table + ".size"));

        var again = Show(Window(db, table));
        Assert.Equal(new Size(900, 500), again.ClientSize);
        again.Close();
        var fresh = Show(Window(db, other));
        Assert.Equal(start, fresh.ClientSize);
        fresh.Close();
        KeptWindowSize.Enabled = false;
        DbColumnPrefs.Clear();
    }

    /// <summary>A kept size too small to use (a hand-edited session) opens at the default instead.</summary>
    [AvaloniaFact]
    public void WindowSize_TooSmall_OpensAtTheDefault()
    {
        KeptWindowSize.Enabled = true;
        DbColumnPrefs.Clear();
        using var db = Db();
        var w = Show(Window(db, "caliber"));
        var start = w.ClientSize;
        w.Close();
        DbColumnPrefs.Set("caliber.size", "40,30");
        var again = Show(Window(db, "caliber"));
        Assert.Equal(start, again.ClientSize);
        again.Close();
        KeptWindowSize.Enabled = false;
        DbColumnPrefs.Clear();
    }

    /// <summary>Dragging a column's right border changes only that column; the
    /// name column keeps its width and the columns to the right move over; the last column has a handle too.</summary>
    [AvaloniaTheory]
    [InlineData("caliber", "CaliberHeaders", 3)]
    [InlineData("projectile", "ProjectileHeaders", 2)]
    [InlineData("propellant", "PropellantHeaders", 2)]
    public void ColumnDrag_ChangesOnlyTheColumnLeftOfTheBorder(string table, string headers, int col)
    {
        DbColumnPrefs.Clear();
        using var db = Db();
        var w = Show(Window(db, table));
        var header = w.FindControl<Grid>(headers)!;
        var before = header.ColumnDefinitions.Select(c => c.ActualWidth).ToList();
        var edge = header.TranslatePoint(new Point(before.Take(col + 1).Sum() - 2, header.Bounds.Height / 2), w)!.Value;
        w.MouseDown(edge, MouseButton.Left);
        w.MouseMove(edge + new Point(-20, 0));
        w.MouseUp(edge + new Point(-20, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        var after = header.ColumnDefinitions.Select(c => c.ActualWidth).ToList();
        for (int i = 0; i < before.Count - 1; i++)   // the empty last column takes up the change
            Assert.True(Math.Abs(after[i] - (i == col ? before[i] - 20 : before[i])) < 1,
                $"column {i}: {before[i]} -> {after[i]}");
        w.Close();
        DbColumnPrefs.Clear();
    }

    /// <summary>The propellant list has GRT's field names as headers, and a click sorts.</summary>
    [AvaloniaFact]
    public void PropellantList_HasHeaders()
    {
        using var db = Db();
        var vm = Window(db, "propellant");
        var w = Show(vm);
        var buttons = w.FindControl<Grid>("PropellantHeaders")!.Children.OfType<Button>().ToList();
        Assert.Equal(["Product name", "Date/Lot/ID"], buttons.Select(b => b.Content as string));
        buttons[1].Command!.Execute("lot");
        Assert.Equal("Date/Lot/ID ▲", vm.Headers["lot"]);
        w.Close();
        foreach (var t in new[] { "caliber", "projectile" })
        {
            var other = Show(Window(db, t));
            Assert.False(other.FindControl<Grid>("PropellantHeaders")!.IsEffectivelyVisible);
            other.Close();
        }
    }

    /// <summary>Every header column starts where its rows' column does, left and right of the stretching one.</summary>
    [AvaloniaTheory]
    [InlineData("caliber", "CaliberHeaders", "caliberCols")]
    [InlineData("projectile", "ProjectileHeaders", "bulletCols")]
    [InlineData("propellant", "PropellantHeaders", "plainCols")]
    public void ListHeaders_LineUpWithTheRows(string table, string headers, string rows)
    {
        DbColumnPrefs.Clear();
        using var db = Db();
        var vm = Window(db, table);
        while (vm.Rows.FirstOrDefault(r => r.IsMaker && !r.IsExpanded) is { } closed) vm.Toggle(closed);
        var w = Show(vm);
        var header = w.FindControl<Grid>(headers)!;
        var row = RowGrids(w, rows).First(g => g.IsEffectivelyVisible);
        for (int i = 1; i < header.ColumnDefinitions.Count; i++)
        {
            double X(Grid g) => g.TranslatePoint(new Point(g.ColumnDefinitions.Take(i).Sum(c => c.ActualWidth), 0), w)!.Value.X;
            Assert.True(Math.Abs(X(header) - X(row)) < 1, $"column {i}: header {X(header)}, row {X(row)}");
        }
        w.Close();
    }

    /// <summary>Columns wider than the list pane scroll sideways instead of being cut off
    /// at its edge; the header follows the rows, and the name column keeps its room.</summary>
    [AvaloniaTheory]
    [InlineData("caliber", "CaliberHeaders", "caliberCols")]
    [InlineData("projectile", "ProjectileHeaders", "bulletCols")]
    public void ListColumns_WiderThanThePane_ScrollSideways_WithTheHeader(string table, string headers, string rows)
    {
        DbColumnPrefs.Clear();
        using var db = Db();
        var vm = Window(db, table);
        while (vm.Rows.FirstOrDefault(r => r.IsMaker && !r.IsExpanded) is { } closed) vm.Toggle(closed);
        var w = new DbWindow { DataContext = vm, Width = 760, Height = 500 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var scroll = Assert.IsType<ScrollViewer>(w.FindControl<ListBox>("List")!.Scroll);
        Assert.True(scroll.Extent.Width > scroll.Viewport.Width + 1, $"extent {scroll.Extent.Width}, viewport {scroll.Viewport.Width}");
        scroll.Offset = new Vector(scroll.Extent.Width - scroll.Viewport.Width, 0);
        Dispatcher.UIThread.RunJobs();
        var header = w.FindControl<Grid>(headers)!;
        var row = RowGrids(w, rows).First(g => g.IsEffectivelyVisible);
        Assert.True(row.ColumnDefinitions[table == "caliber" ? 2 : 1].ActualWidth >= 149);
        double X(Grid g, int i) => g.TranslatePoint(new Point(g.ColumnDefinitions.Take(i).Sum(c => c.ActualWidth), 0), w)!.Value.X;
        for (int i = 1; i < header.ColumnDefinitions.Count; i++)
            Assert.True(Math.Abs(X(header, i) - X(row, i)) < 1, $"column {i}: header {X(header, i)}, row {X(row, i)}");
        var right = scroll.TranslatePoint(new Point(scroll.Viewport.Width, 0), w)!.Value.X;
        Assert.True(X(row, header.ColumnDefinitions.Count - 1) <= right + 1, "the last column comes into view");
        w.Close();
    }

    /// <summary>Each header's text fits its column ("Datasheet" was cut to "Datash…"), and
    /// a cell's text keeps a gap before the next column and ends in "…" instead of running into it.</summary>
    [AvaloniaTheory]
    [InlineData("caliber", "CaliberHeaders", "caliberCols")]
    [InlineData("projectile", "ProjectileHeaders", "bulletCols")]
    public void ListHeaders_FitTheirText_AndCellsKeepAGap(string table, string headers, string rows)
    {
        DbColumnPrefs.Clear();
        using var db = Db();
        var vm = Window(db, table);
        while (vm.Rows.FirstOrDefault(r => r.IsMaker && !r.IsExpanded) is { } closed) vm.Toggle(closed);
        var w = Show(vm);
        var header = w.FindControl<Grid>(headers)!;
        foreach (var cell in header.Children.Where(c => c is TextBlock or Button))
        {
            var width = cell.Bounds.Width;
            cell.Measure(Size.Infinity);
            Assert.True(cell.DesiredSize.Width <= width + 0.5, $"{(cell as TextBlock)?.Text ?? (cell as Button)?.Content}: {cell.DesiredSize.Width} > {width}");
        }
        Assert.Null(DbColumnPrefs.Get(table));   // the fit is not kept as the user's widths
        Assert.All(RowGrids(w, rows).SelectMany(g => g.Children.OfType<TextBlock>()), t =>
        {
            Assert.Equal(TextTrimming.CharacterEllipsis, t.TextTrimming);
            Assert.True(t.Margin.Right >= 6);
        });
        w.Close();
    }

    /// <summary>The propellant details show GRT's units (kJ/kg, kg/m³) and their names in full.</summary>
    [AvaloniaFact]
    public void PropellantDetails_ShowUnits_AndWholeNames()
    {
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "Units")
            .With("Qex", "4000").With("pc", "1600"));
        using var db = Db();
        var vm = Window(db, "propellant");
        vm.SearchText = "units";
        vm.SelectedRow = vm.Rows.First(r => r.Item != null);
        Assert.Contains(vm.DetailRows, r => r.Value == "4000 kJ/kg");
        Assert.Contains(vm.DetailRows, r => r.Value == "1600 kg/m³");
        Assert.Contains(vm.DetailRows, r => r.Value == "0 °C");
        var w = Show(vm);
        var labels = w.FindControl<ListBox>("DetailList")!.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("derived") && t.IsEffectivelyVisible).ToList();
        Assert.Contains(labels, t => t.Text!.Contains("(Qex)"));
        foreach (var t in labels)
        {
            var width = t.Bounds.Width;
            t.Measure(Size.Infinity);
            Assert.True(t.DesiredSize.Width - t.Margin.Right <= width + 0.5, $"{t.Text}: {t.DesiredSize.Width} > {width}");
        }
        w.Close();
    }

    /// <summary>A kept width list that doesn't fit the columns (an older build, a hand edit) is ignored.</summary>
    [AvaloniaFact]
    public void ListColumns_ABadKeptListIsIgnored()
    {
        DbColumnPrefs.Clear();
        DbColumnPrefs.Load(new Dictionary<string, string> { ["caliber"] = "4,70,*", ["projectile"] = "x,y", ["other"] = "4,-5" });
        Assert.Null(DbColumnPrefs.Get("projectile"));
        Assert.Null(DbColumnPrefs.Get("other"));
        using var db = Db();
        var w = Show(Window(db, "caliber"));
        Assert.Equal(90, w.FindControl<Grid>("CaliberHeaders")!.ColumnDefinitions[3].Width.Value);
        w.Close();
        DbColumnPrefs.Clear();
    }

    [AvaloniaFact]
    public void Standalone_ShowsClose_NotApply_AndTheF1Link()
    {
        using var db = Db();
        var w = Show(Window(db, "propellant"));
        Assert.True(w.FindControl<Button>("CloseButton")!.IsEffectivelyVisible);
        Assert.False(w.FindControl<Button>("ApplyButton")!.IsEffectivelyVisible);
        Assert.Equal("Help: press F1 or click here", w.FindControl<TextBlock>("HelpLink")!.Text);
        Assert.Equal("2 Propellants", w.FindControl<TextBlock>("Count")!.Text);
        Assert.Equal("Propellant Database", w.Title);
        Assert.Equal("doku:dbpropellant", Help.Topic(w));
        w.Close();
    }

    /// <summary>Calibers are edited only in the Cartridge Designer, so their window has no Edit of its own; the other
    /// databases keep it.</summary>
    [AvaloniaFact]
    public void Caliber_HasNoEdit_TheDesignerEdits_OtherTablesKeepIt()
    {
        using var db = Db();
        var vm = Window(db, "caliber");
        var w = Show(vm);
        Assert.False(vm.HasEdit);
        Assert.False(w.FindControl<Button>("EditButton")!.IsEffectivelyVisible);
        Assert.True(w.FindControl<Button>("DesignButton")!.IsEffectivelyVisible);
        w.Close();
        var p = Window(db, "propellant");
        var pw = Show(p);
        Assert.True(p.HasEdit);
        Assert.True(pw.FindControl<Button>("EditButton")!.IsEffectivelyVisible);
        pw.Close();
    }

    [AvaloniaFact]
    public void Caliber_ShowsTheDrawingPane_InTheDetails()
    {
        using var db = Db();
        var vm = Window(db, "caliber");
        var w = Show(vm);
        var drawing = w.FindControl<CartridgeDrawingView>("Drawing")!;
        Assert.True(drawing.IsEffectivelyVisible);
        vm.SelectedRow = vm.Rows.First(r => r.Item?.Name == "308 Win");
        Dispatcher.UIThread.RunJobs();
        Assert.Same(vm.Drawing, drawing.Document);
        Assert.Equal(UnitSet.Metric, drawing.Units);
        w.Close();
        var p = Show(Window(db, "propellant"));
        Assert.False(p.FindControl<CartridgeDrawingView>("Drawing")!.IsEffectivelyVisible);
        p.Close();
    }

    // GRT's caliber view pane (cdiaTabs): Cartridge | Chamber; the chamber values in the
    // CaliberEditWin Chamber tab's groups, only the ones set.
    [Fact]
    public void Caliber_ChamberView_ListsTheChamberValues_InGrtsGroups()
    {
        using var db = Db();
        _user.Db.Add("caliber", db.Entry("caliber", 1).With("cipname", "308 Chamber").With("c_L3", "51.2").With("c_R", "12.01"));
        var vm = Window(db, "caliber");
        Assert.Equal((0, DrawingKind.Cartridge), (vm.DrawingIndex, vm.DrawingKind));
        vm.SelectedRow = vm.Rows.First(r => r.Item?.Name == "308 Chamber");
        var cartridge = vm.DetailRows;
        Assert.DoesNotContain(cartridge, r => r.IsGroup);
        vm.DrawingIndex = 1;
        Assert.Equal(DrawingKind.ChamberPanel, vm.DrawingKind);   // RenderCaliber_Chamber, not the designer's CAD view
        Assert.Equal(
            [("Lengths", ""), ("L3", "51.20 mm"), ("Breech", ""), ("R", "12.01 mm"), ("Grooves", ""), ("Q", "48.150 mm²")],
            vm.DetailRows.Select(r => (r.IsGroup ? StripGroup(r.Label) : r.Label, r.Value)));
        Assert.Equal(["c_L3", "c_R", "c_Q"], vm.DetailRows.Where(r => !r.IsGroup).Select(r => r.Column));
        vm.DrawingIndex = 0;
        Assert.Equal(cartridge, vm.DetailRows);

        vm.DrawingIndex = 1;
        _user.Db.Add("caliber", DbEntry.Blank("caliber").With("cipname", "Bare"));
        vm.SelectedRow = vm.Rows.First(r => r.Item?.Name == "Bare");
        Assert.Empty(vm.DetailRows);   // no chamber data: the drawing shows Drawing_NoChamber
        Assert.Equal(1, vm.DrawingIndex);   // the view stays on the chamber, as GRT's tab does
    }

    static string StripGroup(string label) => label switch
    {
        _ when label == Strings.Get("Cd_G_Lengths") => "Lengths",
        _ when label == Strings.Get("Cd_G_Breech") => "Breech",
        _ when label == Strings.Get("Cd_G_Grooves") => "Grooves",
        _ => label,
    };

    [Fact]
    public void Caliber_ChamberView_LinksTheRowsAndTheDimensions()
    {
        using var db = Db();
        _user.Db.Add("caliber", db.Entry("caliber", 1).With("cipname", "308 Chamber").With("c_L3", "51.2"));
        var vm = Window(db, "caliber");
        vm.SelectedRow = vm.Rows.First(r => r.Item?.Name == "308 Chamber");
        vm.DrawingIndex = 1;
        Assert.Null(vm.SelectedColumn);
        var row = vm.SelectColumn("c_L3");
        Assert.Equal("c_L3", row?.Column);
        Assert.Same(row, vm.SelectedDetail);
        Assert.Equal("c_L3", vm.SelectedColumn);
        Assert.Null(vm.SelectColumn("c_G1"));   // not set: no row
        vm.SelectedDetail = vm.DetailRows.Single(r => r.Column == "c_Q");
        Assert.Equal("c_Q", vm.SelectedColumn);
        vm.DrawingIndex = 0;
        Assert.Null(vm.SelectedColumn);
        Assert.Null(vm.SelectedDetail);
    }

    [Fact]
    public void DesignCaliber_InTheChamberView_OpensTheDesignerOnTheChamber()
    {
        using var db = Db();
        var d = new FakeDialogs();
        var vm = Window(db, "caliber", d);
        vm.SelectedRow = vm.Rows.First(r => r.Item?.Name == "308 Win");
        vm.DesignCaliber!(vm.Selected);
        Assert.Equal((0, 2), (d.CartridgeDesigners[0].Vm.TabIndex, d.CartridgeDesigners[0].Vm.DrawingIndex));
        vm.DrawingIndex = 1;
        vm.DesignCaliber!(null);   // GRT: New follows the view too
        Assert.Equal(2, d.CartridgeDesigners[1].Vm.TabIndex);
        Assert.Equal(DrawingKind.Chamber, d.CartridgeDesigners[1].Vm.Drawing);   // The Chamber tab shows the chamber
    }

    [AvaloniaFact]
    public void Caliber_DrawingTabs_SwitchTheDrawing_AndAClickedDimensionSelectsItsRow()
    {
        using var db = Db();
        _user.Db.Add("caliber", db.Entry("caliber", 1).With("cipname", "308 Chamber").With("c_L3", "51.2"));
        var vm = Window(db, "caliber");
        var w = Show(vm);
        var tabs = w.FindControl<TabStrip>("DrawingTabs")!;
        var drawing = w.FindControl<CartridgeDrawingView>("Drawing")!;
        Assert.True(tabs.IsEffectivelyVisible);
        vm.SelectedRow = vm.Rows.First(r => r.Item?.Name == "308 Chamber");
        tabs.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((1, DrawingKind.ChamberPanel), (vm.DrawingIndex, drawing.Kind));
        var list = w.FindControl<ListBox>("DetailList")!;
        list.SelectedItem = vm.DetailRows.Single(r => r.Column == "c_L3");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("c_L3", drawing.SelectedColumn);
        w.OnDimensionClicked(drawing, "c_Q");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("c_Q", ((DetailRow)list.SelectedItem!).Column);
        w.Close();
        var p = Show(Window(db, "propellant"));
        Assert.False(p.FindControl<TabStrip>("DrawingTabs")!.IsEffectivelyVisible);
        p.Close();
    }

    [AvaloniaFact]
    public void Projectile_ShowsGrtsSortableColumns_AndThePreFilterOnlyFromALoad()
    {
        using var db = Db();
        var vm = Window(db, "projectile");
        vm.SearchText = "matchking";
        var w = Show(vm);
        var headers = w.FindControl<Control>("ProjectileHeaders")!;
        Assert.True(headers.IsEffectivelyVisible);
        Assert.False(w.FindControl<CheckBox>("DiameterFilter")!.IsEffectivelyVisible);
        var texts = w.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("0.462", texts);
        Assert.Contains("MSB1", texts);
        Assert.Contains("168.0", texts);
        var name = w.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "MatchKing" && t.IsEffectivelyVisible);
        Assert.True(name.Bounds.Width >= 120, $"the product name gets {name.Bounds.Width} px at the window's size");
        Assert.True(w.FindControl<Control>("ListPane")!.ClipToBounds);   // the wide header stays out of the details
        var grain = w.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Grain");
        grain.Command!.Execute(grain.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Grain ▲", grain.Content);
        w.Close();
        var picker = DbPickerViewModel.Create(db, _user.Db, "projectile", new FakeDialogs(), () => UnitSet.Metric);
        picker.DiameterFilter = 7.82;
        var p = Show(picker);
        Assert.True(p.FindControl<CheckBox>("DiameterFilter")!.IsEffectivelyVisible);
        p.Close();
        var c = Show(Window(db, "caliber"));
        Assert.False(c.FindControl<Control>("ProjectileHeaders")!.IsEffectivelyVisible);
        var org = c.FindControl<Control>("CaliberHeaders")!.GetVisualDescendants().OfType<Button>()
            .Single(b => (string?)b.CommandParameter == "org");
        org.Command!.Execute(org.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.EndsWith(" ▲", (string)org.Content!);
        c.Close();
    }

    [AvaloniaFact]
    public void Propellant_ShowsTheBurnRateChart_AndTheDescription()
    {
        using var db = Db();
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "Slow")
            .With("descr", "Temperature stable."));
        var vm = Window(db, "propellant");
        vm.SearchText = "slow";
        var w = Show(vm);
        var chart = w.FindControl<PropellantChartView>("PropellantChart")!;
        Assert.True(chart.IsEffectivelyVisible);
        Assert.False(w.FindControl<CartridgeDrawingView>("Drawing")!.IsEffectivelyVisible);
        vm.SelectedRow = vm.Rows.First(r => r.Item != null);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(vm.Details!.Document, chart.Document);
        Assert.Equal("Temperature stable.", w.FindControl<TextBlock>("Description")!.Text);
        Assert.Equal(2, Grid.GetRow(w.FindControl<ScrollViewer>("Details")!));   // the values below the chart
        w.Close();
        var p = Show(Window(db, "projectile"));
        Assert.False(p.FindControl<PropellantChartView>("PropellantChart")!.IsEffectivelyVisible);
        Assert.Equal(0, Grid.GetRow(p.FindControl<ScrollViewer>("Details")!));   // no picture: the values fill the pane
        p.Close();
    }

    /// <summary>In a short window the burn rate chart (or the caliber drawing) stays above the
    /// values: the values start below it instead of being drawn over by it, and its tabs stay in the pane.</summary>
    [AvaloniaTheory]
    [InlineData("propellant", "PropellantTabs", "PropellantChart")]
    [InlineData("caliber", "DrawingTabs", "Drawing")]
    public void ShortWindow_KeepsTheChartAboveTheValues(string table, string tabsName, string chartName)
    {
        using var db = Db();
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "Slow"));
        var vm = Window(db, table);
        if (table == "propellant") vm.SearchText = "slow";
        var w = new DbWindow { DataContext = vm, Height = 470 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        vm.SelectedRow = vm.Rows.First(r => r.Item != null);
        Dispatcher.UIThread.RunJobs();
        var details = w.FindControl<ScrollViewer>("Details")!;
        var chart = w.FindControl<Control>(chartName)!;
        var tabs = w.FindControl<Control>(tabsName)!;
        var pane = (Control)details.Parent!;
        double Top(Control c) => c.TranslatePoint(new Point(0, 0), w)!.Value.Y;
        Assert.True(Top(chart) + chart.Bounds.Height <= Top(details) + 0.5,
            $"chart bottom {Top(chart) + chart.Bounds.Height} runs into the values at {Top(details)}");
        Assert.True(Top(tabs) >= Top(pane) - 0.5, $"tabs at {Top(tabs)} sit above the pane at {Top(pane)}");
        Assert.True(details.Bounds.Height > 0);
        w.Close();
    }

    [AvaloniaFact]
    public void Picker_ShowsApplyAndCancel()
    {
        using var db = Db();
        var w = Show(DbPickerViewModel.Create(db, _user.Db, "propellant", new FakeDialogs(), () => UnitSet.Metric));
        Assert.False(w.FindControl<Button>("CloseButton")!.IsEffectivelyVisible);
        Assert.True(w.FindControl<Button>("ApplyButton")!.IsEffectivelyVisible);
        Assert.Equal("Use in the load", w.FindControl<Button>("ApplyButton")!.Content);
        w.Close();
    }

    [AvaloniaFact]
    public void Closing_StopsFollowingTheUserFile()
    {
        using var db = Db();
        var vm = Window(db, "propellant");
        vm.Tab = 1;
        var w = Show(vm);
        w.Close();
        _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", "M").With("pname", "After close"));
        Assert.Empty(vm.Results);
    }

    [AvaloniaFact]
    public void Standalone_DesignRequest_OpensTheDesigner_AndStaysOpen()
    {
        using var db = Db();
        var d = new FakeDialogs();
        var vm = Window(db, "caliber", d);
        var w = Show(vm);
        vm.SelectedRow = vm.Rows.First(r => r.Item != null);
        vm.DesignCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(d.CartridgeDesigners);
        Assert.True(w.IsVisible);
        w.Close();
    }

    /// <summary>With GRT_CAPTURE_DIR set, writes each database window as a PNG.</summary>
    [AvaloniaFact]
    public void Capture_DbWindows_WhenAsked()
    {
        if (Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR") is not { Length: > 0 } dir) return;
        using var db = File.Exists(Path.Combine(Samples.Root, "GordonsReloadingTool.db")) && Grt.DbCodec.GrtKey.HasGrtPassphrase
            ? ReloadingDb.Open(Path.Combine(Samples.Root, "GordonsReloadingTool.db")) : Db();
        foreach (var (table, search) in new[] { ("caliber", "308 win"), ("projectile", "sierra 168"), ("propellant", "h4831") })
        {
            var vm = Window(db, table);
            vm.SearchText = search;
            vm.SelectedRow = vm.Rows.FirstOrDefault(r => r.Item != null);
            var w = Show(vm);
            w.CaptureRenderedFrame()!.Save(Path.Combine(dir, $"grtmultiplatform-db-{table}.png"), PngBitmapEncoderOptions.Default);
            w.Close();
        }
    }
}
