// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core;

/// <summary>An opaque color; ToString and Parse use "#rrggbb".</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Parse(string hex)
    {
        var s = hex.TrimStart('#');
        if (s.Length != 6 || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
            throw new FormatException($"not a #rrggbb colour: {hex}");
        return new((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public override string ToString() => $"#{R:x2}{G:x2}{B:x2}";
}

public enum MarkKind { Line, Oval, RoundRect, Polygon }

/// <summary>One GDI call of the 3D/Glow drawing, in whole pixels. Line: Points[0] to Points[1], both ends painted.
/// Oval and RoundRect (corners 10 × 10): filled in Bounds. Polygon: filled. Clip, when set, cuts the mark.</summary>
public sealed record EffectMark(MarkKind Kind, Rgb Colour, Box Bounds, IReadOnlyList<Pt> Points, Box? Clip = null);

/// <summary>GRT's View ▸ Cartridge Drawing ▸ 3D-effect and Glow/Shadow effect: with
/// 3D each part is painted as lines (the projectile as ovals) from the dark edge to the light axis; with Glow as well,
/// 22 fading rings of the background's half shade are painted round each part first. Glow alone draws nothing.</summary>
public static class CartridgeEffects
{
    /// <summary>: each channel × a/b, rounded half up and kept in 0..255.</summary>
    public static Rgb Shade(Rgb c, double a, double b)
    {
        double f = a / b;
        static byte Ch(double v) => (byte)Math.Clamp(Math.Floor(v + 0.5), 0, 255);
        return new(Ch(c.R * f), Ch(c.G * f), Ch(c.B * f));
    }

    /// <summary>: c1 · t + c2 · (1 − t) per channel, truncated.</summary>
    public static Rgb Blend(Rgb c1, Rgb c2, double t)
    {
        byte Ch(byte a, byte b) => (byte)Math.Clamp((int)(a * t + b * (1 - t)), 0, 255);
        return new(Ch(c1.R, c2.R), Ch(c1.G, c2.G), Ch(c1.B, c2.B));
    }

    /// <summary>A glow ring's color: the background blended with its half shade (field 0x140, set at).</summary>
    public static Rgb GlowColour(Rgb bg, double t) => Blend(bg, Shade(bg, 50, 100), t);

    /// <summary>The rings' t, outermost first: t = 0.9, then t −= s with s = 0.1 shrinking × 0.9, while t ≥ 0.</summary>
    public static IReadOnlyList<double> GlowSteps()
    {
        var steps = new List<double>();
        for (double s = 0.1, t = 0.9; t >= 0; t -= s, s *= 0.9) steps.Add(t);
        return steps;
    }

    /// <summary>The parts GRT paints with its tube routine (belt, groove bottom, rim); the others go through its cone
    /// routine even when both radii are equal.</summary>
    static readonly HashSet<string> Tubes = ["belt", "grooveBottom", "rim", "head"];

    static Rgb Step(Rgb fore, double t) => Shade(fore, (1 - t) * 70 + 30, 100);

    /// <summary>The 3D picture of p's parts top down (each part's glow rings first when <paramref name="glow"/>), for
    /// a canvas <paramref name="width"/> wide. A cap is drawn where the radius steps and at the two ends of the case
    /// (GRT passes its cap flags per part).</summary>
    public static IReadOnlyList<EffectMark> Paint(CartridgePicture p, Rgb caseColour, Rgb projectileColour, Rgb bg,
        bool glow, double width, Rgb? shotColour = null)
    {
        var marks = new List<EffectMark>();
        int x = (int)Math.Round(p.CentreX, MidpointRounding.AwayFromZero);
        var steps = glow ? GlowSteps() : [];
        var parts = p.Parts;
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            int y = I(part.Top), len = I(part.Bottom) - y;
            if (len <= 0) continue;
            int r1 = R(part.RTop, width), r2 = R(part.RBottom, width);
            if (part.Role == PartRole.Projectile)
            {
                Projectile(marks, x, y, len, r2, projectileColour, caseColour, steps, bg, width);
                continue;
            }
            var above = i > 0 && parts[i - 1].Role != PartRole.Projectile ? parts[i - 1] : null;
            var below = i + 1 < parts.Count ? parts[i + 1] : null;
            bool top = above is null || R(above.RBottom, width) != r1, bottom = below is null || R(below.RTop, width) != r2;
            // a shot shell's head tube: topCap = true, bottomCap = false
            if (part.Name == "head") (top, bottom) = (true, false);
            var fore = part.Role == PartRole.CaseShot ? shotColour ?? caseColour : caseColour;
            if (Tubes.Contains(part.Name)) Tube(marks, x, y, len, r1, top, bottom, fore, steps, bg);
            else Cone(marks, x, y, len, r1, r2, top, bottom, fore, steps, bg);
        }
        return marks;
    }

    /// <summary>Whole pixels; NaN reads as 0 and an absurd value is kept inside ±1e8 so the int cast cannot wrap.</summary>
    static int I(double v) => double.IsNaN(v) ? 0 : (int)Math.Round(Math.Clamp(v, -1e8, 1e8), MidpointRounding.AwayFromZero);

    /// <summary>A part's radius in pixels for the 3D routines, kept in 0 .. max(2048, 4 · canvas width): the line and oval
    /// loops step once per pixel of radius, so a hand-edited column far outside the fit (H2 = 1e6 mm) would build
    /// millions of marks, and a negative radius would never end. Every radius a real drawing has is well inside.</summary>
    static int R(double v, double width)
    {
        double max = double.IsFinite(width) ? Math.Clamp(4 * width, 2048, 1 << 16) : 2048;
        return Math.Clamp(I(v), 0, (int)max);
    }

    static EffectMark Line(Rgb c, int x1, int y1, int x2, int y2) =>
        new(MarkKind.Line, c, default, [new Pt(x1, y1), new Pt(x2, y2)]);

    /// <summary>, its glow.</summary>
    static void Tube(List<EffectMark> marks, int x, int y, int len, int r, bool top, bool bottom, Rgb fore,
        IReadOnlyList<double> steps, Rgb bg)
    {
        foreach (var t in steps)
        {
            double rr = r + 10 * t;
            marks.Add(new(MarkKind.RoundRect, GlowColour(bg, t),
                new Box((int)(x - rr), y, (int)(2 * rr + 1), (int)(len + 10 * t)), []));
        }
        int last = int.MinValue;
        for (double t = 1, step = 1.0 / r / 1.4; t >= 0; t -= step)
        {
            int dx = (int)(t * r);
            if (dx == last) continue;
            last = dx;
            var c = Step(fore, t);
            marks.Add(Line(c, x - dx, y, x - dx, y + len - 1));
            marks.Add(Line(c, x + dx, y, x + dx, y + len - 1));
        }
        var cap = Shade(fore, 50, 100);
        if (top) marks.Add(Line(cap, x - r, y, x + r, y));
        if (bottom) marks.Add(Line(cap, x - r, y + len - 1, x + r, y + len - 1));
    }

    /// <summary>, its glow (the trapezoid).</summary>
    static void Cone(List<EffectMark> marks, int x, int y, int len, int r1, int r2, bool top, bool bottom, Rgb fore,
        IReadOnlyList<double> steps, Rgb bg)
    {
        foreach (var t in steps)
        {
            double a = r1 + 10 * t, b = r2 + 10 * t;
            int left = (int)(x - a), w1 = (int)(2 * a + 1), w2 = (int)(2 * b + 1), h = len - 1;
            marks.Add(new(MarkKind.Polygon, GlowColour(bg, t), default,
            [
                new Pt(left, y), new Pt(left + w1 - 1, y),
                new Pt((int)(left + w1 / 2.0 + w2 / 2.0 - 1), y + h - 1), new Pt((int)(left + w1 / 2.0 - w2 / 2.0), y + h - 1),
            ]));
        }
        int last1 = int.MinValue, last2 = int.MinValue;
        for (double t = 1, step = 1.0 / Math.Max(r1, r2) / 1.5; t >= 0; t -= step)
        {
            int d1 = (int)(t * r1), d2 = (int)(t * r2);
            if (d1 == last1 && d2 == last2) continue;
            (last1, last2) = (d1, d2);
            var c = Step(fore, t);
            marks.Add(Line(c, x - d1, y, x - d2, y + len - 1));
            marks.Add(Line(c, x + d1, y, x + d2, y + len - 1));
        }
        var cap = Shade(fore, 50, 100);
        if (top) marks.Add(Line(cap, x - r1, y, x + r1, y));
        if (bottom) marks.Add(Line(cap, x - r2, y + len, x + r2, y + len));
    }

    /// <summary>, its glow: the top half of an r × len ellipse whose equator is the case mouth.</summary>
    static void Projectile(List<EffectMark> marks, int x, int y, int len, int r, Rgb fore, Rgb caseColour,
        IReadOnlyList<double> steps, Rgb bg, double width)
    {
        if (r <= 0) return;
        var clip = new Box(0, y - 10, width, len + 10);
        foreach (var t in steps)
        {
            double rx = r + 10 * t;
            marks.Add(new(MarkKind.Oval, GlowColour(bg, t),
                new Box((int)(x - rx), (int)(y - 10 * t), (int)(2 * rx), (int)(2 * (len + 10 * t))), [], clip));
        }
        for (double t = 1, step = 1.0 / r; t >= 0; t -= step)
        {
            int dx = (int)(t * r);
            if (dx > 0) marks.Add(new(MarkKind.Oval, Step(fore, t), new Box(x - dx, y, 2 * dx, 2 * len), [], clip));
        }
        marks.Add(Line(caseColour, x - r, y + len - 1, x + r - 1, y + len - 1));
    }
}
