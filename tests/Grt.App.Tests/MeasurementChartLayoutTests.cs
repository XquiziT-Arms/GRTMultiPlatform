// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

public class MeasurementChartLayoutTests
{
    static readonly Size Size = new(520, 370);   // plot (60, 30, 400, 300)

    static Shot S(double ms, double bar = 0, bool excluded = false) => new("", ms, bar, "", excluded);

    static MeasurementChartLayout L(ChartMode mode, int focus, params ChartCharge[] charges) =>
        MeasurementChartLayout.Of(new("t", charges, mode, focus, UnitCatalog.MetrePerSecond, UnitCatalog.Bar, UnitCatalog.Gram), Size);

    static MeasurementChartLayout Two(ChartMode mode = ChartMode.VP, int focus = -1) =>
        L(mode, focus, new(0, 0.0026, [S(800), S(820)]), new(1, 0.0027, [S(830), S(850)]));

    [Fact]
    public void VP_MarkersAtMassAndVelocity()
    {
        var l = Two();
        Assert.Equal(new Rect(60, 30, 400, 300), l.Plot);
        Assert.False(l.IsEmpty);
        var m = l.Markers;
        Assert.Equal(4, m.Count);
        Assert.Equal(78.2, m[0].At.X, 1);
        Assert.Equal(441.8, m[2].At.X, 1);
        Assert.Equal(316.4, m[0].At.Y, 1);   // 800
        Assert.Equal(43.6, m[3].At.Y, 1);    // 850
        Assert.All(m, x => Assert.False(x.IsPressure || x.Hollow));
    }

    [Fact]
    public void Ticks_OnRoundSteps()
    {
        var l = Two();
        Assert.Equal([800.0, 820, 840], l.VelocityTicks.Select(t => Math.Round(t.Value, 6)));
        Assert.Equal(["800", "820", "840"], l.VelocityTicks.Select(t => t.Label));
        Assert.Equal(["2.60", "2.65", "2.70"], l.XTicks.Select(t => t.Label));
        Assert.Empty(l.PressureTicks);   // no pressures: the axis is drawn without ticks
    }

    [Fact]
    public void AverageLine_ThroughTheChargeAverages()
    {
        var line = Two().VelocityLine;
        Assert.Equal(2, line.Count);
        Assert.Equal(261.8, line[0].Y, 1);
        Assert.Equal(98.2, line[1].Y, 1);
        Assert.Empty(Two().PressureLine);
    }

    [Fact]
    public void VSpreadP_SpreadsShots_BracketUnderTheGroup()
    {
        var l = Two(ChartMode.VSpreadP);
        Assert.Equal(75.2, l.Markers[0].At.X, 1);
        Assert.Equal(81.2, l.Markers[1].At.X, 1);
        var b = l.Brackets[0];
        Assert.Equal((72.2, 84.2, 322.4), (Math.Round(b.Left, 1), Math.Round(b.Right, 1), Math.Round(b.Y, 1)));
        Assert.Equal("2.600", b.Label);
        Assert.Empty(Two().Brackets);
    }

    [Fact]
    public void V_And_P_ShowOneQuantity()
    {
        ChartCharge[] cs = [new(0, 0.0026, [S(800, 3000)]), new(1, 0.0027, [S(820, 3200)])];
        var v = L(ChartMode.V, -1, cs);
        Assert.All(v.Markers, m => Assert.False(m.IsPressure));
        Assert.Null(v.Pressure);
        var p = L(ChartMode.P, -1, cs);
        Assert.All(p.Markers, m => Assert.True(m.IsPressure));
        Assert.Null(p.Velocity);
        Assert.Empty(p.VelocityLine);
        Assert.Equal(2, p.PressureLine.Count);
        Assert.Equal(4, L(ChartMode.VP, -1, cs).Markers.Count);
    }

    [Fact]
    public void ExcludedShot_HollowAndOutOfTheAverage()
    {
        var l = L(ChartMode.VP, -1, new(0, 0.0026, [S(800), S(820), S(900, excluded: true)]), new(1, 0.0027, [S(830)]));
        Assert.True(l.Markers[2].Hollow);
        Assert.Equal(l.Velocity!.Map(810, l.Plot.Bottom, l.Plot.Top), l.VelocityLine[0].Y, 6);
    }

