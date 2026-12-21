// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A search in the Help guide that finds every passage mentioning a word (CBTO), and the
/// CBTO / BBTO / COAL passage in the CBTO FAQ and the caliber input-field page.</summary>
public sealed class HelpSearchTests : IDisposable
{
    public HelpSearchTests() => Help.Install(new FakeDialogs());
    public void Dispose() => Help.Window?.Close();

    static readonly string HelpRoot = Path.Combine(AppContext.BaseDirectory, "help", "en");
    static HelpViewModel Vm() => new(HelpViewModel.DefaultPages(), new FakeDialogs(), HelpViewModel.StartId);
    static RawInputModifiers Cmd => OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    /// <summary>"CBTO" finds a hit on every help page that mentions it, at least one per line that does, ignoring
    /// case; each hit names its page and marks the word in its excerpt.</summary>
    [AvaloniaFact]
    public void Search_Cbto_FindsEveryPassageThatMentionsIt()
    {
        var vm = Vm();
        var hits = vm.Search("CBTO");
        var pages = Directory.EnumerateFiles(HelpRoot, "*.txt", SearchOption.AllDirectories)
            .Select(f => (Id: string.Join(':', Path.GetRelativePath(HelpRoot, f)[..^4].Split(Path.DirectorySeparatorChar)),
                Lines: File.ReadAllLines(f).Count(l => l.Contains("cbto", StringComparison.OrdinalIgnoreCase))))
            .Where(p => p.Lines > 0).ToList();
        Assert.Contains(pages, p => p.Id == "faq:faq-cbto");
        Assert.Contains(pages, p => p.Id == "doku:inputfields-caliber");
        foreach (var (id, lines) in pages)
            Assert.True(hits.Count(h => h.PageId == id) >= lines, $"{id}: {hits.Count(h => h.PageId == id)} hits for {lines} lines");

        Assert.Equal(hits, vm.Search("cbto"), new HitComparer());
        Assert.All(hits, h =>
        {
            Assert.Equal("CBTO", h.Match, ignoreCase: true);
            Assert.False(string.IsNullOrWhiteSpace(h.PageTitle));
            Assert.True(h.Before.Length + h.After.Length <= 200, $"excerpt too long: {h.Before}{h.Match}{h.After}");
        });
        // the page whose title holds the word comes first
        Assert.Equal("faq:faq-cbto", hits[0].PageId);
    }

    sealed class HitComparer : IEqualityComparer<HelpHit>
    {
        public bool Equals(HelpHit? a, HelpHit? b) => a!.PageId == b!.PageId && a.Block == b.Block
            && string.Equals(a.Before + a.Match + a.After, b.Before + b.Match + b.After, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode(HelpHit h) => h.PageId.GetHashCode();
    }

    [AvaloniaFact]
    public void SearchBox_ListsHits_OrSaysNothingFound()
    {
        var vm = Vm();
        vm.SearchText = "c";   // one letter: not a search yet
        Assert.False(vm.IsSearching);
        Assert.Empty(vm.Hits);
        Assert.False(vm.NothingFound);

        vm.SearchText = "  bbto ";
        Assert.True(vm.IsSearching);
        Assert.NotEmpty(vm.Hits);
        Assert.False(vm.NothingFound);

        vm.SearchText = "qzxjv";
        Assert.Empty(vm.Hits);
        Assert.True(vm.NothingFound);
    }

    /// <summary>Choosing a hit opens its page and asks for its passage: the block whose text holds the word.</summary>
    [AvaloniaFact]
    public void OpenHit_ShowsThePage_AtThePassage()
    {
        var vm = Vm();
        int? asked = null;
        vm.PassageRequested += b => asked = b;
        vm.SearchText = "truer eff. case volume";
        var hit = Assert.Single(vm.Hits, h => h.PageId == "faq:faq-cbto");
        vm.OpenHitCommand.Execute(hit);
        Assert.Equal("faq:faq-cbto", vm.CurrentId);
        Assert.Equal(hit.Block, asked);
        Assert.IsType<Grt.Core.Report.DokuParagraph>(vm.Blocks[hit.Block]);
    }

    /// <summary>In the window: Ctrl+F (Cmd+F) focuses the box, typing lists the hits, Enter opens the first one and
    /// scrolls to it; a search with no hits shows the "nothing found" line.</summary>
    [AvaloniaFact]
    public void Window_CtrlF_Type_Enter_OpensTheFirstHit()
    {
        var w = Help.Open("doku:toolbar");
        var vm = Assert.IsType<HelpViewModel>(w.DataContext);
        var box = w.FindControl<TextBox>("SearchBox")!;
        var panel = w.FindControl<Control>("HitPanel")!;
        Assert.False(panel.IsVisible);

        w.KeyPressQwerty(PhysicalKey.F, Cmd);
        w.KeyReleaseQwerty(PhysicalKey.F, Cmd);
        Assert.True(box.IsFocused);

        w.KeyTextInput("CBTO");
        Assert.Equal("CBTO", vm.SearchText);
        Assert.True(panel.IsVisible);
        Assert.NotEmpty(w.FindControl<ListBox>("HitList")!.Items);
        Assert.False(w.FindControl<TextBlock>("NothingFound")!.IsVisible);

        var first = vm.Hits[0];
        w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        w.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal(first.PageId, vm.CurrentId);
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.IsVisible);   // Enter did not close it

        box.Text = "qzxjv";
        Assert.True(w.FindControl<TextBlock>("NothingFound")!.IsVisible);

        // Escape empties a filled box first, then closes the window
        box.Focus();
        w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal("", vm.SearchText);
        Assert.True(w.IsVisible);
    }

    /// <summary>A hit further down a long page scrolls the page there.</summary>
    [AvaloniaFact]
    public void Window_OpeningAHit_ScrollsToItsPassage()
    {
        var w = Help.Open("doku:start");
        var vm = Assert.IsType<HelpViewModel>(w.DataContext);
        vm.SearchText = "Barrel tuner setting";
        var hit = vm.Hits.First(h => h.PageId == "doku:inputfields-caliber");
        vm.OpenHitCommand.Execute(hit);
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();
        Assert.True(w.FindControl<ScrollViewer>("Scroller")!.Offset.Y > 0);
    }

    /// <summary>A tester's CBTO passage, worded as GMP really uses the values (seating depth, then COAL; eff. case
    /// volume from seating depth and tail), in the FAQ and on the caliber input-field page.</summary>
    [Fact]
    public void CbtoHelp_SaysWhatCbtoBbtoAndCoalDo()
    {
        var faq = File.ReadAllText(Path.Combine(HelpRoot, "faq", "faq-cbto.txt"));
        foreach (var point in new[] { "CBTO on its own", "place to record", "same comparator", "COAL", "average bullet length",
                     "shortest", "tail measurements", "eff. case volume", "internal-ballistics calculation",
                     "seating depth, not with COAL", "assist-projectile-tail" })
            Assert.Contains(point, faq, StringComparison.Ordinal);
        Assert.DoesNotContain("projectile data, next to BBTO", faq, StringComparison.Ordinal);   // CBTO is a caliber row

        var caliber = File.ReadAllText(Path.Combine(HelpRoot, "doku", "inputfields-caliber.txt"));
        var row = caliber.Split('\n').Single(l => l.StartsWith("| CBTO |", StringComparison.Ordinal));
        foreach (var point in new[] { "place to record", "same comparator", "COAL", "tail measurements", "eff. case volume", "faq-cbto" })
            Assert.Contains(point, row, StringComparison.Ordinal);
        Assert.DoesNotContain("GRT", faq + row, StringComparison.Ordinal);
    }
}
