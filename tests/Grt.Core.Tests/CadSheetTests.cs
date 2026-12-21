// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's CAD sheet: frame, title block, values table, scale fit.
/// A 600 × 800 canvas at zoom 1: margin 7, sheet 585 × 785, band 15, title block 37.</summary>
public sealed class CadSheetTests
{
    static readonly (string, string)[] Cal =
    [
        .. ChamberDrawingTests.Mauser, ("ciporigin", "US"), ("ciptype", "Rifle rimless"), ("cipdate", "2012-05-30"),
        ("ciprevdate", "1900-1-1"), ("L1", "37.84"), ("Pmax", "4350"), ("EE", "3400"), ("delta", "36"),
    ];

    static Func<string, string?> Col(params (string Name, string Value)[] cols)
    {
        var d = cols.ToDictionary(c => c.Name, c => c.Value, StringComparer.OrdinalIgnoreCase);
        return n => d.TryGetValue(n, out var v) ? v : null;
    }

    static CadSheetPicture Lay(DrawingKind kind = DrawingKind.Cartridge, double w = 600, double h = 800,
        UnitSet? units = null, (string, string)[]? cols = null) =>
        CadSheet.Layout(Col(cols ?? Cal), kind, w, h, units);

    [Fact]
    public void Sheet_HasTheMarginsBandAndTitleBlock()
    {
        var p = Lay();
        Assert.Equal(1, p.A12);
        Assert.Equal(new Box(7, 7, 585, 785), p.Sheet);
        Assert.Equal(15, p.Band);
        Assert.Equal(new Box(22, 22, 555, 37), p.Header.Clip);
        Assert.Equal(new Box(23, 60, 553, 716), p.Area);   // (b+1, b+hdrH+1, innerW−2, innerH−hdrH−2)
    }

    [Fact]
    public void Sheet_GrowsTheBandWithTheDrawingHeight()
    {
        var p = Lay(h: 2000);
        Assert.Equal(2, p.A12);
        Assert.Equal(30, p.Band);   // int(4·pxmm·2)
    }

    [Fact]
    public void Frame_HasTenColumnsAndSixRowsBothSides_AndFourTriangles()
    {
        var p = Lay();
        var labels = p.Frame.Texts.Select(t => t.Text).ToList();
        foreach (var d in "0123456789") Assert.Equal(2, labels.Count(l => l == d.ToString()));
        foreach (var c in "ABCDEF") Assert.Equal(2, labels.Count(l => l == c.ToString()));
        Assert.All(p.Frame.Texts, t => Assert.Equal(CadInk.Border, t.Ink));
        Assert.Equal(4, p.Triangles.Count);
        Assert.Contains(p.Frame.Rects, r => r == p.Sheet);
    }

    [Theory]
    [InlineData(2.1164, "2.12 : 1")]
    [InlineData(1, "1.00 : 1")]
    [InlineData(0.5, "1 : 2.00")]
    [InlineData(0, "? : 1")]
    public void ScaleText_AsGrt(double ratio, string text) => Assert.Equal(text, CadSheet.ScaleText(ratio));

    [Fact]
    public void Header_ShowsTheCaliberCells()
    {
        var p = Lay();
        var t = p.Header.Texts.Select(x => x.Text).ToList();
        foreach (var s in new[] { "GMP", "8 x 57 IS", "US", "Standard", "CIP", "Type", "rimless", "Date", "2012-05-30",
                     "Rev. Date", "1900-1-1", "Scale", p.ScaleText })
            Assert.Contains(s, t);
        // the scale cell is the rightmost: its left divider is right of every other cell's text
        var scale = p.Header.Texts.Single(x => x.Text == "Scale");
        Assert.True(scale.X > p.Header.Texts.Single(x => x.Text == "2012-05-30").X);
    }

    [Fact]
    public void Header_NameShrinksToFitTheRoomLeft()
    {
        var p = Lay(cols: [.. Cal.Where(c => c.Item1 != "cipname"), ("cipname", new string('W', 80))]);
        var name = p.Header.Texts.Single(x => x.Text.StartsWith("WWW"));
        Assert.Equal(0.3 * 37, name.Size, 6);   // down to the minimum, small = 0.3·Hd
    }

