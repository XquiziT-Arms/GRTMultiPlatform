// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's cartridge drawing. The 8 x 57 IS numbers are the worked
/// example (300×400, no title) moved by the 4 px margin into canvas coordinates.</summary>
public sealed class CartridgeDrawingTests
{
    readonly ITestOutputHelper _out;
    public CartridgeDrawingTests(ITestOutputHelper output) => _out = output;

    internal static Func<string, string?> Cal(params (string Name, string Value)[] cols)
    {
        var d = cols.ToDictionary(c => c.Name, c => c.Value, StringComparer.OrdinalIgnoreCase);
        return n => d.TryGetValue(n, out var v) ? v : null;
    }

    internal static readonly (string, string)[] Mauser =
    [
        ("cipname", "8 x 57 IS"), ("altname", "8 x 57 JS"), ("standard", "CIP"),
        ("L1", "46.2"), ("L2", "48.9"), ("L3", "57"), ("L6", "82"), ("R", "1.3"), ("R1", "11.95"), ("R3", "0"),
        ("E", "3.19"), ("E1", "10.5"), ("Emin", "0.9"), ("delta", "36"), ("beta", "45"), ("P1", "11.94"),
        ("P2", "10.95"), ("H1", "9.08"), ("H2", "9.08"), ("G1", "8.22"), ("f", "0.3"), ("M", "25"), ("S", "62.01"),
        ("Pmax", "3900"), ("PK", "4485"), ("PE", "4875"), ("EE", "4300"), ("V", "63.3"), ("c_Q", "51.78"),
        ("c_b_", "4.4"), ("c_N", "4"), ("c_u_", "240"), ("c_Fe", "0.1"),
    ];

    internal static (string, string)[] With(params (string, string)[] changes) =>
        Mauser.Where(c => !changes.Any(x => x.Item1 == c.Item1)).Concat(changes).ToArray();

    static readonly DrawingOptions NoTitle = new(Dimensioning: true, ValuesTable: true, ZoomIcon: true, Title: false);
    static readonly DrawingOptions All = new(true, true, true);

    internal static CartridgePicture Mauser300x400(DrawingOptions? o = null) =>
        CartridgeDrawing.Layout(Cal(Mauser), 300, 400, o ?? NoTitle);

    [Fact]
    public void GlowWith3D_StartsTheCartridge10PxLowerIn20PxLess()
    {
        var plain = Mauser300x400(All);
        var glow = Mauser300x400(All with { Effect3D = true, Glow = true });
        var tip = plain.Parts[0].Top;
        Assert.Equal(tip + 10, glow.Parts[0].Top, 6);
        Assert.True(glow.Scale < plain.Scale);
        Assert.Equal(plain.Parts[0].Top, Mauser300x400(All with { Glow = true }).Parts[0].Top, 6);   // Glow alone: no room
        Assert.Equal(plain.Parts[0].Top, Mauser300x400(All with { Effect3D = true }).Parts[0].Top, 6);
    }

    static CartridgePart Part(CartridgePicture p, string name) => Assert.Single(p.Parts, x => x.Name == name);

    // Cal. 10/76 from GRT's DB (ciptype "7 shotshell"; L6, G1, H1, E, f, alpha, beta are 0 in all 55 shot shells)
    static readonly (string, string)[] Shot10x76 =
    [
        ("cipname", "Cal. 10/76"), ("ciptype", "7 shotshell"), ("L2", "20.0"), ("L3", "76.0"), ("R", "1.9"),
        ("R1", "23.65"), ("P1", "21.7"), ("H2", "21.3"), ("c_F", "19.3"), ("M", "25"), ("Pmax", "1050"),
    ];

    [Fact]
    public void ShotShell_HullInItsOwnColour_7ScaleBelowTheTop_OverL3MinusL2()
    {
        var p = CartridgeDrawing.Layout(Cal(Shot10x76), 300, 400, NoTitle);
        double s = p.Scale, tip = p.CentreLine!.Value.A.Y;
        double R(double d) => CartridgeDrawing.Round(s * d / 2);
        // GRT skips the projectile and neck routines; f = 0, so no chamfer
        Assert.Equal(["hull", "head", "rim"], p.Parts.Select(x => x.Name));
        var hull = Part(p, "hull");
        Assert.Equal(PartRole.CaseShot, hull.Role);
        double bodyLen = Math.Truncate(s * (76 - 20)), v5c = 7 * s;   // Cvt truncates
        Near(tip + v5c, hull.Top);
        Near(tip + bodyLen, hull.Bottom);
        Assert.Equal(R(21.3), hull.RTop);
        // one cone H2 → P1 over bodyLen, drawn 7·scale down and clipped at bodyLen
        Near(R(21.3) + (R(21.7) - R(21.3)) * (bodyLen - v5c) / bodyLen, hull.RBottom, 1e-9);
    }

    [Fact]
    public void ShotShell_BrassHead_TubeOfP1ThenRim_NoGrooveNoEvenFix()
    {
        var p = CartridgeDrawing.Layout(Cal(Shot10x76), 300, 400, NoTitle);
        double s = p.Scale;
        double R(double d) => CartridgeDrawing.Round(s * d / 2);
        var hull = Part(p, "hull");
        var head = Part(p, "head");
        var rim = Part(p, "rim");
        double rimL = Math.Max(3, CartridgeDrawing.Round(s * 1.9)), headL = Math.Max(6, s * 20) - rimL;
        Assert.Equal(PartRole.Case, head.Role);
        Near(hull.Bottom, head.Top, 1e-9);
        Near(headL, head.Bottom - head.Top, 1e-9);
        Assert.Equal((R(21.7), R(21.7)), (head.RTop, head.RBottom));
        Near(rimL, rim.Bottom - rim.Top, 1e-9);
        Assert.Equal(R(23.65), rim.RTop);   // as computed, no odd-radius +1
        Near(rim.Bottom, p.CentreLine!.Value.B.Y, 1e-9);
    }

    [Fact]
    public void ShotShell_Dimensions_AsGrtsShotSet_AllHighlighted()
    {
        var p = CartridgeDrawing.Layout(Cal(Shot10x76), 300, 400, NoTitle);
        Assert.Equal(["ØH2", "ØF", "L3", "R", "L2", "ØR1", "ØP1", "M"], p.Dimensions.Select(d => d.Label));
        Assert.All(p.Dimensions.Where(d => d.Name != "M"), d => Assert.True(d.Highlight, d.Name));
        Assert.Equal("c_F", Assert.Single(p.Dimensions, d => d.Name == "F").Column);
        Assert.Contains(p.Table, r => r.Label == "ØF" && r.Value == "19.30" && r.Role == RowRole.Highlight);
    }

    [Fact]
    public void ShotShell_HullTopDimensions_At7ScaleBelowTheTip()
    {
        var p = CartridgeDrawing.Layout(Cal(Shot10x76), 300, 400, NoTitle);
        var hull = Part(p, "hull");
        var h2 = Assert.Single(p.Dimensions, d => d.Name == "H2");
        Assert.Contains(h2.Lines, l => Math.Abs(l.A.Y - hull.Top) < 1e-9 || Math.Abs(l.B.Y - hull.Top) < 1e-9);
    }

