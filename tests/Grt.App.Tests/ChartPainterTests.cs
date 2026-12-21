// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using ChartMarker = Grt.App.ViewModels.ChartMarker;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The results diagram's view after a zoom or pan: a recompute of the same chart keeps it, another load or
/// chart type starts from the whole chart again; Burnout's value stays under its label.</summary>
public class ChartPainterTests
{
    sealed class Source : IChartSource
    {
#pragma warning disable CS0067
        public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067
        public IReadOnlyList<ChartCurve> Curves { get; set; } = [];
        public IReadOnlyList<ChartMarker> Markers { get; set; } = [];
        public IReadOnlyList<ChartBand> Bands => [];
        public ChartAxis Axis { get; set; }
        public string XLabel => Axis == ChartAxis.Time ? "t" : "x";
        public string PressureLabel => "p";
        public string VelocityLabel => "v";
        public string EnergyLabel => "e";
        public UnitSet Units => UnitSet.Metric;
        public void NextLadderRow() { }
    }

    static ChartCurve Curve(double scale) =>
        new("Load", true, [0, 1 * scale, 2 * scale], [100, 3000 * scale, 1500], [10, 500, 800 * scale]);

    static (double, double) X(ScottPlot.Plot plot) => (plot.Axes.Bottom.Min, plot.Axes.Bottom.Max);

    [AvaloniaFact]
    public void Recompute_OfTheSameChart_KeepsTheZoom()
    {
        var source = new Source { Curves = [Curve(1)] };
        var plot = new ScottPlot.Plot();
        var painter = new ChartPainter(plot);
        painter.Draw(source, 800, 400);
        plot.Axes.SetLimitsX(0.5, 1.2);   // the user zooms into the peak
        plot.Axes.SetLimitsY(2000, 3200, plot.Axes.Left);

        source.Curves = [Curve(1.1)];   // the charge changed a little
        painter.Draw(source, 800, 400);
        Assert.Equal((0.5, 1.2), X(plot));
        Assert.Equal((2000.0, 3200.0), (plot.Axes.Left.Min, plot.Axes.Left.Max));
    }

