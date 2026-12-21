// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.Engine;

namespace Grt.Core;

/// <summary>The color a CAD sheet line of text is drawn in.</summary>
public enum CadInk { Border, Text, Pressure, Energy }

/// <summary>A line of text: left edge X, vertical center Y, pixel size.</summary>
public sealed record CadText(string Text, double X, double Y, double Size, CadInk Ink);

/// <summary>Outlined boxes, lines (border color) and texts, painted inside Clip when set.</summary>
public sealed record CadLayer(Box? Clip, IReadOnlyList<Box> Rects, IReadOnlyList<Segment> Lines, IReadOnlyList<CadText> Texts)
{
    public static readonly CadLayer None = new(null, [], [], []);
}

/// <summary>One values table row: "∅ R1 = 0.4728 in".</summary>
public sealed record CadRow(string Category, string Symbol, string Name, string Value, string Unit, CadInk Ink);

/// <summary>GRT's CAD sheet (Draft window) laid out for one zoomed canvas. Everything is in canvas pixels except
/// Drawing, which is in its own units: canvas = DrawingOrigin + A12 · point.</summary>
public sealed record CadSheetPicture
{
    /// <summary>Nothing to draw: the canvas is too small.</summary>
    public static readonly CadSheetPicture Empty = new();

    /// <summary>GRT's size ratio max(1, height / 1000): band, title block, texts and the drawing grow with it.</summary>
    public double A12 { get; init; } = 1;
    /// <summary>The outer frame.</summary>
    public Box Sheet { get; init; }
    public double Band { get; init; }
    /// <summary>Frame, ruler and center marks.</summary>
    public CadLayer Frame { get; init; } = CadLayer.None;
    public IReadOnlyList<IReadOnlyList<Pt>> Triangles { get; init; } = [];
    /// <summary>The title block; its Clip is the block.</summary>
    public CadLayer Header { get; init; } = CadLayer.None;
    /// <summary>Where the round logo goes (empty when there is no caliber).</summary>
    public Box Logo { get; init; }
    /// <summary>The values table; its Clip is the room it may use.</summary>
    public CadLayer Table { get; init; } = CadLayer.None;
    /// <summary>The drawing area (the drawing is clipped to it).</summary>
    public Box Area { get; init; }
    /// <summary>Paper mm per real mm (GRT's a10) and its header text.</summary>
    public double Ratio { get; init; }
    public string ScaleText { get; init; } = "? : 1";
    public CartridgePicture Drawing { get; init; } = CartridgePicture.Empty;
    public Pt DrawingOrigin { get; init; }
    /// <summary>The drawing's box with its dimensions, in canvas pixels.</summary>
    public Box DrawingBounds { get; init; }
    /// <summary>CartridgeChamber (and Stacked) only: the chamber (Drawing is the cartridge), at DrawingOrigin like it.</summary>
    public CartridgePicture Chamber { get; init; } = CartridgePicture.Empty;
    public Box ChamberBounds { get; init; }
    /// <summary>CartridgeChamberStacked only: GRT's chamber hit rect (ibg+0x348), ChamberBounds moved a further
    /// v238 + 1 down (GRT's quirk). Empty in the other modes.</summary>
    public Box ChamberHit { get; init; }
    /// <summary>CartridgeChamber only: the chamber table, right-aligned; Table (the cartridge's) sits left of it.</summary>
    public CadLayer ChamberTable { get; init; } = CadLayer.None;
    public bool NoCaliber { get; init; }
    /// <summary>The chamber sheet of a caliber without chamber values.</summary>
    public bool NoChamber { get; init; }
}

/// <summary>GRT's CAD sheet (RenderCaliber_CAD sheet): a frame with a 0–9 / A–F
/// ruler, the title block, the cartridge or chamber at an auto-fitted scale, and the values table by category.</summary>
public static class CadSheet
{
    /// <summary>GRT draws at 96 dpi: px per mm.</summary>
    public const double PxMm = 96 / 25.4;

