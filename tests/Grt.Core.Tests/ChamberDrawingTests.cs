// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's chamber drawing. The 8 x 57 IS chamber numbers are worked out by
/// hand at 4 px/mm, centre x 100, y0 10.</summary>
public sealed class ChamberDrawingTests
{
    internal static readonly (string, string)[] Mauser =
    [
        ("cipname", "8 x 57 IS"), ("standard", "CIP"), ("G1", "8.22"), ("R1", "11.95"), ("P1", "11.94"), ("L3", "57"),
        ("L6", "82"), ("S", "62.01"),
        ("c_F", "7.89"), ("c_Z", "8.2"), ("c_G", "3"), ("c_G1", "8.22"), ("c_s_", "1"), ("c_h_", "0.5"),
        ("c_H2", "9.12"), ("c_H1", "9.12"), ("c_L3", "57.1"), ("c_L2", "49"), ("c_P2", "11"), ("c_alpha", "40"),
        ("c_L1", "46.3"), ("c_P1", "12"), ("c_R1", "12"),
    ];

    static Func<string, double> V(params (string Name, string Value)[] cols)
    {
        var d = cols.ToDictionary(c => c.Name, c => c.Value, StringComparer.OrdinalIgnoreCase);
        return n => d.TryGetValue(n, out var v) ? Grt.Engine.GrtLoad.Val(v) : 0;
    }

    static (string, string)[] With(params (string, string)[] changes) =>
        Mauser.Where(c => !changes.Any(x => x.Item1 == c.Item1)).Concat(changes).ToArray();

    static ChamberGeometry Build((string, string)[] cols) => ChamberDrawing.Build(V(cols), 4, 100, 10, 4)!;

    static void Near(double expected, double actual, double tol = 1e-6) =>
        Assert.True(Math.Abs(expected - actual) <= tol, $"expected {expected} ± {tol}, got {actual}");

    [Fact]
    public void MaxLengthAndDiameter_AsTheCaliberMethods()
    {
        // max(L0..L3) + max(G, h, s) + max(G1 cartridge, Z, F); R only when E <= 0
        Near(57.1 + 3 + 8.22, ChamberDrawing.MaxLengthChamber(V(Mauser)));
        Near(57.1 + 3 + 8.22 + 1.5, ChamberDrawing.MaxLengthChamber(V(With(("c_R", "1.5")))));
        Near(57.1 + 3 + 8.22, ChamberDrawing.MaxLengthChamber(V(With(("c_R", "1.5"), ("c_E", "2")))));
        Near(12, ChamberDrawing.MaxDiameterChamber(V(Mauser)));   // max(H1, H2, G1, P2, R1)
    }

    [Fact]
    public void Mauser_StockBlock()
    {
        var g = Build(Mauser);
        // cc = floor(4 × 68.32) = 273; fc = rR1 24 × 2.6 = 62.4; rect (x − fc/2, y, fc + 2, cc)
        Assert.Equal(new Box(100 - 31.2, 10, 64.4, 273), g.Stock);
        Assert.Equal(25, g.Half);   // round(4 × 12 / 2) + 1
        Near(281.88, g.Bottom);
        Assert.NotEmpty(g.Hatch);
    }

    [Theory]
    // name, tube, top, length, rTop, rBottom
    [InlineData("F", true, 10, 32.88, 16, 16)]
    [InlineData("leade", false, 41.88, 8, 16, 16)]
    [InlineData("freebore", false, 49.88, 2, 16, 16)]
    [InlineData("throat", false, 51.88, 2, 16, 18)]
    [InlineData("neck", false, 53.88, 32, 18, 18)]
    [InlineData("shoulder", false, 85.88, 11, 18, 22)]
    [InlineData("body", false, 96.88, 185, 22, 23)]   // rP1 24 − 1: rR1 ≤ rP1
    public void Mauser_Pieces_InGrtsOrder(string name, bool tube, double top, double length, double rTop, double rBottom)
    {
        var p = Assert.Single(Build(Mauser).Pieces, x => x.Name == name);
        Assert.Equal(tube, p.Tube);
        Near(top, p.Top);
        Near(length, p.Length);
        Assert.Equal(rTop, p.RTop);
        Assert.Equal(rBottom, p.RBottom);
    }

