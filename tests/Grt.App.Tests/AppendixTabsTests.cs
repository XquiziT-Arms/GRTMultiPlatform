// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

public sealed class AppendixTabsTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly LoadDocument _doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder));
    readonly string _dir = Directory.CreateTempSubdirectory("grt-plus-").FullName;
    readonly DocumentViewModel _vm;

    public AppendixTabsTests()
    {
        _ws.Add(_doc);
        Directory.CreateDirectory(Path.Combine(_dir, "doku", "en", "report"));
        File.WriteAllText(Path.Combine(_dir, "doku", "en", "report", "default-full.txt"), "====== Load ======\n~~load~~");
        _vm = new DocumentViewModel(_ws, _doc, _noDb, TestUserDb.Unused(), _dialogs, a => a(),
            pages: new ReportPages(Path.Combine(_dir, "doku"), "en"));
    }

    public void Dispose() { _vm.Dispose(); _ws.Dispose(); _noDb.Dispose(); Directory.Delete(_dir, true); }

    string WriteFile(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    AppendixTab LastStored => LoadAppendix.Read(_doc)[^1];

    IEnumerable<string> Titles => _vm.AppendixTabs.Select(t => t.Title);
    AppendixTabViewModel Titled(string title) => _vm.AppendixTabs.Single(t => t.Title == title);

    async Task Close(string title, bool yes)
    {
        _dialogs.Confirms.Enqueue(yes);
        await _vm.CloseTabCommand.ExecuteAsync(Titled(title));
    }

    [SampleFact]
    public void Opening_ShowsTheResultsTab_EvenWhenATabWasSavedWithFocus()
    {
        Assert.Contains(_vm.AppendixTabs, t => t.HasFocus);
        Assert.Equal(0, _vm.SelectedTab);
    }

    [SampleFact]
    public async Task ARemovedMeasurementTab_WritesNothing_NotEvenToTheTabNowInItsPlace()
    {
        var gone = (MeasurementTabViewModel)Titled("Imported Measurement");
        await Close("Imported Measurement", true);
        var titles = LoadAppendix.Read(_doc).Select(t => t.Title).ToList();
        gone.CommitTitle("Late");   // e.g. its title box loses focus as its TabItem goes
        Assert.Equal(titles, LoadAppendix.Read(_doc).Select(t => t.Title));
        _doc.Undo();
        Assert.False(_doc.CanUndo);   // only the close was a step
    }

    /// <summary>Chrono vs. simulation… left open after its load was closed: Save to Pictures/Files says it did not save
    /// (the picture would go into a load no longer open).</summary>
    [SampleFact]
    public async Task ChronoVsSim_SaveAfterTheLoadClosed_SaysNotSaved()
    {
        var meas = (MeasurementTabViewModel)Titled("Imported Measurement");
        meas.ChronoVsSimCommand.Execute(null);
        var window = Assert.Single(_dialogs.ChronoVsSims);
        await window.Ready;
        using var bitmap = new SkiaSharp.SKBitmap(40, 30);
        bitmap.Erase(SkiaSharp.SKColors.Red);
        var png = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray();
        window.Save(png);
        Assert.Equal(Strings.Get("ChronoVsSim_Saved"), window.SaveStatus);
        _ws.Close(_doc);
        _vm.Dispose();
        var before = LoadAppendix.Read(_doc).OfType<GalleryTab>().Sum(g => g.Items.Count);
        window.Save(png);
        Assert.Equal(Strings.Get("ChronoVsSim_NotSaved"), window.SaveStatus);
        Assert.Equal(before, LoadAppendix.Read(_doc).OfType<GalleryTab>().Sum(g => g.Items.Count));
    }

    [SampleFact]
    public async Task Close_Back_ChangesNothing_Yes_Closes()
    {
        await Close("Pictures", false);
        Assert.Equal(["Pictures"], _dialogs.Asked);
        Assert.Equal(5, _vm.AppendixTabs.Count);
        Assert.False(_doc.CanUndo);
        await Close("Pictures", true);
        Assert.Equal(["My Note", "Imported Measurement", "Group 1", "Old Report"], Titles);
        Assert.True(_doc.CanUndo);
    }

    [SampleFact]
    public async Task Close_KeepsTheOtherViewModels_AMeasurementTabStillEditsItsOwnTab()
    {
        var meas = (MeasurementTabViewModel)Titled("Imported Measurement");
        var note = Titled("My Note");
        await Close("Pictures", true);   // file position 0: the Measurement tab moves from 3 to 2
        Assert.Same(meas, Titled("Imported Measurement"));
        Assert.Same(note, Titled("My Note"));
        Assert.True(meas.Commit(meas.Rows.First(r => r.IsCharge), MeasurementField.Name, "renamed"));
        Assert.Equal("renamed", ((MeasurementTab)LoadAppendix.Read(_doc).Single(t => t.Title == "Imported Measurement")).Charges[0].Name);
    }

    [SampleFact]
    public async Task Close_TheSelectedTab_SelectsTheOneToItsLeft_OtherwiseTheSelectionStays()
    {
        _vm.SelectedTab = 3;   // Pictures
        await Close("Pictures", true);
        Assert.Equal(2, _vm.SelectedTab);   // Imported Measurement
        await Close("Old Report", true);
        Assert.Equal(2, _vm.SelectedTab);
        await Close("My Note", true);
        Assert.Equal(1, _vm.SelectedTab);   // still Imported Measurement, now first
        await Close("Imported Measurement", true);
        Assert.Equal(0, _vm.SelectedTab);   // Results
    }

    [SampleFact]
    public async Task UndoOfAClose_BringsTheTabBack_OthersKeepTheirViewModelAndState()
    {
        var meas = (MeasurementTabViewModel)Titled("Imported Measurement");
        var collapsed = meas.Rows.First(r => r.IsCharge);
        meas.ToggleCommand.Execute(collapsed);   // folds it
        await Close("My Note", true);
        _doc.Undo();
        Assert.Equal(["My Note", "Imported Measurement", "Pictures", "Group 1", "Old Report"], Titles);
        Assert.Same(meas, Titled("Imported Measurement"));
        Assert.False(meas.Rows.First(r => r.IsCharge && r.ChargeIndex == collapsed.ChargeIndex).IsExpanded);
        _doc.Redo();
        Assert.DoesNotContain("My Note", Titles);
    }

    [SampleFact]
    public void Add_AddsAnEmptyMeasurementTabLast_AndSelectsIt()
    {
        _vm.AddMeasurementTabCommand.Execute(null);
        var added = Assert.IsType<MeasurementTabViewModel>(_vm.AppendixTabs[^1]);
        Assert.Equal("Measurement", added.Title);
        Assert.Equal("Meas..", added.ShortTitle);
        Assert.False(added.ShowInReport);
        Assert.DoesNotContain(added.Rows, r => r.IsCharge);
        Assert.Equal(6, _vm.SelectedTab);
        _doc.Undo();
        Assert.Equal(5, _vm.AppendixTabs.Count);
        Assert.Equal(5, _vm.SelectedTab);   // the tab to its left
    }

    [SampleFact]
    public void AddMenu_HasGrtsItems_AllEnabled()
    {
        var items = _vm.AddMenuItems();
        Assert.Equal(19, items.Count);
        Assert.Equal(3, items.Count(i => i == null));
        Assert.All(items.OfType<TabMenuItem>(), i => Assert.True(i.IsEnabled));
        Assert.Equal("Add GRTrace measurements", items[^2]!.Header);
        Assert.Equal("Import PressureTrace II readings", items[^1]!.Header);
        Assert.All(items.OfType<TabMenuItem>().Select(i => i), i => Assert.True(i.Command != null || i.Children != null));
        Assert.Equal("Add Note", items[0]!.Header);
    }

    TabMenuItem Device(string header) => _vm.AddMenuItems().OfType<TabMenuItem>().Single(i => i.Header == header);

    // Every device import that reads files offers Browse… or a file kept in the load's gallery
    [SampleFact]
    public void AddMenu_DeviceImports_OfferBrowseOrAFileFromTheGallery()
    {
        GalleryEdit.AddPicturesTab(_doc, "Files", GalleryEdit.File("chrono.CSV", "x"u8.ToArray()));
        GalleryEdit.AddPicturesTab(_doc, "Files", GalleryEdit.File("range.xlsx", "x"u8.ToArray()));
        GalleryEdit.AddPicturesTab(_doc, "Files", GalleryEdit.File("shot.ptc", "x"u8.ToArray()));

        var caldwell = Device("Import Caldwell readings (*.csv)…");
        Assert.Null(caldwell.Command);
        var (browse, gallery) = (caldwell.Children![0]!, caldwell.Children[1]!);
        Assert.Equal("Browse…", browse.Header);
        Assert.Same(_vm.AddCaldwellTabCommand, browse.Command);
        Assert.Equal("Open a file from the gallery", gallery.Header);
        Assert.True(gallery.IsEnabled);
        var pick = Assert.Single(gallery.Children!)!;
        Assert.Equal("chrono.CSV", pick.Header);   // no pictures; the extension in any case
        Assert.Same(_vm.AddImportFromGalleryCommand, pick.Command);
        Assert.Equal(Core.Import.ImportDevice.Caldwell, Assert.IsType<GalleryImport>(pick.Parameter).Device);

        // each device lists what its Browse… filter shows: GRT's stored sheet.xls for Garmin Xero, .xlsx for Athlon
        Assert.Equal(["chrono.CSV", "range.xlsx", "sheet.xls"],
            Device("Add Garmin Xero measurements (*.csv, *.xls, *.xlsx)…").Children![1]!.Children!.Select(i => i!.Header).Order());
        Assert.Equal(["range.xlsx"], Device("Add Athlon Rangecraft measurements (*.xlsx)…").Children![1]!.Children!.Select(i => i!.Header));
        Assert.Equal(["shot.ptc"], Device("Import PressureTrace II readings").Children![1]!.Children!.Select(i => i!.Header));
        var grtrace = Device("Add GRTrace measurements").Children![1]!;
        Assert.Empty(grtrace.Children!);
        Assert.False(grtrace.IsEnabled);   // nothing to pick
        // LabRadar Folder picks a folder: one item, as before
        var folder = _vm.AddMenuItems().OfType<TabMenuItem>().Single(i => i.Command == _vm.AddLabradarFolderTabCommand);
        Assert.Null(folder.Children);
    }

    [SampleFact]
    public async Task AddFromGallery_ImportsTheGalleryFile_IntoANewMeasurementTab_WithoutAFileDialog()
    {
        GalleryEdit.AddPicturesTab(_doc, "Files", GalleryEdit.File("a.csv", System.Text.Encoding.UTF8.GetBytes(ImportFixtures.Caldwell)));
        var tabs = _vm.AppendixTabs.Count;
        var pick = Device("Import Caldwell readings (*.csv)…").Children![1]!.Children!.Single()!;
        await _vm.AddImportFromGalleryCommand.ExecuteAsync(pick.Parameter);
        Assert.Empty(_dialogs.ImportTitles);
        var tab = Assert.IsType<MeasurementTab>(LastStored);
        Assert.Equal(["Caldwell 1", "Caldwell 2"], tab.Charges.Select(c => c.Name));
        Assert.Equal(3.738897106985812e-3, tab.Charges[0].MassKg, 15);   // ladder masses, as Browse…
        Assert.Equal(tabs + 1, _vm.SelectedTab);   // as Browse…: 5 tabs, the new one selected at 6
        Assert.Empty(_dialogs.Errors);
        _doc.Undo();
        Assert.Equal(tabs, _vm.AppendixTabs.Count);
    }

    [SampleFact]
    public async Task AddFromGallery_AFileTheDeviceCannotRead_KeepsTheEmptyTab_AndSaysSo()
    {
        GalleryEdit.AddPicturesTab(_doc, "Files", GalleryEdit.File("empty.csv", "a,b,c\n"u8.ToArray()));
        var pick = Device("Import MagnetoSpeed readings (*.csv)…").Children![1]!.Children!.Single()!;
        await _vm.AddImportFromGalleryCommand.ExecuteAsync(pick.Parameter);
        Assert.Empty(Assert.IsType<MeasurementTab>(LastStored).Charges);
        Assert.Equal(["No measurements found in empty.csv"], _dialogs.Errors);
    }

    [SampleFact]
    public void AddMenu_OffersTheNewerImports_AfterProChrono()
    {
        var headers = _vm.AddMenuItems().Select(i => i?.Header).ToList();
        var at = headers.IndexOf("Import ProChrono readings…");
        Assert.Equal(
            ["Add Garmin Xero measurements (*.csv, *.xls, *.xlsx)…", "Add FX Chronograph measurements (*.csv)…",
             "Add Athlon Rangecraft measurements (*.xlsx)…", "Add ShotMarker strings (*.csv, *.tar)…", null],
            headers.Skip(at + 1).Take(5));
    }

    [SampleFact]
    public void AddReport_AddsTheDefaultReportAsATemplateNote_AndSelectsIt()
    {
        _vm.AddReportTabCommand.Execute(null);
        var note = Assert.IsType<NoteTab>(LastStored);
        Assert.Equal("Custom-Report (replaces default report)", note.Title);
        Assert.True(note.ReportTemplate);
        Assert.Equal("====== Load ======\r\n~~load~~", note.Text);
        Assert.Equal(6, _vm.AppendixTabs.Count);
        Assert.Equal(6, _vm.SelectedTab);
        _vm.AddReportTabCommand.Execute(null);   // each pick adds another, as in GRT
        Assert.Equal(7, _vm.AppendixTabs.Count);
    }

    [SampleFact]
    public void AddReport_PageMissing_AddsAnEmptyTemplateNote()
    {
        File.Delete(Path.Combine(_dir, "doku", "en", "report", "default-full.txt"));
        _vm.AddReportTabCommand.Execute(null);
        var note = Assert.IsType<NoteTab>(LastStored);
        Assert.True(note.ReportTemplate);
        Assert.Equal("", note.Text);
    }

    [SampleFact]
    public void AddPictures_AddsAnEmptyPicturesTab_AndSelectsIt()
    {
        _vm.AddPicturesTabCommand.Execute(null);
        var gallery = Assert.IsType<GalleryTab>(LastStored);
        Assert.Equal("Pictures", gallery.Title);
        Assert.Empty(gallery.Items);
        Assert.Equal(6, _vm.SelectedTab);
        Assert.Empty(_dialogs.ImportTitles);   // no file dialog
    }

    [SampleFact]
    public void AddPicturesAndReport_UndoRedo_BringTheTabsBack()
    {
        _vm.AddPicturesTabCommand.Execute(null);
        _vm.AddReportTabCommand.Execute(null);
        _doc.Undo();
        _doc.Undo();
        Assert.Equal(5, _vm.AppendixTabs.Count);
        _doc.Redo();
        _doc.Redo();
        Assert.IsType<GalleryTabViewModel>(_vm.AppendixTabs[^2]);
        var note = Assert.IsType<NoteTab>(LastStored);
        Assert.Equal("Custom-Report (replaces default report)", note.Title);
        Assert.Equal("====== Load ======\r\n~~load~~", note.Text);
    }

    [SampleFact]
    public async Task AddCaldwell_ImportsIntoANewMeasurementTab_SelectsIt_OneUndo()
    {
        _dialogs.ImportFiles.Enqueue([WriteFile("a.csv", ImportFixtures.Caldwell)]);
        await _vm.AddCaldwellTabCommand.ExecuteAsync(null);
        Assert.Equal(["Import Caldwell readings (*.csv)…"], _dialogs.ImportTitles);
        var tab = Assert.IsType<MeasurementTab>(LastStored);
        Assert.Equal("Measurement", tab.Title);
        Assert.Equal(["Caldwell 1", "Caldwell 2"], tab.Charges.Select(c => c.Name));
        Assert.Equal(3.738897106985812e-3, tab.Charges[0].MassKg, 15);   // ladder masses, as the tab's own Import
        Assert.Equal(6, _vm.SelectedTab);
        Assert.Empty(_dialogs.Errors);
        _doc.Undo();
        Assert.Equal(5, _vm.AppendixTabs.Count);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public async Task AddProChrono_AsksTheUnits_CancelAtEitherDialogAddsNoTab()
    {
        await _vm.AddProChronoTabCommand.ExecuteAsync(null);   // file dialog cancelled
        _dialogs.ImportFiles.Enqueue([WriteFile("p.csv", ImportFixtures.ProChrono)]);
        await _vm.AddProChronoTabCommand.ExecuteAsync(null);   // units cancelled
        await _vm.AddLabradarFolderTabCommand.ExecuteAsync(null);   // folder dialog cancelled
        Assert.Equal(5, _vm.AppendixTabs.Count);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public async Task AddMagnetoSpeed_NothingRead_KeepsTheEmptyTab_AndSaysSo()
    {
        _dialogs.ImportFiles.Enqueue([WriteFile("empty.csv", "a,b,c\n")]);
        await _vm.AddMagnetoSpeedTabCommand.ExecuteAsync(null);
        var tab = Assert.IsType<MeasurementTab>(LastStored);
        Assert.Empty(tab.Charges);
        Assert.Equal(6, _vm.SelectedTab);
        Assert.Equal(["No measurements found in empty.csv"], _dialogs.Errors);
    }

    [SampleFact]
    public async Task AddLabradarFile_ImportsWithoutLadderMasses()
    {
        _dialogs.ImportFiles.Enqueue([WriteFile("SR0001 Report.csv", ImportFixtures.LabradarReport)]);
        await _vm.AddLabradarFileTabCommand.ExecuteAsync(null);
        var tab = Assert.IsType<MeasurementTab>(LastStored);
        Assert.NotEmpty(tab.Charges);
        Assert.All(tab.Charges, c => Assert.Equal(0, c.MassKg));
    }

    [SampleFact]
    public async Task Locked_AddAndCloseDoNothing()
    {
        _doc.Locked = true;
        Assert.DoesNotContain(_vm.AddMenuItems().OfType<TabMenuItem>(), i => i.IsEnabled);
        Assert.DoesNotContain(_vm.AddMenuItems().OfType<TabMenuItem>().SelectMany(i => i.Children ?? []).OfType<TabMenuItem>(), i => i.IsEnabled);
        _vm.AddMeasurementTabCommand.Execute(null);
        _vm.AddReportTabCommand.Execute(null);
        _vm.AddPicturesTabCommand.Execute(null);
        await _vm.AddCaldwellTabCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.ImportTitles);
        _dialogs.Confirms.Enqueue(true);
        await _vm.CloseTabCommand.ExecuteAsync(Titled("My Note"));
        Assert.Empty(_dialogs.Asked);
        _doc.Locked = false;
        Assert.Equal(5, _vm.AppendixTabs.Count);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public async Task CloseTab_TabGoneWhileAsking_ClosesNothing()
    {
        await Close("My Note", true);
        _dialogs.OnAsk = () => _doc.RemoveAppendixTab(0);   // Pictures goes while the dialog is open
        await Close("Pictures", true);
        Assert.Equal(["Imported Measurement", "Group 1", "Old Report"], Titles);
        _doc.Undo();   // one undo: only the close made while asking comes back, nothing else was taken
        Assert.Equal(["Imported Measurement", "Pictures", "Group 1", "Old Report"], Titles);
    }

    [SampleFact]
    public async Task CloseTab_TabMovedWhileAsking_ClosesThatTab()
    {
        await Close("Pictures", true);   // file: note, Report, Measurement, ShotGroup
        _dialogs.OnAsk = () => _doc.Undo();   // Pictures back at position 0: the Old Report moves to 3
        await Close("Old Report", true);
        Assert.Equal(["My Note", "Imported Measurement", "Pictures", "Group 1"], Titles);
    }

    [SampleFact]
    public void CommitTitle_WritesOnce_UnchangedWritesNothing_EmptyShowsMeasurement()
    {
        var meas = (MeasurementTabViewModel)Titled("Imported Measurement");
        meas.CommitTitle("Imported Measurement");
        Assert.False(_doc.CanUndo);
        meas.CommitTitle("Load A");
        Assert.Equal("Load A", meas.Title);
        Assert.Equal("Load..", meas.ShortTitle);
        Assert.Contains("Load A", Titles);
        _doc.Undo();
        Assert.Equal("Imported Measurement", meas.Title);
        Assert.False(_doc.CanUndo);   // one step
        meas.CommitTitle("");
        Assert.Equal("Measurement", meas.Title);
        Assert.Equal("", (string?)LoadAppendix.Element(_doc, 3)!.Attribute("title"));
    }

    [SampleFact]
    public void CommitTitle_AfterAnUndo_WritesTheTypedTitle()
    {
        var meas = (MeasurementTabViewModel)Titled("Imported Measurement");
        meas.CommitTitle("A");
        _doc.Undo();   // the title goes back while the box still shows "A"
        meas.CommitTitle("B");
        Assert.Equal("B", meas.Title);
        _doc.Undo();
        Assert.Equal("Imported Measurement", meas.Title);
    }

    [SampleFact]
    public void CommitTitle_Locked_DoesNothing()
    {
        var meas = (MeasurementTabViewModel)Titled("Imported Measurement");
        _doc.Locked = true;
        meas.CommitTitle("X");
        _doc.Locked = false;
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void MoveTab_PutsItInThePlaceOfTheTabItTakes_KeepsTheViewModels_AndTheSelectionOnItsTab()
    {
        var note = Titled("My Note");
        var pictures = Titled("Pictures");
        _vm.SelectedTab = 3;   // Pictures
        _vm.MoveAppendixTab(note, pictures);
        Assert.Equal(["Imported Measurement", "Pictures", "My Note", "Group 1", "Old Report"], Titles);
        Assert.Same(note, Titled("My Note"));
        Assert.Equal(2, _vm.SelectedTab);   // still Pictures
        Assert.Equal(Titles, LoadAppendix.Read(_doc).Select(t => t.Title));
        _doc.Undo();
        Assert.Equal(["My Note", "Imported Measurement", "Pictures", "Group 1", "Old Report"], Titles);
        Assert.Equal(3, _vm.SelectedTab);
    }

    [SampleFact]
    public void MoveTab_Locked_OrOntoItself_DoesNothing()
    {
        _vm.MoveAppendixTab(Titled("My Note"), Titled("My Note"));
        _doc.Locked = true;
        _vm.MoveAppendixTab(Titled("My Note"), Titled("Old Report"));
        Assert.Equal(["My Note", "Imported Measurement", "Pictures", "Group 1", "Old Report"], Titles);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public async Task Obt_IgnoresTheHighlightedCharge_WhenItIsNotTheChargeInUse()
    {
        // the workspace computes in the background: wait for the load's result before reading it
        for (var t = DateTime.UtcNow; _ws.StateOf(_doc)?.Outcome is null && DateTime.UtcNow - t < TimeSpan.FromSeconds(10);)
            await Task.Delay(20);
        var tab = (MeasurementTabViewModel)Titled("Imported Measurement");
        _vm.SelectedTab = _vm.AppendixTabs.IndexOf(tab) + 1;
        tab.FocusChargeCommand.Execute(tab.ChargeButtons[1]);   // 42.30 gr, not the load's charge
        var vel = _ws.Units[Quantity.Velocity];
        var computed = vel.FromBase(_ws.StateOf(_doc)!.Outcome!.Main.MuzzleVelocity).ToString("0." + new string('0', vel.Decimals),
            System.Globalization.CultureInfo.InvariantCulture);
        var obt = _vm.NewObt(new ObtPrefs());
        Assert.Equal(computed, obt.VelocityText);
        Assert.Equal(Strings.Format("Obt_Velocity", ResultView.Charge(_ws.StateOf(_doc)!.Outcome!.MainChargeKg, _ws.Units)), obt.VelocityLabel);
    }
}
