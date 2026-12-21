// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core;

/// <summary>One page size of GRT's ExportDrawingWin list, in mm (portrait: width ≤ height). Name "-" is a
/// separator; "Custom" has no size.</summary>
public sealed record PageFormat(string Name, double WidthMm = 0, double HeightMm = 0)
{
    public bool IsSeparator => Name == "-";
    public bool HasSize => WidthMm > 0 && HeightMm > 0;
}

/// <summary>GRT's ExportDrawingWin prefs (ExportDrawingWinFormat…), sizes in mm; kept in the session.</summary>
public sealed record ExportDrawingConfig(string Format = DrawingExport.Custom, double WidthMm = 0, double HeightMm = 0,
    double PenMm = DrawingExport.PenMinMm, bool Landscape = false, bool Colors = false, bool Effect3D = false,
    bool Shadow = false, bool Dimensioning = true, bool DimensionsTable = true, bool ShowAfter = true);

/// <summary>GRT's drawing image export (ExportDrawingWin): the page list, sizes in mm at
/// 300 dpi, the minimum size and pen, and the picture's pixels.</summary>
public static class DrawingExport
{
    public const string Custom = "Custom";

    /// <summary>GRT's mdpi.</summary>
    public const double Dpi = 300;

    /// <summary>GRT's mpensizemin: one pixel at 300 dpi, in mm.</summary>
    public const double PenMinMm = 25.4 / Dpi;

    /// <summary>RenderCaliber_CAD's largest picture side.</summary>
    public const int MaxPx = 16384;

    /// <summary>The gap between cartridge and chamber in the side-by-side page (json padding_mm).</summary>
    public const double PaddingMm = 10;

    /// <summary>GRT's mformats (constructor).</summary>
    public static IReadOnlyList<PageFormat> Formats { get; } =
    [
        new(Custom), new("-"),
        new("DIN A0", 840, 1188), new("DIN A1", 594, 840), new("DIN A2", 420, 594), new("DIN A3", 297, 420),
        new("DIN A4", 210, 297), new("DIN A5", 148, 210), new("DIN A6", 105, 148), new("-"),
        new("DIN B4", 250, 354), new("DIN B5", 182, 257), new("-"),
        new("Legal", 215.9, 355.6), new("Letter", 215.9, 279.4), new("Ledger", 279.4, 431.8),
        new("Executive", 190.5, 266.7), new("Statement", 139.7, 215.9),
    ];

    /// <summary>The format named <paramref name="name"/>, else Custom.</summary>
    public static PageFormat Find(string? name) =>
        Formats.FirstOrDefault(f => !f.IsSeparator && f.Name == name?.Trim()) ?? Formats[0];

    /// <summary>GRT's msizemin: 4 in (101.6 mm) when the length unit is inches, else 100 mm.</summary>
    public static double SizeMinMm(UnitDef unit) => unit.Symbol == UnitCatalog.Inch.Symbol ? 101.6 : 100;

    /// <summary>The page in the direction asked: landscape puts the long side across.</summary>
    public static (double W, double H) Oriented(PageFormat f, bool landscape) =>
        landscape ? (f.HeightMm, f.WidthMm) : (f.WidthMm, f.HeightMm);

    /// <summary>A size in mm shown in <paramref name="unit"/> with the unit, as GRT's: the unit's
    /// decimals without trailing zeros, then " " and the unit.</summary>
    public static string Show(double mm, UnitDef unit) =>
        unit.FromBase(mm / 1000).ToString("0." + new string('#', Math.Max(1, unit.Decimals)), CultureInfo.InvariantCulture)
        + " " + unit.Label;

    /// <summary>A typed size (in <paramref name="unit"/>, GRT's Val: the leading number) in mm.</summary>
    public static double ParseMm(string? text, UnitDef unit) => unit.ToBase(UnitConverter.Val(text)) * 1000;

    /// <summary>The list entry: "DIN A4 - 210 mm x 297 mm"; Custom and separators are their name.</summary>
    public static string Caption(PageFormat f, UnitDef unit, string? custom = null) =>
        f.HasSize ? $"{f.Name} - {Show(f.WidthMm, unit)} x {Show(f.HeightMm, unit)}" : f.IsSeparator ? f.Name : custom ?? f.Name;

    /// <summary>GRT's mSetFormat steps 2–3: a named format sets width and height in the direction asked (from the
    /// format list, the radios or the window opening, <paramref name="fromFormat"/>); a format without a size becomes
    /// Custom; width and height are raised to the minimum size and the pen to one pixel.</summary>
    public static ExportDrawingConfig Normalise(ExportDrawingConfig c, UnitDef unit, bool fromFormat)
    {
        var f = Find(c.Format);
        if (fromFormat && f.HasSize)
        {
            var (w, h) = Oriented(f, c.Landscape);
            c = c with { WidthMm = w, HeightMm = h };
        }
        double min = SizeMinMm(unit);
        static double Fin(double v) => double.IsFinite(v) ? v : 0;
        return c with
        {
            Format = f.Name,
            WidthMm = Math.Max(min, Fin(c.WidthMm)),
            HeightMm = Math.Max(min, Fin(c.HeightMm)),
            PenMm = Math.Max(PenMinMm, Fin(c.PenMm)),
        };
    }

    /// <summary>The picture's side in pixels: int(dpi/25.4 · mm).</summary>
    public static int Px(double mm, double dpi = Dpi) => (int)Math.Clamp(Math.Truncate(dpi / 25.4 * mm), int.MinValue, int.MaxValue);

    /// <summary>RenderCaliber_CAD makes no picture past these.</summary>
    public static bool PxOk(int px) => px is >= 1 and <= MaxPx;

    /// <summary>The line width in pixels: max(1, pen in inches · dpi).</summary>
    public static double PenPx(double penMm, double dpi = Dpi) => Math.Max(1, penMm / 25.4 * dpi);
}
