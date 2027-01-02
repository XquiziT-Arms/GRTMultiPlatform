// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.Core.Import.ShotMarker;
using SkiaSharp;

namespace Grt.App.Services;

/// <summary>Draws a ShotMarker string onto its scoring face (PNG) with the projection <see cref="TargetLayout"/>
/// gives, the one the shot group tab's points and scale are written with. Ported from the ShotMarker import
/// plugin's renderer: board, rings (largest first), polygons, the face's lettering, the shot discs (record shots
/// orange, sighters red), then the group box and ShotMarker's statistics. Lettering uses the default typeface.</summary>
public static class ShotMarkerRenderer
{
    public static RenderedTarget Render(SmString s, TargetFace face, RenderOptions? options = null)
    {
        RenderOptions o = options ?? new RenderOptions();
        var drawn = TargetLayout.Drawn(s, o);
        var proj = TargetLayout.Projection(s, face, o);

        var info = new SKImageInfo(Math.Max(1, proj.PixelWidth), Math.Max(1, proj.PixelHeight), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        SKCanvas canvas = surface.Canvas;
        canvas.Clear(SKColors.White);

        DrawBoard(canvas, proj, face);
        DrawRings(canvas, proj, face);
        DrawPolys(canvas, proj, face);
        if (o.DrawText) DrawTexts(canvas, proj, face);
        DrawShots(canvas, proj, drawn, s.BulletDiameterMm, o.DrawText && o.DrawShotNumbers);
        if (o.DrawFurniture) DrawFurniture(canvas, proj, s, o.DrawText);

        using SKImage image = surface.Snapshot();
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        return new RenderedTarget(data.ToArray(), info.Width, info.Height, proj);
    }

    /// <summary>ShotMarker's colour codes; the "l" suffix means a line only, not a filled disc.</summary>
    static SKColor Fill(string code) => code switch
    {
        "b" => new SKColor(0x20, 0x20, 0x20),
        "g" => new SKColor(0x80, 0x80, 0x80),
        _ => SKColors.White,
    };

    static bool LineOnly(string code) => code.EndsWith('l');

    static SKColor Stroke(string code) => code switch
    {
        "wl" => SKColors.White,
        "gl" => new SKColor(0x60, 0x60, 0x60),
        // a black ring's outline would vanish into its own fill
        "b" => SKColors.White,
        _ => new SKColor(0x20, 0x20, 0x20),
    };

    static void DrawBoard(SKCanvas c, TargetProjection p, TargetFace f)
    {
        var (x, y) = p.ToPixel(-f.BoardWidthMm / 2, f.BoardHeightMm / 2);
        var rect = new SKRect(x, y, x + p.Px(f.BoardWidthMm), y + p.Px(f.BoardHeightMm));
        using var fill = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill, IsAntialias = true };
        using var edge = new SKPaint
        {
            Color = new SKColor(0x40, 0x40, 0x40), Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1, p.Px(f.BoardLineMm)), IsAntialias = true,
        };
        c.DrawRect(rect, fill);
        c.DrawRect(rect, edge);
    }

    static void DrawRings(SKCanvas c, TargetProjection p, TargetFace f)
    {
        foreach (TargetRing r in f.Rings.OrderByDescending(r => r.DiamMm))
        {
            var (cx, cy) = p.ToPixel(r.XMm, r.YMm);
            float radius = p.Px(r.DiamMm / 2);
            if (!LineOnly(r.Color))
            {
                using var fill = new SKPaint { Color = Fill(r.Color), Style = SKPaintStyle.Fill, IsAntialias = true };
                c.DrawCircle(cx, cy, radius, fill);
            }
            if (r.LineMm > 0)
            {
                using var edge = new SKPaint
                {
                    Color = Stroke(r.Color), Style = SKPaintStyle.Stroke,
                    StrokeWidth = Math.Max(1, p.Px(r.LineMm)), IsAntialias = true,
                };
                c.DrawCircle(cx, cy, radius, edge);
            }
        }
    }

    static void DrawPolys(SKCanvas c, TargetProjection p, TargetFace f)
    {
        foreach (TargetPoly poly in f.Polys)
        {
            if (poly.Points.Count < 2) continue;
            using var path = new SKPath();
            var (x0, y0) = p.ToPixel(poly.Points[0].XMm, poly.Points[0].YMm);
            path.MoveTo(x0, y0);
            foreach (TargetPoint pt in poly.Points.Skip(1))
            {
                var (x, y) = p.ToPixel(pt.XMm, pt.YMm);
                path.LineTo(x, y);
            }
            path.Close();
            using var paint = new SKPaint
            {
                Color = LineOnly(poly.Color) ? Stroke(poly.Color) : Fill(poly.Color),
                Style = LineOnly(poly.Color) ? SKPaintStyle.Stroke : SKPaintStyle.Fill,
                StrokeWidth = Math.Max(1, p.Px(poly.LineMm)), IsAntialias = true,
            };
            c.DrawPath(path, paint);
        }
    }

    static SKFont Font(float size, bool bold = false) =>
        new(bold ? SKTypeface.FromFamilyName(null, SKFontStyle.Bold) ?? SKTypeface.Default : SKTypeface.Default, size)
        { Subpixel = true, Edging = SKFontEdging.Antialias };

    static void DrawTexts(SKCanvas c, TargetProjection p, TargetFace f)
    {
        foreach (TargetText t in f.Texts)
        {
            if (string.IsNullOrEmpty(t.Text)) continue;
            var (x, y) = p.ToPixel(t.XMm, t.YMm);
            float size = Math.Max(6, p.Px(t.SizeMm));
            using var font = Font(size);
            using var paint = new SKPaint { Color = Stroke(t.Color), IsAntialias = true };
            c.DrawText(t.Text, x, y + size / 3, SKTextAlign.Center, font, paint);
        }
    }

    static void DrawShots(SKCanvas c, TargetProjection p, IReadOnlyList<SmShot> shots, double? bulletDiameterMm, bool drawNumbers)
    {
        float radius = p.Px((bulletDiameterMm ?? ShotMarkerImport.DefaultBulletMm) / 2);
        float discRadius = Math.Max(radius, 8);
        foreach (SmShot sh in shots)
        {
            var (x, y) = p.ToPixel(sh.XMm, sh.YMm);
            using var fill = new SKPaint
            {
                Color = sh.IsExcludedByUser ? new SKColor(0x9A, 0x9A, 0x9A)
                      : sh.IsSighter ? new SKColor(0xD0, 0x30, 0x30)
                      : new SKColor(0xF0, 0x70, 0x20),
                Style = SKPaintStyle.Fill, IsAntialias = true,
            };
            using var edge = new SKPaint
            {
                Color = SKColors.White, Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(1, discRadius / 6), IsAntialias = true,
            };
            c.DrawCircle(x, y, discRadius, fill);
            c.DrawCircle(x, y, discRadius, edge);

            if (!drawNumbers) continue;
            float size = discRadius * 1.2f;
            using var font = Font(size, bold: true);
            using var label = new SKPaint { Color = SKColors.White, IsAntialias = true };
            c.DrawText(sh.Number.ToString(CultureInfo.InvariantCulture), x, y + size / 3, SKTextAlign.Center, font, label);
        }
    }

    static void DrawFurniture(SKCanvas c, TargetProjection p, SmString s, bool drawText)
    {
        if (TargetLayout.ScoringExtentMm(s) is not { } extent) return;
        var (x0, x1, y0, y1) = extent;
        var (left, top) = p.ToPixel(x0, y1);
        var (right, bottom) = p.ToPixel(x1, y0);

        using var dash = SKPathEffect.CreateDash([8f, 6f], 0);
        using var box = new SKPaint
        {
            Color = new SKColor(0x20, 0xA0, 0x20), Style = SKPaintStyle.Stroke,
            StrokeWidth = 2, IsAntialias = true, PathEffect = dash,
        };
        c.DrawRect(new SKRect(left, top, right, bottom), box);

        if (!drawText) return;
        string[] stats = TargetLayout.StatsBanner(s).Split('\n');
        using var font = Font(22);
        using var text = new SKPaint { Color = new SKColor(0x20, 0x20, 0x20), IsAntialias = true };
        using var plate = new SKPaint { Color = new SKColor(0xFF, 0xFF, 0xFF, 0xE0), Style = SKPaintStyle.Fill };
        float w = stats.Max(line => font.MeasureText(line));
        c.DrawRect(new SKRect(10, 10, 20 + w, 46 + 26 * (stats.Length - 1)), plate);
        for (int i = 0; i < stats.Length; i++) c.DrawText(stats[i], 15, 36 + 26 * i, SKTextAlign.Left, font, text);
    }
}
