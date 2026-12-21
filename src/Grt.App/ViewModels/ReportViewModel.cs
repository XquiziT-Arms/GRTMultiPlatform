// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Reports;
using Grt.App.Services;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;

namespace Grt.App.ViewModels;

/// <summary>The report window: the shown page of one load, with Back/Forward/Home history. It re-renders when
/// the load's results are recomputed. A report design (<see cref="ReportDesigns"/>) shows under <c>design:&lt;name&gt;</c>.</summary>
public sealed partial class ReportViewModel : ObservableObject
{
    readonly ReportPages _pages;
    readonly ReportDesigns? _designs;
    bool _picking;
    readonly Stack<string> _back = new(), _forward = new();

    [ObservableProperty] string _title = "";
    [ObservableProperty] string _currentId = "";
    [ObservableProperty] IReadOnlyList<DokuBlock> _blocks = [];
    [ObservableProperty] IReadOnlyList<string> _designNames = [];
    /// <summary>The shown design (null on any other page); picking one shows it.</summary>
    [ObservableProperty] string? _selectedDesign;

    public ReportViewModel(DocumentViewModel doc, ReportPages pages, ReportDesigns? designs = null)
    {
        _pages = pages;
        _designs = designs;
        DesignNames = designs?.List() ?? [];
        Document = doc;
        doc.PropertyChanged += OnDocumentChanged;
        CurrentId = ReportPages.StartPage(LoadAppendix.Read(doc.Document));
        Render();
    }

    public DocumentViewModel Document { get; private set; }
    public bool CanGoBack => _back.Count > 0;
    public bool CanGoForward => _forward.Count > 0;

    /// <summary>Follows a link on the shown page (a page id, relative to the shown page's namespace).</summary>
    public void Navigate(string target) => GoTo(_pages.Resolve(target, CurrentId));

    [RelayCommand]
    void Back()
    {
        if (_back.Count == 0) return;
        _forward.Push(CurrentId);
        CurrentId = _back.Pop();
        Render();
    }

    [RelayCommand]
    void Forward()
    {
        if (_forward.Count == 0) return;
        _back.Push(CurrentId);
        CurrentId = _forward.Pop();
        Render();
    }

    [RelayCommand]
    void Home() => GoTo(ReportPages.StartPage(LoadAppendix.Read(Document.Document)));

    /// <summary>Shows another load (the selected tab changed); history is kept.</summary>
    public void Retarget(DocumentViewModel doc)
    {
        if (ReferenceEquals(doc, Document)) { Render(); return; }
        Document.PropertyChanged -= OnDocumentChanged;
        Document = doc;
        doc.PropertyChanged += OnDocumentChanged;
        Render();
    }

    public void Refresh() => Render();

    /// <summary>The shown page is the load's own report-template note (GRT's custom-report).</summary>
    public bool IsTemplatePage => CurrentId == ReportPages.CustomId;

    /// <summary>The shown page is the user's edited copy, so "Restore original" has something to do.</summary>
    public bool CanRestore => !IsTemplatePage && !IsDesignPage && _pages.IsEdited(CurrentId);

    /// <summary>The design the shown page is, or null.</summary>
    public string? CurrentDesign => _designs != null ? ReportDesigns.DesignName(CurrentId) : null;

    public bool IsDesignPage => CurrentDesign != null;
    public bool HasDesigns => _designs != null;

    /// <summary>Shows a report design.</summary>
    public void ShowDesign(string name)
    {
        var id = ReportDesigns.PageId(name);
        if (string.Equals(id, CurrentId, StringComparison.OrdinalIgnoreCase)) Render();
        else GoTo(id);
    }

    /// <summary>The designs were changed (saved, renamed, deleted): the list and the shown page again.</summary>
    public void RefreshDesigns()
    {
        DesignNames = _designs?.List() ?? [];
        Render();
    }

    /// <summary>A design was renamed (<paramref name="to"/>) or deleted (null) in the designer: the shown page follows
    /// (to the new name, or Home).</summary>
    public void DesignMoved(string from, string? to)
    {
        if (!string.Equals(CurrentDesign, from, StringComparison.OrdinalIgnoreCase)) return;
        if (to == null) { Home(); return; }
        CurrentId = ReportDesigns.PageId(to);
        Render();
    }

    /// <summary>Opens the report designer on a design (null: the shown one, or the built-in); set by the window.</summary>
    public Action<string?>? OpenDesigner { get; set; }

    [RelayCommand]
    void Designer() => OpenDesigner?.Invoke(CurrentDesign);

    partial void OnSelectedDesignChanged(string? value)
    {
        if (!_picking && value != null) ShowDesign(value);
    }

    /// <summary>The shown page's DokuWiki text, as "Edit this Page" opens it; "" for a page that does not exist yet
    /// (Save creates it, as in DokuWiki).</summary>
    public string EditText() => PageText() ?? "";

    /// <summary>Saves page <paramref name="id"/>: the template note goes back into <paramref name="load"/> (the load
    /// the editor was opened on, even if the report has since moved to another tab; one undo step, the load then has
    /// unsaved changes), any other page to the user's copy. Then redraws.</summary>
    public void SavePage(DocumentViewModel load, string id, string text)
    {
        if (id == ReportPages.CustomId)
        {
            var position = (load.IsClosed ? null : ReportPages.TemplatePosition(LoadAppendix.Read(load.Document)))
                ?? throw new InvalidOperationException(Strings.Get("Report_TemplateGone"));
            load.Document.SetNoteText(position, text);
        }
        else _pages.Write(id, text);
        Render();
    }

