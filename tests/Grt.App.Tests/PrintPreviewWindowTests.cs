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
using Grt.Core.Report;
using SkiaSharp;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>The print preview window drawn headless: GRT's grey desk and white bordered pages, text size reflows
/// the real report, zoom resizes the pages. With GRT_CAPTURE_DIR set it saves screenshots.</summary>
[Collection("IconSet")]   // PrintPrefs is app-wide
public sealed class PrintPreviewWindowTests : IDisposable
{
    static readonly DateTime At = new(2026, 10, 15, 9, 5, 0);

    public PrintPreviewWindowTests() { PrintPrefs.TextSize = 85; PrintPrefs.Zoom = 10; PrintPrefs.Margins = PageMargins.Default; }
    public void Dispose() { PrintPrefs.TextSize = 85; PrintPrefs.Zoom = 10; PrintPrefs.Margins = PageMargins.Default; }

    static DokuBlock[] LongReport()
    {
        var cells = Enumerable.Range(0, 150).Select(r =>
            new DokuTableCell(r, 0, 1, 1, false, DokuAlign.Left, [new DokuText("row " + r + " of a long table", InlineStyle.None)])).ToList();
        return [new DokuHeading(1, [new DokuText("Long report", InlineStyle.None)]), new DokuTable(150, 1, true, cells)];
    }

    readonly FakeDialogs _dialogs = new();

    (PrintPreviewWindow Win, PrintPreviewViewModel Vm, PrintPreviewView View) Open()
    {
        var blocks = LongReport();
        var vm = new PrintPreviewViewModel(size => ReportPdf.RenderAsync(blocks, ReportPageSetup.For(true, At, size)), _ => "x.pdf", _dialogs)
        {
            Debounce = TimeSpan.Zero,
        };
        var win = new PrintPreviewWindow { DataContext = vm, Width = 1018, Height = 747 };
        win.Show();
        return (win, vm, win.FindControl<PrintPreviewView>("Pages")!);
    }

    static async Task Until(Func<bool> done, Func<string>? why = null)
    {
        for (int i = 0; i < 200 && !done(); i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }
        Dispatcher.UIThread.RunJobs();
        Assert.True(done(), why?.Invoke());
    }