    [Fact]
    public void Rows_Cartridge_InGrtsCategories()
    {
        var rows = CadSheet.Rows(DrawingKind.Cartridge, n => Grt.Engine.GrtLoad.Val(Col(Cal)(n) ?? ""), UnitSet.Imperial);
        Assert.Equal(["Lengths", "Case Head", "Powder Chamber", "Junction Cone", "Collar", "Projectile", "Pressures, Energy"],
            rows.Select(r => r.Category).Distinct());
        var l1 = rows.Single(r => r.Name == "L1");
        Assert.Equal(("1.4898", "in"), (l1.Value, l1.Unit));
        var l0 = rows.Single(r => r.Name == "L0");
        Assert.Equal(("", ""), (l0.Value, l0.Unit));   // missing: shown as "L0 ="
        Assert.Equal("∅", rows.Single(r => r.Name == "R1").Symbol);
        var delta = rows.Single(r => r.Name == "δ");
        Assert.Equal(("∠", "36.00", "°"), (delta.Symbol, delta.Value, delta.Unit));
        Assert.Equal(CadInk.Pressure, rows.Single(r => r.Name == "Pmax").Ink);
        Assert.Equal(CadInk.Energy, rows.Single(r => r.Name == "EE").Ink);
        Assert.Equal("emin", rows[12].Name);
    }

    [Fact]
    public void Rows_Chamber_InGrtsCategories_G2Blank()
    {
        var rows = CadSheet.Rows(DrawingKind.Chamber, n => Grt.Engine.GrtLoad.Val(Col(Cal)(n) ?? ""), UnitSet.Metric);
        Assert.Equal(["Lengths", "Breech", "Powder Chamber", "Junction Cone", "Collar", "Begin of Rifling", "Barrel",
            "Rifling", "Headspace"], rows.Select(r => r.Category).Distinct());
        Assert.Equal(("57.10", "mm"), (rows.Single(r => r.Name == "L3").Value, rows.Single(r => r.Name == "L3").Unit));
        Assert.Equal("", rows.Single(r => r.Name == "G2").Value);
        Assert.Equal("▨", rows.Single(r => r.Name == "Q").Symbol);
    }

    [Fact]
    public void Table_IsRightAlignedUnderTheTitleBlock_WithTitleAndCategories()
    {
        var p = Lay();
        var clip = p.Table.Clip!.Value;
        Assert.Equal(new Box(22, 58, 556, 755), clip);   // (b, b+hdrH−1, innerW+1, innerH)
        var box = p.Table.Rects.Single();
        Assert.Equal(clip.X + clip.W, box.X + box.W, 6);
        Assert.Equal(clip.Y, box.Y);
        var texts = p.Table.Texts.Select(t => t.Text).ToList();
        Assert.Equal("Cartridge (max.)", texts[0]);
        Assert.Contains("Pressures, Energy", texts);
        Assert.Equal("Chamber (min.)", Lay(DrawingKind.Chamber).Table.Texts[0].Text);
    }

    [Fact]
    public void Drawing_IsFittedAndItsBoxCentredOnTheSheet()
    {
        var p = Lay();
        Assert.NotEmpty(p.Drawing.Parts);
        Assert.NotEmpty(p.Drawing.Dimensions);
        var b = p.DrawingBounds;
        double centre = p.Area.X + (int)(555 / 2.0 - 1);
        Assert.InRange(b.X + b.W / 2, centre - 1, centre + 1);
        // GRT draws at the first scale whose box no longer fits (the loop tests the box of the step before)
        Assert.False(b.H < 0.9 * p.Area.H && b.W < 0.75 * 555);
        Assert.Equal(CadSheet.ScaleText(p.Ratio), p.ScaleText);
        Assert.True(p.Ratio > 0);
    }

    // GRT's reference picture: 6.5 Creedmoor is drawn at 2.12: 1. GRT
    // fits its returned rect (outline + margin + dimension lanes), not the label boxes.
    static readonly (string, string)[] Creedmoor =
    [
        ("cipname", "6.5 Creedmoor"), ("standard", "CIP"), ("L1", "37.84"), ("L2", "41.52"), ("L3", "48.77"),
        ("L6", "71.76"), ("R", "1.37"), ("R1", "12.01"), ("E", "3.84"), ("E1", "10.39"), ("Emin", "1.40"),
        ("f", "0.38"), ("P1", "11.95"), ("P2", "11.74"), ("S", "48.01"), ("r1min", "0.76"), ("r2", "3.18"),
        ("H1", "7.49"), ("H2", "7.49"), ("G1", "6.72"), ("M", "25.00"), ("delta", "36"), ("beta", "35"),
        ("alpha", "60"),
    ];

