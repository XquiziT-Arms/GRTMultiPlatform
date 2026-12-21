// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using SkiaSharp;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>On paper the pictures print as GRT prints them: white, dark lines and text. On screen they stay dark.</summary>
public sealed class ReportPrintPaletteTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    public void Dispose() { _ws.Dispose(); _noDb.Dispose(); }

    /// <summary>A load the workspace has computed, so the chart has real curves to draw.</summary>
    async Task<DocumentViewModel> Computed()
    {
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        for (int i = 0; i < 50 && vm.Curves.Count == 0; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(100); }
        Assert.NotEmpty(vm.Curves);
        return vm;
    }

    DocumentViewModel Vm(string path) => new(_ws, GrtLoadFile.Open(path), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());

    static DokuImage Img(string name) => new(name, 500, 300, null, DokuAlign.None, "");

    /// <summary>Mean luminance (0..255) and the darkest pixel's luminance of the control as drawn.</summary>
    static (double Mean, int Darkest, int Lightest) Look(Control c)
    {
        var win = new Window { Width = 500, Height = 300, Content = c };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        using var frame = win.CaptureRenderedFrame()!;
        using var ms = new MemoryStream();
        frame.Save(ms, PngBitmapEncoderOptions.Default);
        using var bmp = SKBitmap.Decode(ms.ToArray());
        double sum = 0; int dark = 255, light = 0;
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
            {
                var p = bmp.GetPixel(x, y);
                int l = (int)(0.299 * p.Red + 0.587 * p.Green + 0.114 * p.Blue);
                sum += l; dark = Math.Min(dark, l); light = Math.Max(light, l);
            }
        win.Close();
        return (sum / (bmp.Width * bmp.Height), dark, light);
    }

    [SampleAvaloniaTheory]
    [InlineData("caliber.drawing.png")]
    [InlineData("result.diagram.png")]
    [InlineData("result.diagrampropellant.png")]
    public async Task Print_IsWhiteWithDarkInk_ScreenStaysDark(string name)
    {
        var doc = await Computed();
        var print = ReportImages.Create(Img(name), doc, 500, print: true)!;
        print.Width = 500; print.Height = 300;
        var p = Look(print);
        Assert.True(p.Mean > 200, $"print mean {p.Mean}");
        Assert.True(p.Darkest < 120, $"print has dark ink, darkest {p.Darkest}");

        var screen = ReportImages.Create(Img(name), doc, 500)!;
        screen.Width = 500; screen.Height = 300;
        var s = Look(screen);
        Assert.True(s.Mean < 100, $"screen mean {s.Mean}");
    }

    /// <summary>The printed drawing's table is in the load's units, like GRT's.</summary>
    [SampleAvaloniaFact]
    public async Task Drawing_InTheLoadsUnits()
    {
        var doc = await Computed();
        doc.IsImperial = true;
        var view = Assert.IsType<CartridgeDrawingView>(ReportImages.Create(Img("caliber.drawing.png"), doc, 500, print: true));
        Assert.Same(UnitSet.Imperial, view.Units);
    }

    [SampleAvaloniaFact]
    public void PrintChart_HidesTheAxisToggle()
    {
        var doc = Vm(Samples.Load(Samples.Ladder));
        var print = Assert.IsType<ChartView>(ReportImages.Create(Img("result.diagram.png"), doc, 500, print: true));
        var screen = Assert.IsType<ChartView>(ReportImages.Create(Img("result.diagram.png"), doc, 500));
        var win = new Window { Content = new StackPanel { Children = { print, screen } } };
        win.Show();
        Assert.False(print.AxisToggle.IsEffectivelyVisible);
        Assert.True(screen.AxisToggle.IsEffectivelyVisible);
        win.Close();
    }
}
