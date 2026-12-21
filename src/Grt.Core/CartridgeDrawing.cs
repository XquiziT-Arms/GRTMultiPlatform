// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;

namespace Grt.Core;

/// <summary>GRT's cartridge drawing (InnerBallistikGraphics.RenderCaliber_Cartridge): the round from its caliberfile,
/// bullet tip up, fitted to the height. Pure geometry in canvas pixels; the App paints it.</summary>
/// <summary>A text's size in px at a font size; the App measures with its font, Core tests use EstimateText.</summary>
public delegate (double Width, double Height) TextMeasure(string text, double size);

public static class CartridgeDrawing
{
    /// <summary>The fallback measure: 0.6 em per character, a line of 1.2 em.</summary>
    public static (double Width, double Height) EstimateText(string text, double size) =>
        (0.6 * size * text.Length, Round(1.2 * size));

    /// <summary>The text, or its longest start + "…" within maxWidth ("" when not even "…" fits).</summary>
    public static string Fit(string text, double maxWidth, double size, TextMeasure? measure = null)
    {
        measure ??= EstimateText;
        if (measure(text, size).Width <= maxWidth) return text;
        for (int n = text.Length - 1; n >= 0; n--)
        {
            var t = text[..n].TrimEnd() + "…";
            if (measure(t, size).Width <= maxWidth) return t;
        }
        return "";
    }

    public const double Margin = 4, TextSize = 11, SmallTextSize = 9, LineHeight = 14, IconSize = 20, MinSize = 40;

    /// <summary>The export icon's box: left of the zoom icon (GRT: W' − 40, the zoom icon at W' − 20).</summary>
    public static Box? ExportIconBox(DrawingOptions options, double width) =>
        options.ExportIcon ? new Box(width - Margin - 2 * IconSize, Margin + 2, IconSize, IconSize) : null;

    /// <summary>Two title lines and a quarter line: round(titleH + textH/4).</summary>
    public const double TitleHeight = 32;

    const int EllipseSegments = 24;

    public static double Round(double v) => Math.Round(v, MidpointRounding.AwayFromZero);

    /// <summary>The picture for a width × height canvas. <paramref name="column"/> gives a caliberfile value (null
    /// when missing); numbers are read as GRT's Val, and a non-number or non-finite value is 0.</summary>
    public static CartridgePicture Layout(Func<string, string?> column, double width, double height, DrawingOptions options,
        TextMeasure? measure = null)
    {
        if (!(width >= MinSize && height >= MinSize) || double.IsInfinity(width) || double.IsInfinity(height))
            return CartridgePicture.Empty;
        var cip = (column("cipname") ?? "").Trim();
        if (cip == "") return CartridgePicture.Empty with { NoCaliber = true };   // no icon
        double V(string n) => GrtLoad.Val(column(n) ?? "") is var v && double.IsFinite(v) ? v : 0;

        var alt = (column("altname") ?? "").Trim();
        var pic = CartridgePicture.Empty with
        {
            Name = alt != "" && alt != cip ? $"{cip} ({alt})" : cip,
            Standard = (column("standard") ?? "").Trim(),
            Title = options.Title,
            ZoomIcon = options.ZoomIcon ? new Box(width - Margin - IconSize, Margin + 2, IconSize, IconSize) : null,
            ExportIcon = ExportIconBox(options, width),
            TableAnchor = new Pt(width - Margin - 2, Margin + (options.ZoomIcon ? IconSize : 0)),
        };

        // MaxLength = max(L6, L3), MaxDiameter = max(R1, P1, E1, R3); S as stored
        double maxLength = Math.Max(V("L6"), V("L3"));
        double maxDiameter = Math.Max(Math.Max(V("R1"), V("P1")), Math.Max(V("E1"), V("R3")));
        double yStart = options.Title ? TitleHeight : 0;
        double glow = options.Effect3D && options.Glow ? 10 : 0;   // y += 10, height −= 20
        double availH = height - 2 * Margin - yStart - 2 * Margin - 2 * glow;   // H' − yStart − 2m
        measure ??= EstimateText;
        if (maxLength <= 0 || maxDiameter <= 0 || availH <= 0) return Fit(pic, width, height, measure);
        double s = V("S");
        double scale = availH / maxLength;
        if (options.Dimensioning)
        {
            // 7 mm-equivalents for the bottom lanes (GRT); our fit: at least room for the bottom diameter lanes and
            // half a label below the head, so their labels stay inside the panel (final review Minor 3)
            double reserve = 7 * scale, fullLength = Math.Max(s, maxLength);
            scale = (availH - reserve) / fullLength;
            int lanes = CartridgeDimensions.BottomLanes(V);
            double u = Math.Clamp(0.5 * scale, 4, 6);   // the unit only shrinks with the scale: this need is an upper bound
            double need = lanes * 3.5 * u - 0.9 * u + LineHeight / 2 - Margin;
            if (lanes > 0 && need > reserve) scale = (availH - need) / fullLength;
        }
        if (!(scale > 0)) return Fit(pic, width, height, measure);
        double unit = Math.Clamp(0.5 * scale, 4, 6);
        double k = V("E") != 0 && V("f") != 0 ? 12.25 : V("E") != 0 ? 10.5 : 8.75;   // left lanes × 3.5
        double xC = Margin + Round(k * unit + 4 + scale * maxDiameter / 2);
        double y0 = Margin + yStart + glow + (options.Dimensioning && maxLength < s ? scale * (s - maxLength) : 0) + Margin;

        var (placed, dims) = Place(pic, V, scale, xC, y0, unit, height - 2 * Margin, height - Margin - LineHeight / 2);
        return Fit(placed with
        {
            Dimensions = options.Dimensioning ? placed.Dimensions : [],
            Table = options.ValuesTable ? CartridgeDimensions.Table(dims, V, options.Units) : [],
        }, width, height, measure);
    }

