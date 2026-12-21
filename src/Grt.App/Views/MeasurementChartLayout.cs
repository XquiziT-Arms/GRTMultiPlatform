// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

public sealed record ChartTick(double Value, double At, string Label);
public sealed record ChartMarker(int Charge, Point At, bool IsPressure, bool Hollow);
public sealed record ChartBracket(int Charge, double Left, double Right, double Y, string Label);
/// <summary>A charge's markers on the plot, inflated by a marker: hovering it shows the charge's info box.</summary>
public sealed record ChartCluster(int Charge, Rect Bounds);
/// <summary>The values under the pointer in a charge's view, in display units; null where the axis isn't drawn.</summary>
public sealed record ChartReadout(double Shot, double? Velocity, double? Pressure);
/// <summary>A charge's info box: its mass, then rows of cells: a header, one per shot (excluded in brackets), the averages.</summary>
public sealed record ChartInfo(string Title, IReadOnlyList<string[]> Rows);
/// <summary>A scroll arrow on the plot's edge: Side 'L', 'R', 'T' or 'B'.</summary>
public sealed record ChartArrow(char Side, Rect At);

/// <summary>GRT's chart zoom, view state: X and Y from 1 to 10, and the middle of the view as a fraction of each full
/// axis (Y from the bottom). The wheel zooms about the view's middle, not the pointer, as GRT.</summary>
public sealed record ChartZoom(double X = 1, double Y = 1, double CentreX = 0.5, double CentreY = 0.5)
{
    public const double Step = 1.25, Max = 10;
    public static readonly ChartZoom None = new();

    public bool IsZoomed => X > 1 || Y > 1;

    /// <summary>Wheel steps in (positive) or out on the axes chosen (GRT: Shift only y, Ctrl only x).</summary>
    public ChartZoom Wheel(int steps, bool x = true, bool y = true)
    {
        var f = Math.Pow(Step, steps);
        return (this with { X = x ? Math.Clamp(X * f, 1, Max) : X, Y = y ? Math.Clamp(Y * f, 1, Max) : Y }).Inside();
    }

    /// <summary>A drag by <paramref name="by"/> pixels on a plot of <paramref name="plot"/>: the view follows the pointer.</summary>
    public ChartZoom Pan(Vector by, Size plot) =>
        (this with { CentreX = CentreX - by.X / (plot.Width * X), CentreY = CentreY + by.Y / (plot.Height * Y) }).Inside();

    /// <summary>One step of a scroll arrow: 1/16 of the plot.</summary>
    public ChartZoom Scroll(char side) => (side switch
    {
        'L' => this with { CentreX = CentreX - 1 / (16 * X) },
        'R' => this with { CentreX = CentreX + 1 / (16 * X) },
        'T' => this with { CentreY = CentreY + 1 / (16 * Y) },
        'B' => this with { CentreY = CentreY - 1 / (16 * Y) },
        _ => this,
    }).Inside();

    ChartZoom Inside() => this with
    {
        CentreX = Math.Clamp(CentreX, 0.5 / X, 1 - 0.5 / X),
        CentreY = Math.Clamp(CentreY, 0.5 / Y, 1 - 0.5 / Y),
    };
}

/// <summary>An axis over display values, stepped 1, 2 or 5 × 10ⁿ.</summary>
public sealed record MeasurementChartAxis(double Min, double Max, double Step, bool Whole = false)
{
    /// <summary>The values' range plus 5 % each side, or ± 1 display unit around a single value; null without values.</summary>
    public static MeasurementChartAxis? Of(IReadOnlyCollection<double> values)
    {
        var finite = values.Where(double.IsFinite).ToList();
        if (finite.Count == 0) return null;
        double lo = finite.Min(), hi = finite.Max();
        if (hi == lo)
        {
            lo -= 1;
            hi += 1;
        }
        else
        {
            var margin = (hi - lo) * 0.05;
            lo -= margin;
            hi += margin;
        }
        return new(lo, hi, RoundStep((hi - lo) / 5));
    }

    /// <summary>Shot numbers 1 … n, half a shot each side, on whole steps.</summary>
    public static MeasurementChartAxis Shots(int n) => new(0.5, n + 0.5, ShotStep(n), true);

    static double ShotStep(double span) => Math.Max(1, RoundStep(span / 8));

    /// <summary>The part of the axis a zoom shows: 1/<paramref name="zoom"/> of it around <paramref name="centre"/>
    /// (a fraction from Min), re-stepped.</summary>
    public MeasurementChartAxis Window(double zoom, double centre)
    {
        if (zoom <= 1) return this;
        var span = (Max - Min) / zoom;
        var lo = Min + centre * (Max - Min) - span / 2;
        return this with { Min = lo, Max = lo + span, Step = Whole ? ShotStep(span) : RoundStep(span / 5) };
    }

