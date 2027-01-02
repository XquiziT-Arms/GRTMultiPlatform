// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.App.Views;
using Grt.Core.Report;

namespace Grt.App.ViewModels;

/// <summary>One side of the printed page, for the preview's Margins boxes.</summary>
public enum MarginSide { Left, Top, Right, Bottom }

/// <summary>GRT's print preview (DokuPrintPreviewWin) for the report and help windows: the
/// printed pages at the chosen text size and margins (re-laid out 300 ms after the last change, as GRT) and zoom
/// (redraw only), all remembered in <see cref="PrintPrefs"/>. Print and Save PDF write the pages at the chosen text
/// size and margins. The renderer takes the text size; the margins it reads from <see cref="PrintPrefs.Margins"/>
/// (<see cref="ReportPageSetup.ForThisComputer"/>), which <see cref="Margins"/> sets.</summary>
public sealed partial class PrintPreviewViewModel : ObservableObject, IDisposable
{
    readonly Func<int, Task<PrintedReport>> _render;
    readonly Func<DateTime, string> _pdfName;
    readonly IDialogs _dialogs;
    int _textSize = PrintPrefs.TextSize, _zoom = PrintPrefs.Zoom;
    PageMargins _margins = PrintPrefs.Margins;
    int _renderVersion, _debounceVersion;
    Task _rendering = Task.CompletedTask;
    readonly List<PrintedReport> _shown = [];
    bool _disposed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageCount), nameof(PageCountText))]
    PrintedReport? _report;

    /// <summary><paramref name="render"/> lays the page out at a text size (%); <paramref name="pdfName"/> names the PDF.</summary>
    public PrintPreviewViewModel(Func<int, Task<PrintedReport>> render, Func<DateTime, string> pdfName, IDialogs dialogs)
    {
        _render = render;
        _pdfName = pdfName;
        _dialogs = dialogs;
    }

    public static string Title => Strings.Get("Preview_Title");
    public IReadOnlyList<int> TextSizes => PrintPreviewLayout.TextSizes;

    /// <summary>Text size in whole %, within GRT's 40..300 (the list offers steps of 5, the box takes any whole percent
    /// typed in); a change re-lays the pages out after <see cref="Debounce"/>.</summary>
    public int TextSize
    {
        get => _textSize;
        set
        {
            if (!SetProperty(ref _textSize, PrintPreviewLayout.ClampTextSize(value))) return;
            PrintPrefs.TextSize = _textSize;
            RefreshLaterAsync().Forget();
        }
    }

    /// <summary>A size typed into the box: its number (whole percent, clamped to 40..300) becomes the
    /// <see cref="TextSize"/>; a text without a number leaves the size as it is.</summary>
    public void TypeTextSize(string? text)
    {
        if (PrintPreviewLayout.ParseTextSize(text) is { } size) TextSize = size;
    }

    /// <summary>The page margins (points, each side 5..60 mm); a change re-lays the pages out after
    /// <see cref="Debounce"/>, as a text size change.</summary>
    public PageMargins Margins
    {
        get => _margins;
        set
        {
            if (!SetProperty(ref _margins, PageMargins.FromSaved(value))) return;
            PrintPrefs.Margins = _margins;
            RefreshLaterAsync().Forget();
        }
    }

    /// <summary>Margins are shown and typed in mm when the computer prints on A4 (a metric region), else in inches (Letter):
    /// the paper rule of <see cref="ReportPageSetup.ForThisComputer"/>.</summary>
    public bool Metric
    {
        get => _metric;
        internal set
        {
            if (!SetProperty(ref _metric, value)) return;
            OnPropertyChanged(nameof(MarginUnit));
            OnPropertyChanged(nameof(MarginsRangeText));
        }
    }
    bool _metric = ReportPageSetup.IsMetricHere();

    /// <summary>The unit shown after each margin box.</summary>
    public string MarginUnit => Metric ? "mm" : "in";

    /// <summary>"From 5 to 60 mm" (or the same in inches): the range under the boxes.</summary>
    public string MarginsRangeText => Strings.Format("Preview_MarginsRange",
        PageMargins.Format(PageMargins.MinPoints, Metric), PageMargins.Format(PageMargins.MaxPoints, Metric), MarginUnit);

    /// <summary>A side as its box shows it, in <see cref="MarginUnit"/>.</summary>
    public string MarginText(MarginSide side) => PageMargins.Format(Side(side), Metric);

    double Side(MarginSide side) => side switch
    {
        MarginSide.Left => Margins.Left,
        MarginSide.Top => Margins.Top,
        MarginSide.Right => Margins.Right,
        _ => Margins.Bottom,
    };

    /// <summary>A side typed into its box (in <see cref="MarginUnit"/>, either decimal mark), clamped to 5..60 mm. A text
    /// without a number, or the text the box already showed, leaves the margins as they are (so a shown, rounded value
    /// is not taken back as a slightly different one).</summary>
    public void TypeMargin(MarginSide side, string? text)
    {
        if (text?.Trim() == MarginText(side) || PageMargins.Parse(text, Metric) is not { } points) return;
        Margins = side switch
        {
            MarginSide.Left => Margins with { Left = points },
            MarginSide.Top => Margins with { Top = points },
            MarginSide.Right => Margins with { Right = points },
            _ => Margins with { Bottom = points },
        };
    }

    /// <summary>Every margin back to the default 56 pt (~2 cm).</summary>
    [RelayCommand]
    void ResetMargins() => Margins = PageMargins.Default;

    /// <summary>Zoom in % (10..100, 100 % = 150 dpi); only redraws.</summary>
    public int Zoom
    {
        get => _zoom;
        set
        {
            if (!SetProperty(ref _zoom, PrintPreviewLayout.ClampZoom(value))) return;
            PrintPrefs.Zoom = _zoom;
            OnPropertyChanged(nameof(ZoomText));
        }
    }

    public string ZoomText => Strings.Format("Preview_Zoom", Zoom);
    public int PageCount => Report?.Count ?? 0;
    public string PageCountText => Strings.Format("Preview_Pages", PageCount);

    /// <summary>The page area's size (px), set by the window; Fit width / Fit page use it.</summary>
    public double ViewportWidth { get; set; }
    public double ViewportHeight { get; set; }

    /// <summary>The window closes (Close button, Esc).</summary>
    public event Action? CloseRequested;

    internal TimeSpan Debounce { get; set; } = TimeSpan.FromMilliseconds(300);
    internal Func<string, bool> Printer { get; set; } = SystemPrinter.Print;
    internal Func<string, string, bool> PrintTo { get; set; } = SystemPrinter.PrintTo;
    internal Func<InstalledPrinters> FindPrinters { get; set; } = SystemPrinter.Installed;
    internal Func<string, bool> Opener { get; set; } = SystemOpener.Open;

    IReadOnlyList<PrinterChoice>? _printers;
    PrinterChoice? _selectedPrinter;

    /// <summary>The Printer list (Windows' installed printers, default first, then the PDF viewer), read
    /// when first asked for. Empty on macOS and Linux, where Print opens the viewer to choose there.</summary>
    public IReadOnlyList<PrinterChoice> Printers => _printers ??= PrinterChoice.Build(FindPrinters());
    public bool HasPrinters => Printers.Count > 0;

    /// <summary>The printer Print sends to: the one picked last this session, else the default printer.</summary>
    public PrinterChoice? SelectedPrinter
    {
        get => _selectedPrinter ??= Printers.FirstOrDefault(p => p.Key == PrintPrefs.Printer) ?? Printers.FirstOrDefault();
        set
        {
            if (value == null || !SetProperty(ref _selectedPrinter, value)) return;
            PrintPrefs.Printer = value.Key;
        }
    }

    /// <summary>Print's way out for the picked printer: default → the shell's print, a named printer → printto,
    /// the viewer → none (the PDF opens in the viewer). A printer that cannot be reached also opens the viewer, never
    /// another printer.</summary>
    Func<string, bool> PrintAction() => SelectedPrinter switch
    {
        { Kind: PrinterChoiceKind.Viewer } => _ => false,
        { Kind: PrinterChoiceKind.Named, Name: { } name } => path => PrintTo(path, name),
        _ => Printer,
    };
    internal string PrintFolder { get; set; } = Path.Combine(Path.GetTempPath(), "GRTMultiPlatform");
    internal Func<DateTime> Now { get; set; } = () => DateTime.Now;

    /// <summary>Lays the pages out at the current text size; a newer call supersedes one still running. A failure
    /// is shown and leaves the last pages.</summary>
    public Task RefreshAsync() => _rendering = RenderAsync(++_renderVersion, TextSize);

    async Task RenderAsync(int version, int size)
    {
        try
        {
            Show(version, await _render(size));
        }
        catch (Exception e)
        {
            if (version == _renderVersion && !_disposed) await _dialogs.ShowErrorAsync(Strings.Format("Print_PreviewFailed", e.Message));
        }
    }

    /// <summary>Runs an action once the window has drawn the frames after a change (set by the window); null keeps
    /// replaced pages until <see cref="Dispose"/>.</summary>
    internal Action<Action>? AfterFrames { get; set; }

    /// <summary>Shows <paramref name="report"/> if no newer layout was asked for and the window is open; otherwise
    /// disposes it (nothing has drawn it). The pages it replaces may still be on screen: disposed once the window has
    /// drawn the new ones (<see cref="AfterFrames"/>), else at <see cref="Dispose"/>.</summary>
    void Show(int version, PrintedReport report)
    {
        if (version != _renderVersion || _disposed)
        {
            report.Dispose();
            return;
        }
        if (Report is { } old)
        {
            _shown.Add(old);
            AfterFrames?.Invoke(() =>
            {
                if (_shown.Remove(old)) old.Dispose();
            });
        }
        Report = report;
    }

    async Task RefreshLaterAsync()
    {
        var v = ++_debounceVersion;
        if (Debounce > TimeSpan.Zero) await Task.Delay(Debounce);
        if (v == _debounceVersion && !IsCurrent(Report)) await RefreshAsync();
    }

    /// <summary>Laid out at the chosen text size and margins.</summary>
    bool IsCurrent(PrintedReport? r) => r != null && r.TextSize == TextSize && r.Margins == Margins;

    /// <summary>The pages at the chosen text size and margins, laid out now if a change is pending (the debounce is canceled so
    /// it cannot supersede this layout). <c>Shown</c> is false when a newer layout won meanwhile: the caller then
    /// owns the pages.</summary>
    async Task<(PrintedReport Report, bool Shown)> CurrentAsync()
    {
        ++_debounceVersion;
        await _rendering;
        if (Report is { } r && IsCurrent(r)) return (r, true);
        var v = ++_renderVersion;
        var rendering = _render(TextSize);
        _rendering = rendering.ContinueWith(static _ => { }, TaskScheduler.Default);   // its error goes to the caller
        var report = await rendering;
        bool current = v == _renderVersion && !_disposed;
        if (current) Show(v, report);
        return (report, current);
    }

    async Task Write(Stream s)
    {
        var (report, shown) = await CurrentAsync();
        try { report.WritePdf(s); }
        finally { if (!shown) report.Dispose(); }
    }

    /// <summary>To the picked printer (or the PDF viewer, see <see cref="PdfOutput"/>); the preview stays open, as GRT's.</summary>
    [RelayCommand]
    Task Print()
    {
        var now = Now();
        return PdfOutput.PrintAsync(PrintFolder, _pdfName(now), now, Write, _dialogs, PrintAction(), Opener);
    }

    [RelayCommand]
    async Task SavePdf()
    {
        var path = await _dialogs.SavePdfAsync(_pdfName(Now()));
        if (path != null) await PdfOutput.WriteAsync(path, Write, _dialogs);
    }

    [RelayCommand]
    void FitWidth()
    {
        if (Report is { } r) Zoom = PrintPreviewLayout.FitWidth(r.PageWidth, ViewportWidth);
    }

    [RelayCommand]
    void FitPage()
    {
        if (Report is { } r) Zoom = PrintPreviewLayout.FitPage(r.PageWidth, r.PageHeight, ViewportWidth, ViewportHeight);
    }

    [RelayCommand]
    void Close() => CloseRequested?.Invoke();

    /// <summary>The window has closed: no more layouts or errors, and every page it showed is disposed (the view
    /// lets go of them first, through <see cref="Report"/>).</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ++_renderVersion;
        ++_debounceVersion;
        var last = Report;
        Report = null;
        foreach (var r in _shown) r.Dispose();
        _shown.Clear();
        last?.Dispose();
    }
}
