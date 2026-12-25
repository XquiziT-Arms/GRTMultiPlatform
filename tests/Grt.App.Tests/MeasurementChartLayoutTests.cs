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
        Assert.Equal(117.1, m[0].At.X, 1);   // 2.60 on 2.58 … 2.72
        Assert.Equal(402.9, m[2].At.X, 1);
        Assert.Equal(306.9, m[0].At.Y, 1);   // 800 on 795 … 860
        Assert.Equal(76.2, m[3].At.Y, 1);    // 850
        Assert.All(m, x => Assert.False(x.IsPressure || x.Hollow));
    }

    [Fact]
    public void Ticks_OnRoundSteps()
    {
        var l = Two();
        Assert.Equal(Enumerable.Range(0, 14).Select(i => 795.0 + 5 * i), l.VelocityTicks.Select(t => Math.Round(t.Value, 6)));
        Assert.Equal("795", l.VelocityTicks[0].Label);
        Assert.Equal(["2.58", "2.59", "2.60"], l.XTicks.Take(3).Select(t => t.Label));
        Assert.Equal("2.72", l.XTicks[^1].Label);
        Assert.Empty(l.PressureTicks);   // no pressures: the axis is drawn without ticks
    }

    [Fact]
    public void AverageLine_ThroughTheChargeAverages()
    {
        var line = Two().VelocityLine;
        Assert.Equal(2, line.Count);
        Assert.Equal(260.8, line[0].Y, 1);
        Assert.Equal(122.3, line[1].Y, 1);
        Assert.Empty(Two().PressureLine);
    }

    [Fact]
    public void VSpreadP_SpreadsShots_BracketUnderTheGroup()
    {
        var l = Two(ChartMode.VSpreadP);
        Assert.Equal(87.1, l.Markers[0].At.X, 1);   // the two shots share 0.9 × 400 / 3 px
        Assert.Equal(147.1, l.Markers[1].At.X, 1);
        var b = l.Brackets[0];
        Assert.Equal((84.1, 150.1, 298.0), (Math.Round(b.Left, 1), Math.Round(b.Right, 1), Math.Round(b.Y, 1)));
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
        Assert.Equal(230, l.Markers[0].At.Y, 6);   // 800 on 795 … 810
    }

    [Fact]
    public void ChargeView_OnlyThatChargesShots_AlongTheShotNumber()
    {
        var l = Two(focus: 1);
        Assert.True(l.IsShotView);
        Assert.Equal([1], l.Markers.Select(m => m.Charge).Distinct());
        Assert.Equal([193.3, 326.7], l.Markers.Select(m => Math.Round(m.At.X, 1)));   // shots 1 and 2 on 0 … 3
        Assert.Equal(168.5, l.Markers[0].At.Y, 1);   // 830 on all the charges' 795 … 860
        Assert.Equal(["1", "2"], l.XTicks.Select(t => t.Label));
    }

    [Fact]
    public void ChargeView_FlatAverageLines_OverIncludedShots()
    {
        var l = L(ChartMode.VP, 0, new ChartCharge(0, 0.0026, [S(800, 3000), S(820, 3200), S(900, 4000, excluded: true)]));
        Assert.Equal(2, l.VelocityLine.Count);
        Assert.Equal(110, l.VelocityLine[0].X, 6);   // half a shot's room in from each edge
        Assert.Equal(410, l.VelocityLine[1].X, 6);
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

    [Theory]
    [InlineData(ChartMode.VP)]
    [InlineData(ChartMode.VSpreadP)]
    [InlineData(ChartMode.V)]
    [InlineData(ChartMode.P)]
    public void Markers_CarryTheirShotsIndex_AlsoPastAShotWithoutAValue(ChartMode mode)
    {
        var l = L(mode, -1, new ChartCharge(0, 0.0026, [S(800, 3000), S(0), S(820, 3200)]));
        foreach (var pressure in new[] { false, true })
        {
            var shots = l.Markers.Where(m => m.IsPressure == pressure).Select(m => m.Shot).ToList();
            var drawn = pressure ? mode != ChartMode.V : mode != ChartMode.P;
            Assert.Equal(drawn ? [0, 2] : [], shots);
        }
    }

    [Fact]
    public void Markers_CarryTheirShotsIndex_InTheChargeView()
    {
        var l = L(ChartMode.VP, 0, new ChartCharge(0, 0.0026, [S(800, 3000), S(0), S(820, 3200)]));
        Assert.Equal([(0, false), (0, true), (2, false), (2, true)], l.Markers.Select(m => (m.Shot, m.IsPressure)));
    }

    [Fact]
    public void MarkerAt_TheNearestWithinReach_NullOffMarkers()
    {
        var l = Two(ChartMode.VSpreadP);
        foreach (var m in l.Markers)
        {
            Assert.Equal(m, l.MarkerAt(m.At));
            Assert.Equal(m, l.MarkerAt(m.At + new Vector(5, -5)));
        }
        Assert.Null(l.MarkerAt(l.Markers[0].At + new Vector(0, 7)));
        Assert.Null(l.MarkerAt(new Point(20, 180)));
        Assert.Null(Two(focus: 1).MarkerAt(new Point(61, 31)));
    }

    [Fact]
    public void InfoBox_AtThePlotsTopLeft_ASecondOneBesideIt_KeptOnThePlot()
    {
        var plot = Two().Plot;
        var box = new Size(120, 90);
        var first = MeasurementChartLayout.InfoBoxAt(plot, box, Size);
        Assert.Equal(new Point(68, 38), first);
        Assert.Equal(new Point(196, 38), MeasurementChartLayout.InfoBoxAt(plot, box, Size, new Rect(first, box)));
        Assert.Equal(new Point(340, 38), MeasurementChartLayout.InfoBoxAt(plot, box, Size, new Rect(300, 38, 120, 90)));
    }

    [Fact]
    public void Readout_InTheChargeView_ValuesUnderThePointer()
    {
        var l = Two(focus: 1);
        var r = l.ReadoutAt(new Point(60 + 400 / 3.0, 180))!;
        Assert.Equal(1, r.Shot, 6);
        Assert.Equal(827.5, r.Velocity!.Value, 6);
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
        Assert.Equal(["39.3", "39.4", "39.5", "39.6", "39.7", "39.8", "39.9", "40.0", "40.1", "40.2"],
            l.XTicks.Select(t => t.Label));
    }

    [Fact]
    public async Task HugeFiniteValue_DoesNotHangTheTicks()
    {
        // a TimeoutException means the layout of one shot at 5e15 m/s did not return
        var l = await Task.Run(() => L(ChartMode.VP, -1, new ChartCharge(0, 0.0026, [S(5e15)])))
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(l.VelocityTicks.Count <= 100);
    }

    // three chrono sessions of one charge weight, in ft/s
    static readonly double[][] Sessions =
    [
        [2857.5, 2871, 2883, 2883.5, 2852.5, 2865, 2863.8, 2865.3],
        [2834, 2823, 2843.5, 2855, 2825, 2874, 2845, 2861],
        [2884, 2848, 2860, 2835.5, 2817.5, 2867, 2879, 2835.5],
    ];

    static MeasurementChartLayout Chrono(ChartMode mode, int focus = -1) =>
        MeasurementChartLayout.Of(new("t", Sessions.Select((v, i) => new ChartCharge(i, UnitCatalog.Grain.ToBase(43.6),
                v.Select(f => S(UnitCatalog.FootPerSecond.ToBase(f))).ToList())).ToList(),
            mode, focus, UnitCatalog.FootPerSecond, UnitCatalog.Bar, UnitCatalog.Grain), Size);

    static void Inside(MeasurementChartLayout l) => Assert.All(l.Markers, m =>
    {
        Assert.InRange(m.At.X, l.Plot.Left + 20, l.Plot.Right - 20);
        Assert.InRange(m.At.Y, l.Plot.Top + 40, l.Plot.Bottom - 40);
    });

    [Fact]
    public void ShotLines_PerSession_InShotOrder()
    {
        var l = Chrono(ChartMode.VSpreadP);
        Assert.Equal([0, 1, 2], l.ShotLines.Select(x => x.Charge));
        foreach (var line in l.ShotLines)
        {
            Assert.Equal(l.Markers.Where(m => m.Charge == line.Charge).Select(m => m.At), line.Points);
            Assert.Equal(line.Points.Select(p => p.X).Order(), line.Points.Select(p => p.X));
            Assert.Equal(8, line.Points.Count);
        }
        var one = Chrono(ChartMode.VP, 1);
        Assert.Equal(one.Markers.Select(m => m.At), Assert.Single(one.ShotLines).Points);
    }

    [Fact]
    public void ShotLines_BothQuantities_StepOverExcludedAndMissingShots()
    {
        var l = L(ChartMode.VP, 0, new ChartCharge(0, 0.0026, [S(800, 3000), S(900, 4000, excluded: true), S(0), S(820, 3200)]));
        Assert.Equal([false, true], l.ShotLines.Select(x => x.IsPressure));
        Assert.All(l.ShotLines, x => Assert.Equal(2, x.Points.Count));
        Assert.Equal(l.Markers[0].At, l.ShotLines[0].Points[0]);
    }

    [Theory]
    [InlineData(ChartMode.VP)]
    [InlineData(ChartMode.V)]
    [InlineData(ChartMode.P)]
    public void NoShotLines_OrAverageLabels_InTheOtherViews(ChartMode mode)
    {
        var l = L(mode, -1, new ChartCharge(0, 0.0026, [S(800, 3000), S(820, 3200)]));
        Assert.Empty(l.ShotLines);
        Assert.Empty(l.AverageLabels);
    }

    [Fact]
    public void AverageLabel_ValueAndUnit_AtTheLineEnds()
    {
        var l = Chrono(ChartMode.VP, 0);
        var a = Assert.Single(l.AverageLabels);
        Assert.Equal("2867.7 ft/s", a.Text);
        Assert.Equal(l.VelocityLine[0], a.At);
        var both = L(ChartMode.VP, 0, new ChartCharge(0, 0.0026, [S(800, 3000), S(820, 3200)]));
        Assert.Equal(["810.0 m/s", "3100.0 bar"], both.AverageLabels.Select(x => x.Text));
        Assert.Equal(both.VelocityLine[0], both.AverageLabels[0].At);
        Assert.Equal(both.PressureLine[1], both.AverageLabels[1].At);   // pressure at the right end
        Assert.Empty(Chrono(ChartMode.VSpreadP).AverageLabels);
    }

    [Fact]
    public void ChronoAxes_PaddedRoundBounds_SameInEveryView()
    {
        foreach (var l in new[] { Chrono(ChartMode.VSpreadP), Chrono(ChartMode.VP, 0) })
        {
            Assert.Equal((2750.0, 2950.0, 50.0), (l.Velocity!.Min, l.Velocity.Max, l.Velocity.Step));
            Inside(l);
        }
        var shots = Chrono(ChartMode.VP, 0);
        Assert.Equal((0.0, 9.0), (shots.X!.Min, shots.X.Max));
        Assert.Equal(["1", "2", "3", "4", "5", "6", "7", "8"], shots.XTicks.Select(t => t.Label));
        var spread = Chrono(ChartMode.VSpreadP);
        Assert.Equal(43.5, spread.X!.Min, 9);
        Assert.Equal(43.7, spread.X.Max, 9);
    }

    [Theory]
    [InlineData("psi", 52000, 61000, 45000, 70000, 5000)]
    [InlineData("bar", 3000, 3400, 2750, 3750, 250)]
    [InlineData("psi", 1000, 2000, 0, 10000, 5000)]
    public void PressureAxis_Padded(string unit, double lo, double hi, double min, double max, double step)
    {
        var a = MeasurementChartAxis.Pressure([lo, hi], unit == "psi" ? UnitCatalog.Psi : UnitCatalog.Bar)!;
        Assert.Equal((min, max, step), (a.Min, a.Max, a.Step));
    }

    [Fact]
    public void VelocityAxis_WideRange_TakesAMultipleOfTheStep()
    {
        var a = MeasurementChartAxis.Velocity([2000, 3200], UnitCatalog.FootPerSecond)!;
        Assert.Equal((1900.0, 3400.0, 100.0), (a.Min, a.Max, a.Step));
        Assert.Null(MeasurementChartAxis.Velocity([double.NaN], UnitCatalog.FootPerSecond));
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