    internal static void Near(double expected, double actual, double tol = 0.1) =>
        Assert.True(Math.Abs(expected - actual) <= tol, $"expected {expected} ± {tol}, got {actual}");

    [Fact]
    public void Mauser_ScaleUnitAndAxis_AsTheWorkedExample()
    {
        var p = Mauser300x400();
        Near(4.2832, p.Scale, 1e-4);
        Assert.Equal(4, p.Unit);
        Assert.Equal(83, p.CentreX);   // RE xC 79 + margin 4
    }

    [Theory]
    [InlineData("projectile", 8, 115, 0, 18)]
    [InlineData("neck", 115, 149, 19, 19)]   // trunc(4.2832·8.1) = 34
    [InlineData("shoulder", 149, 161, 19, 22)]
    [InlineData("body", 161, 345.2, 22, 26)]
    [InlineData("groove", 345.2, 349.5, 26, 22)]
    [InlineData("grooveBottom", 349.5, 353.3, 22, 22)]
    [InlineData("rim", 353.3, 357.6, 26, 26)]
    [InlineData("chamfer", 357.6, 358.9, 26, 24)]
    public void Mauser_Parts_AsTheWorkedExample(string name, double top, double bottom, double rTop, double rBottom)
    {
        var part = Part(Mauser300x400(), name);
        Near(top, part.Top);
        Near(bottom, part.Bottom);
        Assert.Equal(rTop, part.RTop);
        Assert.Equal(rBottom, part.RBottom);
    }

    [Fact]
    public void Mauser_PartsInDrawingOrder_NoBelt_Continuous()
    {
        var p = Mauser300x400();
        Assert.Equal(["projectile", "neck", "shoulder", "body", "groove", "grooveBottom", "rim", "chamfer"],
            p.Parts.Select(x => x.Name));
        for (int i = 1; i < p.Parts.Count; i++) Near(p.Parts[i - 1].Bottom, p.Parts[i].Top, 1e-9);
        Assert.Equal(PartRole.Projectile, p.Parts[0].Role);
        Assert.All(p.Parts.Skip(1), x => Assert.Equal(PartRole.Case, x.Role));
    }

    [Fact]
    public void Mauser_MarkerAndCentreLine()
    {
        var p = Mauser300x400();
        Assert.NotNull(p.Marker);
        Near(83, p.Marker!.Value.X, 1e-9);
        Near(251.8, p.Marker.Value.Y);
        Near(4.28, p.MarkerRadius, 0.01);
        Assert.Equal(new Pt(83, 8), p.CentreLine!.Value.A);
        Near(358.9, p.CentreLine.Value.B.Y);
    }

    [Fact]
    public void Projectile_IsAHalfEllipse_ApexAtTheTip()
    {
        var proj = Part(Mauser300x400(), "projectile");
        Assert.Equal(25, proj.Outline.Count);   // 24 segments
        Assert.Contains(proj.Outline, pt => Math.Abs(pt.X - 83) < 1e-9 && Math.Abs(pt.Y - 8) < 1e-9);
        Assert.All(proj.Outline, pt => Assert.InRange(pt.X, 83 - 18, 83 + 18));
    }

    [Fact]
    public void Title_ReservesTwoLines_AndShrinksTheScale()
    {
        var p = Mauser300x400(All);
        Assert.True(p.Title);
        Assert.Equal("8 x 57 IS (8 x 57 JS)", p.Name);
        Assert.Equal("CIP", p.Standard);
        Near(3.9262, p.Scale, 1e-4);   // availH 352
        Near(40, p.Parts[0].Top, 1e-9);   // margin + title 32 + margin
    }

    [Fact]
    public void Altname_SameAsCipname_IsNotRepeated()
    {
        var p = CartridgeDrawing.Layout(Cal(With(("altname", "8 x 57 IS"))), 300, 400, All);
        Assert.Equal("8 x 57 IS", p.Name);
    }

    [Fact]
    public void WithoutDimensioning_NoReserve()
    {
        var p = Mauser300x400(NoTitle with { Dimensioning = false });
        Near(384.0 / 82, p.Scale, 1e-9);
    }

    [Fact]
    public void ZoomIcon_TopRight_AndTheTableBelowIt()
    {
        var p = Mauser300x400();
        Assert.Equal(new Box(276, 6, 20, 20), p.ZoomIcon);
        Assert.Equal(new Pt(294, 24), p.TableAnchor);
        var off = Mauser300x400(NoTitle with { ZoomIcon = false });
        Assert.Null(off.ZoomIcon);
        Assert.Equal(new Pt(294, 4), off.TableAnchor);
    }

    [Fact]
    public void ExportIcon_LeftOfTheZoomIcon_AndTheNameEndsBeforeIt()
    {
        var p = CartridgeDrawing.Layout(Cal(Mauser), 300, 300, All with { ExportIcon = true });
        Assert.Equal(new Box(256, 6, 20, 20), p.ExportIcon);   // GRT: W' − 40, the zoom icon at W' − 20
        Assert.True(CartridgeDrawing.Margin + 10 + p.NameWidth <= 256 - 4);
        Assert.Null(Mauser300x400().ExportIcon);
    }

    [Theory]
    [InlineData(39, 400)]
    [InlineData(300, 39)]
    [InlineData(double.NaN, 400)]
    [InlineData(300, double.PositiveInfinity)]
    public void TooSmallOrBad_IsEmpty(double w, double h)
    {
        var p = CartridgeDrawing.Layout(Cal(Mauser), w, h, All);
        Assert.Same(CartridgePicture.Empty, p);
    }

    [Fact]
    public void NoCipname_IsTheMessageOnly_NoIcon()
    {
        foreach (var col in new[] { Cal(), Cal(With(("cipname", "  "))) })
        {
            var p = CartridgeDrawing.Layout(col, 300, 400, All);
            Assert.True(p.NoCaliber);
            Assert.Empty(p.Parts);
            Assert.Null(p.ZoomIcon);
            Assert.Empty(p.Table);
        }
    }

    [Fact]
    public void AllZero_TitleOnly()
    {
        var p = CartridgeDrawing.Layout(Cal(("cipname", "Bare"), ("L6", "abc")), 300, 400, All);
        Assert.False(p.NoCaliber);
        Assert.Equal("Bare", p.Name);
        Assert.Empty(p.Parts);
        Assert.Null(p.CentreLine);
        Assert.Empty(p.Table);
    }

    [Fact]
    public void NonFiniteColumn_ReadsAsZero()
    {
        var p = CartridgeDrawing.Layout(Cal(With(("L6", "1e999"), ("P1", "-5"))), 300, 400, All);
        Assert.All(p.Parts.SelectMany(x => x.Outline), pt => Assert.True(double.IsFinite(pt.X) && double.IsFinite(pt.Y)));
        Assert.True(double.IsFinite(p.Scale) && p.Scale > 0);
        Assert.DoesNotContain(p.Parts, x => x.Name == "projectile");   // L6 read as 0: no bullet above L3
        var marks = CartridgeEffects.Paint(p, Rgb.Parse("#e1be8a"), Rgb.Parse("#fcbfad"), Rgb.Parse("#ffffff"), true, 300);
        Assert.All(marks, m => Assert.All(m.Points, pt => Assert.True(double.IsFinite(pt.X) && double.IsFinite(pt.Y))));
    }

