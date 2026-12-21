// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core;

public enum DimKind { Length, Diameter, Angle }

/// <summary>A registered dimension: the value with its two points, side style (0 left length, 1 right length,
/// 3 bottom diameter, 4 left leader, 8 right leader, 9/10/11 angles) and lane offset. Column is the caliber column it
/// shows (the value list row it links to).</summary>
public sealed record Dim(string Name, double Value, int Style, int Offset, Pt A, Pt B, DimKind Kind, bool Highlight,
    string Column);

/// <summary>GRT's dimension group and RenderDimensions: what the outline registers, the lanes, the lines.</summary>
internal static class CartridgeDimensions
{
    /// <summary>Every dimension in GRT's registration order (projectile → neck → body → base), values > 0 only.
    /// The group is keyed by name: a name registered again keeps its place and takes the later entry (so P2 ends as the
    /// left leader).</summary>
    public static List<Dim> Register(Func<string, double> v, Marks m, double xC, double scale)
    {
        var list = new List<Dim>();
        void Add(string name, int style, int offset, Pt a, Pt b, DimKind kind = DimKind.Length, bool highlight = false,
            string? column = null)
        {
            double value = v(column ?? name);
            if (!(value > 0)) return;
            var d = new Dim(name, value, style, offset, a, b, kind, highlight, column ?? name);
            int i = list.FindIndex(x => x.Name == name);
            if (i >= 0) list[i] = d; else list.Add(d);
        }
        Pt Left(double r, double y) => new(xC - r, y);
        Pt Right(double r, double y) => new(xC + r, y);
        Pt Axis(double y) => new(xC, y);
        var head = Axis(m.Head);
        Pt RightRound(double r, double y) => new(CartridgeDrawing.Round(xC + r), CartridgeDrawing.Round(y));
        if (ChamberDrawing.IsShotShell(v))
        {
            // Shot shell: GRT's own set, all highlighted, from the hull top 7·scale below the tip; no α, β, emin, E1, δ,
            // f, E or S
            Add("H2", 4, 1, Left(m.RH2, m.Mouth), Left(m.RH2, m.Mouth), DimKind.Diameter, highlight: true);
            Add("F", 8, 1, Right(m.RF, m.Mouth), Right(m.RF, m.Mouth), DimKind.Diameter, highlight: true, column: "c_F");
            Add("L3", 1, 1, Right(m.RH2, m.Mouth), head, highlight: true);
            Add("R", 0, 1, Left(m.RR1, m.Head), Left(m.RR1, m.GrooveBottomEnd), highlight: true);
            Add("L2", 1, 1, Right(m.RP1, m.BodyBottom), Right(m.RR1, m.Head), highlight: true);
            Add("R1", 3, 1, Left(m.RR1 + 1, m.Head), Right(m.RR1 + 1, m.Head), DimKind.Diameter, highlight: true);
            Add("P1", 4, 1, Left(m.RP1 + 1, (m.BodyBottom + m.GrooveBottomTop) / 2),
                Left(m.RP1 + 1, (m.BodyBottom + m.GrooveBottomTop) / 2), DimKind.Diameter, highlight: true);
            Add("M", 1, 1, Axis(m.Head - scale * v("M")), head);
            Add("L6", 1, 1, Axis(m.Tip), head, highlight: true);
            return list;
        }
        // α: the shoulder bottom's radius; without a shoulder the radius the body starts from. The
        // 7·scale GRT adds for shot shells is only in their branch, which has no α.
        double rTop = m.RP2 > 0 ? m.RP2 : m.NeckBottom > m.Mouth ? m.RH1 : m.RH2 > 0 ? m.RH2 : m.RP1;
        // β: rBeta falls back to rR1 (ours is rMax without a chamfer, so: no chamfer → rR1)
        double rBeta = v("f") > 0 && m.RBeta > 0 ? m.RBeta : m.RR1;

        Add("G1", 8, 1, Right(m.RG1, m.Mouth), Right(m.RG1, m.Mouth), DimKind.Diameter, highlight: true);
        Add("H2", 4, 1, Left(m.RH2, m.Mouth), Left(m.RH2, m.Mouth), DimKind.Diameter);
        // The neck re-registers G1 when Cvt(scale·(L6 − L3)) < 0: style 8 offset 1 at
        // (xC + R(H2), mouth − a4), highlighted, Ø; G1 keeps its first place (Add replaces in place)
        double a4 = Math.Truncate(scale * (v("L6") - v("L3")));
        if (a4 < 0)
            Add("G1", 8, 1, Right(m.RH2, m.Mouth - a4), Right(m.RH2, m.Mouth - a4), DimKind.Diameter, highlight: true);
        // GRT's neck y for 'r2 ' and L2: mouth + neckLen − 1, neckLen = Cvt(scale·(L3 − L2))
        // (0 without L2); Cvt truncates, as the outline's neck does.
        double neckY = m.Mouth + (v("L2") > 0 ? Math.Truncate(scale * (v("L3") - v("L2"))) : 0) - 1;
        // Neck registration order: H2, ['G1' only if L6 < L3], 'r2 ', L2, L3, H1, P2, P2
        // r2 > 0: key 'r2 ' (trailing space), column r2; a right leader at (xC + R(H2),
        // neckY), a length, not highlighted
        Add("r2 ", 8, 1, Right(m.RH2, neckY), Right(m.RH2, neckY), column: "r2");
        // L2 > 0: style 1 offset 1 from (xC + R(H1), neckY) to the head, not highlighted
        Add("L2", 1, 1, Right(m.RH1, neckY), head);
        // L3 > 0: from (xC + R(H2), mouth) to the head, highlighted
        Add("L3", 1, 1, Right(m.RH2, m.Mouth), head, highlight: true);
        Add("H1", 4, 1, Left(m.RH1, m.NeckBottom), Left(m.RH1, m.NeckBottom), DimKind.Diameter);
        Add("P2", 8, 1, Right(m.RP2, m.ShoulderBottom), Right(m.RP2, m.ShoulderBottom), DimKind.Diameter);
        Add("P2", 4, 1, Left(m.RP2, m.ShoulderBottom), Left(m.RP2, m.ShoulderBottom), DimKind.Diameter);
        // L0 > 0 (body): L0 from the lower body cone's top at R(P0) (R(P1) without P0)
        // to the head; P0 (P0 > 0 only) a left leader 1 px outside R(P0) at the same y. GRT registers both before L1.
        if (v("L0") > 0)
        {
            Add("L0", 1, 1, Right(m.RMid, m.L0Split), head);
            Add("P0", 4, 1, Left(m.RMid + 1, m.L0Split), Left(m.RMid + 1, m.L0Split), DimKind.Diameter);
        }
        // L1 (body): from the body top at GRT's rTop (as r1min) to the head
        Add("L1", 1, 1, Right(m.RBodyTop, m.ShoulderBottom), head);
        // r1min > 0 (body): a right leader at the body top's radius (no −1),
        // a length (no Ø), not highlighted; after L1, before α
        Add("r1min", 8, 1, Right(m.RBodyTop, m.ShoulderBottom), Right(m.RBodyTop, m.ShoulderBottom));
        Add("α", 9, 1, Left(rTop, m.ShoulderBottom), Right(rTop, m.ShoulderBottom), DimKind.Angle, column: "alpha");
        Add("R", 0, 1, Left(m.RR1, m.GrooveBottomEnd), Left(m.RR1, m.Head));
        Add("R1", 3, 1, Left(m.RR1, m.Head), Right(m.RR1, m.Head), DimKind.Diameter);
        Add("P1", 4, 1, Left(m.RP1, m.BodyBottom), Left(m.RP1, m.BodyBottom), DimKind.Diameter);
        Add("β", 10, 2, RightRound(rBeta + 1, m.Head), RightRound(m.RR1 + 1, m.Head), DimKind.Angle, column: "beta");
        Add("emin", 1, 2, Right(m.RE1, m.GrooveBottomTop), Right(m.RE1, m.GrooveBottomEnd), column: "Emin");
        Add("E1", 3, 1, Left(m.RE1, m.GrooveBottomEnd), Right(m.RE1, m.GrooveBottomEnd), DimKind.Diameter);
        if (m.Belt)
            Add("δ", 11, 3, RightRound(m.RE1 + 1, m.GrooveBottomTop), RightRound(m.RE1 + 1, m.GrooveBottomTop),
                DimKind.Angle, column: "delta");
        Add("f", 0, 1, Left(m.RR1, m.ChamferTop), Left(m.RBeta, m.Head));
        Add("E", 0, 1, Left(m.RP1, m.BodyBottom), Left(m.RR1, m.Head));
        Add("S", 1, 1, Axis(m.Head - scale * v("S")), head);
        Add("M", 1, 1, Axis(m.Head - scale * v("M")), head);
        Add("L6", 1, 1, Axis(m.Tip), head, highlight: true);
        return list;
    }

