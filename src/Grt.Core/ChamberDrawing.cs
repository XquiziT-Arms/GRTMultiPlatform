// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;

namespace Grt.Core;

/// <summary>One cavity piece: a tube (straight) or a cone from Top down Length px, radii in px.</summary>
public sealed record ChamberPiece(string Name, bool Tube, double Top, double Length, double RTop, double RBottom,
    bool CapTop, bool CapBottom);

/// <summary>GRT's chamber drawing for one scale and position: the hatched stock block, the cavity pieces in GRT's
/// order, the groove marks, the center line and the registered dimensions (points already filled as by
/// RenderDimensions_sort). Half is the lane base (half the widest chamber diameter + 1); Bottom the breech face.</summary>
public sealed record ChamberGeometry(Box Stock, double CentreX, double Half, double Bottom, IReadOnlyList<Segment> Hatch,
    IReadOnlyList<ChamberPiece> Pieces, IReadOnlyList<Segment> GrooveMarks, Segment CentreLine, IReadOnlyList<Dim> Dimensions)
{
    /// <summary>Pieces are clipped to the stock height (cc + 1).</summary>
    public double ClipBottom => Stock.Y + Stock.H + 1;
}

/// <summary>GRT's RenderCaliber_ChamberDrawing.</summary>
public static class ChamberDrawing
{
    /// <summary>max(L0..L3) + max(G, h_, s_) + max(cartridge G1, Z, F), + R only when E ≤ 0.</summary>
    public static double MaxLengthChamber(Func<string, double> v) =>
        Max(v("c_L0"), v("c_L1"), v("c_L2"), v("c_L3")) + Max(v("c_G"), v("c_h_"), v("c_s_"))
        + Max(v("G1"), v("c_Z"), v("c_F")) + (v("c_E") <= 0 ? v("c_R") : 0);

    /// <summary>max(H1, H2, G1, P2, R1) (Max(R1, P2, [H1, H2, G1])).</summary>
    public static double MaxDiameterChamber(Func<string, double> v) =>
        Max(v("c_H1"), v("c_H2"), v("c_G1"), v("c_P2"), v("c_R1"));

    /// <summary>GRT's isShotShell: Val(ciptype) = 7.</summary>
    public static bool IsShotShell(Func<string, double> v) => v("ciptype") == 7;

    static double Max(params double[] x) => x.Max();

    static double Round(double v) => CartridgeDrawing.Round(v);

