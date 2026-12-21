// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using SkiaSharp;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's ExportDrawingWin: page format and direction, size in the case-length
/// unit, colours/3D/glow, dimensioning, values table, pen size, Save image at 300 dpi.</summary>
public sealed class ExportDrawingTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grt-expdrw-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly List<string> _opened = [];

    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    static readonly (string, string)[] MauserVars =
    [
        ("cipname", "8 x 57 IS"), ("L1", "46.2"), ("L2", "48.9"), ("L3", "57"), ("L6", "82"), ("R", "1.3"),
        ("R1", "11.95"), ("E", "3.19"), ("E1", "10.5"), ("Emin", "0.9"), ("beta", "45"), ("P1", "11.94"),
        ("P2", "10.95"), ("H1", "9.08"), ("H2", "9.08"), ("G1", "8.22"), ("f", "0.3"), ("M", "25"),
        ("S", "62.01"), ("Pmax", "3900"),
    ];

    static void Mauser(LoadDocument doc)
    {
        foreach (var (n, v) in MauserVars) doc.SetVar("caliberfile", n, v);
    }

    static LoadDocument Mauser()
    {
        var doc = LoadDocument.CreateEmpty();
        Mauser(doc);
        return doc;
    }

    ExportDrawingViewModel Vm(ExportDrawingConfig? c = null, UnitDef? unit = null,
        Func<Func<string, string?>, UnitSet?, ExportDrawingConfig, byte[]?>? render = null)
    {
        var doc = Mauser();
        return new ExportDrawingViewModel(new ExportDrawingPrefs { Config = c ?? new() }, unit ?? UnitCatalog.Millimetre,
            _dialogs, n => doc.GetVar("caliberfile", n), UnitSet.Metric, "8 x 57 IS")
        {
            Render = render ?? DrawingPicture.Png,
            Opener = p => { _opened.Add(p); return true; },
        };
    }

    [Fact]
    public void Defaults_CustomAtTheMinimumSize_OnePixelPen()
    {
        var vm = Vm();
        Assert.Equal(DrawingExport.Custom, vm.Format.Format.Name);
        Assert.Equal(("100 mm", "100 mm"), (vm.WidthText, vm.HeightText));
        Assert.Equal(1, DrawingExport.PenPx(DrawingExport.ParseMm(vm.PenText, vm.Unit)));
        Assert.False(vm.DirectionEnabled);
        Assert.False(vm.Effect3DEnabled);
        Assert.True(vm.CanSave);
        Assert.DoesNotContain(vm.Formats, f => f.Format.IsSeparator);
        Assert.Contains(vm.Formats, f => f.Caption == "DIN A4 - 210 mm x 297 mm");
    }

    [Fact]
    public void Format_SetsTheSize_LandscapeSwaps_PrefsKept()
    {
        var prefs = new ExportDrawingPrefs();
        var vm = new ExportDrawingViewModel(prefs, UnitCatalog.Millimetre, _dialogs, _ => null, null, "x");
        vm.Format = vm.Formats.Single(f => f.Format.Name == "DIN A4");
        Assert.Equal(("210 mm", "297 mm"), (vm.WidthText, vm.HeightText));
        Assert.True(vm.DirectionEnabled);
        vm.Landscape = true;
        Assert.Equal(("297 mm", "210 mm"), (vm.WidthText, vm.HeightText));
        Assert.Equal(("DIN A4", 297.0, 210.0, true), (prefs.Config.Format, prefs.Config.WidthMm, prefs.Config.HeightMm,
            prefs.Config.Landscape));
        var again = new ExportDrawingViewModel(prefs, UnitCatalog.Millimetre, _dialogs, _ => null, null, "x");
        Assert.Equal(("DIN A4", "297 mm", "210 mm"), (again.Format.Format.Name, again.WidthText, again.HeightText));
    }

    [Fact]
    public void TypedSize_IsCustom_AndInches_ShowInInches()
    {
        var vm = Vm(new ExportDrawingConfig("DIN A4"));
        vm.WidthText = "250";
        Assert.Equal(DrawingExport.Custom, vm.Format.Format.Name);
        Assert.Equal("250", vm.WidthText);   // kept as typed until the next format pick or save

        var inch = Vm(new ExportDrawingConfig("Letter"), UnitCatalog.Inch);
        Assert.Equal(("8.5 in", "11 in"), (inch.WidthText, inch.HeightText));
        Assert.Contains(inch.Formats, f => f.Caption == "Letter - 8.5 in x 11 in");
    }

    [Fact]
    public void Effects_FollowColours()
    {
        var vm = Vm();
        vm.Colors = true;
        Assert.True(vm.Effect3DEnabled);
        Assert.False(vm.ShadowEnabled);
        vm.Effect3D = true;
        Assert.True(vm.ShadowEnabled);
        vm.Colors = false;
        Assert.False(vm.Effect3DEnabled);
        Assert.False(vm.ShadowEnabled);
    }

    [Fact]
    public void NoSize_CannotSave()
    {
        var vm = Vm();
        vm.WidthText = "abc";
        Assert.False(vm.CanSave);
        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.WidthText = "120";
        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Save_WritesThePageAt300Dpi_ClampsTheSize_OpensIt()
    {
        var vm = Vm(new ExportDrawingConfig(ShowAfter: true));
        vm.WidthText = "50";   // under the minimum: raised to 100 mm on save
        var png = Path.Combine(_tmp, "8 x 57 IS.png");
        _dialogs.PictureSaves.Enqueue(png);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(["8 x 57 IS.png"], _dialogs.PictureNames);
        Assert.Equal("100 mm", vm.WidthText);
        using var bitmap = SKBitmap.Decode(png);
        Assert.Equal((1181, 1181), (bitmap.Width, bitmap.Height));   // int(300/25.4 · 100)
        Assert.Equal([png], _opened);
        Assert.Empty(_dialogs.Errors);
    }

    /// <summary>Any failure to write (here a path the system refuses outright) is a message, not a crash.</summary>
    [AvaloniaFact]
    public async Task Save_BadPath_ShowsAnError()
    {
        var vm = Vm(new ExportDrawingConfig(ShowAfter: true));
        _dialogs.PictureSaves.Enqueue(Path.Combine(_tmp, "bad\0name.png"));
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Single(_dialogs.Errors);
        Assert.Empty(_opened);
        Assert.False(vm.Busy);
    }

    [AvaloniaFact]
    public async Task Save_Jpeg_ByTheExtension()
    {
        var vm = Vm(new ExportDrawingConfig(ShowAfter: false, Colors: true));
        var jpg = Path.Combine(_tmp, "x.jpg");
        _dialogs.PictureSaves.Enqueue(jpg);
        await vm.SaveCommand.ExecuteAsync(null);
        var bytes = File.ReadAllBytes(jpg);
        Assert.Equal((0xFF, 0xD8), (bytes[0], bytes[1]));
        Assert.Empty(_opened);
    }

    [AvaloniaFact]
    public async Task Save_Tiff_ByTheExtension_OfferedInTheDialog()
    {
        var vm = Vm(new ExportDrawingConfig(ShowAfter: false));
        var tif = Path.Combine(_tmp, "x.tiff");
        _dialogs.PictureSaves.Enqueue(tif);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal([true], _dialogs.PictureTiff);
        Assert.Equal([Strings.Get("ExpDrw_Title")], _dialogs.PictureTitles);   // not the chart's "Export chart data.."
        var bytes = File.ReadAllBytes(tif);
        Assert.Equal("II*\0", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        int ifd = BitConverter.ToInt32(bytes, 4);
        Assert.Equal(256, BitConverter.ToUInt16(bytes, ifd + 2));       // ImageWidth first
        Assert.Equal(1181u, BitConverter.ToUInt32(bytes, ifd + 2 + 8));  // int(300/25.4 · 100)
    }

    [AvaloniaFact]
    public async Task Save_Busy_WhileThePictureIsMade_WaitCursorOnTheWindow()
    {
        ExportDrawingViewModel? vm = null;
        bool busy = false;
        Cursor? cursor = null;
        var window = new ExportDrawingWindow();
        vm = Vm(render: (_, _, _) => { busy = vm!.Busy; cursor = window.Cursor; return null; });
        window.DataContext = vm;
        _dialogs.PictureSaves.Enqueue(Path.Combine(_tmp, "x.png"));
        Assert.Null(window.Cursor);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.True(busy);
        Assert.NotNull(cursor);
        Assert.False(vm.Busy);
        Assert.Null(window.Cursor);
    }

    [AvaloniaFact]
    public async Task Save_PictureFails_ShowsGrtsError_WritesNothing()
    {
        var vm = Vm(render: (_, _, _) => null);
        var png = Path.Combine(_tmp, "x.png");
        _dialogs.PictureSaves.Enqueue(png);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal([Strings.Get("ExpDrw_Failed")], _dialogs.Errors);
        Assert.False(File.Exists(png));
    }

    [AvaloniaTheory]
    [InlineData("x.jpg")]
    [InlineData("x.tif")]
    public async Task Save_UndecodablePicture_ShowsGrtsError_WritesNothing(string name)
    {
        var vm = Vm(render: (_, _, _) => [1, 2, 3, 4]);
        var path = Path.Combine(_tmp, name);
        _dialogs.PictureSaves.Enqueue(path);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal([Strings.Get("ExpDrw_Failed")], _dialogs.Errors);
        Assert.False(File.Exists(path));
    }

    [AvaloniaFact]
    public async Task Save_Cancelled_WritesNothing()
    {
        var called = false;
        var vm = Vm(render: (_, _, _) => { called = true; return null; });
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.False(called);
        Assert.Empty(_dialogs.Errors);
    }

    [Theory]
    [InlineData("#ffffff", "#ffffff")]
    [InlineData("#f0f0f0", "#ffffff")]   // brightness int((11·240 + 16·240 + 5·240)/32) = 240
    [InlineData("#efefef", "#000000")]   // 239
    [InlineData("#c0c0c0", "#000000")]
    [InlineData("#e1be8a", "#000000")]
    [InlineData("#ffff00", "#000000")]   // int((11·255 + 16·255 + 0)/32) = 215
    public void BlackOrWhite_AsGrtsBrightness(string hex, string expected)
        => Assert.Equal(expected, PresetColours.BlackOrWhite(hex));

    [Fact]
    public void ExportColours_AreGrtsDefault_OffIsBlackOnWhite()
    {
        Assert.Same(PresetColours.Default, PresetBrushes.Export(colours: true));
        var off = PresetBrushes.Export(colours: false);
        Assert.Equal("#ffffff", off.Hex("color_drawing_bg"));
        Assert.Equal("#ffffff", off.Hex("color_drawing_table_bg"));
        foreach (var key in new[] { "color_drawing_case", "color_drawing_projectile", "color_drawing_border",
                     "color_drawing_table_border", "color_drawing_dimensions", "color_drawing_highlight",
                     "color_drawing_text", "color_diagram_pressure" })
            Assert.Equal("#000000", off.Hex(key));
    }

    [AvaloniaFact]
    public void Picture_ColoursOn_IsDefaultNotTheActivePreset_OffIsGrayButTheLogo()
    {
        var doc = Mauser();
        var was = ViewLook.Current.Colours;
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        try
        {
            SKBitmap Picture(bool colours) => SKBitmap.Decode(DrawingPicture.Png(n => doc.GetVar("caliberfile", n), null,
                new ExportDrawingConfig(WidthMm: 100, HeightMm: 150, Colors: colours)));
            using (var on = Picture(true))
            {
                Assert.Equal(SKColors.White, on.GetPixel(2, 2));   // Default's white page, not DefaultDark's
                Assert.Contains(on.Pixels, p => p.Red != p.Green || p.Green != p.Blue);
            }
            using var off = Picture(false);
            Assert.Equal(SKColors.White, off.GetPixel(2, 2));
            // every pixel gray but our logo's: GRT draws its logo picture as it is (DrawPicture)
            var logo = CadSheet.Layout(n => doc.GetVar("caliberfile", n), CadSheet.ExportKind(off.Width, off.Height),
                off.Width, off.Height, null, CartridgeDrawingView.CadWord, CartridgeDrawingView.MeasureScaled,
                CadSheet.ExportMarginMm, DrawingExport.Dpi, a12: 1, paddingMm: DrawingExport.PaddingMm).Logo;
            Assert.True(logo.W > 0);
            for (int y = 0; y < off.Height; y++)
                for (int x = 0; x < off.Width; x++)
                {
                    var p = off.GetPixel(x, y);
                    if (p.Red != p.Green || p.Green != p.Blue)
                        Assert.True(logo.Contains(new Pt(x, y)) || logo.Contains(new Pt(x + 1, y + 1)), $"({x}, {y}) {p}");
                }
        }
        finally
        {
            ViewLook.Current.Colours = was;
        }
    }

    [AvaloniaFact]
    public void Picture_ColoursOff_PartsAreOutlinesOnly()
    {
        // GRT's flat drawing edges each part and leaves it unfilled; black-and-white
        // paper must not get solid black parts that hide the markers inside
        var doc = Mauser();
        using var off = SKBitmap.Decode(DrawingPicture.Png(n => doc.GetVar("caliberfile", n), null,
            new ExportDrawingConfig(WidthMm: 297, HeightMm: 210, Colors: false)));
        var s = CadSheet.Layout(n => doc.GetVar("caliberfile", n), CadSheet.ExportKind(off.Width, off.Height),
            off.Width, off.Height, null, CartridgeDrawingView.CadWord, CartridgeDrawingView.MeasureScaled,
            CadSheet.ExportMarginMm, DrawingExport.Dpi, a12: 1, paddingMm: DrawingExport.PaddingMm);
        var body = s.Drawing.Parts.Where(p => p.Role == PartRole.Case).MaxBy(p => p.Bottom - p.Top)!;
        double x = s.Drawing.CentreX + 0.5 * Math.Min(body.RTop, body.RBottom), y = (body.Top + body.Bottom) / 2;
        var inside = off.GetPixel((int)(s.DrawingOrigin.X + s.A12 * x), (int)(s.DrawingOrigin.Y + s.A12 * y));
        Assert.Equal(SKColors.White, inside);
    }

    [AvaloniaFact]
    public void Picture_TooBig_IsNull()
    {
        var doc = Mauser();
        Assert.Null(DrawingPicture.Png(n => doc.GetVar("caliberfile", n), null, new ExportDrawingConfig(WidthMm: 1400, HeightMm: 200)));
    }

    [AvaloniaFact]
    public void Picture_SideBySideWhenWide()
    {
        var doc = Mauser();
        var bytes = DrawingPicture.Png(n => doc.GetVar("caliberfile", n), null,
            new ExportDrawingConfig(WidthMm: 200, HeightMm: 100, Colors: true, Effect3D: true, Shadow: true));
        using var bitmap = SKBitmap.Decode(bytes);
        Assert.Equal((2362, 1181), (bitmap.Width, bitmap.Height));
    }

    [AvaloniaFact]
    public void Window_Binds_AndOpensWithThePrefs()
    {
        var vm = Vm(new ExportDrawingConfig("DIN A5"));
        var w = new ExportDrawingWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("148 mm", w.FindControl<TextBox>("WidthBox")!.Text);
        Assert.Equal(vm.Format, w.FindControl<ComboBox>("FormatBox")!.SelectedItem);
        Assert.True(w.FindControl<RadioButton>("PortraitRadio")!.IsChecked);
        w.FindControl<RadioButton>("LandscapeRadio")!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("210 mm", w.FindControl<TextBox>("WidthBox")!.Text);
        w.Close();
    }

    /// <summary>The window shows the wait cursor while busy, and a closed window no longer follows its view model.</summary>
    [AvaloniaFact]
    public void Window_WaitCursorWhileBusy_ClosedWindowLetsGoOfTheViewModel()
    {
        var vm = Vm(new ExportDrawingConfig("DIN A5"));
        var w = new ExportDrawingWindow { DataContext = vm };
        w.Show();
        vm.Busy = true;
        Assert.NotNull(w.Cursor);
        vm.Busy = false;
        Assert.Null(w.Cursor);
        w.Close();
        vm.Busy = true;
        Assert.Null(w.Cursor);
    }

    [AvaloniaFact]
    public async Task Designer_ExportAs_OpensTheWindow_ForItsCaliber()
    {
        var doc = Mauser();
        var design = CaliberDesign.FromLoad(doc)!;
        var vm = new CartridgeDesignerViewModel(design, _dialogs, () => UnitSet.Metric, null, null);
        await vm.ExportAsCommand.ExecuteAsync(null);
        var export = Assert.Single(_dialogs.ExportDrawings);
        Assert.Equal("mm", export.Unit.Symbol);
        var png = Path.Combine(_tmp, "d.png");
        _dialogs.PictureSaves.Enqueue(png);
        await export.SaveCommand.ExecuteAsync(null);
        Assert.Equal("8 x 57 IS.png", _dialogs.PictureNames.Last());
    }

    MainWindowViewModel Main(Workspace ws, ReloadingDb db) =>
        new(ws, db, TestUserDb.Unused(), _dialogs, a => a()) { Opener = p => { _opened.Add(p); return true; } };

    [SampleAvaloniaFact]
    public async Task MainDrawing_ExportIcon_OpensTheWindow_NothingWithoutACaliber()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var vm = Main(ws, db);
        await vm.NewCommand.ExecuteAsync(null);
        await vm.ExportDrawingCommand.ExecuteAsync(null);   // a new load has no caliber
        Assert.Empty(_dialogs.ExportDrawings);

        var main = new MainWindow(vm, null) { Width = 1600, Height = 1000 };
        main.Show();
        Mauser(vm.Selected!.Document);
        Dispatcher.UIThread.RunJobs();
        main.CaptureRenderedFrame();
        var panel = main.GetVisualDescendants().OfType<CartridgeDrawingView>().Single();
        var icon = panel.Picture!.ExportIcon!.Value;
        Assert.Equal(panel.Picture.ZoomIcon!.Value.X - 20, icon.X);
        var at = panel.TranslatePoint(new Point(icon.X + 10, icon.Y + 10), main)!.Value;
        main.MouseDown(at, MouseButton.Left);
        main.MouseUp(at, MouseButton.Left);
        for (int i = 0; i < 200 && _dialogs.ExportDrawings.Count == 0; i++) Dispatcher.UIThread.RunJobs();
        var export = Assert.Single(_dialogs.ExportDrawings);
        Assert.Null(main.CartridgeDrawing);   // not the zoom icon
        var png = Path.Combine(_tmp, "m.png");
        _dialogs.PictureSaves.Enqueue(png);
        export.ShowAfter = true;
        await export.SaveCommand.ExecuteAsync(null);
        Assert.Equal([png], _opened);   // the main window's opener
        main.Close();
    }

    [Fact]
    public void Session_KeepsTheConfig()
    {
        var c = new ExportDrawingConfig("Letter", 279.4, 215.9, 0.3, true, true, true, false, false, true, false);
        var json = System.Text.Json.JsonSerializer.Serialize(new LastOpen([], 0, ExportDrawing: c));
        Assert.Equal(c, System.Text.Json.JsonSerializer.Deserialize<LastOpen>(json)!.ExportDrawing);
    }
}
