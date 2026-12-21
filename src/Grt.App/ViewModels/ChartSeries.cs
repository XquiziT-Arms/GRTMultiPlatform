// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Globalization;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

public enum ChartAxis { Travel, Time }

public sealed record ChartCurve(string Label, bool IsMain, double[] X, double[] Pressure, double[] Velocity)
{
    /// <summary>Projectile energy (display unit); every curve but GRT's Compare one (GRT draws it for each ladder step).</summary>
    public double[] Energy { get; init; } = [];

    /// <summary>Time (ms) and bullet travel (display length) at each point, whichever X is, so the pointer readout can
    /// show both.</summary>
    public double[] Time { get; init; } = [];

    public double[] Travel { get; init; } = [];

    /// <summary>GRT's answer for the load in BNP1 mode's Compare with GRT: drawn dashed, same hues as the load's curves.</summary>
    public bool IsCompare { get; init; }
}

/// <summary>A vertical line at one of the engine's characteristic points (GRT: Pmax, 10%, z1, z2, 95%, Burnout).
/// Value, when set, is drawn under the label (Burnout's time or bullet travel, as the axis).</summary>
public sealed record ChartMarker(string Label, double X, string? Value = null);

/// <summary>A horizontal line at a share of the max. allowed pressure (display unit).</summary>
public sealed record ChartBand(string Label, double Pressure);

/// <summary>A measured pressure curve laid over the p/t chart: time in ms, pressure
/// in the display unit; the focused one drawn thick; the file's color ("#rrggbb") or null for the chart's own;
/// Smooth is GRT's Hermite filter (thinned to points about 28 px apart, then a spline).</summary>
public sealed record ChartTrace(double[] X, double[] Pressure, bool Focused, string? Color, bool Smooth);

/// <summary>One item of the results diagram's trace submenus; Pick runs on click.</summary>
public sealed record TraceMenuItem(string Header, bool IsChecked, bool IsEnabled, Func<Task> Pick);

/// <summary>The curve's values at one x, and the text the chart shows for them.</summary>
public sealed record ChartReadout(double X, double Pressure, double Velocity, string Text);

/// <summary>What a results diagram draws (ChartView, ChartPainter): the open load's chart and powder search's
/// results diagram. Curves changing redraws; Axis is the p/x – p/t button.</summary>
public interface IChartSource : INotifyPropertyChanged
{
    IReadOnlyList<ChartCurve> Curves { get; }
    IReadOnlyList<ChartMarker> Markers { get; }
    IReadOnlyList<ChartBand> Bands { get; }

    /// <summary>A pressure-trace file's curves over the p/t chart; none by default. Set before Curves, whose change
    /// redraws.</summary>
    IReadOnlyList<ChartTrace> Traces => [];

    /// <summary>A line for the chart's white notice box, beside the Compare one ("HL 75%": the BNP1
    /// heat loss in use); null for none. Set before Curves, whose change redraws.</summary>
    string? ChartNote => null;
    ChartAxis Axis { get; set; }
    string XLabel { get; }
    string PressureLabel { get; }
    string VelocityLabel { get; }
    string EnergyLabel { get; }
    UnitSet Units { get; }

    /// <summary>A click on the chart.</summary>
    void NextLadderRow();
}

/// <summary>Pressure and velocity against bullet travel (display length unit) or time (ms), one curve
/// per ladder step and the load itself last.</summary>
public static class ChartSeries
{
    /// <param name="run">The ladder step shown (its index; -1 the load): that curve is the main one, drawn last.</param>
    public static IReadOnlyList<ChartCurve> Build(ComputeOutcome o, UnitSet u, ChartAxis axis, int run = -1)
    {
        var focus = o.Steps.FirstOrDefault(s => s.Index == run);
        ChartCurve Step(LadderStep s) =>
            Curve(Strings.Format("Chart_Step", s.Index + 1, ResultView.Charge(s.ChargeKg, u)), s == focus, s.Result, u, axis)
                with { Energy = Energy(s.Result, u) };
        var curves = o.Steps.Where(s => s != focus).Select(Step).ToList();
        if ((focus == null ? o.Compare : focus.Compare) is { } grt && ResultView.HasNumbers(grt))   // GRT's answer for the run shown
            curves.Add(Curve(Strings.Get("Label_GrtColumn"), false, grt, u, axis) with { IsCompare = true });
        curves.Add(Curve(Strings.Get("Chart_Load"), focus == null, o.Main, u, axis) with { Energy = Energy(o.Main, u) });
        if (focus != null) curves.Add(Step(focus));
        return curves;
    }

