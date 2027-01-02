// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core.Report;

/// <summary>A printed page's margins in points (1/72 in): the space between the paper's edges and the printed column.
/// The header and date sit half way into the top margin, the footer and page label half way into the bottom one.
/// Ours (Gordon's prints with fixed margins): each side 5..60 mm, 56 pt (~2 cm) by default. A side missing from a saved
/// session keeps the default.</summary>
public sealed record PageMargins(double Left = PageMargins.DefaultPoints, double Top = PageMargins.DefaultPoints,
    double Right = PageMargins.DefaultPoints, double Bottom = PageMargins.DefaultPoints)
{
    /// <summary>~2 cm: the margin every page had before margins could be set.</summary>
    public const double DefaultPoints = 56;
    public const double PointsPerMm = 72 / 25.4, PointsPerInch = 72;
    public const double MinMm = 5, MaxMm = 60;
    public static double MinPoints => MinMm * PointsPerMm;
    public static double MaxPoints => MaxMm * PointsPerMm;

    public static PageMargins Default { get; } = new();

    /// <summary>One side within 5..60 mm; not a number → the default.</summary>
    public static double ClampSide(double points) =>
        double.IsFinite(points) ? Math.Clamp(points, MinPoints, MaxPoints) : DefaultPoints;

    /// <summary>Every side within 5..60 mm.</summary>
    public PageMargins Clamped() => new(ClampSide(Left), ClampSide(Top), ClampSide(Right), ClampSide(Bottom));

    /// <summary>Saved margins: missing → the default; each side clamped.</summary>
    public static PageMargins FromSaved(PageMargins? saved) => saved?.Clamped() ?? Default;

    /// <summary>A side in the shown unit: mm (one decimal) or inches (two decimals).</summary>
    public static string Format(double points, bool metric, CultureInfo? culture = null) =>
        metric
            ? (points / PointsPerMm).ToString("0.#", culture ?? CultureInfo.CurrentCulture)
            : (points / PointsPerInch).ToString("0.##", culture ?? CultureInfo.CurrentCulture);

    /// <summary>A side typed in the shown unit ("20", "19,5", "0.75 in"): points, clamped to 5..60 mm; null when there
    /// is no number in it. Takes the current culture's decimal mark and the invariant one.</summary>
    public static double? Parse(string? text, bool metric, CultureInfo? culture = null)
    {
        var t = new string((text ?? "").Where(ch => ch is >= '0' and <= '9' or '.' or ',' or '-').ToArray());   // no unit, no spaces
        if (t.Length == 0) return null;
        // no thousands marks: "19.5" in a comma culture and "19,5" in a point culture fail there and are read as 19.5
        if (!double.TryParse(t, NumberStyles.Float, culture ?? CultureInfo.CurrentCulture, out double v)
            && !double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return null;
        if (!double.IsFinite(v)) return null;
        return ClampSide(v * (metric ? PointsPerMm : PointsPerInch));
    }
}