    public const string Brand = "GMP";

    /// <summary>GRT's image export margins (ExportDrawingWin.mSaveAs); the Draft window uses 2 mm.</summary>
    public const double ExportMarginMm = 5;

    /// <summary>The CAD mode GRT's image export (ExportDrawingWin.mSaveAs) picks for a page:
    /// 'cartridge+chamber' side by side only when the height is less than the width, else mode "" (stacked).</summary>
    public static DrawingKind ExportKind(double widthMm, double heightMm) =>
        heightMm < widthMm ? DrawingKind.CartridgeChamber : DrawingKind.CartridgeChamberStacked;

    /// <summary>"2.12 : 1", "1 : 2.00", or "? : 1".</summary>
    public static string ScaleText(double ratio) =>
        ratio >= 1 ? ratio.ToString("0.00", CultureInfo.InvariantCulture) + " : 1"
        : ratio > 0 ? "1 : " + (1 / ratio).ToString("0.00", CultureInfo.InvariantCulture)
        : "? : 1";

    /// <summary>The sheet for a canvas of <paramref name="width"/> × <paramref name="height"/> (the zoomed size).
    /// <paramref name="word"/> translates the English words (labels, titles, categories). <paramref name="marginMm"/>
    /// is the margin on all four sides: 2 mm in the Draft window, <see cref="ExportMarginMm"/> in GRT's image export.
    /// The image export lays the page out at <paramref name="dpi"/> 300 with
    /// <paramref name="a12"/> 1 (the screen: 96 and max(1, height/1000)) and <paramref name="paddingMm"/> 10 between
    /// cartridge and chamber side by side (the screen: 0). With <paramref name="dimensioning"/> off the drawings have no
    /// dimension lines and the fit measures their bare outlines.</summary>
    public static CadSheetPicture Layout(Func<string, string?> column, DrawingKind kind, double width, double height,
        UnitSet? units = null, Func<string, string>? word = null, TextMeasure? measure = null, double marginMm = 2,
        double dpi = 96, double? a12 = null, double paddingMm = 0, bool dimensioning = true)
    {
        if (!(width >= CartridgeDrawing.MinSize && height >= CartridgeDrawing.MinSize)
            || double.IsInfinity(width) || double.IsInfinity(height))
            return CadSheetPicture.Empty;
        measure ??= CartridgeDrawing.EstimateText;
        word ??= w => w;
        static double I(double v) => Math.Truncate(v);
        // GRT's pxmm = dpi/25.4 and a12; our drawing units are 96-dpi px (PxMm), so the drawing scale is a12 · dpi/96
        double pxmm = dpi / 25.4, size = a12 ?? Math.Max(1, height / 1000);
        double L = I(marginMm * pxmm), W = I(width - L - marginMm * pxmm), H = I(height - L - marginMm * pxmm);
        double b = I(4 * pxmm * size), hdrH = I(10 * pxmm * size);
        double innerW = W - 2 * b, innerH = H - 2 * b;
        if (innerW < 1 || innerH - hdrH < 3) return CadSheetPicture.Empty;

        var pic = new CadSheetPicture
        {
            A12 = size * pxmm / PxMm,
            Sheet = new Box(L, L, W, H),
            Band = b,
            Frame = Frame(L, W, H, b, measure, out var triangles),
            Triangles = triangles,
            Area = new Box(L + b + 1, L + b + hdrH + 1, innerW - 2, innerH - hdrH - 2),
        };
        var header = new Box(L + b, L + b, innerW, hdrH);
        var cip = (column("cipname") ?? "").Trim();
        if (cip == "")
            return pic with
            {
                NoCaliber = true,
                Header = new CadLayer(header, [header], [], []),
                Drawing = CartridgePicture.Empty with { NoCaliber = true },
            };
        double V(string n) => GrtLoad.Val(column(n) ?? "") is var v && double.IsFinite(v) ? v : 0;

        pic = Fit(pic, kind, V, innerW, innerH, hdrH, b, pxmm, I(paddingMm * pxmm), dimensioning);
        string Col(string n) => (column(n) ?? "").Trim();
        var type = Col("ciptype").Split(' ');
        pic = pic with
        {
            Header = Header(header, cip, measure,
            [
                [("%1", word("Scale")), ("%2", pic.ScaleText)],
                [(word("Date"), Col("cipdate")), (word("Rev. Date"), Col("ciprevdate"))],
                [(word("Standard"), Col("standard")), (word("Type"), type.Length > 1 ? type[1] : "")],
                [("%", Col("ciporigin"))],
            ], out var logo),
            Logo = logo,
        };
        var table = new Box(L + b, L + b + hdrH - 1, innerW + 1, innerH);
        CadLayer TableOf(DrawingKind k, Box clip) => Table(clip,
            word(k == DrawingKind.Chamber ? "Chamber (min.)" : "Cartridge (max.)"), Rows(k, V, units), pxmm * size, pxmm, measure, word);
        if (kind is not (DrawingKind.CartridgeChamber or DrawingKind.CartridgeChamberStacked))
            return pic with { Table = TableOf(kind, table) };
        // (both two-drawing modes): the chamber table first, right-aligned; the cartridge table in a clip narrower by its width (+1), so
        // the two share one border line
        var chamberTable = TableOf(DrawingKind.Chamber, table);
        double kw = chamberTable.Rects[0].W;
        return pic with
        {
            ChamberTable = chamberTable,
            Table = TableOf(DrawingKind.Cartridge, table with { W = table.W - kw + 1 }),
        };
    }