    [Fact]
    public void AllExcluded_HollowMarkers_NoAveragePoint()
    {
        var l = L(ChartMode.VP, -1, new(0, 0.0026, [S(800, excluded: true)]), new(1, 0.0027, [S(830)]));
        Assert.True(l.Markers[0].Hollow);
        Assert.Single(l.VelocityLine);
    }

    [Fact]
    public void ZeroMassAndEmptyCharges_AreSkipped_ZeroValuesNotPlotted()
    {
        var l = L(ChartMode.VP, -1, new(0, 0, [S(800)]), new(1, 0.0028, []), new(2, 0.0026, [S(800), S(0)]));
        Assert.All(l.Markers, m => Assert.Equal(2, m.Charge));
        Assert.Single(l.Markers);
    }

    [Fact]
    public void SingleMass_And_SingleVelocity_AreCentred()
    {
        var l = L(ChartMode.VP, -1, new(0, 0.0026, [S(800)]), new(1, 0.0026, [S(800)]));
        Assert.Equal(260, l.Markers[0].At.X, 6);
        Assert.Equal(180, l.Markers[0].At.Y, 6);
    }

    [Fact]
    public void ChargeView_OnlyThatChargesShots_AlongTheShotNumber()
    {
        var l = Two(focus: 1);
        Assert.True(l.IsShotView);
        Assert.Equal([1], l.Markers.Select(m => m.Charge).Distinct());
        Assert.Equal([160.0, 360.0], l.Markers.Select(m => Math.Round(m.At.X, 6)));   // shots 1 and 2 on 0.5 … 2.5
        Assert.Equal(316.4, l.Markers[0].At.Y, 1);   // 830 on 829 … 851
        Assert.Equal(["1", "2"], l.XTicks.Select(t => t.Label));
    }

    [Fact]
    public void ChargeView_FlatAverageLines_OverIncludedShots()
    {
        var l = L(ChartMode.VP, 0, new ChartCharge(0, 0.0026, [S(800, 3000), S(820, 3200), S(900, 4000, excluded: true)]));
        Assert.Equal(2, l.VelocityLine.Count);
        Assert.Equal(60, l.VelocityLine[0].X, 6);
        Assert.Equal(460, l.VelocityLine[1].X, 6);
        Assert.Equal(l.VelocityLine[0].Y, l.VelocityLine[1].Y, 6);
        Assert.Equal(l.Velocity!.Map(810, 330, 30), l.VelocityLine[0].Y, 6);
        Assert.Equal(l.Pressure!.Map(3100, 330, 30), l.PressureLine[0].Y, 6);
        Assert.True(l.Markers[^1].Hollow);
    }

    [Fact]
    public void ChargeView_ShowsBothQuantities_NoBrackets_WhateverTheMode()
    {
        var l = L(ChartMode.VSpreadP, 0, new ChartCharge(0, 0.0026, [S(800, 3000), S(820, 3200)]));
        Assert.Equal(4, l.Markers.Count);
        Assert.Empty(l.Brackets);
        Assert.Equal(2, l.Markers.Count(m => m.IsPressure));
    }

    [Fact]
    public void ChargeView_WholeShotTicks_AndNoMassNeeded()
    {
        var one = L(ChartMode.VP, 0, new ChartCharge(0, 0, [S(800)]));
        Assert.False(one.IsEmpty);
        Assert.Equal(["1"], one.XTicks.Select(t => t.Label));
        var shots = Enumerable.Range(0, 12).Select(i => S(800 + i)).ToList();
        var many = L(ChartMode.VP, 0, new ChartCharge(0, 0.0026, shots));
        Assert.All(many.XTicks, t => Assert.Equal(Math.Round(t.Value), t.Value));
        Assert.Equal(["2", "4", "6", "8", "10", "12"], many.XTicks.Select(t => t.Label));
    }

    [Fact]
    public void ChargeView_WithoutShots_IsEmpty()
    {
        Assert.True(L(ChartMode.VP, 1, new ChartCharge(0, 0.0026, [S(800)]), new(1, 0.0027, [])).IsEmpty);
    }

