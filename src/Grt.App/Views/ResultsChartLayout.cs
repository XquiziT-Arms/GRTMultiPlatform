// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>Which y axis a results-diagram line belongs to: pressure left, velocity right, energy on a second right axis.</summary>
public enum ResultsChartAxis { Pressure, Velocity, Energy }

/// <summary>The palette color a part of the results diagram takes (ChartPainter.Palette; a trace with its own color
/// carries it as Hex instead).</summary>
public enum ResultsChartRole { Pressure, Velocity, Energy, Danger, Derived, Fg, BandText, Trace, AreaPmax, AreaPmax15, AreaPmax25 }

/// <summary>One drawn line, in drawing order. Curve is the source curve's (or trace's) index; the arrays are the
/// curve's own (a trace's after the Hermite thinning). Alpha 1 is the color as it is.</summary>
public sealed record ResultsChartLine(string Quantity, int Curve, double[] X, double[] Y, ResultsChartAxis Axis,
    ResultsChartRole Role, string? Hex, double Alpha, float Width, bool Dashed, bool Smooth, string? Legend);

/// <summary>A Pmax line: its label at the left, above the line or below it when there is no room.</summary>
public sealed record ResultsChartBand(double Pressure, string Label, double Alpha, bool Dashed, bool Below);

/// <summary>A pressure zone filled behind the curves (Gordon's): between two pressures across the whole plot; To null
/// runs up to the plot's top edge.</summary>
public sealed record ResultsChartArea(double From, double? To, ResultsChartRole Role);

/// <summary>An engine marker: a dotted vertical line, its label on the row above the plot (0 = the lowest), and its
/// value (Burnout's) just inside the plot's top edge.</summary>
public sealed record ResultsChartMarker(double X, string Label, string? Value, int Row);

/// <summary>An axis' range as ScottPlot's AutoScale (for x) leaves it.</summary>
public readonly record struct ResultsChartRange(double Min, double Max);

/// <summary>A tick on an axis: its value and ScottPlot's label for it.</summary>
public sealed record ResultsChartTick(double Value, string Label);

/// <summary>What ScottPlot's render gives the diagram at one pixel size (ChartPainter.Frame): the plot's data area
/// in figure pixels, each axis' major ticks, the side panels' widths (the energy axis sits right of the velocity
/// one) and the text sizes in pixels (ticks, axis titles, marker labels).</summary>
public sealed record ResultsChartFrame(double Left, double Top, double Right, double Bottom,
    IReadOnlyList<ResultsChartTick> XTicks, IReadOnlyList<ResultsChartTick> PressureTicks,
    IReadOnlyList<ResultsChartTick> VelocityTicks, IReadOnlyList<ResultsChartTick> EnergyTicks,
    double LeftWidth, double RightWidth, double EnergyWidth, double BottomHeight,
    double TickFont, double AxisFont, double MarkerFont);