    /// <summary>Frame, inner frame, the ruler (columns 0–9 by W/10, rows A–F by H/6, both bands) and the four
    /// center triangles pointing in.</summary>
    static CadLayer Frame(double L, double W, double H, double b, TextMeasure measure, out List<IReadOnlyList<Pt>> triangles)
    {
        var lines = new List<Segment>();
        var texts = new List<CadText>();
        Segment Ln(double x1, double y1, double x2, double y2) => new(new(L + x1, L + y1), new(L + x2, L + y2));
        double size = b * 0.6, colw = W / 10, rowh = H / 6, ih = H - 2 * b, iw = W - 2 * b;
        for (int i = 0; i < 10; i++)
        {
            var s = i.ToString(CultureInfo.InvariantCulture);
            double x = L + i * colw + colw / 2 - measure(s, size).Width / 2;
            texts.Add(new(s, x, L + b / 2, size, CadInk.Border));
            texts.Add(new(s, x, L + b / 2 + ih + b, size, CadInk.Border));
            if (i > 0)
            {
                lines.Add(Ln(i * colw, 0, i * colw, b));
                lines.Add(Ln(i * colw, H - b, i * colw, H));
            }
        }
        for (int j = 0; j < 6; j++)
        {
            var s = ((char)('A' + j)).ToString();
            double x = L + b / 2 - measure(s, size).Width / 2, y = L + j * rowh + rowh / 2;
            texts.Add(new(s, x, y, size, CadInk.Border));
            texts.Add(new(s, x + iw + b, y, size, CadInk.Border));
            if (j > 0)
            {
                lines.Add(Ln(0, j * rowh, b, j * rowh));
                lines.Add(Ln(W - b, j * rowh, W, j * rowh));
            }
        }
        double cx = L + W / 2 - b / 2, cy = L + H / 2 - b / 2;
        triangles =
        [
            [new(cx, L), new(cx + b, L), new(cx + b / 2, L + b)],
            [new(cx, L + H), new(cx + b, L + H), new(cx + b / 2, L + H - b)],
            [new(L, cy), new(L, cy + b), new(L + b, cy + b / 2)],
            [new(L + W, cy), new(L + W, cy + b), new(L + W - b, cy + b / 2)],
        ];
        return new CadLayer(null, [new(L, L, W, H), new(L + b, L + b, iw, ih)], lines, texts);
    }

