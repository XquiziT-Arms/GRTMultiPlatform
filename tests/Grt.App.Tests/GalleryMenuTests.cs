// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using SkiaSharp;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's gallery menu on the view model: enable rules, each item's edit as one undo
/// step, and the edits kept through the load writer.</summary>
public sealed class GalleryMenuTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtgallery-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly GalleryClipboard _clipboard = new();
    readonly LoadDocument _doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder));
    readonly GalleryTabViewModel _vm;

    public GalleryMenuTests() => _vm = Vm(_doc);

    public void Dispose()
    {
        _vm.Dispose();
        Directory.Delete(_dir, true);
    }

    GalleryTabViewModel Vm(LoadDocument doc) =>
        new((GalleryTab)LoadAppendix.Read(doc).Single(t => t is GalleryTab), doc, _dialogs, _clipboard);

    GalleryTab Stored(LoadDocument? doc = null) => LoadAppendix.Read(doc ?? _doc).OfType<GalleryTab>().Single();
    IEnumerable<string> Names(LoadDocument? doc = null) => Stored(doc).Items.Select(i => i.Name);
    IEnumerable<bool> Selection => _vm.Cards.Select(c => c.IsSelected);

    static byte[] Png(int w, int h)
    {
        using var b = new SKBitmap(w, h);
        b.Erase(SKColors.Red);
        using (var c = new SKCanvas(b)) c.DrawRect(0, 0, w / 2f, h / 2f, new SKPaint { Color = SKColors.Blue });   // top-left quarter
        using var data = b.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    string File(string name, byte[] data)
    {
        var p = Path.Combine(_dir, name);
        System.IO.File.WriteAllBytes(p, data);
        return p;
    }

    // a gallery whose first item is a real 30 x 20 picture
    GalleryTabViewModel WithPhoto(LoadDocument doc)
    {
        var tab = LoadAppendix.Element(doc, 0)!;
        doc.SetAppendixTab(0, GalleryEdit.Replace(tab, 0, GalleryImages.Picture("photo.png", Png(30, 20))!));
        return Vm(doc);
    }

    GalleryTab SavedAndRead(LoadDocument doc)
    {
        var path = Path.Combine(_dir, "saved.grtload");
        GrtLoadFile.Save(doc, path);
        return LoadAppendix.Read(GrtLoadFile.Open(path)).OfType<GalleryTab>().Single();
    }

    [SampleFact]
    public void EnableRules_FollowGrt()
    {
        bool[] Enabled() =>
        [
            _vm.ShowCommand.CanExecute(null), _vm.RenameCommand.CanExecute(null), _vm.AddShotGroupCommand.CanExecute(null),
            _vm.RotateLeftCommand.CanExecute(null), _vm.RotateRightCommand.CanExecute(null), _vm.AddCommand.CanExecute(null),
            _vm.SaveAsCommand.CanExecute(null), _vm.CutCommand.CanExecute(null), _vm.CopyCommand.CanExecute(null),
            _vm.PasteCommand.CanExecute(null), _vm.DeleteCommand.CanExecute(null), _vm.SelectAllCommand.CanExecute(null),
        ];
        //                 show   name   shotgrp rotL   rotR   add   save   cut    copy   paste delete all
        Assert.Equal([false, false, false, false, false, true, false, false, false, true, true, true], Enabled());   // Delete and Paste always (GRT)
        _vm.Click(_vm.Cards[0], false);   // a picture
        Assert.Equal([true, true, true, true, true, true, true, true, true, true, true, true], Enabled());
        _vm.Click(_vm.Cards[1], false);   // a file
        Assert.Equal([true, true, false, false, false, true, true, true, true, true, true, true], Enabled());
        _vm.SelectAllCommand.Execute(null);
        Assert.Equal(2, _vm.SelCount);
        Assert.Equal([false, false, false, false, false, true, false, true, true, true, true, true], Enabled());
        _doc.Locked = true;
        _vm.MenuOpening();
        Assert.Equal([false, false, false, false, false, false, false, false, true, false, false, true], Enabled());
    }

    [SampleFact]
    public void Click_SelectsOne_ToggleAdds_RightClickKeepsASelection()
    {
        _vm.Click(_vm.Cards[0], false);
        _vm.Click(_vm.Cards[1], true);
        Assert.Equal([true, true], Selection);
        _vm.SelectForMenu(_vm.Cards[1]);
        Assert.Equal([true, true], Selection);
        _vm.Click(_vm.Cards[0], true);
        _vm.SelectForMenu(_vm.Cards[0]);
        Assert.Equal([true, false], Selection);
    }

    [SampleFact]
    public async Task Rename_AsksWithTheName_WritesOneUndoStep()
    {
        _vm.Click(_vm.Cards[1], false);
        _dialogs.TextAnswers.Enqueue("Load sheet & notes.xls");
        await _vm.RenameCommand.ExecuteAsync(null);
        Assert.Equal(("Change Name/Description…", "sheet.xls"), Assert.Single(_dialogs.TextsAsked));
        Assert.Equal(["dot.png", "Load sheet & notes.xls"], Names());
        Assert.Equal("Load sheet & notes.xls (0 × 0 px, 0 KB)", _vm.Cards[1].Header);
        Assert.True(_vm.Cards[1].IsSelected);
        _doc.Undo();
        _vm.Update(LoadAppendix.Read(_doc).OfType<GalleryTab>().Single());
        Assert.Equal(["dot.png", "sheet.xls"], Names());
        Assert.Equal("sheet.xls (0 × 0 px, 0 KB)", _vm.Cards[1].Header);

        await _vm.RenameCommand.ExecuteAsync(null);   // cancelled
        Assert.Equal(["dot.png", "sheet.xls"], Names());
    }

    [SampleFact]
    public void Rotate_TurnsThePicture_StoresJpeg92()
    {
        using var vm = WithPhoto(_doc);
        vm.Click(vm.Cards[0], false);
        vm.RotateRightCommand.Execute(null);
        var item = Stored().Items[0];
        Assert.Equal(("photo.png", "jpeg", 20, 30), (item.Name, item.Type, item.Width, item.Height));
        using (var b = SKBitmap.Decode(item.Data))
        {
            Assert.Equal((20, 30), (b.Width, b.Height));
            Assert.True(b.GetPixel(15, 5).Blue > 200, "the blue top-left quarter turns to the top right");
            Assert.True(b.GetPixel(5, 5).Red > 200, "red where the bottom-left was");
        }
        vm.RotateLeftCommand.Execute(null);
        Assert.Equal((30, 20), (Stored().Items[0].Width, Stored().Items[0].Height));
        _doc.Undo();
        Assert.Equal((20, 30), (Stored().Items[0].Width, Stored().Items[0].Height));
    }

    [SampleAvaloniaFact]
    public void AnEdit_KeepsTheDecodedPicturesItDidNotChange()   // every edit decoded every picture again
    {
        using var vm = WithPhoto(_doc);
        var photo = vm.Cards[0].Image;
        Assert.NotNull(photo);
        vm.Click(vm.Cards[1], false);
        _dialogs.TextAnswers.Enqueue("other.xls");
        vm.RenameCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.Equal("other.xls", Stored().Items[1].Name);
        Assert.Same(photo, vm.Cards[0].Image);
        vm.Click(vm.Cards[0], false);
        vm.RotateRightCommand.Execute(null);
        Assert.NotSame(photo, vm.Cards[0].Image);
        Assert.Equal((20, 30), (vm.Cards[0].Image!.PixelSize.Width, vm.Cards[0].Image!.PixelSize.Height));
    }

    [SampleFact]
    public async Task Add_AddsPicturesScaledToFit1600_AndOtherFiles()
    {
        _dialogs.GalleryOpens.Enqueue([File("big.png", Png(3200, 800)), File("notes.txt", [65, 66])]);
        await _vm.AddCommand.ExecuteAsync(null);
        var items = Stored().Items;
        Assert.Equal(["dot.png", "sheet.xls", "big.png", "notes.txt"], items.Select(i => i.Name));
        Assert.Equal(("jpeg", 1600, 400), (items[2].Type, items[2].Width, items[2].Height));
        Assert.Equal([true, false], items.Skip(2).Select(i => i.IsPicture));
        Assert.Equal([65, 66], items[3].Data);
        Assert.Equal([false, false, true, true], Selection);
    }

    [SampleFact]
    public void AddPicker_OpensOnAllFiles()
    {
        Assert.Equal(["*"], Dialogs.GalleryAddFilter[0].Patterns);
        Assert.Equal("All files", Dialogs.GalleryAddFilter[0].Name);
        Assert.Contains("*.png", Dialogs.GalleryAddFilter[1].Patterns!);
    }

    [SampleFact]
    public async Task Drop_AddsPicturesAndFiles()
    {
        await _vm.AddDroppedAsync([File("shot.png", Png(4, 4)), File("trace.ptc", [1, 2, 3]), Path.Combine(_dir, "gone.png")]);
        var items = Stored().Items;
        Assert.Equal(["dot.png", "sheet.xls", "shot.png", "trace.ptc"], items.Select(i => i.Name));
        Assert.Equal([true, false], items.Skip(2).Select(i => i.IsPicture));
        Assert.Equal((128, 128), (items[3].Width, items[3].Height));
        Assert.Equal([1, 2, 3], items[3].Data);
        Assert.Equal("PTC", _vm.Cards[3].Extension);
    }

    // a file bigger than MaxFileBytes, without writing its bytes
    string Big(string name)
    {
        var p = Path.Combine(_dir, name);
        using (var f = System.IO.File.Create(p)) f.SetLength(GalleryImages.MaxFileBytes + 1);
        return p;
    }

    /// <summary>A huge picture or file is refused with a message, not read whole or decoded.</summary>
    [SampleFact]
    public async Task Add_RefusesHugePicturesAndFiles()
    {
        _dialogs.GalleryOpens.Enqueue([File("huge.png", GalleryImagesTests.PngHeader(30000, 30000)), Big("big.png"),
            File("shot.png", Png(4, 4))]);
        await _vm.AddCommand.ExecuteAsync(null);
        Assert.Equal(["dot.png", "sheet.xls", "shot.png"], Names());
        Assert.Contains(_dialogs.Errors, e => e.Contains("huge.png") && e.Contains("big.png"));
    }

    [SampleFact]
    public async Task Drop_RefusesHugePicturesAndFiles()
    {
        await _vm.AddDroppedAsync([File("huge.png", GalleryImagesTests.PngHeader(30000, 30000)), Big("big.ptc"),
            File("trace.ptc", [1, 2, 3])]);
        Assert.Equal(["dot.png", "sheet.xls", "trace.ptc"], Names());
        Assert.Contains(_dialogs.Errors, e => e.Contains("huge.png") && e.Contains("big.ptc"));
    }

    [SampleFact]
    public async Task SaveAs_SuggestsTheName_WritesJpegPngOrTheBytes()
    {
        using var vm = WithPhoto(_doc);
        vm.Click(vm.Cards[0], false);
        var png = Path.Combine(_dir, "out.png");
        _dialogs.GallerySaves.Enqueue(png);
        await vm.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal(("photo.png", true), _dialogs.GallerySaveNames[0]);
        using (var codec = SKCodec.Create(png)) Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);

        var jpg = Path.Combine(_dir, "out.jpg");
        _dialogs.GallerySaves.Enqueue(jpg);
        await vm.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal(Stored().Items[0].Data, System.IO.File.ReadAllBytes(jpg));   // stored JPEG as is

        vm.Click(vm.Cards[1], false);
        var xls = Path.Combine(_dir, "out.xls");
        _dialogs.GallerySaves.Enqueue(xls);
        await vm.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal(("sheet.xls", false), _dialogs.GallerySaveNames[2]);
        Assert.Equal([0, 1, 2, 3], System.IO.File.ReadAllBytes(xls));
    }

    [SampleFact]
    public async Task Show_WritesATempFile_AndOpensIt_ReportsAFailure()
    {
        var opened = new List<string>();
        _vm.Opener = p => { opened.Add(p); return true; };
        _vm.Click(_vm.Cards[0], false);
        await _vm.ShowCommand.ExecuteAsync(null);
        Assert.Equal("dot.jpg", Path.GetFileName(Assert.Single(opened)));
        using (var codec = SKCodec.Create(opened[0])) Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);

        _vm.Opener = _ => false;
        _vm.Click(_vm.Cards[1], false);
        await _vm.ShowCommand.ExecuteAsync(null);
        Assert.Contains("sheet.xls", Assert.Single(_dialogs.Errors));
    }

    /// <summary>A .grtrace in the gallery goes to the program the system associates with it (GRTrace
    /// on his PC), as GRT does; it used to get the "not a picture or document" message.</summary>
    [SampleFact]
    public async Task Show_HandsAGrtraceFile_ToTheAssociatedProgram()
    {
        await _vm.AddDroppedAsync([File("ladder.grtrace", [1, 2, 3])]);
        var opened = new List<string>();
        _vm.Opener = p => { opened.Add(p); return true; };
        _vm.Click(_vm.Cards[2], false);
        await _vm.ShowCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.Errors);
        var path = Assert.Single(opened);
        Assert.Equal("ladder.grtrace", Path.GetFileName(path));   // its own extension picks the program
        Assert.Equal([1, 2, 3], System.IO.File.ReadAllBytes(path));
    }

    // The count box after the tab title follows what is added or removed.
    [SampleFact]
    public async Task Count_FollowsCutAndPaste()
    {
        Assert.Equal(2, _vm.ItemCount);
        var changed = 0;
        _vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(_vm.ItemCount)) changed++; };
        _vm.Click(_vm.Cards[1], false);
        await _vm.CutCommand.ExecuteAsync(null);
        Assert.Equal(1, _vm.ItemCount);
        await _vm.PasteCommand.ExecuteAsync(null);
        Assert.Equal(2, _vm.ItemCount);
        Assert.True(changed >= 2);
    }

    [SampleFact]
    public async Task CutAndPaste_MoveItemsToAnotherLoad_CopyKeepsThem()
    {
        var other = AppendixFixture.Doc(Samples.Load(Samples.Ladder));
        using var target = Vm(other);
        _vm.Click(_vm.Cards[1], false);
        await _vm.CopyCommand.ExecuteAsync(null);
        Assert.Equal(["dot.png", "sheet.xls"], Names());

        _vm.SelectAllCommand.Execute(null);
        await _vm.CutCommand.ExecuteAsync(null);
        Assert.Empty(Names());
        Assert.True(_vm.IsEmpty);

        await target.PasteCommand.ExecuteAsync(null);
        Assert.Equal(["dot.png", "sheet.xls", "dot.png", "sheet.xls"], Names(other));
        Assert.Equal([false, false, true, true], target.Cards.Select(c => c.IsSelected));
        Assert.Equal(Stored(other).Items[0].Data, Stored(other).Items[2].Data);

        _doc.Undo();
        Assert.Equal(["dot.png", "sheet.xls"], Names());
    }

    [SampleFact]
    public async Task Paste_TakesTheSystemClipboardFirst()
    {
        _clipboard.Items = [GalleryEdit.File("internal.ptc", [1])];
        _vm.ReadSystemClipboard = () => Task.FromResult<IReadOnlyList<XElement>?>([GalleryImages.Picture("noname.jpg", Png(2, 2))!]);
        await _vm.PasteCommand.ExecuteAsync(null);
        Assert.Equal(["dot.png", "sheet.xls", "noname.jpg"], Names());

        _vm.ReadSystemClipboard = () => Task.FromResult<IReadOnlyList<XElement>?>(null);
        await _vm.PasteCommand.ExecuteAsync(null);
        Assert.Equal(["dot.png", "sheet.xls", "noname.jpg", "internal.ptc"], Names());
    }

    [SampleFact]
    public async Task Copy_HandsTheItemsToTheSystemClipboard()
    {
        IReadOnlyList<GalleryItem>? written = null;
        _vm.WriteSystemClipboard = items => { written = items; return Task.CompletedTask; };
        _vm.SelectAllCommand.Execute(null);
        await _vm.CopyCommand.ExecuteAsync(null);
        Assert.Equal(["dot.png", "sheet.xls"], written!.Select(i => i.Name));
    }

    [SampleFact]
    public void Delete_TakesTheSelectionOut_WithoutAsking_UndoBringsItBack()
    {
        _vm.Click(_vm.Cards[0], false);
        _vm.DeleteCommand.Execute(null);
        Assert.Equal(["sheet.xls"], Names());
        Assert.Equal(0, _vm.SelCount);
        Assert.Empty(_dialogs.Errors);
        _doc.Undo();
        _vm.Update(Stored());
        Assert.Equal(["dot.png", "sheet.xls"], _vm.Cards.Select(c => c.Item.Name));
    }

    [SampleFact]
    public void AddShotGroup_AddsAShotGroupTabWithThePicture()
    {
        using var vm = WithPhoto(_doc);
        vm.Click(vm.Cards[0], false);
        vm.AddShotGroupCommand.Execute(null);
        var tabs = LoadAppendix.Read(_doc);
        var added = Assert.IsType<ShotGroupTab>(tabs[^1]);
        Assert.Equal("Shot group: photo.png", added.Title);
        var picture = LoadAppendix.Element(_doc, tabs.Count - 1)!.Element("picture")!;
        Assert.Equal(Stored().Items[0].Data, Convert.FromBase64String((string)picture.Attribute("data")!));
        Assert.Equal(("30", "20"), ((string?)picture.Attribute("width"), (string?)picture.Attribute("height")));
        _doc.Undo();
        Assert.DoesNotContain(LoadAppendix.Read(_doc), t => t.Title == "Shot group: photo.png");
    }

    [SampleFact]
    public async Task LockedLoad_TakesNoEdit()
    {
        _vm.SelectAllCommand.Execute(null);
        _doc.Locked = true;
        _vm.DeleteCommand.Execute(null);
        await _vm.AddDroppedAsync([File("shot.png", Png(4, 4))]);
        Assert.Equal(["dot.png", "sheet.xls"], Names());
    }

    [SampleFact]
    public async Task Edits_SurviveTheLoadWriter()
    {
        using var vm = WithPhoto(_doc);
        vm.Click(vm.Cards[0], false);
        vm.RotateRightCommand.Execute(null);
        _dialogs.TextAnswers.Enqueue("Target 100 m.png");
        await vm.RenameCommand.ExecuteAsync(null);
        vm.Click(vm.Cards[1], false);
        await vm.CopyCommand.ExecuteAsync(null);
        vm.DeleteCommand.Execute(null);
        await vm.AddDroppedAsync([File("trace.ptc", [7, 8])]);
        await vm.PasteCommand.ExecuteAsync(null);

        var g = SavedAndRead(_doc);
        Assert.Equal("Pictures", g.Title);
        Assert.Equal(["Target 100 m.png", "trace.ptc", "sheet.xls"], g.Items.Select(i => i.Name));
        Assert.Equal(("jpeg", 20, 30), (g.Items[0].Type, g.Items[0].Width, g.Items[0].Height));
        Assert.Equal(Stored().Items.Select(i => i.Data), g.Items.Select(i => i.Data));
        var stored = GrtLoadFile.Open(Path.Combine(_dir, "saved.grtload"));
        var xml = LoadAppendix.Element(stored, 0)!;
        Assert.Equal("Target%20100%20m.png", (string?)xml.Elements().First().Attribute("name"));
    }

    /// <summary>The Picture/Files tab's title is renamable like a note's: one undo step, kept on save.</summary>
    [SampleFact]
    public void CommitTitle_RenamesTheTab_AsOneUndoStep_KeptByTheLoadWriter()
    {
        _vm.CommitTitle("Chrono vs Sim");
        Assert.Equal("Chrono vs Sim", Stored().Title);
        Assert.Equal("Chrono vs Sim", _vm.Title);
        Assert.Equal("Chrono vs Sim", SavedAndRead(_doc).Title);
        _doc.Undo();
        Assert.Equal("Pictures", Stored().Title);
    }

    [SampleFact]
    public void CommitTitle_LockedLoad_KeepsTheTitle()
    {
        _doc.Locked = true;
        _vm.CommitTitle("Chrono vs Sim");
        Assert.Equal("Pictures", Stored().Title);
        Assert.Equal("Pictures", _vm.Title);
    }
}
