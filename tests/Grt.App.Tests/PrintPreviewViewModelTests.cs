// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using SkiaSharp;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's print preview: text size re-paginates (debounced) and is remembered, zoom only redraws and is
/// remembered, Print / Save PDF write the pages shown at the chosen text size.</summary>
[Collection("IconSet")]   // PrintPrefs is app-wide
public sealed class PrintPreviewViewModelTests : IDisposable
{
    readonly FakeDialogs _dialogs = new();
    readonly string _dir = Directory.CreateTempSubdirectory("grt-preview-").FullName;
    readonly List<int> _renders = [];
    static readonly DateTime At = new(2026, 10, 15, 9, 5, 0);

    public PrintPreviewViewModelTests() { PrintPrefs.TextSize = 85; PrintPrefs.Zoom = 10; PrintPrefs.Margins = Grt.Core.Report.PageMargins.Default; }

    public void Dispose()
    {
        PrintPrefs.TextSize = 85;
        PrintPrefs.Zoom = 10;
        PrintPrefs.Margins = Grt.Core.Report.PageMargins.Default;
        Directory.Delete(_dir, true);
    }

    static SKPicture Blank()
    {
        using var rec = new SKPictureRecorder();
        rec.BeginRecording(new SKRect(0, 0, 595, 842)).DrawRect(10, 10, 20, 20, new SKPaint { Color = SKColors.Black });
        return rec.EndRecording();
    }

    /// <summary>A stand-in report: one page per 20 % of text size, so a bigger size gives more pages.</summary>
    Task<PrintedReport> Render(int size)
    {
        _renders.Add(size);
        return Task.FromResult(new PrintedReport(595, 842, size, Enumerable.Range(0, size / 20).Select(_ => Blank()).ToList()));
    }

    PrintPreviewViewModel Vm(Func<string, bool>? printer = null) =>
        new(Render, now => $"Report {now:HHmm}.pdf", _dialogs)
        {
            PrintFolder = _dir, Now = () => At, Printer = printer ?? (_ => false), Opener = _ => true,
            Debounce = TimeSpan.FromMilliseconds(30),
        };

    static int PdfPages(string path) => Regex.Matches(Encoding.Latin1.GetString(File.ReadAllBytes(path)), @"/Type\s*/Page\b").Count;

    [AvaloniaFact]
    public async Task Opens_WithTheRememberedTextSizeAndZoom()
    {
        PrintPrefs.TextSize = 120;
        PrintPrefs.Zoom = 35;
        var vm = Vm();
        Assert.Equal((120, 35), (vm.TextSize, vm.Zoom));
        await vm.RefreshAsync();
        Assert.Equal([120], _renders);
        Assert.Equal(6, vm.PageCount);
        Assert.Equal("Pages: 6", vm.PageCountText);
        Assert.Equal("Zoom: 35%", vm.ZoomText);
    }

    [AvaloniaFact]
    public void Defaults_AsGrt()
    {
        var vm = Vm();
        Assert.Equal((85, 10), (vm.TextSize, vm.Zoom));
        Assert.Equal(40, vm.TextSizes[0]);
        Assert.Equal(300, vm.TextSizes[^1]);
    }

    [AvaloniaFact]
    public async Task TextSize_Repaginates_OnceAfterTheDebounce_AndIsRemembered()
    {
        var vm = Vm();
        await vm.RefreshAsync();
        vm.TextSize = 100;
        vm.TextSize = 140;
        vm.TextSize = 200;
        Assert.Equal([85], _renders);   // not yet: GRT waits 300 ms for the user to stop
        await Until(() => vm.PageCount == 10);
        Assert.Equal([85, 200], _renders);
        Assert.Equal(200, PrintPrefs.TextSize);
    }

    [AvaloniaFact]
    public async Task TextSize_SlowLayout_StillLaidOutOnce()
    {
        var sizes = new List<int>();
        var vm = new PrintPreviewViewModel(async size =>
        {
            sizes.Add(size);
            await Task.Delay(100);   // still laying out when the other debounces end
            return new PrintedReport(595, 842, size, [Blank()]);
        }, _ => "x.pdf", _dialogs) { Debounce = TimeSpan.FromMilliseconds(30) };
        vm.TextSize = 100;
        vm.TextSize = 140;
        vm.TextSize = 200;
        await Until(() => vm.Report?.TextSize == 200);
        await Task.Delay(150);
        Assert.Equal([200], sizes);
    }

    /// <summary>Records when a report is disposed (its <c>owned</c> part).</summary>
    sealed class Tracker : IDisposable
    {
        public int Size;
        public bool Disposed;
        public void Dispose() => Disposed = true;
    }

    readonly List<Tracker> _made = [];