    /// <summary>The chamber at <paramref name="scale"/> px/mm, center <paramref name="x"/>, top <paramref name="y0"/>;
    /// null when there is nothing to draw (cc &lt; 1, or no chamber diameter). <paramref name="unit"/> is the lane unit (offset of 'i ').</summary>
    public static ChamberGeometry? Build(Func<string, double> v, double scale, double x, double y0, double unit)
    {
        double s = scale;
        double cc = Math.Floor(s * MaxLengthChamber(v));
        if (cc < 1 || !(MaxDiameterChamber(v) > 0)) return null;   // our guard: no chamber diameter, no chamber
        double len0 = s * Math.Max(v("c_Z"), v("G1"));
        double L(string k) => Round(s * v(k));
        double R(string k) => Math.Truncate(Round(s * v(k) + 0.5) / 2);
        double LG = L("c_G"), Ls = L("c_s_"), Lh = L("c_h_"), L0 = L("c_L0"), L1 = L("c_L1"), L2 = L("c_L2"),
            L3 = L("c_L3"), LE = L("c_E"), LR = L("c_R"), LS = L("c_S") + 1;
        double rF = R("c_F"), rZ = R("c_Z"), rG1 = R("c_G1"), rH1 = R("c_H1"), rH2 = R("c_H2"), rP0 = R("c_P0"),
            rP1 = R("c_P1"), rP2 = R("c_P2"), rR1 = R("c_R1"), rR3 = R("c_R3");
        if (rR1 <= rP1) rP1 -= 1;
        double fc = rR1 * 2.6;
        if (v("c_G1") == 0 && v("c_H2") > 0) rG1 = rH2 - 2;
        double half = Round(s * MaxDiameterChamber(v) / 2) + 1;

        var pieces = new List<ChamberPiece>();
        void Tube(string name, double top, double r, double len)
        {
            if (r >= 1 && len >= 1) pieces.Add(new(name, true, y0 + top, len, r, r, true, true));
        }
        void Cone(string name, double top, double r1, double r2, double len, bool capBottom = true)
        {
            if (Math.Max(r1, r2) >= 1 && len >= 1) pieces.Add(new(name, false, y0 + top, len, r1, r2, true, capBottom));
        }

        var dims = new List<Dim>();
        void Add(string name, string column, int style, int offset, Pt a, Pt? b = null, DimKind kind = DimKind.Length,
            bool highlight = false)
        {
            double value = v(column);
            if (value > 0) dims.Add(new(name, value, style, offset, a, b ?? a, kind, highlight, column));
        }
        int AngleOffset() => v("c_alpha") < 20 ? 2 : 1;

        // 1 bore
        Tube("F", 0, rF, len0);
        double bc = len0 - 1, y = y0 + bc;
        Add("F", "c_F", 8, 2, new(x + rF + 1, y), kind: DimKind.Diameter, highlight: true);
        Add("G", "c_G", 13, 1, new(x + rF + 1, y), new(x + rH2 + 1, y + LG));
        // 2 leade
        Cone("leade", bc, rF, rG1, LG - Ls);
        bc += LG - Ls; y = y0 + bc;
        Add("G1", "c_G1", Ls < 30 ? 14 : 4, 2, new(x - rG1 - 1, y), kind: DimKind.Diameter, highlight: true);
        Add("s ", "c_s_", 13, 1, new(x + rG1 + 1, y), new(x + rH2 + 1, y + Ls));
        Add("i ", "c_i_", 11, (int)(bc / (unit * 3.5) + 2), new(x - rG1 - 1, y), new(x - rF - 1, y), DimKind.Angle);
        // 3 groove marks, not for a shotshell
        var marks = new List<Segment>();
        if (v("c_Z") > 0 && !IsShotShell(v))
        {
            marks.Add(new(new(x - rZ - 1, y0), new(x - rZ - 1, y0 + len0)));
            marks.Add(new(new(x + rZ + 1, y0), new(x + rZ + 1, y0 + len0)));
        }
        Add("Z", "c_Z", 8, 2, new(x + rZ + 2, y0 + len0 / 3), kind: DimKind.Diameter, highlight: true);
        // 4 freebore
        Cone("freebore", bc, rG1, rG1, Ls - Lh);
        bc += Ls - Lh; y = y0 + bc;
        Add("h ", "c_h_", 13, 1, new(x + rG1 + 1, y), new(x + rH2 + 1, y + Lh));
        // 5 throat
        Cone("throat", bc, rG1, rH2, Lh);
        bc += Lh; y = y0 + bc;
        Add("H2", "c_H2", 4, 2, new(x - rH2 - 1, y), kind: DimKind.Diameter, highlight: true);
        Add("α1", "c_alpha1", 9, AngleOffset(), new(x - rH2, y), new(x + rH2, y), DimKind.Angle);
        Add("L3", "c_L3", 1, 1, new(x + rH2 + 1, y));
        // 6 neck
        if (L3 > 0 && L2 > 0) { Cone("neck", bc, rH2, rH1, L3 - L2, capBottom: false); bc += L3 - L2; }
        y = y0 + bc;
        Add("H1", "c_H1", 4, 2, new(x - rH1 - 1, y), kind: DimKind.Diameter);
        Add("L2", "c_L2", 1, 1, new(x + rH1 + 1, y));
        Add("r2 ", "c_r2_", 8, 2, new(x + rH1 + 1, y));
        // 7 shoulder
        if (L2 > 0 && L1 > 0) { Cone("shoulder", bc, rH1, rP2, L2 - L1); bc += L2 - L1; }
        y = y0 + bc;
        Add("P2", "c_P2", 4, 2, new(x - rP2 - 1, y), kind: DimKind.Diameter);
        Add("α", "c_alpha", 9, AngleOffset(), new(x - rP2, y), new(x + rP2, y), DimKind.Angle);
        Add("L1", "c_L1", 1, 1, new(x + rP2 + 1, y));
        Add("r1max", "c_r1max", 8, 2, new(x + rP2 + 1, y));
        // 8 body; L0/P0 sit after the first body cone, else at the current bc
        double yP0 = y;
        if (L0 > 0 && L1 > 0)
        {
            Cone("body", bc, rP2, rP0, L1 - L0); bc += L1 - L0; yP0 = y0 + bc;
            Cone("body", bc, rP0 + 1, rP1, L0 - LE); bc += L0 - LE;
        }
        else if (L1 > 0) { Cone("body", bc, rP2, rP1, L1 - LE); bc += L1 - LE; }
        else if (L3 > 0) { bc += 1; LS += 1; Cone("body", bc, rH2, rP1, L3 - LE); bc += L3 - LE; }
        Add("L0", "c_L0", 1, 1, new(x + rP0 + 1, yP0));
        Add("P0", "c_P0", 4, 2, new(x - rP0 - 1, yP0), kind: DimKind.Diameter);
        // 9 end of body
        double bcBody = bc;
        y = y0 + bc;
        Add("P1", "c_P1", 14, 2, new(x - rP1 - 1, y), kind: DimKind.Diameter, highlight: true);
        Add("r ", "c_r_", 8, 2, new(x + rP1 + 1, y));
        // 10 rim recess, 11 rim
        if (v("c_E") > 0) { Tube("E", bc, Math.Max(Math.Max(rR1, rR3), rP1), LE); bc += LE; }
        if (v("c_R") > 0) { Tube("R", bc, rR1, LR); if (v("c_E") == 0) bc += LR; }
        y = y0 + bc;
        Add("R", "c_R", 0, 1, new(x - rR1 - 1, y), new(x - rR1 - 1, y - LR), highlight: true);
        Add("E", "c_E", 0, 1, new(x - rR1 - 1, y), new(x - rP1 - 1, bcBody + y0));
        Add("S", "c_S", 0, 1, new(x - rR1 - 1, y), new(x, y - LS));
        Add("R3", "c_R3", 6, 3, new(x + rR3 + 1, y - LE / 2), kind: DimKind.Diameter);
        Add("R1", "c_R1", 3, 1, new(x - rR1 - 1, y), new(x + rR1 + 1, y), DimKind.Diameter, highlight: true);
        double bottom = y0 + bc;

        // RenderDimensions_sort: a single-point length runs to the breech face beside the lane base
        for (int i = 0; i < dims.Count; i++)
        {
            var d = dims[i];
            if (d.Style is 1 && d.B == d.A) dims[i] = d with { B = new(x + half + 1, bottom) };
            else if (d.Style is 0 && d.B == d.A) dims[i] = d with { B = new(x - half - 1, bottom) };
        }

        var stock = new Box(x - fc / 2, y0, fc + 2, cc);
        return new ChamberGeometry(stock, x, half, bottom, Hatch(stock, fc / 10), pieces, marks,
            new Segment(new(x, y0), new(x, bottom)), dims);
    }