    static double RoundStep(double raw)
    {
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var n = raw / magnitude;
        return (n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10) * magnitude;
    }

    const int MaxTicks = 100;

    public IEnumerable<double> Ticks()
    {
        if (!double.IsFinite(Min) || !double.IsFinite(Max) || !double.IsFinite(Step) || Step <= 0) yield break;
        var first = Math.Ceiling(Min / Step - 1e-9);
        // Counted, not stepped by a double: beyond 2^53 a double counter stops changing
        for (var i = 0; i < MaxTicks; i++)
        {
            var v = (first + i) * Step;
            if (!(v <= Max + Step * 1e-9)) yield break;
            yield return v == 0 ? 0 : v;   // no "-0"
        }
    }

    /// <summary>A value's pixel between <paramref name="from"/> (at Min) and <paramref name="to"/> (at Max).</summary>
    public double Map(double v, double from, double to) => from + (v - Min) / (Max - Min) * (to - from);

    /// <summary>The value at a pixel: the inverse of <see cref="Map"/>.</summary>
    public double Unmap(double at, double from, double to) => Min + (at - from) / (to - from) * (Max - Min);

    /// <summary>As many decimals as the step needs.</summary>
    public string Label(double v) =>
        v.ToString("F" + Math.Max(0, -(int)Math.Floor(Math.Log10(Step) + 1e-9)), CultureInfo.InvariantCulture);
}

/// <summary>The Measurement chart's geometry in pixels: x = charge mass, left axis velocity, right axis pressure.
/// Plotted are charges with a mass and at least one shot; values of 0 are not plotted. Excluded shots are hollow and
/// out of the average lines. With a focused charge (GRT's charge view) x is the shot number instead, only that
/// charge's shots are drawn, velocity and pressure both, and the average lines run flat across.</summary>
public sealed class MeasurementChartLayout
{
    public const double Left = 60, Right = 60, Top = 30, Bottom = 40, Spread = 6, Square = 6;

    public Rect Plot { get; private init; }
    public bool IsEmpty { get; private init; } = true;
    /// <summary>A charge's own view: x is the shot number.</summary>
    public bool IsShotView { get; private init; }
    public MeasurementChartAxis? X { get; private init; }
    public MeasurementChartAxis? Velocity { get; private init; }
    public MeasurementChartAxis? Pressure { get; private init; }
    public IReadOnlyList<ChartTick> XTicks { get; private init; } = [];
    public IReadOnlyList<ChartTick> VelocityTicks { get; private init; } = [];
    public IReadOnlyList<ChartTick> PressureTicks { get; private init; } = [];
    public IReadOnlyList<ChartMarker> Markers { get; private init; } = [];
    public IReadOnlyList<ChartBracket> Brackets { get; private init; } = [];
    public IReadOnlyList<Point> VelocityLine { get; private init; } = [];
    public IReadOnlyList<Point> PressureLine { get; private init; } = [];
    public IReadOnlyList<ChartCluster> Clusters { get; private init; } = [];
    public IReadOnlyList<ChartArrow> Arrows { get; private init; } = [];

    /// <summary>The charge whose cluster is under the pointer, the one centered nearest when they overlap; −1 none
    /// (and off the plot, where a zoom has pushed markers).</summary>
    public int ClusterAt(Point at) => !Plot.Contains(at) ? -1 :
        Clusters.Where(c => c.Bounds.Contains(at)).OrderBy(c => Math.Abs(c.Bounds.Center.X - at.X)).FirstOrDefault()?.Charge ?? -1;

    /// <summary>The scroll arrow under the pointer, or null.</summary>
    public char? ArrowAt(Point at) => Arrows.FirstOrDefault(a => a.At.Contains(at))?.Side;

    const double ArrowSize = 16;

    // ◀ ▶ mid-height when x is zoomed, ▲ ▼ mid-width when y is.
    static List<ChartArrow> ArrowsFor(ChartZoom z, Rect plot)
    {
        var arrows = new List<ChartArrow>();
        double cx = plot.Center.X - ArrowSize / 2, cy = plot.Center.Y - ArrowSize / 2;
        if (z.X > 1)
        {
            arrows.Add(new('L', new Rect(plot.Left + 2, cy, ArrowSize, ArrowSize)));
            arrows.Add(new('R', new Rect(plot.Right - 2 - ArrowSize, cy, ArrowSize, ArrowSize)));
        }
        if (z.Y > 1)
        {
            arrows.Add(new('T', new Rect(cx, plot.Top + 2, ArrowSize, ArrowSize)));
            arrows.Add(new('B', new Rect(cx, plot.Bottom - 2 - ArrowSize, ArrowSize, ArrowSize)));
        }
        return arrows;
    }