    /// <summary>How many lanes the bottom diameters (style 3) take below the head; the outline does not matter.</summary>
    public static int BottomLanes(Func<string, double> v) =>
        Register(v, new Marks(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, false), 0, 1)
            .Where(d => d.Style == 3).Sum(d => d.Offset);

    /// <summary>The .grtload's V is grains of water; 1 grain = 64.79891 mg.</summary>
    public const double GrainsWaterToMl = 0.06479891;

    /// <summary>The values table: every registered dimension in order, then GRT's raw rows — Pmax always (in
    /// the pressure color), PK, PE, EE, Q, V, b, N, u, Fe, Fe_proof, Fe_auto when > 0; the chamber view
    /// (<paramref name="chamber"/>) has no V, shows N as a whole number and puts the raw rows
    /// first, as GRT's chamber tab shows them. In the load's units like
    /// GRT (metric when null): mm with two decimals or inches with four; area follows the length (mm² or in²), and so
    /// do the raw lengths b, u and the Fe rows; the case volume V shows in the case volume's own unit (its ruler, as GRT
    /// prints each value in its key's unit); pressure and energy in their own units. Angles and the unitless rows keep two decimals.</summary>
    public static List<TableRow> Table(IReadOnlyList<Dim> dims, Func<string, double> v, UnitSet? units = null,
        bool chamber = false)
    {
        units ??= UnitSet.Metric;
        bool inch = units[Quantity.Length] == UnitCatalog.Inch;
        var bar = units[Quantity.Pressure];
        var joule = units[Quantity.Energy];
        string Length(double mm) => inch ? Num(mm / 25.4, "0.0000") : Num(mm);   // inches with 4 decimals as GRT
        string Pressure(double b) => bar == UnitCatalog.Bar ? Num(b) + " bar" : Num(bar.FromBase(b), "0") + " " + bar.Symbol;
        string Energy(double j) => joule == UnitCatalog.Joule ? Num(j) + " J" : Num(joule.FromBase(j), "0") + " " + joule.Symbol;
        string Area(double mm2) => inch ? Num(mm2 / (25.4 * 25.4), "0.0000") + " in²" : Num(mm2) + " mm²";
        // the case volume in its own ruler unit, the main panel's (GRT's 'casevol' key; grain H2O unless picked)
        var casevol = units["casevol", Quantity.Volume];
        string Volume(double grains) => Num(casevol.FromBase(grains * UnitCatalog.GrainH2O.Factor),
            casevol.Decimals == 0 ? "0" : "0." + new string('0', casevol.Decimals)) + " " + VolumeLabel(casevol);

        var rows = dims.Select(d => new TableRow(Label(d), d.Kind == DimKind.Angle ? Num(d.Value) : Length(d.Value),
            d.Highlight ? RowRole.Highlight : RowRole.Normal)).ToList();
        rows.Add(new("Pmax", Pressure(Math.Max(0, v("Pmax"))), RowRole.Pressure));
        void Raw(string label, double value, Func<double, string>? show = null)
        {
            if (value > 0) rows.Add(new(label, (show ?? (x => Num(x)))(value), RowRole.Normal));
        }
        Raw("PK", v("PK"), Pressure);
        Raw("PE", v("PE"), Pressure);
        Raw("EE", v("EE"), Energy);
        Raw("Q", v("c_Q"), Area);
        if (!chamber) Raw("V", v("V"), Volume);
        Raw("b", v("c_b_"), Length);   // GRT's keys 'b ' and 'u ', shown trimmed
        Raw("N", v("c_N"), chamber ? x => Num(x, "0") : null);
        Raw("u", v("c_u_"), Length);
        Raw("Fe", v("c_Fe"), Length);
        Raw("Fe_proof", v("c_Fe_proof"), Length);
        Raw("Fe_auto", v("c_Fe_auto"), Length);
        return chamber ? [.. rows.Skip(dims.Count), .. rows.Take(dims.Count)] : rows;
    }

