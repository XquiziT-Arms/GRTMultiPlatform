// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.App.Views;
using ScottPlot;
using Xunit;

namespace Grt.App.Tests;

/// <summary>ResultsChartLayout says what ChartPainter puts on its plot: the axis ranges match
/// ScottPlot's after the Draw, the lines match the plot's scatters, and the frame matches the render.</summary>
[Collection("IconSet")]
public sealed class ResultsChartLayoutTests
{
    static void Equal(ResultsChartRange? expected, IAxis axis, string what)
    {
        if (expected is not { } r) return;
        Assert.True(r.Min == axis.Min && r.Max == axis.Max, $"{what}: layout {r.Min}…{r.Max}, plot {axis.Min}…{axis.Max}");
    }

    [SampleAvaloniaFact]
    public void Ranges_AreTheOnesScottPlotGives()
    {
        foreach (var c in ResultsChartCases.All())
        {
            using var plot = new Plot();
            var painter = new ChartPainter(plot) { TextScale = c.TextScale, Colors = c.Colors };
            painter.Draw(c.Source, c.Width, c.Height);
            var l = painter.Layout!;
            Equal(l.X, plot.Axes.Bottom, c.Name + " x");
            Equal(l.Pressure, plot.Axes.Left, c.Name + " pressure");
            Equal(l.Velocity, plot.Axes.Right, c.Name + " velocity");
            Equal(l.Energy, plot.Axes.GetYAxes().Last(), c.Name + " energy");
            Assert.Equal(c.Source.Curves.Count + c.Source.Traces.Count > 0, l.HasData);
            var scatters = plot.GetPlottables<ScottPlot.Plottables.Scatter>().ToList();
            Assert.Equal(l.Lines.Count, scatters.Count);
            Assert.Equal(plot.Axes.Top.MinimumSize, (float)l.TopMargin);
        }
    }

    [SampleAvaloniaFact]
    public void Frame_IsTheRendersDataArea()
    {
        var c = ResultsChartCases.All().First(k => k.Source.Markers.Count > 0 && k.Width == 800);
        using var plot = new Plot();
        new ChartPainter(plot) { TextScale = c.TextScale, Colors = c.Colors }.Draw(c.Source, c.Width, c.Height);
        plot.GetImage(c.Width, c.Height).Dispose();
        var rect = plot.RenderManager.LastRender.DataRect;
        var f = ChartPainter.Frame(c.Source, c.Width, c.Height, c.TextScale, c.Colors)!;
        Assert.Equal(rect.Left, f.Left, 3);
        Assert.Equal(rect.Top, f.Top, 3);
        Assert.Equal(rect.Right, f.Right, 3);
        Assert.Equal(rect.Bottom, f.Bottom, 3);
        Assert.Equal(plot.Axes.Bottom.TickGenerator.Ticks.Where(t => t.IsMajor).Select(t => t.Label), f.XTicks.Select(t => t.Label));
        Assert.True(f.PressureTicks.Count >= 2 && f.VelocityTicks.Count >= 2);
        Assert.True(f.LeftWidth > 0 && f.RightWidth > 0 && f.BottomHeight > 0);
    }

    [Fact]
    public void LabelRows_AndBandSides_AreChartViews()
    {
        var marks = new List<(double, string)> { (0.1, "Burnout"), (0.12, "Muzzle"), (0.5, "x") };
        Assert.Equal(ChartView.LabelRows(marks, 0, 1, 600), ResultsChartLayout.LabelRows(marks, 0, 1, 600));
        var (rows, top) = ResultsChartLayout.MarkerRows(marks, new ResultsChartRange(0, 1), 790, 1);
        Assert.Equal(new[] { 0, 1, 0 }, rows);
        Assert.Equal(2 * ResultsChartLayout.RowPx + 4, top);
        Assert.Equal((Array.Empty<int>(), 0.0), ResultsChartLayout.MarkerRows([], null, 800, 1));
    }

    [Fact]
    public void TraceColors_AreTheFilesOrTheChartsInTurn()
    {
        var x = new[] { 0.0, 1, 2 };
        var src = new ResultsChartCases.Source
        {
            Traces = [new(x, x, false, "#123456", false), new(x, x, true, "nope", false), new(x, x, false, null, false)],
        };
        var l = ResultsChartLayout.Of(src, 800, 400);
        Assert.Equal(new[] { "#123456", ResultsChartLayout.TraceColors[1], ResultsChartLayout.TraceColors[2] }, l.Lines.Select(k => k.Hex));
        Assert.Equal(new float[] { 1, 3, 1 }, l.Lines.Select(k => k.Width));
    }
}