    /// <summary>CAD_header: logo, brand, the name centered in the room the cells leave, and the cells added from the
    /// right (CAD_header_rentry). A cell's "%" keys are value-only rows, centered.</summary>
    static CadLayer Header(Box h, string name, TextMeasure measure,
        IReadOnlyList<(string Key, string Value)[]> cells, out Box logo)
    {
        static double I(double v) => Math.Truncate(v);
        double Hd = h.H, big = Hd / 1.6, small = 0.3 * Hd;
        var lines = new List<Segment>();
        var texts = new List<CadText>();
        double Sw(string s, double size) => measure(s, size).Width;
        void HLine(double x, double y, double w) => lines.Add(new(new(h.X + x, h.Y + y), new(h.X + x + w, h.Y + y)));
        void VLine(double x) => lines.Add(new(new(h.X + x, h.Y), new(h.X + x, h.Y + Hd)));

        double d = I(Hd * 0.9), l = I(Hd / 2 - d / 2);
        logo = new Box(h.X + l, h.Y + l, d, d);
        texts.Add(new(Brand, h.X + Hd, h.Y + Hd / 2, big, CadInk.Text));
        double x1 = I(Hd + Sw(Brand, big) + I(Sw(" ", big) / 2));
        VLine(x1);
        double rest = h.W - x1;

        foreach (var cell in cells)
        {
            int n = cell.Length;
            double size = Math.Max(Hd / n * 0.6, small);
            double labW = 0, valW = 0;
            foreach (var (k, v) in cell)
            {
                labW = I(Math.Max(k.StartsWith('%') ? 0 : Sw(k, size), labW));
                valW = I(Math.Max(Sw(v, size), valW));
            }
            double sp = I(Sw(" ", size)), sepW = labW < 1 ? 0 : I(Sw(" : ", size));
            double cellW = sp + labW + sepW + valW + sp, xL = x1 + rest - cellW, tx = xL + sp;
            double rowY = I(Hd / (2 * n));
            for (int i = 0; i < n; i++)
            {
                var (k, v) = cell[i];
                if (!k.StartsWith('%'))
                {
                    texts.Add(new(k, h.X + tx, h.Y + rowY, size, CadInk.Text));
                    texts.Add(new(" : ", h.X + tx + labW, h.Y + rowY, size, CadInk.Text));
                    texts.Add(new(v, h.X + tx + labW + sepW, h.Y + rowY, size, CadInk.Text));
                }
                else if (v != "")
                    texts.Add(new(v, h.X + I(tx + (cellW - 2 * sp) / 2 - Sw(v, size) / 2), h.Y + rowY, size, CadInk.Text));
                if (i < n - 1) HLine(xL, I(rowY + Hd / (2 * n)), cellW);
                rowY = I(rowY + Hd / n);
            }
            VLine(xL);
            rest -= cellW + 1;
        }

        double ns = big;
        while (Sw(name, ns) > rest && ns > small) ns -= 0.5;
        ns = Math.Max(small, ns);
        texts.Add(new(name, h.X + I(x1 + rest / 2 - Sw(name, ns) / 2), h.Y + Hd / 2, ns, CadInk.Text));
        return new CadLayer(h, [h], lines, texts);
    }