    Func<int, Task<PrintedReport>> Slow(int ms) => async size =>
    {
        _renders.Add(size);
        var t = new Tracker { Size = size };
        _made.Add(t);
        await Task.Delay(ms);
        return new PrintedReport(595, 842, size, Enumerable.Range(0, size / 20).Select(_ => Blank()).ToList(), t);
    };

    PrintPreviewViewModel SlowVm(int ms = 100, Func<string, bool>? printer = null) =>
        new(Slow(ms), now => $"Report {now:HHmm}.pdf", _dialogs)
        {
            PrintFolder = _dir, Now = () => At, Printer = printer ?? (_ => false), Opener = _ => true,
            Debounce = TimeSpan.FromMilliseconds(30),
        };

    [AvaloniaFact]
    public async Task Print_WhileTheDebouncedLayoutRaces_PrintsTheNewSize()
    {
        string? printed = null;
        var vm = SlowVm(printer: p => { printed = p; return true; });
        await vm.RefreshAsync();
        vm.TextSize = 160;
        await vm.PrintCommand.ExecuteAsync(null);   // the debounce ends while Print's layout is still running
        Assert.Empty(_dialogs.Errors);
        Assert.Equal(8, PdfPages(printed!));
        await Task.Delay(150);
        Assert.Equal(160, vm.Report?.TextSize);
        Assert.Equal([85, 160], _renders);
    }

    [AvaloniaFact]
    public async Task Print_OvertakenByANewerLayout_PrintsItsOwnPages_ThenDisposesThem()
    {
        string? printed = null;
        var vm = SlowVm(ms: 1000, printer: p => { printed = p; return true; });
        await vm.RefreshAsync();
        vm.TextSize = 160;
        var print = vm.PrintCommand.ExecuteAsync(null);
        await Until(() => _made.Count == 2);   // Print's layout has started (a fixed delay raced it in the full suite)
        var refresh = vm.RefreshAsync();   // e.g. the window asks for the pages again
        await print;
        Assert.Equal(8, PdfPages(printed!));
        Assert.True(_made[1].Disposed);    // Print's own layout, never shown
        await refresh;
        Assert.False(_made[2].Disposed);
    }

    [AvaloniaFact]
    public async Task SupersededLayout_IsDisposed_TheShownOneIsNot()
    {
        var vm = SlowVm();
        var first = vm.RefreshAsync();
        var second = vm.RefreshAsync();
        await Task.WhenAll(first, second);
        Assert.Equal(2, _made.Count);
        Assert.True(_made[0].Disposed);
        Assert.False(_made[1].Disposed);
    }

    [AvaloniaFact]
    public async Task Dispose_DisposesEveryShownReport_AndClearsThePages()
    {
        var vm = SlowVm(ms: 1);
        await vm.RefreshAsync();
        vm.TextSize = 100;
        await Until(() => vm.Report?.TextSize == 100);
        Assert.False(_made[0].Disposed);   // the view may still be drawing it
        vm.Dispose();
        Assert.Null(vm.Report);
        Assert.All(_made, t => Assert.True(t.Disposed));
    }

    [AvaloniaFact]
    public async Task ReplacedPages_AreDisposed_OnceTheWindowHasDrawnTheNewOnes()
    {
        var vm = SlowVm(ms: 1);
        var frames = new List<Action>();
        vm.AfterFrames = frames.Add;
        await vm.RefreshAsync();
        Assert.Empty(frames);
        vm.TextSize = 100;
        await Until(() => vm.Report?.TextSize == 100);
        vm.TextSize = 120;
        await Until(() => vm.Report?.TextSize == 120);
        Assert.Equal(2, frames.Count);
        Assert.False(_made[0].Disposed);   // not drawn over yet
        frames[0]();
        Assert.True(_made[0].Disposed);
        Assert.False(_made[1].Disposed);
        vm.Dispose();
        frames[1]();                       // after close: disposed once only
        Assert.All(_made, t => Assert.True(t.Disposed));
    }

    [AvaloniaFact]
    public async Task Dispose_CancelsThePendingLayout_AndItsErrors()
    {
        var vm = new PrintPreviewViewModel(async size =>
        {
            _renders.Add(size);
            await Task.Delay(50);
            throw new InvalidOperationException("layout broke");
        }, _ => "x.pdf", _dialogs) { Debounce = TimeSpan.FromMilliseconds(30) };
        _ = vm.RefreshAsync();   // still laying out when the window closes
        vm.TextSize = 100;       // debounce pending
        vm.Dispose();
        await Task.Delay(150);
        Assert.Equal([85], _renders);
        Assert.Empty(_dialogs.Errors);
    }

