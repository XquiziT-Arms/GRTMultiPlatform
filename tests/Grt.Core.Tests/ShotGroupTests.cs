// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's Extras ▸ Calculate shot groups: pixel → mm through the two reference
/// points, mm → MIL / MOA, the group statistics of Render_Points_Analyse, scoring and note pragmas. Expected
/// values come from an independent Python run.</summary>
public sealed class ShotGroupTests
{
    static readonly ShotGroupPicture Pic = new("target.png", "png", 1000, 1000, []);

    /// <summary>1000 × 1000 px picture; the reference points 100 px apart are 10 mm: 0.1 mm per pixel.</summary>
    static ShotGroupSheet Sheet(params ShotGroup[] groups) => new("Sheet")
    {
        Picture = Pic,
        Ref1X = 0.1, Ref1Y = 0.2, Ref2X = 0.2, Ref2Y = 0.2,
        RefDistanceMm = 10,
        ShootDistanceM = 100,
        Groups = groups,
    };

    static ShotPoint P(double x, double y) => new(x, y);

    /// <summary>Four hits (500,500) (520,500) (500,530) (470,490) px, a flyer far out and the POA at (500,450).</summary>
    static readonly ShotGroup Group = new("Group 1")
    {
        Points =
        [
            P(0.50, 0.50), P(0.52, 0.50), P(0.70, 0.70) with { Flyer = true }, P(0.50, 0.53),
            P(0.50, 0.45) with { PointOfAim = true }, P(0.47, 0.49),
        ],
    };

    // ---- units -------------------------------------------------------------------------------------------------

    [Fact]
    public void MmPerPixel_RefDistanceOverRefPointSpan()
    {
        Assert.Equal(0.1, Sheet().MmPerPixel, 12);
        // the span is measured in picture pixels: x and y scale by width and height
        var s = Sheet() with { Picture = Pic with { Width = 2000, Height = 500 }, Ref1X = 0, Ref1Y = 0, Ref2X = 0.03, Ref2Y = 0.16 };
        Assert.Equal(10 / Math.Sqrt(60 * 60 + 80 * 80), s.MmPerPixel, 12);
    }

    [Fact]
    public void MmPerPixel_ZeroWithoutPictureReferenceOrSpan()
    {
        Assert.Equal(0, (Sheet() with { Picture = null }).MmPerPixel);
        Assert.Equal(0, (Sheet() with { RefDistanceMm = 0 }).MmPerPixel);
        Assert.Equal(0, (Sheet() with { Ref2X = 0.1 }).MmPerPixel);
    }

    /// <summary>GRT's screenshot: ES "25.76" mm at 100 m → 0.258 MIL, 0.885 MOA; both hold for 25.750..25.757 mm (true MOA
    /// 3.4377467707849 per MIL).</summary>
    [Fact]
    public void MilAndMoa_AsGrtsScreenshot()
    {
        Assert.Equal(0.2576, ShotGroupUnits.Mil(25.76, 100), 12);
        Assert.Equal(0.2576 * 3.4377467707849, ShotGroupUnits.Moa(25.76, 100), 12);
        Assert.Equal("0.258 MIL", ShotGroupUnits.MilText(25.755, 100));
        Assert.Equal("0.885 MOA", ShotGroupUnits.MoaText(25.755, 100));
        Assert.Equal(0, ShotGroupUnits.Mil(25.76, 0));
    }

    // ---- statistics ----------------------------------------------------------------------------------------------

    [Fact]
    public void Stats_AsSection44_FlyerAndPoaLeftOut()
    {
        var st = ShotGroupStats.Of(Sheet(Group), Group)!;
        Assert.Equal(4, st.Count);
        Assert.Equal(501.2285805517231, st.CenterX, 9);
        Assert.Equal(505.27289454489306, st.CenterY, 9);
        Assert.Equal(1.2229418937131467, st.SdMm, 9);
        Assert.Equal(5.099019513592785, st.EsMm, 9);
        Assert.Equal(2.0, st.MinMm, 9);
        Assert.Equal(3.6444747415375254, st.MeanMm, 9);
        Assert.Equal(5.0, st.WidthMm, 9);
        Assert.Equal(4.0, st.HeightMm, 9);
        Assert.Equal(0.12285805517230984, st.PoaHorizontalMm!.Value, 9);
        Assert.Equal(5.527289454489306, st.PoaVerticalMm!.Value, 9);
        Assert.Equal(2.1108239355958087, st.MeanRadiusPx * 0.1, 9);
        // the ES pair: (520,500) and (470,490)
        Assert.Equal((1, 3), (st.EsA, st.EsB));
    }

    [Fact]
    public void Stats_WithoutReference_PixelsOnly()
    {
        var st = ShotGroupStats.Of(Sheet(Group) with { RefDistanceMm = 0 }, Group)!;
        Assert.Equal(51.0, st.EsPx, 1);
        Assert.Equal(0, st.EsMm);
        Assert.Null(st.PoaHorizontalMm is { } h && h != 0 ? h : null);
    }

    [Fact]
    public void Stats_OneHit_IsTheCentre_NoSpread()
    {
        var g = new ShotGroup("g") { Points = [P(0.3, 0.4)] };
        var st = ShotGroupStats.Of(Sheet(g), g)!;
        Assert.Equal((300.0, 400.0), (st.CenterX, st.CenterY));
        Assert.Equal((0.0, 0.0, 0.0, 0.0), (st.SdMm, st.EsMm, st.MinMm, st.MeanMm));
    }

    [Fact]
    public void Stats_AllOnOnePoint_CentreThere()
    {
        var g = new ShotGroup("g") { Points = [P(0.3, 0.4), P(0.3, 0.4), P(0.3, 0.4)] };
        var st = ShotGroupStats.Of(Sheet(g), g)!;
        Assert.Equal(300.0, st.CenterX, 9);
        Assert.Equal(400.0, st.CenterY, 9);
        Assert.Equal(0, st.SdMm);
    }

