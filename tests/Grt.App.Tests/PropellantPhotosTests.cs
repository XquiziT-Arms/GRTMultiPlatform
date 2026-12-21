// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using SkiaSharp;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's propellant pictures: the Picture and Detail picture tabs of the Propellant Database window, and the
/// editor's Set picture.. / Select picture.. / Delete picture (PropellantPhoto).</summary>
public sealed class PropellantPhotosTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtphoto-").FullName;
    readonly TempUserDb _user = new();

    public void Dispose()
    {
        _user.Dispose();
        Directory.Delete(_tmp, recursive: true);
    }

    static byte[] Picture(SKEncodedImageFormat format, int w = 40, int h = 30)
    {
        using var bitmap = new SKBitmap(w, h);
        bitmap.Erase(SKColors.Red);
        return bitmap.Encode(format, 90).ToArray();
    }

    static readonly byte[] Jpeg = Picture(SKEncodedImageFormat.Jpeg);
    static bool IsJpeg(byte[]? data) => data is [0xFF, 0xD8, ..];

    ReloadingDb Db()
    {
        var b64 = Convert.ToBase64String(Jpeg);
        return ReloadingDb.Open(GrtTestDb.Create(_tmp,
            "INSERT INTO image(uuid,name,data,geloescht) VALUES('aaa','Hodgdon H4831 S.jpg','" + b64 + "',0)," +
            "('bbb','Hodgdon H4831 D.jpg','" + b64 + "',0),('ccc','Vihtavuori N550 S.jpg','" + b64 + "',0);",
            "INSERT INTO propellant(id,mname,pname,lotid,mode,imageUuid,imageDetailUuid) VALUES" +
            "(1,'Hodgdon','H4831','','','aaa','bbb'),(2,'Hodgdon','H4350','','','','');"));
    }

    static UserEntry Propellant(string uuid = "", string detail = "") =>
        UserEntry.FromValues([("mname", "M"), ("pname", "P"), ("imageUuid", uuid), ("imageDetailUuid", detail)]);

    string File(string name, byte[] data)
    {
        var path = Path.Combine(_tmp, name);
        System.IO.File.WriteAllBytes(path, data);
        return path;
    }

    [Fact]
    public void ToJpeg_KeepsAJpeg_ConvertsOtherPictures_NullForNoPicture()
    {
        Assert.Same(Jpeg, GalleryImages.ToJpeg(Jpeg));
        Assert.True(IsJpeg(GalleryImages.ToJpeg(Picture(SKEncodedImageFormat.Png))));
        Assert.Null(GalleryImages.ToJpeg("not a picture"u8.ToArray()));
        Assert.Null(GalleryImages.ToJpeg([]));
    }

    [AvaloniaFact]
    public void Set_ReadsAPictureFile_AsJpeg_IntoTheCurrentTab()
    {
        var d = new FakeDialogs();
        d.PictureOpens.Enqueue(File("My powder.png", Picture(SKEncodedImageFormat.Png)));
        var vm = new PropellantPhotosViewModel(Propellant("aaa"), null, d) { Index = 1 };
        Assert.False(vm.HasImage);
        Assert.False(vm.DeleteCommand.CanExecute(null));

        vm.SetCommand.Execute(null);

        Assert.Empty(d.Errors);
        Assert.True(IsJpeg(vm.Data));
        Assert.True(vm.HasImage);
        Assert.True(vm.DeleteCommand.CanExecute(null));
        var r = vm.Apply(Propellant("aaa"));
        Assert.Equal("aaa", r.Get("imageUuid"));   // the other tab's picture is kept
        Assert.Matches("^[0-9a-f]{32}$", r.Get("imageDetailUuid"));
        Assert.Equal("My powder.jpg", r.Child(PropellantPhoto.Detail)!.Get("name"));
        Assert.True(IsJpeg(PropellantPhoto.Get(r, PropellantPhoto.Detail, null)));
    }

    [AvaloniaFact]
    public void Set_NoPictureFile_SaysSo_AndChangesNothing()
    {
        var d = new FakeDialogs();
        d.PictureOpens.Enqueue(File("notes.txt", "hello"u8.ToArray()));
        var vm = new PropellantPhotosViewModel(Propellant(), null, d);
        vm.SetCommand.Execute(null);
        Assert.Contains("notes.txt", Assert.Single(d.Errors));
        Assert.Null(vm.Data);
        var unchanged = Propellant("keep");
        Assert.Same(unchanged, vm.Apply(unchanged));
    }

    [AvaloniaFact]
    public void Select_TakesOneOfGrtsPictures_DeleteRemovesIt()
    {
        using var db = Db();
        var d = new FakeDialogs { PictureSelectAnswer = "ccc" };
        var vm = new PropellantPhotosViewModel(Propellant(), db, d);
        vm.SelectCommand.Execute(null);
        Assert.NotNull(d.LastPictureSelect);
        Assert.Equal(Jpeg, vm.Data);
        Assert.NotNull(vm.Image);
        Assert.Equal("ccc", vm.Apply(Propellant()).Get("imageUuid"));

        vm.DeleteCommand.Execute(null);
        Assert.Null(vm.Data);
        Assert.False(vm.HasImage);
        Assert.Equal("", vm.Apply(Propellant("ccc")).Get("imageUuid"));
    }

    [AvaloniaFact]
    public void Show_WritesTheJpeg_ForTheSystemViewer()
    {
        using var db = Db();
        string? opened = null;
        var vm = new PropellantPhotosViewModel(Propellant("aaa"), db, new FakeDialogs())
        {
            Opener = p => { opened = p; return true; },
        };
        Assert.True(vm.ShowCommand.CanExecute(null));
        vm.ShowCommand.Execute(null);
        Assert.Equal("M P S.jpg", Path.GetFileName(opened));
        Assert.True(IsJpeg(System.IO.File.ReadAllBytes(opened!)));
    }

    // How far the mean colour of a region is from plain red (0 = red).
    static double OffRed(SKBitmap b, SKRectI r)
    {
        double sum = 0;
        for (var y = r.Top; y < r.Bottom; y++)
            for (var x = r.Left; x < r.Right; x++)
            {
                var c = b.GetPixel(x, y);
                sum += Math.Abs(255 - c.Red) + c.Green + c.Blue;
            }
        return sum / (r.Width * r.Height);
    }

    [AvaloniaFact]
    public void Watermark_PutsTheIconInTheBottomRightCorner_OnlyThere()
    {
        var photo = Picture(SKEncodedImageFormat.Jpeg, 400, 300);
        var marked = PowderWatermark.Mark(photo);
        Assert.True(IsJpeg(marked));
        Assert.NotEqual(photo, marked);
        using var b = SKBitmap.Decode(marked);
        Assert.Equal((400, 300), (b.Width, b.Height));
        var size = (int)Math.Round(300 * PowderWatermark.SizeFraction);   // 48 px, 6 px from the edges
        Assert.True(OffRed(b, SKRectI.Create(400 - 6 - size, 300 - 6 - size, size, size)) > 20);
        Assert.True(OffRed(b, SKRectI.Create(0, 0, 200, 150)) < 10);

        Assert.Same(Jpeg, PowderWatermark.Mark(Jpeg));   // 40 x 30: too small to mark
        var junk = "not a picture"u8.ToArray();
        Assert.Same(junk, PowderWatermark.Mark(junk));
    }

    // GRT's standard "S" shot: a steel inch rule along the top, a tick every 7.4 px (0.01 in), every fifth tick long
    // and running off the top, a dark shadow under the rule from y = 89, grey card below.
    static SKBitmap RulerPhoto()
    {
        var b = new SKBitmap(900, 800, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var c = new SKCanvas(b);
        c.Clear(new SKColor(130, 130, 130));
        using var steel = new SKPaint { Color = new SKColor(210, 210, 210) };
        using var shadow = new SKPaint { Color = new SKColor(25, 25, 25) };
        using var tick = new SKPaint { Color = new SKColor(30, 30, 30) };
        c.DrawRect(0, 0, 900, 89, steel);
        c.DrawRect(0, 89, 900, 8, shadow);
        for (var i = 0; 3 + i * 7.4 < 898; i++)
        {
            var x = (float)Math.Round(3 + i * 7.4);
            c.DrawRect(x, i % 5 == 0 ? 0 : i % 5 is 2 or 3 ? 28 : 50, 2, 89, tick);
        }
        return b;
    }

    static int Whites(SKBitmap b, SKRectI r)
    {
        var n = 0;
        for (var y = r.Top; y < r.Bottom; y++)
            for (var x = r.Left; x < r.Right; x++)
                if (b.GetPixel(x, y) is { Red: > 220, Green: > 220, Blue: > 220 }) n++;
        return n;
    }

    [AvaloniaFact]
    public void RulerScale_FindsTheStandardInchRule_AndNumbersItUnderTheLongTicks()
    {
        using var rule = RulerPhoto();
        var r = RulerScale.Find(rule);
        Assert.NotNull(r);
        Assert.Equal(89, r.Value.Bottom);
        Assert.InRange(r.Value.Tick, 7.3, 7.5);
        Assert.InRange(r.Value.Long, 36.5, 37.5);
        Assert.InRange(r.Value.First, 3, 5);

        // shown with the mark, there is white lettering under the 0.1 in tick (about x = 78), where the card was grey
        var photo = ShotGroupImages.Encoded(rule, SKEncodedImageFormat.Jpeg, GalleryImages.JpegQuality)!;
        using var shown = SKBitmap.Decode(PowderWatermark.Mark(photo));
        using var plain = SKBitmap.Decode(photo);
        var under = SKRectI.Create(64, 92, 30, 24);
        Assert.Equal(0, Whites(plain, under));
        Assert.True(Whites(shown, under) > 10);

        // no rule, nothing to number: a plain photo, and a bright one with no ticks or shadow
        using var red = SKBitmap.Decode(Picture(SKEncodedImageFormat.Jpeg, 400, 300));
        Assert.Null(RulerScale.Find(GalleryImages.Flatten(red)));
        using var white = new SKBitmap(900, 800, SKColorType.Rgba8888, SKAlphaType.Opaque);
        white.Erase(SKColors.White);
        Assert.Null(RulerScale.Find(white));
        Assert.False(RulerScale.Draw(white));
    }

    [AvaloniaFact]
    public void DbPhotos_ShowAndOpenWithTheMark_StoredAndUserPicturesUnchanged()
    {
        var big = Picture(SKEncodedImageFormat.Jpeg, 400, 300);
        using var db = ReloadingDb.Open(GrtTestDb.Create(_tmp,
            "INSERT INTO image(uuid,name,data,geloescht) VALUES('big','Hodgdon H4831 S.jpg','" + Convert.ToBase64String(big) + "',0);",
            "INSERT INTO propellant(id,mname,pname,lotid,mode,imageUuid,imageDetailUuid) VALUES(1,'Hodgdon','H4831','','','big','');"));
        string? opened = null;
        var vm = new PropellantPhotosViewModel(Propellant("big"), db, new FakeDialogs()) { Opener = p => { opened = p; return true; } };
        Assert.Equal(big, vm.Data);   // the stored photo
        Assert.NotEqual(big, vm.Shown);
        Assert.NotNull(vm.Image);
        vm.ShowCommand.Execute(null);
        Assert.Equal(vm.Shown, System.IO.File.ReadAllBytes(opened!));
        Assert.Equal(big, db.Image("big"));

        var picks = new PictureSelectViewModel(db);
        picks.Selected = picks.Items.Single();
        Assert.NotNull(picks.Preview);

        var d = new FakeDialogs();
        d.PictureOpens.Enqueue(File("My can.jpg", big));
        var mine = new PropellantPhotosViewModel(Propellant("big"), db, d);
        mine.SetCommand.Execute(null);
        Assert.Equal(big, mine.Shown);   // the user's own picture: no mark
    }

    [AvaloniaFact]
    public void PictureSelect_FiltersByEveryWord_AndPreviewsTheSelected()
    {
        using var db = Db();
        var vm = new PictureSelectViewModel(db);
        Assert.Equal(3, vm.Items.Count);
        vm.Filter = "h4831 d.jpg";
        Assert.Equal("Hodgdon H4831 D.jpg", Assert.Single(vm.Items).Name);
        Assert.False(vm.CanSelect);
        Assert.Null(vm.Preview);
        vm.Selected = vm.Items[0];
        Assert.True(vm.CanSelect);
        Assert.NotNull(vm.Preview);
        vm.Filter = "";
        Assert.Equal(3, vm.Items.Count);
    }

    [AvaloniaFact]
    public void Editor_HasPictures_OnlyForAPropellant_AndSavesThem()
    {
        var d = new FakeDialogs { PictureSelectAnswer = "aaa" };
        using var db = Db();
        var bullet = new EntryEditorViewModel("projectile", UserEntry.FromValues([("mname", "M"), ("pname", "B")]),
            () => UnitSet.Metric, "t", db, d);
        Assert.False(bullet.HasPhotos);
        var vm = new EntryEditorViewModel("propellant", Propellant(), () => UnitSet.Metric, "t", db, d);
        Assert.True(vm.HasPhotos);
        Assert.True(vm.WindowHeight > bullet.WindowHeight);
        vm.Photos!.Index = 1;
        vm.Photos.SelectCommand.Execute(null);
        var r = vm.Result();
        Assert.Equal("aaa", r.Get("imageDetailUuid"));
        Assert.Equal("", r.Get("imageUuid"));
    }

    /// <summary>GRT's propellant list shows a picture icon on each powder with a Picture,
    /// a link to its .jpg; a click opens it in the system viewer.</summary>
    [AvaloniaFact]
    public void DbWindow_PropellantList_PictureIcon_LinksToTheJpg()
    {
        var b64 = Convert.ToBase64String(Jpeg);
        using var db = ReloadingDb.Open(GrtTestDb.Create(_tmp,
            "INSERT INTO image(uuid,name,data,geloescht) VALUES('aaa','Hodgdon H4831 S.jpg','" + b64 + "',0);",
            "INSERT INTO propellant(id,mname,pname,lotid,mode,imageUuid,imageDetailUuid) VALUES" +
            "(1,'Hodgdon','H4831','','','aaa',''),(2,'Hodgdon','H4350','','','',''),(3,'Hodgdon','H322','','','gone','');"));
        _user.Db.Add("propellant", PropellantPhoto.Set(UserEntry.FromValues([("mname", "Hodgdon"), ("pname", "Mine")]),
            PropellantPhoto.Picture, "My can.jpg", Jpeg, DateTime.Now, "t"));
        string? opened = null;
        var vm = DbPickerViewModel.Create(db, _user.Db, "propellant", new FakeDialogs(), () => UnitSet.Metric, standalone: true);
        vm.PictureOpener = p => { opened = p; return true; };
        vm.SearchText = "hodgdon";
        var rows = vm.Rows.Where(r => r.Item != null).ToDictionary(r => r.Item!.Name);
        Assert.All(rows.Values, r => Assert.True(r.HasPictureColumn));
        Assert.Equal("Hodgdon H4831 S.jpg", rows["H4831"].Picture);
        Assert.Equal("My can.jpg", rows["Mine"].Picture);   // the user's own picture
        Assert.False(rows["H4350"].HasPicture);
        Assert.False(rows["H322"].HasPicture);   // its picture is missing from the DB

        var w = new DbWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var icons = w.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("pictureLink")).ToList();
        Assert.Equal(["H4831", "Mine"], icons.Where(b => b.IsEffectivelyVisible)
            .Select(b => ((PickerRow)b.DataContext!).Item!.Name).Order());
        var h4831 = icons.First(b => ((PickerRow)b.DataContext!).Item?.Name == "H4831");
        Assert.Equal("Hodgdon H4831 S.jpg", ToolTip.GetTip(h4831));

        h4831.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Hodgdon H4831 S.jpg", Path.GetFileName(opened));
        Assert.Equal(Jpeg, System.IO.File.ReadAllBytes(opened!));
        w.Close();
    }

    [AvaloniaFact]
    public void DbWindow_PropellantTabs_ShowTheChart_ThePicture_AndTheDetailPicture()
    {
        using var db = Db();
        var vm = DbPickerViewModel.Create(db, _user.Db, "propellant", new FakeDialogs(), () => UnitSet.Metric, standalone: true);
        vm.SearchText = "h4831";
        var w = new DbWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        vm.SelectedRow = vm.Rows.First(r => r.Item != null);
        Dispatcher.UIThread.RunJobs();
        var chart = w.FindControl<PropellantChartView>("PropellantChart")!;
        var photo = w.FindControl<Avalonia.Controls.Image>("PropellantPhoto")!;
        Assert.True(chart.IsEffectivelyVisible);
        Assert.False(photo.IsEffectivelyVisible);

        vm.PropellantTab = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.False(chart.IsEffectivelyVisible);
        Assert.True(photo.IsEffectivelyVisible);
        Assert.NotNull(photo.Source);
        Assert.Equal(0, vm.Details!.Photos!.Index);

        vm.PropellantTab = 2;
        Assert.Equal(1, vm.Details.Photos.Index);
        vm.SearchText = "h4350";   // another propellant keeps the tab
        vm.SelectedRow = vm.Rows.First(r => r.Item != null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, vm.Details!.Photos!.Index);
        Assert.Null(photo.Source);   // it has no picture
        w.Close();
    }
}
