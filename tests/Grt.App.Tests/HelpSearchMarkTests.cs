// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core.Report;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The help search's words are marked on the page a hit opens, not only in the hit list.</summary>
public sealed class HelpSearchMarkTests : IDisposable
{
    public HelpSearchMarkTests() => Help.Install(new FakeDialogs());
    public void Dispose() => Help.Window?.Close();

    static IEnumerable<Run> Runs(Control root) => root.GetSelfAndVisualDescendants().OfType<TextBlock>()
        .SelectMany(t => t.Inlines?.OfType<Run>() ?? []);

    static List<string> Marked(Control root) => [.. Runs(root)
        .Where(r => ReferenceEquals(r.Background, DokuPageView.HighlightBrush)).Select(r => r.Text ?? "")];

    /// <summary>A tester's case: "Case volume", a hit on the interior-ballistics page; the page it opens marks the
    /// words in the hit's passage (any case), and nothing else is marked; clearing the box clears the marks.</summary>
    [AvaloniaFact]
    public void OpeningAHit_MarksTheSearchWordsOnThePage()
    {
        var w = Help.Open("doku:start");
        var vm = Assert.IsType<HelpViewModel>(w.DataContext);
        var page = w.FindControl<DokuPageView>("Page")!;
        vm.SearchText = "Case volume";
        var hit = vm.Hits.First(h => h.PageId != "doku:start" && h.Match.Equals("case volume", StringComparison.Ordinal));
        vm.OpenHitCommand.Execute(hit);
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();

        var marked = Marked(page);
        Assert.NotEmpty(marked);
        Assert.All(marked, m => Assert.Equal("case volume", m, ignoreCase: true));
        // the hit's own passage holds a mark
        var passage = page.BlockControl(hit.Block)!;
        Assert.NotEmpty(Marked(passage));

        // a new search re-marks the shown page once typing pauses; an empty box clears the marks
        var title = vm.Title;   // the page's heading: on the page for sure
        vm.SearchText = title;
        w.MarkSearchNow();
        Assert.NotEmpty(Marked(page));
        Assert.DoesNotContain(Marked(page), m => m.Equals("case volume", StringComparison.OrdinalIgnoreCase) && !title.Contains(m, StringComparison.OrdinalIgnoreCase));
        vm.SearchText = "";
        w.MarkSearchNow();
        Assert.Empty(Marked(page));
    }

    /// <summary>A match across styles and blanks is marked piece by piece, the rest of the line left as it was; a
    /// link holding the words is marked too; no search marks nothing.</summary>
    [AvaloniaFact]
    public void Page_MarksMatchesAcrossRunsAndLinks()
    {
        IReadOnlyList<DokuBlock> blocks =
        [
            new DokuParagraph([new DokuText("Check the CASE  ", InlineStyle.None), new DokuText("volume", InlineStyle.Bold),
                new DokuText(" and the case volume again.", InlineStyle.None)]),
            new DokuParagraph([new DokuText("See ", InlineStyle.None), new DokuLink("faq:x", "Case volume FAQ", InlineStyle.None)]),
        ];
        var page = new DokuPageView { Highlight = "case volume" };
        var w = new Window { Content = page };
        w.Show();
        page.Show(blocks);
        w.UpdateLayout();

        var first = (TextBlock)page.BlockControl(0)!;
        var runs = first.Inlines!.OfType<Run>().ToList();
        Assert.Equal("Check the CASE  volume and the case volume again.", string.Concat(runs.Select(r => r.Text)));
        Assert.Equal(["CASE  ", "volume", "case volume"], Marked(first));
        Assert.Equal(Avalonia.Media.FontWeight.Bold, runs.Single(r => r.Text == "volume").FontWeight);

        var link = page.BlockControl(1)!.GetVisualDescendants().OfType<Button>().Single();
        Assert.Same(DokuPageView.HighlightBrush, link.Background);

        page.Highlight = null;
        page.Show(blocks);
        Assert.Empty(Marked(page));
        Assert.NotSame(DokuPageView.HighlightBrush, page.BlockControl(1)!.GetVisualDescendants().OfType<Button>().Single().Background);
        w.Close();
    }
}