    // A diameter column outside the fit set (H2, G1) huge in a hand-edited file: the 3D picture
    // stays a bounded number of marks
    [Theory]
    [InlineData("H2")]
    [InlineData("G1")]
    public void HugeUnfittedDiameter_EffectsStayBounded(string column)
    {
        var p = CartridgeDrawing.Layout(Cal(With((column, "1000000"))), 300, 400, All);
        var marks = CartridgeEffects.Paint(p, Rgb.Parse("#e1be8a"), Rgb.Parse("#fcbfad"), Rgb.Parse("#ffffff"), true, 300);
        Assert.InRange(marks.Count, 1, 100_000);
    }

    [Fact]
    public void TinyRound_WithDimensioning_DrawsTitleOnly()
    {
        var p = CartridgeDrawing.Layout(Cal(("cipname", "Tiny"), ("L6", "5"), ("L3", "3"), ("R1", "3"), ("H2", "2")),
            300, 400, All);
        Assert.Empty(p.Parts);
        Assert.Equal("Tiny", p.Name);
    }

    [Fact]
    public void WideShortPanel_PartsStayInside()
    {
        var p = CartridgeDrawing.Layout(Cal(Mauser), 1200, 60, NoTitle);
        Assert.All(p.Parts.SelectMany(x => x.Outline), pt =>
        {
            Assert.InRange(pt.X, 0, 1200);
            Assert.InRange(pt.Y, 0, 60);
        });
    }

    internal static readonly (string, string)[] BeltedMagnum =
    [
        ("cipname", "Belted"), ("L1", "54.6"), ("L2", "58.2"), ("L3", "66.55"), ("L6", "84.84"), ("R", "1.4"),
        ("R1", "13.03"), ("R3", "13.03"), ("E", "5.08"), ("E1", "11.5"), ("Emin", "0.9"), ("delta", "15"),
        ("beta", "30"), ("P1", "12.7"), ("P2", "12.37"), ("H1", "8.6"), ("H2", "8.6"), ("G1", "7.82"), ("f", "0.4"),
    ];

    // GRT's belt length (base): Round(s·((E − R − Emin) − tan(90° − δ)·(R3 − E1)/2)), the
    // groove flank takes the rest of E (at least 3 px); degrees → radians with GRT's 0.01745329251
    static double BeltL(double s, double e, double r, double emin, double delta, double r3, double e1) =>
        CartridgeDrawing.Round(s * ((e - r - emin) - Math.Tan((90 - delta) * 0.01745329251) * ((r3 - e1) / 2)));

    [Fact]
    public void Belted_BeltLengthAsGrt_TheGrooveFlankTakesTheRest()
    {
        var p = CartridgeDrawing.Layout(Cal([.. BeltedMagnum.Where(c => c.Item1 != "delta"), ("delta", "45")]), 300,
            400, NoTitle);
        var belt = Part(p, "belt");
        var groove = Part(p, "groove");
        double s = p.Scale, beltL = BeltL(s, 5.08, 1.4, 0.9, 45, 13.03, 11.5);
        Near(beltL, belt.Bottom - belt.Top, 1e-9);
        Near(belt.Bottom, groove.Top, 1e-9);
        Near(Math.Max(3, s * (5.08 - 0.9) - s * 1.4 - beltL), groove.Bottom - groove.Top, 1e-9);
        Assert.Equal(belt.RBottom, groove.RTop);
    }

    [Fact]
    public void Belted_SteepFlank_GrooveLongerThan3px()
    {
        var p = CartridgeDrawing.Layout(Cal([.. BeltedMagnum.Where(c => c.Item1 != "delta"), ("delta", "30")]), 300,
            400, NoTitle);
        double s = p.Scale, beltL = BeltL(s, 5.08, 1.4, 0.9, 30, 13.03, 11.5);
        double groove = s * (5.08 - 0.9) - s * 1.4 - beltL;
        Assert.True(groove > 3);
        Near(beltL, Part(p, "belt").Bottom - Part(p, "belt").Top, 1e-9);
        Near(groove, Part(p, "groove").Bottom - Part(p, "groove").Top, 1e-9);
    }

    [Fact]
    public void Belted_FlankLongerThanTheBase_NoBelt_GrooveFromR3()
    {
        // beltL < 0: GRT draws no belt tube (`beltL > 0` guards the tube) but still subtracts it from
        // the groove, and the groove starts at R3 whenever R3 > 0
        var p = CartridgeDrawing.Layout(Cal([.. BeltedMagnum.Where(c => c.Item1 != "delta"), ("delta", "10")]), 300,
            400, NoTitle);
        double s = p.Scale, beltL = BeltL(s, 5.08, 1.4, 0.9, 10, 13.03, 11.5);
        Assert.True(beltL < 0);
        Assert.DoesNotContain(p.Parts, x => x.Name == "belt");
        var groove = Part(p, "groove");
        Near(s * (5.08 - 0.9) - s * 1.4 - beltL, groove.Bottom - groove.Top, 1e-9);
        Assert.Equal(Part(p, "rim").RTop, groove.RTop);   // R3 = R1 here, both even
    }

    internal static readonly (string, string)[] Lebel =
    [
        ("cipname", "8 x 51 R Lebel"), ("L0", "23.05"), ("P0", "13.06"), ("L1", "36.44"), ("L2", "40.92"),
        ("L3", "50.5"), ("L6", "70"), ("R", "1.8"), ("R1", "15.95"), ("E", "0"), ("E1", "13.7"), ("P1", "13.77"),
        ("P2", "11.42"), ("H1", "8.9"), ("H2", "8.9"), ("G1", "8.3"), ("f", "0.4"), ("beta", "30"),
    ];

    [Fact]
    public void L0_BodyIsTwoConesThroughP0_AsGrt()
    {
        // body: lowLen = Cvt(s·(L0 − max(E, R))), rMid = R(P0) (rP1 when P0 = 0); upper cone rTop → rMid − 1
        // over bodyLen − lowLen, lower cone rMid → rP1 over lowLen
        var p = CartridgeDrawing.Layout(Cal(Lebel), 300, 400, NoTitle);
        var bodies = p.Parts.Where(x => x.Name == "body").ToList();
        Assert.Equal(2, bodies.Count);
        var (up, low) = (bodies[0], bodies[1]);
        double s = p.Scale, rMid = CartridgeDrawing.Round(s * 13.06 / 2);
        Near(up.Bottom, low.Top, 1e-9);
        Near(s * (23.05 - 1.8), low.Bottom - low.Top, 1e-9);
        Near(s * (36.44 - 1.8), low.Bottom - up.Top, 1e-9);
        Assert.Equal((rMid - 1, rMid), (up.RBottom, low.RTop));
        Assert.Equal(CartridgeDrawing.Round(s * 13.77 / 2), low.RBottom);
        Assert.Equal(Part(p, "shoulder").RBottom, up.RTop);
    }

