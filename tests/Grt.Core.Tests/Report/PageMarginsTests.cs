// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

/// <summary>The printed page's margins: 56 pt by default, each side 5..60 mm, shown and typed in mm or inches.</summary>
public sealed class PageMarginsTests
{
    const double Mm = 72 / 25.4;

    [Fact]
    public void Default_Is56PointsOnEverySide()
    {
        Assert.Equal(new PageMargins(56, 56, 56, 56), PageMargins.Default);
        Assert.Equal(PageMargins.Default, new PageMargins());
        Assert.Equal(5 * Mm, PageMargins.MinPoints, 9);
        Assert.Equal(60 * Mm, PageMargins.MaxPoints, 9);
    }

    [Fact]
    public void Clamped_KeepsEachSideIn5To60Mm_NotANumberIsTheDefault()
    {
        var m = new PageMargins(0, 1000, double.NaN, 72).Clamped();
        Assert.Equal(PageMargins.MinPoints, m.Left);
        Assert.Equal(PageMargins.MaxPoints, m.Top);
        Assert.Equal(56, m.Right);
        Assert.Equal(72, m.Bottom);
        Assert.Same(PageMargins.Default, PageMargins.FromSaved(null));
        Assert.Equal(new PageMargins(PageMargins.MinPoints, 56, 56, 56), PageMargins.FromSaved(new PageMargins(-5)));
    }

    [Theory]
    [InlineData("20", true, 20 * 72 / 25.4)]
    [InlineData("12.5", true, 12.5 * 72 / 25.4)]
    [InlineData("12,5", true, 12.5 * 72 / 25.4)]
    [InlineData(" 15 mm ", true, 15 * 72 / 25.4)]
    [InlineData("1", false, 72)]
    [InlineData("0.5 in", false, 36)]
    [InlineData("0,75\"", false, 54)]
    [InlineData("1", true, 5 * 72 / 25.4)]       // under 5 mm
    [InlineData("100", true, 60 * 72 / 25.4)]    // over 60 mm
    [InlineData("3", false, 60 * 72 / 25.4)]     // 3 in is over 60 mm
    public void Parse_TakesEitherDecimalMark_AndClamps(string text, bool metric, double points)
    {
        Assert.Equal(points, PageMargins.Parse(text, metric, CultureInfo.InvariantCulture)!.Value, 9);
        Assert.Equal(points, PageMargins.Parse(text, metric, CultureInfo.GetCultureInfo("de-DE"))!.Value, 9);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("mm")]
    [InlineData("wide")]
    public void Parse_NoNumber_IsNull(string? text) => Assert.Null(PageMargins.Parse(text, true, CultureInfo.InvariantCulture));

    [Fact]
    public void Format_MmWithOneDecimal_InchesWithTwo()
    {
        Assert.Equal("19.8", PageMargins.Format(56, true, CultureInfo.InvariantCulture));
        Assert.Equal("19,8", PageMargins.Format(56, true, CultureInfo.GetCultureInfo("de-DE")));
        Assert.Equal("0.78", PageMargins.Format(56, false, CultureInfo.InvariantCulture));
        Assert.Equal("5", PageMargins.Format(PageMargins.MinPoints, true, CultureInfo.InvariantCulture));
        Assert.Equal("60", PageMargins.Format(PageMargins.MaxPoints, true, CultureInfo.InvariantCulture));
        Assert.Equal("1", PageMargins.Format(72, false, CultureInfo.InvariantCulture));
    }
}
