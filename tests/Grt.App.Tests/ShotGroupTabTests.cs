// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Shot group appendix tab: the calculator on the stored &lt;shotgroup&gt;, every
/// edit one undo step of the load, its menu, and the gallery / "+" ways in.</summary>
public sealed class ShotGroupTabTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtsgtab-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly LoadDocument _doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder));

    public void Dispose() => Directory.Delete(_dir, true);

    static ShotGroupPicture Picture(int w = 400, int h = 300) =>
        ShotGroupImages.FromBytes("target.png", ShotGroupViewModelTests.Target(w, h))!;

    // the fixture's <ShotGroup> replaced by a sheet with a picture, a reference and one group of two shots
    int Seed()
    {
        var at = LoadAppendix.Read(_doc).OfType<ShotGroupTab>().Single().Position;
        var sheet = new ShotGroupSheet("Group 1")
        {
            HasFocus = false,
            Picture = Picture(),
            Ref1X = 0.1, Ref1Y = 0.5, Ref2X = 0.6, Ref2Y = 0.5, RefDistanceMm = 100,
            Groups = [new ShotGroup("Group 1") { Points = [new ShotPoint(0.4, 0.4), new ShotPoint(0.5, 0.5)] }],
        };
        var e = ShotGroupFile.Element(sheet, 4);
        e.SetAttributeValue("showinreport", "true");
        _doc.SetAppendixTab(at, e);
        return at;
    }

    ShotGroupTabViewModel Vm() =>
        Assert.IsType<ShotGroupTabViewModel>(AppendixTabViewModel.For(LoadAppendix.Read(_doc).OfType<ShotGroupTab>().Single(),
            _doc, () => UnitSet.Metric, _dialogs));

    XElement Stored() => LoadAppendix.Element(_doc, LoadAppendix.Read(_doc).OfType<ShotGroupTab>().Single().Position)!;
    ShotGroupSheet StoredSheet() => ShotGroupFile.Sheet(Stored());

    int UndoSteps()
    {
        var n = 0;
        while (_doc.CanUndo) { _doc.Undo(); n++; }
        for (var i = 0; i < n; i++) _doc.Redo();
        return n;
    }

    [SampleFact]
    public void TheTab_ShowsTheStoredSheet()
    {
        Seed();
        var vm = Vm();
        Assert.Equal("IconShotGroup", vm.IconKey);
        Assert.True(vm.Calc.HasPicture);
        Assert.Equal(2, vm.Calc.Group!.Points.Count);
        Assert.Equal(100, vm.Calc.Sheet.RefDistanceMm);
        Assert.Equal("Group 1", vm.Title);
    }

    [SampleFact]
    public void AnEmptyStoredTab_ShowsAnEmptyCalculator()
    {
        var vm = Vm();   // the fixture's <ShotGroup index="4" title="Group%201" />
        Assert.False(vm.Calc.HasPicture);
        Assert.Equal("Group 1", vm.Calc.Sheet.Title);
    }

    [SampleFact]
    public void AnEdit_IsOneUndoStepOfTheLoad_KeepingTheTabsOwnAttributes()
    {
        Seed();
        var before = UndoSteps();
        var vm = Vm();
        vm.Calc.AddShot(0.45, 0.42);
        Assert.Equal(before + 1, UndoSteps());
        var e = Stored();
        Assert.Equal("shotgroup", e.Name.LocalName);
        Assert.Equal("4", (string?)e.Attribute("index"));
        Assert.Equal("true", (string?)e.Attribute("showinreport"));
        Assert.Equal(3, StoredSheet().Groups[0].Points.Count);

        _doc.Undo();
        vm.Update(LoadAppendix.Read(_doc).OfType<ShotGroupTab>().Single());
        Assert.Equal(2, vm.Calc.Group!.Points.Count);
    }

    [SampleFact]
    public void TheElementName_AndUnknownAttributes_AreKept()
    {
        var vm = Vm();   // <ShotGroup>
        var at = LoadAppendix.Read(_doc).OfType<ShotGroupTab>().Single().Position;
        var e = Stored();
        e.SetAttributeValue("future", "x");
        _doc.SetAppendixTab(at, e);
        vm.Update(LoadAppendix.Read(_doc).OfType<ShotGroupTab>().Single());
        vm.Calc.AddGroupCommand.Execute(null);
        Assert.Equal("ShotGroup", Stored().Name.LocalName);
        Assert.Equal("x", (string?)Stored().Attribute("future"));
        Assert.Equal("4", (string?)Stored().Attribute("index"));
    }

    [SampleFact]
    public void ADrag_IsOneUndoStep()
    {
        Seed();
        var before = UndoSteps();
        var vm = Vm();
        vm.Calc.BeginDrag();
        vm.Calc.MovePoint(0, 0.41, 0.41);
        vm.Calc.MovePoint(0, 0.42, 0.42);
        Assert.Equal(before, UndoSteps());   // nothing written while dragging
        vm.Calc.EndDrag();
        Assert.Equal(before + 1, UndoSteps());
        Assert.Equal(0.42, StoredSheet().Groups[0].Points[0].X, 9);
    }

    [SampleFact]
    public void Edits_SurviveTheLoadWriter()
    {
        Seed();
        var vm = Vm();
        vm.Calc.AddShot(0.45, 0.42);
        vm.Calc.ShowSd2 = true;
        var path = Path.Combine(_dir, "saved.grtload");
        GrtLoadFile.Save(_doc, path);
        var back = GrtLoadFile.Open(path);
        var tab = LoadAppendix.Read(back).OfType<ShotGroupTab>().Single();
        var sheet = ShotGroupFile.Sheet(LoadAppendix.Element(back, tab.Position)!);
        Assert.Equal(3, sheet.Groups[0].Points.Count);
        Assert.True(sheet.Groups[0].ShowSd2);
        Assert.Equal(400, sheet.Picture!.Width);
        Assert.True(tab.ShowInReport);
    }

    [SampleFact]
    public void ALockedLoad_TakesNoEdit_TheCalculatorShowsTheStoredSheetAgain()
    {
        Seed();
        var vm = Vm();
        _doc.Locked = true;
        vm.Calc.AddShot(0.45, 0.42);
        Assert.Equal(2, StoredSheet().Groups[0].Points.Count);
        Assert.Equal(2, vm.Calc.Group!.Points.Count);
        vm.MenuOpening();
        Assert.False(vm.RotateLeftCommand.CanExecute(null));
        Assert.False(vm.DeletePictureCommand.CanExecute(null));
        Assert.True(vm.SaveOriginalCommand.CanExecute(null));
    }

    [SampleFact]
    public void Menu_EnableRules()
    {
        var vm = Vm();   // no picture
        vm.MenuOpening();
        Assert.True(vm.OpenImageCommand.CanExecute(null));
        Assert.False(vm.SaveOriginalCommand.CanExecute(null));
        Assert.False(vm.SaveViewCommand.CanExecute(null));
        Assert.False(vm.SaveZoomCommand.CanExecute(null));
        Assert.False(vm.RotateLeftCommand.CanExecute(null));
        Assert.False(vm.RotateRightCommand.CanExecute(null));
        Assert.False(vm.DeletePictureCommand.CanExecute(null));
        Assert.True(vm.PointSizeToBulletCommand.CanExecute(null));   // the sample load has a bullet diameter
        Seed();
        vm.Update(LoadAppendix.Read(_doc).OfType<ShotGroupTab>().Single());
        vm.MenuOpening();
        Assert.True(vm.SaveOriginalCommand.CanExecute(null));
        Assert.True(vm.RotateRightCommand.CanExecute(null));
        Assert.True(vm.DeletePictureCommand.CanExecute(null));
    }

    [SampleFact]
    public void PointSizeToBullet_IsTheLoadsBulletDiameterInMm_OneUndoStep()
    {
        Seed();
        var before = UndoSteps();
        var dbul = _doc.GetNumber("projectile", "Dbul");
        Assert.True(dbul > 0);
        var vm = Vm();
        vm.PointSizeToBulletCommand.Execute(null);
        var unit = _doc.UnitOf("projectile", "Dbul");
        var mm = unit is "inch" or "in" ? dbul * 25.4 : dbul;
        Assert.Equal(mm, StoredSheet().PointSize, 6);
        Assert.Equal(before + 1, UndoSteps());
    }

    [SampleFact]
    public void OpenFromGallery_ListsTheLoadsPictures_AndTakesOne()
    {
        var vm = Vm();
        var pics = vm.GalleryPictures();
        Assert.Equal(["dot.png"], pics.Select(p => p.Name));   // sheet.xls is a file, not a picture
        vm.OpenFromGalleryCommand.Execute(pics[0]);
        var sheet = StoredSheet();
        Assert.Equal("dot.png", sheet.Picture!.Name);
        Assert.Equal((1, 1), (sheet.Picture.Width, sheet.Picture.Height));
        Assert.True(vm.Calc.HasPicture);
    }

    [SampleFact]
    public async Task OpenImage_TakesAPictureFile()
    {
        var path = Path.Combine(_dir, "t.png");
        File.WriteAllBytes(path, ShotGroupViewModelTests.Target(200, 100));
        _dialogs.PictureOpens.Enqueue(path);
        var vm = Vm();
        await vm.OpenImageCommand.ExecuteAsync(null);
        Assert.Equal(200, StoredSheet().Picture!.Width);
    }

    [SampleFact]
    public async Task SaveOriginal_WritesTheStoredPicture()
    {
        Seed();
        var vm = Vm();
        var path = Path.Combine(_dir, "orig.png");
        _dialogs.GallerySaves.Enqueue(path);
        await vm.SaveOriginalCommand.ExecuteAsync(null);
        Assert.Equal(StoredSheet().Picture!.Data, File.ReadAllBytes(path));
    }

    [SampleFact]
    public async Task SaveView_AndSaveZoom_UseTheViewsWriters()
    {
        Seed();
        var vm = Vm();
        var written = new List<string>();
        vm.ViewWriter = p => written.Add("view " + p);
        vm.ZoomWriter = p => written.Add("zoom " + p);
        vm.MenuOpening(640, 480, 0.5);
        Assert.Equal("current view & zoom (cropped) (640 × 480 px)", vm.SaveViewHeader);
        Assert.Equal("current zoom (50%)", vm.SaveZoomHeader);
        _dialogs.PictureSaves.Enqueue(Path.Combine(_dir, "a.png"));
        await vm.SaveViewCommand.ExecuteAsync(null);
        _dialogs.PictureSaves.Enqueue(Path.Combine(_dir, "b.png"));
        await vm.SaveZoomCommand.ExecuteAsync(null);
        Assert.Equal(["view " + Path.Combine(_dir, "a.png"), "zoom " + Path.Combine(_dir, "b.png")], written);
    }

    [SampleTheory]
    [InlineData("Shot group: Group 1", "Shot group- Group 1.png")]
    [InlineData("A.B [x] c", "A.B [x] c.png")]
    [InlineData("a/b\\c*d?e\"f<g>h|i", "a-b-c-d-e-f-g-h-i.png")]
    [InlineData("  ", "Shot group.png")]
    public void PictureFileName_ReplacesOnlyWhatTheOsRejects(string title, string expected) =>
        Assert.Equal(expected, ShotGroupTabViewModel.PictureFileName(title));

    [SampleFact]
    public async Task SaveView_SuggestsAValidFileName()
    {
        Seed();
        var vm = Vm();
        vm.ViewWriter = _ => { };
        await vm.SaveViewCommand.ExecuteAsync(null);
        Assert.Equal(ShotGroupTabViewModel.PictureFileName(vm.Calc.Sheet.Title), Assert.Single(_dialogs.PictureNames));
        Assert.DoesNotContain(':', _dialogs.PictureNames[0]);
    }

    [SampleFact]
    public async Task SaveOriginal_ABadPath_ShowsTheError()
    {
        Seed();
        var vm = Vm();
        _dialogs.GallerySaves.Enqueue(Path.Combine(_dir, "bad\0name.png"));
        await vm.SaveOriginalCommand.ExecuteAsync(null);
        Assert.Single(_dialogs.Errors);
    }

    [SampleFact]
    public async Task TheTabsCalculator_SharesTheAppsFolderPrefs()
    {
        Seed();
        var prefs = new ShotGroupPrefs();
        var vm = Assert.IsType<ShotGroupTabViewModel>(AppendixTabViewModel.For(LoadAppendix.Read(_doc).OfType<ShotGroupTab>().Single(),
            _doc, () => UnitSet.Metric, _dialogs, null, prefs));
        var path = Path.Combine(_dir, "t.png");
        File.WriteAllBytes(path, ShotGroupViewModelTests.Target(200, 100));
        _dialogs.PictureOpens.Enqueue(path);
        await vm.OpenImageCommand.ExecuteAsync(null);
        Assert.Equal(_dir, prefs.Folder);
    }

    [SampleFact]
    public void Rotate_TurnsThePictureAndTheShots_OneUndoStep()
    {
        Seed();
        var before = UndoSteps();
        var vm = Vm();
        vm.RotateRightCommand.Execute(null);
        var s = StoredSheet();
        Assert.Equal((300, 400), (s.Picture!.Width, s.Picture.Height));
        Assert.Equal(1 - 0.4, s.Groups[0].Points[0].X, 9);
        Assert.Equal(before + 1, UndoSteps());
        vm.RotateLeftCommand.Execute(null);
        Assert.Equal((400, 300), (StoredSheet().Picture!.Width, StoredSheet().Picture!.Height));
    }

    [SampleFact]
    public async Task Delete_AsksFirst_ThenResetsThePictureAndItsValues()
    {
        Seed();
        var vm = Vm();
        _dialogs.Confirms.Enqueue(false);
        await vm.DeletePictureCommand.ExecuteAsync(null);
        Assert.NotNull(StoredSheet().Picture);
        Assert.Contains("You are about to delete the image", _dialogs.Asked.Single());
        _dialogs.Confirms.Enqueue(true);
        await vm.DeletePictureCommand.ExecuteAsync(null);
        var s = StoredSheet();
        Assert.Null(s.Picture);
        Assert.Equal(0, s.RefDistanceMm);
        Assert.Equal(["Group 1"], s.Groups.Select(g => g.Name));
        Assert.Empty(s.Groups[0].Points);
        Assert.Equal("Group 1", s.Title);
        Assert.Equal("true", (string?)Stored().Attribute("showinreport"));
        _doc.Undo();
        Assert.NotNull(StoredSheet().Picture);
    }

    [SampleAvaloniaFact]
    public void TheView_HasGrtsMenu()
    {
        Seed();
        var vm = Vm();
        var view = new ShotGroupTabView { DataContext = vm };
        var w = new Window { Content = view, Width = 1000, Height = 700 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var menu = view.FieldMenu;
        view.RefreshMenu();
        var headers = menu.Items.Select(i => i is MenuItem m ? AltText.Plain(m.Header) : "-").ToList();
        Assert.Equal(
        [
            "Size shot markers to the bullet diameter", "-", "Open a picture from the gallery", "Open image…", "-",
            "Save the original image as…", "Save the group image as…", "-", "Rotate left", "Rotate right", "-", "Delete",
        ], headers);
        var gallery = (MenuItem)menu.Items[2]!;
        Assert.Equal(["dot.png"], gallery.Items.Cast<MenuItem>().Select(m => m.Header?.ToString()));
        var save = (MenuItem)menu.Items[6]!;
        Assert.Equal(2, save.Items.Count);
        Assert.StartsWith("current view & zoom (cropped)", ((MenuItem)save.Items[0]!).Header?.ToString());
        Assert.StartsWith("current zoom (", ((MenuItem)save.Items[1]!).Header?.ToString());
        w.Close();
    }

    [Fact]
    public void Rename_IsOneUndoStep_TheGroupsStay_ALaterEditKeepsTheNewTitle()
    {
        Seed();
        var vm = Vm();
        var before = UndoSteps();
        vm.CommitTitle("Bench 100 m");
        Assert.Equal("Bench 100 m", vm.Title);
        Assert.Equal("Bench 100 m", StoredSheet().Title);
        Assert.Equal(2, StoredSheet().Groups.Single().Points.Count);
        Assert.Equal("true", (string?)Stored().Attribute("showinreport"));
        Assert.Equal(before + 1, UndoSteps());
        vm.Calc.RotateRightCommand.Execute(null);   // a calculator edit afterwards writes the sheet again
        Assert.Equal("Bench 100 m", StoredSheet().Title);
    }
}

