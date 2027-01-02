// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core.Report;
using SkiaSharp;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The print preview's Margins: the printed column, header and footer follow them, the default is the page
/// as before (56 pt), the preview lays the pages out again when they change and Print / Save PDF write those pages,
/// and they are remembered app-wide.</summary>
[Collection("IconSet")]   // PrintPrefs is app-wide
public sealed class PrintMarginsTests : IDisposable
{
    static readonly DateTime At = new(2026, 10, 15, 9, 5, 0);
    const double Mm = 72 / 25.4;
    readonly FakeDialogs _dialogs = new();
    readonly string _dir = Directory.CreateTempSubdirectory("grt-margins-").FullName;

    public PrintMarginsTests() => Reset();

    public void Dispose()
    {
        Reset();
        Directory.Delete(_dir, true);
    }

    static void Reset()
    {
        PrintPrefs.TextSize = 85;
        PrintPrefs.Zoom = 10;
        PrintPrefs.Margins = PageMargins.Default;
    }

    // ---- the page setup and the printed page

    [Fact]
    public void Setup_Default_IsThePageAsBefore()
    {
        var a4 = ReportPageSetup.For(true, At);
        Assert.Equal(PageMargins.Default, a4.Margins);
        Assert.Equal(595 - 112, a4.ContentWidth);
        Assert.Equal(842 - 112, a4.ContentHeight);
    }

    [Fact]
    public void Setup_ContentFollowsTheMargins()
    {
        var setup = ReportPageSetup.For(false, At, 100) with { Margins = new PageMargins(20, 30, 40, 50) };
        Assert.Equal(612 - 60, setup.ContentWidth);
        Assert.Equal(792 - 80, setup.ContentHeight);
        Assert.Equal(612 - 60, setup.LayoutWidth);
        Assert.Equal(792 - 80, setup.LayoutHeight);
    }

    /// <summary>The report, Help and shortcut previews and the report's own Save PDF take the preview's margins; the
    /// self test and tests (<see cref="ReportPageSetup.For"/>) keep the default.</summary>
    [Fact]
    public void ForThisComputer_TakesThePreviewsMargins_ForKeepsTheDefault()
    {
        PrintPrefs.Margins = new PageMargins(20, 30, 40, 50);
        Assert.Equal(new PageMargins(20, 30, 40, 50), ReportPageSetup.ForThisComputer(At, 85, new System.Globalization.RegionInfo("DE")).Margins);
        Assert.Equal(PageMargins.Default, ReportPageSetup.For(true, At).Margins);
        Assert.True(ReportPageSetup.IsMetricHere(new System.Globalization.RegionInfo("DE")));
        Assert.False(ReportPageSetup.IsMetricHere(new System.Globalization.RegionInfo("US")));
    }

    static SKBitmap Draw(SKPicture page)
    {
        var bmp = new SKBitmap(595, 842);
        using var c = new SKCanvas(bmp);
        c.Clear(SKColors.White);
        c.DrawPicture(page);
        return bmp;
    }

    static bool Ink(SKBitmap bmp, int x0, int y0, int x1, int y1)
    {
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                if (bmp.GetPixel(x, y).Red < 200) return true;
        return false;
    }

    /// <summary>Set margins as they are today: the same pixels as a page without any.</summary>
    [AvaloniaFact]
    public async Task Render_ExplicitDefaultMargins_DrawsTheSamePage()
    {
        var blocks = DokuParser.Parse("Some text on the page");
        using var plain = await ReportPdf.RenderAsync(blocks, ReportPageSetup.For(true, At), null);
        using var set = await ReportPdf.RenderAsync(blocks, ReportPageSetup.For(true, At) with { Margins = new PageMargins(56, 56, 56, 56) }, null);
        using var a = Draw(plain.Pages[0]);
        using var b = Draw(set.Pages[0]);
        Assert.Equal(a.Bytes, b.Bytes);
        Assert.Equal(PageMargins.Default, plain.Margins);
    }

    /// <summary>Wide margins: the column starts at the left and top margins, the header and date sit half way into
    /// the top margin, the footer and page label half way into the bottom one, nothing past the right margin.</summary>
    [AvaloniaFact]
    public async Task Render_WideMargins_MoveTheColumnHeaderAndFooter()
    {
        var margins = new PageMargins(150, 160, 170, 100);
        using var r = await ReportPdf.RenderAsync(DokuParser.Parse("Some text on the page"), ReportPageSetup.For(true, At) with { Margins = margins }, null);
        Assert.Equal(margins, r.Margins);
        using var bmp = Draw(Assert.Single(r.Pages));
        Assert.False(Ink(bmp, 0, 0, 148, 842), "ink in the left margin");
        Assert.False(Ink(bmp, 595 - 168, 0, 595, 842), "ink in the right margin");
        Assert.False(Ink(bmp, 0, 0, 595, 60), "ink above the header");
        Assert.True(Ink(bmp, 150, 70, 300, 82), "no header half way into the top margin");
        Assert.True(Ink(bmp, 300, 70, 425, 82), "no date half way into the top margin");
        Assert.False(Ink(bmp, 0, 88, 595, 158), "ink between the header and the column");
        Assert.True(Ink(bmp, 150, 160, 425, 200), "no body text at the top margin");
        Assert.True(Ink(bmp, 150, 784, 300, 794), "no footer half way into the bottom margin");
        Assert.True(Ink(bmp, 300, 784, 425, 794), "no page label half way into the bottom margin");
        Assert.False(Ink(bmp, 0, 800, 595, 842), "ink below the footer");
    }

