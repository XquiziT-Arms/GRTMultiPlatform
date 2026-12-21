// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Grt.App.Views;

/// <summary>GRT's pressure icons (a screenshot of GRT; icn_warn_32x32 /
/// icn_hazard_32x32): near the maximum an orange warning triangle with a black "!", at or over it the red and white
/// hazard diamond with a skull. Drawn, as GRT's pictures are not shipped; fixed colors, like a picture.</summary>
public sealed class PressureMark : Control
{
    public static readonly StyledProperty<bool> HazardProperty =
        AvaloniaProperty.Register<PressureMark, bool>(nameof(Hazard));

    static PressureMark() => AffectsRender<PressureMark>(HazardProperty);

    /// <summary>True: the hazard diamond (at or over the maximum pressure); false: the warning triangle.</summary>
    public bool Hazard
    {
        get => GetValue(HazardProperty);
        set => SetValue(HazardProperty, value);
    }

    /// <summary>The triangle's orange (GRT's icn_warn).</summary>
    public static readonly Color WarnOrange = Color.Parse("#F7A21B");

    /// <summary>The diamond's red (GRT's icn_hazard).</summary>
    public static readonly Color HazardRed = Color.Parse("#E02020");

    static readonly IBrush Orange = new ImmutableSolidColorBrush(WarnOrange);
    static readonly IBrush Red = new ImmutableSolidColorBrush(HazardRed);
    static readonly IBrush White = new ImmutableSolidColorBrush(Colors.White);
    static readonly IBrush Black = new ImmutableSolidColorBrush(Color.Parse("#1A1A1A"));
    static readonly IPen Edge = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#7A4A00")), 1);

    public override void Render(DrawingContext ctx)
    {
        var s = Math.Min(Bounds.Width, Bounds.Height);
        if (s <= 0) return;
        var o = new Point((Bounds.Width - s) / 2, (Bounds.Height - s) / 2);
        Point P(double x, double y) => new(o.X + x * s, o.Y + y * s);
        if (Hazard) DrawHazard(ctx, P, s);
        else DrawWarn(ctx, P, s);
    }

    static StreamGeometry Poly(params Point[] pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(pts[0], true);
        foreach (var p in pts.Skip(1)) c.LineTo(p);
        c.EndFigure(true);
        return g;
    }

    static void DrawWarn(DrawingContext ctx, Func<double, double, Point> P, double s)
    {
        ctx.DrawGeometry(Orange, Edge, Poly(P(0.5, 0.06), P(0.97, 0.92), P(0.03, 0.92)));
        ctx.DrawGeometry(Black, null, Poly(P(0.45, 0.34), P(0.55, 0.34), P(0.53, 0.66), P(0.47, 0.66)));
        ctx.DrawEllipse(Black, null, P(0.5, 0.78), 0.055 * s, 0.055 * s);
    }

    static void DrawHazard(DrawingContext ctx, Func<double, double, Point> P, double s)
    {
        ctx.DrawGeometry(Red, null, Poly(P(0.5, 0), P(1, 0.5), P(0.5, 1), P(0, 0.5)));
        ctx.DrawGeometry(White, null, Poly(P(0.5, 0.13), P(0.87, 0.5), P(0.5, 0.87), P(0.13, 0.5)));
        // crossed bones under the skull
        var bone = new Pen(Black, 0.07 * s, lineCap: PenLineCap.Round);
        ctx.DrawLine(bone, P(0.33, 0.52), P(0.67, 0.74));
        ctx.DrawLine(bone, P(0.67, 0.52), P(0.33, 0.74));
        // skull: head, jaw, eyes
        ctx.DrawEllipse(Black, null, P(0.5, 0.42), 0.14 * s, 0.13 * s);
        ctx.DrawGeometry(Black, null, Poly(P(0.42, 0.48), P(0.58, 0.48), P(0.56, 0.6), P(0.44, 0.6)));
        ctx.DrawEllipse(White, null, P(0.45, 0.43), 0.035 * s, 0.04 * s);
        ctx.DrawEllipse(White, null, P(0.55, 0.43), 0.035 * s, 0.04 * s);
    }
}