    /// <summary>RenderCaliber_table at CAD's options (border, categories, missing values shown): right-aligned at the
    /// top of <paramref name="clip"/>, title, then each category with its rows. No fill.</summary>
    static CadLayer Table(Box clip, string title, IReadOnlyList<CadRow> rows, double unit, double pxmm,
        TextMeasure measure, Func<string, string> word)
    {
        double ts = 2.8 * unit, tc = 3.2 * unit, tt = 3.5 * unit, tmargin = 2 * pxmm;
        double Sw(string s, double size) => measure(s, size).Width;
        double tws = Sw(" ", ts), twsym = Math.Max(Sw("∅", ts), Sw("∠", ts)), twsep = Sw(" = ", ts);
        double twn = rows.Select(r => Sw(r.Name, ts)).DefaultIfEmpty().Max();
        double twv = rows.Select(r => Sw(r.Value, ts)).DefaultIfEmpty().Max();
        double twu = rows.Select(r => Sw(r.Unit, ts)).DefaultIfEmpty().Max();
        var cats = rows.Select(r => r.Category).Distinct().ToList();
        double width = Math.Max(Sw(title, tt) + 2 * tmargin, 2 * tmargin + twsym + twn + twsep + twv + twu + tws);
        foreach (var c in cats) width = Math.Max(width, Sw(word(c), tc));
        double tht = measure(title, tt).Height, thc = measure("Ag", tc).Height + 2, th = measure("Ag", ts).Height;
        double height = tht + cats.Count * thc + rows.Count * th;

        double x = clip.X + clip.W - width, y = clip.Y;
        var lines = new List<Segment>();
        var texts = new List<CadText> { new(title, x + tmargin, y + tht / 2, tt, CadInk.Text) };
        void HLine(double at) => lines.Add(new(new(x, at), new(x + width, at)));
        y += tht;
        HLine(y);
        foreach (var c in cats)
        {
            HLine(y);
            texts.Add(new(word(c), x + tmargin, y + thc / 2, tc, CadInk.Text));
            y += thc;
            foreach (var r in rows.Where(r => r.Category == c))
            {
                double cy = y + th / 2, cx = x + tmargin;
                if (r.Symbol != "") texts.Add(new(r.Symbol, cx, cy, ts, r.Ink));
                cx += twsym + tws / 2;
                texts.Add(new(r.Name, cx, cy, ts, r.Ink));
                cx += twn;
                texts.Add(new(" = ", cx, cy, ts, r.Ink));
                cx += twsep;
                if (r.Value != "") texts.Add(new(r.Value, cx, cy, ts, r.Ink));
                cx += twv + tws / 2;
                if (r.Unit != "") texts.Add(new(r.Unit, cx, cy, ts, r.Ink));
                y += th;
            }
        }
        return new CadLayer(clip, [new Box(x, clip.Y, width, height)], lines, texts);
    }

    enum K { Length, Diameter, Angle, Area, Pressure, Energy, Count }

    static readonly (string Category, (string Column, string Name, K Kind)[] Rows)[] CartridgeRows =
    [
        ("Lengths", [("L0", "L0", K.Length), ("L1", "L1", K.Length), ("L2", "L2", K.Length), ("L3", "L3", K.Length),
            ("L4", "L4", K.Length), ("L5", "L5", K.Length), ("L6", "L6", K.Length)]),
        ("Case Head", [("R", "R", K.Length), ("R1", "R1", K.Diameter), ("R3", "R3", K.Diameter), ("E", "E", K.Length),
            ("E1", "E1", K.Diameter), ("Emin", "emin", K.Length), ("f", "f", K.Length), ("delta", "δ", K.Angle),
            ("beta", "β", K.Angle)]),
        ("Powder Chamber", [("P0", "P0", K.Diameter), ("P1", "P1", K.Diameter), ("P2", "P2", K.Diameter)]),
        ("Junction Cone", [("alpha", "α", K.Angle), ("S", "S", K.Length), ("r1min", "r1min", K.Length),
            ("r2", "r2", K.Length)]),
        ("Collar", [("H1", "H1", K.Diameter), ("H2", "H2", K.Diameter)]),
        ("Projectile", [("G1", "G1", K.Diameter), ("G2", "G2", K.Diameter)]),
        ("Pressures, Energy", [("Pmax", "Pmax", K.Pressure), ("PK", "PK", K.Pressure), ("PE", "PE", K.Pressure),
            ("EE", "EE", K.Energy), ("M", "M", K.Length)]),
    ];

