// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>View ▸ Cartridge Drawing ▸ 3D-effect and Glow/Shadow effect; the
/// expected values are GRT's, worked through its decoded routines.</summary>
public class CartridgeEffectsTests
{
    static readonly Rgb Case = Rgb.Parse("#e1be8a"), Projectile = Rgb.Parse("#fcbfad"), White = Rgb.Parse("#ffffff");

    [Theory]
    [InlineData("#e1be8a", 50, "#715f45")]
    [InlineData("#e1be8a", 30, "#443929")]
    [InlineData("#ffffff", 50, "#808080")]
    [InlineData("#2d3643", 50, "#171b22")]
    [InlineData("#808080", 300, "#ffffff")]
    public void Shade_ScalesEachChannelRoundedAndClamped(string colour, double a, string expected) =>
        Assert.Equal(Rgb.Parse(expected), CartridgeEffects.Shade(Rgb.Parse(colour), a, 100));

    [Theory]
    [InlineData(0.9, "#f2f2f2")]
    [InlineData(0.8, "#e5e5e5")]
    [InlineData(1.0, "#ffffff")]
    [InlineData(0.0, "#808080")]
    public void Blend_MixesTowardsTheSecondColourTruncated(double t, string expected) =>
        Assert.Equal(Rgb.Parse(expected), CartridgeEffects.Blend(White, Rgb.Parse("#808080"), t));

    [Fact]
    public void GlowRing_IsTheBackgroundBlendedWithItsHalfShade() =>
        Assert.Equal(Rgb.Parse("#2a333f"), CartridgeEffects.GlowColour(Rgb.Parse("#2d3643"), 0.9));

    [Fact]
    public void GlowSteps_Are22RingsOutermostFirst()
    {
        var t = CartridgeEffects.GlowSteps();
        Assert.Equal(22, t.Count);
        Assert.Equal(0.9, t[0], 12);
        Assert.Equal(0.8, t[1], 12);
        Assert.Equal(Math.Pow(0.9, 21) - 0.1, t[21], 9);
    }

    static CartridgePicture Picture(params CartridgePart[] parts) => CartridgePicture.Empty with { CentreX = 50, Parts = parts };

    // GRT's tube routine draws only the belt, groove bottom and rim; every other part is a cone, even a straight one
    static CartridgePart Tube(double top, double len, double r) => new("rim", PartRole.Case, top, top + len, r, r, []);

    [Fact]
    public void AStraightBodyIsStillACone_StepAndBottomCapAsGrtsConeRoutine()
    {
        var body = new CartridgePart("body", PartRole.Case, 20, 50, 5, 5, []);
        var marks = CartridgeEffects.Paint(Picture(body), Case, Projectile, White, glow: false, width: 200);
        Assert.Equal((new Pt(45, 50), new Pt(55, 50)), (marks[^1].Points[0], marks[^1].Points[1]));   // cone cap: y + len
        Assert.Equal(MarkKind.Polygon,
            CartridgeEffects.Paint(Picture(body), Case, Projectile, White, glow: true, width: 200)[0].Kind);
    }

    [Fact]
    public void Tube3D_DrawsVerticalLinesFromTheEdgeInwardsDarkestOutside()
    {
        var marks = CartridgeEffects.Paint(Picture(Tube(20, 30, 5)), Case, Projectile, White, glow: false, width: 200);
        var lines = marks.Where(m => m.Kind == MarkKind.Line && m.Points[0].X == m.Points[1].X).ToList();
        // dx 5, 4, 3, 2, 1, 0 (t = .429 gives dx 2 again and is skipped), each a pair at x ± dx
        Assert.Equal([45, 55, 46, 54, 47, 53, 48, 52, 49, 51, 50, 50], lines.Select(l => l.Points[0].X));
        Assert.Equal(["#443929", "#5a4c37", "#715f45", "#877253", "#b4986e", "#cbab7c"],
            lines.Where((_, i) => i % 2 == 0).Select(l => l.Colour.ToString()));
        Assert.All(lines, l => Assert.Equal((20, 49), (l.Points[0].Y, l.Points[1].Y)));
    }