    /// <summary>45° hatch lines (x + y = c) across the box, <paramref name="step"/> apart along x.</summary>
    static List<Segment> Hatch(Box b, double step)
    {
        var list = new List<Segment>();
        if (!(step > 0)) return list;
        for (double c = b.X + b.Y + step; c < b.X + b.W + b.Y + b.H; c += step)
        {
            double x1 = Math.Max(b.X, c - (b.Y + b.H)), x2 = Math.Min(b.X + b.W, c - b.Y);
            list.Add(new(new(x1, c - x1), new(x2, c - x2)));
        }
        return list;
    }

    /// <summary>The drawn dimensions: right side style 13 then 1, each by value, cumulative lanes from 2 when
    /// F or Z exists; left style 0 the same; bottom diameters (3) cumulative; leaders and angles (9, 11) in their
    /// offset lane.</summary>
    public static List<DimensionLine> Lines(ChamberGeometry g, double unit)
    {
        var dims = g.Dimensions;
        int start = dims.Any(d => d.Name is "F" or "Z") ? 2 : 0;
        var lanes = new Dictionary<string, int>();
        void Stack(int lane, params int[] styles)
        {
            foreach (var style in styles)
                foreach (var d in dims.Where(d => d.Style == style).OrderBy(d => d.Value))
                    lanes[d.Name] = lane += d.Offset;
        }
        Stack(start, 13, 1);
        Stack(start, 0);
        Stack(0, 3);
        return dims.Select(d => CartridgeDimensions.Line(d, lanes.TryGetValue(d.Name, out var l) ? l : d.Offset, g.CentreX,
                g.Half + 1, g.Bottom, unit))
            .ToList();
    }