    /// <summary>The chamber rows. GRT's ∅G2 row has no chamber column, so it is always empty.</summary>
    static readonly (string Category, (string Column, string Name, K Kind)[] Rows)[] ChamberRows =
    [
        ("Lengths", [("c_L0", "L0", K.Length), ("c_L1", "L1", K.Length), ("c_L2", "L2", K.Length), ("c_L3", "L3", K.Length)]),
        ("Breech", [("c_R", "R", K.Length), ("c_R1", "R1", K.Diameter), ("c_R3", "R3", K.Diameter), ("c_E", "E", K.Length),
            ("c_r_", "r", K.Length), ("c_delta", "δ", K.Angle)]),
        ("Powder Chamber", [("c_P0", "P0", K.Diameter), ("c_P1", "P1", K.Diameter), ("c_P2", "P2", K.Diameter)]),
        ("Junction Cone", [("c_alpha", "α", K.Angle), ("c_S", "S", K.Length), ("c_r1max", "r1max", K.Length),
            ("c_r2_", "r2", K.Length)]),
        ("Collar", [("c_H1", "H1", K.Diameter), ("c_H2", "H2", K.Diameter)]),
        ("Begin of Rifling", [("c_G", "G", K.Length), ("c_G1", "G1", K.Diameter), ("", "G2", K.Diameter),
            ("c_alpha1", "α1", K.Angle), ("c_i_", "i", K.Angle), ("c_h_", "h", K.Length), ("c_s_", "s", K.Length),
            ("c_w_", "w", K.Length)]),
        ("Barrel", [("c_F", "F", K.Diameter), ("c_Z", "Z", K.Diameter), ("c_Q", "Q", K.Area)]),
        ("Rifling", [("c_b_", "b", K.Length), ("c_N", "N", K.Count), ("c_u_", "u", K.Length)]),
        ("Headspace", [("c_Fe", "Fe", K.Length), ("c_Fe_auto", "Fe_auto", K.Length), ("c_Fe_proof", "Fe_proof", K.Length)]),
    ];

    /// <summary>The values table rows in GRT's order. A value of 0 or less is missing and shows as "name =". Lengths
    /// in mm with 2 decimals or inches with 4 (as GRT's sheet), angles with 2 and "°", pressure and energy whole.</summary>
    public static List<CadRow> Rows(DrawingKind kind, Func<string, double> v, UnitSet? units = null)
    {
        units ??= UnitSet.Metric;
        bool inch = units[Quantity.Length] == UnitCatalog.Inch;
        var bar = units[Quantity.Pressure];
        var joule = units[Quantity.Energy];
        static string Num(double x, string f) => x.ToString(f, CultureInfo.InvariantCulture);
        (string, string) Show(double x, K k) => k switch
        {
            K.Angle => (Num(x, "0.00"), "°"),
            K.Area => inch ? (Num(x / (25.4 * 25.4), "0.0000"), "in²") : (Num(x, "0.00"), "mm²"),
            K.Pressure => (Num(bar.FromBase(x), "0"), bar.Symbol),
            K.Energy => (Num(joule.FromBase(x), "0"), joule.Symbol),
            K.Count => (Num(x, "0"), ""),
            _ => inch ? (Num(x / 25.4, "0.0000"), "in") : (Num(x, "0.00"), "mm"),
        };
        var list = new List<CadRow>();
        foreach (var (cat, rows) in kind == DrawingKind.Chamber ? ChamberRows : CartridgeRows)
            foreach (var (col, name, k) in rows)
            {
                double x = col == "" ? 0 : v(col);
                var (value, unit) = x > 0 ? Show(x, k) : ("", "");
                string sym = k switch { K.Diameter => "∅", K.Angle => "∠", K.Area => "▨", _ => "" };
                var ink = k switch { K.Pressure => CadInk.Pressure, K.Energy => CadInk.Energy, _ => CadInk.Text };
                list.Add(new(cat, sym, name, value, unit, ink));
            }
        return list;
    }

