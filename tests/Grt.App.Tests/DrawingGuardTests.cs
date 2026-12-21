// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;
using ChartMarker = Grt.App.ViewModels.ChartMarker;

namespace Grt.App.Tests;

/// <summary>Drawing helpers given data they can't draw draw nothing instead of throwing in Render.</summary>
public sealed class DrawingGuardTests
{
    [AvaloniaFact]
    public void CartridgePolygon_NoPoints_IsAnEmptyGeometry()
    {
        var g = CartridgeDrawingView.Polygon([]);
        Assert.Equal(default, g.Bounds);
    }

    [AvaloniaFact]
    public void PropellantPolyline_NoPoints_IsNothing() => Assert.Null(PropellantChartView.Line([]));

    sealed class Source : IChartSource
    {
#pragma warning disable CS0067   // never raised: the chart is drawn once
        public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067
        public IReadOnlyList<ChartCurve> Curves { get; init; } = [];
        public IReadOnlyList<ChartMarker> Markers => [];
        public IReadOnlyList<ChartBand> Bands => [];
        public ChartAxis Axis { get; set; }
        public string XLabel => "x";
        public string PressureLabel => "p";
        public string VelocityLabel => "v";
        public string EnergyLabel => "e";
        public UnitSet Units => UnitSet.Metric;
        public void NextLadderRow() { }
    }

    [AvaloniaFact]
    public void ChartPainter_ACurveWhoseArraysDoNotMatch_IsLeftOut()
    {
        var source = new Source
        {
            Curves =
            [
                new ChartCurve("bad", false, [0, 1, 2], [100, 200], [10, 20, 30]),
                new ChartCurve("bad v", false, [0, 1, 2], [100, 200, 300], [10]),
                new ChartCurve("good", true, [0, 1, 2], [100, 200, 300], [10, 20, 30]),
            ],
        };
        var png = ChartPainter.Png(source, 140, 100);
        Assert.Equal((byte)0x89, png[0]);
    }

    [Fact]
    public void ScreenFit_AScreenReportingNoWorkingArea_KeepsAUsableSize()
    {
        var (_, size) = ScreenFit.Place(new PixelRect(0, 0, 0, 0), 1, new PixelPoint(10, 10), new Size(800, 600), new Size(16, 40));
        Assert.True(size.Width >= 200 && size.Height >= 200, size.ToString());
    }

    [Fact]
    public void ScreenFit_ASmallWindowOnADegenerateScreen_KeepsItsOwnSize()
    {
        var (_, size) = ScreenFit.Place(new PixelRect(0, 0, 0, 0), 1, new PixelPoint(10, 10), new Size(150, 100), new Size(16, 40));
        Assert.Equal(new Size(150, 100), size);
    }
}