    /// <summary>The cartridge at a given scale with its tip at <paramref name="y0"/> and its axis at
    /// <paramref name="xC"/>: parts, center line, M marker and dimension lines. Parts are cut at
    /// <paramref name="yMax"/>, labels kept at or above <paramref name="labelMaxY"/>.</summary>
    internal static (CartridgePicture Picture, List<Dim> Dims) Place(CartridgePicture pic,
        Func<string, double> V, double scale, double xC, double y0, double unit, double yMax = double.PositiveInfinity,
        double labelMaxY = double.PositiveInfinity)
    {
        double maxDiameter = Math.Max(Math.Max(V("R1"), V("P1")), Math.Max(V("E1"), V("R3")));
        var (parts, marks) = Build(V, scale, xC, y0, yMax, maxDiameter);
        var dims = CartridgeDimensions.Register(V, marks, xC, scale);
        double m = V("M");
        return (pic with
        {
            Scale = scale,
            Unit = unit,
            CentreX = xC,
            Parts = parts,
            CentreLine = new Segment(new Pt(xC, marks.Tip), new Pt(xC, marks.Head)),
            Marker = m > 0 ? new Pt(xC, marks.Head - scale * m) : null,   // M is measured from the case head
            MarkerRadius = scale,
            Dimensions = CartridgeDimensions.Lines(dims, marks, xC, unit, labelMaxY),
        }, dims);
    }

    /// <summary>GRT's returned rect CaliberCartridgeDrawingArea: the outline (2·rMax + 1) plus
    /// <paramref name="pad"/> each side, from <paramref name="yStart"/> down to the head plus pad; with
    /// <paramref name="dimensioning"/> also 3.5·unit per side lane (at least 2 a side, β's on the right) and the
    /// bottom lanes. Label text is not in it.</summary>
    internal static Box Area(Func<string, double> V, CartridgePicture p, IReadOnlyList<Dim> dims, double yStart, double pad,
        bool dimensioning = true)
    {
        double maxDiameter = Math.Max(Math.Max(V("R1"), V("P1")), Math.Max(V("E1"), V("R3")));
        double rMax = Round(p.Scale * maxDiameter / 2), lane = 3.5 * p.Unit, head = p.CentreLine?.B.Y ?? yStart;
        if (!dimensioning) return new Box(p.CentreX - rMax - pad, yStart, 2 * rMax + 1 + 2 * pad, head + pad - yStart);
        int Lanes(Func<int, bool> style) => dims.Where(d => style(d.Style)).Sum(d => d.Offset);
        // RenderDimensions_sort: β takes its own lanes on the right, the bottom count starts at 1 (both as GRT's picture)
        int nLeft = Math.Max(2, Lanes(s => s == 0)),
            nRight = Math.Max(2, Lanes(s => s == 1 || s >= 13) + dims.Where(d => d.Name == "β").Sum(d => d.Offset)),
            n3 = 1 + Lanes(s => s == 3);
        return new Box(p.CentreX - rMax - pad - lane * nLeft, yStart, 2 * rMax + 1 + 2 * pad + lane * (nLeft + nRight),
            head + pad - yStart + lane * n3);
    }

