// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>A shot's velocity curve on the plot, in point order.</summary>
public sealed record TrackCurve(int Shot, IReadOnlyList<Point> Points, bool Highlight);
/// <summary>The MenuValue marker: a dashed vertical line at X with the column's name.</summary>
public sealed record TrackMarker(double X, string Label);
/// <summary>A tracking point on the plot: its shot and index.</summary>
public sealed record TrackHit(int Shot, int Point, Point At);
/// <summary>The hover box: time, velocity, distance, and where it goes.</summary>
public sealed record TrackReadout(IReadOnlyList<string> Lines, Rect Box, double LineHeight);
/// <summary>A distance label on the highlighted shot's curve.</summary>
public sealed record TrackLabel(Point At, string Text);

/// <summary>GRT's tracking diagram geometry (RenderProjectileTracks): velocity up the
/// left in steps of 5 m/s, time along the bottom, distance along the top in steps of 2.5 m, one curve per shot with the
/// highlighted one last, the MenuValue marker. Ranges cover every point of every shot. Pure; text is measured by the
/// caller's function. Never divides by zero: a series without time or distance puts everything at the left edge.</summary>
public sealed class TrackDiagramLayout
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const double TimeTickSpacing = 100, VelocityStep0 = 5, DistanceStep0 = 2.5, Huge = 1e100;

    readonly TrackDiagramPicture _p;
    readonly Func<string, Size> _measure;

    public Rect Plot { get; }
    public double MaxTime { get; }
    public double MaxVelo { get; }
    public double MaxDist { get; }
    public double MinVelo { get; }
    /// <summary>The velocity axis in m/s: one grid line per step from YMin to YMax.</summary>
    public double YMin { get; }
    public double YMax { get; }
    /// <summary>The velocity grid's step in m/s.</summary>
    public double VelocityStep { get; }
    /// <summary>The distance grid's step in the shown unit (m or yd).</summary>
    public double DistanceStep { get; }
    public bool IsEmpty { get; }
    public IReadOnlyList<ChartTick> VelocityTicks { get; }
    public IReadOnlyList<ChartTick> TimeTicks { get; }
    /// <summary>Dashed vertical lines; Label "" where the label would overflow the plot's right edge.</summary>
    public IReadOnlyList<ChartTick> DistanceTicks { get; }
    public IReadOnlyList<TrackCurve> Curves { get; }
    public TrackMarker? Marker { get; }

    TrackDiagramLayout(TrackDiagramPicture p, Size size, Func<string, Size> measure)
    {
        _p = p;
        _measure = measure;
        var digits = measure("00000");
        double side = digits.Width + 10, edge = Math.Round(digits.Height * 1.45, MidpointRounding.AwayFromZero);
        Plot = new Rect(side, edge, Math.Max(0, size.Width - 2 * side), Math.Max(0, size.Height - 2 * edge));

        var all = p.Tracks.SelectMany(t => t).ToList();
        // a value that isn't a finite number (or is too big to step) draws nothing, as an empty series
        var bad = !all.All(t => double.IsFinite(t.TimeMs) && Math.Abs(t.VelocityMs) < Huge && Math.Abs(t.DistM) < Huge);
        if (bad) all = [];
        IsEmpty = all.Count == 0;
        MaxTime = IsEmpty ? 0 : all.Max(t => t.TimeMs);
        MaxVelo = IsEmpty ? 0 : all.Max(t => t.VelocityMs);
        MaxDist = IsEmpty ? 0 : all.Max(t => t.DistM);
        MinVelo = IsEmpty ? 0 : all.Min(t => t.VelocityMs);

        // GRT: step 5, +5 while more than 8 steps; ymin's exact rounding is unknown, so it snaps to a step too
        var step = StepFor(MaxVelo - MinVelo, VelocityStep0, 8);
        VelocityStep = step;
        YMin = Math.Floor((MinVelo - step) / step) * step;
        YMax = Math.Ceiling((MaxVelo + step) / step) * step;
        var vticks = new List<ChartTick>();
        for (var k = 0; YMin + k * step <= YMax + step / 1000; k++)
        {
            var v = YMin + k * step;
            vticks.Add(new(v, Y(v), p.Velocity.FromBase(v).ToString("0", Inv)));
        }
        VelocityTicks = vticks;

        var count = Math.Max(1, (int)Math.Round(Plot.Width / TimeTickSpacing, MidpointRounding.AwayFromZero));
        TimeTicks = MaxTime > 0
            ? Enumerable.Range(0, count + 1).Select(i => MaxTime * i / count).Select(t => new ChartTick(t, X(t), t.ToString("0.0", Inv) + " ms")).ToList()
            : [new ChartTick(0, Plot.Left, "0.0 ms")];

        // GRT steps 2.5 m and shows them converted (2.7 yd, 5.5 yd, …); we step 2.5 in the shown unit
        var (symbol, metres) = p.Range;
        var shownMax = MaxDist / metres;
        var dstep = StepFor(shownMax, DistanceStep0, 12);
        DistanceStep = dstep;
        var dticks = new List<ChartTick>();
        if (MaxDist > 0)
            for (var k = 0; k * dstep <= shownMax + dstep / 1000; k++)
            {
                var d = k * dstep * metres;
                var x = XDist(d);
                var label = (k * dstep).ToString("0.#", Inv) + " " + symbol;
                dticks.Add(new(d, x, x + measure(label).Width / 2 > Plot.Right ? "" : label));
            }
        DistanceTicks = dticks;

        List<int> order = bad ? [] : Enumerable.Range(0, p.Tracks.Count).Where(i => i != p.Highlight).ToList();
        if (!bad && p.Highlight >= 0 && p.Highlight < p.Tracks.Count) order.Add(p.Highlight);
        Curves = order.Select(i => new TrackCurve(i, p.Tracks[i].Select(t => new Point(X(t.TimeMs), Y(t.VelocityMs))).ToList(), i == p.Highlight)).ToList();

        if (!bad && MenuDistance(p.MenuValue) * TrackDiagramPicture.RangeOf(p.MenuUnit).Metres is var md and > 0 && MaxDist > 0)
            Marker = new(XDist(md), p.MenuValue);
    }

    /// <summary>GRT's "start at the base step, add it while range / step &gt; most", worked out directly so a huge
    /// range can't spin; the first guess is nudged (a few steps at most) to match the loop's floating-point result
    /// exactly. Past 2^52 a step of 1 no longer changes n, so the first guess stands.</summary>
    internal static double StepFor(double range, double baseStep, double most)
    {
        var n = Math.Max(1, Math.Ceiling(range / (baseStep * most)));
        if (n >= 4503599627370496d) return n * baseStep;
        for (var i = 0; i < 4 && n > 1 && range / ((n - 1) * baseStep) <= most; i++) n--;
        for (var i = 0; i < 4 && range / (n * baseStep) > most; i++) n++;
        return n * baseStep;
    }

    public static TrackDiagramLayout Of(TrackDiagramPicture p, Size size, Func<string, Size> measure) => new(p, size, measure);

    double X(double timeMs) => Plot.Left + (MaxTime > 0 ? timeMs * Plot.Width / MaxTime : 0);
    double XDist(double m) => Plot.Left + (MaxDist > 0 ? Plot.Width / MaxDist * m : 0);
    double Y(double ms) => Plot.Top + Plot.Height - (ms - YMin) * Plot.Height / (YMax - YMin);

    /// <summary>Xojo's Val of MenuValue without its "V": the leading number, 0 when there is none.</summary>
    static double MenuDistance(string menuValue)
    {
        var s = menuValue.Length > 1 ? menuValue[1..] : "";
        var n = 0;
        while (n < s.Length && (char.IsAsciiDigit(s[n]) || s[n] == '.')) n++;
        return double.TryParse(s[..n], NumberStyles.Float, Inv, out var v) ? v : 0;
    }

    /// <summary>The tracking point nearest the pointer over all shots, by screen distance; null off the plot or without points.</summary>
    public TrackHit? Nearest(Point at)
    {
        if (!Plot.Contains(at)) return null;
        TrackHit? best = null;
        var bestD = double.MaxValue;
        foreach (var c in Curves)
            for (var i = 0; i < c.Points.Count; i++)
            {
                var v = c.Points[i] - at;
                var d = v.X * v.X + v.Y * v.Y;
                if (d < bestD) (bestD, best) = (d, new TrackHit(c.Shot, i, c.Points[i]));
            }
        return best;
    }

    /// <summary>The hover box for a point: time (ms), velocity (display unit), distance (series unit), at (left+18, top+18),
    /// widest line + 16 wide and three lines + 16 high (GRT's mousetip box).</summary>
    public TrackReadout Readout(TrackHit hit)
    {
        var t = _p.Tracks[hit.Shot][hit.Point];
        var (symbol, metres) = _p.Range;
        string[] lines =
        [
            t.TimeMs.ToString("0.00", Inv) + " ms",
            _p.Velocity.FromBase(t.VelocityMs).ToString("0.0", Inv) + " " + _p.Velocity.Symbol,
            (t.DistM / metres).ToString("0.00", Inv) + " " + symbol,
        ];
        var sizes = lines.Select(_measure).ToList();
        var lineH = sizes.Max(s => s.Height);
        return new(lines, new Rect(Plot.Left + 18, Plot.Top + 18, sizes.Max(s => s.Width) + 16, 3 * lineH + 16), lineH);
    }

    /// <summary>Labels on a shot's curve: its first and last points with their distance, and each point where the distance
    /// in the series' unit passes a multiple of 10, labeled with that multiple. None for a shot not drawn.</summary>
    public IReadOnlyList<TrackLabel> DistanceLabels(int shot)
    {
        if (Curves.FirstOrDefault(c => c.Shot == shot) is not { Points.Count: > 0 } curve) return [];
        var (symbol, metres) = _p.Range;
        var d = _p.Tracks[shot].Select(t => t.DistM / metres).ToList();
        var labels = new SortedDictionary<int, string>();
        for (var i = 1; i < d.Count; i++)
            if (Math.Floor(d[i] / 10) > Math.Floor(d[i - 1] / 10))
                labels[i] = (Math.Floor(d[i] / 10) * 10).ToString("0", Inv) + " " + symbol;
        labels[0] = d[0].ToString("0", Inv) + " " + symbol;
        labels[d.Count - 1] = d[^1].ToString("0", Inv) + " " + symbol;
        return labels.Select(kv => new TrackLabel(curve.Points[kv.Key], kv.Value)).ToList();
    }
}
