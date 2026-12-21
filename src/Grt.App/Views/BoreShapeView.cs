// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>The bore cross section in the Aeff assistant (GRT's "rifling" picture, our own drawing) in the tail
/// assistant's colors: steel around, the bore dark with an orange edge. Angles are true; grooves and lands are cut
/// a fixed share of the radius deep, since the real depth (about 1 %) would not show.</summary>
public sealed class BoreShapeView : Control
{
    public static readonly StyledProperty<BorePicture?> PictureProperty =
        AvaloniaProperty.Register<BoreShapeView, BorePicture?>(nameof(Picture));

    static BoreShapeView() => AffectsRender<BoreShapeView>(PictureProperty);

    public BorePicture? Picture { get => GetValue(PictureProperty); set => SetValue(PictureProperty, value); }

    /// <summary>The drawn depth of grooves and lands, as a share of the bore radius.</summary>
    public const double Depth = 0.15;

    // Immutable: the type initializer may first run off the UI thread (the static Radius tests)
    static readonly IBrush Steel = new ImmutableSolidColorBrush(Color.Parse("#7D7D7D"));
    static readonly IBrush Hole = new ImmutableSolidColorBrush(Color.Parse("#3A3A3A"));
    static readonly IPen Edge = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#F0962E")), 2);

    /// <summary>The bore's radius at <paramref name="theta"/> (radians) for a bore of radius 1. Groove 0 is centered
    /// at 0, the lands lie between the grooves; N under 1 (under 3 for many-sided) is the plain Z circle.</summary>
    public static double Radius(BorePicture p, double theta)
    {
        if (p.N < 1) return 1;
        double pitch = 2 * Math.PI / p.N;
        double t = theta - pitch * Math.Floor(theta / pitch);   // 0..pitch; groove centres at 0 and pitch
        double fromGroove = Math.Min(t, pitch - t);
        switch (p.Shape)
        {
            case BoreShape.Standard:
                // half the groove angle: b/(πF)·360° is 2b/F radians
                return fromGroove <= p.B / p.F ? 1 : 1 - Depth;
            case BoreShape.PolygonalRound:
                double landHalf = (Math.PI * p.F - p.N * p.B) / p.N / p.F;   // (land width / 2) / (F / 2)
                double d = Math.Abs(fromGroove - pitch / 2) / landHalf;     // 0 at the land's middle, 1 at its edge
                return d >= 1 ? 1 : 1 - Depth * Math.Sqrt(1 - d * d);
            default:
                return p.N < 3 ? 1 : Math.Cos(Math.PI / p.N) / Math.Cos(t - Math.PI / p.N);
        }
    }

    public override void Render(DrawingContext context)
    {
        if (Picture is not { } p) return;
        double outer = Math.Min(Bounds.Width, Bounds.Height) / 2, r = outer * 0.8;
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
        context.DrawEllipse(Steel, null, c, outer, outer);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            const int steps = 720;
            for (int i = 0; i < steps; i++)
            {
                double th = 2 * Math.PI * i / steps, rr = r * Radius(p, th);
                var pt = new Point(c.X + rr * Math.Sin(th), c.Y - rr * Math.Cos(th));   // groove 0 at the top
                if (i == 0) ctx.BeginFigure(pt, true); else ctx.LineTo(pt);
            }
            ctx.EndFigure(true);
        }
        context.DrawGeometry(Hole, Edge, g);
    }
}