    [Fact]
    public void L0_WithoutP0_SplitsAtP1()
    {
        var p = CartridgeDrawing.Layout(Cal([.. Lebel.Where(c => c.Item1 != "P0")]), 300, 400, NoTitle);
        var bodies = p.Parts.Where(x => x.Name == "body").ToList();
        double rP1 = CartridgeDrawing.Round(p.Scale * 13.77 / 2);
        Assert.Equal((rP1 - 1, rP1, rP1), (bodies[0].RBottom, bodies[1].RTop, bodies[1].RBottom));
    }

    [Fact]
    public void L0_Dimensions_AtTheBodySplit_AsGrt()
    {
        // body: 'L0' style 1 offset 1 from (xC + rMid, split) to the head (x2 = y2 = 0, as L1); 'P0' style 4 offset 1
        // at (xC − R(P0) − 1, split), Ø (type 1); both before L1
        var p = CartridgeDrawing.Layout(Cal(Lebel), 300, 400, NoTitle);
        var low = p.Parts.Where(x => x.Name == "body").ToList()[1];
        var l0 = Dim(p, "L0");
        Assert.Equal((1, "L0", "L0", false), (l0.Style, l0.Label, l0.Column, l0.Highlight));
        Assert.Equal(new Pt(p.CentreX + low.RTop, low.Top), l0.Lines[0].A);
        Assert.Equal(new Pt(p.CentreX, Part(p, "chamfer").Bottom), l0.Lines[1].A);
        var p0 = Dim(p, "P0");
        Assert.Equal((4, 1, "ØP0", "P0"), (p0.Style, p0.Lane, p0.Label, p0.Column));
        double rP0 = CartridgeDrawing.Round(p.Scale * 13.06 / 2);
        Assert.Contains(p0.Lines, s => s.A == new Pt(p.CentreX - rP0 - 1, low.Top) || s.B == new Pt(p.CentreX - rP0 - 1, low.Top));
        var names = p.Dimensions.Select(d => d.Name).ToList();
        Assert.True(names.IndexOf("L0") < names.IndexOf("P0") && names.IndexOf("P0") < names.IndexOf("L1"));
    }

    [Fact]
    public void L0_WithoutP0_OnlyL0_AtP1()
    {
        var p = CartridgeDrawing.Layout(Cal([.. Lebel.Where(c => c.Item1 != "P0")]), 300, 400, NoTitle);
        var low = p.Parts.Where(x => x.Name == "body").ToList()[1];
        Assert.Equal(new Pt(p.CentreX + CartridgeDrawing.Round(p.Scale * 13.77 / 2), low.Top), Dim(p, "L0").Lines[0].A);
        Assert.DoesNotContain(p.Dimensions, d => d.Name == "P0");
        // no L0: neither is drawn, even with a P0
        var q = CartridgeDrawing.Layout(Cal([.. Lebel.Where(c => c.Item1 != "L0")]), 300, 400, NoTitle);
        Assert.DoesNotContain(q.Dimensions, d => d.Name is "L0" or "P0");
    }

    // .17 Rem. from GRT's DB (r1min 0.64, r2 2.54)
    internal static readonly (string, string)[] Rem17 =
    [
        ("cipname", ".17 Rem."), ("ciptype", "1"), ("L1", "34.31"), ("L2", "39.01"), ("L3", "45.62"), ("L6", "54.61"),
        ("R", "1.14"), ("R1", "9.6"), ("E", "3.13"), ("E1", "8.43"), ("Emin", "0.76"), ("delta", "25"), ("beta", "35"),
        ("P1", "9.58"), ("P2", "9.04"), ("H1", "5.05"), ("H2", "5.05"), ("G1", "4.38"), ("f", "0.45"), ("alpha", "46"),
        ("S", "44.96"), ("r1min", "0.64"), ("r2", "2.54"), ("M", "25"),
    ];

    [Fact]
    public void R1min_RightLeader_AtTheBodyTop_AsGrt()
    {
        // body: r1min > 0 → 'r1min' style 8 offset 1 at (xC + rTop, body top), rTop = R(P2) without the neck's −1 (as
        // L1); length (no type), not highlighted; after L1, before α
        var p = CartridgeDrawing.Layout(Cal(Rem17), 300, 400, NoTitle);
        var r = Dim(p, "r1min");
        Assert.Equal((8, 1, "r1min", "r1min", false), (r.Style, r.Lane, r.Label, r.Column, r.Highlight));
        Assert.Equal(new Pt(p.CentreX + CartridgeDrawing.Round(p.Scale * 9.04 / 2), Part(p, "body").Top), r.Lines[0].B);
        var names = p.Dimensions.Select(d => d.Name).ToList();
        Assert.Equal(names.IndexOf("L1") + 1, names.IndexOf("r1min"));
        Assert.Equal(names.IndexOf("r1min") + 1, names.IndexOf("α"));
        // r1min = 0 or missing: not registered
        var q = CartridgeDrawing.Layout(Cal([.. Rem17.Where(c => c.Item1 != "r1min")]), 300, 400, NoTitle);
        Assert.DoesNotContain(q.Dimensions, d => d.Name == "r1min");
    }

    [Fact]
    public void L1_StartsAtTheBodyTopRadius_AsGrt()
    {
        // body: 'L1' x1 = xC + rTop, the same rTop as r1min: R(P2) without the neck's −1
        var p = CartridgeDrawing.Layout(Cal(Rem17), 300, 400, NoTitle);
        var body = Part(p, "body");
        Assert.Equal(new Pt(p.CentreX + CartridgeDrawing.Round(p.Scale * 9.04 / 2), body.Top), Dim(p, "L1").Lines[0].A);
        Assert.Equal(body.RTop + 1, CartridgeDrawing.Round(p.Scale * 9.04 / 2));   // the outline keeps the −1
        // L1 > 0, P2 = 0, L2 > 0: rTop = R(H1)
        var q = CartridgeDrawing.Layout(Cal([.. Rem17.Where(c => c.Item1 is not ("P2" or "H1")), ("H1", "6")]), 300, 400,
            NoTitle);
        Assert.Equal(new Pt(q.CentreX + CartridgeDrawing.Round(q.Scale * 6 / 2), Part(q, "body").Top),
            Dim(q, "L1").Lines[0].A);
    }

