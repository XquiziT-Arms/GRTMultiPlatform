// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core.Report;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The handbook shipped next to the app (help/en, copied to the test output). The test output also holds
/// the picture fixture (help/en/test, help/en/media) from this project; it is not part of the handbook.</summary>
public sealed class HelpContentTests
{
    static readonly string Root = Path.Combine(AppContext.BaseDirectory, "help", "en");
    static readonly ReportPages Pages = HelpViewModel.DefaultPages();

    /// <summary>Every shipped page as its id (doku:start, faq:faq, syntax).</summary>
    static List<string> Ids() => Directory.GetFiles(Root, "*.txt", SearchOption.AllDirectories).Order()
        .Select(f => Path.GetRelativePath(Root, f)[..^4].Replace(Path.DirectorySeparatorChar, ':'))
        .Where(id => !id.StartsWith("test:")).ToList();

    public static TheoryData<string> PageIds() => new(Ids());

    static IEnumerable<DokuInline> Inlines(IEnumerable<DokuBlock> blocks) => blocks.SelectMany(b => b switch
    {
        DokuHeading h => h.Inlines,
        DokuParagraph p => p.Inlines,
        DokuList l => l.Items.SelectMany(i => i.Inlines),
        DokuTable t => t.Cells.SelectMany(c => c.Inlines),
        _ => [],
    });

    /// <summary>The start page's "Questions and answers" table lists exactly the questions and guides of faq:faq,
    /// in the same order and with the same titles, so neither list hides a page the other shows.</summary>
    [Fact]
    public void StartPage_QuestionsAndAnswers_MatchesTheFaqPage()
    {
        var link = new System.Text.RegularExpressions.Regex(@"\[\[(en:[a-z]+:[^|\]]+)\|([^\]]+)\]\]");
        List<string> Links(string text, string skip) =>
            link.Matches(text).Select(m => m.Groups[1].Value + "|" + m.Groups[2].Value)
                .Where(l => !l.StartsWith(skip + "|")).ToList();
        var faq = File.ReadAllText(Path.Combine(Root, "faq", "faq.txt"));
        var start = File.ReadAllText(Path.Combine(Root, "doku", "start.txt"));
        int from = start.IndexOf("==== Questions and answers ====", StringComparison.Ordinal);
        Assert.True(from >= 0, "start page has no Questions and answers section");
        int to = start.IndexOf("\n=====", from + 1, StringComparison.Ordinal);
        var section = to < 0 ? start[from..] : start[from..to];
        var expected = Links(faq, "en:doku:start");
        Assert.True(expected.Count >= 10, $"{expected.Count} questions on faq:faq");
        Assert.Equal(expected, Links(section, "en:faq:faq"));
    }

    [Fact]
    public void Ships_TheHandbook() => Assert.True(Ids().Count >= 50, $"{Ids().Count} pages");

    /// <summary>Every page the app opens from a window (F1, Help menu) is shipped.</summary>
    [Theory]
    [InlineData(HelpViewModel.StartId)]
    [InlineData(HelpViewModel.SyntaxId)]
    [InlineData(HelpViewModel.TributeId)]
    [InlineData("faq:faq")]
    [InlineData("doku:assist-aeffcalculator")]
    [InlineData("doku:assist-initialpressure")]
    [InlineData("doku:assist-powdermass")]
    [InlineData("doku:assist-powdertempcoeff")]
    [InlineData("doku:assist-projectile-tail")]
    [InlineData("doku:ballisticcalculator")]
    [InlineData("doku:bpcalculator")]
    [InlineData("doku:burnratechart")]
    [InlineData("doku:cartridgedesigner")]
    [InlineData("doku:dbcaliber")]
    [InlineData("doku:dbprojectile")]
    [InlineData("doku:dbpropellant")]
    [InlineData("doku:inputfields-caliber")]
    [InlineData("doku:inputfields-projectile")]
    [InlineData("doku:inputfields-propellant")]
    [InlineData("doku:obtconcept")]
    [InlineData("doku:ppsearch")]
    [InlineData("doku:report")]
    [InlineData("doku:report-pragmas")]
    [InlineData("doku:shotgroup")]
    [InlineData("doku:unitcalculator")]
    public void Ships(string id) => Assert.NotNull(Pages.Read(id));

    /// <summary>Each page starts with a level-1 heading (the window title) and has text under it.</summary>
    [Theory]
    [MemberData(nameof(PageIds))]
    public void Page_HasATitleAndText(string id)
    {
        var blocks = DokuParser.Parse(Pages.Read(id)!);
        var first = Assert.IsType<DokuHeading>(blocks[0]);
        Assert.Equal(1, first.Level);
        Assert.True(blocks.Count > 1, id);
    }