    /// <summary>The scale fit and placement: the scale grows 1 px/mm at a time while the box measured at
    /// the scale before stays under 90 % of the area height and 75 % of the inner width, then steps back one. One drawing: its box is centered
    /// on the inner width and on the area's half height plus a band (GRT's quirk). Cartridge + chamber: both
    /// measured at one scale (the taller height, the summed widths), the cartridge box flush left, the chamber box
    /// right after it, each centered on the half height (no band). Stacked: the scale starts at v228/(m·1.5)
    /// and grows while the taller box is under 0.9·v238 and the wider under 0.75·innerW; both on one axis x, the
    /// cartridge centered in the upper half, the chamber in the lower half.</summary>
    static CadSheetPicture Fit(CadSheetPicture pic, DrawingKind kind, Func<string, double> V, double innerW,
        double innerH, double hdrH, double b, double pxmm, double padding, bool dimensioning)
    {
        static double I(double v) => Math.Truncate(v);
        double a12 = pic.A12, areaH = pic.Area.H;
        double v228 = I(innerW / 2 - 1), v238 = I((innerH - hdrH) / 2);
        bool both = kind == DrawingKind.CartridgeChamber, stacked = kind == DrawingKind.CartridgeChamberStacked;

        // a drawing at real scale s (px/mm) with its axis at x, top at y; points in drawing units (real / a12)
        // The box is GRT's returned rect (lanes, no label text), which the fit and the placement use. The
        // drawing starts pad (4 px) below y, plus room above for S or the lanes.
        // Dimensioning off: no room above, no lanes,
        // no dimension lines.
        double pad = 4 / a12, maxLength = Math.Max(V("L6"), V("L3"));
        (CartridgePicture Pic, Box Box)? Draw(bool chamber, double s, double x, double y)
        {
            double sv = s / a12, xv = x / a12, yv = y / a12;
            if (chamber)
            {
                double above = !dimensioning ? 0 : (maxLength < V("c_S") ? sv * (V("c_S") - maxLength) : PxMm * 3.5)
                    + (V("c_i_") > 0 ? PxMm * 3.5 : 0);
                var g = ChamberDrawing.Build(V, sv, xv, yv + above + pad, PxMm);
                if (g is null) return null;
                var lines = Plain(ChamberDrawing.Lines(g, PxMm));
                return (CartridgePicture.Empty with
                {
                    Scale = sv, Unit = PxMm, CentreX = g.CentreX, Geometry = g, CentreLine = g.CentreLine,
                    Dimensions = dimensioning ? lines : [],
                }, ChamberDrawing.Area(g, PxMm, yv, pad, dimensioning));
            }
            if (!(maxLength > 0)) return null;
            double tip = yv + pad + (dimensioning && maxLength < V("S") ? sv * (V("S") - maxLength) : 0);
            var (p, dims) = CartridgeDrawing.Place(CartridgePicture.Empty, V, sv, xv, tip, PxMm);
            p = p with { Dimensions = dimensioning ? Plain(p.Dimensions) : [] };
            return (p, CartridgeDrawing.Area(V, p, dims, yv, pad, dimensioning));
        }
        // GRT's sheet labels are the plain names ("H2", "α", not "ØH2", "α°"), all in the dimension color
        static List<DimensionLine> Plain(IEnumerable<DimensionLine> ds) =>
            ds.Select(d => d with { Label = d.Name.Trim(), Highlight = false }).ToList();
        Box Real(Box r) => new(r.X * a12, r.Y * a12, r.W * a12, r.H * a12);
        Box? Measure(bool chamber, double s) => Draw(chamber, s, v228, 0) is { } d ? Real(d.Box) : null;
        // the fit box: one drawing's, the two side by side (summed widths, the taller height), or stacked (the wider
        // width, the taller height: compares max(rC.w, rK.w), not the sum)
        Box? Fits(double s)
        {
            if (!both && !stacked) return Measure(kind == DrawingKind.Chamber, s);
            var (c, k) = (Measure(false, s), Measure(true, s));
            if (c is null || k is null) return c ?? k;
            double w = stacked ? Math.Max(c.Value.W, k.Value.W) : c.Value.W + k.Value.W;
            return new Box(0, 0, w, Math.Max(c.Value.H, k.Value.H));
        }

        double m = Math.Max(maxLength, ChamberDrawing.MaxLengthChamber(V));
        double s = 1;
        if (m > 1)
        {
            // stacked: the start is the int half width v228, not the area height
            double start = (stacked ? v228 : areaH) / (m * 1.5);
            double limitH = stacked ? 0.9 * v238 : 0.9 * areaH;   // stacked: half the area
            s = start;
            // GRT tests the box before measuring the next scale (…), so it stops on the first
            // scale that does not fit and steps back one: the drawing ends a little over 0.9 of the area
            var r = new Box(0, 0, 0, 0);
            for (int i = 0; i < 5000 && r.H < limitH && r.W < 0.75 * innerW; i++)
            {
                if (Fits(s) is not { } f) break;
                r = f;
                s += 1;
            }
            s -= 1;
            if (!(s > 0)) s = start;
        }
        double ratio = Math.Round(s / pxmm, 2);
        pic = pic with { Ratio = ratio, ScaleText = ScaleText(ratio), DrawingOrigin = new Pt(pic.Area.X, pic.Area.Y) };
        Box Sheet(Box r) => new(pic.Area.X + r.X, pic.Area.Y + r.Y, r.W, r.H);
        if (both)
        {
            // Cartridge axis v228 − rC.x (box at x 0), chamber axis P.x + P.w + v228 + padding − rK.x (padding 0 on
            // screen, int(10 mm) in the image export)
            var p = new Box(0, 0, 0, 0);
            if (Measure(false, s) is { } rc)
            {
                var placed = Draw(false, s, I(v228 - rc.X), I(Math.Max(0, v238 - rc.H / 2)))!.Value;
                p = Real(placed.Box);
                pic = pic with { Drawing = placed.Pic, DrawingBounds = Sheet(p) };
            }
            if (Measure(true, s) is { } rk)
            {
                var placed = Draw(true, s, I(p.X + p.W + v228 + padding - rk.X), I(Math.Max(0, v238 - rk.H / 2)))!.Value;
                pic = pic with { Chamber = placed.Pic, ChamberBounds = Sheet(Real(placed.Box)) };
            }
            return pic;
        }
        if (stacked)
        {
            // One axis for both, x = v228/2 − (max(rC.w, rK.w)/2 − (v228 − min(rC.x, rK.x)))/2 with a real outer
            // /2, painted at int(x). It does not center the box on innerW/2; GRT's code.
            var (rc, rk) = (Measure(false, s), Measure(true, s));
            var rs = new[] { rc, rk }.OfType<Box>().ToList();
            if (rs.Count == 0) return pic;
            double x = I(v228 / 2 - (rs.Max(r => r.W) / 2 - (v228 - rs.Min(r => r.X))) / 2);
            if (rc is { } c)
            {
                var placed = Draw(false, s, x, I(Math.Max(0, v238 / 2 - c.H / 2)))!.Value;   // upper half, no band
                pic = pic with { Drawing = placed.Pic, DrawingBounds = Sheet(Real(placed.Box)) };
            }
            if (rk is { } k)
            {
                var placed = Draw(true, s, x, I(Math.Max(0, v238 + v238 / 2 - k.H / 2)))!.Value;   // lower half
                var kb = Sheet(Real(placed.Box));
                pic = pic with { Chamber = placed.Pic, ChamberBounds = kb, ChamberHit = kb with { Y = kb.Y + v238 + 1 } };
            }
            return pic;
        }
        bool chamberOnly = kind == DrawingKind.Chamber;
        if (Measure(chamberOnly, s) is not { } rb)
            return pic with { NoChamber = chamberOnly };
        double axis = I(v228 - rb.W / 2 + (v228 - rb.X)), top = I(Math.Max(b, b + v238 - rb.H / 2));
        var one = Draw(chamberOnly, s, axis, top)!.Value;
        return pic with { Drawing = one.Pic, DrawingBounds = Sheet(Real(one.Box)) };
    }
}