    /// <summary>The chart control renders on Avalonia's render thread, under the plot's Sync lock, while a Curves
    /// change redraws on the UI thread: a redraw must hold the same lock, or the render's auto-scale meets a
    /// half-rebuilt plottable list ("Collection was modified", seen once in ChartViewTests).</summary>
    [AvaloniaFact]
    public void Draw_WhileAnotherThreadRenders_DoesNotBreakTheRender()
    {
        var source = new Source { Curves = [Curve(1), Curve(1.05), Curve(1.1)] };
        var plot = new ScottPlot.Plot();
        var painter = new ChartPainter(plot);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var render = Task.Run(() =>
        {
            using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(400, 200));
            while (!stop.IsCancellationRequested) plot.Render(surface.Canvas, new ScottPlot.PixelRect(0, 400, 200, 0));
        });
        while (!stop.IsCancellationRequested && !render.IsCompleted) painter.Draw(source, 400, 200);
        render.GetAwaiter().GetResult();   // rethrows the render's exception
    }

    /// <summary>Like GRT's, the velocity, energy and pressure axes start at 0, not at AutoScale's negative margin.</summary>
    [AvaloniaFact]
    public void YAxes_StartAtZero()
    {
        var source = new Source { Curves = [Curve(1)] };
        var plot = new ScottPlot.Plot();
        var painter = new ChartPainter(plot);
        painter.Draw(source, 800, 400);
        Assert.Equal((0.0, true), (plot.Axes.Left.Min, plot.Axes.Left.Max > 3000));
        Assert.Equal((0.0, true), (plot.Axes.Right.Min, plot.Axes.Right.Max > 800));
        Assert.Equal(0, painter.Layout!.Velocity!.Value.Min);
        if (painter.Layout.Energy is { } e) Assert.Equal((0.0, e.Min), (plot.Axes.GetYAxes().Last().Min, 0.0));
    }

    [AvaloniaFact]
    public void Recompute_WithoutAZoom_FitsTheNewCurves()
    {
        var source = new Source { Curves = [Curve(1)] };
        var plot = new ScottPlot.Plot();
        var painter = new ChartPainter(plot);
        painter.Draw(source, 800, 400);
        plot.RenderInMemory(800, 400);   // showing it is not a zoom
        source.Curves = [Curve(2)];
        painter.Draw(source, 800, 400);
        Assert.True(plot.Axes.Bottom.Max >= 4);
        Assert.True(plot.Axes.Left.Max >= 6000);
    }

    /// <summary>A new load's chart is shown empty until its data are complete; ScottPlot's render then gives the
    /// empty plot its default −10…10 axes, which is not a zoom: the first curves must be fitted.</summary>
    [AvaloniaFact]
    public void FirstCurves_AfterAnEmptyChartWasShown_AreFitted()
    {
        var source = new Source();
        var plot = new ScottPlot.Plot();
        var painter = new ChartPainter(plot);
        painter.Draw(source, 800, 400);
        plot.RenderInMemory(800, 400);
        source.Curves = [Curve(1)];   // the last required value was entered
        painter.Draw(source, 800, 400);
        Assert.True(plot.Axes.Bottom.Min >= -0.5 && plot.Axes.Bottom.Max >= 2 && plot.Axes.Bottom.Max < 3);
        Assert.True(plot.Axes.Left.Max >= 3000 && plot.Axes.Left.Max < 4000);
        Assert.True(plot.Axes.Right.Max >= 800);
    }

    /// <summary>GRT's x axis runs from 0 to the curves' end (the muzzle: barrel length in p/x, its time in p/t),
    /// so the lines reach the plot's right edge; ScottPlot's auto-scale left a gap on both sides.</summary>
    [AvaloniaFact]
    public void XAxis_RunsFromZeroToTheCurvesEnd_InBothChartTypes()
    {
        foreach (var axis in new[] { ChartAxis.Travel, ChartAxis.Time })
        {
            var ladder = new ChartCurve("Step", false, [0, 1, 2.5], [100, 2800, 1400], [10, 480, 820]);
            var source = new Source { Axis = axis, Curves = [ladder, Curve(1)] };
            var plot = new ScottPlot.Plot();
            new ChartPainter(plot).Draw(source, 800, 400);
            Assert.Equal((0.0, 2.5), X(plot));
            Assert.True(plot.Axes.Left.Max > 3000);   // the vertical axes keep their headroom
        }
    }

    [AvaloniaFact]
    public void AnotherChartType_OrLoad_ShowsTheWholeChart()
    {
        var source = new Source { Curves = [Curve(1)] };
        var plot = new ScottPlot.Plot();
        var painter = new ChartPainter(plot);
        painter.Draw(source, 800, 400);
        var whole = X(plot);

        plot.Axes.SetLimitsX(0.5, 1.2);
        source.Axis = ChartAxis.Time;   // p/x → p/t
        painter.Draw(source, 800, 400);
        Assert.Equal(whole, X(plot));

        plot.Axes.SetLimitsX(0.5, 1.2);
        painter.Draw(new Source { Curves = [Curve(1)], Axis = ChartAxis.Time }, 800, 400);   // another load
        Assert.Equal(whole, X(plot));
    }

    /// <summary>The value is drawn in data space; a drag pan must not leave it behind at the old top.</summary>
    [AvaloniaFact]
    public void BurnoutsValue_StaysAtTheTop_AfterAPan()
    {
        var source = new Source
        {
            Curves = [Curve(1)],
            Markers = [new ChartMarker("Pmax", 1), new ChartMarker("Burnout", 1.5, "1.5000 ms")],
        };
        var plot = new ScottPlot.Plot();
        var painter = new ChartPainter(plot);
        painter.Draw(source, 800, 400);
        plot.Axes.SetLimitsY(-2000, 10000, plot.Axes.Left);   // dragged down and zoomed out
        plot.RenderInMemory(800, 400);
        Assert.Equal(10000, Assert.Single(painter.MarkerValues).Y);
    }
}