    [Fact]
    public void R2_RightLeader_AtTheNeckBottom_AsGrt()
    {
        // neck: r2 > 0 → 'r2 ' (trailing space) style 8 offset 1 at
        // (xC + R(H2), mouth + neckLen − 1), x2 = y2 = 0; a length, not highlighted; after H2 and G1, before H1.
        // neckLen = Cvt(scale·(L3 − L2)) truncates (see L2AndR2_AtMouthPlusTruncatedNeckLength_AsGrt)
        var p = CartridgeDrawing.Layout(Cal([.. Rem17.Where(c => c.Item1 != "H1"), ("H1", "5.6")]), 300, 400, NoTitle);
        var r = Dim(p, "r2 ");
        Assert.Equal((8, 1, "r2", "r2", false), (r.Style, r.Lane, r.Label, r.Column, r.Highlight));
        Assert.Equal(new Pt(p.CentreX + CartridgeDrawing.Round(p.Scale * 5.05 / 2),
            Part(p, "neck").Top + Math.Truncate(p.Scale * (45.62 - 39.01)) - 1), r.Lines[0].B);
        var names = p.Dimensions.Select(d => d.Name).ToList();
        Assert.True(names.IndexOf("H2") < names.IndexOf("r2 ") && names.IndexOf("r2 ") < names.IndexOf("H1"));
        var q = CartridgeDrawing.Layout(Cal([.. Rem17.Where(c => c.Item1 != "r2")]), 300, 400, NoTitle);
        Assert.DoesNotContain(q.Dimensions, d => d.Name == "r2 ");
    }

    [Fact]
    public void Neck_RegistersR2L2L3BeforeH1_AsGrt()
    {
        // neck routine string pushes: H2, 'r2 ', L2, L3, H1,
        // P2/ (G1 comes first from the projectile routine)
        var names = CartridgeDrawing.Layout(Cal(Rem17), 300, 400, NoTitle).Dimensions.Select(d => d.Name).ToList();
        Assert.Equal(["G1", "H2", "r2 ", "L2", "L3", "H1", "P2", "L1", "r1min", "α"], names.Take(10));
    }

    [Fact]
    public void L2AndR2_AtMouthPlusTruncatedNeckLength_AsGrt()
    {
        // L2 Set: style 1 offset 1 at (xC + R(H1), mouth + neckLen − 1), not highlighted;
        // 'r2 ' Set at (xC + R(H2), same y). neckLen = Cvt(scale·(L3 − L2)),
        // and Cvt truncates
        foreach (var l2 in new[] { "39.01", "39.11", "39.21", "39.31", "39.41", "39.51" })
        {
            var p = CartridgeDrawing.Layout(Cal([.. Rem17.Where(c => c.Item1 != "L2"), ("L2", l2)]), 300, 400, NoTitle);
            double len = p.Scale * (45.62 - double.Parse(l2, System.Globalization.CultureInfo.InvariantCulture));
            double mouth = Part(p, "neck").Top, y = mouth + Math.Truncate(len) - 1;
            var l = Dim(p, "L2");
            Assert.Equal((1, false), (l.Style, l.Highlight));
            Assert.Equal(new Pt(p.CentreX + CartridgeDrawing.Round(p.Scale * 5.05 / 2), y), Dim(p, "r2 ").Lines[0].B);
            Assert.Equal(y, l.Lines[0].A.Y);
        }
    }

    [Fact]
    public void Neck_ConeLengthTruncated_AsGrt()
    {
        // the neck cone and the closing *yRef += neckLen − 1 use neckLen =
        // Cvt(scale·(L3 − L2)), which truncates; at least one case has a fraction ≥ .5 (where rounding would differ)
        bool sawUp = false;
        foreach (var l2 in new[] { "39.01", "39.11", "39.21", "39.31", "39.41", "39.51" })
        {
            var p = CartridgeDrawing.Layout(Cal([.. Rem17.Where(c => c.Item1 != "L2"), ("L2", l2)]), 300, 400, NoTitle);
            double len = p.Scale * (45.62 - double.Parse(l2, System.Globalization.CultureInfo.InvariantCulture));
            sawUp |= len - Math.Truncate(len) >= 0.5;
            var neck = Part(p, "neck");
            Assert.Equal(Math.Truncate(len), neck.Bottom - neck.Top);
            Assert.Equal(neck.Bottom, Part(p, "shoulder").Top);
        }
        Assert.True(sawUp);
    }

    [Fact]
    public void G1_ReRegisteredByTheNeck_WhenL6BelowL3_AsGrt()
    {
        // a4 = Cvt(scale·(L6 − L3)) < 0 → G1 style 8 offset 1 at (xC + R(H2), mouth − a4),
        // highlighted, Ø; Set keeps G1's first place in the list
        var p = CartridgeDrawing.Layout(Cal([.. Rem17.Where(c => c.Item1 != "L6"), ("L6", "40")]), 300, 400, NoTitle);
        var g = Dim(p, "G1");
        double mouth = Part(p, "neck").Top, a4 = Math.Truncate(p.Scale * (40 - 45.62));
        Assert.True(a4 < 0);
        Assert.Equal((8, true, "ØG1"), (g.Style, g.Highlight, g.Label));
        Assert.Equal(new Pt(p.CentreX + CartridgeDrawing.Round(p.Scale * 5.05 / 2), mouth - a4), g.Lines[0].B);
        Assert.Equal("G1", p.Dimensions[0].Name);
        // L6 ≥ L3: G1 stays the projectile's, at R(G1) on the mouth
        var q = CartridgeDrawing.Layout(Cal(Rem17), 300, 400, NoTitle);
        Assert.Equal(new Pt(q.CentreX + CartridgeDrawing.Round(q.Scale * 4.38 / 2), Part(q, "neck").Top),
            Dim(q, "G1").Lines[0].B);
    }

    [Theory]
    [InlineData("L1")]   // L2 > 0, P2 = 0 → tapered: rTop = R(H1)
    [InlineData("L2")]   // neither → straight: rTop = R(H2)
    public void R1min_WithoutAShoulder_AtTheBodyTopRadius_AsGrt(string missing)
    {
        // rTop = R(P2) if L1 > 0 and P2 > 0, R(H1) if L2 > 0 and P2 = 0, else R(H2)
        string[] drop = missing == "L1" ? ["L1", "P2", "H1"] : ["L1", "L2", "P2", "H2"];
        var cols = Rem17.Where(c => !drop.Contains(c.Item1)).Append(missing == "L1" ? ("H1", "6") : ("H2", "6.2"));
        var p = CartridgeDrawing.Layout(Cal([.. cols]), 300, 400, NoTitle);
        double d = missing == "L1" ? 6 : 6.2;
        Assert.Equal(new Pt(p.CentreX + CartridgeDrawing.Round(p.Scale * d / 2), Part(p, "body").Top),
            Dim(p, "r1min").Lines[0].B);
    }

    [Fact]
    public void Rimmed_RimWiderThanTheBody()
    {
        var p = CartridgeDrawing.Layout(Cal(("cipname", "Rimmed"), ("L1", "32.3"), ("L2", "38.7"), ("L3", "51.8"),
            ("L6", "64.8"), ("R", "1.8"), ("R1", "12.85"), ("E", "1.8"), ("E1", "10.6"), ("P1", "10.7"),
            ("P2", "10.4"), ("H1", "8.4"), ("H2", "8.4"), ("G1", "7.85"), ("f", "0.3"), ("beta", "45")), 300, 400, NoTitle);
        Assert.True(Part(p, "rim").RTop > Part(p, "body").RBottom);
        Assert.DoesNotContain(p.Parts, x => x.Name == "belt");
    }