    [Fact]
    public void Mauser_PieceOrder_CapsAndGrooveMarks()
    {
        var g = Build(Mauser);
        Assert.Equal(["F", "leade", "freebore", "throat", "neck", "shoulder", "body"], g.Pieces.Select(p => p.Name));
        var neck = g.Pieces.Single(p => p.Name == "neck");
        Assert.True(neck.CapTop);
        Assert.False(neck.CapBottom);
        Assert.All(g.Pieces.Where(p => p.Name != "neck"), p => Assert.True(p.CapTop && p.CapBottom));
        // Z marks at x ∓ (rZ 16 + 1) over the bore
        Assert.Equal([new Segment(new(83, 10), new(83, 42.88)), new Segment(new(117, 10), new(117, 42.88))], g.GrooveMarks);
        Assert.Equal(new Segment(new(100, 10), new(100, 281.88)), g.CentreLine);
    }

    // isShotShell is Val(ciptype) = 7 (InnerBallistikCaliber.isShotShell); a shotshell has no Z marks
    [Theory]
    [InlineData("7", 0)]
    [InlineData("7 shotshell", 0)]
    [InlineData("1", 2)]
    [InlineData("", 2)]
    public void GrooveMarks_LeftOutForAShotShell(string ciptype, int marks) =>
        Assert.Equal(marks, Build(With(("ciptype", ciptype))).GrooveMarks.Count);

    [Fact]
    public void Mauser_Dimensions_NamesStylesAndPoints()
    {
        var d = Build(Mauser).Dimensions;
        Assert.Equal(["F", "G", "G1", "s ", "Z", "h ", "H2", "L3", "H1", "L2", "P2", "α", "L1", "P1", "R1"],
            d.Select(x => x.Name));
        void Is(string name, int style, int offset, double x1, double y1, double x2, double y2, string column)
        {
            var x = d.Single(e => e.Name == name);
            Assert.Equal((style, offset, column), (x.Style, x.Offset, x.Column));
            Near(x1, x.A.X); Near(y1, x.A.Y); Near(x2, x.B.X); Near(y2, x.B.Y);
        }
        Is("F", 8, 2, 117, 41.88, 117, 41.88, "c_F");
        Is("G", 13, 1, 117, 41.88, 119, 53.88, "c_G");
        Is("G1", 14, 2, 83, 49.88, 83, 49.88, "c_G1");   // Ls 4 < 30 → 0xe
        Is("s ", 13, 1, 117, 49.88, 119, 53.88, "c_s_");
        Is("Z", 8, 2, 118, 10 + 32.88 / 3, 118, 10 + 32.88 / 3, "c_Z");
        Is("h ", 13, 1, 117, 51.88, 119, 53.88, "c_h_");
        Is("H2", 4, 2, 81, 53.88, 81, 53.88, "c_H2");
        Is("L3", 1, 1, 119, 53.88, 126, 281.88, "c_L3");   // filled by the sort: x + half + 1, bottom
        Is("H1", 4, 2, 81, 85.88, 81, 85.88, "c_H1");
        Is("L2", 1, 1, 119, 85.88, 126, 281.88, "c_L2");
        Is("P2", 4, 2, 77, 96.88, 77, 96.88, "c_P2");
        Is("α", 9, 1, 78, 96.88, 122, 96.88, "c_alpha");
        Is("L1", 1, 1, 123, 96.88, 126, 281.88, "c_L1");
        Is("P1", 14, 2, 76, 281.88, 76, 281.88, "c_P1");
        Is("R1", 3, 1, 75, 281.88, 125, 281.88, "c_R1");
        Assert.Equal(["F", "G1", "Z", "H2", "P1", "R1"], d.Where(x => x.Highlight).Select(x => x.Name));
        Assert.Equal(DimKind.Diameter, d.Single(x => x.Name == "H1").Kind);
        Assert.Equal(DimKind.Angle, d.Single(x => x.Name == "α").Kind);
        Assert.Equal(DimKind.Length, d.Single(x => x.Name == "L1").Kind);
    }

