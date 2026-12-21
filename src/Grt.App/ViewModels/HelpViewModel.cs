// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.App.Views;
using Grt.Core.Report;

namespace Grt.App.ViewModels;

/// <summary>The help window: one page of the English handbook (<c>help/en</c>) with Back/Forward/Home history.
/// Pages are read as written: no report values, no user copies.</summary>
public sealed partial class HelpViewModel : ObservableObject
{
    public const string StartId = "doku:start";
    public const string SyntaxId = "syntax";
    /// <summary>A tester's tribute to Gordon (help/en/tribute.txt), English only, opened from the Help menu.</summary>
    public const string TributeId = "tribute";

    readonly ReportPages _pages;
    readonly IDialogs _dialogs;
    readonly Stack<string> _back = new(), _forward = new();

    [ObservableProperty] string _title = "";
    [ObservableProperty] string _currentId = "";
    [ObservableProperty] IReadOnlyList<DokuBlock> _blocks = [];

    public HelpViewModel(ReportPages pages, IDialogs dialogs, string id)
    {
        _pages = pages;
        _dialogs = dialogs;
        CurrentId = pages.Normalize(id);
        Render();
    }

    // ---- Search: every help page, each passage that holds the words ----

    public const int MinSearch = 2;

    /// <summary>What the search box holds; the hits follow as it changes (2 characters or more).</summary>
    [ObservableProperty] string _searchText = "";
    [ObservableProperty] IReadOnlyList<HelpHit> _hits = [];
    /// <summary>True when the box holds a search and nothing matched: the window shows "Nothing found".</summary>
    [ObservableProperty] bool _nothingFound;
    /// <summary>True while the box holds a search: the window shows the hit list.</summary>
    public bool IsSearching => Squash(SearchText).Length >= MinSearch;

    /// <summary>Raised after a hit's page is shown: the passage (its index in <see cref="Blocks"/>) to scroll to.</summary>
    public event Action<int>? PassageRequested;

    List<(string Id, string Title, IReadOnlyList<DokuBlock> Blocks)>? _index;

    partial void OnSearchTextChanged(string value)
    {
        Hits = IsSearching ? Search(value) : [];
        NothingFound = IsSearching && Hits.Count == 0;
        OnPropertyChanged(nameof(IsSearching));
    }

    /// <summary>Every passage on every help page (the docs, the FAQ, the syntax page; in the help's language, English
    /// where a page has none) that holds <paramref name="query"/>, ignoring case: a heading, a paragraph, a list line
    /// or a table row each. Pages whose title holds it come first, then the pages in id order, passages in page order.</summary>
    public IReadOnlyList<HelpHit> Search(string query)
    {
        var q = Squash(query);
        if (q.Length == 0) return [];
        _index ??= [.. _pages.Ids()
            .Select(id => (Id: id, Text: _pages.Read(id)))
            .Where(p => p.Text != null)
            .Select(p =>
            {
                var blocks = PageBlocks(p.Text!, p.Id);
                var title = PageTitle(blocks);
                return (p.Id, title.Length > 0 ? title : p.Id, blocks);
            })];
        var hits = new List<HelpHit>();
        foreach (var (id, title, blocks) in _index.OrderBy(p => p.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1))
            for (int b = 0; b < blocks.Count; b++)
                foreach (var passage in Passages(blocks[b]))
                {
                    var text = Squash(passage);
                    int at = text.IndexOf(q, StringComparison.OrdinalIgnoreCase);
                    if (at >= 0) hits.Add(HelpHit.Make(id, title, b, text, at, q.Length));
                }
        return hits;
    }

    /// <summary>Opens the hit's page and scrolls to its passage; no hit given (Enter in the box) = the first hit.</summary>
    [RelayCommand]
    void OpenHit(HelpHit? hit)
    {
        hit ??= Hits.FirstOrDefault();
        if (hit == null) return;
        Show(hit.PageId);
        PassageRequested?.Invoke(hit.Block);
    }