    [Fact]
    public void Clusters_BoundEachChargesMarkers_AndAreHit()
    {
        var l = Two();
        Assert.Equal([0, 1], l.Clusters.Select(c => c.Charge));
        var c0 = l.Clusters[0].Bounds;
        Assert.True(c0.Contains(l.Markers[0].At) && c0.Contains(l.Markers[1].At));
        Assert.Equal(0, l.ClusterAt(l.Markers[1].At));
        Assert.Equal(1, l.ClusterAt(l.Markers[2].At + new Vector(2, 2)));
        Assert.Equal(-1, l.ClusterAt(new Point(250, 180)));   // between the charges
        Assert.Equal(-1, L(ChartMode.VP, 0, new ChartCharge(0, 0.0026, [S(800)])).ClusterAt(new Point(260, 180)));   // none in a charge view
    }

    [Fact]
    public void Readout_InTheChargeView_ValuesUnderThePointer()
    {
        var l = Two(focus: 1);
        var r = l.ReadoutAt(new Point(160, 180))!;
        Assert.Equal(1, r.Shot, 6);
        Assert.Equal(840, r.Velocity!.Value, 6);
        Assert.Null(r.Pressure);   // no pressures
        Assert.Null(l.ReadoutAt(new Point(20, 180)));   // off the plot
        Assert.Null(Two().ReadoutAt(new Point(160, 180)));   // only in a charge view
    }

    [Fact]
    public void Info_ChargeShotsAndAverages_InDisplayUnits()
    {
        var p = new MeasurementChartPicture("t", [new(0, 0.0025919564, [S(800, 3000), S(810), S(900, 0, excluded: true)])],
            ChartMode.VP, -1, UnitCatalog.MetrePerSecond, UnitCatalog.Bar, UnitCatalog.Grain);
        var info = MeasurementChartLayout.Info(p, 0)!;
        Assert.Equal("40.00 gr", info.Title);
        Assert.Equal(["#", "m/s", "bar"], info.Rows[0]);
        Assert.Equal(["1", "800.0", "3000.0"], info.Rows[1]);
        Assert.Equal(["2", "810.0", ""], info.Rows[2]);
        Assert.Equal(["(3)", "900.0", ""], info.Rows[3]);   // excluded
        Assert.Equal(["avg", "805.0", "3000.0"], info.Rows[4]);
        Assert.Null(MeasurementChartLayout.Info(p, 5));
    }

    [Fact]
    public void Zoom_WheelSteps_ClampedOneToTen_ShiftY_CtrlX()
    {
        var z = ChartZoom.None.Wheel(1);
        Assert.Equal((1.25, 1.25), (z.X, z.Y));
        Assert.Equal(ChartZoom.None, ChartZoom.None.Wheel(-1));
        Assert.Equal((10.0, 10.0), (z.Wheel(20).X, z.Wheel(20).Y));
        Assert.Equal((1.0, 1.25), (ChartZoom.None.Wheel(1, x: false).X, ChartZoom.None.Wheel(1, x: false).Y));
        Assert.Equal((1.25, 1.0), (ChartZoom.None.Wheel(1, y: false).X, ChartZoom.None.Wheel(1, y: false).Y));
        Assert.True(z.IsZoomed);
        Assert.False(ChartZoom.None.IsZoomed);
    }

    [Fact]
    public void Zoom_PanFollowsThePointer_ScrollsBySixteenths_StaysInside()
    {
        var z = new ChartZoom(2, 2);
        var plot = new Size(400, 300);
        var panned = z.Pan(new Vector(100, 60), plot);   // dragged right and down: earlier masses, higher values
        Assert.Equal(0.375, panned.CentreX, 9);
        Assert.Equal(0.6, panned.CentreY, 9);
        Assert.Equal(0.25, z.Pan(new Vector(5000, 0), plot).CentreX, 9);   // no further than the left end
        Assert.Equal(0.5 + 1 / 32.0, z.Scroll('R').CentreX, 9);
        Assert.Equal(0.5 - 1 / 32.0, z.Scroll('B').CentreY, 9);
        Assert.Equal(0.5, new ChartZoom(1, 1).Pan(new Vector(100, 100), plot).CentreX, 9);   // nothing to pan unzoomed
        Assert.Equal(0.5, new ChartZoom(4, 1, 0.9).Wheel(-10).CentreX, 9);   // zoomed out: centred again
    }