    /// <summary>Every link to another help page leads to a shipped page.</summary>
    [Theory]
    [MemberData(nameof(PageIds))]
    public void Links_LeadToShippedPages(string id)
    {
        var dead = Inlines(DokuParser.Parse(Pages.Read(id)!)).OfType<DokuLink>().Where(l => !l.IsExternal)
            .Select(l => l.Target.Split('#')[0]).Where(t => t.Length > 0)
            .Where(t => Pages.Read(Pages.Resolve(t, id)) == null);
        Assert.Empty(dead);
    }

    /// <summary>Every shipped page can be reached from the start page.</summary>
    [Fact]
    public void EveryPage_IsLinked()
    {
        var seen = new HashSet<string>();
        var todo = new Queue<string>([HelpViewModel.StartId]);
        while (todo.TryDequeue(out var id))
        {
            if (!seen.Add(id) || Pages.Read(id) is not { } text) continue;
            foreach (var l in Inlines(DokuParser.Parse(text)).OfType<DokuLink>().Where(l => !l.IsExternal))
                todo.Enqueue(Pages.Resolve(l.Target.Split('#')[0], id));
        }
        Assert.All(Ids(), id => Assert.Contains(id, seen));
    }

    /// <summary>The pages carry no pictures and the handbook no media folder (the test fixture's aside).</summary>
    [Theory]
    [MemberData(nameof(PageIds))]
    public void Page_HasNoPictures(string id)
    {
        var blocks = DokuParser.Parse(Pages.Read(id)!);
        Assert.Empty(blocks.OfType<DokuImageBlock>());
        Assert.Empty(Inlines(blocks).OfType<DokuImageRun>());
    }

    /// <summary>A tester's tribute links to two web pages (opened in the browser, as every http(s) link in help).</summary>
    [Fact]
    public void TributePage_LinksToTheWeb() =>
        Assert.Equal(["https://atariuptodate.de/en/authors/richard-gordon-faika-1053", "https://www.grtools.de/doku.php?id=start"],
            Inlines(DokuParser.Parse(Pages.Read(HelpViewModel.TributeId)!)).OfType<DokuLink>().Where(l => l.IsExternal).Select(l => l.Target));

    /// <summary>The tribute is a tester's own English text: no other language has the page, and its menu label is
    /// the English one in every shipped language (only its Alt letter moves where the language's Help menu needs it).</summary>
    [Fact]
    public void TributePage_IsEnglishOnly()
    {
        var help = Path.Combine(Samples.Root, "help");
        Assert.True(File.Exists(Path.Combine(help, "en", "tribute.txt")));
        Assert.DoesNotContain(Directory.GetDirectories(help),
            d => Path.GetFileName(d) != "en" && File.Exists(Path.Combine(d, "tribute.txt")));
        static string Words(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\(_.\)", "").Replace("_", "");
        var label = Words(Strings.English().Single(e => e.Key == "Cmd_CharlieTribute").Value);
        Assert.Equal("Charlie's tribute to Gordon…", label);
        foreach (var f in Directory.GetFiles(Path.Combine(Samples.Root, "src", "Grt.App", "Translations"), "gmp.*.locale"))
            Assert.Equal(label, Words(Grt.Core.LocaleFile.Load(f).Texts()[GmpTexts.Id("Cmd_CharlieTribute")]));
    }

    [Theory]
    [InlineData("doku:install")]
    [InlineData("doku:license")]
    [InlineData("doku:plugin-api")]
    [InlineData("doku:ubcs")]
    [InlineData("doku:devteam")]
    [InlineData("faq:faq-translation")]
    public void LeavesOut(string id) => Assert.Null(Pages.Read(id));

    /// <summary>The review: the OBT page called half-nodes "the points halfway between nodes", but a
    /// half-node is N + ½ in Long's formula (EngineUnitTests pins the times).</summary>
    [Fact]
    public void ObtPage_HalfNodes_AreNotCalledHalfway()
    {
        var page = File.ReadAllText(Path.Combine(Root, "doku", "obtconcept.txt"));
        Assert.DoesNotContain("halfway between nodes", page);
        Assert.Contains("N + ½ in Long's formula", page);
    }

    /// <summary>The review: a typed target was ignored without a word. A pressure, velocity, BT or BLT
    /// target counts only with both limits (SynthTargets.Normalized, as Gordon's); the page and the message say so.</summary>
    [Fact]
    public void PowderSearchPage_SaysATargetNeedsBothLimits()
    {
        var page = File.ReadAllText(Path.Combine(Root, "doku", "ppsearch.txt"));
        Assert.Contains("fill in both a minimum and a maximum", page);
        Assert.Contains("A target without both limits is ignored", page);
        Assert.Contains("min and a max", Strings.Get("Synth_NoTarget"));
    }
}
