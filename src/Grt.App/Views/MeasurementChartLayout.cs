// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

public sealed record ChartTick(double Value, double At, string Label);
/// <summary>One plotted value: <paramref name="Shot"/> is the shot's index within its charge, from 0.</summary>
public sealed record ChartMarker(int Charge, int Shot, Point At, bool IsPressure, bool Hollow);
public sealed record ChartBracket(int Charge, double Left, double Right, double Y, string Label);
/// <summary>A charge's markers on the plot, inflated by a marker: hovering it shows the charge's info box.</summary>
public sealed record ChartCluster(int Charge, Rect Bounds);
/// <summary>The values under the pointer in a charge's view, in display units; null where the axis isn't drawn.</summary>
public sealed record ChartReadout(double Shot, double? Velocity, double? Pressure);
/// <summary>A charge's info box: its mass, then rows of cells: a header, one per shot (excluded in brackets), the averages.</summary>
public sealed record ChartInfo(string Title, IReadOnlyList<string[]> Rows);
/// <summary>One charge's shots joined in shot order, velocity or pressure.</summary>
public sealed record ChartShotLine(int Charge, bool IsPressure, IReadOnlyList<Point> Points);
/// <summary>The value at the left (velocity) or right (pressure) end of an average line in a charge's view, centred At.</summary>
public sealed record ChartAverageLabel(bool IsPressure, Point At, string Text);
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

    // GRT's axis rules, per quantity: a step that is a whole multiple of a base step for the unit, and room beyond the
    // data. All of them are null without values.

    /// <summary>The velocity axis: steps of 50 ft/s (5 m/s), at most 12 across the values, one to two steps of room
    /// below and above them.</summary>
    public static MeasurementChartAxis? Velocity(IEnumerable<double> values, UnitDef unit) =>
        Around(values, unit.Symbol == "ft/s" ? 50 : 5, 12);

    /// <summary>The pressure axis: steps of 5000 psi (250 bar), at most 10 across the values, room as the velocity's.</summary>
    public static MeasurementChartAxis? Pressure(IEnumerable<double> values, UnitDef unit) =>
        Around(values, unit.Symbol == "psi" ? 5000 : 250, 10);

    static MeasurementChartAxis? Around(IEnumerable<double> values, double stepBase, int cells)
    {
        if (Range(values) is not var (lo, hi)) return null;
        var step = Multiple(stepBase, hi - lo, cells);
        return new(Math.Max(0, step * Math.Floor(lo / step) - step), step * Math.Floor(hi / step) + 2 * step, step);
    }

    /// <summary>The charge mass axis over <paramref name="charges"/> charges: at least half a step beyond the values,
    /// and one step more on each side when there are several charges.</summary>
    public static MeasurementChartAxis? Masses(IEnumerable<double> values, UnitDef unit, int charges)
    {
        if (Range(values) is not var (lo, hi)) return null;
        var span = hi - lo;
        var grain = unit.Symbol == "grain";
        var stepBase = grain
            ? span < 0.5 - 1e-9 ? 0.05 : span < 2.5 - 1e-9 ? 0.1 : 0.25
            : span < 0.05 - 1e-9 ? 0.001 : span < 0.15 - 1e-9 ? 0.005 : 0.015;
        var step = Multiple(stepBase, span, 10);
        var min = step * Math.Floor((lo - step / 2) / step + 1e-9);
        var max = step * Math.Ceiling((hi + step / 2) / step - 1e-9);
        if (charges > 1)
        {
            min -= step;
            max += step;
        }
        return new(Math.Max(0, min), max, step);
    }

    static (double Lo, double Hi)? Range(IEnumerable<double> values)
    {
        var finite = values.Where(double.IsFinite).ToList();
        return finite.Count == 0 ? null : (finite.Min(), finite.Max());
    }

    static double Multiple(double stepBase, double span, int cells) =>
        stepBase * Math.Max(1, Math.Ceiling(span / (stepBase * cells) - 1e-9));

    /// <summary>Shot numbers 1 … n on whole steps, with a whole shot of room before the first and after the last.</summary>
    public static MeasurementChartAxis Shots(int n) => new(0, n + 1, ShotStep(n), true);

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
    public string Label(double v) => v.ToString("F" + Decimals(Step), CultureInfo.InvariantCulture);

    static int Decimals(double step)
    {
        var d = 0;
        while (d < 6 && Math.Abs(step * Math.Pow(10, d) - Math.Round(step * Math.Pow(10, d))) > 1e-6) d++;
        return d;
    }
}