    /// <summary>Deletes the user's copy of page <paramref name="id"/>, so the shipped page shows again.</summary>
    public void RestorePage(string id)
    {
        _pages.Restore(id);
        Render();
    }

    /// <summary>GRT's "Edit this Page": the shown page's text in the page editor; a design opens in the report designer.</summary>
    [RelayCommand]
    Task EditPage()
    {
        if (CurrentDesign is { } design && OpenDesigner is { } open) { open(design); return Task.CompletedTask; }
        return Document.Dialogs.EditPageAsync(new PageEditViewModel(this));
    }

    /// <summary>Stops following the load (the window closed).</summary>
    public void Detach()
    {
        Document.PropertyChanged -= OnDocumentChanged;
        _renderQueued = false;
    }

    static readonly char[] Forbidden = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    /// <summary>A tester's naming: the load's file name as written (or the page title when unsaved), only characters
    /// some OS forbids removed, then " yyyy-MM-dd HHmm.pdf".</summary>
    public static string SuggestedPdfName(string? loadPath, string pageTitle, DateTime now)
    {
        var name = loadPath != null ? Path.GetFileNameWithoutExtension(loadPath) : pageTitle;
        name = new string(name.Where(c => !char.IsControl(c) && Array.IndexOf(Forbidden, c) < 0).ToArray()).Trim().TrimEnd('.');
        if (name.Length == 0) name = "Report";
        return $"{name} {now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture)}.pdf";
    }

    /// <summary>Writes the shown page as a PDF at the remembered text size; set by the window (it owns the renderer
    /// and the pictures).</summary>
    public Func<Stream, Task>? WritePdf { get; set; }
    /// <summary>The shown page as printed pages at a text size (%); set by the window.</summary>
    public Func<int, Task<PrintedReport>>? RenderPrint { get; set; }
    /// <summary>Shows the print preview over the window; set by the window.</summary>
    public Func<PrintPreviewViewModel, Task>? ShowPreview { get; set; }
    internal Func<string, bool> Printer { get; set; } = SystemPrinter.Print;
    internal Func<string, string, bool> PrintTo { get; set; } = SystemPrinter.PrintTo;
    internal Func<InstalledPrinters> FindPrinters { get; set; } = SystemPrinter.Installed;
    internal Func<string, bool> Opener { get; set; } = SystemOpener.Open;
    internal string PrintFolder { get; set; } = Path.Combine(Path.GetTempPath(), UserDb.AppName);   // One copy of the name
    internal Func<DateTime> Now { get; set; } = () => DateTime.Now;

    string PdfName(DateTime now) => SuggestedPdfName(Document.Document.Path, Title, now);

    [RelayCommand]
    async Task SavePdf()
    {
        if (WritePdf is not { } write) return;
        var path = await Document.Dialogs.SavePdfAsync(PdfName(Now()));
        if (path != null) await PdfOutput.WriteAsync(path, write, Document.Dialogs);
    }

    /// <summary>GRT's Print: the print preview, which prints (<see cref="PrintPreviewViewModel"/>).</summary>
    [RelayCommand]
    Task Print() => RenderPrint is { } render && ShowPreview is { } show
        ? show(new PrintPreviewViewModel(render, PdfName, Document.Dialogs)
            { Printer = Printer, PrintTo = PrintTo, FindPrinters = FindPrinters, Opener = Opener, PrintFolder = PrintFolder, Now = Now })
        : Task.CompletedTask;

    void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Changed: every edit (the report prints inputs and tabs too). ResultLine1: unit changes, step picks. Curves:
        // the last thing a finished compute sets, so the report follows new results.
        // A burst of them (a finished compute raises ResultLine1 and Curves, a unit change ResultLine1 twice) renders
        // once, after it. An edit's Changed still renders at once: the page shows the new input then,
        // not only when the debounced compute is done.
        if (e.PropertyName is nameof(DocumentViewModel.Changed) or nameof(DocumentViewModel.ResultLine1)
            or nameof(DocumentViewModel.Curves)) RenderSoon();
    }

    bool _renderQueued;

    // One render for the changes the document view model makes in one go, through its own post (the UI dispatcher
    // in the app, at once where the post runs inline).
    void RenderSoon()
    {
        if (_renderQueued) return;
        _renderQueued = true;
        Document.Post(() => { if (_renderQueued) Render(); });
    }

    void GoTo(string id)
    {
        _back.Push(CurrentId);
        _forward.Clear();
        CurrentId = id;
        Render();
    }

    string? PageText() =>
        IsTemplatePage ? ReportPages.TemplateText(LoadAppendix.Read(Document.Document))
        : CurrentDesign is { } design ? _designs!.Load(design) is { } d ? ReportDesignMarkup.Build(d, new ReportItemCatalog()) : null
        : _pages.Read(CurrentId);

    void Render()
    {
        _renderQueued = false;
        Title = Document.Document.Caption;
        var text = PageText();
        if (text == null)
            Blocks = [new DokuParagraph([new DokuText(Strings.Format("Report_NotFound", CurrentId), InlineStyle.None)])];
        else
        {
            var values = new ReportValues(Document.Document, Document.Outcome, Document.Units);
            Blocks = DokuParser.Parse(values.Expand(text));
        }
        _picking = true;
        SelectedDesign = CurrentDesign is { } shown ? DesignNames.FirstOrDefault(n => string.Equals(n, shown, StringComparison.OrdinalIgnoreCase)) : null;
        _picking = false;
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        OnPropertyChanged(nameof(IsDesignPage));
    }
}
