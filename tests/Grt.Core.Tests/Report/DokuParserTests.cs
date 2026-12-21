// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

/// <summary>DokuWiki page text → blocks: the subset GRT's report pages use. Records hold lists, so tests compare
/// fields, not whole records.</summary>
public class DokuParserTests
{
    static IReadOnlyList<DokuInline> Para(string text) =>
        Assert.IsType<DokuParagraph>(Assert.Single(DokuParser.Parse(text))).Inlines;

    static string Plain(IReadOnlyList<DokuInline> inlines) =>
        string.Concat(inlines.Select(i => i switch { DokuText t => t.Text, DokuLink l => l.Text, DokuBreak => "\n", _ => "" }));

    [Fact]
    public void KeepLineBreaks_PlainLinesStayOnTheirOwnLines()
    {
        var blocks = DokuParser.Parse(DokuParser.KeepLineBreaks("one\r\ntwo\nthree\n\nfour"));
        Assert.Equal(2, blocks.Count);
        Assert.Equal("one\ntwo\nthree", Plain(Assert.IsType<DokuParagraph>(blocks[0]).Inlines));
        Assert.Equal("four", Plain(Assert.IsType<DokuParagraph>(blocks[1]).Inlines));
    }

    [Fact]
    public void KeepLineBreaks_ALineEndingInOneBackslash_KeepsItOnThatLine()
    {
        var lines = Plain(Para(DokuParser.KeepLineBreaks("Path: D:\\Loads\\\nnext line"))).Split('\n');
        Assert.Equal(["Path: D:\\Loads\\", "next line"], lines.Select(l => l.Trim()));
    }

    [Theory]
    [InlineData("^ a ^ b ^\n| 1 | 2 |")]
    [InlineData("text\n  * item\n  * item")]
    [InlineData("==== Head ====\ntext")]
    [InlineData("text\n----\ntext")]
    [InlineData("one\\\\\ntwo")]
    [InlineData("single")]
    public void KeepLineBreaks_LeavesMarkupAlone(string text) =>
        Assert.Equal(text, DokuParser.KeepLineBreaks(text));

    [Theory]
    [InlineData("====== Title ======", 1)]
    [InlineData("===== Title =====", 2)]
    [InlineData("==== Title ====", 3)]
    [InlineData("=== Title ===", 4)]
    [InlineData("== Title ==", 5)]
    public void Parse_Headings(string line, int level)
    {
        var h = Assert.IsType<DokuHeading>(Assert.Single(DokuParser.Parse(line)));
        Assert.Equal(level, h.Level);
        Assert.Equal("Title", Plain(h.Inlines).Trim());
    }

    [Fact]
    public void Parse_Emphasis()
    {
        var runs = Para("a **b** //c// __d__ ''e''").OfType<DokuText>().ToList();
        Assert.Contains(runs, r => r.Text == "b" && r.Style == InlineStyle.Bold);
        Assert.Contains(runs, r => r.Text == "c" && r.Style == InlineStyle.Italic);
        Assert.Contains(runs, r => r.Text == "d" && r.Style == InlineStyle.Underline);
        Assert.Contains(runs, r => r.Text == "e" && r.Style == InlineStyle.Mono);
    }

    [Fact]
    public void Parse_NestedEmphasis() =>
        Assert.Contains(Para("__**x**__").OfType<DokuText>(), r => r.Text == "x" && r.Style == (InlineStyle.Bold | InlineStyle.Underline));

    [Fact]
    public void Parse_UnclosedMarker_StaysText() => Assert.Equal("a ** b", Plain(Para("a ** b")));

    [Fact]
    public void Parse_UrlSlashes_StayText() => Assert.Equal("see http://x.de/y", Plain(Para("see http://x.de/y")));

    [Fact]
    public void Parse_Links()
    {
        var links = Para("[[report:default-full|Detailed report]] and [[https://grtools.de]]").OfType<DokuLink>().ToList();
        Assert.Equal("report:default-full", links[0].Target);
        Assert.Equal("Detailed report", links[0].Text);
        Assert.False(links[0].IsExternal);
        Assert.Equal("https://grtools.de", links[1].Text);
        Assert.True(links[1].IsExternal);
    }

    [Fact]
    public void Parse_LineBreak_EatsOneSpace()
    {
        var inlines = Para(@"a\\ b");
        Assert.IsType<DokuBreak>(inlines[1]);
        Assert.Equal("b", ((DokuText)inlines[2]).Text);
    }

    [Fact]
    public void Parse_Nowiki_IsLiteral() => Assert.Equal("**x**", Plain(Para("%%**x**%%")));

    [Fact]
    public void Parse_StripsColorAndSizeTags() => Assert.Equal("red", Plain(Para("<color red>red</color>")));