    /// <summary>The chamber picture for a width × height canvas: the title as the cartridge's, then the chamber
    /// fitted to the rest with its dimensions (our fit: GRT's CAD scale is not decoded).</summary>
    public static CartridgePicture Layout(Func<string, string?> column, double width, double height, DrawingOptions options,
        TextMeasure? measure = null)
    {
        const double M = CartridgeDrawing.Margin;
        if (!(width >= CartridgeDrawing.MinSize && height >= CartridgeDrawing.MinSize)
            || double.IsInfinity(width) || double.IsInfinity(height))
            return CartridgePicture.Empty;
        var cip = (column("cipname") ?? "").Trim();
        if (cip == "") return CartridgePicture.Empty with { NoCaliber = true };
        double V(string n) => GrtLoad.Val(column(n) ?? "") is var v && double.IsFinite(v) ? v : 0;
        measure ??= CartridgeDrawing.EstimateText;
        var alt = (column("altname") ?? "").Trim();
        var pic = CartridgePicture.Empty with
        {
            Name = alt != "" && alt != cip ? $"{cip} ({alt})" : cip,
            Standard = (column("standard") ?? "").Trim(),
            Title = options.Title,
            TableAnchor = new Pt(width - M - 2, M),
        };
        double top = M + (options.Title ? CartridgeDrawing.TitleHeight : 0) + M;
        double availW = width - 2 * M, availH = height - top - M, length = MaxLengthChamber(V);
        if (!(length > 0) || availH <= 0 || availW <= 0) return CartridgeDrawing.Fit(pic, width, height, measure);

        double scale = availH / length;
        for (int pass = 0; pass < 8; pass++)
        {
            double unit = Math.Clamp(0.5 * scale, 4, 6);
            var g = Build(V, scale, 0, 0, unit);
            if (g is null) return CartridgeDrawing.Fit(pic, width, height, measure);
            var lines = options.Dimensioning ? Lines(g, unit) : [];
            var b = Bounds(g, lines, measure);
            double fit = Math.Min(availW / b.W, availH / b.H);
            if (fit < 1 && pass < 7) { scale *= fit * 0.99; continue; }
            // place it: left edge at the margin, top below the title, centered across when there is room
            double dx = M - b.X + Math.Max(0, (availW - b.W) / 2), dy = top - b.Y;
            g = Build(V, scale, CartridgeDrawing.Round(dx), dy, unit)!;
            return CartridgeDrawing.Fit(pic with
            {
                Scale = scale,
                Unit = unit,
                CentreX = g.CentreX,
                Geometry = g,
                CentreLine = g.CentreLine,
                Dimensions = options.Dimensioning ? Lines(g, unit) : [],
            }, width, height, measure);
        }
        return CartridgeDrawing.Fit(pic, width, height, measure);
    }

    /// <summary>GRT's returned rect: with <paramref name="dimensioning"/> from the axis, half +
    /// 3.5·unit per lane (nLeft at least 2) + <paramref name="pad"/> on each side, from <paramref name="yStart"/> down
    /// to the breech face plus pad and the bottom lanes; without the stock width fc plus pad each side.
    /// Label text is not in it.</summary>
    internal static Box Area(ChamberGeometry g, double unit, double yStart, double pad, bool dimensioning = true)
    {
        if (!dimensioning)
        {
            double fc = g.Stock.W - 2;   // the stock rect is fc + 2 wide
            return new Box(g.CentreX - fc / 2 - pad, yStart, fc + 2 * pad, g.Bottom + pad - yStart);
        }
        var dims = g.Dimensions;
        double lane = 3.5 * unit;
        int start = dims.Any(d => d.Name is "F" or "Z") ? 2 : 0;
        int Lanes(Func<int, bool> style) => dims.Where(d => style(d.Style)).Sum(d => d.Offset);
        int nLeft = Math.Max(2, start + Lanes(s => s == 0)), nRight = start + Lanes(s => s == 1 || s >= 13),
            n3 = 1 + Lanes(s => s == 3);   // the style 2/3 counters start at 1
        double left = lane * nLeft + g.Half, right = lane * nRight + g.Half;
        return new Box(g.CentreX - left - pad, yStart, left + right + 2 * pad, g.Bottom + pad - yStart + lane * n3);
    }

    /// <summary>The stock block, every dimension line (arcs included) and every label box.</summary>
    internal static Box Bounds(ChamberGeometry g, IReadOnlyList<DimensionLine> lines, TextMeasure measure) =>
        CartridgeDrawing.Bounds([new(g.Stock.X, g.Stock.Y), new(g.Stock.X + g.Stock.W, Math.Max(g.Stock.Y + g.Stock.H, g.Bottom))],
            lines, measure);
}