    [Fact]
    public void StraightPistol_NoNeckOrShoulder_BodyFromTheMouth()
    {
        var p = CartridgeDrawing.Layout(Cal(("cipname", "Straight"), ("L3", "19.15"), ("L6", "29.69"), ("H2", "9.65"),
            ("P1", "9.93"), ("R1", "9.96"), ("E", "3"), ("Emin", "0.9"), ("R", "1.27"), ("E1", "8.79"), ("f", "0.3"), ("G1", "9.0")),
            300, 400, NoTitle);
        Assert.DoesNotContain(p.Parts, x => x.Name is "neck" or "shoulder");
        var body = Part(p, "body");
        Near(Part(p, "projectile").Bottom, body.Top, 1e-9);
        Assert.Equal(CartridgeDrawing.Round(p.Scale * 9.65 / 2), body.RTop);
    }

    [Theory]
    [InlineData("P2")]
    [InlineData("L1")]
    public void NoShoulderData_BodyContinuesFromTheNeck(string missing)
    {
        var p = CartridgeDrawing.Layout(Cal(With((missing, "0"))), 300, 400, NoTitle);
        Assert.DoesNotContain(p.Parts, x => x.Name == "shoulder");
        var neck = Part(p, "neck");
        var body = Part(p, "body");
        Near(neck.Bottom, body.Top, 1e-9);
        Assert.Equal(neck.RBottom, body.RTop);
    }

    internal IEnumerable<(string Name, Func<string, string?> Column)> RealCalibers()
    {
        var path = Path.Combine(Repo.Root, "GordonsReloadingTool.db");
        if (!File.Exists(path) || !Grt.DbCodec.GrtKey.HasGrtPassphrase)
        {
            _out.WriteLine($"skipped: {path} not present");
            yield break;
        }
        using var db = ReloadingDb.Open(path);
        var items = db.Search("caliber", "", 1000);
        Assert.True(items.Count > 600, $"{items.Count} calibers");
        foreach (var item in items)
        {
            var e = db.Entry("caliber", item.Id);
            yield return (item.Name, n => e.Get(n));
        }
    }

    [Theory]
    [InlineData(300, 400)]
    [InlineData(1200, 1600)]
    public void Sweep_EveryRealCaliber_PartsFiniteAndInside(double w, double h)
    {
        foreach (var (name, col) in RealCalibers())
        {
            var p = CartridgeDrawing.Layout(col, w, h, All);
            foreach (var pt in p.Parts.SelectMany(x => x.Outline))
                Assert.True(double.IsFinite(pt.X) && double.IsFinite(pt.Y)
                    && pt.X >= 0 && pt.X <= w && pt.Y >= 0 && pt.Y <= h, $"{name}: {pt}");
        }
    }

    static DimensionLine Dim(CartridgePicture p, string name) => Assert.Single(p.Dimensions, d => d.Name == name);

    [Fact]
    public void Mauser_Dimensions_InRegistrationOrder()
    {
        // β drawn (style 10); no alpha column; δ only for a belted case
        Assert.Equal(["G1", "H2", "L2", "L3", "H1", "P2", "L1", "R", "R1", "P1", "β", "emin", "E1", "f", "E", "S", "M", "L6"],
            Mauser300x400().Dimensions.Select(d => d.Name));
    }

