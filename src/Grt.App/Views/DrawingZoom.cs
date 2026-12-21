// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Input;

namespace Grt.App.Views;

/// <summary>GRT's large-view zoom and pan (CaliberDrawingZoomWin): zoom ×1.5 per wheel step up to 7680 px,
/// the point under the cursor stays put, scroll clamped to [−0.8·w, zoom·w − 0.2·w]. Scroll is in zoomed pixels.</summary>
public sealed class DrawingZoom
{
    public const double Step = 1.5, MaxPixels = 7680;

    public double Zoom { get; private set; } = 1;
    public Point Scroll { get; private set; }

    public static double MaxZoom(Size size) => Math.Max(1, MaxPixels / Math.Max(size.Width, size.Height));

    public void Reset()
    {
        Zoom = 1;
        Scroll = default;
    }

    /// <summary>A wheel step: up (deltaY > 0) zooms in. A mouse notch (|deltaY| ≥ 1) is GRT's
    /// ×1.5; a trackpad's fractional deltas zoom by 1.5^deltaY, so a swipe of many small events adds up to the
    /// same as the notches it amounts to.</summary>
    public void Wheel(double deltaY, Point at, Size size)
    {
        if (size.Width < 1 || size.Height < 1 || deltaY == 0 || double.IsNaN(deltaY)) return;
        double zoom = Math.Clamp(Zoom * Math.Pow(Step, Math.Clamp(deltaY, -1, 1)), 1, MaxZoom(size));
        double Keep(double scroll, double x, double len)
        {
            double px = Math.Clamp(scroll + x, 0, Zoom * len);
            return scroll + px / (Zoom * len) * (zoom * len) - px;
        }
        var s = new Point(Keep(Scroll.X, at.X, size.Width), Keep(Scroll.Y, at.Y, size.Height));
        Zoom = zoom;
        Scroll = Clamp(s, size);
    }

    /// <summary>Pan (drag, keys); nothing to pan at zoom 1.</summary>
    public void ScrollTo(Point to, Size size) => Scroll = Clamp(to, size);

    /// <summary>Esc/Home reset, arrows scroll an eighth, PageUp/PageDown a page, +/− zoom around the center.</summary>
    public bool Key(Key key, Size size)
    {
        double w = size.Width, h = size.Height;
        var centre = new Point(w / 2, h / 2);
        switch (key)
        {
            case Avalonia.Input.Key.Escape:
            case Avalonia.Input.Key.Home: Reset(); return true;
            case Avalonia.Input.Key.Left: ScrollTo(Scroll - new Point(w / 8, 0), size); return true;
            case Avalonia.Input.Key.Right: ScrollTo(Scroll + new Point(w / 8, 0), size); return true;
            case Avalonia.Input.Key.Up: ScrollTo(Scroll - new Point(0, h / 8), size); return true;
            case Avalonia.Input.Key.Down: ScrollTo(Scroll + new Point(0, h / 8), size); return true;
            case Avalonia.Input.Key.PageUp: ScrollTo(Scroll - new Point(0, h), size); return true;
            case Avalonia.Input.Key.PageDown: ScrollTo(Scroll + new Point(0, h), size); return true;
            case Avalonia.Input.Key.Add:
            case Avalonia.Input.Key.OemPlus: Wheel(1, centre, size); return true;
            case Avalonia.Input.Key.Subtract:
            case Avalonia.Input.Key.OemMinus: Wheel(-1, centre, size); return true;
            default: return false;
        }
    }

    Point Clamp(Point s, Size size) => Zoom <= 1
        ? default
        : new Point(Math.Clamp(s.X, -0.8 * size.Width, Zoom * size.Width - 0.2 * size.Width),
            Math.Clamp(s.Y, -0.8 * size.Height, Zoom * size.Height - 0.2 * size.Height));
}