/// <summary>The Measurement chart's geometry in pixels: x = charge mass, left axis velocity, right axis pressure.
/// Plotted are charges with a mass and at least one shot; values of 0 are not plotted. Excluded shots are hollow and
/// out of the average lines and the shot lines. In v~p each charge's shots are spread side by side and joined in shot
/// order. With a focused charge (GRT's charge view) x is the shot number instead, only that charge's shots are drawn,
/// velocity and pressure both, joined in shot order, and the average lines run flat with their value at the end; the
/// value axes stay those of all the charges.</summary>
public sealed class MeasurementChartLayout
{
    public const double Left = 60, Right = 60, Top = 30, Bottom = 40, Square = 6, BracketTick = 8;
    // the v~p brackets' height above the plot's bottom edge
    const double BracketRise = 32;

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
    public IReadOnlyList<ChartShotLine> ShotLines { get; private init; } = [];
    public IReadOnlyList<ChartAverageLabel> AverageLabels { get; private init; } = [];
    public IReadOnlyList<ChartCluster> Clusters { get; private init; } = [];
    public IReadOnlyList<ChartArrow> Arrows { get; private init; } = [];

    /// <summary>The charge whose cluster is under the pointer, the one centered nearest when they overlap; −1 none
    /// (and off the plot, where a zoom has pushed markers).</summary>
    public int ClusterAt(Point at) => !Plot.Contains(at) ? -1 :
        Clusters.Where(c => c.Bounds.Contains(at)).OrderBy(c => Math.Abs(c.Bounds.Center.X - at.X)).FirstOrDefault()?.Charge ?? -1;

    // how far from a marker's centre, across or down, the pointer still counts as on it
    const double MarkerReach = Square / 2 + 3;

    /// <summary>The marker under the pointer, the nearest of those within reach; null when none (and off the plot).</summary>
    public ChartMarker? MarkerAt(Point at) => !Plot.Contains(at) ? null :
        Markers.Where(m => Plot.Contains(m.At) && Math.Abs(m.At.X - at.X) <= MarkerReach && Math.Abs(m.At.Y - at.Y) <= MarkerReach)
            .OrderBy(m => ((Vector)(m.At - at)).SquaredLength).FirstOrDefault();

    // the info box's distance from the plot's top left corner, and between two boxes
    const double InfoInset = 8;

    /// <summary>Where an info box of size <paramref name="box"/> goes: the plot's top left, or right of the box
    /// <paramref name="beside"/>; kept on the plot, and inside a chart of <paramref name="chart"/>.</summary>
    public static Point InfoBoxAt(Rect plot, Size box, Size chart, Rect? beside = null)
    {
        var x = beside is { } b ? Math.Min(b.Right + InfoInset, plot.Right - box.Width) : plot.Left + InfoInset;
        return new(Math.Clamp(x, 0, Math.Max(0, chart.Width - box.Width)),
            Math.Clamp(plot.Top + InfoInset, 0, Math.Max(0, chart.Height - box.Height)));
    }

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
        var x = MeasurementChartAxis.Masses(charges.Select(c => p.Mass.FromBase(c.MassKg)), p.Mass, charges.Count)?.Window(z.X, z.CentreX);
        if (x == null) return new() { Plot = plot };
        var vel = p.Mode == ChartMode.P ? null
            : MeasurementChartAxis.Velocity(Values(charges, s => s.VelocityMs, p.Velocity), p.Velocity)?.Window(z.Y, z.CentreY);
        var pres = p.Mode == ChartMode.V ? null
            : MeasurementChartAxis.Pressure(Values(charges, s => s.PressureBar, p.Pressure), p.Pressure)?.Window(z.Y, z.CentreY);
        double Xc(ChartCharge c) => x.Map(p.Mass.FromBase(c.MassKg), plot.Left, plot.Right);
        double Yv(double ms) => vel!.Map(p.Velocity.FromBase(ms), plot.Bottom, plot.Top);
        double Yp(double bar) => pres!.Map(p.Pressure.FromBase(bar), plot.Bottom, plot.Top);