    [Fact]
    public void Stats_NullWithoutHitsOrPicture()
    {
        var onlyFlyer = new ShotGroup("g") { Points = [P(0.3, 0.4) with { Flyer = true }, P(0.5, 0.5) with { PointOfAim = true }] };
        Assert.Null(ShotGroupStats.Of(Sheet(onlyFlyer), onlyFlyer));
        Assert.Null(ShotGroupStats.Of(Sheet(Group) with { Picture = null }, Group));
    }

    [Fact]
    public void Stats_NoPoa_NoDeviation()
    {
        var g = Group with { Points = Group.Points.Where(p => !p.PointOfAim).ToList() };
        var st = ShotGroupStats.Of(Sheet(g), g)!;
        Assert.Null(st.PoaHorizontalMm);
        Assert.Null(st.PoaVerticalMm);
    }

    // ---- scoring ---------------------------------------------------------------------------------------------------

    /// <summary>ComputeScore: Val(score) ≥ 1 adds to total and 10 to max; "10X" also counts an X; "0 (miss)" and "no
    /// scoring" count nothing; flyers count (ComputeScore does not look at the flag) — GRT's behaviour, kept.</summary>
    [Fact]
    public void Score_AsComputeScore()
    {
        var g = new ShotGroup("g")
        {
            Points =
            [
                P(0, 0) with { Score = "10X" }, P(0, 0) with { Score = "9" }, P(0, 0) with { Score = "0" },
                P(0, 0), P(0, 0) with { Score = "10" }, P(0, 0) with { Score = "7", Flyer = true },
            ],
        };
        Assert.Equal(new ShotGroupScore(36, 40, 1), ShotGroupScore.Of(g));
        Assert.Equal(new ShotGroupScore(36, 40, 1), ShotGroupScore.Of(g));
        Assert.False(ShotGroupScore.Of(new ShotGroup("e")).Any);
    }

    // ---- notes -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Pragmas_GroupValues()
    {
        var s = Sheet(Group);
        var st = ShotGroupStats.Of(s, Group);
        Assert.Equal("Group 1 @ 100 m: ES 5.10 mm 0.175 MOA 0.051 MIL, SD 1.22 mm",
            ShotGroupStats.Pragmas("~~Group.Name~~ @ ~~Group.Distance~~: ES ~~Group.ES~~ ~~Group.ESMOA~~ ~~Group.ESMIL~~, SD ~~Group.SD~~", s, Group, st));
        Assert.Equal("W 5.00 mm H 4.00 mm min 2.00 mm mean 3.64 mm",
            ShotGroupStats.Pragmas("W ~~Group.Width~~ H ~~Group.Height~~ min ~~Group.Minimum~~ mean ~~Group.Mean~~", s, Group, st));
        Assert.Equal("ES - ~~Other~~", ShotGroupStats.Pragmas("ES ~~Group.ES~~ ~~Other~~", s, Group, null));
    }

    [Fact]
    public void Pragmas_Listed()
    {
        Assert.Contains("~~Group.Name~~", ShotGroupStats.PragmaNames);
        Assert.Contains("~~Group.SDMIL~~", ShotGroupStats.PragmaNames);
    }

    // ---- per-group reference ----------------------------------------------------------------------------

    /// <summary>A group with its own reference uses its own scale; one without falls back to the sheet's.</summary>
    [Fact]
    public void GroupReference_OwnScale_ElseTheSheets()
    {
        var own = Group with { Reference = new ShotReference(0.1, 0.2, 0.3, 0.2, 10) };   // 200 px → 0.05 mm/px
        var s = Sheet(own, Group);
        Assert.Equal(0.05, s.MmPerPixelOf(own), 12);
        Assert.Equal(0.1, s.MmPerPixelOf(Group), 12);
        Assert.Equal(0.1, s.MmPerPixelOf(null), 12);
        Assert.Equal(0.05, ShotGroupStats.Of(s, own)!.MmPerPixel, 12);
        Assert.Equal(0.1, ShotGroupStats.Of(s, Group)!.MmPerPixel, 12);
    }

    /// <summary>Setting a group's reference leaves the others; the first group's is also the sheet's (GRT reads that).</summary>
    /// <summary>A saved group with a blank scale of its own (added before the reference was set) measures with the
    /// sheet's.</summary>
    [Fact]
    public void ReferenceOf_BlankGroupReference_IsTheSheets()
    {
        var s = new ShotGroupSheet("s") { Ref1X = 0.1, Ref1Y = 0.2, Ref2X = 0.3, Ref2Y = 0.2, RefDistanceMm = 25 };
        var blank = new ShotGroup("b") { Reference = new ShotReference(0, 0, 0, 0, 0) };
        Assert.Equal(s.Reference, s.ReferenceOf(blank));
    }

    [Fact]
    public void WithReference_SetsTheGroup_FirstGroupAlsoTheSheet()
    {
        var s = Sheet(Group, Group with { Name = "B" });
        var r = new ShotReference(0, 0, 0.5, 0, 50);
        var b = s.WithReference(1, r);
        Assert.Equal(r, b.Groups[1].Reference);
        Assert.Equal(0.1, b.MmPerPixelOf(b.Groups[0]), 12);
        Assert.Equal(s.Reference, b.Reference);
        var a = s.WithReference(0, r);
        Assert.Equal(r, a.Groups[0].Reference);
        Assert.Equal(r, a.Reference);
        Assert.Equal(0.1, a.MmPerPixelOf(a.Groups[1]), 12);
    }
}