    /// <summary>A trace file's curves over the p/t chart: each lined up so its peak
    /// sits on the simulated peak's time and cut at the curve's end. Focus 0 draws only the average; 1 every
    /// curve thick; k ≥ 2 curve k − 2 thick and the others thin. Nothing in p/x or without numbers.</summary>
    public static IReadOnlyList<ChartTrace> Traces(Grt.Core.Import.TraceFile? file, int focus, Result r, UnitSet u,
        ChartAxis axis, bool calibrate, bool hermite)
    {
        if (file == null || axis != ChartAxis.Time || r.Points.Count == 0 || r.PointIdxPmax < 0 || r.PointIdxPmax >= r.Points.Count)
            return [];
        var p = u.Result(Quantity.Pressure);
        var tPeak = r.Points[r.PointIdxPmax].time;
        var xMax = r.Points[^1].time;
        ChartTrace One(Grt.Core.Import.TraceCurve c, bool focused)
        {
            var (ms, bar) = Grt.Core.Import.TraceOverlay.Points(c, tPeak, xMax, calibrate);
            return new(ms, bar.Select(p.FromBase).ToArray(), focused, c.Color, hermite);
        }
        if (focus == 0) return [One(file.Average, true)];
        return [.. file.Curves.Select((c, i) => One(c, focus == 1 || focus == i + 2))];
    }

    /// <summary>The chart's heat loss note in BNP1 mode ("HL 75%", Extras ▸ BNP1 heat loss, Ctrl+H); a second line
    /// "Covolume" while Extras ▸ BNP1 covolume is on, nothing when off, as the Gordon's entry for Compare. Lines are split
    /// by "\n" (one legend entry each); null in GRT mode.</summary>
    public static string? HeatLossNote(Settings s)
    {
        if (s.Model != InteriorModel.Bnp1) return null;
        var note = Strings.Format("Chart_Bnp1HeatLoss", Math.Round(s.Bnp1HeatLoss * 100));
        return s.Bnp1Covolume ? note + "\n" + Strings.Get("Chart_Bnp1Covolume") : note;
    }

    /// <summary>One result's thick curve with its energy, as the load's own.</summary>
    public static ChartCurve MainCurve(string label, Result r, UnitSet u, ChartAxis axis) =>
        Curve(label, true, r, u, axis) with { Energy = Energy(r, u) };

    static double[] Energy(Result r, UnitSet u)
    {
        var e = u.Result(Quantity.Energy);
        return r.Points.Select(pt => e.FromBase(pt.energy)).ToArray();
    }

    static ChartCurve Curve(string label, bool main, Result r, UnitSet u, ChartAxis axis)
    {
        var pts = r.Points;
        UnitDef len = u.Result(Quantity.Length), p = u.Result(Quantity.Pressure), v = u.Result(Quantity.Velocity);
        var time = pts.Select(pt => pt.time).ToArray();
        var travel = pts.Select(pt => len.FromBase(pt.xp)).ToArray();
        return new(label, main, axis == ChartAxis.Time ? time : travel,
            pts.Select(pt => p.FromBase(pt.pressure)).ToArray(),
            pts.Select(pt => v.FromBase(pt.velocity)).ToArray()) { Time = time, Travel = travel };
    }

