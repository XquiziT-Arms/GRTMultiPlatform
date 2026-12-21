// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using SkiaSharp;

namespace Grt.App.Services;

/// <summary>Numbers for the steel rule across the top of GRT's standard powder photos (the 900x800 "S" shots). That rule
/// is an inch rule: a tick every 0.01 in, a long tick every 0.05 in, about 740 px to the inch, but its numbers are cut off.
/// This finds it and writes 0, 0.1, 0.2 … in under the long ticks, counted from the first one. Photos without that rule
/// are left alone.</summary>
public static class RulerScale
{
    const double InchesPerTick = 0.01;
    const int TicksPerLong = 5;

    /// <summary>Where the rule is: its bottom edge (y), the pixels per 0.01 in tick, the x of the first long tick
    /// (counted as 0) and the spacing of the long ticks.</summary>
    public readonly record struct Rule(int Bottom, double Tick, double First, double Long);

    public static Rule? Find(SKBitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        if (w < 300 || h < 200 || bmp.ColorType != SKColorType.Rgba8888) return null;
        // brightness of the top rows, where the rule is
        var rows = Math.Min(200, h);
        var lum = new double[rows * w];
        var px = bmp.GetPixelSpan();
        for (var i = 0; i < lum.Length; i++) lum[i] = 0.299 * px[i * 4] + 0.587 * px[i * 4 + 1] + 0.114 * px[i * 4 + 2];
        double Lum(int x, int y) => lum[y * w + x];

        // the bright rule along the top, ending in a dark shadow line
        var mean = new double[rows];
        for (var y = 0; y < rows; y++)
        {
            double s = 0; var n = 0;
            for (var x = 0; x < w; x += 2) { s += Lum(x, y); n++; }
            mean[y] = s / n;
        }
        if (mean.Take(8).Average() < 150) return null;
        var bottom = Array.FindIndex(mean, 30, v => v < 70);
        if (bottom < 0) return null;

        // every tick just above the bottom edge; the long ones alone at the top
        var fine = Dips(Profile(bottom - 12, bottom - 4));
        var longs = Dips(Profile(2, 12));
        if (fine.Count < 40 || longs.Count < 8) return null;
        var (tick, tickFit) = Spacing(fine, 0.2);
        var (lng, longFit) = Spacing(longs, 0.1);
        if (tick is < 5 or > 14 || tickFit < 0.85 || longFit < 0.8 || Math.Abs(lng / tick - TicksPerLong) > 0.4) return null;

        // a straight-line fit through the long ticks: x = first + k * spacing
        double x0 = longs[0], sk = 0, sx = 0, skk = 0, skx = 0; var m = 0;
        foreach (var x in longs)
        {
            var k = Math.Round((x - x0) / lng);
            sk += k; sx += x; skk += k * k; skx += k * x; m++;
        }
        var slope = (m * skx - sk * sx) / (m * skk - sk * sk);
        var first = (sx - slope * sk) / m;
        return new Rule(bottom, slope / TicksPerLong, first, slope);

        double[] Profile(int y0, int y1)
        {
            var p = new double[w];
            for (var x = 0; x < w; x++)
            {
                double s = 0;
                for (var y = y0; y < y1; y++) s += Lum(x, y);
                p[x] = s / (y1 - y0);
            }
            return p;
        }
    }

    // centers of the dark runs in a profile, split at halfway between its lightest and darkest
    static List<double> Dips(double[] p)
    {
        var thr = (p.Max() + p.Min()) / 2;
        var out_ = new List<double>();
        for (var x = 0; x < p.Length; x++)
        {
            if (p[x] >= thr) continue;
            var s = x;
            while (x < p.Length && p[x] < thr) x++;
            out_.Add((s + x - 1) / 2.0);
        }
        return out_;
    }

    // the median gap, and the share of gaps within tol of it
    static (double Median, double Fit) Spacing(List<double> xs, double tol)
    {
        var d = xs.Zip(xs.Skip(1), (a, b) => b - a).Order().ToArray();
        var med = d.Length % 2 == 1 ? d[d.Length / 2] : (d[d.Length / 2 - 1] + d[d.Length / 2]) / 2;
        return (med, d.Count(v => Math.Abs(v - med) <= tol * med) / (double)d.Length);
    }

    /// <summary>Writes the inch numbers under the rule, every 0.1 in; false when there is no rule to number.</summary>
    public static bool Draw(SKBitmap bmp)
    {
        if (Find(bmp) is not { } r) return false;
        var size = (float)(r.Tick * 1.9);
        using var font = new SKFont(SKTypeface.Default, size) { Embolden = true };
        using var fill = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var halo = new SKPaint { Color = SKColors.Black.WithAlpha(200), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = size / 4, StrokeJoin = SKStrokeJoin.Round };
        using var mark = new SKPaint { Color = SKColors.White, IsAntialias = true, StrokeWidth = Math.Max(1, size / 8) };
        using var c = new SKCanvas(bmp);
        var y = r.Bottom + size * 0.35f;
        var baseline = y + size * 1.15f;
        var labels = new List<(float X, string Text)>();
        for (var k = 0; ; k += 2)
        {
            var x = (float)(r.First + k * r.Long);
            if (x > bmp.Width - size) break;
            labels.Add((x, (k * TicksPerLong * InchesPerTick).ToString("0.0#", CultureInfo.InvariantCulture)));
        }
        if (labels.Count == 0) return false;
        labels[0] = (labels[0].X, "0");
        for (var i = 0; i < labels.Count; i++)
        {
            var (x, text) = labels[i];
            if (i == labels.Count - 1) text += " in";
            var width = font.MeasureText(text);
            // centered under its tick, kept inside the photo
            var left = Math.Clamp(x - width / 2, 2, bmp.Width - 2 - width);
            c.DrawLine(x, r.Bottom + 1, x, y, halo);
            c.DrawLine(x, r.Bottom + 1, x, y, mark);
            c.DrawText(text, left, baseline, SKTextAlign.Left, font, halo);
            c.DrawText(text, left, baseline, SKTextAlign.Left, font, fill);
        }
        return true;
    }
}