    // The picture's drawing area is 647 px high (1/2.5 of the screen size); 731 gives the same area here. The
    // scale starts at 647/(71.76·1.5) and GRT stops on the first step that is too big, then steps back: start + 2.
    [Fact]
    public void Drawing_FitsGrtsReturnedRect_AsInGrtsPicture() =>
        Assert.Equal("2.12 : 1", Lay(w: 520, h: 731, cols: Creedmoor).ScaleText);

    [Fact]
    public void Drawing_LabelsAreThePlainNames_NoneHighlighted()   // GRT's sheet: "H2", "α", L6 in the dimension colour
    {
        foreach (var kind in new[] { DrawingKind.Cartridge, DrawingKind.Chamber })
            Assert.All(Lay(kind).Drawing.Dimensions, d => Assert.Equal((d.Name.Trim(), false), (d.Label, d.Highlight)));
        Assert.Contains(Lay().Drawing.Dimensions, d => d.Name == "R1");   // a diameter, "ØR1" in the panel
    }

    [Fact]
    public void Drawing_Chamber_HasItsGeometry()
    {
        var p = Lay(DrawingKind.Chamber);
        Assert.NotNull(p.Drawing.Geometry);
        Assert.False(p.NoChamber);
        var b = p.DrawingBounds;
        Assert.InRange(b.X + b.W / 2, p.Area.X + 276 - 1, p.Area.X + 276 + 1);
    }

    [Fact]
    public void NoChamberValues_SheetWithoutDrawing()
    {
        var p = Lay(DrawingKind.Chamber, cols: [("cipname", "X"), ("L6", "70"), ("L3", "50")]);
        Assert.True(p.NoChamber);
        Assert.Null(p.Drawing.Geometry);
        Assert.NotEmpty(p.Frame.Texts);
    }

    [Fact]
    public void NoCaliber_FrameOnly()
    {
        var p = Lay(cols: []);
        Assert.True(p.NoCaliber);
        Assert.Empty(p.Header.Texts);
        Assert.NotEmpty(p.Frame.Texts);
    }

    // cartridge+chamber (GRT's Cartridge Designer): side by side, both tables

    [Fact]
    public void Both_CartridgeFlushLeft_ChamberRightNextToIt()
    {
        var p = Lay(DrawingKind.CartridgeChamber);
        Assert.NotEmpty(p.Drawing.Parts);
        Assert.NotNull(p.Chamber.Geometry);
        var c = p.DrawingBounds;
        var k = p.ChamberBounds;
        Assert.InRange(c.X, p.Area.X - 1, p.Area.X + 1);   // the cartridge bbox at the area's left edge
        Assert.InRange(k.X, c.X + c.W - 1, c.X + c.W + 1);   // the chamber bbox starts where it ends (padding 0)
        Assert.False(c.W + k.W < 0.75 * 555 && Math.Max(c.H, k.H) < 0.9 * p.Area.H);   // first step over the limit
        double half = (int)((785 - 2 * 15 - 37) / 2.0);   // v238, no band added
        Assert.InRange(c.Y, p.Area.Y + Math.Max(0, half - c.H / 2) - 1, p.Area.Y + Math.Max(0, half - c.H / 2) + 1);
        Assert.InRange(k.Y, p.Area.Y + Math.Max(0, half - k.H / 2) - 1, p.Area.Y + Math.Max(0, half - k.H / 2) + 1);
    }

    [Fact]
    public void Both_ShareOneScale_SmallerThanEitherAlone()
    {
        var both = Lay(DrawingKind.CartridgeChamber);
        Assert.True(both.Ratio > 0);
        Assert.True(both.Ratio <= Lay().Ratio && both.Ratio <= Lay(DrawingKind.Chamber).Ratio);
        Assert.Equal(both.Drawing.Scale, both.Chamber.Scale);
    }

