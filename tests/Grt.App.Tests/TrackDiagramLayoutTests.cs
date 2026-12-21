// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The LabRadar tracking diagram's geometry (Layout).</summary>
public class TrackDiagramLayoutTests
{
    // 7 px per character, 14 px lines: margins left/right 45 ("00000" + 10), top/bottom round(14 × 1.45) = 20
    static Size Measure(string s) => new(7 * s.Length, 14);
    static readonly Size Size = new(590, 340);   // plot (45, 20, 500, 300)

    static readonly TrackPoint[] A = [new(0, 800, 0), new(10, 790, 10), new(20, 780, 20)];
    static readonly TrackPoint[] B = [new(0, 810, 0), new(25, 770, 30)];

    static TrackDiagramPicture P(int highlight = -1, string menuValue = "", string menuUnit = "meter", UnitDef? velocity = null,
        params TrackPoint[][] tracks) =>
        new(tracks.Length == 0 ? new[] { A, B } : tracks, highlight, velocity ?? UnitCatalog.MetrePerSecond, menuValue, menuUnit);

    static TrackDiagramLayout L(TrackDiagramPicture p, Size? size = null) => TrackDiagramLayout.Of(p, size ?? Size, Measure);

    [Fact]
    public void Margins_FromTheTextSize() => Assert.Equal(new Rect(45, 20, 500, 300), L(P()).Plot);

    [Fact]
    public void Ranges_OverAllShots()
    {
        var l = L(P());
        Assert.Equal((25.0, 810.0, 30.0, 770.0), (l.MaxTime, l.MaxVelo, l.MaxDist, l.MinVelo));
    }

    [Fact]
    public void Velocity_Step5_SnappedOutward()
    {
        var l = L(P());
        Assert.Equal((5.0, 765.0, 815.0), (l.VelocityStep, l.YMin, l.YMax));
        Assert.Equal(Enumerable.Range(0, 11).Select(i => 765.0 + 5 * i), l.VelocityTicks.Select(t => t.Value));
        Assert.Equal(320, l.VelocityTicks[0].At, 6);
        Assert.Equal(20, l.VelocityTicks[^1].At, 6);
        Assert.Equal("765", l.VelocityTicks[0].Label);
    }

    [Fact]
    public void Velocity_StepGrowsBy5_UntilAtMost8Steps()
    {
        var l = L(P(tracks: [[new(0, 900, 0), new(1, 700, 1)]]));
        Assert.Equal((25.0, 675.0, 925.0), (l.VelocityStep, l.YMin, l.YMax));
    }

    [Fact]
    public void Velocity_EndsSnapToTheStep()
    {
        var l = L(P(tracks: [[new(0, 812, 0), new(1, 793, 1)]]));
        Assert.Equal((785.0, 820.0), (l.YMin, l.YMax));
    }

    [Fact]
    public void Velocity_LabelsInTheDisplayUnit() =>
        Assert.Equal("2510", L(P(velocity: UnitCatalog.FootPerSecond)).VelocityTicks[0].Label);

    [Fact]
    public void Time_TicksEvenlySpaced_PlotWidthOver100()
    {
        var l = L(P());
        Assert.Equal([0.0, 5, 10, 15, 20, 25], l.TimeTicks.Select(t => t.Value));
        Assert.Equal([45.0, 145, 245, 345, 445, 545], l.TimeTicks.Select(t => Math.Round(t.At, 6)));
        Assert.Equal("12.5 ms", L(P(tracks: [[new(0, 800, 0), new(25, 790, 10)]]), new Size(290, 340)).TimeTicks[1].Label);
    }

    [Fact]
    public void Distance_Step2Point5_LastLabelPastTheEdgeSkipped()
    {
        var l = L(P());
        Assert.Equal(2.5, l.DistanceStep);
        Assert.Equal(13, l.DistanceTicks.Count);
        Assert.Equal(45 + 500 / 30.0 * 2.5, l.DistanceTicks[1].At, 6);
        Assert.Equal("2.5 m", l.DistanceTicks[1].Label);
        Assert.Equal("", l.DistanceTicks[^1].Label);   // 30 m at the plot's right edge would overflow it
    }

    [Fact]
    public void Distance_StepGrowsBy2Point5_UntilAtMost12Steps() =>
        Assert.Equal(10, L(P(tracks: [[new(0, 800, 0), new(1, 790, 100)]])).DistanceStep);

    [Fact]
    public void Distance_StepsInTheSeriesUnit()
    {
        var l = L(P(menuUnit: "yard"));   // 30 m = 32.8 yd: 13 steps of 2.5 yd are too many, so 5 yd (in m it stays 2.5)
        var t = l.DistanceTicks[1];
        Assert.Equal(("5 yd", 5 * 0.9144), (t.Label, t.Value));
        Assert.Equal(45 + 500 / 30.0 * 5 * 0.9144, t.At, 6);
    }