    /// <summary>A volume unit as the app shows it (FileUnits.Pretty): "gr H₂O", "in³", "cm³", "mm³", "g H₂O".</summary>
    static string VolumeLabel(UnitDef u) => u.Label.Replace("H2O", "H₂O").Replace("3", "³");

    static string Num(double x, string format = "0.00") => x.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>"Ø" before diameters, "°" after angles.</summary>
    public static string Label(Dim d) => d.Kind switch
    {
        DimKind.Diameter => "Ø" + d.Name.Trim(),
        DimKind.Angle => d.Name.Trim() + "°",
        _ => d.Name.Trim(),
    };

    /// <summary>The drawn dimensions. Lengths left (0), right (1) and bottom diameters (3) are sorted
    /// ascending by value per side and stacked outwards, each lane `offset` further than the one before; leaders
    /// (4, 8) and angles (9, 10, 11) sit in the lane of their offset. Labels are kept at or above <paramref name="labelMaxY"/> (our guard,
    /// so a label below the head stays inside the panel).</summary>
    public static List<DimensionLine> Lines(IReadOnlyList<Dim> dims, Marks m, double xC, double unit, double labelMaxY)
    {
        var lanes = new Dictionary<string, int>();
        foreach (var style in new[] { 0, 1, 3 })
        {
            int lane = 0;
            foreach (var d in dims.Where(d => d.Style == style).OrderBy(d => d.Value))   // stable: ties keep registration order
                lanes[d.Name] = lane += d.Offset;
        }
        return dims
            .Select(d => Line(d, lanes.TryGetValue(d.Name, out var l) ? l : d.Offset, xC, m.RMax, m.Head, unit))
            .Select(d => d.LabelAt.Y > labelMaxY ? d with { LabelAt = d.LabelAt with { Y = labelMaxY } } : d).ToList();
    }