    [AvaloniaFact]
    public void TextSize_AnyWholePercent_WithinGrtsRange()
    {
        var vm = Vm();
        vm.TextSize = 87;   // between GRT's steps of 5
        Assert.Equal(87, vm.TextSize);
        vm.TextSize = 1000;
        Assert.Equal(300, vm.TextSize);
        vm.TextSize = 1;
        Assert.Equal(40, vm.TextSize);
    }

    /// <summary>A size typed into the box, in 1 % steps; it is laid out and remembered like a picked one.</summary>
    [AvaloniaFact]
    public async Task TextSize_Typed_IsLaidOutAndRemembered_JunkKeepsTheSize()
    {
        var vm = Vm();
        await vm.RefreshAsync();
        vm.TypeTextSize("83 %");
        Assert.Equal(83, vm.TextSize);
        Assert.Equal(83, PrintPrefs.TextSize);
        await Until(() => vm.Report?.TextSize == 83);
        Assert.Equal([85, 83], _renders);
        vm.TypeTextSize("");
        vm.TypeTextSize("big");
        Assert.Equal(83, vm.TextSize);
        vm.TypeTextSize("1000");
        Assert.Equal(300, vm.TextSize);
    }

    [AvaloniaFact]
    public async Task Zoom_OnlyRedraws_IsClamped_AndRemembered()
    {
        var vm = Vm();
        await vm.RefreshAsync();
        vm.Zoom = 55;
        Assert.Equal("Zoom: 55%", vm.ZoomText);
        Assert.Equal(55, PrintPrefs.Zoom);
        vm.Zoom = 5;
        Assert.Equal(10, vm.Zoom);
        await Task.Delay(80);
        Assert.Equal([85], _renders);
    }

    [AvaloniaFact]
    public async Task FitWidth_And_FitPage_SetTheZoom()
    {
        var vm = Vm();
        await vm.RefreshAsync();
        vm.ViewportWidth = 64 + 620;   // A4 at 50 % is 620 px wide
        vm.ViewportHeight = 3000;
        vm.FitWidthCommand.Execute(null);
        Assert.Equal(50, vm.Zoom);
        vm.ViewportHeight = 64 + 440;   // ~25 % of 1754 px
        vm.FitPageCommand.Execute(null);
        Assert.Equal(25, vm.Zoom);
        Assert.Equal(25, PrintPrefs.Zoom);
    }

    [AvaloniaFact]
    public async Task Print_UsesTheChosenTextSize_EvenBeforeTheDebounce_AndStaysOpen()
    {
        string? printed = null;
        var vm = Vm(p => { printed = p; return true; });
        bool closed = false;
        vm.CloseRequested += () => closed = true;
        await vm.RefreshAsync();
        vm.TextSize = 160;
        await vm.PrintCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(_dir, "20261015-090500-000", "Report 0905.pdf"), printed);
        Assert.Equal(8, PdfPages(printed!));
        Assert.False(closed);
        Assert.Empty(_dialogs.Errors);
    }

    [AvaloniaFact]
    public async Task SavePdf_WritesTheShownPages_UnderTheSuggestedName()
    {
        var vm = Vm();
        await vm.RefreshAsync();
        var target = Path.Combine(_dir, "out.pdf");
        _dialogs.PdfSaves.Enqueue(target);
        await vm.SavePdfCommand.ExecuteAsync(null);
        Assert.Equal("Report 0905.pdf", Assert.Single(_dialogs.PdfNames));
        Assert.Equal(4, PdfPages(target));
        Assert.Equal([85], _renders);   // the shown pages, not laid out again
    }

    [AvaloniaFact]
    public async Task SavePdf_Cancelled_WritesNothing()
    {
        var vm = Vm();
        await vm.SavePdfCommand.ExecuteAsync(null);
        Assert.Empty(Directory.GetFiles(_dir, "*", SearchOption.AllDirectories));
        Assert.Empty(_dialogs.Errors);
    }

    [AvaloniaFact]
    public void Close_AsksTheWindowToClose()
    {
        var vm = Vm();
        bool closed = false;
        vm.CloseRequested += () => closed = true;
        vm.CloseCommand.Execute(null);
        Assert.True(closed);
    }

    [AvaloniaFact]
    public async Task RenderFails_ShowsTheError()
    {
        var vm = new PrintPreviewViewModel(_ => throw new InvalidOperationException("layout broke"), _ => "x.pdf", _dialogs);
        await vm.RefreshAsync();
        Assert.Contains("layout broke", Assert.Single(_dialogs.Errors));
        Assert.Equal(0, vm.PageCount);
    }

    static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 100 && !done(); i++) await Task.Delay(20);
        Assert.True(done());
    }
}