    [Fact]
    public void Curves_TimeAcross_VelocityUp_HighlightLast()
    {
        var l = L(P(highlight: 0));
        Assert.Equal([1, 0], l.Curves.Select(c => c.Shot));
        Assert.Equal((false, true), (l.Curves[0].Highlight, l.Curves[1].Highlight));
        Assert.Equal(new Point(245, 170), l.Curves[1].Points[1]);
        Assert.Equal([0, 1], L(P()).Curves.Select(c => c.Shot));
    }

    [Fact]
    public void Marker_AtTheMenuValuesDistance()
    {
        var m = L(P(menuValue: "V20", menuUnit: "yard")).Marker!;
        Assert.Equal(45 + 500 / 30.0 * 18.288, m.X, 6);
        Assert.Equal("V20", m.Label);
        Assert.Equal(45 + 500 / 30.0 * 20, L(P(menuValue: "V20")).Marker!.X, 6);
    }

    [Theory]
    [InlineData("")]
    [InlineData("V0")]
    [InlineData("V")]
    [InlineData("Vx")]
    public void Marker_NoneWithoutADistance(string menuValue) => Assert.Null(L(P(menuValue: menuValue)).Marker);

    [Fact]
    public void Marker_NoneWithoutDistances() =>
        Assert.Null(L(P(menuValue: "V20", tracks: [[new(0, 800, 0), new(1, 790, 0)]])).Marker);

    public static TheoryData<TrackPoint[][]> Degenerate => new()
    {
        Array.Empty<TrackPoint[]>(),
        new[] { Array.Empty<TrackPoint>() },
        new[] { new TrackPoint[] { new(1, 800, 2) } },
        new[] { new TrackPoint[] { new(0, 800, 0), new(0, 790, 1) } },
        new[] { new TrackPoint[] { new(0, 800, 0), new(1, 790, 0) } },
        new[] { new TrackPoint[] { new(0, 800, 0), new(1, 800, 1) } },
        new[] { new TrackPoint[] { new(0, 0, 0) } },
        new[] { new TrackPoint[] { new(0, 800, 0), new(1e-12, 800 + 1e-9, 1e-12) } },
        new[] { new TrackPoint[] { new(0, 1e9, 0), new(1e6, -1e9, 1e9) } },
        new[] { new TrackPoint[] { new(0, 800, 0), new(double.NaN, double.NaN, double.NaN), new(1, 790, 1) } },
        new[] { new TrackPoint[] { new(0, 800, 0), new(double.PositiveInfinity, double.NegativeInfinity, double.PositiveInfinity), new(1, 790, 1) } },
    };

    [Theory]
    [MemberData(nameof(Degenerate))]
    public void DegenerateInput_FiniteGeometry(TrackPoint[][] tracks)
    {
        var p = new TrackDiagramPicture(tracks, 0, UnitCatalog.MetrePerSecond, "V20", "meter");
        foreach (var size in new[] { Size, new Size(0, 0), new Size(10, 10) })
        {
            var l = L(p, size);
            Assert.True(l.YMax > l.YMin);
            Assert.All(l.Curves.SelectMany(c => c.Points), pt => Assert.True(double.IsFinite(pt.X) && double.IsFinite(pt.Y)));
            Assert.All(l.TimeTicks.Concat(l.VelocityTicks).Concat(l.DistanceTicks), t => Assert.True(double.IsFinite(t.At)));
            Assert.True(l.Marker is null || double.IsFinite(l.Marker.X));
            _ = l.Nearest(new Point(100, 100));
            for (var s = 0; s < tracks.Length; s++) Assert.All(l.DistanceLabels(s), x => Assert.True(double.IsFinite(x.At.X)));
        }
    }

    [Fact]
    public void Empty_NoCurves() => Assert.True(L(P(tracks: [[]])).IsEmpty);

    [Fact]
    public void Nearest_TheClosestPointOfAnyShot()
    {
        var l = L(P());
        Assert.Equal(new TrackHit(0, 1, new Point(245, 170)), l.Nearest(new Point(250, 175)));
        Assert.Equal((1, 1), l.Nearest(new Point(540, 318)) is { } h ? (h.Shot, h.Point) : (-1, -1));
        Assert.Null(l.Nearest(new Point(10, 10)));   // off the plot
        Assert.Null(L(P(tracks: [[]])).Nearest(new Point(250, 175)));
    }

    [Fact]
    public void Readout_TimeVelocityDistance_BoxAtTheTopLeft()
    {
        var r = L(P(menuUnit: "yard", velocity: UnitCatalog.FootPerSecond)).Readout(new TrackHit(0, 1, new Point(245, 170)));
        Assert.Equal(["10.00 ms", "2591.9 ft/s", "10.94 yd"], r.Lines);
        Assert.Equal(new Rect(63, 38, 11 * 7 + 16, 3 * 14 + 16), r.Box);
    }