    [Fact]
    public void Both_ChamberTableRightAligned_CartridgeTableLeftOfIt()
    {
        var p = Lay(DrawingKind.CartridgeChamber, w: 1200, h: 800);
        var clip = p.ChamberTable.Clip!.Value;
        var k = p.ChamberTable.Rects.Single();
        Assert.Equal(clip.X + clip.W, k.X + k.W, 6);
        Assert.Equal("Chamber (min.)", p.ChamberTable.Texts[0].Text);
        var c = p.Table.Rects.Single();
        Assert.Equal("Cartridge (max.)", p.Table.Texts[0].Text);
        Assert.Equal(k.X + 1, c.X + c.W, 6);   // one shared border line
        Assert.Equal(clip.W - k.W + 1, p.Table.Clip!.Value.W, 6);
    }

    [Fact]
    public void Both_WithoutChamberValues_CartridgeOnly()
    {
        var p = Lay(DrawingKind.CartridgeChamber, cols: [.. Cal.Where(c => !c.Item1.StartsWith("c_"))]);
        Assert.NotEmpty(p.Drawing.Parts);
        Assert.Null(p.Chamber.Geometry);
        Assert.False(p.NoChamber);   // no centred message over the cartridge
        Assert.InRange(p.DrawingBounds.X, p.Area.X - 1, p.Area.X + 1);
    }

    [Fact]
    public void Single_ModesHaveNoSecondDrawingOrTable()
    {
        var p = Lay();
        Assert.Null(p.Chamber.Geometry);
        Assert.Same(CadLayer.None, p.ChamberTable);
    }

    // stacked (GRT's mode "": the image export on a portrait or square page). 600 × 800:
    // innerW 555, v228 = int(555/2 − 1) = 276, v238 = int((755 − 37)/2) = 359

    const double V228 = 276, V238 = 359, InnerW = 555;

    [Theory]
    [InlineData(297, 210, DrawingKind.CartridgeChamber)]   // landscape: side by side
    [InlineData(210, 297, DrawingKind.CartridgeChamberStacked)]   // portrait
    [InlineData(200, 200, DrawingKind.CartridgeChamberStacked)]   // square: GRT only tests height < width
    public void ExportKind_AsGrtsSaveAs(double w, double h, DrawingKind kind) => Assert.Equal(kind, CadSheet.ExportKind(w, h));

    [Fact]
    public void Margin_ExportUsesFiveMm()
    {
        var p = Lay(DrawingKind.CartridgeChamberStacked);
        var e = CadSheet.Layout(Col(Cal), DrawingKind.CartridgeChamberStacked, 600, 800, marginMm: CadSheet.ExportMarginMm);
        Assert.Equal(new Box(7, 7, 585, 785), p.Sheet);
        Assert.Equal(new Box(18, 18, 563, 763), e.Sheet);   // int(5 · 3.7795) = 18, W = int(600 − 18 − 18.9)
    }

    static CadSheetPicture Export(DrawingKind kind, double wMm, double hMm, double paddingMm = DrawingExport.PaddingMm) =>
        CadSheet.Layout(Col(Cal), kind, DrawingExport.Px(wMm), DrawingExport.Px(hMm), marginMm: CadSheet.ExportMarginMm,
            dpi: DrawingExport.Dpi, a12: 1, paddingMm: paddingMm);

    [Fact]
    public void Export_At300Dpi_SizesTheSheetInItsMm()
    {
        var p = Export(DrawingKind.CartridgeChamberStacked, 210, 297);   // 2480 × 3507 px
        Assert.Equal(300 / 96d, p.A12, 9);              // our drawing units are 96-dpi px
        Assert.Equal(59, p.Sheet.X);                     // int(5 · 300/25.4)
        Assert.Equal(47, p.Band);                        // int(4 · 11.811 · 1)
        Assert.Equal(118, p.Header.Clip!.Value.H);       // int(10 · 11.811)
        Assert.NotEmpty(p.Drawing.Parts);
        Assert.NotNull(p.Chamber.Geometry);
    }

    static CadSheetPicture Export(DrawingKind kind, bool dimensioning) =>
        CadSheet.Layout(Col(Cal), kind, DrawingExport.Px(Portrait(kind) ? 210 : 297), DrawingExport.Px(Portrait(kind) ? 297 : 210),
            marginMm: CadSheet.ExportMarginMm, dpi: DrawingExport.Dpi, a12: 1, paddingMm: DrawingExport.PaddingMm,
            dimensioning: dimensioning);

    static bool Portrait(DrawingKind kind) => kind == DrawingKind.CartridgeChamberStacked;   // as ExportKind lays them