/// <summary>The gallery's "Add as new shot group" and the "+" menu's Shot group item, through the load's view model.</summary>
public sealed class ShotGroupTabAddTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly LoadDocument _doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder));
    readonly DocumentViewModel _vm;

    public ShotGroupTabAddTests()
    {
        _ws.Add(_doc);
        _vm = new DocumentViewModel(_ws, _doc, _noDb, TestUserDb.Unused(), _dialogs, a => a());
    }

    public void Dispose() { _vm.Dispose(); _ws.Dispose(); _noDb.Dispose(); }

    [SampleFact]
    public void Gallery_AddAsNewShotGroup_SwitchesToTheNewTab()
    {
        var gallery = _vm.AppendixTabs.OfType<GalleryTabViewModel>().Single();
        gallery.Click(gallery.Cards[0], false);   // dot.png
        gallery.AddShotGroupCommand.Execute(null);
        var added = Assert.IsType<ShotGroupTabViewModel>(_vm.AppendixTabs[^1]);
        Assert.Equal("Shot group: dot.png", added.Title);
        Assert.Equal(_vm.AppendixTabs.Count, _vm.SelectedTab);
        Assert.True(added.Calc.HasPicture);
    }

    [SampleFact]
    public void PlusMenu_ShotGroup_IsEnabled_AddsAnEmptyShotGroupTab_AndSelectsIt()
    {
        var item = _vm.AddMenuItems().OfType<TabMenuItem>().Single(i => i.Header == "New shot group (calculator)…");
        Assert.True(item.IsEnabled);
        item.Command!.Execute(null);
        var added = Assert.IsType<ShotGroupTabViewModel>(_vm.AppendixTabs[^1]);
        Assert.Equal("Shot group", added.Title);
        Assert.False(added.Calc.HasPicture);
        Assert.Equal(["Group 1"], added.Calc.GroupNames);
        Assert.Equal(_vm.AppendixTabs.Count, _vm.SelectedTab);
        _doc.Locked = true;
        Assert.False(_vm.AddMenuItems().OfType<TabMenuItem>().Single(i => i.Header == "New shot group (calculator)…").IsEnabled);
    }
}