    /// <summary>One dimension in its lane: lengths start beside xC ± rMax, bottom diameters below <paramref name="head"/>.
    /// Styles 13 (two-point right length) draw as 1; 14 is a 45° leader up and out from its point; 6 draws as 8.
    /// Angles: 9 an arc across a chord about the cone apex, 10 from a base leg to +x
    /// turned up by the value, 11 from a leg straight up turned clockwise by it.</summary>
    internal static DimensionLine Line(Dim d, int lane, double xC, double rMax, double head, double unit)
    {
        static double Round(double x) => CartridgeDrawing.Round(x);
        double headLen = Round(1.2 * unit), headW = Round(2.1 * unit);
        double inset = 0.9 * unit, extra = 1.5 * unit, laneW = 3.5 * unit, off = lane * laneW;
        var lines = new List<Segment>();
        var centre = new List<Segment>();
        var heads = new List<IReadOnlyList<Pt>>();
        Pt label;
        var align = LabelAlign.Centre;
        double dy = 0;
        Pt areaA, areaB;
        void Arrow(Pt from, Pt tip)
        {
            lines.Add(new(from, tip));
            heads.Add(Head(from, tip, headLen, headW));
        }
        void Arc(Pt c, double r, double start, double sweep)   // ArcPixels, as a polyline in ≤ 2° steps
        {
            int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / 2));
            var prev = Polar(c, r, start);
            for (int i = 1; i <= n; i++)
            {
                var next = Polar(c, r, start + sweep * i / n);
                lines.Add(new(prev, next));
                prev = next;
            }
        }
        void HeadAt(Pt tip, double ang) => heads.Add(AngleHead(tip, ang, headLen, headW));

        switch (d.Style)
        {
            case 0:
            case 1:
            case 13:
            {
                double side = d.Style == 0 ? -1 : 1;
                double xb = CartridgeDrawing.Round(d.Style == 0
                    ? Math.Min(Math.Min(d.A.X, d.B.X), xC - rMax)
                    : Math.Max(Math.Max(d.A.X, d.B.X), xC + rMax));
                double xe = xb + side * off;
                lines.Add(new(d.A, new(xe, d.A.Y)));   // extension lines
                lines.Add(new(d.B, new(xe, d.B.Y)));
                double x = CartridgeDrawing.Round(xe - side * inset);
                double y1 = Math.Min(d.A.Y, d.B.Y), y2 = Math.Max(d.A.Y, d.B.Y);
                if (y2 - y1 >= 30)
                {
                    lines.Add(new(new(x, y1), new(x, y2)));
                    heads.Add(Head(new(x, y2), new(x, y1), headLen, headW));
                    heads.Add(Head(new(x, y1), new(x, y2), headLen, headW));
                    label = new(x, (y1 + y2) / 2);
                }
                else
                {
                    // short: a stub between, arrows from outside pointing in, the label below
                    double below = CartridgeDrawing.Round(7 * unit);
                    lines.Add(new(new(x, y1), new(x, y2)));
                    Arrow(new(x, y1 - Math.Max(8, laneW)), new(x, y1));
                    Arrow(new(x, y2 + below), new(x, y2));
                    label = new(x, y2 + below + CartridgeDrawing.LineHeight / 2);
                }
                (areaA, areaB) = (new(x, y1), new(x, y2));   // Style 0: (rect.x, y1, rect.x + rect.w, y2)
                break;
            }
            case 3:
            {
                double y = head + off - inset;
                lines.Add(new(d.A, new(d.A.X, y)));
                lines.Add(new(d.B, new(d.B.X, y)));
                lines.Add(new(new(d.A.X, y), new(d.B.X, y)));
                heads.Add(Head(new(d.B.X, y), new(d.A.X, y), headLen, headW));
                heads.Add(Head(new(d.A.X, y), new(d.B.X, y), headLen, headW));
                label = new((d.A.X + d.B.X) / 2, y);
                (areaA, areaB) = (new(d.A.X, y), new(d.B.X, y));   // Style 3: (x1, rect.y, x2, rect.y + rect.h)
                break;
            }
            case 14:
            {
                double side = d.A.X < xC ? -1 : 1, run = Math.Max(0, rMax + off + inset - Math.Abs(d.A.X - xC));
                var start = new Pt(d.A.X + side * run, d.A.Y - run);
                Arrow(start, d.A);
                label = start;
                (areaA, areaB) = (start, new(d.A.X, start.Y));
                break;
            }
            case 9:
            {
                double a = d.Value, x1 = d.A.X, y1 = d.A.Y, x2 = d.B.X, cx = (x1 + x2) / 2, chord = Math.Abs(x2 - x1);
                if (!(chord > 0))   // our guard: no chord, no arc
                {
                    label = new(cx, y1);
                    (areaA, areaB) = (label, label);
                    break;
                }
                double R = chord / (2 * Math.Sin(a * Math.PI / 360));
                double cy = y1 - Math.Sqrt(Math.Max(0, 4 * R * R - chord * chord)) / 2;   // y1 − (R − sag)
                centre.Add(new(new(cx - extra, cy - extra), new(cx + extra, cy + extra)));
                centre.Add(new(new(cx + extra, cy - extra), new(cx - extra, cy + extra)));
                double ux = (x1 - cx) / R, uy = (y1 - cy) / R;
                var p = new Pt(Round(cx + (R + off) * ux), Round(cy + (R + off) * uy));
                lines.Add(new(d.A, p));   // AngleLines_to_S's dashed flanks are not drawn
                lines.Add(new(d.B, new(Round(2 * cx - p.X), p.Y)));
                double rA = R + off - inset, ax1 = Round(cx + rA * ux), ax2 = Round(2 * cx - ax1), ay = Round(cy + rA * uy);
                ArcWithArrows(new(ax1, ay), new(ax2, ay), a);
                label = new(Round(cx), Round(cy + rA));
                dy = -0.5;
                (areaA, areaB) = (new(ax1, ay), new(ax2, label.Y));
                break;
            }
            case 10:
            {
                double v = d.Value, start = 90 - Math.Truncate(v), r = off + d.B.X - d.A.X;
                lines.Add(new(d.A, new(Round(d.A.X + r), d.A.Y)));
                var p = Polar(d.A, r, start);
                lines.Add(new(d.A, new(Round(p.X), Round(p.Y))));
                r -= inset;
                Arc(d.A, r, start, v);
                p = Polar(d.A, r, start);
                HeadAt(new(d.A.X + r, d.A.Y), 180);
                HeadAt(p, -v);
                (areaA, areaB) = (new(Round(d.A.X + r), d.A.Y), new(Round(p.X), Round(p.Y)));
                var l = Polar(d.A, r, 90 - v / 2);
                label = new(Round(l.X), Round(l.Y));
                align = LabelAlign.Left;
                break;
            }
            case 11:
            {
                double v = d.Value, iv = Math.Truncate(v), x1 = d.A.X, y1 = d.A.Y, r = off;
                lines.Add(new(d.A, new(x1, Round(y1 - r))));
                lines.Add(new(d.A, Polar(d.A, r, v)));
                r -= inset;
                Arc(d.A, r, 0, v);
                var p = Polar(d.A, r, v);
                align = LabelAlign.Right;
                if (iv < 30)   // narrow: arrows outside, label left of a leader
                {
                    double lx = Round(x1 - headW - inset), ly = Round(y1 - r);
                    lines.Add(new(new(lx, ly), new(x1, ly)));
                    HeadAt(new(x1, y1 - r), 90);
                    HeadAt(p, iv - 90);
                    label = new(lx, ly);
                    (areaA, areaB) = (new(Round(p.X + headW), p.Y), new(Round(p.X + headW), p.Y));
                }
                else
                {
                    HeadAt(new(x1, y1 - r), -90);
                    HeadAt(p, iv + 90);
                    label = new(x1, Round(y1 - r));
                    dy = 1;
                    (areaA, areaB) = (label, new(Round(p.X), Round(p.Y)));
                }
                break;
            }
            default:   // 4 left leader, 8 right leader; x = base ∓ off ∓ inset
            {
                double side = d.Style == 4 ? -1 : 1;
                var start = new Pt(xC + side * (rMax + off + inset), d.A.Y - extra);
                Arrow(start, d.A);
                label = start;
                (areaA, areaB) = (start, new(d.A.X, start.Y));   // Style 4: (labelX, rect.y, x1, rect.y + rect.h)
                break;
            }
        }
        return new DimensionLine(d.Name, Label(d), d.Style, lane, d.Highlight, lines, heads, label, d.Column)
        {
            CentreLines = centre,
            Align = align,
            LabelDy = dy,
            AreaA = areaA,
            AreaB = areaB,
        };

        // ArcWithArrows: the arc of angle a through both chord ends about its own apex, a head at each end
        void ArcWithArrows(Pt p1, Pt p2, double a)
        {
            double chord = Math.Sqrt((p2.X - p1.X) * (p2.X - p1.X) + (p2.Y - p1.Y) * (p2.Y - p1.Y));
            double r = chord / (2 * Math.Sin(a * Math.PI / 360));
            var c = new Pt((p1.X + p2.X) / 2, (p1.Y + p2.Y) / 2 - Math.Sqrt(Math.Max(0, 4 * r * r - chord * chord)) / 2);
            Arc(c, r, 180 - a / 2, a);
            if (headW >= 1 && chord >= headW)
            {
                HeadAt(p1, a / 2 - 90);
                HeadAt(p2, 90 - a / 2);
            }
        }
    }

    /// <summary>Polar: compass bearing b (0 up, 90 = +x, clockwise on screen) at distance r.</summary>
    static Pt Polar(Pt o, double r, double b)
    {
        double t = (b - 90) * Math.PI / 180;
        return new(o.X + r * Math.Cos(t), o.Y + r * Math.Sin(t));
    }

    /// <summary>Arrow: a triangle with legs <paramref name="leg"/> from the tip and a <paramref name="baseW"/>
    /// base, its body towards screen angle ang + 90 (0 = +x, 90 = down).</summary>
    static Pt[] AngleHead(Pt tip, double ang, double baseW, double leg)
    {
        double th = Math.Acos((2 * leg * leg - baseW * baseW) / (2 * leg * leg)), phi = (ang + 90) * Math.PI / 180;
        return [tip, new(tip.X + leg * Math.Cos(phi - th / 2), tip.Y + leg * Math.Sin(phi - th / 2)),
            new(tip.X + leg * Math.Cos(phi + th / 2), tip.Y + leg * Math.Sin(phi + th / 2))];
    }

    /// <summary>A filled arrowhead: tip, then the two base corners headLen back along the line.</summary>
    static Pt[] Head(Pt from, Pt tip, double len, double width)
    {
        double dx = tip.X - from.X, dy = tip.Y - from.Y, d = Math.Sqrt(dx * dx + dy * dy);
        if (d == 0) (dx, dy, d) = (0, 1, 1);
        double ux = dx / d, uy = dy / d, bx = tip.X - ux * len, by = tip.Y - uy * len;
        double px = -uy * width / 2, py = ux * width / 2;
        return [tip, new(bx + px, by + py), new(bx - px, by - py)];
    }
}