        var spread = p.Mode == ChartMode.VSpreadP;
        var markers = new List<ChartMarker>();
        var brackets = new List<ChartBracket>();
        var lines = new List<ChartShotLine>();
        // GRT's v~p: a charge's shots share a band of the plot's width, less where neighbouring charges are closer
        var band = 0.9 * plot.Width * z.X / (charges.Count + 1);
        var centres = charges.Select(Xc).Order().ToList();
        foreach (var gap in centres.Zip(centres.Skip(1), (a, b) => b - a).Where(g => g > 0.5))
            band = Math.Min(band, 0.9 * gap);
        foreach (var c in charges)
        {
            var n = c.Shots.Count;
            var slot = band / n;
            double Sx(int k) => Xc(c) + (spread ? (k - (n - 1) / 2.0) * slot : 0);
            var drawn = false;
            for (var k = 0; k < n; k++)
            {
                var s = c.Shots[k];
                if (vel != null && s.VelocityMs > 0) Add(new(c.Index, k, new Point(Sx(k), Yv(s.VelocityMs)), false, s.Excluded));
                if (pres != null && s.PressureBar > 0) Add(new(c.Index, k, new Point(Sx(k), Yp(s.PressureBar)), true, s.Excluded));
            }
            if (spread && drawn)
            {
                brackets.Add(new(c.Index, Sx(0) - Square / 2, Sx(n - 1) + Square / 2, plot.Bottom - BracketRise,
                    ResultView.ChargeNumber(c.MassKg, p.Mass)));
                if (vel != null) AddLine(lines, c, false, s => s.VelocityMs, Sx, Yv);
                if (pres != null) AddLine(lines, c, true, s => s.PressureBar, Sx, Yp);
            }

            void Add(ChartMarker m)
            {
                markers.Add(m);
                drawn = true;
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
            ShotLines = lines,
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
        // the value axes span all the charges, as GRT: they stay put from charge to charge
        var all = p.Charges.ToList();
        var x = MeasurementChartAxis.Shots(c.Shots.Count).Window(z.X, z.CentreX);
        var vel = MeasurementChartAxis.Velocity(Values(all, s => s.VelocityMs, p.Velocity), p.Velocity)?.Window(z.Y, z.CentreY);
        var pres = MeasurementChartAxis.Pressure(Values(all, s => s.PressureBar, p.Pressure), p.Pressure)?.Window(z.Y, z.CentreY);
        // a charge without values of a quantity has no axis for it
        if (!c.Shots.Any(s => s.VelocityMs > 0)) vel = null;
        if (!c.Shots.Any(s => s.PressureBar > 0)) pres = null;
        double Xs(int k) => x.Map(k + 1, plot.Left, plot.Right);
        double Yv(double ms) => vel!.Map(p.Velocity.FromBase(ms), plot.Bottom, plot.Top);
        double Yp(double bar) => pres!.Map(p.Pressure.FromBase(bar), plot.Bottom, plot.Top);
        var markers = new List<ChartMarker>();
        for (var k = 0; k < c.Shots.Count; k++)
        {
            var s = c.Shots[k];
            if (vel != null && s.VelocityMs > 0) markers.Add(new(c.Index, k, new Point(Xs(k), Yv(s.VelocityMs)), false, s.Excluded));
            if (pres != null && s.PressureBar > 0) markers.Add(new(c.Index, k, new Point(Xs(k), Yp(s.PressureBar)), true, s.Excluded));
        }
        var lines = new List<ChartShotLine>();
        if (vel != null) AddLine(lines, c, false, s => s.VelocityMs, Xs, Yv);
        if (pres != null) AddLine(lines, c, true, s => s.PressureBar, Xs, Yp);
        // the average lines stop half a shot's room short of each edge, their value centred on the end
        var inset = plot.Width / (2 * (c.Shots.Count + 1));
        var labels = new List<ChartAverageLabel>();
        var velocityLine = vel == null ? [] : Flat(s => s.VelocityMs, Yv, false, p.Velocity);
        var pressureLine = pres == null ? [] : Flat(s => s.PressureBar, Yp, true, p.Pressure);
        return new()
        {
            Plot = plot,
            IsEmpty = false,
            IsShotView = true,
            X = x,
            Velocity = vel,
            Pressure = pres,
            // only real shot numbers: none for the room at the ends
            XTicks = Ticks(x, plot.Left, plot.Right).Where(t => t.Value >= 1 && t.Value <= c.Shots.Count).ToList(),
            VelocityTicks = Ticks(vel, plot.Bottom, plot.Top),
            PressureTicks = Ticks(pres, plot.Bottom, plot.Top),
            Markers = markers,
            Arrows = ArrowsFor(z, plot),
            ShotLines = lines,
            AverageLabels = labels,
            VelocityLine = velocityLine,
            PressureLine = pressureLine,
        };

        // Flat at the average of the included shots with a value.
        List<Point> Flat(Func<Shot, double> value, Func<double, double> y, bool isPressure, UnitDef unit)
        {
            var v = c.Shots.Where(s => !s.Excluded).Select(value).Where(v => v > 0).ToList();
            if (v.Count == 0) return [];
            var avg = v.Average();
            Point from = new(plot.Left + inset, y(avg)), to = new(plot.Right - inset, y(avg));
            labels.Add(new(isPressure, isPressure ? to : from,
                $"{unit.FromBase(avg).ToString("0.0", CultureInfo.InvariantCulture)} {unit.Symbol}"));
            return [from, to];
        }
    }

    // Through the charge's included shots with a value, in shot order; an excluded shot is stepped over.
    static void AddLine(List<ChartShotLine> lines, ChartCharge c, bool isPressure, Func<Shot, double> value,
        Func<int, double> x, Func<double, double> y)
    {
        var points = c.Shots.Select((s, k) => (s, k)).Where(t => !t.s.Excluded && value(t.s) > 0)
            .Select(t => new Point(x(t.k), y(value(t.s)))).ToList();
        if (points.Count > 1) lines.Add(new(c.Index, isPressure, points));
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