    /// <summary>The box round the points, every dimension line and every label box (±1).</summary>
    internal static Box Bounds(IEnumerable<Pt> points, IReadOnlyList<DimensionLine> lines, TextMeasure measure)
    {
        double x1 = double.PositiveInfinity, y1 = double.PositiveInfinity, x2 = double.NegativeInfinity, y2 = double.NegativeInfinity;
        void Take(double x, double y) { x1 = Math.Min(x1, x); y1 = Math.Min(y1, y); x2 = Math.Max(x2, x); y2 = Math.Max(y2, y); }
        foreach (var p in points) Take(p.X, p.Y);
        foreach (var d in lines)
        {
            foreach (var s in d.Lines) { Take(s.A.X, s.A.Y); Take(s.B.X, s.B.Y); }
            var b = d.LabelBox(measure);
            Take(b.X - 1, b.Y - 1);
            Take(b.X + b.W + 1, b.Y + b.H + 1);
        }
        if (!double.IsFinite(x1)) return new Box(0, 0, 1, 1);
        return new Box(x1, y1, Math.Max(1, x2 - x1), Math.Max(1, y2 - y1));
    }

    /// <summary>Our fit of the table and the title into the panel (final review Important 2). The table keeps GRT's
    /// row order and row height (text + 2) and is right-aligned at its anchor; when it is taller than the panel it
    /// is cut on purpose, the last row that fits becoming "…" (the large view shows the rest). The title lines get
    /// the room up to the zoom icon or the table, whichever they would run into.</summary>
    internal static CartridgePicture Fit(CartridgePicture p, double width, double height, TextMeasure measure)
    {
        var rows = p.Table;
        IReadOnlyList<TableRow> shown = [];
        Box? box = null;
        double rh = 0;
        if (rows.Count > 0)
        {
            var more = new TableRow("…", "", RowRole.Normal);
            var all = rows.Append(more).ToList();
            double lw = all.Max(r => measure(r.Label, SmallTextSize).Width);
            double vw = all.Max(r => measure(r.Value, SmallTextSize).Width);
            rh = all.Max(r => Math.Max(measure(r.Label, SmallTextSize).Height, measure(r.Value, SmallTextSize).Height)) + 2;
            double tw = 2 + lw + 8 + vw + 2;
            double fits = Math.Floor((height - Margin - p.TableAnchor.Y - 2) / rh);
            shown = fits >= rows.Count ? rows : fits >= 1 ? [.. rows.Take((int)fits - 1), more] : [];
            if (shown.Count > 0) box = new Box(p.TableAnchor.X - tw, p.TableAnchor.Y, tw, shown.Count * rh + 2);
        }
        double Room(double top)
        {
            double right = width - Margin;
            foreach (var b in new[] { p.ZoomIcon, p.ExportIcon, box })
                if (b is { } r && r.Y < top + LineHeight && r.Y + r.H > top) right = Math.Min(right, r.X);
            return Math.Max(0, right - 4 - (Margin + 10));
        }
        return p with
        {
            VisibleTable = shown,
            TableBox = box,
            TableRowHeight = rh,
            NameWidth = Room(Margin + 2),
            StandardWidth = Room(Margin + 2 + LineHeight),
        };
    }