    // ---- PrintPrefs and the session

    [Fact]
    public void PrintPrefs_Margins_Clamped_NullIsTheDefault()
    {
        PrintPrefs.Margins = new PageMargins(1, 500, double.NaN, 72);
        Assert.Equal(new PageMargins(5 * Mm, 60 * Mm, 56, 72), PrintPrefs.Margins);
        PrintPrefs.Margins = null!;
        Assert.Equal(PageMargins.Default, PrintPrefs.Margins);
    }

    // ---- the preview

    readonly List<(int Size, PageMargins Margins)> _renders = [];

    static SKPicture Blank()
    {
        using var rec = new SKPictureRecorder();
        rec.BeginRecording(new SKRect(0, 0, 595, 842)).DrawRect(10, 10, 20, 20, new SKPaint { Color = SKColors.Black });
        return rec.EndRecording();
    }

    /// <summary>As the windows' renderers: the margins come from PrintPrefs (ReportPageSetup.ForThisComputer).</summary>
    Task<PrintedReport> Render(int size)
    {
        var m = PrintPrefs.Margins;
        _renders.Add((size, m));
        return Task.FromResult(new PrintedReport(595, 842, size, [Blank()]) { Margins = m });
    }

    PrintPreviewViewModel Vm(bool metric = true) =>
        new(Render, _ => "Report.pdf", _dialogs)
        {
            PrintFolder = _dir, Now = () => At, Printer = _ => false, Opener = _ => true,
            Debounce = TimeSpan.FromMilliseconds(30), Metric = metric,
        };

