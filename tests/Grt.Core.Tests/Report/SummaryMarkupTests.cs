// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

public class SummaryMarkupTests
{
    static SummarySpan Plain(string text, int size = 0) => new(text, size, false, false, false, false);

    [Fact]
    public void Lines_SplitAtAnyLineEnd_OuterBlankLinesTrimmed()
    {
        var lines = SummaryMarkup.Parse("\r\n a\rb\r\n\nc \n\n");
        Assert.Equal(["a", "b", "", "c"], lines.Select(l => string.Concat(l.Spans.Select(s => s.Text))));
    }

    [Fact]
    public void EqualsRuns_SetTheSize_AndMaySpanLines()   // GRT's default: ==line 2 … line 3==
    {
        var lines = SummaryMarkup.Parse("===Cal===\r==a\rb==\rc");
        Assert.Equal([Plain("Cal", 3)], lines[0].Spans);
        Assert.Equal([Plain("a", 2)], lines[1].Spans);
        Assert.Equal([Plain("b", 2)], lines[2].Spans);
        Assert.Equal([Plain("c")], lines[3].Spans);
    }

    [Fact]
    public void Marks_Toggle_AndNest()
    {
        var spans = SummaryMarkup.Parse("!!L:!! //v// **b __u__**").Single().Spans;
        Assert.Equal(new SummarySpan("L:", 0, false, false, false, true), spans[0]);
        Assert.Equal(Plain(" "), spans[1]);
        Assert.Equal(new SummarySpan("v", 0, false, true, false, false), spans[2]);
        Assert.Equal(new SummarySpan("b ", 0, true, false, false, false), spans[4]);
        Assert.Equal(new SummarySpan("u", 0, true, false, true, false), spans[5]);
    }

    [Fact]
    public void HighlightAroundAHeading()   // GRT's default first line
    {
        var spans = SummaryMarkup.Parse("!!===.308 Win===!!").Single().Spans;
        Assert.Equal([new SummarySpan(".308 Win", 3, false, false, false, true)], spans);
    }

    [Theory]
    [InlineData("----", 1)]
    [InlineData("-----", 2)]
    [InlineData(" ------ ", 3)]
    [InlineData("---", 0)]
    public void DashLines_AreRules(string line, int rule)
    {
        var l = SummaryMarkup.Parse("x\n" + line + "\ny")[1];
        Assert.Equal(rule, l.Rule);
        if (rule > 0) Assert.Empty(l.Spans);
    }

    [Fact]
    public void AMarkWithoutPartner_IsText()
    {
        Assert.Equal([Plain("see http://x and a=b")], SummaryMarkup.Parse("see http://x and a=b").Single().Spans);
        Assert.Equal([Plain("5 ** 2")], SummaryMarkup.Parse("5 ** 2").Single().Spans);
    }

    [Fact]
    public void Blank_IsNoLines() => Assert.Empty(SummaryMarkup.Parse(" \r\n "));

    /// <summary>Placeholders are filled after the marks are read: an empty value or one with marks in it leaves the
    /// layout alone.</summary>
    [Fact]
    public void Fill_IsAppliedAfterTheMarks()
    {
        string Fill(string s) => s.Replace("~~cal~~", "").Replace("~~path~~", "C://a**b");
        var lines = SummaryMarkup.Parse("!!===~~cal~~===!!\n==b ~~path~~\nc==", Fill);
        Assert.Empty(lines[0].Spans);
        Assert.Equal([Plain("b C://a**b", 2)], lines[1].Spans);
        Assert.Equal([Plain("c", 2)], lines[2].Spans);
    }
    [Fact]
    public void Default_IsGrtsHeading()
    {
        var lines = SummaryMarkup.Parse(SummaryMarkup.Default);
        Assert.Equal(4, lines.Count);
        Assert.Equal([new SummarySpan("~~work.CaliberName~~", 3, false, false, false, true)], lines[0].Spans);
        Assert.Equal(1, lines[3].Rule);
        Assert.Contains("!!{kTextHuelsenvolumen}:!! //~~work.casevol~~//==", SummaryMarkup.Default);
    }

    [Fact]
    public void AddMenu_IsGrtsThreeGroups()
    {
        Assert.Equal(["file", "result", "work"], SummaryMarkup.AddMenu.Select(g => g.Source));
        Assert.Equal([2, 23, 46], SummaryMarkup.AddMenu.Select(g => g.Names.Count));
        Assert.Equal("RecoilVelocity", SummaryMarkup.AddMenu[1].Names[^1]);
        Assert.Equal("a0", SummaryMarkup.AddMenu[2].Names[0]);
        Assert.Equal("z2", SummaryMarkup.AddMenu[2].Names[^1]);
    }

    [Fact]
    public void Uses_FindsThePlaceholder_AnyCase()
    {
        Assert.True(SummaryMarkup.Uses("a ~~WORK.oal~~ b", "work", "oal"));
        Assert.False(SummaryMarkup.Uses("~~work.oal~~", "result", "oal"));
        Assert.False(SummaryMarkup.Uses("~~work.oalx~~", "work", "oal"));
    }

    [Fact]
    public void Insert_PutsThePlaceholderAtTheCaret()
    {
        Assert.Equal("a ~~file.name~~b", SummaryMarkup.Insert("a b", 2, "file", "name"));
        Assert.Equal("ab~~work.mc~~", SummaryMarkup.Insert("ab", 9, "work", "mc"));
        Assert.Equal("~~work.mc~~ab", SummaryMarkup.Insert("ab", -1, "work", "mc"));
    }
}