    // GRT's drawing routines skip the lanes and the S room with Dimensioning off, so the fit measures the bare outline:
    // a larger scale, no dimension lines
    [Theory]
    [InlineData(DrawingKind.Cartridge)]
    [InlineData(DrawingKind.Chamber)]
    [InlineData(DrawingKind.CartridgeChamber)]
    [InlineData(DrawingKind.CartridgeChamberStacked)]
    public void Export_DimensioningOff_FitsTheBareOutline_LargerScale(DrawingKind kind)
    {
        var on = Export(kind, true);
        var off = Export(kind, false);
        Assert.True(off.Ratio > on.Ratio, $"{off.Ratio} > {on.Ratio}");
        Assert.Equal(off.ScaleText, CadSheet.ScaleText(off.Ratio));
        Assert.Empty(off.Drawing.Dimensions);
        Assert.Empty(off.Chamber.Dimensions);
        if (kind != DrawingKind.Chamber) Assert.NotEmpty(on.Drawing.Dimensions);
    }

    [Fact]
    public void Export_DimensioningOff_CartridgeBoxIsTheOutlinePlusPad_Centred()
    {
        var p = Export(DrawingKind.Cartridge, false);
        var d = p.Drawing;
        double rMax = CartridgeDrawing.Round(d.Scale * new[] { "R1", "P1", "E1", "R3" }.Max(n => Num(n)) / 2);
        static double Num(string n) => Cal.Where(c => c.Item1 == n).Select(c => Grt.Engine.GrtLoad.Val(c.Item2)).DefaultIfEmpty(0).First();
        double a = p.A12, pad = 4;
        Assert.Equal((2 * rMax + 1) * a + 2 * pad, p.DrawingBounds.W, 6);
        // the tip right under the pad: no room for S above it
        Assert.Equal(p.DrawingBounds.Y + pad, p.DrawingOrigin.Y + a * d.CentreLine!.Value.A.Y, 6);
        // centred on its own outline in the area
        double mid = p.Area.X + p.Area.W / 2, centre = p.DrawingOrigin.X + a * d.CentreX;
        Assert.InRange(centre, mid - 2 * a, mid + 2 * a);
    }

    [Fact]
    public void Export_DimensioningOff_ChamberBoxIsTheStockPlusPad()
    {
        var p = Export(DrawingKind.Chamber, false);
        var g = p.Drawing.Geometry!;
        Assert.Equal((g.Stock.W - 2) * p.A12 + 8, p.DrawingBounds.W, 6);   // fc + 2·pad
        Assert.Equal(p.DrawingOrigin.Y + p.A12 * g.Stock.Y, p.DrawingBounds.Y + 4, 6);   // no room above for S/i
    }

    [Fact]
    public void Export_ScaleRatioIsInRealMm()
    {
        // the same page at 96 and at 300 dpi (both a12 1) gets about the same scale ratio: the fit steps 1 px/mm
        var e = Export(DrawingKind.Cartridge, 297, 210);
        var s = CadSheet.Layout(Col(Cal), DrawingKind.Cartridge, DrawingExport.Px(297, 96), DrawingExport.Px(210, 96),
            marginMm: CadSheet.ExportMarginMm, dpi: 96, a12: 1);
        Assert.InRange(e.Ratio, s.Ratio - 0.3, s.Ratio + 0.3);
        Assert.InRange(e.Ratio, 1, 10);
    }

    [Fact]
    public void Export_PaddingSeparatesCartridgeAndChamber()
    {
        var with = Export(DrawingKind.CartridgeChamber, 297, 210);
        var without = Export(DrawingKind.CartridgeChamber, 297, 210, paddingMm: 0);
        Assert.Equal(118, with.ChamberBounds.X - without.ChamberBounds.X, 6);   // int(10 · 300/25.4)
        Assert.Equal(without.DrawingBounds, with.DrawingBounds);
    }

    [Fact]
    public void Stacked_CartridgeInTheUpperHalf_ChamberInTheLowerHalf()
    {
        var p = Lay(DrawingKind.CartridgeChamberStacked);
        Assert.NotEmpty(p.Drawing.Parts);
        Assert.NotNull(p.Chamber.Geometry);
        var c = p.DrawingBounds;
        var k = p.ChamberBounds;
        double yc = (int)Math.Max(0, V238 / 2 - c.H / 2), yk = (int)Math.Max(0, V238 + V238 / 2 - k.H / 2);
        Assert.InRange(c.Y, p.Area.Y + yc - 1, p.Area.Y + yc + 1);   // no band added
        Assert.InRange(k.Y, p.Area.Y + yk - 1, p.Area.Y + yk + 1);
        Assert.True(k.Y > c.Y);
    }