    [Fact]
    public void DistanceLabels_FirstLastAndEvery10Crossed()
    {
        TrackPoint[] t = [new(0, 800, 0), new(1, 799, 4), new(2, 798, 9), new(3, 797, 11), new(4, 796, 19), new(5, 795, 21), new(6, 794, 25)];
        var l = L(P(tracks: [t]));
        var labels = l.DistanceLabels(0);
        Assert.Equal(["0 m", "10 m", "20 m", "25 m"], labels.Select(x => x.Text));
        Assert.Equal(l.Curves[0].Points[3], labels[1].At);
    }

    [Fact]
    public void DistanceLabels_InTheSeriesUnit()
    {
        TrackPoint[] t = [new(0, 800, 0), new(1, 799, 9.5)];   // 9.5 m = 10.39 yd: crossed and last
        Assert.Equal(["0 yd", "10 yd"], L(P(menuUnit: "yard", tracks: [t])).DistanceLabels(0).Select(x => x.Text));
    }

    [Fact]
    public void DistanceLabels_NoSuchShot_None() => Assert.Empty(L(P()).DistanceLabels(5));

    [Fact]
    public void Picture_EqualByContent()
    {
        TrackDiagramPicture Make() => new([[new(0, 800, 0)]], 0, UnitCatalog.MetrePerSecond, "V20", "yard");
        Assert.Equal(Make(), Make());
        Assert.Equal(Make().GetHashCode(), Make().GetHashCode());
        Assert.NotEqual(Make(), Make() with { Tracks = [[new(0, 801, 0)]] });
        Assert.NotEqual(Make(), Make() with { Highlight = 1 });
    }

    // Runs off the test thread so a layout that never finishes fails instead of hanging the run.
    static TrackDiagramLayout Quick(TrackDiagramPicture p)
    {
        var task = Task.Run(() => L(p));
        Assert.True(task.Wait(TimeSpan.FromSeconds(5)), "layout did not finish");
        return task.Result;
    }

    [Fact]
    public void HugeVelocity_StepsInClosedForm()
    {
        var l = Quick(P(tracks: [[new(0, 1e12, 0), new(1, 800, 1)]]));
        Assert.InRange(l.VelocityTicks.Count, 2, 12);
        Assert.True(double.IsFinite(l.YMin) && double.IsFinite(l.YMax));
    }

    [Fact]
    public void HugeDistance_StepsInClosedForm()
    {
        var l = Quick(P(tracks: [[new(0, 800, 0), new(1, 790, 1e12)]]));
        Assert.InRange(l.DistanceTicks.Count, 2, 14);
    }

    [Theory]
    [InlineData(double.PositiveInfinity, 0)]
    [InlineData(double.NaN, 0)]
    [InlineData(800, double.PositiveInfinity)]
    [InlineData(800, double.NaN)]
    [InlineData(1e308, 0)]
    [InlineData(1e20, 0)]
    [InlineData(1e50, 0)]
    [InlineData(800, 1e20)]
    [InlineData(800, 1e50)]
    public void NonFiniteValues_DrawnAsEmpty(double velo, double dist)
    {
        var l = Quick(P(menuValue: "V20", tracks: [[new(0, 800, 0), new(1, velo, dist)]]));
        Assert.All(l.VelocityTicks, t => Assert.True(double.IsFinite(t.At) && double.IsFinite(t.Value)));
        Assert.All(l.DistanceTicks, t => Assert.True(double.IsFinite(t.At)));
        Assert.All(l.Curves.SelectMany(c => c.Points), pt => Assert.True(double.IsFinite(pt.X) && double.IsFinite(pt.Y)));
        if (!double.IsFinite(velo) || !double.IsFinite(dist))
        {
            Assert.True(l.IsEmpty);
            Assert.Empty(l.Curves);
            Assert.Null(l.Marker);
        }
    }

    [Theory]
    [InlineData(1e18)]
    [InlineData(1e20)]
    [InlineData(1e50)]
    [InlineData(1e99)]
    public async Task StepFor_BeyondDoublePrecision_Finishes(double range)
    {
        // a TimeoutException means StepFor did not finish
        var step = await Task.Run(() => TrackDiagramLayout.StepFor(range, 5, 8))
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(double.IsFinite(step) && step > 0);
        Assert.True(range / step <= 8 * (1 + 1e-12));
    }

    [Fact]
    public void Steps_SameAsTheOldLoop_ForNormalRanges()
    {
        for (var range = 0.0; range <= 3000; range += 0.37)
        {
            var step = 5.0;
            while ((500 + range - 500) / step > 8) step += 5;
            var l = L(P(tracks: [[new(0, 500 + range, 0), new(1, 500, 1)]]));
            Assert.Equal(step, l.VelocityStep);
        }
        for (var dist = 0.01; dist <= 1000; dist += 0.29)
        {
            var dstep = 2.5;
            while (dist / dstep > 12) dstep += 2.5;
            Assert.Equal(dstep, L(P(tracks: [[new(0, 800, 0), new(1, 790, dist)]])).DistanceStep);
        }
    }
}
