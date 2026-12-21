// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core.Report;

/// <summary>Where the preview draws its pages (px, top-left of each page), the grid's columns and the scrollable extent.</summary>
public sealed record PreviewGrid(IReadOnlyList<(double X, double Y)> Pages, int Columns, double Width, double Height);

/// <summary>GRT's print preview (DokuPrintPreviewWin): text size 40..300 % listed in steps of 5
/// (default 85; any whole percent can be typed), zoom 10..100 % (default 10, 100 % = 150 dpi), pages left to
/// right wrapping into a centered grid 32 px apart.</summary>
public static class PrintPreviewLayout
{
    public const int MinTextSize = 40, MaxTextSize = 300, TextSizeStep = 5, DefaultTextSize = 85;
    public const int MinZoom = 10, MaxZoom = 100, DefaultZoom = 10;
    /// <summary>Between pages and rows, and round the grid.</summary>
    public const double Gap = 32;
    /// <summary>GRT's preview caps the printer at 150 dpi; one dot per pixel at 100 %.</summary>
    public const double DotsPerInch = 150;

    public static IReadOnlyList<int> TextSizes { get; } =
        Enumerable.Range(0, (MaxTextSize - MinTextSize) / TextSizeStep + 1).Select(i => MinTextSize + i * TextSizeStep).ToList();

    /// <summary>A saved size: kept as it is within 40..300 (whole percent: the box also takes typed sizes between
    /// GRT's steps of 5); missing or outside → 85, as GRT.</summary>
    public static int SnapTextSize(int? saved) =>
        saved is { } s && s >= MinTextSize && s <= MaxTextSize ? s : DefaultTextSize;

    /// <summary>A chosen size: within 40..300 (GRT's SetTextSize clamps too).</summary>
    public static int ClampTextSize(int size) => Math.Clamp(size, MinTextSize, MaxTextSize);

    /// <summary>A size typed into the box ("83", "83 %", "83,4"): the number rounded to whole percent and clamped to
    /// 40..300; null when there is no number in it.</summary>
    public static int? ParseTextSize(string? text)
    {
        var t = (text ?? "").Replace("%", "").Replace(',', '.').Trim();
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v)
            ? (int)Math.Round(Math.Clamp(v, MinTextSize, MaxTextSize), MidpointRounding.AwayFromZero)
            : null;
    }

    /// <summary>Missing → 10; otherwise within 10..100.</summary>
    public static int ClampZoom(int? saved) => saved is { } z ? Math.Clamp(z, MinZoom, MaxZoom) : DefaultZoom;

    /// <summary>Screen pixels per PDF point at <paramref name="zoom"/> %: 100 % is 150/72 (A4 ≈ 1240 × 1754 px).</summary>
    public static double PixelsPerPoint(int zoom) => zoom / 100.0 * DotsPerInch / 72;

    /// <summary>As many columns as fit the viewport (at least one, at most <paramref name="count"/>); the block is
    /// centered, and vertically too when it is shorter than the viewport. The extent is at least the viewport.</summary>
    public static PreviewGrid Arrange(int count, double pageWidth, double pageHeight, double viewWidth, double viewHeight)
    {
        if (count <= 0) return new([], 0, Math.Max(0, viewWidth), Math.Max(0, viewHeight));
        int cols = Math.Clamp((int)Math.Floor((viewWidth - Gap) / (pageWidth + Gap)), 1, count);
        int rows = (count + cols - 1) / cols;
        double blockW = cols * pageWidth + (cols - 1) * Gap, blockH = rows * pageHeight + (rows - 1) * Gap;
        double width = Math.Max(viewWidth, blockW + 2 * Gap), height = Math.Max(viewHeight, blockH + 2 * Gap);
        double x0 = (width - blockW) / 2, y0 = (height - blockH) / 2;
        var pages = new List<(double, double)>(count);
        for (int i = 0; i < count; i++)
            pages.Add((x0 + i % cols * (pageWidth + Gap), y0 + i / cols * (pageHeight + Gap)));
        return new(pages, cols, width, height);
    }

    /// <summary>The largest whole zoom at which one page (points) is as wide as the viewport less the gaps.</summary>
    public static int FitWidth(double pageWidth, double viewWidth) => Fit(viewWidth - 2 * Gap, pageWidth);

    /// <summary>The largest whole zoom at which a whole page fits the viewport less the gaps.</summary>
    public static int FitPage(double pageWidth, double pageHeight, double viewWidth, double viewHeight) =>
        Math.Min(FitWidth(pageWidth, viewWidth), Fit(viewHeight - 2 * Gap, pageHeight));

    static int Fit(double room, double points) =>
        points <= 0 ? DefaultZoom : ClampZoom((int)Math.Floor(Math.Max(0, room) / (points * PixelsPerPoint(100)) * 100));
}