    [Fact]
    public void Stacked_OneAxis_GrtsDoubleHalfX()
    {
        var p = Lay(DrawingKind.CartridgeChamberStacked);
        double x = p.Drawing.CentreX * p.A12;
        Assert.Equal(x, p.Chamber.CentreX * p.A12, 6);   // both painted at the same int(x)
        Assert.Equal(Math.Truncate(x), x, 6);
        // the boxes were measured with the axis at v228, so the measured left edge is painted.X − x + v228
        var c = p.DrawingBounds;
        var k = p.ChamberBounds;
        double minX = Math.Min(c.X, k.X) - p.Area.X - x + V228, maxW = Math.Max(c.W, k.W);
        Assert.Equal(Math.Truncate(V228 / 2 - (maxW / 2 - (V228 - minX)) / 2), x, 6);
        // GRT's quirk: this does not centre the wider box on innerW/2 as one drawing does
        double centred = Math.Truncate(V228 - maxW / 2 + (V228 - minX));
        Assert.True(Math.Abs(centred - x) > 5);
    }

    [Fact]
    public void Stacked_FitStartsAtHalfWidth_LimitsAreHalfHeightAndWiderBox()
    {
        var p = Lay(DrawingKind.CartridgeChamberStacked);
        var (c, k) = (p.DrawingBounds, p.ChamberBounds);
        Assert.Equal(p.Drawing.Scale, p.Chamber.Scale);
        // GRT draws at the first scale over a limit: the taller box against 0.9·v238, the wider (not the sum)
        // against 0.75·innerW
        Assert.False(Math.Max(c.H, k.H) < 0.9 * V238 && Math.Max(c.W, k.W) < 0.75 * InnerW);
        // the scale is the start v228/(m·1.5) plus whole px/mm, m = max(L6, L3, the chamber's length)
        var d = Cal.ToDictionary(x => x.Item1, x => x.Item2);
        Func<string, double> v = n => d.TryGetValue(n, out var t) ? Grt.Engine.GrtLoad.Val(t) : 0;
        double m = Math.Max(Math.Max(v("L6"), v("L3")), ChamberDrawing.MaxLengthChamber(v));
        double s = p.Drawing.Scale * p.A12, steps = s - V228 / (m * 1.5);
        Assert.True(steps >= 0);
        Assert.Equal(Math.Round(steps), steps, 6);
        Assert.Equal(Math.Round(s / CadSheet.PxMm, 2), p.Ratio);
    }

    [Fact]
    public void Stacked_ChamberHitRect_IsAFurtherV238PlusOneDown()   // GRT's quirk
    {
        var p = Lay(DrawingKind.CartridgeChamberStacked);
        Assert.Equal(p.ChamberBounds with { Y = p.ChamberBounds.Y + V238 + 1 }, p.ChamberHit);
        Assert.Equal(default, Lay(DrawingKind.CartridgeChamber).ChamberHit);
    }

    [Fact]
    public void Stacked_HasBothTables_AsCartridgePlusChamber()
    {
        var p = Lay(DrawingKind.CartridgeChamberStacked);
        var q = Lay(DrawingKind.CartridgeChamber);
        Assert.Equal(q.ChamberTable.Rects, p.ChamberTable.Rects);
        Assert.Equal(q.Table.Rects, p.Table.Rects);
        Assert.Equal("Chamber (min.)", p.ChamberTable.Texts[0].Text);
    }

    [Fact]
    public void Stacked_WithoutChamberValues_CartridgeOnly()
    {
        var p = Lay(DrawingKind.CartridgeChamberStacked, cols: [.. Cal.Where(c => !c.Item1.StartsWith("c_"))]);
        Assert.NotEmpty(p.Drawing.Parts);
        Assert.Null(p.Chamber.Geometry);
        Assert.False(p.NoChamber);
        Assert.Equal(default, p.ChamberHit);
    }

    [Fact]
    public void TinyCanvas_IsEmpty() => Assert.Same(CadSheetPicture.Empty, Lay(w: 30, h: 30));
}
