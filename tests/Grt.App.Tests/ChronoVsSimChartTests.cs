// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Grt.App.ViewModels;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Chrono vs Sim chart's geometry: x = charge, y = V₀, both series on the one axis.</summary>
public class ChronoVsSimChartTests
{
    static readonly ChronoVsSimPoint[] Pts =
    [
        new("A", 40.0, 2700, 2650),
        new("B", 40.5, 2750, null),
        new("C", 41.0, 2800, 2790),
    ];

    [Fact]
    public void Empty_WithoutPoints()
    {
        Assert.True(ChronoVsSimChartLayout.Of([], new Size(600, 400)).IsEmpty);
    }

    [Fact]
    public void BothSeries_OnOneAxis_LowChargeLeft_HighVelocityUp()
    {
        var l = ChronoVsSimChartLayout.Of(Pts, new Size(600, 400));
        Assert.False(l.IsEmpty);
        Assert.Equal(3, l.Measured.Count);
        Assert.Equal(2, l.Sim.Count);   // B has no sim
        Assert.True(l.Measured[0].X < l.Measured[2].X);
        Assert.True(l.Measured[0].Y > l.Measured[2].Y);
        Assert.True(l.Sim[0].Y > l.Measured[0].Y);   // 2650 below 2700
        Assert.All(l.Measured.Concat(l.Sim), p => Assert.True(l.Plot.Contains(p)));
        Assert.True(l.Y.Min < 2650 && l.Y.Max > 2800);
    }

    [Fact]
    public void HitTest_NearestPointWithinReach()
    {
        var l = ChronoVsSimChartLayout.Of(Pts, new Size(600, 400));
        Assert.Equal(1, l.HitTest(l.Measured[1] + new Vector(3, 3)));
        Assert.Equal(0, l.HitTest(l.Sim[0] + new Vector(-2, 1)));
        Assert.Equal(-1, l.HitTest(new Point(l.Plot.X + 1, l.Plot.Y + 1)));
    }

    /// <summary>Hovering a sim dot anchors the readout at that dot, not at the measured one of the same charge.</summary>
    [Fact]
    public void Hit_SaysWhichSeries_AnchorIsTheHoveredDot()
    {
        var l = ChronoVsSimChartLayout.Of(Pts, new Size(600, 400));
        var sim = l.Hit(l.Sim[1] + new Vector(1, -1));
        Assert.Equal((2, true), sim);
        Assert.Equal(l.Sim[1], l.Anchor(sim.Index, sim.Sim));
        var measured = l.Hit(l.Measured[2]);
        Assert.Equal((2, false), measured);
        Assert.Equal(l.Measured[2], l.Anchor(measured.Index, measured.Sim));
        Assert.Equal((-1, false), l.Hit(new Point(l.Plot.X + 1, l.Plot.Y + 1)));
    }

    /// <summary>The readout box stays inside the control, even wider than the plot (a long name, a narrow window).</summary>
    [Theory]
    [InlineData(200, 150, 180, 60)]   // wider than the 116 px plot
    [InlineData(600, 400, 150, 60)]   // the right-most point
    [InlineData(600, 400, 700, 60)]   // wider than the control: starts at its left edge
    public void ReadoutBox_StaysInsideTheControl(double cw, double ch, double w, double h)
    {
        var size = new Size(cw, ch);
        var l = ChronoVsSimChartLayout.Of(Pts, size);
        foreach (var at in l.Measured.Concat(l.Sim))
        {
            var box = l.ReadoutBox(at, new Size(w, h), size);
            Assert.Equal((w, h), (box.Width, box.Height));
            Assert.True(box.X >= 0 && box.Y >= 0, $"{box}");
            if (w <= cw) Assert.True(box.Right <= cw, $"{box}");
            else Assert.Equal(0, box.X);
        }
    }

    /// <summary>The readout's difference is rounded before its sign is chosen; no "+0.0" or "-0.0".</summary>
    [Fact]
    public void Signed_RoundsFirst()
    {
        Assert.Equal("0.0", ChronoVsSimChart.Signed(0.04));
        Assert.Equal("0.0", ChronoVsSimChart.Signed(-0.04));
        Assert.Equal("+0.1", ChronoVsSimChart.Signed(0.06));
        Assert.Equal("-1.3", ChronoVsSimChart.Signed(-1.26));
        Assert.Equal("+12.0", ChronoVsSimChart.Signed(12));
    }
}
