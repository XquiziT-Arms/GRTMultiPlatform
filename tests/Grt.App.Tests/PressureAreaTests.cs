// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;
using ChartMarker = Grt.App.ViewModels.ChartMarker;

namespace Grt.App.Tests;

/// <summary>Gordon's pressure zones behind the curves: the preset's area colors above Pmax, from Pmax −15 % to Pmax
/// and from −25 % to −15 %; none without a max pressure.</summary>
public class PressureAreaTests
{
    sealed class Source : IChartSource
    {
#pragma warning disable CS0067
        public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067
        public IReadOnlyList<ChartCurve> Curves { get; set; } = [new("Load", true, [0, 1, 2], [100, 3000, 1500], [10, 500, 800])];
        public IReadOnlyList<ChartMarker> Markers => [];
        public IReadOnlyList<ChartBand> Bands { get; set; } = ChartSeries.Bands(4000, UnitSet.Metric);
        public ChartAxis Axis { get; set; }
        public string XLabel => "x";
        public string PressureLabel => "p";
        public string VelocityLabel => "v";
        public string EnergyLabel => "e";
        public UnitSet Units => UnitSet.Metric;
        public void NextLadderRow() { }
    }

    [Fact]
    public void Layout_HasThreeAreas_BetweenThePmaxLines()
    {
        var s = new Source();
        var (pmax, m15, m25) = (s.Bands[0].Pressure, s.Bands[1].Pressure, s.Bands[2].Pressure);
        Assert.Equal(
            [
                new ResultsChartArea(pmax, null, ResultsChartRole.AreaPmax),
                new ResultsChartArea(m15, pmax, ResultsChartRole.AreaPmax15),
                new ResultsChartArea(m25, m15, ResultsChartRole.AreaPmax25),
            ], ResultsChartLayout.Of(s, 800, 400).Areas);
    }

    [Fact]
    public void Layout_WithoutAMaxPressure_HasNoAreas() =>
        Assert.Empty(ResultsChartLayout.Of(new Source { Bands = [] }, 800, 400).Areas);

    [Fact]
    public void Palettes_TakeThePresetsAreaColors()
    {
        foreach (var (palette, preset) in new[] { (ChartPainter.Light, PresetColours.Default), (ChartPainter.Dark, PresetColours.DefaultDark) })
        {
            Assert.Equal(ScottPlot.Color.FromHex(preset.Hex("color_diagram_area_pmax")), palette.AreaPmax);
            Assert.Equal(ScottPlot.Color.FromHex(preset.Hex("color_diagram_area_pmax15")), palette.AreaPmax15);
            Assert.Equal(ScottPlot.Color.FromHex(preset.Hex("color_diagram_area_pmax25")), palette.AreaPmax25);
        }
    }

    /// <summary>The drawn pixels: each zone in its color, the plot's background below −25 %, and the zones leave the
    /// axes as they were.</summary>
    [AvaloniaFact]
    public void Draw_FillsTheZones_WithoutChangingTheAxes()
    {
        var colors = ChartPainter.Light with
        {
            AreaPmax = ScottPlot.Color.FromHex("#ff0000"),
            AreaPmax15 = ScottPlot.Color.FromHex("#00ff00"),
            AreaPmax25 = ScottPlot.Color.FromHex("#0000ff"),
        };
        var source = new Source();
        using var plot = new ScottPlot.Plot();
        new ChartPainter(plot) { Colors = colors }.Draw(source, 800, 400);
        using var image = SkiaSharp.SKBitmap.Decode(plot.GetImage(800, 400).GetImageBytes(ScottPlot.ImageFormat.Png));
        var data = plot.RenderManager.LastRender.DataRect;
        int x = (int)data.Right - 3;
        SkiaSharp.SKColor At(double p) => image.GetPixel(x, (int)plot.Axes.Left.GetPixel(p, data));
        var bands = source.Bands.Select(b => b.Pressure).ToList();
        // between the grid lines: a quarter and three quarters of each zone, one of which a grid line misses
        void Zone(string hex, double low, double high) => Assert.Contains(SkiaSharp.SKColor.Parse(hex),
            new[] { At(low + (high - low) * .3), At(low + (high - low) * .6) });
        Zone("#ff0000", bands[0], plot.Axes.Left.Max);
        Zone("#00ff00", bands[1], bands[0]);
        Zone("#0000ff", bands[2], bands[1]);
        Zone("#ffffff", plot.Axes.Left.Min, bands[2]);
        var layout = ResultsChartLayout.Of(source, 800, 400);
        Assert.Equal(layout.Pressure!.Value.Max, plot.Axes.Left.Max, 6);
        Assert.Equal(layout.Pressure!.Value.Min, plot.Axes.Left.Min, 6);
    }
}