    /// <summary>Shot, velocity and pressure under the pointer in a charge's view; null elsewhere or off the plot.</summary>
    public ChartReadout? ReadoutAt(Point at) =>
        !IsShotView || IsEmpty || !Plot.Contains(at) ? null : new(
            X!.Unmap(at.X, Plot.Left, Plot.Right),
            Velocity?.Unmap(at.Y, Plot.Bottom, Plot.Top),
            Pressure?.Unmap(at.Y, Plot.Bottom, Plot.Top));

    /// <summary>The info box of the charge at <paramref name="index"/>; null when there is none.</summary>
    public static ChartInfo? Info(MeasurementChartPicture p, int index)
    {
        if (p.Charges.FirstOrDefault(c => c.Index == index) is not { } c) return null;
        string V(double ms) => ms > 0 ? p.Velocity.FromBase(ms).ToString("0.0", CultureInfo.InvariantCulture) : "";
        string P(double bar) => bar > 0 ? p.Pressure.FromBase(bar).ToString("0.0", CultureInfo.InvariantCulture) : "";
        double Avg(Func<Shot, double> value) =>
            c.Shots.Where(s => !s.Excluded).Select(value).Where(v => v > 0).DefaultIfEmpty(0).Average();
        var rows = new List<string[]> { new[] { "#", p.Velocity.Symbol, p.Pressure.Symbol } };
        rows.AddRange(c.Shots.Select((s, k) => new[] { s.Excluded ? $"({k + 1})" : $"{k + 1}", V(s.VelocityMs), P(s.PressureBar) }));
        rows.Add([Strings.Get("Appendix_Avg"), V(Avg(s => s.VelocityMs)), P(Avg(s => s.PressureBar))]);
        return new($"{ResultView.ChargeNumber(c.MassKg, p.Mass)} {p.Mass.Label}", rows);
    }

    public static MeasurementChartLayout Of(MeasurementChartPicture p, Size size, ChartZoom? zoom = null)
    {
        var z = zoom ?? ChartZoom.None;
        var plot = new Rect(Left, Top, Math.Max(0, size.Width - Left - Right), Math.Max(0, size.Height - Top - Bottom));
        if (plot.Width < 40 || plot.Height < 40) return new() { Plot = plot, IsShotView = p.Focus >= 0 };
        if (p.Focus >= 0) return ShotView(p, plot, z);
        var charges = p.Charges.Where(c => c.MassKg > 0 && c.Shots.Count > 0).ToList();
        if (charges.Count == 0) return new() { Plot = plot };
        var x = MeasurementChartAxis.Of(charges.Select(c => p.Mass.FromBase(c.MassKg)).ToList())?.Window(z.X, z.CentreX);
        if (x == null) return new() { Plot = plot };
        var vel = p.Mode == ChartMode.P ? null
            : MeasurementChartAxis.Of(Values(charges, s => s.VelocityMs, p.Velocity))?.Window(z.Y, z.CentreY);
        var pres = p.Mode == ChartMode.V ? null
            : MeasurementChartAxis.Of(Values(charges, s => s.PressureBar, p.Pressure))?.Window(z.Y, z.CentreY);
        double Xc(ChartCharge c) => x.Map(p.Mass.FromBase(c.MassKg), plot.Left, plot.Right);
        double Yv(double ms) => vel!.Map(p.Velocity.FromBase(ms), plot.Bottom, plot.Top);
        double Yp(double bar) => pres!.Map(p.Pressure.FromBase(bar), plot.Bottom, plot.Top);

        var spread = p.Mode == ChartMode.VSpreadP;
        var markers = new List<ChartMarker>();
        var brackets = new List<ChartBracket>();
        foreach (var c in charges)
        {
            var n = c.Shots.Count;
            double Sx(int k) => Xc(c) + (spread ? (k - (n - 1) / 2.0) * Spread : 0);
            var lowest = double.NaN;   // the lowest marker on screen (largest y)
            for (var k = 0; k < n; k++)
            {
                var s = c.Shots[k];
                if (vel != null && s.VelocityMs > 0) Add(new(c.Index, new Point(Sx(k), Yv(s.VelocityMs)), false, s.Excluded));
                if (pres != null && s.PressureBar > 0) Add(new(c.Index, new Point(Sx(k), Yp(s.PressureBar)), true, s.Excluded));
            }
            if (spread && !double.IsNaN(lowest))
                brackets.Add(new(c.Index, Sx(0) - Square / 2, Sx(n - 1) + Square / 2, Math.Min(plot.Bottom, lowest + Square),
                    ResultView.ChargeNumber(c.MassKg, p.Mass)));

            void Add(ChartMarker m)
            {
                markers.Add(m);
                lowest = double.IsNaN(lowest) ? m.At.Y : Math.Max(lowest, m.At.Y);
            }
        }

        return new()
        {
            Plot = plot,
            IsEmpty = false,
            X = x,
            Velocity = vel,
            Pressure = pres,
            XTicks = Ticks(x, plot.Left, plot.Right),
            VelocityTicks = Ticks(vel, plot.Bottom, plot.Top),
            PressureTicks = Ticks(pres, plot.Bottom, plot.Top),
            Markers = markers,
            Brackets = brackets,
            Clusters = markers.GroupBy(m => m.Charge).Select(g => new ChartCluster(g.Key, Bounds(g))).ToList(),
            Arrows = ArrowsFor(z, plot),
            VelocityLine = vel == null ? [] : Line(charges, s => s.VelocityMs, Xc, Yv),
            PressureLine = pres == null ? [] : Line(charges, s => s.PressureBar, Xc, Yp),
        };
    }

