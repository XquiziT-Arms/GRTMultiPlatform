// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

/// <summary>GRT's print preview (DokuPrintPreviewWin): text size and zoom ranges, the page grid, Fit width / Fit page.</summary>
public class PrintPreviewLayoutTests
{
    [Theory]
    [InlineData(null, 85)]
    [InlineData(85, 85)]
    [InlineData(40, 40)]
    [InlineData(300, 300)]
    [InlineData(87, 87)]    // a typed size between GRT's steps of 5 is kept
    [InlineData(299, 299)]
    [InlineData(39, 85)]    // out of range: GRT's default
    [InlineData(301, 85)]
    [InlineData(0, 85)]
    [InlineData(-5, 85)]
    public void TextSize_SavedKeptWithinGrtsRange(int? saved, int expected) => Assert.Equal(expected, PrintPreviewLayout.SnapTextSize(saved));

    [Theory]
    [InlineData("83", 83)]
    [InlineData(" 83 % ", 83)]
    [InlineData("83%", 83)]
    [InlineData("83,4", 83)]
    [InlineData("83.5", 84)]
    [InlineData("1000", 300)]   // clamped, not GRT's default
    [InlineData("20", 40)]
    [InlineData("1e9", 300)]
    [InlineData("", null)]      // no number: nothing to set
    [InlineData("  ", null)]
    [InlineData("abc", null)]
    [InlineData(null, null)]
    public void TextSize_TypedIsAWholePercentWithinGrtsRange(string? typed, int? expected) =>
        Assert.Equal(expected, PrintPreviewLayout.ParseTextSize(typed));

    [Theory]
    [InlineData(83, 83)]
    [InlineData(39, 40)]
    [InlineData(301, 300)]
    public void TextSize_ChosenIsClamped(int chosen, int expected) => Assert.Equal(expected, PrintPreviewLayout.ClampTextSize(chosen));

    [Theory]
    [InlineData(null, 10)]
    [InlineData(10, 10)]
    [InlineData(55, 55)]
    [InlineData(100, 100)]
    [InlineData(0, 10)]
    [InlineData(250, 100)]
    public void Zoom_Clamps(int? saved, int expected) => Assert.Equal(expected, PrintPreviewLayout.ClampZoom(saved));

    [Fact]
    public void TextSizes_40To300InStepsOf5()
    {
        var sizes = PrintPreviewLayout.TextSizes;
        Assert.Equal(40, sizes[0]);
        Assert.Equal(300, sizes[^1]);
        Assert.Equal(53, sizes.Count);
        Assert.All(sizes.Zip(sizes.Skip(1)), p => Assert.Equal(5, p.Second - p.First));
    }

    [Fact]
    public void Zoom100_IsA4At150Dpi() =>
        Assert.Equal((1240, 1754), ((int)Math.Round(595 * PrintPreviewLayout.PixelsPerPoint(100)), (int)Math.Round(842 * PrintPreviewLayout.PixelsPerPoint(100))));

    [Fact]
    public void NoPages_FillsTheViewport()
    {
        var g = PrintPreviewLayout.Arrange(0, 100, 140, 800, 600);
        Assert.Empty(g.Pages);
        Assert.Equal((800d, 600d), (g.Width, g.Height));
    }

    [Fact]
    public void OnePage_IsCentred()
    {
        var g = PrintPreviewLayout.Arrange(1, 100, 140, 800, 600);
        Assert.Equal([(350d, 230d)], g.Pages);
        Assert.Equal((800d, 600d), (g.Width, g.Height));
    }

    [Fact]
    public void Pages_FlowLeftToRight_WrapIntoRows_32pxApart()
    {
        // 800 wide: (800 - 32) / (100 + 32) = 5.8 -> 5 columns; 7 pages -> 2 rows
        var g = PrintPreviewLayout.Arrange(7, 100, 140, 800, 200);
        Assert.Equal(5, g.Columns);
        double block = 5 * 100 + 4 * 32, x0 = (800 - block) / 2;
        Assert.Equal((x0, 32d), g.Pages[0]);
        Assert.Equal((x0 + 132, 32d), g.Pages[1]);
        Assert.Equal((x0 + 4 * 132, 32d), g.Pages[4]);
        Assert.Equal((x0, 32d + 172), g.Pages[5]);   // second row starts at the left edge of the block
        Assert.Equal((x0 + 132, 32d + 172), g.Pages[6]);
        Assert.Equal(32 + 2 * 140 + 32 + 32, g.Height);   // taller than the viewport: scrolls
        Assert.Equal(800, g.Width);
    }

    [Fact]
    public void TinyViewport_OneColumn_ScrollsBothWays()
    {
        var g = PrintPreviewLayout.Arrange(3, 100, 140, 50, 50);
        Assert.Equal(1, g.Columns);
        Assert.Equal([(32d, 32d), (32d, 204d), (32d, 376d)], g.Pages);
        Assert.Equal((164d, 32 + 3 * 140 + 2 * 32 + 32d), (g.Width, g.Height));
    }

    [Fact]
    public void FewerPagesThanFit_BlockIsOnlyAsWideAsThePages()
    {
        var g = PrintPreviewLayout.Arrange(2, 100, 140, 2000, 600);
        Assert.Equal(2, g.Columns);
        Assert.Equal((2000 - 232) / 2d, g.Pages[0].X);
    }

    [Fact]
    public void FitWidth_OnePageAcrossTheViewport()
    {
        // A4 at 100 %: 1240 px; a 32 px border each side
        int z = PrintPreviewLayout.FitWidth(595, 2 * 32 + 620);
        Assert.Equal(50, z);
        Assert.Equal(10, PrintPreviewLayout.FitWidth(595, 10));      // tiny: the minimum
        Assert.Equal(100, PrintPreviewLayout.FitWidth(595, 99999));  // huge: the maximum
    }

    [Fact]
    public void FitPage_TheWholePageInTheViewport()
    {
        // height decides: 880 / 1754 = 50.2 % -> 50; width alone would allow more
        Assert.Equal(50, PrintPreviewLayout.FitPage(595, 842, 3000, 64 + 880));
        // width decides
        Assert.Equal(50, PrintPreviewLayout.FitPage(595, 842, 64 + 620, 3000));
        Assert.Equal(10, PrintPreviewLayout.FitPage(595, 842, 0, 0));
    }

    [Fact]
    public void FitWidth_PageThenFitsTheGrid()
    {
        int z = PrintPreviewLayout.FitWidth(595, 900);
        double pw = 595 * PrintPreviewLayout.PixelsPerPoint(z);
        var g = PrintPreviewLayout.Arrange(3, pw, pw * 842 / 595, 900, 700);
        Assert.Equal(1, g.Columns);
        Assert.Equal(900, g.Width);   // no sideways scrolling
    }
}