    [Fact]
    public void Tube3D_CapsTheCaseMouthAndHeadInTheHalfShade()
    {
        var marks = CartridgeEffects.Paint(Picture(Tube(20, 30, 5)), Case, Projectile, White, glow: false, width: 200);
        var caps = marks.Where(m => m.Kind == MarkKind.Line && m.Points[0].Y == m.Points[1].Y).ToList();
        Assert.Equal([(45.0, 20.0, 55.0), (45.0, 49.0, 55.0)], caps.Select(c => (c.Points[0].X, c.Points[0].Y, c.Points[1].X)));
        Assert.All(caps, c => Assert.Equal(Rgb.Parse("#715f45"), c.Colour));
    }

    [Fact]
    public void ACapIsOnlyWhereTheRadiusSteps()
    {
        var marks = CartridgeEffects.Paint(Picture(Tube(20, 10, 5), Tube(30, 10, 5), Tube(40, 10, 7)), Case, Projectile,
            White, glow: false, width: 200);
        var caps = marks.Where(m => m.Kind == MarkKind.Line && m.Points[0].Y == m.Points[1].Y).Select(c => c.Points[0].Y);
        Assert.Equal([20.0, 39.0, 40.0, 49.0], caps);
    }

    [Fact]
    public void ShotShell_HullInTheShotColour_HeadTubeWithoutBottomCap()
    {
        var shot = Rgb.Parse("#2428db");
        var hull = new CartridgePart("hull", PartRole.CaseShot, 10, 20, 5, 5, []);
        var head = new CartridgePart("head", PartRole.Case, 20, 30, 5, 5, []);
        var rim = new CartridgePart("rim", PartRole.Case, 30, 33, 7, 7, []);
        var marks = CartridgeEffects.Paint(Picture(hull, head, rim), Case, Projectile, White, glow: false, width: 200,
            shotColour: shot);
        var hullLines = marks.Where(m => m.Kind == MarkKind.Line && m.Points[1].Y <= 20 && m.Points[0].Y != m.Points[1].Y);
        Assert.Contains(hullLines, l => l.Colour == CartridgeEffects.Shade(shot, 30, 100));
        // GRT's head tube: tube(…, topCap = true, bottomCap = !shot); the hull above has the same radius
        var caps = marks.Where(m => m.Kind == MarkKind.Line && m.Points[0].Y == m.Points[1].Y).Select(c => c.Points[0].Y);
        Assert.DoesNotContain(29.0, caps);
        Assert.Contains(20.0, caps);
    }

    [Fact]
    public void Cone3D_DrawsSlantedLinesBetweenTheTwoRadii()
    {
        var cone = new CartridgePart("shoulder", PartRole.Case, 20, 30, 3, 6, []);
        var marks = CartridgeEffects.Paint(Picture(cone), Case, Projectile, White, glow: false, width: 200);
        var first = marks.First(m => m.Kind == MarkKind.Line && m.Points[0].Y != m.Points[1].Y);
        Assert.Equal((new Pt(47, 20), new Pt(44, 29)), (first.Points[0], first.Points[1]));
        Assert.Equal(Rgb.Parse("#443929"), first.Colour);
        var bottomCap = marks.Last();
        Assert.Equal((new Pt(44, 30), new Pt(56, 30)), (bottomCap.Points[0], bottomCap.Points[1]));
    }

    [Fact]
    public void Projectile3D_FillsShrinkingOvalsClippedAtTheMouthThenACaseColouredBaseLine()
    {
        var bullet = new CartridgePart("projectile", PartRole.Projectile, 20, 32, 0, 4, []);
        var marks = CartridgeEffects.Paint(Picture(bullet), Case, Projectile, White, glow: false, width: 200);
        var ovals = marks.Where(m => m.Kind == MarkKind.Oval).ToList();
        Assert.Equal([8.0, 6, 4, 2], ovals.Select(o => o.Bounds.W));
        Assert.All(ovals, o => Assert.Equal((20, 24), (o.Bounds.Y, o.Bounds.H)));
        Assert.All(ovals, o => Assert.Equal(new Box(0, 10, 200, 22), o.Clip));
        Assert.Equal(CartridgeEffects.Shade(Projectile, 30, 100), ovals[0].Colour);
        var baseLine = marks.Last();
        Assert.Equal((MarkKind.Line, Case, new Pt(46, 31), new Pt(53, 31)),
            (baseLine.Kind, baseLine.Colour, baseLine.Points[0], baseLine.Points[1]));
    }

