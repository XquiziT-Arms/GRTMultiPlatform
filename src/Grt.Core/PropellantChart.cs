// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.Engine;

namespace Grt.Core;

/// <summary>GRT's propellant mini-chart (InnerBallistikGraphics.RenderDiagram_propellant): the load propellant's
/// calibrated model BaΦ(z) and its temperature deviation, with showTc on and no pressure-bomb curve. Pure geometry in
/// canvas pixels; the App paints it.</summary>
public static class PropellantChart
{
    public const double TitleSize = 13, TextSize = 10, MinSize = 40, MinPlot = 20, CurveWidth = 1.5, DotSize = 6,
        LegendDotSize = 4, SwatchSize = 5;

    /// <summary>The largest zb the chart computes; AutoCompute_zb steps 0.0001 from 0, so a0 near 0 (but not 0)
    /// would loop for minutes. No DB propellant needs more than 10.</summary>
    public const double MaxZb = 100;

    /// <summary>The top value is capped so a huge Ba cannot make millions of grid lines.</summary>
    public const int MaxRows = 100;

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Grid rows and label divisor for f = max(Ba, Ba·phiProg(z1)); the last true test wins.
    /// NaN gives the first row.</summary>
    public static (int Ymax, int Step) YRange(double f)
    {
        var r = (Ymax: 10, Step: 10);
        if (f > 0.8) r = (3, 2);
        if (f > 1.5) r = (4, 1);
        if (f > 3) r = (6, 1);
        if (f > 5) r = ((int)Math.Min(MaxRows, CartridgeDrawing.Round(f + 2)), 1);
        return r;
    }

    /// <summary>BNP1 mode: <paramref name="column"/> with BNP1's Ba (GRT's 1/(s·at), as stored) in place of GRT's,
    /// drawn in the book's 1/(s·bar) like the Ba boxes show it; a blank Ba (nothing drawn) while there is none yet.
    /// Use with <see cref="Bnp1Model.FormFunction"/> as Layout's form.</summary>
    public static Func<string, string?> Bnp1Column(Func<string, string?> column, double? ba) =>
        n => n != "Ba" ? column(n) : ba is { } b ? Bnp1Book.ToBookBa(b).ToString("R", Inv) : "";

    /// <summary>"+3.8" / "-2.1" / "+0.0" (GRT's '+0.0').</summary>
    public static string Percent(double v) => v.ToString("+0.0;-0.0;+0.0", Inv);