    /// <summary>The curve's values at x (linear between points; X ascends); null off the curve. Text:
    /// v, p, e, t, x in that order, both t and x in either mode; a value the curve lacks is left out.</summary>
    public static ChartReadout? ReadoutAt(ChartCurve c, double x, UnitSet u, ChartAxis axis)
    {
        if (c.X.Length == 0 || !(x >= c.X[0] && x <= c.X[^1])) return null;   // NaN too: a plot not rendered yet
        int i = Array.BinarySearch(c.X, x), lo = i >= 0 ? i : ~i - 1, hi = i >= 0 ? i : ~i;
        double f = hi == lo ? 0 : (x - c.X[lo]) / (c.X[hi] - c.X[lo]);
        double? At(double[] ys) => ys.Length == c.X.Length ? ys[lo] + f * (ys[hi] - ys[lo]) : null;
        double p = At(c.Pressure) ?? 0, v = At(c.Velocity) ?? 0;
        double? e = At(c.Energy), t = axis == ChartAxis.Time ? x : At(c.Time), s = axis == ChartAxis.Travel ? x : At(c.Travel);
        var inv = CultureInfo.InvariantCulture;
        string Part(string name, double value, string mask, Quantity q) =>
            $"{name} = {value.ToString(mask, inv)} {u.Result(q).Symbol}";
        var parts = new List<string>
        {
            Part("v", v, "0.0", Quantity.Velocity),
            Part("p", p, "0", Quantity.Pressure),
        };
        if (e is { } ev) parts.Add(Part("e", ev, "0", Quantity.Energy));
        if (t is { } tv) parts.Add($"t = {tv.ToString("0.###", inv)} ms");
        if (s is { } sv) parts.Add(Part("x", sv, "0.##", Quantity.Length));
        return new(x, p, v, string.Join("   ", parts));
    }

    /// <summary>Where GRT puts its 5×5 squares on the main energy line: the first point, then each point at least
    /// 20 px from the last one kept.</summary>
    public static IReadOnlyList<int> EnergySquares(IReadOnlyList<double> x, IReadOnlyList<double> y, double pxPerX, double pxPerY)
    {
        var keep = new List<int>();
        for (int i = 0; i < x.Count; i++)
        {
            if (keep.Count > 0)
            {
                double dx = (x[i] - x[keep[^1]]) * pxPerX, dy = (y[i] - y[keep[^1]]) * pxPerY;
                if (dx * dx + dy * dy < 400) continue;
            }
            keep.Add(i);
        }
        return keep;
    }

    public static string XLabel(UnitSet u, ChartAxis axis) =>
        axis == ChartAxis.Time ? Strings.Get("Chart_TimeAxis") : Strings.Format("Chart_TravelAxis", u.Result(Quantity.Length).Symbol);

    public static string PressureLabel(UnitSet u) => Strings.Format("Chart_PressureAxis", u.Result(Quantity.Pressure).Symbol);

    public static string VelocityLabel(UnitSet u) => Strings.Format("Chart_VelocityAxis", u.Result(Quantity.Velocity).Symbol);

    /// <summary>GRT's markers where the engine found the point (index ≥ 0; Burnout only inside the barrel), then one per opening the bullet uncovered;
    /// none for an invalid result.</summary>
    public static IReadOnlyList<ChartMarker> Markers(Result r, UnitSet u, ChartAxis axis)
    {
        if (!ResultView.HasNumbers(r)) return [];
        var len = u.Result(Quantity.Length);
        var marks = new List<ChartMarker>();
        void Add(string key, int i)
        {
            if (i < 0 || i >= r.Points.Count) return;
            var pt = r.Points[i];
            marks.Add(new(Strings.Get(key), axis == ChartAxis.Time ? pt.time : len.FromBase(pt.xp)));
        }
        Add("Chart_MarkPmax", r.PointIdxPmax);
        if (axis == ChartAxis.Time && r.Pmax10Time > 0) marks.Add(new(Strings.Get("Chart_Mark10"), r.Pmax10Time));   // GRT: p/t only
        Add("Chart_MarkZ1", r.PointIdxZ1);
        Add("Chart_MarkZ2", r.PointIdxZ2);
        Add("Chart_Mark95", r.PointIdxBurnedEnergy95);
        if (r.BurnoutInBarrel && r.PointIdxBurnout >= 0 && r.PointIdxBurnout < r.Points.Count)   // past the muzzle the engine clamps it there
        {
            // Its value under the label, in the axis' terms: ms on p/t, bullet travel on p/x
            var pt = r.Points[r.PointIdxBurnout];
            marks.Add(new(Strings.Get("Chart_MarkBurnout"), axis == ChartAxis.Time ? pt.time : len.FromBase(pt.xp),
                axis == ChartAxis.Time ? ResultView.Ms(pt.time) : ResultView.Q(pt.xp, len, ResultView.Mask(len))));
        }
        foreach (var l in r.Leakage)   // GRT marks only the openings the bullet reached
            if (l.XsTime != 0)
                marks.Add(new(LeakText.Short(l.Type),   // GRT's label: the short type text, no index
                    axis == ChartAxis.Time ? l.XsTime : len.FromBase(r.xpOffset + l.XsPos)));   // XsPos is bullet travel; the axis is xp
        return marks;
    }

    /// <summary>GRT's pressure lines: Pmax absolute, −15 %, −25 %; none when no max. pressure is set.</summary>
    public static IReadOnlyList<ChartBand> Bands(double maxAllowedBar, UnitSet u)
    {
        if (maxAllowedBar <= 0) return [];
        var p = u.Result(Quantity.Pressure);
        return
        [
            new(Strings.Get("Chart_BandPmax"), p.FromBase(maxAllowedBar)),
            new(Strings.Get("Chart_Band15"), p.FromBase(maxAllowedBar * 0.85)),
            new(Strings.Get("Chart_Band25"), p.FromBase(maxAllowedBar * 0.75)),
        ];
    }

    public static string EnergyLabel(UnitSet u) => Strings.Format("Chart_EnergyAxis", u.Result(Quantity.Energy).Symbol);
}
