// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class ChartSeriesTests
{
    static ComputeOutcome Outcome(string path) => LadderDriver.Compute(System.Xml.Linq.XDocument.Load(path), new Settings());

    [SampleFact]
    public void Travel_IsInDisplayLength_PressureAndVelocityConverted()
    {
        var o = Outcome(Samples.First);
        var c = Assert.Single(ChartSeries.Build(o, UnitSet.Imperial, ChartAxis.Travel));
        var pts = o.Main.Points;
        Assert.True(c.IsMain);
        Assert.Equal(pts.Count, c.X.Length);
        int last = pts.Count - 1;
        Assert.Equal(pts[last].xp / 0.0254, c.X[last], 1e-9);
        Assert.Equal(pts[last].pressure / 0.06894757293168361, c.Pressure[last], 1e-6);
        Assert.Equal(pts[last].velocity / 0.3048, c.Velocity[last], 1e-9);
    }

    [SampleFact]
    public void Travel_FollowsChangeUnits()   // Length is the barrel length's key
    {
        var o = Outcome(Samples.First);
        var u = UnitSet.Metric.CycleResult(Quantity.Length).CycleResult(Quantity.Pressure).CycleResult(Quantity.Velocity)
            .CycleResult(Quantity.Energy);
        var c = Assert.Single(ChartSeries.Build(o, u, ChartAxis.Travel));
        var pts = o.Main.Points;
        int last = pts.Count - 1;
        Assert.Equal(pts[last].xp / 0.0254, c.X[last], 1e-9);
        Assert.Equal(pts[last].pressure / 0.06894757293168361, c.Pressure[last], 1e-6);
        Assert.Equal(pts[last].velocity / 0.3048, c.Velocity[last], 1e-9);
        Assert.Contains("in", ChartSeries.XLabel(u, ChartAxis.Travel));
        Assert.Contains("psi", ChartSeries.PressureLabel(u));
        Assert.Contains("ft/s", ChartSeries.VelocityLabel(u));
        Assert.Contains("ft-lb", ChartSeries.EnergyLabel(u));
    }

    [SampleFact]
    public void Time_IsMilliseconds()
    {
        var o = Outcome(Samples.First);
        var c = ChartSeries.Build(o, UnitSet.Metric, ChartAxis.Time)[0];
        Assert.Equal(o.Main.Points[^1].time, c.X[^1]);
        Assert.Equal(Strings.Get("Chart_TimeAxis"), ChartSeries.XLabel(UnitSet.Metric, ChartAxis.Time));
    }

    [SampleFact]
    public void Ladder_StepsFirst_MainLast()
    {
        var o = Outcome(Samples.Load(Samples.Ladder));
        var curves = ChartSeries.Build(o, UnitSet.Metric, ChartAxis.Travel);
        Assert.Equal(o.Steps.Count + 1, curves.Count);
        Assert.True(curves[^1].IsMain);
        Assert.All(curves.Take(curves.Count - 1), c => Assert.False(c.IsMain));
        Assert.Contains(ResultView.Charge(o.Steps[0].ChargeKg, UnitSet.Metric), curves[0].Label);
    }

    [Fact]
    public void EmptyResult_GivesEmptyCurve_NotAnException()
    {
        var o = new ComputeOutcome(new Result(), [], null);
        var c = Assert.Single(ChartSeries.Build(o, UnitSet.Metric, ChartAxis.Travel));
        Assert.Empty(c.X);
    }

    static readonly ChartCurve Line = new("Load", true, [0, 10, 20], [0, 100, 50], [0, 200, 400]);

    [Fact]
    public void ReadoutAt_InterpolatesTheCurve_NotThePointer()
    {
        var r = ChartSeries.ReadoutAt(Line, 15, UnitSet.Metric, ChartAxis.Travel)!;
        Assert.Equal(15, r.X);
        Assert.Equal(75, r.Pressure, 1e-9);
        Assert.Equal(300, r.Velocity, 1e-9);
        Assert.Equal("v = 300.0 m/s   p = 75 bar   x = 15 mm", r.Text);   // a hand-made curve has no energy or time
    }

    [Fact]
    public void ReadoutAt_Time_SaysT_InMs()
    {
        var r = ChartSeries.ReadoutAt(Line, 5, UnitSet.Metric, ChartAxis.Time)!;
        Assert.Equal("v = 100.0 m/s   p = 50 bar   t = 5 ms", r.Text);
    }

    static readonly ChartCurve Full = new ChartCurve("Load", true, [0, 10, 20], [0, 100, 50], [0, 200, 400])
        { Energy = [0, 1000, 3000], Time = [0, 0.5, 1.5], Travel = [0, 10, 20] };

    /// <summary>v, p, e, t, x in that order, both t and x in either mode.</summary>
    [Theory]
    [InlineData(ChartAxis.Travel, 15)]
    [InlineData(ChartAxis.Time, 1.0)]
    public void ReadoutAt_ShowsVelocityPressureEnergyTimeTravel_InEitherMode(ChartAxis axis, double x)
    {
        var c = axis == ChartAxis.Time ? Full with { X = Full.Time } : Full;
        var r = ChartSeries.ReadoutAt(c, x, UnitSet.Metric, axis)!;
        Assert.Equal("v = 300.0 m/s   p = 75 bar   e = 2000 J   t = 1 ms   x = 15 mm", r.Text);
    }

    [SampleFact]
    public void Build_CarriesTimeAndTravel_ForTheReadout()
    {
        var o = Outcome(Samples.First);
        var pts = o.Main.Points;
        foreach (var axis in new[] { ChartAxis.Travel, ChartAxis.Time })
        {
            var c = ChartSeries.Build(o, UnitSet.Imperial, axis)[^1];
            Assert.Equal(pts[^1].time, c.Time[^1]);
            Assert.Equal(pts[^1].xp / 0.0254, c.Travel[^1], 1e-9);
            var r = ChartSeries.ReadoutAt(c, c.X[^1], UnitSet.Imperial, axis)!;
            Assert.Matches(@"^v = .* ft/s   p = .* psi   e = .* ft-lb   t = .* ms   x = .* in$", r.Text);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(20.5)]
    [InlineData(double.NaN)]   // the pointer over a plot not rendered yet (it threw IndexOutOfRange)
    public void ReadoutAt_OffTheCurve_IsNull(double x) =>
        Assert.Null(ChartSeries.ReadoutAt(Line, x, UnitSet.Metric, ChartAxis.Travel));

    [Fact]
    public void ReadoutAt_EmptyCurve_IsNull() =>
        Assert.Null(ChartSeries.ReadoutAt(new ChartCurve("Load", true, [], [], []), 1, UnitSet.Metric, ChartAxis.Travel));

    [SampleFact]
    public void Markers_AtTheEnginesPoints()
    {
        var r = Outcome(Samples.First).Main;
        var markers = ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Time);
        var pmax = Assert.Single(markers, m => m.Label == Strings.Get("Chart_MarkPmax"));
        Assert.Equal(r.Points[r.PointIdxPmax].time, pmax.X);
        Assert.All(markers, m => Assert.InRange(m.X, r.Points[0].time, r.Points[^1].time));
    }

    [SampleFact]
    public void Markers_SkipMissingPoints()
    {
        var r = Outcome(Samples.First).Main;
        r.PointIdxZ1 = -1;
        Assert.DoesNotContain(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Travel), m => m.Label == Strings.Get("Chart_MarkZ1"));
    }

    [SampleFact]
    public void Markers_NoBurnoutPastTheMuzzle()   // GRT clamps the index to the muzzle; hide it like the 95 % mark
    {
        var r = Outcome(Samples.First).Main;
        r.PointIdxBurnout = r.Points.Count - 1;
        r.BurnoutInBarrel = false;
        Assert.DoesNotContain(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Travel), m => m.Label == Strings.Get("Chart_MarkBurnout"));
        r.PointIdxBurnout = r.Points.Count / 2;
        r.BurnoutInBarrel = true;
        Assert.Contains(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Travel), m => m.Label == Strings.Get("Chart_MarkBurnout"));
    }

    /// <summary>Burnout carries its value for under its label: the time on p/t, the bullet travel in
    /// the length unit on p/x; the other markers carry none.</summary>
    [SampleFact]
    public void Markers_BurnoutCarriesItsValue_InTheAxisTerms()
    {
        var r = Outcome(Samples.First).Main;
        r.PointIdxBurnout = r.Points.Count / 2;
        r.BurnoutInBarrel = true;
        var pt = r.Points[r.PointIdxBurnout];
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var time = Assert.Single(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Time), m => m.Label == Strings.Get("Chart_MarkBurnout"));
        Assert.Equal(pt.time.ToString("0.0000", inv) + " ms", time.Value);
        var len = UnitSet.Metric.Result(Quantity.Length);
        var travel = Assert.Single(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Travel), m => m.Label == Strings.Get("Chart_MarkBurnout"));
        Assert.Equal(len.FromBase(pt.xp).ToString(len.Decimals > 0 ? "0." + new string('0', len.Decimals) : "0", inv) + " " + len.Label, travel.Value);
        Assert.All(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Time).Where(m => m.Label != Strings.Get("Chart_MarkBurnout")),
            m => Assert.Null(m.Value));
    }

    [SampleFact]
    public void Markers_NoneForInvalidResult()
    {
        var r = Outcome(Samples.First).Main;
        r.invalidPropellant = true;
        Assert.Empty(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Travel));
    }

    [Fact]
    public void Bands_PmaxAndMinus15And25Percent()
    {
        var bands = ChartSeries.Bands(4000, UnitSet.Metric);
        Assert.Equal(new[] { 4000.0, 3400.0, 3000.0 }, bands.Select(b => Math.Round(b.Pressure, 6)));
        Assert.Equal(Strings.Get("Chart_BandPmax"), bands[0].Label);
    }

    [Fact]
    public void Bands_NoneWithoutMaxPressure()
    {
        Assert.Empty(ChartSeries.Bands(0, UnitSet.Metric));
    }

    [Fact]
    public void Bands_UseGrtsWording() =>
        Assert.Equal(new[] { "Pmax absolute", "Pmax −15%", "Pmax −25%" }, ChartSeries.Bands(4000, UnitSet.Metric).Select(b => b.Label));

    [SampleFact]
    public void MainCurve_HasEnergy()
    {
        var curves = ChartSeries.Build(Outcome(Samples.First), UnitSet.Metric, ChartAxis.Travel);
        var main = curves.Single(c => c.IsMain);
        Assert.Equal(main.X.Length, main.Energy.Length);
        Assert.True(main.Energy[^1] > 0);
    }

    [SampleFact]
    public void Ladder_EveryStepHasEnergy()   // GRT draws an energy line for each ladder step
    {
        var o = Outcome(Samples.Load(Samples.Ladder));
        var curves = ChartSeries.Build(o, UnitSet.Metric, ChartAxis.Travel, run: 0);
        Assert.All(curves.Where(c => !c.IsCompare), c => Assert.Equal(c.X.Length, c.Energy.Length));
        Assert.True(curves[^1].IsMain);
    }

    [SampleFact]
    public void Markers_TenPercent_OnTimeAxisOnly()   // GRT: "10%" after Pmax, p/t only, when Pmax10Time > 0
    {
        var r = Outcome(Samples.First).Main;
        Assert.True(r.Pmax10Time > 0);
        var m = Assert.Single(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Time), m => m.Label == "10%");
        Assert.Equal(r.Pmax10Time, m.X);
        Assert.DoesNotContain(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Travel), m => m.Label == "10%");
        r.Pmax10Time = 0;
        Assert.DoesNotContain(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Time), m => m.Label == "10%");
    }

    [Fact]
    public void EnergySquares_KeepPointsAtLeast20PxApart()
    {
        double[] x = [0, 1, 2, 30, 31, 60], y = [0, 0, 0, 0, 0, 0];
        Assert.Equal(new[] { 0, 3, 5 }, ChartSeries.EnergySquares(x, y, 1, 1));
        Assert.Empty(ChartSeries.EnergySquares([], [], 1, 1));
    }

    static string LeakLoad(string name) => Path.Combine(Samples.Root, "validation", "loads", name + ".grtload");

    [SampleFact]
    public void Markers_LeakWhereTheBulletOpenedIt_TimeAxis()
    {
        var r = Outcome(LeakLoad("027 leak gap")).Main;
        var l = Assert.Single(r.Leakage);
        var m = Assert.Single(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Time), m => m.Label == "Gap");
        Assert.Equal(l.XsTime, m.X);
        Assert.True(m.X > 0);
    }

    [SampleFact]
    public void Markers_LeakOnTheTravelAxis_InTheDisplayUnit()
    {
        var r = Outcome(LeakLoad("027 leak gap")).Main;
        var m = Assert.Single(ChartSeries.Markers(r, UnitSet.Imperial, ChartAxis.Travel), m => m.Label == "Gap");
        Assert.True(r.xpOffset > 0);   // the curves are in bolt-face coordinates (xp = xpOffset + X)
        Assert.Equal((r.xpOffset + r.Leakage[0].XsPos) / 0.0254, m.X, 12);
    }

    /// <summary>GRT labels a leak marker with the type's short text only, no index (Windows PC, load 031: "Gap", "◉").</summary>
    [SampleFact]
    public void Markers_LeakLabelIsTheShortTypeText()
    {
        var r = Outcome(LeakLoad("031 leak gap and round hole")).Main;
        var labels = ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Time).Select(m => m.Label).ToList();
        Assert.Contains("Gap", labels);
        Assert.Contains("◉", labels);
        Assert.DoesNotContain(labels, l => l.Contains('#'));
    }

    [SampleFact]
    public void Markers_NoneForAnErroredLeak() =>
        Assert.DoesNotContain(ChartSeries.Markers(Outcome(LeakLoad("032 leak error")).Main, UnitSet.Metric, ChartAxis.Time),
            m => m.Label.StartsWith("◉"));

    [SampleFact]
    public void Markers_NoneForALeakTheBulletNeverReached()
    {
        var r = Outcome(LeakLoad("027 leak gap")).Main;
        r.Leakage[0].XsTime = 0;
        Assert.DoesNotContain(ChartSeries.Markers(r, UnitSet.Metric, ChartAxis.Time), m => m.Label.StartsWith("Gap"));
    }
}