    [Fact]
    public void Parse_Lists()
    {
        var list = Assert.IsType<DokuList>(Assert.Single(DokuParser.Parse("  * one\n    * two\n  - three")));
        Assert.Equal([(1, false), (2, false), (1, true)], list.Items.Select(i => (i.Depth, i.Ordered)).ToArray());
        Assert.Equal("two", Plain(list.Items[1].Inlines));
    }

    [Fact]
    public void Parse_Rule() => Assert.IsType<DokuRule>(Assert.Single(DokuParser.Parse("----")));

    [Fact]
    public void Parse_ParagraphLinesJoin_BlankLineSplits()
    {
        var blocks = DokuParser.Parse("a\nb\n\nc");
        Assert.Equal(2, blocks.Count);
        Assert.Equal("a b", Plain(((DokuParagraph)blocks[0]).Inlines));
    }

    [Theory]
    [InlineData("{{x.png?400x300}}", 400, 300, null, DokuAlign.None)]
    [InlineData("{{  x.png?400}}", 400, null, null, DokuAlign.Right)]
    [InlineData("{{x.png?50% }}", null, null, 50, DokuAlign.Left)]
    [InlineData("{{ x.png }}", null, null, null, DokuAlign.Center)]
    public void Parse_ImageBlock(string text, int? w, int? h, int? pct, DokuAlign align)
    {
        var img = Assert.IsType<DokuImageBlock>(Assert.Single(DokuParser.Parse(text))).Image;
        Assert.Equal(("x.png", w, h, pct, align), (img.Name, img.Width, img.Height, img.Percent, img.Align));
    }

    [Theory]
    [InlineData("{{appendix.MeasurementTrackDiagram.png?appendixID=2&group=1&shot=3}}", 2, 1, 3)]
    [InlineData("{{appendix.MeasurementTrackDiagram.png?AppendixId=4&100%}}", 4, null, null)]
    [InlineData("{{appendix.MeasurementTrackDiagram.png?appendixID=x&GROUP=2}}", null, 2, null)]
    [InlineData("{{x.png?400}}", null, null, null)]
    public void Parse_ImageAppendixOptions(string text, int? appendix, int? group, int? shot)
    {
        var img = Assert.IsType<DokuImageBlock>(Assert.Single(DokuParser.Parse(text))).Image;
        Assert.Equal((appendix, group, shot), (img.AppendixId, img.Group, img.Shot));
    }

    [Fact]
    public void Parse_ImageAppendixOptions_KeepTheSize()
    {
        var img = Assert.IsType<DokuImageBlock>(Assert.Single(DokuParser.Parse("{{a.png?appendixID=1&50%}}"))).Image;
        Assert.Equal(("a.png", 50), (img.Name, img.Percent));
    }

    [Fact]
    public void Parse_ImageTitle() =>
        Assert.Equal("Drawing", Assert.IsType<DokuImageBlock>(Assert.Single(DokuParser.Parse("{{x.png|Drawing}}"))).Image.Title);

    [Fact]
    public void Parse_InlineImage_InText() =>
        Assert.Contains(Para("before {{x.png}} after"), i => i is DokuImageRun { Image.Name: "x.png" });

    [Fact]
    public void Parse_CrOnlyLineEnds_SameAsLf()
    {
        var lf = DokuParser.Parse("== A ==\ntext\n\n  * item");
        var cr = DokuParser.Parse("== A ==\rtext\r\r  * item");
        Assert.Equal(lf.Select(b => b.GetType()), cr.Select(b => b.GetType()));
        Assert.Equal(3, cr.Count);
    }

    [Fact]
    public void Parse_Garbage_DoesNotThrow()
    {
        foreach (var s in new[] { "", "[[", "{{", "**", "^", "|", "~~~", "==", "  *", "%%", "\\\\", "{{?}}", "[[|]]" })
            DokuParser.Parse(s);
    }

    [Theory]
    [InlineData("A\n~~PrinterPageBreak~~\nB")]
    [InlineData("A\r\n  ~~printerpagebreak~~  \r\nB")]
    public void Parse_PageBreakOnItsOwnLine_IsABlock(string text)
    {
        var blocks = DokuParser.Parse(text);
        Assert.Equal(3, blocks.Count);
        Assert.IsType<DokuParagraph>(blocks[0]);
        Assert.IsType<DokuPageBreak>(blocks[1]);
        Assert.Equal("B", Plain(Assert.IsType<DokuParagraph>(blocks[2]).Inlines));
    }

    [Fact]
    public void Parse_PageBreakInsideALine_IsDropped() =>
        Assert.Equal("A B", Plain(Para("A ~~PrinterPageBreak~~B")));
}
