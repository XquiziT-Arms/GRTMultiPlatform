// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>The propellant chart's color roles; the App maps them to GRT's color_diagram_* preset keys.</summary>
public enum ChartColour { Text, LegendText, Part1, Part2, Part3, Point, PointLine, Tcc, Tch }

public enum ChartStroke { Solid, Dashed, Dotted }

/// <summary>What a chart text is: the title, a y value ("0.9"), the y axis name ("BaΦ"), "0"/"1" under the plot, the
/// x axis title, a °C value, "°C", a Ba% value ("+3.8"), "Ba%", or a legend text.</summary>
public enum LabelKind { Title, YValue, YName, XValue, XName, Celsius, CelsiusName, BaPercent, BaPercentName, Legend }

/// <summary>A text in its box (top left, measured width and height) at a font size.</summary>
public sealed record ChartLabel(string Text, Box Box, double Size, ChartColour Colour, LabelKind Kind);

public sealed record ChartLine(IReadOnlyList<Pt> Points, ChartColour Colour, ChartStroke Stroke);

/// <summary>A filled dot of diameter Size centered on At.</summary>
public readonly record struct ChartDot(Pt At, double Size, ChartColour Colour);

public sealed record ChartSwatch(Box Box, ChartColour Colour);

/// <summary>The chart's sentences, localized by the App; the defaults are the English texts.</summary>
public sealed record ChartTexts(
    string AxisZ = "Share of powder burnt (z)",
    string Model = "Fitted model BaΦ(z)",
    string TempDeviation = "Deviation by temp.");

/// <summary>GRT's propellant mini-chart laid out for one size (PropellantChart.Layout), px, origin top left.</summary>
public sealed record PropellantPicture
{
    /// <summary>Nothing to draw: the size is under 40 px.</summary>
    public static readonly PropellantPicture None = new();

    /// <summary>The background and border; null when nothing is drawn.</summary>
    public Box? Frame { get; init; }
    /// <summary>Only the frame (and the title when the load names a propellant): no propellant, Ba ≤ 0, no zb, or
    /// too small for a plot.</summary>
    public bool Empty { get; init; } = true;
    /// <summary>mname + " " + pname, right-aligned, trimmed with "…".</summary>
    public ChartLabel? Title { get; init; }
    /// <summary>The plot area (x0, top, Wp, Hp).</summary>
    public Box Plot { get; init; }
    /// <summary>Grid rows and the divisor of the y labels; the top line is Ymax / Step.</summary>
    public int Ymax { get; init; }
    public int Step { get; init; }
    internal double TopValue => Step == 0 ? 0 : (double)Ymax / Step;
    /// <summary>The zb the curve was drawn with (Engine's AutoCompute_zb).</summary>
    public double Zb { get; init; }
    /// <summary>px per unit of BaΦ.</summary>
    public double YPerBa { get; init; }
    /// <summary>11 vertical and Ymax + 1 horizontal lines, dotted in color_diagram_default_div.</summary>
    public IReadOnlyList<Segment> Grid { get; init; } = [];
    /// <summary>Every text but the title, each in a box that overlaps no other text.</summary>
    public IReadOnlyList<ChartLabel> Labels { get; init; } = [];
    /// <summary>BaΦ(z): stage 1 (Part1), 2 (Part2), 3 (Part3), the ones that have a length; each starts where the one
    /// before ended.</summary>
    public IReadOnlyList<ChartLine> Curve { get; init; } = [];
    /// <summary>The dashed verticals at z1 and z2.</summary>
    public IReadOnlyList<Segment> MarkerLines { get; init; } = [];
    /// <summary>The dots at z = 0, z1, z2.</summary>
    public IReadOnlyList<ChartDot> Markers { get; init; } = [];
    /// <summary>The cold and hot segment (dotted) and the three dots; empty when GRT skips it.</summary>
    public IReadOnlyList<ChartLine> TempLine { get; init; } = [];
    public IReadOnlyList<ChartDot> TempDots { get; init; } = [];
    /// <summary>The model legend's three swatches, the temperature legend's line and dots.</summary>
    public IReadOnlyList<ChartSwatch> Swatches { get; init; } = [];
    public IReadOnlyList<ChartLine> LegendLines { get; init; } = [];
    public IReadOnlyList<ChartDot> LegendDots { get; init; } = [];

    /// <summary>The title (when there is one), then Labels.</summary>
    public IEnumerable<ChartLabel> Texts => Title is { } t ? Labels.Prepend(t) : Labels;
}
