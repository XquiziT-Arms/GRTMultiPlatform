// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public sealed class CartridgeDesignerViewModelTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly TempUserDb _user = new();
    readonly FakeDialogs _d = new();
    readonly string _tmp = Directory.CreateTempSubdirectory("grtcd-").FullName;

    public void Dispose()
    {
        _ws.Dispose();
        _noDb.Dispose();
        _user.Dispose();
        Directory.Delete(_tmp, recursive: true);
    }

    static void Inline(Action a) => a();

    static UserEntry Caliber(string name = "8 x 57 IS") =>
        DbEntry.Blank("caliber").With("cipname", name).With("L3", "57.00").With("P1", "11.94").With("H2", "9.08")
            .With("c_H2", "9.12").With("Pmax", "3900");

    CartridgeDesignerViewModel Vm(CaliberDesign design, Func<UnitSet>? units = null) =>
        new(design, _d, units ?? (() => UnitSet.Metric), _user.Db, _noDb);

    CartridgeDesignerViewModel UserVm(string name = "8 x 57 IS")
    {
        var entry = _user.Db.Add("caliber", Caliber(name));
        return CartridgeDesignerViewModel.ForDb(new DbItem(0, "", name, "", name, entry), _noDb, _user.Db, _d, () => UnitSet.Metric);
    }

    static CaliberRowViewModel Row(CartridgeDesignerViewModel vm, string column) =>
        vm.GeneralRows.Concat(vm.CartridgeRows).Concat(vm.ChamberRows).Single(r => r.Field?.Column == column);

    // ---- rows ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Rows_GroupedPerTab_GeneralLabelled_OthersBySymbol()
    {
        var vm = Vm(new CaliberDesign(Caliber()));
        Assert.True(vm.GeneralRows[0].IsGroup);
        Assert.Equal(Strings.Get("Cd_G_Definition"), vm.GeneralRows[0].Label);
        Assert.Equal(Strings.Get("Cd_F_cipname"), Row(vm, "cipname").Label);
        Assert.Equal("delta", Row(vm, "delta").Label);
        Assert.Equal("alpha1", Row(vm, "c_alpha1").Label);
        Assert.Equal("Case head", Strings.Get("Cd_G_" + Row(vm, "R").Field!.Group));
        Assert.Equal("Powder chamber", Strings.Get("Cd_G_" + Row(vm, "P1").Field!.Group));
        Assert.Equal("Powder chamber", Strings.Get("Cd_G_" + Row(vm, "c_P1").Field!.Group));
        Assert.Equal("Shoulder cone", Strings.Get("Cd_G_" + Row(vm, "S").Field!.Group));
        Assert.Equal("Case neck", Strings.Get("Cd_G_" + Row(vm, "H1").Field!.Group));
        Assert.Equal(CaliberFields.Of(CaliberTab.Chamber).Count(), vm.ChamberRows.Count(r => !r.IsGroup));
        Assert.True(Row(vm, "L3").Important);
        Assert.False(Row(vm, "L4").Important);
    }

    [Fact]
    public void ShotShell_RowsShowGrtsCipLetter_FollowingTheType()
    {
        var design = new CaliberDesign(Caliber());
        var vm = Vm(design);
        Assert.Equal("H2", Row(vm, "c_H2").Label);
        vm.Store(CaliberFields.Find("ciptype")!, "7");
        Assert.Equal("H2 (CIP: 'H')", Row(vm, "c_H2").Label);
        Assert.Equal("L3 (CIP: 'l')", Row(vm, "L3").Label);
        Assert.Equal("L2", Row(vm, "L2").Label);
        vm.Store(CaliberFields.Find("ciptype")!, "1");
        Assert.Equal("H2", Row(vm, "c_H2").Label);
    }

    [Fact]
    public void ShotShell_ImportantRowsFollowTheType()
    {
        // GRT's importantValue: L2 is important for shot shells only, L6 for the rest
        var vm = Vm(new CaliberDesign(Caliber()));
        Assert.False(Row(vm, "L2").Important);
        Assert.True(Row(vm, "L6").Important);
        vm.Store(CaliberFields.Find("ciptype")!, "7");
        Assert.True(Row(vm, "L2").Important);
        Assert.False(Row(vm, "L6").Important);
    }

    [Fact]
    public void ShotShell_MRowShowsGrtsPiezoHoleNote()
    {
        // GRT's mInfo: M + " (" + kTextPiezoPressureTestHole + ")" for shot shells only
        var design = new CaliberDesign(Caliber());
        var vm = Vm(design);
        Assert.Equal("M", Row(vm, "M").Label);
        vm.Store(CaliberFields.Find("ciptype")!, "7");
        Assert.Equal("M (Hole for the piezo sensor)", Row(vm, "M").Label);
        vm.Store(CaliberFields.Find("ciptype")!, "1");
        Assert.Equal("M", Row(vm, "M").Label);
    }

    [Fact]
    public void Drawing_DefaultsToCartridgePlusChamber_OpenOnChamberOnlySwitchesTheTab()
    {
        var vm = Vm(new CaliberDesign(Caliber()));
        Assert.Equal((2, DrawingKind.CartridgeChamber), (vm.DrawingIndex, vm.Drawing));
        vm.DrawingIndex = 0;
        Assert.Equal(DrawingKind.Cartridge, vm.Drawing);
        vm.DrawingIndex = 1;
        Assert.Equal(DrawingKind.Chamber, vm.Drawing);
        var c = Vm(new CaliberDesign(Caliber()));
        c.OpenOnChamber();   // GRT's onOpenSwitchToChamber: the Chamber tab, so the chamber drawing
        Assert.Equal((2, DrawingKind.Chamber), (c.TabIndex, c.Drawing));
    }

    /// <summary>The picker counts on the General tab; the Cartridge and Chamber tabs show their own drawing, and
    /// going back to General brings the pick back.</summary>
    [Fact]
    public void Drawing_FollowsTheCartridgeAndChamberTabs_PickKeptOnGeneral()
    {
        var vm = Vm(new CaliberDesign(Caliber()));
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.TabIndex = 1;
        Assert.Equal(DrawingKind.Cartridge, vm.Drawing);
        Assert.Contains(nameof(vm.Drawing), changed);
        Assert.False(vm.CanPickDrawing);
        vm.TabIndex = 2;
        Assert.Equal(DrawingKind.Chamber, vm.Drawing);
        vm.TabIndex = 0;
        Assert.Equal(DrawingKind.CartridgeChamber, vm.Drawing);
        Assert.True(vm.CanPickDrawing);
        vm.DrawingIndex = 1;
        vm.TabIndex = 1;
        Assert.Equal(DrawingKind.Cartridge, vm.Drawing);
        vm.TabIndex = 0;
        Assert.Equal((1, DrawingKind.Chamber), (vm.DrawingIndex, vm.Drawing));
    }

    /// <summary>Datasheet URL and Description/Note open a larger text window; OK stores the text, Cancel
    /// keeps the old one. Only these two rows have it.</summary>
    [Fact]
    public async Task LongTextRows_EditInATextWindow()
    {
        var vm = Vm(new CaliberDesign(Caliber()));
        Assert.True(Row(vm, "cippdf").HasEditor);
        Assert.True(Row(vm, "descr").HasEditor);
        Assert.DoesNotContain(vm.GeneralRows.Concat(vm.CartridgeRows).Concat(vm.ChamberRows),
            r => r.HasEditor && r.Field!.Column is not ("cippdf" or "descr"));
        _d.TextAnswers.Enqueue("line one\nline two");
        await Row(vm, "descr").EditTextCommand.ExecuteAsync(null);
        Assert.Equal(("Description/Note", ""), _d.TextsAsked[^1]);
        Assert.True(_d.MultilineAsked[^1]);
        Assert.Equal("line one\nline two", vm.Design.Get("descr"));
        _d.TextAnswers.Enqueue(null);
        await Row(vm, "descr").EditTextCommand.ExecuteAsync(null);
        Assert.Equal("line one\nline two", vm.Design.Get("descr"));
        _d.TextAnswers.Enqueue("https://example.org/a.pdf");
        await Row(vm, "cippdf").EditTextCommand.ExecuteAsync(null);
        Assert.False(_d.MultilineAsked[^1]);   // a URL is one line
        Assert.Equal("https://example.org/a.pdf", vm.Design.Get("cippdf"));
    }

    [Fact]
    public void Values_ShownInDisplayUnits_StoredMetric()
    {
        var vm = Vm(new CaliberDesign(Caliber()), () => UnitSet.Imperial);
        var l3 = Row(vm, "L3");
        Assert.Equal("2.2441", l3.Text);   // Inches with four decimals
        Assert.Equal("in", l3.Unit);
        Assert.Equal("56565", Row(vm, "Pmax").Text);
        Assert.Equal("psi", Row(vm, "Pmax").Unit);
        l3.Text = "2.25";
        Assert.Equal("57.15", vm.Design.Get("L3"));
        Assert.Equal("2.2500", l3.Text);
    }

    // M12: a stored "7,62" is read with the same comma-tolerant parse the commit uses, so it is converted, not shown raw.
    [Fact]
    public void Format_CommaDecimal_ParsedAsOnCommit()
    {
        var l3 = CaliberFields.Find("L3")!;
        Assert.Equal(CaliberRowViewModel.Format(l3, "7.62", UnitSet.Imperial), CaliberRowViewModel.Format(l3, "7,62", UnitSet.Imperial));
        Assert.Equal(("in", "0.3000"), CaliberRowViewModel.Format(l3, "7,62", UnitSet.Imperial));
        Assert.Equal(("in", "1,234.5"), CaliberRowViewModel.Format(l3, "1,234.5", UnitSet.Imperial));   // not a number: as stored
    }

    [Fact]
    public void Values_Metric_AnglesAndText()
    {
        var vm = Vm(new CaliberDesign(Caliber().With("alpha", "45").With("c_N", "4")));
        Assert.Equal("57.00", Row(vm, "L3").Text);
        Assert.Equal("mm", Row(vm, "L3").Unit);
        Assert.Equal("45.00", Row(vm, "alpha").Text);
        Assert.Equal("° (45°0'0\")", Row(vm, "alpha").Unit);   // GRT: d°m's" in brackets
        Assert.Equal("4", Row(vm, "c_N").Text);
        Assert.Equal("", Row(vm, "L4").Text);
        Assert.Equal("8 x 57 IS", Row(vm, "cipname").Text);
        Row(vm, "descr").Text = "a note";
        Assert.Equal("a note", vm.Design.Get("descr"));
    }

    [Fact]
    public void Edit_SameShownText_WritesNothing_EmptyClears_JunkStaysRaw()
    {
        var design = new CaliberDesign(Caliber().With("L1", "50.123"));
        var vm = Vm(design);
        Row(vm, "L1").Text = "50.12";   // what is shown: no rounding write
        Assert.Equal("50.123", design.Get("L1"));
        Assert.False(vm.Changed);
        Row(vm, "L1").Text = "";
        Assert.Equal("", design.Get("L1"));
        Row(vm, "L2").Text = "abc";
        Assert.Equal("abc", design.Get("L2"));
        Assert.Equal(Strings.Get("Cd_Invalid"), Row(vm, "L2").Issue);
        Row(vm, "L2").Text = "52,5";
        Assert.Equal("52.5", design.Get("L2"));
    }

    /// <summary>A number box holding text that is no number is shown marked, but never saved: the file would hold it.</summary>
    [Fact]
    public async Task Save_TextThatIsNoNumber_IsRefused()
    {
        var vm = Vm(new CaliberDesign(Caliber()));
        Row(vm, "L2").Text = "abc";
        var path = Path.Combine(_tmp, "bad.caliber");
        _d.CaliberSaves.Enqueue(path);
        Assert.False(await vm.SaveAsync());
        Assert.False(File.Exists(path));
        Assert.Equal(Strings.Format("Cd_NotANumber", "L2", "abc"), Assert.Single(_d.Errors));
        await vm.SaveAsCommand.ExecuteAsync(null);
        Assert.False(File.Exists(path));
        Assert.Equal(2, _d.Errors.Count);

        var user = UserVm();
        Row(user, "L2").Text = "abc";
        Assert.False(await user.SaveAsync());
        Assert.Equal(3, _d.Errors.Count);
        Row(user, "L2").Text = "52";
        Assert.True(await user.SaveAsync());
    }

    /// <summary>The user's caliber.xml (Save as onto it, or opened as a file and saved) is never replaced by one
    /// caliber; the other user calibers stay.</summary>
    [Fact]
    public async Task SaveAs_And_FileSave_NeverOverwriteTheUsersCaliberFile()
    {
        var vm = UserVm();
        _user.Db.Add("caliber", Caliber("Other"));
        var live = File.ReadAllBytes(_user.Db.PathOf("caliber"));
        var expected = Strings.Format("Db_ExportLive", "caliber.xml");

        _d.CaliberSaves.Enqueue(_user.Db.PathOf("caliber"));
        await vm.SaveAsCommand.ExecuteAsync(null);   // DB mode: exports a copy
        Assert.Equal([expected], _d.Errors);

        var file = Vm(new CaliberDesign(Caliber()));
        _d.CaliberOpens.Enqueue(_user.Db.PathOf("caliber"));
        await file.OpenCommand.ExecuteAsync(null);
        Assert.Equal(CaliberDesignMode.File, file.Mode);
        Row(file, "L3").Text = "58";
        Assert.False(await file.SaveAsync());
        Assert.Equal([expected, expected], _d.Errors);
        _d.CaliberSaves.Enqueue(_user.Db.PathOf("caliber"));
        await file.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal(3, _d.Errors.Count);
        Assert.Equal(live, File.ReadAllBytes(_user.Db.PathOf("caliber")));
    }

    [Fact]
    public void Issues_MarkTheRows_AndTheMessageBarShowsTheSelectedOne()
    {
        var vm = Vm(new CaliberDesign(Caliber()));
        Assert.Null(Row(vm, "H2").Issue);
        Row(vm, "H2").Text = "";
        Assert.Equal(Strings.Get("Cd_Missing"), Row(vm, "H2").Issue);
        Assert.True(Row(vm, "H2").HasIssue);
        Row(vm, "P1").Text = "11";
        Row(vm, "c_P1").Text = "11.9";   // deviation 0.9 > 0.4
        Assert.Equal(Strings.Get("Cd_Deviation"), Row(vm, "P1").Issue);
        vm.SelectedRow = Row(vm, "H2");
        Assert.Equal("H2: " + Strings.Get("Cd_Missing"), vm.Message);
        Row(vm, "L2").Text = "60";
        vm.SelectedRow = Row(vm, "L2");
        Assert.Equal("L2: " + Strings.Get("Cd_Invalid") + " (L2 > L3)", vm.Message);
        vm.SelectedRow = Row(vm, "L1");
        Assert.Equal("", vm.Message);
    }

    [Fact]
    public void Undo_TakesBackTheLastEdit()
    {
        var vm = Vm(new CaliberDesign(Caliber()));
        Assert.False(vm.UndoCommand.CanExecute(null));
        Row(vm, "L3").Text = "58";
        Assert.True(vm.UndoCommand.CanExecute(null));
        vm.UndoCommand.Execute(null);
        Assert.Equal("57.00", Row(vm, "L3").Text);
        Assert.False(vm.Changed);
    }

    // ---- title and info ------------------------------------------------------------------------------------------

    [Fact]
    public void Db_TitleInfoAndStar()
    {
        var vm = UserVm();
        Assert.Equal(CaliberDesignMode.Db, vm.Mode);
        Assert.Equal(Strings.Get("Cd_InfoDb"), vm.Info);
        Assert.Equal(Strings.Format("Cd_StatusDb", "8 x 57 IS"), vm.Status);
        Assert.Equal(Strings.Get("Cd_Title") + " - " + vm.Status, vm.Title);
        Row(vm, "L3").Text = "58";
        Assert.EndsWith("*", vm.Title);
    }

    // ---- DB mode -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Db_UserEntry_SaveUpdatesIt()
    {
        var vm = UserVm();
        Row(vm, "L3").Text = "58";
        Assert.True(await vm.SaveAsync());
        var e = Assert.Single(_user.Db.Entries("caliber"));
        Assert.Equal("58", e.Get("L3"));
        Assert.Equal("2026-10-09", e.Get("mdate"));
        Assert.False(vm.Changed);
        Assert.Equal("2026-10-09", vm.Design.Get("mdate"));
        Row(vm, "L3").Text = "59";
        Assert.True(await vm.SaveAsync());   // the saved entry is the one updated next time
        Assert.Equal("59", Assert.Single(_user.Db.Entries("caliber")).Get("L3"));
    }

    [Fact]
    public async Task Db_Rename_ToAFreeName_Saves()
    {
        var vm = UserVm();
        Row(vm, "cipname").Text = "8 x 57 IS mod";
        Assert.True(await vm.SaveAsync());
        Assert.Equal("8 x 57 IS mod", Assert.Single(_user.Db.Entries("caliber")).Get("cipname"));
        Assert.Empty(_d.Errors);
        Assert.Equal(Strings.Format("Cd_StatusDb", "8 x 57 IS mod"), vm.Status);
    }

    [Fact]
    public async Task Db_Rename_ToATakenUserName_ShowsError_AbortsKeepsChanges()
    {
        _user.Db.Add("caliber", Caliber("Other"));
        var vm = UserVm();
        Row(vm, "cipname").Text = "other";
        Assert.False(await vm.SaveAsync());
        Assert.Equal(Strings.Format("Cd_Duplicate", "other"), Assert.Single(_d.Errors));
        Assert.Equal(["8 x 57 IS", "Other"], _user.Db.Entries("caliber").Select(e => e.Get("cipname")).Order());
        Assert.True(vm.Changed);
        Assert.Equal("other", vm.Design.Get("cipname"));
    }

    [Fact]
    public async Task Db_Rename_ToABuiltInName_ShowsError()
    {
        using var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(_tmp,
            "INSERT INTO caliber(id,cipname,altname,standard,L3,mode,geloescht) VALUES(7,'.308 Win','','CIP','51.18','',0);"));
        var entry = _user.Db.Add("caliber", Caliber().With("standard", "CIP"));
        var vm = CartridgeDesignerViewModel.ForDb(new DbItem(0, "", "8 x 57 IS", "", "", entry), db, _user.Db, _d, () => UnitSet.Metric);
        Row(vm, "cipname").Text = ".308 WIN";
        Assert.False(await vm.SaveAsync());
        Assert.Single(_d.Errors);
        Assert.Equal("8 x 57 IS", Assert.Single(_user.Db.Entries("caliber")).Get("cipname"));
    }

    [Fact]
    public async Task Db_BuiltIn_SaveMakesAUserCopy_NeverOverwritesIt()
    {
        using var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(_tmp,
            "INSERT INTO caliber(id,cipname,altname,standard,L3,mode,geloescht) VALUES(7,'.308 Win','','CIP','51.18','',0);"));
        var item = db.Search("caliber", ".308").Single();
        var vm = CartridgeDesignerViewModel.ForDb(item, db, _user.Db, _d, () => UnitSet.Metric);
        Assert.Equal(".308 Win", vm.Design.Get("cipname"));
        Row(vm, "L3").Text = "51.2";
        Assert.True(await vm.SaveAsync());
        var e = Assert.Single(_user.Db.Entries("caliber"));
        Assert.Equal(".308 Win Copy1", e.Get("cipname"));
        Assert.Equal("51.2", e.Get("L3"));
        Assert.Equal("userfile", e.Get("mode"));
        Assert.Equal("51.18", db.Entry("caliber", 7).Get("L3"));
        Assert.Equal(".308 Win Copy1", vm.Design.Get("cipname"));
        Assert.False(vm.Changed);
        Row(vm, "L3").Text = "51.3";   // from now on the window edits the copy
        Assert.True(await vm.SaveAsync());
        Assert.Equal("51.3", Assert.Single(_user.Db.Entries("caliber")).Get("L3"));
    }

    [Fact]
    public async Task Db_BuiltIn_RenamedToAFreeName_AddsItUnderThatName()
    {
        using var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(_tmp,
            "INSERT INTO caliber(id,cipname,altname,standard,L3,mode,geloescht) VALUES(7,'.308 Win','','CIP','51.18','',0);"));
        var vm = CartridgeDesignerViewModel.ForDb(db.Search("caliber", ".308").Single(), db, _user.Db, _d, () => UnitSet.Metric);
        Row(vm, "cipname").Text = ".308 Mine";
        Assert.True(await vm.SaveAsync());
        Assert.Equal(".308 Mine", Assert.Single(_user.Db.Entries("caliber")).Get("cipname"));
    }

    [Fact]
    public async Task Db_EntryGone_AsksThenAddsAgain()
    {
        var vm = UserVm();
        _user.Db.Delete("caliber", _user.Db.Entries("caliber")[0]);
        Row(vm, "L3").Text = "58";
        _d.Confirms.Enqueue(true);
        Assert.True(await vm.SaveAsync());
        Assert.Equal("58", Assert.Single(_user.Db.Entries("caliber")).Get("L3"));
        Assert.Contains(Strings.Get("UserDb_Gone"), _d.Asked);
    }

    // ---- Tab mode ------------------------------------------------------------------------------------------------

    DocumentViewModel Tab(LoadDocument load) => new(_ws, load, _noDb, _user.Db, _d, Inline);

    [Fact]
    public async Task Tab_SaveWritesTheCaliberIntoTheLoad_NotTheFile()
    {
        var scratch = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Caliber().Get, scratch);
        var path = Path.Combine(_tmp, "a.grtload");
        scratch.Snapshot().Save(path);
        var load = new LoadDocument(scratch.Snapshot(), path);
        var before = File.ReadAllText(path);
        using var doc = Tab(load);
        var vm = CartridgeDesignerViewModel.ForLoad(doc, _d, () => UnitSet.Metric, _user.Db, _noDb);
        Assert.Equal(CaliberDesignMode.Tab, vm.Mode);
        Assert.Equal(Strings.Get("Cd_InfoTab"), vm.Info);
        Assert.Equal(Strings.Format("Cd_StatusTab", path), vm.Status);
        Row(vm, "L3").Text = "56.5";
        Assert.True(await vm.SaveAsync());
        Assert.Equal("56.5", load.Get("caliber", "caselen"));
        Assert.Equal("56.5", load.GetVar("caliberfile", "L3"));
        Assert.True(load.Changed);
        Assert.True(doc.Changed); // the tab shows red; no " *" on its name
        Assert.DoesNotContain("*", doc.Header);
        Assert.Equal(before, File.ReadAllText(path));
        Assert.False(vm.Changed);
    }

    [Fact]
    public async Task Tab_LoadClosed_SaveShowsAnError()
    {
        var load = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Caliber().Get, load);
        var doc = Tab(load);
        var vm = CartridgeDesignerViewModel.ForLoad(doc, _d, () => UnitSet.Metric, _user.Db, _noDb);
        doc.Dispose();
        Row(vm, "L3").Text = "56.5";
        Assert.False(await vm.SaveAsync());
        Assert.Equal(Strings.Get("Cd_TabClosed"), Assert.Single(_d.Errors));
        Assert.True(vm.Changed);
    }

    [Fact]
    public void Tab_LoadWithoutCaliber_OpensANewOneInFileMode()
    {
        using var doc = Tab(LoadDocument.CreateEmpty());
        var vm = CartridgeDesignerViewModel.ForLoad(doc, _d, () => UnitSet.Metric, _user.Db, _noDb);
        Assert.Equal(CaliberDesignMode.File, vm.Mode);
        Assert.Equal("Noname", vm.Design.Get("cipname"));
        Assert.Equal(Strings.Get("Cd_InfoFile"), vm.Info);
    }

    // ---- File mode -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task File_NewSaveAsThenSave_WritesTheCaliberFile()
    {
        var vm = CartridgeDesignerViewModel.New(_d, () => UnitSet.Metric, _user.Db, _noDb);
        Assert.Equal("Noname", vm.Status);
        Row(vm, "L3").Text = "40";
        var path = Path.Combine(_tmp, "mine.caliber");
        _d.CaliberSaves.Enqueue(path);
        Assert.True(await vm.SaveAsync());   // no path yet: Save As
        Assert.Equal("Noname", Assert.Single(_d.CaliberSaveNames));
        Assert.Equal("40", CaliberDesign.ReadFile(path)!.Get("L3"));
        Assert.Equal(path, vm.Status);
        Assert.False(vm.Changed);
        Row(vm, "L3").Text = "41";
        Assert.True(await vm.SaveAsync());
        Assert.Equal("41", CaliberDesign.ReadFile(path)!.Get("L3"));
        Assert.Empty(_user.Db.Entries("caliber"));
    }

    [Fact]
    public async Task SaveAs_InTabMode_ExportsACopy_AndStaysOnTheLoad()
    {
        var load = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Caliber().Get, load);
        using var doc = Tab(load);
        var vm = CartridgeDesignerViewModel.ForLoad(doc, _d, () => UnitSet.Metric, _user.Db, _noDb);
        Row(vm, "L3").Text = "58";
        var path = Path.Combine(_tmp, "t.caliber");
        _d.CaliberSaves.Enqueue(path);
        await vm.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal("58", CaliberDesign.ReadFile(path)!.Get("L3"));
        Assert.Equal(CaliberDesignMode.Tab, vm.Mode);
        Assert.True(vm.Changed);
        Assert.Equal("57.00", load.GetVar("caliberfile", "L3"));
    }

    [Fact]
    public async Task SaveAs_InDbMode_ExportsACopy_AndStaysOnTheEntry()
    {
        var vm = UserVm();
        Row(vm, "L3").Text = "58";
        var path = Path.Combine(_tmp, "x.caliber");
        _d.CaliberSaves.Enqueue(path);
        await vm.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal("58", CaliberDesign.ReadFile(path)!.Get("L3"));
        Assert.Equal(CaliberDesignMode.Db, vm.Mode);
        Assert.True(vm.Changed);   // the entry itself is not saved yet
        Assert.Equal("57.00", _user.Db.Entries("caliber")[0].Get("L3"));
    }

    [Fact]
    public async Task Open_ReadsTheFirstCaliber_AndSwitchesToFileMode()
    {
        var path = Path.Combine(_tmp, "o.caliber");
        CaliberDesign.WriteFile(Caliber("Opened"), path);
        var vm = UserVm();
        _d.CaliberOpens.Enqueue(path);
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal(CaliberDesignMode.File, vm.Mode);
        Assert.Equal("Opened", Row(vm, "cipname").Text);
        Assert.Equal(path, vm.Status);
        Assert.False(vm.Changed);
    }

    [Fact]
    public async Task Open_FileWithoutACaliber_ShowsGrtsError()
    {
        var path = Path.Combine(_tmp, "p.projectile");
        UserDb.WriteFile("projectile", [DbEntry.Blank("projectile")], path);
        var vm = UserVm();
        _d.CaliberOpens.Enqueue(path);
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format("Cd_NoCaliber", path), Assert.Single(_d.Errors));
        Assert.Equal(CaliberDesignMode.Db, vm.Mode);
    }

    [Fact]
    public async Task Open_NotAGrtFile_ShowsAnError()
    {
        var path = Path.Combine(_tmp, "junk.caliber");
        File.WriteAllText(path, "not xml");
        var vm = UserVm();
        _d.CaliberOpens.Enqueue(path);
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Single(_d.Errors);
        Assert.Equal(CaliberDesignMode.Db, vm.Mode);
    }

    // ---- unsaved changes -----------------------------------------------------------------------------------------

    [Fact]
    public async Task CanClose_Unchanged_AsksNothing()
    {
        var vm = UserVm();
        Assert.True(await vm.CanCloseAsync());
        Assert.Empty(_d.Asked);
    }

    [Theory]
    [InlineData(SaveChoice.Cancel, false, "57.00")]
    [InlineData(SaveChoice.Discard, true, "57.00")]
    [InlineData(SaveChoice.Save, true, "58")]
    public async Task CanClose_Changed_AsksSaveDontSaveCancel(SaveChoice answer, bool closes, string stored)
    {
        var vm = UserVm();
        Row(vm, "L3").Text = "58";
        _d.CaliberChanged.Enqueue(answer);
        Assert.Equal(closes, await vm.CanCloseAsync());
        Assert.Equal("8 x 57 IS", Assert.Single(_d.Asked));
        Assert.Equal(stored, _user.Db.Entries("caliber")[0].Get("L3"));
    }

    [Fact]
    public async Task New_WhenChanged_AsksFirst_CancelKeepsTheEdit()
    {
        var vm = UserVm();
        Row(vm, "L3").Text = "58";
        await vm.NewCommand.ExecuteAsync(null);   // default answer: Cancel
        Assert.Equal("58", vm.Design.Get("L3"));
        _d.CaliberChanged.Enqueue(SaveChoice.Discard);
        await vm.NewCommand.ExecuteAsync(null);
        Assert.Equal("Noname", vm.Design.Get("cipname"));
        Assert.Equal(CaliberDesignMode.File, vm.Mode);
        Assert.False(vm.Changed);
        Assert.Equal("", Row(vm, "L3").Text);
    }

    // ---- opening ---------------------------------------------------------------------------------------------------

    [Fact]
    public void MainWindow_Menu_OpensTheSelectedLoadsCaliber_OrANewOne()
    {
        using var main = new MainWindowViewModel(_ws, _noDb, _user.Db, _d, Inline);
        main.OpenCartridgeDesignerCommand.Execute(null);
        Assert.Equal(CaliberDesignMode.File, Assert.Single(_d.CartridgeDesigners).Vm.Mode);
        var load = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Caliber().Get, load);
        _ws.Add(load);
        main.Selected = main.Tabs.Single();
        main.OpenCartridgeDesignerCommand.Execute(null);
        var (key, vm) = _d.CartridgeDesigners[1];
        Assert.Equal(CaliberDesignMode.Tab, vm.Mode);
        Assert.Same(main.Selected, key);
    }

    [Fact]
    public void Picker_EditInDesigner_OpensTheEntryInDbMode()
    {
        var entry = _user.Db.Add("caliber", Caliber());
        using var doc = Tab(LoadDocument.CreateEmpty());
        var picker = doc.NewPicker("caliber");
        Assert.NotNull(picker.DesignCaliber);
        picker.SelectedRow = picker.Rows.Single(r => r.Item?.User != null);
        Assert.True(picker.CanDesign);
        picker.DesignCaliber!(picker.Selected!);
        var (key, vm) = Assert.Single(_d.CartridgeDesigners);
        Assert.Equal(CaliberDesignMode.Db, vm.Mode);
        Assert.Equal("db:" + DbEntry.RowKey("caliber", entry), key);
        Assert.Null(Tab(LoadDocument.CreateEmpty()).NewPicker("projectile").DesignCaliber);
    }

    /// <summary>The unit column reads mm², gr H₂O like the main grid, and an angle carries GRT's d°m's" form.</summary>
    [Fact]
    public void Format_UnitsAsTheGrid_AnglesWithDms()
    {
        Assert.Equal(("mm²", "12.566"), CaliberRowViewModel.Format(CaliberFields.Find("c_Q")!, "12.5664", UnitSet.Metric));
        Assert.Equal("cm³", CaliberRowViewModel.Format(CaliberFields.Find("V")!, "60", UnitSet.Metric).Unit);
        Assert.Equal("gr H₂O", CaliberRowViewModel.Format(CaliberFields.Find("V")!, "60", UnitSet.Imperial).Unit);
        Assert.Equal(("° (20°30'0\")", "20.50"), CaliberRowViewModel.Format(CaliberFields.Find("alpha")!, "20.5", UnitSet.Metric));
        Assert.Equal(("°", "abc"), CaliberRowViewModel.Format(CaliberFields.Find("alpha")!, "abc", UnitSet.Metric));
    }

    /// <summary>A modeless designer follows a unit change in the main window; the stored millimetres stay.</summary>
    [Fact]
    public void RefreshUnits_RowsAndDrawingFollowTheAppsUnits()
    {
        var units = UnitSet.Metric;
        var vm = Vm(new CaliberDesign(Caliber()), () => units);
        Assert.Equal(("mm", "57.00"), (Row(vm, "L3").Unit, Row(vm, "L3").Text));
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        units = UnitSet.Imperial;
        vm.RefreshUnits();
        Assert.Equal("in", Row(vm, "L3").Unit);
        Assert.Equal((57 / 25.4).ToString("F4", CultureInfo.InvariantCulture), Row(vm, "L3").Text);
        Assert.Contains(nameof(vm.Units), changed);
        Assert.Same(UnitSet.Imperial, vm.Units);
        Assert.Equal("57.00", vm.Design.Get("L3"));
    }

    /// <summary>Every row with a unit but an angle has a ruler; text, number and angle rows have none.</summary>
    [Fact]
    public void Ruler_OnEveryUnitRowButAngles()
    {
        var vm = Vm(new CaliberDesign(Caliber()));
        var rows = vm.GeneralRows.Concat(vm.CartridgeRows).Concat(vm.ChamberRows).Where(r => !r.IsGroup).ToList();
        foreach (var r in rows)
        {
            var kind = r.Field!.Kind;
            bool want = kind is CaliberValueKind.Length or CaliberValueKind.Pressure or CaliberValueKind.Energy
                or CaliberValueKind.Area or CaliberValueKind.Volume;
            Assert.True(want == r.HasRuler, r.Field.Column);
        }
        Assert.True(Row(vm, "L3").HasRuler);
        Assert.True(Row(vm, "Pmax").HasRuler);
        Assert.True(Row(vm, "V").HasRuler);
        Assert.True(Row(vm, "c_Q").HasRuler);
        Assert.False(Row(vm, "alpha").HasRuler);
        Assert.False(Row(vm, "cipname").HasRuler);
        Assert.False(Row(vm, "c_N").HasRuler);
    }

    /// <summary>A row's ruler cycles that field's own unit in the app's units (the main window's ruler), the
    /// other rows keep theirs; the stored millimetres stay. Without a setter the pick stays in the window.</summary>
    [Fact]
    public void Ruler_CyclesThatFieldsUnit_InTheAppsUnits()
    {
        var units = UnitSet.Metric;
        var vm = new CartridgeDesignerViewModel(new CaliberDesign(Caliber()), _d, () => units, _user.Db, _noDb, u => units = u);
        Row(vm, "L3").ChangeUnitCommand.Execute(null);
        Assert.Same(UnitCatalog.Inch, units["L3", Quantity.Length]);
        Assert.Equal(("in", "2.2441"), (Row(vm, "L3").Unit, Row(vm, "L3").Text));
        Assert.Equal("mm", Row(vm, "L1").Unit);   // only that field's unit changed
        Assert.Equal("mm", Row(vm, "c_L3").Unit);
        Row(vm, "Pmax").ChangeUnitCommand.Execute(null);
        Assert.Equal("psi", Row(vm, "Pmax").Unit);
        Assert.Equal("57.00", vm.Design.Get("L3"));
        Row(vm, "L3").ChangeUnitCommand.Execute(null);
        Assert.Equal("mm", Row(vm, "L3").Unit);

        var local = Vm(new CaliberDesign(Caliber()));   // no setter: the window keeps the pick
        Row(local, "c_L3").ChangeUnitCommand.Execute(null);
        Assert.Equal("in", Row(local, "c_L3").Unit);
        Assert.Equal("mm", Row(local, "L3").Unit);
    }

    /// <summary>Inches show four decimals; in² and in³ four as before; psi and ft-lb whole numbers; mm as before.</summary>
    [Fact]
    public void Imperial_ShowsFourDecimals()
    {
        Assert.Equal(("in", "0.3000"), CaliberRowViewModel.Format(CaliberFields.Find("L3")!, "7.62", UnitSet.Imperial));
        Assert.Equal(("in²", "0.0195"), CaliberRowViewModel.Format(CaliberFields.Find("c_Q")!, "12.5664", UnitSet.Imperial));
        Assert.Equal(("psi", "56565"), CaliberRowViewModel.Format(CaliberFields.Find("Pmax")!, "3900", UnitSet.Imperial));
        Assert.Equal(("mm", "7.62"), CaliberRowViewModel.Format(CaliberFields.Find("L3")!, "7.62", UnitSet.Metric));
    }
}
