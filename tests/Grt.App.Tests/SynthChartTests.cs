// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Powder search's results diagram (GRT's synth_ResultsDiagram): one result's
/// curves, markers and Pmax lines, and its values beside the chart.</summary>
public class SynthChartTests
{
    static Result Sample() => LadderDriver.Compute(System.Xml.Linq.XDocument.Load(Samples.First), new Settings()).Main;

    [SampleFact]
    public void Show_OneThickCurveWithEnergy_MarkersAndBands()
    {
        var r = Sample();
        var c = new SynthChart(UnitSet.Metric, 4000);
        c.Show("N140", 0.003, r);
        var curve = Assert.Single(c.Curves);
        Assert.True(curve.IsMain);
        Assert.Equal("N140", curve.Label);
        Assert.Equal(r.Points.Count, curve.Energy.Length);
        Assert.Equal(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Travel), c.Markers);
        Assert.Equal(ChartSeries.Bands(4000, UnitSet.Metric), c.Bands);
        Assert.Equal("N140", c.Title);
    }

    [SampleFact]
    public void Show_Null_Clears()
    {
        var c = new SynthChart(UnitSet.Metric, 4000);
        c.Show("N140", 0.003, Sample());
        c.Show(null, 0, null);
        Assert.Empty(c.Curves);
        Assert.Empty(c.Markers);
        Assert.Empty(c.Bands);
        Assert.Empty(c.Values);
        Assert.Equal("", c.Title);
    }

    [SampleFact]
    public void Axis_RebuildsInTime()
    {
        var r = Sample();
        var c = new SynthChart(UnitSet.Metric, 4000);
        c.Show("N140", 0.003, r);
        var changed = new List<string?>();
        c.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        c.Axis = ChartAxis.Time;
        Assert.Equal(r.Points[^1].time, c.Curves[0].X[^1]);
        Assert.Contains(nameof(SynthChart.Curves), changed);
        Assert.Contains(nameof(SynthChart.XLabel), changed);
        Assert.Equal(ChartSeries.XLabel(UnitSet.Metric, ChartAxis.Time), c.XLabel);
    }

    [Fact]
    public void Values_NineRows_InDisplayUnits()
    {
        var r = new Result
        {
            MaxPressure = 3735, MuzzleVelocity = 850, MuzzleEnergy = 3500, MuzzleTime = 1.2, BulletLeadTime10Pmax = 0.9,
            LoadRatio = 1.06, z = 0.995, Efficiency = 0.312,
        };
        var c = new SynthChart(UnitSet.Metric, 4000);
        c.Show("N140", 0.003, r);
        Assert.Equal(new SynthValue[]
        {
            new("Powder mass", "3.000 g"), new("Maximum pressure", "3735 bar"), new("Muzzle velocity", "850 m/s"),
            new("Projectile energy", "3500 J"), new("Barrel time, total (BT)", "1.2000 ms"),
            new("Bullet lead time from 10% Pmax (BLT)", "0.9000 ms"), new("Load ratio", "106.0 %"),
            new("Burnt propellant", "99.5 %"), new("Effective efficiency rate", "31.2 %"),
        }, c.Values);
    }

    [Theory]
    [InlineData(4000, PressureLevel.OverMax)]
    [InlineData(3700, PressureLevel.NearMax)]
    [InlineData(3000, PressureLevel.Ok)]
    public void Level_FromThePeakAgainstTheLimit(double pBar, PressureLevel level)
    {
        var c = new SynthChart(UnitSet.Metric, 4000);
        c.Show("N140", 0.003, new Result { MaxPressure = pBar, MuzzleVelocity = 800 });
        Assert.Equal(level, c.Level);
    }

    [SampleFact]
    public void Png_IsAPictureOfTheAskedSize()
    {
        var c = new SynthChart(UnitSet.Metric, 4000);
        c.Show("N140", 0.003, Sample());
        var png = ChartPainter.Png(c, 140, 100);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png[..4]);
        Assert.Equal(140, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
        Assert.Equal(100, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
    }

    /// <summary>The energy axis' title ran off the chart's right edge (the pressure one off the left), more so
    /// with a bigger diagram text. The outer pixel columns stay the background at every text size.</summary>
    [SampleTheory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void AxisTitles_StayInsideTheChart(double textScale)
    {
        var c = new SynthChart(UnitSet.Imperial, 60000);
        c.Show("N140", 0.003, Sample());
        using var plot = new ScottPlot.Plot();
        new ChartPainter(plot) { TextScale = textScale }.Draw(c, 1000, 300);
        using var bmp = SkiaSharp.SKBitmap.Decode(plot.GetImageBytes(1000, 300, ScottPlot.ImageFormat.Png));
        var bg = bmp.GetPixel(0, 0);
        foreach (var x in new[] { 0, 1, 2, 997, 998, 999 })
            for (int y = 0; y < bmp.Height; y++)
                Assert.True(bmp.GetPixel(x, y) == bg, $"text at x={x}, y={y}");
    }
}
