// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

public class DokuTableTests
{
    static DokuTable Table(string text) => Assert.IsType<DokuTable>(Assert.Single(DokuParser.Parse(text)));

    static string Text(DokuTableCell c) => string.Concat(c.Inlines.OfType<DokuText>().Select(t => t.Text));

    [Fact]
    public void Parse_HeaderAndBody()
    {
        var t = Table("^ A ^ B ^\n| 1 | 2 |");
        Assert.Equal((2, 2), (t.Rows, t.Columns));
        Assert.True(t.Cells[0].Header);
        Assert.False(t.Cells[2].Header);
        Assert.Equal("2", Text(t.Cells.Single(c => c.Row == 1 && c.Column == 1)));
    }

    [Fact]
    public void Parse_ColSpan()
    {
        var t = Table("^ wide ^^^\n| a | b | c |");
        var wide = t.Cells.Single(c => c.Row == 0);
        Assert.Equal(3, wide.ColSpan);
        Assert.Equal(3, t.Columns);
    }

    [Fact]
    public void Parse_RowSpan()
    {
        var t = Table("| tall | a |\n| ::: | b |\n| ::: | c |");
        var tall = t.Cells.Single(c => c.Row == 0 && c.Column == 0);
        Assert.Equal(3, tall.RowSpan);
        Assert.DoesNotContain(t.Cells, c => c.Row > 0 && c.Column == 0);
    }

    [Theory]
    [InlineData("|  right|", DokuAlign.Right)]
    [InlineData("|left  |", DokuAlign.Left)]
    [InlineData("|  mid  |", DokuAlign.Center)]
    [InlineData("| x |", DokuAlign.None)]
    public void Parse_Alignment(string row, DokuAlign align) => Assert.Equal(align, Table(row).Cells[0].Align);

    [Fact]
    public void Parse_LinksAndImagesKeepTheirBars()
    {
        var t = Table("| [[a|b]] | {{x.png|t}} |");
        Assert.Equal(2, t.Columns);
        Assert.IsType<DokuLink>(Assert.Single(t.Cells[0].Inlines));
    }

    [Fact]
    public void Parse_TableFullWidthMarker()
    {
        Assert.True(Table("^ a ^ b ^~~~").FullWidth);
        Assert.True(Table("| a |\r| b |\r~~~").FullWidth);
        Assert.False(Table("| a |").FullWidth);
    }

    /// <summary>GMP's own marker: a <c>~~~></c> line after a table runs its last column out to the right margin.</summary>
    [Fact]
    public void Parse_TableStretchLastMarker()
    {
        var t = Table("| a | b |\n| c | d |\n~~~>");
        Assert.True(t.StretchLast);
        Assert.False(t.FullWidth);
        Assert.False(Table("| a |\n~~~").StretchLast);
        Assert.False(Table("| a |").StretchLast);
    }

    /// <summary>GMP's own width line: <c>~~~ 20 30</c> after a table makes it full width with its columns
    /// 20 % and 30 % of the page, the pattern repeating across the columns; <c>*</c> is automatic.</summary>
    [Fact]
    public void Parse_TableColumnWidthsMarker()
    {
        var t = Table("| a | b | c | d |\n~~~ 20 30");
        Assert.True(t.FullWidth);
        Assert.Equal(new int?[] { 20, 30 }, t.ColumnWidths);
        Assert.Equal(new int?[] { null, 45 }, Table("| a | b |\n~~~ * 45").ColumnWidths);
        Assert.Null(Table("| a |\n~~~").ColumnWidths);
        Assert.Null(Table("| a |\n~~~>").ColumnWidths);
        Assert.Null(Table("| a |").ColumnWidths);
    }

    /// <summary>Lines GRT pages could hold keep their old meaning: only the exact width form counts.</summary>
    [Theory]
    [InlineData("~~~ 20 30 40")]
    [InlineData("~~~ twenty 30")]
    [InlineData("~~~ 0 30")]
    [InlineData("~~~ 20 101")]
    [InlineData("~~~ 20")]
    [InlineData("~~~20 30")]
    [InlineData("~~~ * *")]
    public void Parse_OtherTildeLines_StayText(string line)
    {
        var blocks = DokuParser.Parse("| a |\n" + line);
        Assert.Equal(2, blocks.Count);
        Assert.Null(Assert.IsType<DokuTable>(blocks[0]).ColumnWidths);
        Assert.IsType<DokuParagraph>(blocks[1]);
    }

    [Fact]
    public void Parse_MalformedTables_DoNotThrow()
    {
        var t = Table("| ::: | a |\n|| b |\n| 1 | 2 | 3 | 4 |\n^");
        Assert.Equal(4, t.Columns);
        Assert.Equal(4, t.Rows);
    }

    [Fact]
    public void Parse_DefaultFullTemplate()
    {
        var path = Path.Combine(Repo.Root, "reports", "en", "report", "default-full.txt");
        var blocks = DokuParser.Parse(PragmaFree(File.ReadAllText(path)));
        Assert.Contains(blocks, b => b is DokuTable);
        Assert.Contains(blocks, b => b is DokuHeading);
        Assert.Contains(blocks, b => b is DokuImageBlock);
    }

    /// <summary>The template with its <c>~~pragmas~~</c> removed (Task 4's expander with no values does the same).</summary>
    static string PragmaFree(string s) =>
        System.Text.RegularExpressions.Regex.Replace(s, @"~~[A-Za-z_][\w.\-]*(?:\(\s*""[^""]*""\s*\))?~~", "x.png");
}