/// <summary>GMP's results diagram without drawing: what ChartPainter puts on its ScottPlot
/// plot, and what GMP Web paints the same diagram from: the lines in drawing order with their colors, widths and dashes,
/// GRT's energy squares, the thinned traces, the pressure zones, the Pmax bands and their label sides, the marker label rows and the top
/// margin they need, the legend (Compare with GRT heat loss note in BNP1 mode), the axis titles and the axes' ranges. Sizes are pixels at the
/// size given (0 = unknown: the 800 × 400 estimate), text sizes times <see cref="TextScale"/>.</summary>
public sealed record ResultsChartLayout(
    double Width, double Height, double TextScale, ChartAxis Axis,
    string XLabel, string PressureLabel, string VelocityLabel, string EnergyLabel,
    IReadOnlyList<ResultsChartLine> Lines, IReadOnlyList<int> EnergySquares, int EnergySquaresCurve,
    IReadOnlyList<ResultsChartBand> Bands, IReadOnlyList<ResultsChartMarker> Markers, double TopMargin, bool ShowLegend,
    ResultsChartRange? X, ResultsChartRange? Pressure, ResultsChartRange? Velocity, ResultsChartRange? Energy, bool HasData)
{
    /// <summary>A marker label row's height (times the text factor).</summary>
    public const double RowPx = 18;
    /// <summary>The pixel scale estimate for the thinned traces and the energy squares: the size less about this much
    /// for the axes (190 across, 80 down), at least 100 / 50 px; 800 × 400 when the size is unknown.</summary>
    public const double AxesWidthPx = 190, AxesHeightPx = 80, UnknownWidth = 800, UnknownHeight = 400;
    public const double BandFont = 11, BandOffsetX = 12, BandOffsetY = 3, SquareSize = 5, StepAlpha = .45, MarkerValueOffsetY = 3;

    /// <summary>Trace colors when the file has none (GRT: CurveColor 0 → an automatic one), in turn.</summary>
    public static readonly string[] TraceColors = ["#E6C547", "#6FCF6F", "#E68A3C", "#C77DE6", "#4FB3E6", "#E66FA8", "#A8A8A8"];

    /// <summary>The frame ScottPlot gave this layout at its size (GMP Web), or null when not measured.</summary>
    public ResultsChartFrame? Frame { get; init; }

    public static ResultsChartLayout Of(IChartSource source, double width, double height, double textScale = 1)
    {
        var lines = new List<ResultsChartLine>();
        IReadOnlyList<int> squares = [];
        int squaresCurve = -1;
        bool legend = false;
        for (int i = 0; i < source.Curves.Count; i++)
        {
            var c = source.Curves[i];
            bool strong = c.IsMain || c.IsCompare;
            float w = strong ? 2 : 1;
            double a = strong ? 1 : StepAlpha;
            lines.Add(new("p", i, c.X, c.Pressure, ResultsChartAxis.Pressure, ResultsChartRole.Pressure, null, a, w, c.IsCompare, false,
                c.IsCompare ? c.Label : null));
            lines.Add(new("v", i, c.X, c.Velocity, ResultsChartAxis.Velocity, ResultsChartRole.Velocity, null, a, w, c.IsCompare, false, null));
            legend |= c.IsCompare;
            if (c.Energy.Length == c.X.Length && c.Energy.Length > 0)
            {
                lines.Add(new("e", i, c.X, c.Energy, ResultsChartAxis.Energy, ResultsChartRole.Energy, null, c.IsMain ? 1 : StepAlpha,
                    c.IsMain ? 2 : 1, false, false, null));
                if (c.IsMain)
                {
                    double xMax = c.X.Max(), yMax = c.Energy.Max();
                    squares = ChartSeries.EnergySquares(c.X, c.Energy, PxPerX(xMax, width), PxPerY(yMax, height));
                    squaresCurve = i;
                }
            }
        }
        lines.AddRange(Traces(source, width, height));

        var x = AutoRange(source, lines, ResultsChartAxis.Pressure, xAxis: true);
        // GRT's x axis runs from 0 to the curves' end (scale = plot width / axis max: the muzzle's travel in p/x,
        // its time in p/t), so the lines end at the right edge; AutoScale's margin left a gap on both sides
        if (CurvesEnd(source) is { } end && end > 0)
            x = new ResultsChartRange(Math.Min(0, source.Curves.Where(c => c.X.Length > 0).Min(c => c.X.Min())), end);
        var p = AutoRange(source, lines, ResultsChartAxis.Pressure);
        var v = source.Curves.Count > 0 ? AutoRange(source, lines, ResultsChartAxis.Velocity) : null;
        var e = lines.Any(l => l.Axis == ResultsChartAxis.Energy) ? AutoRange(source, lines, ResultsChartAxis.Energy) : null;

        var (rows, top) = MarkerRows(source.Markers.Select(m => (m.X, m.Label)).ToList(), x, width, textScale);
        var markers = source.Markers.Select((m, i) => new ResultsChartMarker(m.X, m.Label, m.Value, rows[i])).ToList();
        var below = BandSides(source.Bands.Select(b => b.Pressure).ToList(), p, height, top);
        var bands = source.Bands.Select((b, i) => new ResultsChartBand(b.Pressure, b.Label, i == 0 ? 1 : i == 1 ? .7 : .5, i > 0, below[i])).ToList();
        var note = source.Curves.Count > 0 ? source.ChartNote : null;
        return new(width, height, textScale, source.Axis, source.XLabel, source.PressureLabel, source.VelocityLabel, source.EnergyLabel,
            lines, squares, squaresCurve, bands, markers, top, legend || note != null, x, p, v, e, source.Curves.Count + source.Traces.Count > 0)
        { Note = note, Areas = AreasOf(source.Bands) };
    }

    /// <summary>The zones behind the curves, from the Pmax lines (highest first): above Pmax, Pmax −15 % to Pmax,
    /// −25 % to −15 %; none without a max pressure.</summary>
    public IReadOnlyList<ResultsChartArea> Areas { get; init; } = [];

    static readonly ResultsChartRole[] AreaRoles = [ResultsChartRole.AreaPmax, ResultsChartRole.AreaPmax15, ResultsChartRole.AreaPmax25];

    static List<ResultsChartArea> AreasOf(IReadOnlyList<ChartBand> bands) =>
        bands.Take(AreaRoles.Length)
            .Select((b, i) => new ResultsChartArea(b.Pressure, i == 0 ? null : bands[i - 1].Pressure, AreaRoles[i]))
            .ToList();

    /// <summary>The legend box's line after the Compare entry (BNP1: "HL 75%"), or null.</summary>
    public string? Note { get; init; }

    /// <summary>The marker label rows at an x range (<see cref="LabelRows"/>) and the top margin they take: none
    /// without markers; the plot width estimate is divided by the text factor (wider text: fewer labels per row).</summary>
    public static (int[] Rows, double TopMargin) MarkerRows(IReadOnlyList<(double X, string Label)> marks, ResultsChartRange? x,
        double width, double textScale)
    {
        if (marks.Count == 0) return ([], 0);
        var w = (width > 0 ? Math.Max(100, width - AxesWidthPx) : UnknownWidth) / textScale;
        var (min, max) = x is { } r ? (r.Min, r.Max) : (double.NaN, double.NaN);
        var rows = LabelRows(marks, min, max, w);
        var rowPx = RowPx * textScale;
        return (rows, (float)((rows.Max() + 1) * rowPx + 4));
    }

    /// <summary>Per band: its label below its line (<see cref="BandLabelsBelow"/>) at a pressure range, with the
    /// plot height estimated from the size less the top margin and 50 px.</summary>
    public static bool[] BandSides(IReadOnlyList<double> pressures, ResultsChartRange? p, double height, double topMargin)
    {
        if (pressures.Count == 0) return [];
        var h = height > 0 ? Math.Max(50, height - (float)topMargin - 50) : 400;
        var (min, max) = p is { } r ? (r.Min, r.Max) : (double.NaN, double.NaN);
        return BandLabelsBelow(pressures, min, max, h);
    }

    /// <summary>Row per label (in input order) so that no two labels on a row overlap: left to right, each
    /// takes the first row whose last label ends before it starts. A label is ~8 px per character plus 12.</summary>
    public static int[] LabelRows(IReadOnlyList<(double X, string Label)> marks, double xMin, double xMax, double widthPx)
    {
        var rows = new int[marks.Count];
        var rowEnds = new List<double>();
        var perUnit = xMax > xMin ? widthPx / (xMax - xMin) : 0;
        foreach (var i in Enumerable.Range(0, marks.Count).OrderBy(i => marks[i].X))
        {
            var center = (marks[i].X - xMin) * perUnit;
            var half = (marks[i].Label.Length * 8 + 12) / 2.0;
            var row = rowEnds.FindIndex(end => end <= center - half);
            if (row < 0) { row = rowEnds.Count; rowEnds.Add(0); }
            rowEnds[row] = center + half;
            rows[i] = row;
        }
        return rows;
    }

    /// <summary>Per band (highest first): whether its label goes below its line because there is no room above:
    /// a row under the plot's top edge, or under the line above (two rows when that line's label hangs below it).</summary>
    public static bool[] BandLabelsBelow(IReadOnlyList<double> pressures, double yMin, double yMax, double heightPx)
    {
        var below = new bool[pressures.Count];
        var perUnit = yMax > yMin ? heightPx / (yMax - yMin) : 0;
        for (int i = 0; i < pressures.Count; i++)
        {
            var room = ((i == 0 ? yMax : pressures[i - 1]) - pressures[i]) * perUnit;
            below[i] = room < (i > 0 && below[i - 1] ? 2 : 1) * (RowPx + 2);
        }
        return below;
    }

    /// <summary>The trace file's curves on the pressure axis: pen 3 for the focused one, 1 for the others (GRT 6 / 1 on
    /// its larger canvas); the file's color or the automatic ones in turn; with the Hermite filter each is thinned on the
    /// plot's pixel scale, then splined.</summary>
    static IEnumerable<ResultsChartLine> Traces(IChartSource source, double width, double height)
    {
        var traces = source.Traces;
        if (traces.Count == 0) yield break;
        double xMax = 0, yMax = 0;
        foreach (var c in source.Curves)
        {
            if (c.X.Length > 0) xMax = Math.Max(xMax, c.X.Max());
            if (c.Pressure.Length > 0) yMax = Math.Max(yMax, c.Pressure.Max());
        }
        foreach (var t in traces)
            if (t.Pressure.Length > 0) yMax = Math.Max(yMax, t.Pressure.Max());
        double pxPerX = PxPerX(xMax, width), pxPerY = PxPerY(yMax, height);
        for (int i = 0; i < traces.Count; i++)
        {
            var t = traces[i];
            double[] x = t.X, y = t.Pressure;
            if (t.Smooth && x.Length > 2)
            {
                var keep = Grt.Core.Import.TraceOverlay.Thin(x, y, pxPerX, pxPerY);
                x = keep.Select(k => t.X[k]).ToArray();
                y = keep.Select(k => t.Pressure[k]).ToArray();
            }
            var own = t.Color is { Length: 7 } hex && hex[0] == '#' && hex.Skip(1).All(Uri.IsHexDigit) ? hex : null;
            yield return new("trace", i, x, y, ResultsChartAxis.Pressure, ResultsChartRole.Trace, own ?? TraceColors[i % TraceColors.Length],
                1, t.Focused ? 3 : 1, false, t.Smooth && x.Length > 2, null);
        }
    }

    static double PxPerX(double xMax, double width) => xMax > 0 ? Math.Max(100, (width > 0 ? width : UnknownWidth) - AxesWidthPx) / xMax : 1;
    static double PxPerY(double yMax, double height) => yMax > 0 ? Math.Max(50, (height > 0 ? height : UnknownHeight) - AxesHeightPx) / yMax : 1;

    /// <summary>The largest x of the curves (the longest ladder step's muzzle), or null without curve points.</summary>
    public static double? CurvesEnd(IChartSource source) =>
        source.Curves.Any(c => c.X.Length > 0) ? source.Curves.Where(c => c.X.Length > 0).Max(c => c.X.Max()) : null;

    /// <summary>ScottPlot's AutoScale (FractionalAutoScaler, 5 % each side across, 7.5 % up and down) on one axis: the
    /// span of every finite value the lines, Pmax lines, marker lines (x) and marker values (at pressure 0) put on it;
    /// a single value widens by 1 each way; null when nothing does (ScottPlot leaves the axis unset).</summary>
    static ResultsChartRange? AutoRange(IChartSource source, List<ResultsChartLine> lines, ResultsChartAxis axis, bool xAxis = false)
    {
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        void Add(double d)
        {
            if (double.IsNaN(d)) return;
            if (d < min) min = d;
            if (d > max) max = d;
        }
        // the plottables' extrema, as ScottPlot's CoordinateRange.Extrema (NaN skipped) and Range.Expand take them
        void AddAll(double[] a)
        {
            double lo = double.NaN, hi = double.NaN;
            foreach (var d in a)
            {
                if (double.IsNaN(d)) continue;
                if (double.IsNaN(lo) || d < lo) lo = d;
                if (double.IsNaN(hi) || d > hi) hi = d;
            }
            Add(lo); Add(hi);
        }
        foreach (var l in lines)
            if (xAxis) AddAll(l.X);
            else if (l.Axis == axis) AddAll(l.Y);
        if (xAxis)
            foreach (var m in source.Markers) { Add(m.X); if (m.Value != null) Add(m.X); }
        else if (axis == ResultsChartAxis.Pressure)
        {
            foreach (var b in source.Bands) Add(b.Pressure);
            if (source.Markers.Any(m => m.Value != null)) Add(0);
        }
        double frac = xAxis ? .1 / 2 : .15 / 2, span = max - min;   // FractionalAutoScaler(.1, .15)'s halves
        double lo2 = min - span * frac, hi2 = max + span * frac;
        if (!double.IsFinite(lo2) || !double.IsFinite(hi2)) return null;
        if (lo2 == hi2) { lo2 -= 1; hi2 += 1; }
        // GRT's y axes start at 0 (y = H − p·H/ymax); the margin below doesn't make them negative
        if (!xAxis && min >= 0 && lo2 < 0) lo2 = 0;
        return new(lo2, hi2);
    }
}