    [Fact]
    public void Zoomed_AxesShowTheWindow_MarkersOffThePlotAreNotHit()
    {
        var full = Two();
        var l = MeasurementChartLayout.Of(new("t", [new(0, 0.0026, [S(800), S(820)]), new(1, 0.0027, [S(830), S(850)])],
            ChartMode.VP, -1, UnitCatalog.MetrePerSecond, UnitCatalog.Bar, UnitCatalog.Gram), Size, new ChartZoom(2, 1, 0.25));
        var span = full.X!.Max - full.X.Min;
        Assert.Equal(full.X.Min, l.X!.Min, 9);
        Assert.Equal(full.X.Min + span / 2, l.X.Max, 9);
        Assert.Equal(full.Velocity!.Min, l.Velocity!.Min, 9);   // y not zoomed
        Assert.True(l.Markers[2].At.X > l.Plot.Right);   // charge 1 is off to the right
        Assert.Equal(-1, l.ClusterAt(new Point(l.Plot.Right - 1, l.Markers[2].At.Y)));
        Assert.All(l.XTicks, t => Assert.InRange(t.At, l.Plot.Left, l.Plot.Right));
    }

    [Fact]
    public void Arrows_OnlyOnZoomedAxes()
    {
        var p = new MeasurementChartPicture("t", [new(0, 0.0026, [S(800)])], ChartMode.VP, -1,
            UnitCatalog.MetrePerSecond, UnitCatalog.Bar, UnitCatalog.Gram);
        Assert.Empty(MeasurementChartLayout.Of(p, Size).Arrows);
        var x = MeasurementChartLayout.Of(p, Size, new ChartZoom(2, 1));
        Assert.Equal("LR", string.Concat(x.Arrows.Select(a => a.Side)));
        Assert.Equal('R', x.ArrowAt(x.Arrows[1].At.Center));
        Assert.Null(x.ArrowAt(new Point(260, 180)));
        Assert.Equal("TB", string.Concat(MeasurementChartLayout.Of(p, Size, new ChartZoom(1, 3)).Arrows.Select(a => a.Side)));
    }

    [Fact]
    public void Empty_WithoutPlottableCharges_OrTooSmall()
    {
        Assert.True(L(ChartMode.VP, -1, new ChartCharge(0, 0.0026, [])).IsEmpty);
        Assert.True(MeasurementChartLayout.Of(new("t", [new(0, 0.0026, [S(800)])], ChartMode.VP, -1,
            UnitCatalog.MetrePerSecond, UnitCatalog.Bar, UnitCatalog.Gram), new Size(100, 100)).IsEmpty);
    }

    [Fact]
    public void GrainTicks()
    {
        var l = MeasurementChartLayout.Of(new("t", [new(0, UnitCatalog.Grain.ToBase(39.5), [S(800)]), new(1, UnitCatalog.Grain.ToBase(40.0), [S(810)])],
            ChartMode.VP, -1, UnitCatalog.MetrePerSecond, UnitCatalog.Bar, UnitCatalog.Grain), Size);
        Assert.Equal(["39.6", "39.8", "40.0"], l.XTicks.Select(t => t.Label));
    }

    [Fact]
    public async Task HugeFiniteValue_DoesNotHangTheTicks()
    {
        // a TimeoutException means the layout of one shot at 5e15 m/s did not return
        var l = await Task.Run(() => L(ChartMode.VP, -1, new ChartCharge(0, 0.0026, [S(5e15)])))
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(l.VelocityTicks.Count <= 100);
    }

    [Fact]
    public void NonFiniteValues_AreIgnored()
    {
        Assert.Null(MeasurementChartAxis.Of([double.PositiveInfinity, double.NaN]));
        var a = MeasurementChartAxis.Of([800, double.PositiveInfinity, 820, double.NaN])!;
        Assert.True(a.Min < 800 && a.Max > 820 && a.Max < 900);
        Assert.Empty(new MeasurementChartAxis(0, 1, double.NaN).Ticks());
        Assert.Empty(new MeasurementChartAxis(0, 1, 0).Ticks());
    }
}
