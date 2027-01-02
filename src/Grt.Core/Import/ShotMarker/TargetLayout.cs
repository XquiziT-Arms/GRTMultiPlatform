// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core.Import.ShotMarker;

/// <summary>What a ShotMarker string's picture shows and at what scale, without drawing it: the renderer (in the
/// app, with SkiaSharp) and the shot group tab builder both take the projection from here, so the points written
/// into the load and the discs on the picture are placed by the same numbers.</summary>
public static class TargetLayout
{
    /// <summary>The shots drawn: every plottable one for the preview, the imported ones (no sighters) for the tab.
    /// Filtered before a coordinate is read anywhere: one NaN would poison the extent, and so the whole scale.</summary>
    public static List<SmShot> Drawn(SmString s, RenderOptions o) =>
        s.Shots.Where(sh => o.DrawSighters ? sh.IsPlottable : sh.IsImported).ToList();

    /// <summary>The picture's projection: the board's own size in mm, grown (with <see cref="RenderOptions.MarginMm"/>
    /// of room) for a drawn shot that lies outside it, so no hit is clipped.</summary>
    public static TargetProjection Projection(SmString s, TargetFace face, RenderOptions o)
    {
        double widthMm = face.BoardWidthMm;
        double heightMm = face.BoardHeightMm;
        foreach (SmShot sh in Drawn(s, o))
        {
            widthMm = Math.Max(widthMm, 2 * (Math.Abs(sh.XMm) + o.MarginMm));
            heightMm = Math.Max(heightMm, 2 * (Math.Abs(sh.YMm) + o.MarginMm));
        }
        return new TargetProjection(-widthMm / 2, heightMm / 2, widthMm, heightMm, o.PixelsPerMm);
    }

    /// <summary>The bounding box of the scoring shots (not flyers, plottable), or null when there are none.</summary>
    public static (double X0, double X1, double Y0, double Y1)? ScoringExtentMm(SmString s)
    {
        var scoring = s.Shots.Where(sh => !sh.IsFlyer && sh.IsPlottable).ToList();
        if (scoring.Count == 0) return null;
        return (scoring.Min(sh => sh.XMm), scoring.Max(sh => sh.XMm),
                scoring.Min(sh => sh.YMm), scoring.Max(sh => sh.YMm));
    }

    /// <summary>The statistics banner painted on the picture above the group box, or "" when there is no box.</summary>
    public static string StatsBanner(SmString s) =>
        ScoringExtentMm(s) is { } e ? Stats(s, e.X1 - e.X0, e.Y1 - e.Y0) : string.Empty;

    static string Stats(SmString s, double widthMm, double heightMm)
    {
        var ic = CultureInfo.InvariantCulture;
        string size = s.Stats?.GroupSizeMm is { } g
            ? g.ToString("0.0", ic)
            : Math.Sqrt(widthMm * widthMm + heightMm * heightMm).ToString("0.0", ic);
        var parts = new List<string> { $"size {size} mm", $"w {widthMm.ToString("0.0", ic)}", $"h {heightMm.ToString("0.0", ic)}" };
        if (s.Stats?.MeanRadiusMm is { } mr) parts.Add($"mr {mr.ToString("0.0", ic)}");
        if (s.Stats?.VelocityAvgMps is { } v) parts.Add($"v {v.ToString("0", ic)} m/s");
        if (s.Stats?.VelocitySdMps is { } sd) parts.Add($"sd {sd.ToString("0.0", ic)}");
        if (s.Stats?.VelocityEsMps is { } es) parts.Add($"es {es.ToString("0.0", ic)}");
        return string.Join("  ", parts);
    }
}