    /// <summary>The picture for a width × height canvas. <paramref name="column"/> gives a load propellant input
    /// (null when missing); numbers are read as GRT's Val, and a non-number or non-finite value is 0.
    /// <paramref name="temperature"/> labels the temperature ticks (kept at -20..60 °C) in that unit; °C when null.
    /// <paramref name="form"/> (BNP1 mode) draws Ba·form(z) as one curve instead: a0, a1, z1 and z2 are not used and
    /// there are no z1/z2 markers or handles.</summary>
    public static PropellantPicture Layout(Func<string, string?> column, double width, double height,
        TextMeasure? measure = null, ChartTexts? texts = null, UnitDef? temperature = null,
        Func<double, double>? form = null)
    {
        if (!(width >= MinSize && height >= MinSize) || double.IsInfinity(width) || double.IsInfinity(height))
            return PropellantPicture.None;
        measure ??= CartridgeDrawing.EstimateText;
        texts ??= new ChartTexts();
        double V(string n) => GrtLoad.Val(column(n) ?? "") is var v && double.IsFinite(v) ? v : 0;
        double SW(string t) => measure(t, TextSize).Width;

        var frame = new Box(0, 0, width, height);
        var placer = new Placer(frame, measure);

        // The title, right-aligned 8 px from the right edge.
        double titleH = measure("Ag", TitleSize).Height, th = measure("0.0", TextSize).Height;
        string pname = (column("pname") ?? "").Trim();
        string name = $"{(column("mname") ?? "").Trim()} {pname}".Trim();
        ChartLabel? title = null;
        if (CartridgeDrawing.Fit(name, width - 16, TitleSize, measure) is { Length: > 0 } fitted)
        {
            var w = measure(fitted, TitleSize).Width;
            title = placer.Place(fitted, TitleSize, ChartColour.Text, LabelKind.Title, new Pt(width - 8 - w, 2));
        }
        var empty = new PropellantPicture { Frame = frame, Title = title };

        var p = new Propellant { Ba = V("Ba"), a0 = V("a0"), a1 = V("a1"), z1 = V("z1"), z2 = V("z2") };
        if (pname.Length == 0 || !(p.Ba > 0) || (form == null && !ZbInReach(p))) return empty;
        double tcc = V("tcc"), tch = V("tch");

        // Before AutoCompute_zb clamps z1 (GRT's order).
        // BNP1: the curve's peak, sampled at the curve's own points
        var (ymax, step) = YRange(form == null ? Math.Max(p.Ba, p.Ba * p.PhiProg(p.z1))
            : p.Ba * Enumerable.Range(0, 101).Max(i => form(i / 100.0)));
        if (form == null) p.AutoCompute_zb();

        // The temperature line and its labels, with the per-coefficient defaults.
        var (useTcc, useTch) = Solver.Coefficients(tcc, tch);
        double cold = Solver.BaPt(p.Ba, -20, useTcc, useTch);
        double hot = Solver.BaPt(p.Ba, 60, useTcc, useTch);
        bool tempLine = ymax >= 2 && hot - cold > 0 && double.IsFinite(hot - cold);
        string hotText = Percent(100 * hot / p.Ba - 100), coldText = Percent(100 * cold / p.Ba - 100);

        // Margins widened for labels wider than GRT's samples.
        var yTexts = Enumerable.Range(1, ymax).Select(i => ((double)(ymax - i) / step).ToString("0.0", Inv)).ToList();
        double x0 = yTexts.Select(SW).Append(SW("0.0")).Append(SW("BaΦ")).Max() + 8;
        double marginR = new[] { SW("+0.0"), SW("Ba%"), tempLine ? SW(hotText) : 0, tempLine ? SW(coldText) : 0 }.Max() + 8;
        double top = titleH + 4 + th + 2;
        double wp = width - x0 - marginR, hp = height - top - (th + 8);
        if (!(wp >= MinPlot && hp >= MinPlot)) return empty;
        double bottom = top + hp, xratio = wp / 10, yGrid = hp / ymax, yPerBa = hp / ((double)ymax / step);
        double X(double z) => x0 + wp * z;
        double Y(double v) => Math.Clamp(bottom - (double.IsNaN(v) ? 0 : v) * yPerBa, top, bottom);

        var grid = new List<Segment>();
        for (int i = 0; i <= 10; i++) grid.Add(new Segment(new Pt(x0 + xratio * i, top), new Pt(x0 + xratio * i, bottom)));
        for (int i = 0; i <= ymax; i++) grid.Add(new Segment(new Pt(x0, top + yGrid * i), new Pt(x0 + wp, top + yGrid * i)));

        // Three stages, dz = 0.01 plus the exact ends; each starts where the one before ended.
        double z1 = Math.Clamp(p.z1, 0, 1), z2 = Math.Clamp(p.z2, z1, 1);
        var curve = new List<ChartLine>();
        Pt? last = null;
        void Stage(double from, double to, Func<double, double> phi, ChartColour colour)
        {
            if (!(to > from)) return;
            var pts = new List<Pt> { last ?? new Pt(X(from), Y(p.Ba * phi(from))) };
            for (int i = 1; i < 100; i++)
                if (i / 100.0 > from && i / 100.0 < to) pts.Add(new Pt(X(i / 100.0), Y(p.Ba * phi(i / 100.0))));
            pts.Add(new Pt(X(to), Y(p.Ba * phi(to))));
            curve.Add(new ChartLine(pts, colour, ChartStroke.Solid));
            last = pts[^1];
        }
        var markerLines = new List<Segment>();
        var markers = new List<ChartDot>();
        if (form != null)
            Stage(0, 1, form, ChartColour.Part1);
        else
        {
            Stage(0, z1, p.PhiProg, ChartColour.Part1);
            Stage(z1, z2, p.PhiDeg, ChartColour.Part2);
            Stage(z2, 1, p.PhiDeg, ChartColour.Part3);
            markerLines.Add(new(new Pt(X(z1), top), new Pt(X(z1), bottom)));
            markerLines.Add(new(new Pt(X(z2), top), new Pt(X(z2), bottom)));
            markers.Add(new(new Pt(X(0), Y(p.Ba * p.PhiProg(0))), DotSize, ChartColour.Point));
            markers.Add(new(new Pt(X(z1), Y(p.Ba * p.PhiProg(z1))), DotSize, ChartColour.Point));
            markers.Add(new(new Pt(X(z2), Y(p.Ba * p.PhiDeg(z2))), DotSize, ChartColour.Point));
        }

        var coldColour = tcc != 0 ? ChartColour.Tcc : ChartColour.Text;
        var hotColour = tch != 0 ? ChartColour.Tch : ChartColour.Text;
        double yMid = top + yGrid * CartridgeDrawing.Round(ymax / 2.0), yLow = top + yGrid * (ymax - 1);
        double yMidLow = CartridgeDrawing.Round((yLow + yMid) / 2);
        var tLine = new List<ChartLine>();
        var tDots = new List<ChartDot>();
        if (tempLine)
        {
            Pt a = new(x0 + xratio, yLow), b = new(x0 + xratio + 41 * xratio / 10, yMidLow), c = new(x0 + 9 * xratio, yMid);
            tLine.Add(new ChartLine([a, b], coldColour, ChartStroke.Dotted));
            tLine.Add(new ChartLine([b, c], hotColour, ChartStroke.Dotted));
            tDots.AddRange([new(a, DotSize, ChartColour.Point), new(b, DotSize, ChartColour.Point), new(c, DotSize, ChartColour.Point)]);
        }

        // Texts, most important first; a text that overlaps one placed before (or leaves the frame) moves to its
        // next spot or is left out.
        double Mid(double y) => y - th / 2;
        int keep = Math.Max(1, (int)Math.Ceiling((th + 1) / yGrid));
        ChartLabel? firstY = null;
        for (int i = 1; i <= ymax; i++)
        {
            if ((ymax - i) % keep != 0) continue;
            var t = yTexts[i - 1];
            var l = placer.Place(t, TextSize, ChartColour.Text, LabelKind.YValue, new Pt(x0 - SW(t) - 4, Mid(top + yGrid * i)));
            firstY ??= l;
        }
        double baW = SW("BaΦ");
        placer.Place("BaΦ", TextSize, ChartColour.Text, LabelKind.YName,
            new Pt(x0 / 2 - baW / 2, top),
            new Pt(x0 - baW - 4, (firstY?.Box.Y ?? top) - th),
            new Pt(x0 - baW - 4, titleH + 4),
            new Pt(2, 2));

        var zero = placer.Place("0", TextSize, ChartColour.Text, LabelKind.XValue, new Pt(x0 - SW("0") / 2, bottom + 4));
        var one = placer.Place("1", TextSize, ChartColour.Text, LabelKind.XValue, new Pt(x0 + wp - SW("1") / 2, bottom + 4));
        double mid = x0 + wp / 2, left = (zero is { } z ? z.Box.X + z.Box.W : x0) + 4, right = (one?.Box.X ?? x0 + wp) - 4;
        if (CartridgeDrawing.Fit(texts.AxisZ, 2 * Math.Min(mid - left, right - mid), TextSize, measure) is { Length: > 0 } axis)
            placer.Place(axis, TextSize, ChartColour.Text, LabelKind.XName, new Pt(mid - SW(axis) / 2, bottom + 4));

        ChartLabel? firstC = null;
        for (int t = -20; t <= 60; t += 20)
        {
            var s = (temperature == null ? t : Math.Round(temperature.FromBase(t), MidpointRounding.AwayFromZero)).ToString(Inv);
            var l = placer.Place(s, TextSize, ChartColour.Text, LabelKind.Celsius,
                new Pt(x0 + xratio * ((t + 20) / 10 + 1) - SW(s) / 2, titleH + 4));
            firstC ??= l;
        }
        var deg = temperature == null || temperature == UnitCatalog.Celsius ? "°C" : temperature.Label;
        double cW = SW(deg);
        placer.Place(deg, TextSize, ChartColour.Text, LabelKind.CelsiusName,
            firstC is { } fc ? [new Pt(fc.Box.X - cW - 2, titleH + 4), new Pt(x0 - cW + 4, titleH + 4)] : [new Pt(x0 - cW + 4, titleH + 4)]);

        if (tempLine)
        {
            double xr = x0 + wp + marginR - 8;
            var hl = placer.Place(hotText, TextSize, ChartColour.Text, LabelKind.BaPercent, new Pt(xr - SW(hotText), Mid(yMid)));
            placer.Place("0.0", TextSize, ChartColour.Text, LabelKind.BaPercent, new Pt(xr - SW("0.0"), Mid(yMidLow)));
            placer.Place(coldText, TextSize, ChartColour.Text, LabelKind.BaPercent, new Pt(xr - SW(coldText), Mid(yLow)));
            double bW = SW("Ba%");
            placer.Place("Ba%", TextSize, ChartColour.Text, LabelKind.BaPercentName,
                new Pt(xr - bW, (hl?.Box.Y ?? Mid(yMid)) - th), new Pt(xr - bW, top), new Pt(xr - bW, titleH + 4));
        }

        // The legends inside the plot, top left and bottom left.
        var swatches = new List<ChartSwatch>();
        var legendLines = new List<ChartLine>();
        var legendDots = new List<ChartDot>();
        if (CartridgeDrawing.Fit(texts.Model, wp - 22, TextSize, measure) is { Length: > 0 } model
            && placer.Place(model, TextSize, ChartColour.LegendText, LabelKind.Legend, new Pt(x0 + 20, top + 2)) is { } ml)
        {
            double sy = ml.Box.Y + (ml.Box.H - SwatchSize) / 2;
            swatches.Add(new(new Box(x0 + 2, sy, SwatchSize, SwatchSize), ChartColour.Part1));
            if (form == null)
                swatches.AddRange([
                    new(new Box(x0 + 7, sy, SwatchSize, SwatchSize), ChartColour.Part2),
                    new(new Box(x0 + 12, sy, SwatchSize, SwatchSize), ChartColour.Part3),
                ]);
        }
        if (CartridgeDrawing.Fit(texts.TempDeviation, wp - 28, TextSize, measure) is { Length: > 0 } dev
            && placer.Place(dev, TextSize, ChartColour.LegendText, LabelKind.Legend, new Pt(x0 + 26, bottom - 2 - th)) is { } dl)
        {
            double ly = dl.Box.Y + dl.Box.H / 2;
            Pt a = new(x0 + 2, ly), b = new(x0 + 14, ly), c = new(x0 + 22, ly);
            legendLines.Add(new ChartLine([a, b], coldColour, ChartStroke.Dotted));
            legendLines.Add(new ChartLine([b, c], hotColour, ChartStroke.Dotted));
            legendDots.AddRange([new(a, LegendDotSize, ChartColour.Point), new(b, LegendDotSize, ChartColour.Point),
                new(c, LegendDotSize, ChartColour.Point)]);
        }

        return new PropellantPicture
        {
            Frame = frame, Empty = false, Title = title, Plot = new Box(x0, top, wp, hp), Ymax = ymax, Step = step,
            Zb = p.zb, YPerBa = yPerBa, Grid = grid, Labels = placer.Labels.Where(l => l.Kind != LabelKind.Title).ToList(),
            Curve = curve, MarkerLines = markerLines, Markers = markers, TempLine = tLine, TempDots = tDots,
            Swatches = swatches, LegendLines = legendLines, LegendDots = legendDots,
        };
    }