    static double Dist(Pt a, Pt b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    [Fact]
    public void Alpha_Style9_AcrossTheShoulderBottom()
    {
        var p = CartridgeDrawing.Layout(Cal(With(("alpha", "40"))), 300, 400, NoTitle);
        var a = Dim(p, "α");
        var sh = Part(p, "shoulder");
        Assert.Equal((9, 1, "α°", "alpha"), (a.Style, a.Lane, a.Label, a.Column));
        Assert.Equal(new Pt(p.CentreX - sh.RBottom, sh.Bottom), a.Lines[0].A);
        Assert.Equal(new Pt(p.CentreX + sh.RBottom, sh.Bottom), a.Lines[1].A);
        Assert.Equal(2, a.CentreLines.Count);
        Assert.Equal(2, a.Heads.Count);
    }

    [Fact]
    public void Beta_Style10_AtTheRimChamferCorner()
    {
        var p = Mauser300x400();
        var b = Dim(p, "β");
        var ch = Part(p, "chamfer");
        double x1 = CartridgeDrawing.Round(p.CentreX + ch.RBottom + 1), y = CartridgeDrawing.Round(ch.Bottom);
        double x2 = CartridgeDrawing.Round(p.CentreX + ch.RTop + 1), r = 2 * 3.5 * p.Unit + x2 - x1;
        Assert.Equal((10, 2, "β°", "beta"), (b.Style, b.Lane, b.Label, b.Column));
        Assert.Equal(new Segment(new(x1, y), new(CartridgeDrawing.Round(x1 + r), y)), b.Lines[0]);   // base leg along the head
        var leg = b.Lines[1];   // the second leg 45° up
        Assert.Equal(new Pt(x1, y), leg.A);
        Near(r, Dist(leg.A, leg.B), 1);
        Assert.True(leg.B.X > x1 && leg.B.Y < y);
        Near(x1 - leg.B.X, leg.B.Y - y, 1);
        Assert.Equal(LabelAlign.Left, b.Align);
        Assert.Equal(new Pt(x1 + r - 0.9 * p.Unit, y), b.Heads[0][0]);
    }

    [Fact]
    public void Delta_Style11_BeltedOnly_AtTheGrooveFlankTop()
    {
        Assert.DoesNotContain(Mauser300x400().Dimensions, d => d.Name == "δ");
        var p = CartridgeDrawing.Layout(Cal(BeltedMagnum), 300, 400, NoTitle);
        var d = Dim(p, "δ");
        var g = Part(p, "groove");
        var vertex = new Pt(CartridgeDrawing.Round(p.CentreX + g.RBottom + 1), CartridgeDrawing.Round(g.Bottom));
        Assert.Equal((11, 3, "δ°", "delta"), (d.Style, d.Lane, d.Label, d.Column));
        Assert.Equal(new Segment(vertex, new(vertex.X, CartridgeDrawing.Round(vertex.Y - 3 * 3.5 * p.Unit))), d.Lines[0]);
        Assert.Equal((LabelAlign.Right, 0.0), (d.Align, d.LabelDy));   // 15° < 30: label left, arrows outside
    }

    [Fact]
    public void P2_RegisteredTwice_TheLaterLeftLeaderWins()
    {
        var p2 = Dim(Mauser300x400(), "P2");
        Assert.Equal(4, p2.Style);
        Assert.Equal("ØP2", p2.Label);
    }

    [Theory]
    [InlineData("f", 1)]
    [InlineData("R", 2)]
    [InlineData("E", 3)]
    [InlineData("emin", 2)]
    [InlineData("M", 3)]
    [InlineData("L1", 4)]
    [InlineData("L2", 5)]
    [InlineData("L3", 6)]
    [InlineData("S", 7)]
    [InlineData("L6", 8)]
    [InlineData("E1", 1)]
    [InlineData("R1", 2)]
    [InlineData("H2", 1)]
    [InlineData("G1", 1)]
    public void Mauser_Lanes_SortedByValuePerSide(string name, int lane)
    {
        Assert.Equal(lane, Dim(Mauser300x400(), name).Lane);
    }

    [Fact]
    public void LongLength_OneLineWithTwoHeads_LabelInTheMiddle()
    {
        var l6 = Dim(Mauser300x400(), "L6");   // xb = 83 + 26, lane 8 · 14 − inset 3.6 → 217
        Assert.True(l6.Highlight);
        Assert.Contains(l6.Lines, s => s.A.X == 217 && s.B.X == 217 && Math.Abs(s.A.Y - 8) < 1e-9);
        Assert.Equal(2, l6.Heads.Count);
        Near(217, l6.LabelAt.X, 1e-9);
        Near((8 + 358.9) / 2, l6.LabelAt.Y);
    }

    [Fact]
    public void ShortLength_ArrowsOutside_LabelBelow()
    {
        var e = Dim(Mauser300x400(), "E");   // 3.19 mm = 13.7 px < 30; xb 57, lane 3 → round(57 − 42 + 3.6) = 19
        var vertical = e.Lines.Where(s => s.A.X == 19 && s.B.X == 19).ToList();
        Assert.Contains(vertical, s => Math.Min(s.A.Y, s.B.Y) < 346.2 - 10);   // the upper arrow comes from above
        Assert.Contains(vertical, s => Math.Max(s.A.Y, s.B.Y) > 359.9 + 10);   // the lower arrow comes from below
        Assert.Equal(2, e.Heads.Count);
        Assert.True(e.LabelAt.Y > 359.9 + 28);
    }

    [Fact]
    public void BottomDiameter_LineBelowTheHead()
    {
        var e1 = Dim(Mauser300x400(), "E1");   // lane 1: Y = 358.9 + 14 − 3.6
        Assert.Equal("ØE1", e1.Label);
        Assert.Contains(e1.Lines, s => Math.Abs(s.A.Y - 369.3) < 0.1 && Math.Abs(s.B.Y - 369.3) < 0.1
            && s.A.X == 83 - 22 && s.B.X == 83 + 22);
        Near(83, e1.LabelAt.X, 1e-9);
    }

    [Fact]
    public void LeftLeader_FromTheLaneToThePoint_HeadAtThePoint()
    {
        var h2 = Dim(Mauser300x400(), "H2");   // X = 57 − 14 − 3.6, from y − 6
        var leader = Assert.Single(h2.Lines);
        Near(39.4, leader.A.X, 1e-9);
        Near(115 - 6, leader.A.Y, 1e-9);
        Assert.Equal(new Pt(83 - 19, 115), leader.B);
        Assert.Equal(new Pt(83 - 19, 115), Assert.Single(h2.Heads)[0]);
        Assert.Equal(leader.A, h2.LabelAt);
    }

    [Fact]
    public void ArrowHeads_AreTriangles_SizedByTheUnit()
    {
        // the angle heads are GRT's narrow Arrow (ChamberDrawingTests.AngleHead_IsGrtsLongNarrowTriangle)
        foreach (var head in Mauser300x400().Dimensions.Where(d => d.Style < 9).SelectMany(d => d.Heads))
        {
            Assert.Equal(3, head.Count);
            double baseW = Math.Sqrt(Math.Pow(head[1].X - head[2].X, 2) + Math.Pow(head[1].Y - head[2].Y, 2));
            Near(8, baseW, 1e-6);   // headW round(2.1 · 4)
        }
    }

    [Fact]
    public void DimensioningOff_NoLines()
    {
        Assert.Empty(Mauser300x400(NoTitle with { Dimensioning = false }).Dimensions);
    }

    [Fact]
    public void Sweep_EveryRealCaliber_DimensionsFinite()
    {
        foreach (var (name, col) in RealCalibers())
        {
            var p = CartridgeDrawing.Layout(col, 300, 400, All);
            foreach (var pt in p.Dimensions.SelectMany(d => d.Lines.SelectMany(s => new[] { s.A, s.B })
                         .Concat(d.Heads.SelectMany(h => h)).Append(d.LabelAt)))
                Assert.True(double.IsFinite(pt.X) && double.IsFinite(pt.Y), $"{name}: {pt}");
        }
    }

    [Fact]
    public void Table_DimensionsThenRawRows_GrtLabels()
    {
        Assert.Equal(
        [
            "ØG1", "ØH2", "L2", "L3", "ØH1", "ØP2", "L1", "R", "ØR1", "ØP1", "β°", "emin", "ØE1", "f", "E", "S", "M", "L6",
            "Pmax", "PK", "PE", "EE", "Q", "V", "b", "N", "u", "Fe",
        ], Mauser300x400().Table.Select(r => r.Label));
    }

    [Theory]
    [InlineData("ØG1", "8.22")]
    [InlineData("β°", "45.00")]
    [InlineData("Pmax", "3900.00 bar")]
    [InlineData("PK", "4485.00 bar")]
    [InlineData("EE", "4300.00 J")]
    [InlineData("Q", "51.78 mm²")]
    [InlineData("V", "63.30 gr H₂O")]   // the case volume's own unit, as the main panel
    [InlineData("N", "4.00")]
    [InlineData("b", "4.40")]
    [InlineData("u", "240.00")]
    [InlineData("Fe", "0.10")]
    public void Table_Values_TwoDecimalsAndUnits(string label, string value)
    {
        Assert.Equal(value, Assert.Single(Mauser300x400().Table, r => r.Label == label).Value);
    }

    /// <summary>GRT shows the table in the load's units: inches, psi, ft-lb, in², in³.</summary>
    [Theory]
    [InlineData("ØG1", "0.3236")]   // inches with 4 decimals, as GRT
    [InlineData("L6", "3.2283")]
    [InlineData("β°", "45.00")]
    [InlineData("Pmax", "56565 psi")]
    [InlineData("PK", "65049 psi")]
    [InlineData("EE", "3172 ft-lb")]
    [InlineData("Q", "0.0803 in²")]
    [InlineData("V", "63.30 gr H₂O")]
    [InlineData("N", "4.00")]
    [InlineData("b", "0.1732")]   // the raw lengths too: the table says "all values in inches"
    [InlineData("u", "9.4488")]
    [InlineData("Fe", "0.0039")]
    public void Table_Imperial_InTheLoadsUnits(string label, string value)
    {
        var t = Mauser300x400(NoTitle with { Units = UnitSet.Imperial }).Table;
        Assert.Equal(value, Assert.Single(t, r => r.Label == label).Value);
    }

    /// <summary>GRT prints the table's V in the case volume's own unit, the one its ruler picked
    /// (in³ or grain H2O), not a unit that follows the length.</summary>
    [Fact]
    public void Table_CaseVolume_FollowsItsOwnRuler()
    {
        var t = Mauser300x400(NoTitle with { Units = UnitSet.Metric.With("casevol", UnitCatalog.CubicInch) }).Table;
        Assert.Equal("0.2508 in³", Assert.Single(t, r => r.Label == "V").Value);   // GRT's 15.40135474 gr H2O per cm³, as the field
    }

    [Fact]
    public void Table_Roles_HighlightAndPressure()
    {
        var t = Mauser300x400().Table;
        Assert.Equal(["ØG1", "L3", "L6"], t.Where(r => r.Role == RowRole.Highlight).Select(r => r.Label));
        Assert.Equal("Pmax", Assert.Single(t, r => r.Role == RowRole.Pressure).Label);
    }

    [Fact]
    public void Table_PmaxAlways_OtherRawRowsOnlyWhenSet()
    {
        var t = CartridgeDrawing.Layout(Cal(With(("Pmax", ""), ("PK", "0"), ("PE", "x"), ("EE", "-1"), ("V", ""),
            ("c_Q", ""), ("c_b_", ""), ("c_N", ""), ("c_u_", ""), ("c_Fe", ""))), 300, 400, NoTitle).Table;
        Assert.Equal("0.00 bar", Assert.Single(t, r => r.Label == "Pmax").Value);
        Assert.DoesNotContain(t, r => r.Label is "PK" or "PE" or "EE" or "Q" or "V" or "b" or "N" or "u" or "Fe");
    }

    [Fact]
    public void Table_DuplicateKeyOnce()
    {
        Assert.Single(Mauser300x400().Table, r => r.Label == "ØP2");
    }

    [Fact]
    public void Table_DeltaOnlyForABelt()
    {
        Assert.DoesNotContain(Mauser300x400().Table, r => r.Label == "δ°");
        var belted = CartridgeDrawing.Layout(Cal(BeltedMagnum), 300, 400, NoTitle);
        Assert.Contains(belted.Table, r => r.Label == "δ°");
    }

    [Fact]
    public void ValuesTableOff_NoRows_DimensionsStay()
    {
        var p = Mauser300x400(NoTitle with { ValuesTable = false });
        Assert.Empty(p.Table);
        Assert.NotEmpty(p.Dimensions);
    }
    // The panel fit (final review Important 2, Minor 3): the default text estimate stands in for the App's measure.

    const string StandardLine = "(WildCat) Standard dimensions, all values in millimeters";

    [Fact]
    public void Title_StandardLine_EndsBeforeTheTable()
    {
        var p = CartridgeDrawing.Layout(Cal(Mauser), 300, 300, All);
        var box = p.TableBox!.Value;
        Assert.True(CartridgeDrawing.Margin + 10 + p.StandardWidth <= box.X - 4, $"{p.StandardWidth} vs {box.X}");
        var fit = CartridgeDrawing.Fit(StandardLine, p.StandardWidth, CartridgeDrawing.TextSize);
        Assert.EndsWith("…", fit);
        Assert.StartsWith(fit[..^1], StandardLine);
        Assert.True(CartridgeDrawing.EstimateText(fit, CartridgeDrawing.TextSize).Width <= p.StandardWidth);
    }

    [Fact]
    public void Title_Name_EndsBeforeTheZoomIcon()
    {
        var p = CartridgeDrawing.Layout(Cal(Mauser), 300, 300, All);
        Assert.True(CartridgeDrawing.Margin + 10 + p.NameWidth <= p.ZoomIcon!.Value.X - 4);
    }

    [Fact]
    public void Fit_ShortTextUnchanged_NoRoomEmpty()
    {
        Assert.Equal("8 x 57 IS", CartridgeDrawing.Fit("8 x 57 IS", 500, CartridgeDrawing.TextSize));
        Assert.Equal("", CartridgeDrawing.Fit("8 x 57 IS", 2, CartridgeDrawing.TextSize));
    }

    [Fact]
    public void Table_TooShort_CutOnPurpose_LastRowIsAnEllipsis()
    {
        var p = CartridgeDrawing.Layout(Cal(Mauser), 300, 300, All);
        var box = p.TableBox!.Value;
        Assert.Equal("…", p.VisibleTable[^1].Label);
        Assert.True(p.VisibleTable.Count < p.Table.Count);
        Assert.Equal(p.Table.Take(p.VisibleTable.Count - 1), p.VisibleTable.Take(p.VisibleTable.Count - 1));
        Assert.True(box.Y + box.H <= 300 - CartridgeDrawing.Margin, $"bottom {box.Y + box.H}");
        Near(p.VisibleTable.Count * p.TableRowHeight + 2, box.H, 1e-9);
    }

    [Fact]
    public void Table_Tall_EveryRow_NoEllipsis()
    {
        var p = CartridgeDrawing.Layout(Cal(Mauser), 300, 600, All);
        Assert.Equal(p.Table, p.VisibleTable);
        Assert.DoesNotContain(p.VisibleTable, r => r.Label == "…");
        var box = p.TableBox!.Value;
        Near(294, box.X + box.W, 1e-9);   // right-aligned at the anchor
        Assert.True(box.Y + box.H <= 600 - CartridgeDrawing.Margin);
    }

    [Fact]
    public void Table_UsesTheGivenMeasure()
    {
        (double, double) Wide(string s, double size) => (10 * s.Length, 20);
        var p = CartridgeDrawing.Layout(Cal(Mauser), 300, 600, All, Wide);
        Assert.Equal(22, p.TableRowHeight);
        Assert.True(p.VisibleTable.Count < p.Table.Count);
    }

    [Fact]
    public void ValuesTableOff_NoBox_TitleUpToTheIcon()
    {
        var p = CartridgeDrawing.Layout(Cal(Mauser), 300, 300, All with { ValuesTable = false });
        Assert.Null(p.TableBox);
        Assert.Empty(p.VisibleTable);
        Near(p.ZoomIcon!.Value.X - 4 - CartridgeDrawing.Margin - 10, p.StandardWidth, 1e-9);
    }

    [Theory]
    [InlineData(300, 300)]
    [InlineData(300, 430)]
    [InlineData(240, 200)]
    public void BottomDiameterLabels_InsideThePanel(double w, double h)
    {
        var p = CartridgeDrawing.Layout(Cal(Mauser), w, h, All);
        var bottom = p.Dimensions.Where(d => d.Style == 3).ToList();
        Assert.Equal(2, bottom.Count);
        foreach (var d in bottom)
        {
            Assert.True(d.LabelAt.Y + CartridgeDrawing.LineHeight / 2 <= h - CartridgeDrawing.Margin,
                $"{d.Name} label at {d.LabelAt.Y}");
            Assert.All(d.Lines, s => Assert.True(Math.Max(s.A.Y, s.B.Y) <= h - CartridgeDrawing.Margin, $"{d.Name} {s}"));
        }
    }

    [Theory]
    [InlineData(300, 300)]
    [InlineData(240, 1000)]
    public void Sweep_EveryRealCaliber_LabelsAndTableInside(double w, double h)
    {
        foreach (var (name, col) in RealCalibers())
        {
            var p = CartridgeDrawing.Layout(col, w, h, All);
            foreach (var d in p.Dimensions)
                Assert.True(d.LabelAt.Y + CartridgeDrawing.LineHeight / 2 <= h - CartridgeDrawing.Margin,
                    $"{name}: {d.Name} label at {d.LabelAt.Y}");
            if (p.TableBox is { } b) Assert.True(b.Y + b.H <= h - CartridgeDrawing.Margin, $"{name}: table");
        }
    }
}