    [Fact]
    public void Mauser_Lanes_RightStartsAt2WithFOrZ()
    {
        var lines = ChamberDrawing.Lines(Build(Mauser), 4);
        int Lane(string n) => lines.Single(l => l.Name == n).Lane;
        // style 13 by value (h, s, G), then style 1 by value (L1, L2, L3), cumulative from 2
        Assert.Equal([3, 4, 5, 6, 7, 8], new[] { "h ", "s ", "G", "L1", "L2", "L3" }.Select(Lane));
        Assert.Equal(1, Lane("R1"));
        Assert.Equal(2, Lane("H2"));
        Assert.Equal(1, Lane("α"));   // angles are not lane-sorted: their offset
        var s = lines.Single(l => l.Name == "s ");
        Assert.Equal("s", s.Label);   // trimmed caption
        Assert.Equal("c_s_", s.Column);
        Assert.Equal("ØH2", lines.Single(l => l.Name == "H2").Label);
    }

    static bool On(Segment s, Pt a, Pt b, double tol = 1e-6) =>
        Math.Abs(s.A.X - a.X) <= tol && Math.Abs(s.A.Y - a.Y) <= tol && Math.Abs(s.B.X - b.X) <= tol && Math.Abs(s.B.Y - b.Y) <= tol;

    static double Dist(Pt a, Pt b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    [Fact]
    public void Alpha_Style9_ArcAboutTheConeApex()
    {
        // At unit 4: off 14, inset 3.6, extra 6; chord 78..122 at 96.88, a 40 → R 64.3236, apex (100, 36.4356)
        var a = ChamberDrawing.Lines(Build(Mauser), 4).Single(l => l.Name == "α");
        Assert.Equal("α°", a.Label);
        Assert.Equal("c_alpha", a.Column);
        Assert.Contains(a.Lines, s => On(s, new(78, 96.88), new(73, 110)));   // radial extension lines
        Assert.Contains(a.Lines, s => On(s, new(122, 96.88), new(127, 110)));
        Assert.Equal(2, a.CentreLines.Count);   // the X at the apex, in the centre-line colour
        Assert.Contains(a.CentreLines, s => On(s, new(94, 36.4356 - 6), new(106, 36.4356 + 6), 1e-3));
        // the arc through (74, 107) and (126, 107), centred above on its own apex
        var arc = a.Lines.Skip(2).ToList();
        Assert.True(arc.Count >= 10);
        double r = 52 / (2 * Math.Sin(20 * Math.PI / 180));
        var c = new Pt(100, 107 - r * Math.Cos(20 * Math.PI / 180));
        Assert.All(arc, s => Near(r, Dist(c, s.A), 1e-6));
        Assert.Equal(2, a.Heads.Count);
        Assert.Equal(new Pt(74, 107), a.Heads[0][0]);
        Assert.Equal(new Pt(126, 107), a.Heads[1][0]);
        Assert.Equal(new Pt(100, 111), a.LabelAt);
        Assert.Equal(LabelAlign.Centre, a.Align);
        Assert.Equal(-0.5, a.LabelDy);
        Assert.Equal((new Pt(74, 107), new Pt(126, 111)), (a.AreaA, a.AreaB));
    }

    [Fact]
    public void AngleHead_IsGrtsLongNarrowTriangle()
    {
        // Arrow: legs headW (8) from the tip, base headLen (5) across
        var h = ChamberDrawing.Lines(Build(Mauser), 4).Single(l => l.Name == "α").Heads[0];
        Near(8, Dist(h[0], h[1]), 1e-9);
        Near(8, Dist(h[0], h[2]), 1e-9);
        Near(5, Dist(h[1], h[2]), 1e-9);
    }

    [Fact]
    public void Alpha1_AtTheThroat_OffsetTwoUnderTwentyDegrees()
    {
        var lines = ChamberDrawing.Lines(Build(With(("c_alpha", "15"), ("c_alpha1", "3"))), 4);
        var a1 = lines.Single(l => l.Name == "α1");
        Assert.Equal((9, 2), (a1.Style, a1.Lane));
        Assert.Contains(a1.Lines, s => s.A == new Pt(82, 53.88));   // x − rH2 after the throat
        Assert.Equal(2, lines.Single(l => l.Name == "α").Lane);
    }

    [Fact]
    public void LeadeAngle_Style11_Narrow_ArrowsOutsideLabelLeft()
    {
        // vertex (83, 49.88); offset int(39.88 / 14 + 2) = 4 → r 56, then 52.4 for the arc
        var i = ChamberDrawing.Lines(Build(With(("c_i_", "20"))), 4).Single(l => l.Name == "i ");
        Assert.Equal((11, 4, "i°"), (i.Style, i.Lane, i.Label));
        Assert.Contains(i.Lines, s => On(s, new(83, 49.88), new(83, -6)));   // leg straight up
        double t = -70 * Math.PI / 180;
        Assert.Contains(i.Lines, s => On(s, new(83, 49.88), new(83 + 56 * Math.Cos(t), 49.88 + 56 * Math.Sin(t))));
        Assert.Contains(i.Lines, s => On(s, new(71, -3), new(83, -3)));   // leader round(x − headW − inset)
        var p = new Pt(83 + 52.4 * Math.Cos(t), 49.88 + 52.4 * Math.Sin(t));
        Assert.Equal(new Pt(83, 49.88 - 52.4), i.Heads[0][0]);
        Near(p.X, i.Heads[1][0].X); Near(p.Y, i.Heads[1][0].Y);
        Assert.Equal((new Pt(71, -3), LabelAlign.Right, 0.0), (i.LabelAt, i.Align, i.LabelDy));
        Assert.Equal(CartridgeDrawing.Round(p.X + 8), i.AreaA.X);
        Near(p.Y, i.AreaA.Y);
    }

    [Fact]
    public void LeadeAngle_Style11_Wide_ArrowsInsideLabelBelow()
    {
        var i = ChamberDrawing.Lines(Build(With(("c_i_", "45"))), 4).Single(l => l.Name == "i ");
        Assert.DoesNotContain(i.Lines, s => s.A == new Pt(71, -3));   // no leader
        Assert.Equal((new Pt(83, -3), LabelAlign.Right, 1.0), (i.LabelAt, i.Align, i.LabelDy));
        double t = -45 * Math.PI / 180;
        var p = new Pt(CartridgeDrawing.Round(83 + 52.4 * Math.Cos(t)), CartridgeDrawing.Round(49.88 + 52.4 * Math.Sin(t)));
        Assert.Equal((new Pt(83, -3), p), (i.AreaA, i.AreaB));
    }

    [Fact]
    public void LabelBox_FollowsTheAnchor_AndTheAreaHoldsIt()
    {
        var lines = ChamberDrawing.Lines(Build(With(("c_i_", "20"))), 4);
        TextMeasure m = (_, _) => (10, 8);
        var a = lines.Single(l => l.Name == "α");
        Assert.Equal(new Box(100 - 5 - 2, 111 - 4 - 4 - 2, 15, 12), a.LabelBox(m));   // centred, half a line up
        Assert.Equal(new Box(72, 99, 56, 16), a.Area(m));   // (74, 107)–(126, 111) ∪ label, 2 px pad
        var i = lines.Single(l => l.Name == "i ");
        Assert.Equal(new Box(71 - 10 - 5 - 2, -3 - 4 - 2, 15, 12), i.LabelBox(m));   // right of the text a8/2 short of x
        var l3 = lines.Single(l => l.Name == "L3");   // lengths: the label strip along the whole dimension
        var box = l3.LabelBox(m);
        var area = l3.Area(m);
        Assert.Equal((box.X - 2, box.W + 4), (area.X, area.W));
        Assert.True(area.H > 200);
    }

    [Fact]
    public void NoFreeboreDiameter_IsJustUnderTheNeck()
    {
        var g = Build(With(("c_G1", "0"), ("c_H2", "10")));
        // rH2 = int(round(40.5) / 2) = 20 → rG1 18
        Assert.Equal(18, g.Pieces.Single(p => p.Name == "freebore").RTop);
        Assert.DoesNotContain(g.Dimensions, d => d.Name == "G1");
    }

    [Fact]
    public void ZeroLengths_DropTheirPiecesAndDimensions()
    {
        var g = Build(With(("c_L2", "0"), ("c_L1", "0"), ("c_P2", "0")));   // straight case: no neck, no shoulder
        Assert.DoesNotContain(g.Pieces, p => p.Name is "neck" or "shoulder");
        var body = g.Pieces.Single(p => p.Name == "body");
        Near(54.88, body.Top);   // bc + 1
        Near(228, body.Length);   // L3 − LE
        Assert.Equal(18, body.RTop);   // rH2 → rP1
        Assert.DoesNotContain(g.Dimensions, d => d.Name is "L2" or "L1" or "P2");
    }

    [Fact]
    public void Rim_WithoutRecess_ExtendsTheBottom()
    {
        var g = Build(With(("c_R", "1.5")));
        var rim = g.Pieces.Single(p => p.Name == "R");
        Assert.True(rim.Tube);
        Near(281.88, rim.Top);
        Near(6, rim.Length);
        Near(287.88, g.Bottom);
        var r = g.Dimensions.Single(d => d.Name == "R");
        Assert.Equal((0, 75.0, 287.88, 75.0, 281.88), (r.Style, r.A.X, r.A.Y, r.B.X, r.B.Y));
    }

    [Fact]
    public void NoChamberValues_IsNull()
    {
        Assert.Null(ChamberDrawing.Build(V(("cipname", "x")), 4, 100, 10, 4));
        // the cartridge's G1 alone gives a length but no chamber diameter: nothing to draw (our guard)
        Assert.Null(ChamberDrawing.Build(V(("cipname", "x"), ("G1", "8.22"), ("L3", "57")), 4, 100, 10, 4));
    }

    [Theory]
    [InlineData(300, 400)]
    [InlineData(900, 300)]
    [InlineData(200, 800)]
    public void Layout_FitsThePanel(double w, double h)
    {
        var p = ChamberDrawing.Layout(Cal(Mauser), w, h, new DrawingOptions(true, false, false), CartridgeDrawing.EstimateText);
        Assert.NotNull(p.Geometry);
        var s = p.Geometry!.Stock;
        Assert.InRange(s.X, 0, w);
        Assert.InRange(s.X + s.W, 0, w);
        Assert.InRange(s.Y, 0, h);
        Assert.InRange(s.Y + s.H, 0, h);
        foreach (var d in p.Dimensions)
        {
            Assert.InRange(d.LabelAt.X, 0, w);
            Assert.InRange(d.LabelAt.Y, 0, h);
        }
        Assert.Equal("8 x 57 IS", p.Name);
    }

    [Fact]
    public void Layout_NoCaliber_AndNoChamber()
    {
        var o = new DrawingOptions(true, false, false);
        Assert.True(ChamberDrawing.Layout(Cal(("cipname", "")), 300, 400, o).NoCaliber);
        var p = ChamberDrawing.Layout(Cal(("cipname", "x"), ("L3", "50")), 300, 400, o);
        Assert.False(p.NoCaliber);
        Assert.Null(p.Geometry);
        Assert.Empty(ChamberDrawing.Layout(Cal(Mauser), 300, 400, o with { Dimensioning = false }).Dimensions);
    }

    static Func<string, string?> Cal(params (string Name, string Value)[] cols) => CartridgeDrawingTests.Cal(cols);
}
