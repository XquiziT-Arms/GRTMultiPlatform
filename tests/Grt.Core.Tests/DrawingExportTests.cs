// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's ExportDrawingWin: page list, sizes, clamps and pixels.</summary>
public sealed class DrawingExportTests
{
    static readonly UnitDef Mm = UnitCatalog.Millimetre, In = UnitCatalog.Inch;

    [Fact]
    public void Formats_AreGrtsList()
    {
        var names = DrawingExport.Formats.Select(f => f.Name).ToList();
        Assert.Equal(["Custom", "-", "DIN A0", "DIN A1", "DIN A2", "DIN A3", "DIN A4", "DIN A5", "DIN A6", "-",
            "DIN B4", "DIN B5", "-", "Legal", "Letter", "Ledger", "Executive", "Statement"], names);
        Assert.Equal(new PageFormat("DIN A4", 210, 297), DrawingExport.Find("DIN A4 "));
        Assert.Equal("Custom", DrawingExport.Find("nope").Name);
    }

    [Theory]
    [InlineData(210, "mm", "210 mm")]
    [InlineData(215.9, "mm", "215.9 mm")]
    [InlineData(215.9, "in", "8.5 in")]
    [InlineData(100, "in", "3.937 in")]
    public void Show_InTheUnitWithItsDecimals(double mm, string unit, string text) =>
        Assert.Equal(text, DrawingExport.Show(mm, unit == "in" ? In : Mm));

    [Fact]
    public void Caption_NamesTheSize()
    {
        Assert.Equal("DIN A4 - 210 mm x 297 mm", DrawingExport.Caption(DrawingExport.Find("DIN A4"), Mm));
        Assert.Equal("Letter - 8.5 in x 11 in", DrawingExport.Caption(DrawingExport.Find("Letter"), In));
        Assert.Equal("Benutzerdefiniert", DrawingExport.Caption(DrawingExport.Formats[0], Mm, "Benutzerdefiniert"));
    }

    [Fact]
    public void ParseMm_ReadsTheLeadingNumberInTheUnit()
    {
        Assert.Equal(215.9, DrawingExport.ParseMm("8.5 in", In), 6);
        Assert.Equal(210, DrawingExport.ParseMm("210 mm", Mm), 6);
        Assert.Equal(0, DrawingExport.ParseMm("abc", Mm));
    }

    [Fact]
    public void SizeMin_IsFourInchesInInches()
    {
        Assert.Equal(100, DrawingExport.SizeMinMm(Mm));
        Assert.Equal(101.6, DrawingExport.SizeMinMm(In));
    }

    [Fact]
    public void Normalise_FormatSetsTheSizeInTheDirection()
    {
        var c = DrawingExport.Normalise(new ExportDrawingConfig("DIN A4", Landscape: true), Mm, fromFormat: true);
        Assert.Equal((297d, 210d), (c.WidthMm, c.HeightMm));
        c = DrawingExport.Normalise(c with { Landscape = false }, Mm, fromFormat: true);
        Assert.Equal((210d, 297d), (c.WidthMm, c.HeightMm));
    }

    [Fact]
    public void Normalise_ClampsSizeAndPen_AndKeepsTypedSizes()
    {
        var c = DrawingExport.Normalise(new ExportDrawingConfig("DIN A4", 50, 400, 0), In, fromFormat: false);
        Assert.Equal((101.6, 400d), (c.WidthMm, c.HeightMm));
        Assert.Equal(DrawingExport.PenMinMm, c.PenMm);
        Assert.Equal("DIN A4", c.Format);
        Assert.Equal("Custom", DrawingExport.Normalise(new ExportDrawingConfig("x"), Mm, true).Format);
    }

    [Fact]
    public void Pixels_AreIntDpiOver25_4TimesMm()
    {
        Assert.Equal(2480, DrawingExport.Px(210));
        Assert.Equal(3507, DrawingExport.Px(297));
        Assert.True(DrawingExport.PxOk(16384));
        Assert.False(DrawingExport.PxOk(16385));
        Assert.False(DrawingExport.PxOk(0));
        Assert.False(DrawingExport.PxOk(DrawingExport.Px(1388)));   // 16393 px
    }

    [Fact]
    public void PenPx_IsInchesTimesDpi_AtLeastOne()
    {
        Assert.Equal(1, DrawingExport.PenPx(DrawingExport.PenMinMm), 9);
        Assert.Equal(1, DrawingExport.PenPx(0.01));
        Assert.Equal(0.5 / 25.4 * 300, DrawingExport.PenPx(0.5), 9);
    }
}