    static MeasurementChartLayout ShotView(MeasurementChartPicture p, Rect plot, ChartZoom z)
    {
        var c = p.Charges.FirstOrDefault(c => c.Index == p.Focus);
        if (c == null || c.Shots.Count == 0) return new() { Plot = plot, IsShotView = true };
        List<ChartCharge> one = [c];
        var x = MeasurementChartAxis.Shots(c.Shots.Count).Window(z.X, z.CentreX);
        var vel = MeasurementChartAxis.Of(Values(one, s => s.VelocityMs, p.Velocity))?.Window(z.Y, z.CentreY);
        var pres = MeasurementChartAxis.Of(Values(one, s => s.PressureBar, p.Pressure))?.Window(z.Y, z.CentreY);
        double Xs(int k) => x.Map(k + 1, plot.Left, plot.Right);
        double Yv(double ms) => vel!.Map(p.Velocity.FromBase(ms), plot.Bottom, plot.Top);
        double Yp(double bar) => pres!.Map(p.Pressure.FromBase(bar), plot.Bottom, plot.Top);
        var markers = new List<ChartMarker>();
        for (var k = 0; k < c.Shots.Count; k++)
        {
            var s = c.Shots[k];
            if (vel != null && s.VelocityMs > 0) markers.Add(new(c.Index, new Point(Xs(k), Yv(s.VelocityMs)), false, s.Excluded));
            if (pres != null && s.PressureBar > 0) markers.Add(new(c.Index, new Point(Xs(k), Yp(s.PressureBar)), true, s.Excluded));
        }
        return new()
        {
            Plot = plot,
            IsEmpty = false,
            IsShotView = true,
            X = x,
            Velocity = vel,
            Pressure = pres,
            XTicks = Ticks(x, plot.Left, plot.Right),
            VelocityTicks = Ticks(vel, plot.Bottom, plot.Top),
            PressureTicks = Ticks(pres, plot.Bottom, plot.Top),
            Markers = markers,
            Arrows = ArrowsFor(z, plot),
            VelocityLine = vel == null ? [] : Flat(c, s => s.VelocityMs, Yv),
            PressureLine = pres == null ? [] : Flat(c, s => s.PressureBar, Yp),
        };

        // Across the plot at the average of the included shots with a value.
        List<Point> Flat(ChartCharge c, Func<Shot, double> value, Func<double, double> y) =>
            c.Shots.Where(s => !s.Excluded).Select(value).Where(v => v > 0).ToList() is { Count: > 0 } v
                ? [new(plot.Left, y(v.Average())), new(plot.Right, y(v.Average()))]
                : [];
    }

    static Rect Bounds(IEnumerable<ChartMarker> markers)
    {
        var xs = markers.Select(m => m.At.X).ToList();
        var ys = markers.Select(m => m.At.Y).ToList();
        return new Rect(xs.Min() - Square, ys.Min() - Square, xs.Max() - xs.Min() + 2 * Square, ys.Max() - ys.Min() + 2 * Square);
    }

    // Every plotted shot's value above 0 in display units, excluded ones too: they are drawn hollow.
    static List<double> Values(List<ChartCharge> charges, Func<Shot, double> value, UnitDef unit) =>
        charges.SelectMany(c => c.Shots).Select(value).Where(v => v > 0).Select(unit.FromBase).ToList();

    static List<ChartTick> Ticks(MeasurementChartAxis? axis, double from, double to) =>
        axis == null ? [] : axis.Ticks().Select(v => new ChartTick(v, axis.Map(v, from, to), axis.Label(v))).ToList();

    // Through each charge's average over its included shots with a value, in mass order.
    static List<Point> Line(List<ChartCharge> charges, Func<Shot, double> value, Func<ChartCharge, double> x, Func<double, double> y) =>
        charges.Select(c => (c, v: c.Shots.Where(s => !s.Excluded).Select(value).Where(v => v > 0).ToList()))
            .Where(t => t.v.Count > 0)
            .Select(t => new Point(x(t.c), y(t.v.Average())))
            .OrderBy(pt => pt.X)
            .ToList();
}