    static IEnumerable<string> Passages(DokuBlock block) => block switch
    {
        DokuHeading h => [Plain(h.Inlines)],
        DokuParagraph p => [Plain(p.Inlines)],
        DokuList l => l.Items.Select(i => Plain(i.Inlines)),
        DokuTable t => t.Cells.GroupBy(c => c.Row).OrderBy(g => g.Key)
            .Select(g => string.Join(" | ", g.OrderBy(c => c.Column).Select(c => Plain(c.Inlines)))),
        _ => [],
    };

    static string Plain(IEnumerable<DokuInline> inlines) => string.Concat(inlines.Select(i => i switch
    {
        DokuText t => t.Text,
        DokuLink l => l.Text.Length > 0 ? l.Text : l.Target,
        DokuBreak => " ",
        _ => "",
    }));

    static string Squash(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    /// <summary>The handbook shipped next to the app, English only.</summary>
    public static ReportPages DefaultPages() => new(Path.Combine(AppContext.BaseDirectory, "help"), "en");

    public bool CanGoBack => _back.Count > 0;
    public bool CanGoForward => _forward.Count > 0;

    /// <summary>Opens page <paramref name="id"/> (a full id, as the menu and F1 give it); the shown page again adds
    /// no history.</summary>
    public void Show(string id)
    {
        var n = _pages.Normalize(id);
        if (n == CurrentId) return;
        _back.Push(CurrentId);
        _forward.Clear();
        CurrentId = n;
        Render();
    }

    /// <summary>Follows a link on the shown page (relative to the shown page's namespace).</summary>
    public void Navigate(string target) => Show(_pages.Resolve(target, CurrentId));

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
    void Home() => Show(StartId);

    /// <summary>The shown page as printed pages at a text size (%); set by the window (it owns the renderer and the
    /// pictures).</summary>
    public Func<int, Task<PrintedReport>>? RenderPrint { get; set; }
    /// <summary>Shows the print preview over the window; set by the window.</summary>
    public Func<PrintPreviewViewModel, Task>? ShowPreview { get; set; }
    internal Func<string, bool> Printer { get; set; } = SystemPrinter.Print;
    internal Func<string, string, bool> PrintTo { get; set; } = SystemPrinter.PrintTo;
    internal Func<InstalledPrinters> FindPrinters { get; set; } = SystemPrinter.Installed;
    internal Func<string, bool> Opener { get; set; } = SystemOpener.Open;
    internal string PrintFolder { get; set; } = Path.Combine(Path.GetTempPath(), "GRTMultiPlatform");
    internal Func<DateTime> Now { get; set; } = () => DateTime.Now;

    /// <summary>Puts text on the clipboard; set by the window.</summary>
    public Func<string, Task>? CopyText { get; set; }

    /// <summary>The shown page as plain text: a blank line between blocks, one line per list item and table row.</summary>
    public static string PageText(IReadOnlyList<DokuBlock> blocks) => string.Join("\n\n", blocks.Select(b => b switch
    {
        DokuList l => string.Join("\n", l.Items.Select(i => new string(' ', 2 * Math.Max(0, i.Depth - 1)) + (i.Ordered ? "1. " : "- ") + Plain(i.Inlines).Trim())),
        _ => string.Join("\n", Passages(b).Select(p => p.Trim())),
    }).Where(s => s.Length > 0));

    /// <summary>Help ▸ Copy page: the shown page's text to the clipboard.</summary>
    [RelayCommand]
    Task CopyPage() => CopyText is { } copy ? copy(PageText(Blocks)) : Task.CompletedTask;

    /// <summary>GRT's Print: the print preview, which prints and saves the PDF (<see cref="PrintPreviewViewModel"/>).</summary>
    [RelayCommand]
    Task Print() => RenderPrint is { } render && ShowPreview is { } show
        ? show(new PrintPreviewViewModel(render, now => ReportViewModel.SuggestedPdfName(null, Title, now), _dialogs)
            { Printer = Printer, PrintTo = PrintTo, FindPrinters = FindPrinters, Opener = Opener, PrintFolder = PrintFolder, Now = Now })
        : Task.CompletedTask;

    void Render()
    {
        var text = _pages.Read(CurrentId);
        Blocks = text == null
            ? [new DokuParagraph([new DokuText(Strings.Format("Report_NotFound", CurrentId), InlineStyle.None)])]
            : PageBlocks(text, CurrentId);
        var heading = PageTitle(Blocks);
        Title = text != null && heading.Length > 0 ? heading : CurrentId;
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
    }

    /// <summary>Drops list lines that link to a page we don't ship (GRT's Contact, Licence, Installation, the plugins,
    /// …): the line starts with such a link (icons or a short label before it are fine) and has no link to a page we do ship. Lists left
    /// empty go, and so do headings left with nothing under them. Prose that mentions such a page stays.</summary>
    IReadOnlyList<DokuBlock> PageBlocks(string text, string id) => WithoutDeadLines(DokuParser.Parse(text), id);

    static string PageTitle(IReadOnlyList<DokuBlock> blocks) => blocks.OfType<DokuHeading>().FirstOrDefault() is { } h
        ? string.Concat(h.Inlines.OfType<DokuText>().Select(t => t.Text)).Trim() : "";

    IReadOnlyList<DokuBlock> WithoutDeadLines(IReadOnlyList<DokuBlock> blocks, string pageId)
    {
        bool Missing(DokuLink l) => !l.IsExternal && _pages.Read(_pages.Resolve(l.Target, pageId)) == null;
        // icons, blanks and a short label ("Q:", "How-To:") may come before the link
        static bool Lead(DokuInline i) => i is DokuImageRun
            || i is DokuText t && (string.IsNullOrWhiteSpace(t.Text) || Regex.IsMatch(t.Text.Trim(), @"^[\w-]+:$"));
        bool Dead(DokuListItem item) =>
            item.Inlines.FirstOrDefault(i => !Lead(i)) is DokuLink first && Missing(first)
            && item.Inlines.OfType<DokuLink>().All(Missing);

        var kept = new List<DokuBlock>();
        var emptied = new HashSet<int>();   // indexes in kept where a list was dropped whole
        foreach (var b in blocks)
        {
            if (b is not DokuList list) { kept.Add(b); continue; }
            var items = list.Items.Where(i => !Dead(i)).ToList();
            if (items.Count > 0) kept.Add(new DokuList(items));
            else emptied.Add(kept.Count);
        }
        // a heading whose section lost everything: only dropped lists between it and the next heading (or the end)
        var result = new List<DokuBlock>();
        for (int k = 0; k < kept.Count; k++)
        {
            if (kept[k] is DokuHeading && emptied.Contains(k + 1)
                && (k + 1 == kept.Count || kept[k + 1] is DokuHeading)) continue;
            result.Add(kept[k]);
        }
        return result;
    }
}

/// <summary>One help search hit: the page (id and title), the passage's block on it, and a short excerpt split around
/// the match so the hit list can highlight it.</summary>
public sealed record HelpHit(string PageId, string PageTitle, int Block, string Before, string Match, string After)
{
    const int Lead = 60, Tail = 120;

    /// <summary>The hit at <paramref name="at"/> in <paramref name="text"/>: up to 60 characters before it and 120
    /// after, cut at a word, with "…" where the passage goes on.</summary>
    public static HelpHit Make(string pageId, string title, int block, string text, int at, int length)
    {
        int stop = at + length, start = Math.Max(0, at - Lead), end = Math.Min(text.Length, stop + Tail);
        if (start > 0 && text.IndexOf(' ', start, at - start) is var s and >= 0) start = s + 1;
        if (end < text.Length && end > stop && text.LastIndexOf(' ', end - 1, end - stop) is var e and >= 0) end = e;
        return new(pageId, title, block, (start > 0 ? "…" : "") + text[start..at], text[at..stop],
            text[stop..end] + (end < text.Length ? "…" : ""));
    }
}