    /// <summary>The four part routines top down. A part is cut at <paramref name="yMax"/> (our guard, so
    /// nothing leaves the panel) and left out when it has no length or no radius.</summary>
    static (List<CartridgePart> Parts, Marks Marks) Build(Func<string, double> v, double scale, double xC, double y,
        double yMax, double maxDiameter)
    {
        var parts = new List<CartridgePart>();
        double R(double d) => Round(scale * d / 2);   // radius in px from a diameter in mm
        static double Even(double r) => r % 2 == 1 ? r + 1 : r;   // Odd radii +1

        void Cone(string name, double rTop, double rBottom, double len, PartRole role = PartRole.Case)
        {
            len = Math.Min(len, yMax - y);
            if (!(len > 0)) return;
            if (rTop > 0 || rBottom > 0)
                parts.Add(new(name, role, y, y + len, rTop, rBottom,
                    [new(xC - rTop, y), new(xC + rTop, y), new(xC + rBottom, y + len), new(xC - rBottom, y + len)]));
            y += len;
        }

        double tip = y;
        if (ChamberDrawing.IsShotShell(v)) return ShotShell();

        // Projectile: a half-ellipse, apex at the tip, flat side on the case mouth
        double rG1 = R(v("G1"));
        double len = Math.Min(Round(scale * (v("L6") - v("L3"))), yMax - y);
        if (len > 0)
        {
            if (rG1 > 0)
            {
                var pts = new List<Pt>(EllipseSegments + 1);
                for (int i = 0; i <= EllipseSegments; i++)
                {
                    double t = Math.PI * i / EllipseSegments;
                    pts.Add(new(xC - rG1 * Math.Cos(t), y + len - len * Math.Sin(t)));
                }
                parts.Add(new("projectile", PartRole.Projectile, y, y + len, 0, rG1, pts));
            }
            y += len;
        }
        double mouth = y;

        // Neck and shoulder
        double rH2 = R(v("H2")), rH1 = R(v("H1")), rP1 = R(v("P1")), rP2 = 0;
        double rLast = rH2 > 0 ? rH2 : rP1, lTop = v("L3");
        if (v("L2") > 0)
        {
            // neckLen = Cvt(scale·(L3 − L2)): Cvt truncates, as the cone uses
            Cone("neck", rLast, rH1, Math.Truncate(scale * (v("L3") - v("L2"))));
            rLast = rH1;
            lTop = v("L2");
        }
        double neckBottom = y;
        if (v("L1") > 0 && v("P2") > 0 && v("L2") > 0)
        {
            rP2 = R(v("P2")) - 1;
            Cone("shoulder", rLast, rP2, Round(scale * (v("L2") - v("L1"))));
            rLast = rP2;
            lTop = v("L1");
        }
        double shoulderBottom = y;

        // Body, from the last radius drawn so the outline stays continuous. With L0 > 0 GRT draws two cones: rTop →
        // R(P0) − 1 down to L0, then R(P0) → P1 (P0 = 0: P1 for both)
        double e = v("E"), rimMm = v("R"), bodyLen = scale * (lTop - Math.Max(e, rimMm));
        double split = 0, rMid = 0;
        // GRT's body rTop, where r1min sits: R(P2) (no −1) when L1 > 0 and P2 > 0,
        // R(H1) when L2 > 0 and P2 = 0, else R(H2)
        double rBodyTop = v("L1") > 0 && v("P2") > 0 ? R(v("P2")) : v("L2") > 0 && !(v("P2") > 0) ? rH1 : rH2;
        if (v("L0") > 0)
        {
            double lowLen = scale * (v("L0") - Math.Max(e, rimMm));
            rMid = v("P0") > 0 ? R(v("P0")) : rP1;
            Cone("body", rLast, rMid - 1, bodyLen - lowLen);
            split = y;   // where the L0 and P0 dimensions sit
            Cone("body", rMid, rP1, lowLen);
        }
        else Cone("body", rLast, rP1, bodyLen);
        double bodyBottom = y;

        // Base: belt, groove, groove bottom, rim, chamfer
        double rim = scale * rimMm, f = v("f"), emin = v("Emin");
        double rR1 = Even(R(v("R1"))), rE1 = Even(R(v("E1"))), rR3 = Even(R(v("R3")));
        double rMax = R(maxDiameter);
        double beta = v("beta"), r1 = v("R1");
        double rBeta = beta > 0 && f > 0 && r1 > 0 ? Round(scale * (r1 - 2 * f / Math.Tan(beta * Math.PI / 180)) / 2) : rMax;
        bool belt = v("R3") > 0 && v("E1") > 0 && v("E1") < v("R3") && v("delta") > 0;
        // belt length: what E leaves above the rim, the groove bottom and the flank (R3 − E1)/2 at
        // 90° − δ; GRT's degrees → radians uses 0.01745329251. No tube when it is ≤ 0, but
        // the groove still subtracts it, and the groove starts at R3 whenever R3 > 0.
        double beltL = belt
            ? Round(scale * ((e - rimMm - emin) - Math.Tan((90 - v("delta")) * 0.01745329251) * ((v("R3") - v("E1")) / 2)))
            : 0;
        if (beltL > 0 && rR3 > 0) Cone("belt", rR3, rR3, beltL);
        Cone("groove", rR3 > 0 ? rR3 : rP1, rE1, Math.Max(3, scale * (e - emin) - rim - beltL));
        double grooveBottomTop = y;
        Cone("grooveBottom", rE1, rE1, scale * emin);
        double grooveBottomEnd = y;
        Cone("rim", rR1, rR1, rim - scale * f);
        double chamferTop = y;
        Cone("chamfer", rR1, rBeta, scale * f);

        return (parts, new Marks(tip, mouth, neckBottom, shoulderBottom, bodyBottom, grooveBottomTop, grooveBottomEnd,
            chamferTop, y, rG1, rH2, rH1, rP2, rP1, rE1, rR1, rBeta, rMax, belt) { L0Split = split, RMid = rMid, RBodyTop = rBodyTop });

        // Shot shell (isShotShell): no projectile or neck; the hull is one cone H2 → P1 over L3 − L2, drawn
        // 7·scale down and clipped at its length, so its top 7·scale stays empty; then the
        // brass head: a tube of P1 and the rim, no belt or groove and no odd-radius fix.
        (List<CartridgePart>, Marks) ShotShell()
        {
            double sH2 = R(v("H2")), sP1 = R(v("P1")), sR1 = R(v("R1")), sF = R(v("c_F"));
            double bodyLen = Math.Truncate(scale * (v("L3") - v("L2"))), v5c = 7 * scale, top = y + v5c;   // Cvt truncates
            if (bodyLen > v5c)
            {
                y = top;
                Cone("hull", sH2, sH2 + (sP1 - sH2) * (bodyLen - v5c) / bodyLen, bodyLen - v5c, PartRole.CaseShot);
            }
            y = Math.Min(tip + bodyLen, yMax);
            double headTop = y, sf = scale * v("f");
            double rimL = Math.Max(3, Round(scale * v("R"))), headL = Math.Max(6, scale * v("L2")) - rimL;
            Cone("head", sP1, sP1, headL);
            double rimTop = y;
            Cone("rim", sR1, sR1, rimL - sf);
            double chamfer = y;
            Cone("chamfer", sR1, sR1, sf);   // f = 0 in every shot shell in GRT's DB; rBeta needs beta (0 there too)
            return (parts, new Marks(tip, top, top, top, headTop, rimTop, rimTop, chamfer, y, 0, sH2, 0, 0, sP1, 0, sR1,
                sR1, R(maxDiameter), false) { RF = sF });
        }
    }
}

/// <summary>Where the outline put things, for the dimensions: the y of each part boundary (Head = the case head)
/// and the radii in px.</summary>
internal sealed record Marks(double Tip, double Mouth, double NeckBottom, double ShoulderBottom, double BodyBottom,
    double GrooveBottomTop, double GrooveBottomEnd, double ChamferTop, double Head,
    double RG1, double RH2, double RH1, double RP2, double RP1, double RE1, double RR1, double RBeta, double RMax,
    bool Belt)
{
    /// <summary>A shot shell's F (c_F) radius at the hull top.</summary>
    public double RF { get; init; }
    /// <summary>With L0 > 0: the y where the two body cones meet, and the lower cone's top radius (R(P0); R(P1)
    /// without P0).</summary>
    public double L0Split { get; init; }
    public double RMid { get; init; }
    /// <summary>The body routine's top radius: R(P2), R(H1) without P2 (with L2), else R(H2).</summary>
    public double RBodyTop { get; init; }
}