    static SKBitmap Frame(Window win, string? name = null)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();   // a frame after the last change, not the one before
        Dispatcher.UIThread.RunJobs();
        using var frame = win.CaptureRenderedFrame()!;
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (!string.IsNullOrEmpty(dir) && name != null) frame.Save(Path.Combine(dir, name), PngBitmapEncoderOptions.Default);
        using var ms = new MemoryStream();
        frame.Save(ms, PngBitmapEncoderOptions.Default);
        return SKBitmap.Decode(ms.ToArray());
    }

    [SampleAvaloniaFact]
    public async Task Opens_ShowsThePages_OnGrtsDesk()
    {
        var (win, vm, view) = Open();
        try
        {
            await Until(() => vm.PageCount > 1);
            Assert.Equal(vm.PageCount, view.Grid.Pages.Count);
            Assert.Equal("Pages: " + vm.PageCount, win.FindControl<TextBlock>("PageCountLabel")!.Text);
            Assert.Equal("Zoom: 10%", win.FindControl<TextBlock>("ZoomLabel")!.Text);
            Assert.Equal(85, win.FindControl<ComboBox>("TextSizeBox")!.SelectedItem);

            using var bmp = Frame(win, "grtmultiplatform-print-preview-10.png");
            var origin = view.TranslatePoint(default, win)!.Value;
            var (x, y) = view.Grid.Pages[0];
            SKColor At(double px, double py) => bmp.GetPixel((int)(origin.X + px), (int)(origin.Y + py));
            Assert.Equal(new SKColor(0xAA, 0xAA, 0xAA), At(4, 4));                        // the desk
            Assert.Equal(SKColors.White, At(x + 3, y + 3));                                // a page, in its margin
            Assert.True(At(x, y + 20).Red < 0x30, $"border {At(x, y + 20)}");               // its border
            var size = view.PageSize;
            Assert.Equal(new SKColor(0x77, 0x77, 0x77), At(x + size.Width + 2, y + 20));   // its shadow
        }
        finally { win.Close(); }
    }

    [AvaloniaFact]
    public async Task TextSize_ReflowsTheRealReport()
    {
        var (win, vm, view) = Open();
        try
        {
            await Until(() => vm.PageCount > 0);
            int at85 = vm.PageCount;
            win.FindControl<ComboBox>("TextSizeBox")!.SelectedItem = 200;
            Assert.Equal(200, vm.TextSize);
            await Until(() => vm.Report?.TextSize == 200, () => $"report at {vm.Report?.TextSize}, errors: {string.Join(" | ", _dialogs.Errors)}");
            Assert.True(vm.PageCount >= at85 * 2, $"{at85} pages at 85 %, {vm.PageCount} at 200 %");
            Assert.Equal(vm.PageCount, view.Grid.Pages.Count);
            Frame(win, "grtmultiplatform-print-preview-200.png").Dispose();
        }
        finally { win.Close(); }
    }

    /// <summary>The Text size box lists GRT's steps of 5 and also takes a typed whole percent. Enter commits it
    /// (and does not print, although Print is the window's default button); so does leaving the box. A typed step is
    /// selected in the list, a size between steps is shown typed only.</summary>
    [AvaloniaFact]
    public async Task TextSize_TypedInWholePercent_ReflowsAndIsRemembered_EnterDoesNotPrint()
    {
        var (win, vm, _) = Open();
        bool printed = false;
        vm.Printer = _ => printed = true;
        vm.PrintFolder = Directory.CreateTempSubdirectory("grt-preview-").FullName;
        try
        {
            await Until(() => vm.PageCount > 0);
            var box = win.FindControl<ComboBox>("TextSizeBox")!;
            Assert.True(box.IsEditable);
            Assert.Equal("85", box.Text);
            var input = box.GetVisualDescendants().OfType<TextBox>().First();

            void Type(string text)
            {
                input.Focus();
                input.SelectAll();
                win.KeyTextInput(text);
                Dispatcher.UIThread.RunJobs();
            }

            Type("83");
            win.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal(83, vm.TextSize);
            Assert.Equal(83, PrintPrefs.TextSize);
            Assert.Equal("83", box.Text);
            Assert.Null(box.SelectedItem);   // not one of GRT's steps
            await Until(() => vm.Report?.TextSize == 83, () => $"report at {vm.Report?.TextSize}, errors: {string.Join(" | ", _dialogs.Errors)}");
            await Task.Delay(100);
            Dispatcher.UIThread.RunJobs();
            Assert.False(printed, "Enter in the box printed");

            Type("90");
            win.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal(90, vm.TextSize);
            Assert.Equal(90, box.SelectedItem);   // a step: selected in the list too

            Type("1000");   // clamped, as GRT's SetTextSize
            win.FindControl<Button>("FitWidthButton")!.Focus();   // leaving the box commits too
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(300, vm.TextSize);
            Assert.Equal("300", box.Text);
            Assert.Equal(300, box.SelectedItem);

            Type("abc");   // no number: the size stays
            win.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal(300, vm.TextSize);
            Assert.Equal("300", box.Text);

            vm.TextSize = 120;   // a change from the view model shows in the box
            Assert.Equal((120, "120"), (box.SelectedItem, box.Text));
            Assert.Empty(_dialogs.Errors);
        }
        finally
        {
            win.Close();
            Directory.Delete(vm.PrintFolder, true);
        }
    }

    [SampleAvaloniaFact]
    public async Task Zoom_ResizesThePages_FitWidthFillsTheWindow()
    {
        var (win, vm, view) = Open();
        try
        {
            await Until(() => vm.PageCount > 0);
            var small = view.PageSize;
            Assert.Equal(595 * 150 / 72.0 / 10, small.Width, 3);
            win.FindControl<Slider>("ZoomSlider")!.Value = 30;
            Assert.Equal(30, vm.Zoom);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(small.Width * 3, view.PageSize.Width, 3);

            vm.FitWidthCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var scroller = win.FindControl<ScrollViewer>("Scroller")!;
            Assert.Equal(1, view.Grid.Columns);
            Assert.True(view.PageSize.Width + 64 <= scroller.Bounds.Width, $"page {view.PageSize.Width}, viewport {scroller.Bounds.Width}");
            Assert.True(view.Bounds.Height > scroller.Bounds.Height);   // pages below: scrolls
            Frame(win, "grtmultiplatform-print-preview-fitwidth.png").Dispose();
        }
        finally { win.Close(); }
    }

    /// <summary>With a scrollbar that takes room (no auto-hide), Fit width fills what is left: no sideways scrolling.</summary>
    [SampleAvaloniaFact]
    public async Task FitWidth_UsesTheScrollersViewport_NotItsBounds()
    {
        var (win, vm, view) = Open();
        try
        {
            var scroller = win.FindControl<ScrollViewer>("Scroller")!;
            scroller.AllowAutoHide = false;
            await Until(() => vm.PageCount > 0);
            vm.FitWidthCommand.Execute(null);
            await Until(() => scroller.Viewport.Width < scroller.Bounds.Width);
            vm.FitWidthCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(scroller.Viewport.Width, vm.ViewportWidth);
            Assert.True(view.Bounds.Width <= scroller.Viewport.Width, $"pages {view.Bounds.Width}, viewport {scroller.Viewport.Width}");
            Assert.Equal(1, view.Grid.Columns);
        }
        finally { win.Close(); }
    }

    [AvaloniaFact]
    public async Task Close_ClosesTheWindow_AndLetsThePagesGo()
    {
        var (win, vm, _) = Open();
        await Until(() => vm.PageCount > 0);
        bool closed = false;
        win.Closed += (_, _) => closed = true;
        vm.CloseCommand.Execute(null);
        Assert.True(closed);
        Assert.Null(vm.Report);
    }
}