    static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 100 && !done(); i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }
        Assert.True(done());
    }

    [AvaloniaFact]
    public async Task Margins_RelayOutOnceAfterTheDebounce_AndAreRemembered()
    {
        var vm = Vm();
        Assert.Equal(PageMargins.Default, vm.Margins);
        await vm.RefreshAsync();
        vm.TypeMargin(MarginSide.Left, "10");
        vm.TypeMargin(MarginSide.Left, "30");
        Assert.Single(_renders);   // not yet: the same 300 ms wait as the text size
        await Until(() => vm.Report?.Margins.Left == 30 * Mm);
        Assert.Equal(2, _renders.Count);
        Assert.Equal(30 * Mm, _renders[1].Margins.Left, 9);
        Assert.Equal(30 * Mm, PrintPrefs.Margins.Left, 9);
        Assert.Equal(56, PrintPrefs.Margins.Right);
    }

    [AvaloniaFact]
    public async Task Opens_WithTheRememberedMargins()
    {
        PrintPrefs.Margins = new PageMargins(20, 30, 40, 50);
        var vm = Vm();
        Assert.Equal(new PageMargins(20, 30, 40, 50), vm.Margins);
        await vm.RefreshAsync();
        Assert.Equal(new PageMargins(20, 30, 40, 50), vm.Report!.Margins);
    }

    /// <summary>Save PDF straight after a margin change writes pages at the new margins, not the ones shown.</summary>
    [AvaloniaFact]
    public async Task SavePdf_RightAfterAChange_WritesTheNewMargins()
    {
        var vm = Vm();
        await vm.RefreshAsync();
        vm.TypeMargin(MarginSide.Bottom, "40");
        var target = Path.Combine(_dir, "out.pdf");
        _dialogs.PdfSaves.Enqueue(target);
        await vm.SavePdfCommand.ExecuteAsync(null);
        Assert.True(File.Exists(target));
        Assert.Equal(2, _renders.Count);
        Assert.Equal(40 * Mm, _renders[1].Margins.Bottom, 9);
        Assert.Equal(40 * Mm, vm.Report!.Margins.Bottom, 9);
        await Task.Delay(100);
        Assert.Equal(2, _renders.Count);   // the debounce was canceled: not laid out a third time
    }

    [AvaloniaFact]
    public async Task Print_RightAfterAChange_PrintsTheNewMargins()
    {
        string? printed = null;
        var vm = Vm();
        vm.Printer = p => { printed = p; return true; };
        await vm.RefreshAsync();
        vm.TypeMargin(MarginSide.Top, "1");
        await vm.PrintCommand.ExecuteAsync(null);
        Assert.NotNull(printed);
        Assert.Equal(5 * Mm, _renders[^1].Margins.Top, 9);   // 1 mm is under the 5 mm minimum
    }

    [AvaloniaFact]
    public void TypeMargin_InchesOnLetter_JunkAndTheShownTextChangeNothing_ResetBringsTheDefaultBack()
    {
        var vm = Vm(metric: false);
        Assert.Equal("in", vm.MarginUnit);
        vm.TypeMargin(MarginSide.Right, "1");
        Assert.Equal(72, vm.Margins.Right, 9);
        vm.TypeMargin(MarginSide.Right, "wide");
        Assert.Equal(72, vm.Margins.Right, 9);
        vm.TypeMargin(MarginSide.Left, vm.MarginText(MarginSide.Left));   // "0.78" shown for 56 pt is not taken back
        Assert.Equal(56, vm.Margins.Left);
        vm.ResetMarginsCommand.Execute(null);
        Assert.Equal(PageMargins.Default, vm.Margins);
        Assert.Equal(PageMargins.Default, PrintPrefs.Margins);

        vm.Metric = true;
        Assert.Equal("mm", vm.MarginUnit);
        Assert.Equal(Strings.Format("Preview_MarginsRange", PageMargins.Format(PageMargins.MinPoints, true),
            PageMargins.Format(PageMargins.MaxPoints, true), "mm"), vm.MarginsRangeText);
    }

    // ---- the window

    /// <summary>The Margins button's flyout: four boxes with accessible names and the unit after each, Reset; a typed
    /// value is taken on Enter (which does not print) and the pages are laid out again.</summary>
    [AvaloniaFact]
    public async Task Window_MarginsFlyout_BoxesNamed_EnterApplies()
    {
        var blocks = DokuParser.Parse("Some text on the page");
        bool printed = false;
        var vm = new PrintPreviewViewModel(size => ReportPdf.RenderAsync(blocks, ReportPageSetup.For(true, At, size) with { Margins = PrintPrefs.Margins }),
            _ => "x.pdf", _dialogs)
        { Debounce = TimeSpan.Zero, Metric = true, Printer = _ => printed = true, PrintFolder = _dir };
        var win = new PrintPreviewWindow { DataContext = vm, Width = 1018, Height = 747 };
        win.Show();
        try
        {
            await Until(() => vm.PageCount > 0);
            var button = win.FindControl<Button>("MarginsButton")!;
            Assert.Equal(Strings.Get("Preview_Margins"), button.Content);
            var boxes = new[]
            {
                ("MarginLeftBox", "Preview_MarginLeft", MarginSide.Left), ("MarginRightBox", "Preview_MarginRight", MarginSide.Right),
                ("MarginTopBox", "Preview_MarginTop", MarginSide.Top), ("MarginBottomBox", "Preview_MarginBottom", MarginSide.Bottom),
            };
            button.Flyout!.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            foreach (var (name, label, side) in boxes)
            {
                var box = win.FindControl<TextBox>(name)!;
                Assert.Equal(Strings.Get(label), AutomationProperties.GetName(box));
                Assert.Equal(vm.MarginText(side), box.Text);
            }
            Assert.NotNull(win.FindControl<Button>("MarginsResetButton"));
            Assert.Equal(vm.MarginsRangeText, win.FindControl<TextBlock>("MarginsRangeLabel")!.Text);

            var left = win.FindControl<TextBox>("MarginLeftBox")!;
            var root = TopLevel.GetTopLevel(left)!;
            left.Focus();
            left.SelectAll();
            root.KeyTextInput("30");
            root.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(30 * Mm, vm.Margins.Left, 9);
            Assert.Equal(vm.MarginText(MarginSide.Left), left.Text);
            await Until(() => vm.Report?.Margins.Left == 30 * Mm);
            Assert.False(printed, "Enter in a margin box printed");

            var capture = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(capture)) Capture(win, button, root, Path.Combine(capture, "grtmultiplatform-print-preview-margins.png"));

            win.FindControl<Button>("MarginsResetButton")!.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(PageMargins.Default, vm.Margins);
            Assert.Equal(vm.MarginText(MarginSide.Left), left.Text);
            button.Flyout.Hide();
        }
        finally { win.Close(); }
    }

    /// <summary>The window with the open flyout drawn on it (headless, the flyout is its own top level).</summary>
    static void Capture(Window win, Button button, TopLevel popup, string path)
    {
        static SKBitmap Frame(TopLevel t)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            using var frame = t.CaptureRenderedFrame()!;
            using var ms = new MemoryStream();
            frame.Save(ms, PngBitmapEncoderOptions.Default);
            return SKBitmap.Decode(ms.ToArray());
        }
        using var main = Frame(win);
        if (!ReferenceEquals(popup, win))
        {
            using var flyout = Frame(popup);
            var at = button.TranslatePoint(new Point(0, button.Bounds.Height), win)!.Value;
            using var c = new SKCanvas(main);
            c.DrawBitmap(flyout, (float)at.X, (float)at.Y + 4);
        }
        using var data = main.Encode(SKEncodedImageFormat.Png, 100);
        using var f = File.Create(path);
        data.SaveTo(f);
    }
}