    [Fact]
    public void Glow_PaintsRingsBeforeTheBody()
    {
        var marks = CartridgeEffects.Paint(Picture(Tube(20, 30, 5)), Case, Projectile, White, glow: true, width: 200);
        var rings = marks.TakeWhile(m => m.Kind == MarkKind.RoundRect).ToList();
        Assert.Equal(22, rings.Count);
        // t = .9: R = 14, a rounded rect from x − R, 2R + 1 wide, len + 10t high, top edge fixed
        Assert.Equal(new Box(36, 20, 29, 39), rings[0].Bounds);
        Assert.Equal(Rgb.Parse("#f2f2f2"), rings[0].Colour);
        Assert.Equal(MarkKind.Line, marks[22].Kind);
    }

    [Fact]
    public void ConeGlow_IsATrapezoidGrowingSideways()
    {
        var cone = new CartridgePart("shoulder", PartRole.Case, 20, 30, 3, 6, []);
        var ring = CartridgeEffects.Paint(Picture(cone), Case, Projectile, White, glow: true, width: 200)[0];
        Assert.Equal(MarkKind.Polygon, ring.Kind);
        // R1 = 12, R2 = 15: x = 38, w1 = 25, w2 = 31, h = 9
        Assert.Equal([new Pt(38, 20), new Pt(62, 20), new Pt(65, 28), new Pt(35, 28)], ring.Points);
    }

    [Fact]
    public void ProjectileGlow_IsAnOvalGrowingOnEverySide()
    {
        var bullet = new CartridgePart("projectile", PartRole.Projectile, 20, 32, 0, 4, []);
        var ring = CartridgeEffects.Paint(Picture(bullet), Case, Projectile, White, glow: true, width: 200)[0];
        Assert.Equal((MarkKind.Oval, new Box(37, 11, 26, 42)), (ring.Kind, ring.Bounds));
        Assert.Equal(new Box(0, 10, 200, 22), ring.Clip);
    }

    // A hand-edited column far outside the fit (H2 = 1e6 mm) must not build millions of marks,
    // and a zero/negative radius must not loop forever
    static int CountWithin(CartridgePicture p, bool glow)
    {
        int n = -1;
        var task = Task.Run(() => n = CartridgeEffects.Paint(p, Case, Projectile, White, glow, width: 200).Count);
        Assert.True(task.Wait(TimeSpan.FromSeconds(10)), "Paint did not finish");
        return n;
    }

    [Theory]
    [InlineData("body", PartRole.Case)]
    [InlineData("rim", PartRole.Case)]
    [InlineData("projectile", PartRole.Projectile)]
    public void HugeRadius_MarkCountIsBounded(string name, PartRole role)
    {
        var part = new CartridgePart(name, role, 20, 50, 2e5, 2e5, []);
        Assert.InRange(CountWithin(Picture(part), glow: true), 1, 50_000);
    }

    [Theory]
    [InlineData("body", 0, 0)]
    [InlineData("body", -5, -5)]
    [InlineData("body", -5, 3)]
    [InlineData("rim", -5, -5)]
    [InlineData("rim", 0, 0)]
    public void ZeroOrNegativeRadius_Finishes(string name, double r1, double r2)
    {
        var part = new CartridgePart(name, PartRole.Case, 20, 50, r1, r2, []);
        Assert.InRange(CountWithin(Picture(part), glow: true), 0, 1000);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(1e300)]
    [InlineData(double.PositiveInfinity)]
    public void NonFiniteOrAbsurdRadius_Finishes(double r)
    {
        var part = new CartridgePart("body", PartRole.Case, 20, 50, r, r, []);
        Assert.InRange(CountWithin(Picture(part), glow: false), 0, 50_000);
    }
}