    /// <summary>True when AutoCompute_zb ends within MaxZb: the zb it stops at is about
    /// phiProg(z1) / ((1 − z1)·|a0|)^e (z1 capped at 0.99 as it does).</summary>
    public static bool ZbInReach(Propellant p)
    {
        double z1 = Math.Min(0.99, p.z1);
        if (!(z1 > 0)) return true;
        double prog = p.PhiProg(z1);
        if (!(prog > 0)) return true;
        double a = p.a0 == 0 ? 1 : Math.Abs(p.a0), e = p.a1 >= 0.1 && p.a1 <= 0.9 ? p.a1 : 0.3051;
        return prog / Math.Pow((1 - z1) * a, e) <= MaxZb;
    }

    /// <summary>Puts each text at the first of its spots where it stays in the frame and overlaps no text placed
    /// before; null when there is none.</summary>
    sealed class Placer(Box frame, TextMeasure measure)
    {
        public readonly List<ChartLabel> Labels = [];

        public ChartLabel? Place(string text, double size, ChartColour colour, LabelKind kind, params Pt[] spots)
        {
            var (w, h) = measure(text, size);
            foreach (var s in spots)
            {
                var box = new Box(s.X, s.Y, w, h);
                if (!Inside(box) || Labels.Any(l => Overlap(l.Box, box))) continue;
                var label = new ChartLabel(text, box, size, colour, kind);
                Labels.Add(label);
                return label;
            }
            return null;
        }

        bool Inside(Box b) => b.X >= frame.X && b.Y >= frame.Y && b.X + b.W <= frame.X + frame.W && b.Y + b.H <= frame.Y + frame.H;
    }

    /// <summary>The boxes share area (touching edges do not count).</summary>
    public static bool Overlap(Box a, Box b) => a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;
}
