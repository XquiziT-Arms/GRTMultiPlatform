// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;

namespace Grt.App.Views;

/// <summary>Keeps every window fully on its screen when it opens. GRT opened some windows, like the
/// simulation report, taller than a small or high-DPI screen, with no way to reach the bottom.</summary>
public static class ScreenFit
{
    const double MinSide = 200;   // DIPs a window keeps however little room its screen reports

    /// <summary>Fits every window the app opens. Avalonia raises WindowOpenedEvent before it sizes and places the
    /// window, so the size is fitted there (Avalonia then centers a window that fits) and the place after
    /// <see cref="Window.Opened"/>.</summary>
    public static void Register() =>
        Window.WindowOpenedEvent.AddClassHandler<Window>((w, _) =>
        {
            Fit(w, move: false);
            w.Opened += OnOpened;
        });

    static void OnOpened(object? sender, EventArgs e)
    {
        var w = (Window)sender!;
        w.Opened -= OnOpened;
        Apply(w);
        WindowHome.Remember(w);   // the fitted place is where Reset Window Positions puts it back
    }

    /// <summary>Shrinks the window to its screen's work area and moves it fully onto it. Maximised and full-screen
    /// windows are left alone.</summary>
    public static void Apply(Window w) => Fit(w, move: true);

    static void Fit(Window w, bool move)
    {
        if (w.WindowState != WindowState.Normal) return;
        if ((w.Screens.ScreenFromWindow(w) ?? w.Screens.Primary) is not { } screen) return;
        // The size the window asked for: on Linux the real resize lands a moment after Opened.
        var client = new Size(double.IsNaN(w.Width) ? w.ClientSize.Width : w.Width,
            double.IsNaN(w.Height) ? w.ClientSize.Height : w.Height);
        var chrome = w.FrameSize is { } frame && frame != w.ClientSize
            ? new Size(Math.Max(0, frame.Width - w.ClientSize.Width), Math.Max(0, frame.Height - w.ClientSize.Height))
            : new Size(0, 40);
        var (at, size) = Place(screen.WorkingArea, screen.Scaling, move ? w.Position : screen.WorkingArea.Position, client, chrome);
        if (size != client)
        {
            if (!w.CanResize) Scroll(w);
            w.SizeToContent = SizeToContent.Manual;
            // a minimum that grew with the text size must not hold the window off the screen
            (w.MinWidth, w.MinHeight) = (Math.Min(w.MinWidth, size.Width), Math.Min(w.MinHeight, size.Height));
            (w.Width, w.Height) = (size.Width, size.Height);
        }
        if (move && at != w.Position) w.Position = at;
    }

    /// <summary>A fixed-size dialog shrunk to its screen (a large text size on a small screen) keeps its
    /// layout and scrolls, so its right-hand columns and its buttons can still be reached. A side the window set
    /// stays its minimum; a side sized to the content keeps its natural size. Resizable windows reflow instead.</summary>
    static void Scroll(Window w)
    {
        if (w.Content is not Control c || c is ScrollViewer) return;
        var pad = w.Padding;
        if (!double.IsNaN(w.Width)) c.MinWidth = Math.Max(c.MinWidth, w.Width - pad.Left - pad.Right);
        if (!double.IsNaN(w.Height)) c.MinHeight = Math.Max(c.MinHeight, w.Height - pad.Top - pad.Bottom);
        w.Content = null;
        w.Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = c,
        };
    }

    /// <summary>Where a window goes and its client size (DIPs) so its frame fits inside <paramref name="work"/>
    /// (pixels): shrunk only where it is too big, moved only as far as needed.</summary>
    public static (PixelPoint Position, Size Client) Place(PixelRect work, double scaling, PixelPoint position, Size client, Size chrome)
    {
        // a screen reporting no working area (headless, some VMs) or a huge chrome shrinks no further than MinSide
        static double Fit(double want, double room) => Math.Max(Math.Min(want, room), Math.Min(want, MinSide));
        var size = new Size(
            Fit(client.Width, work.Width / scaling - chrome.Width),
            Fit(client.Height, work.Height / scaling - chrome.Height));
        var frameW = (int)Math.Ceiling((size.Width + chrome.Width) * scaling);
        var frameH = (int)Math.Ceiling((size.Height + chrome.Height) * scaling);
        var x = Math.Max(work.X, Math.Min(position.X, work.Right - frameW));
        var y = Math.Max(work.Y, Math.Min(position.Y, work.Bottom - frameH));
        return (new PixelPoint(x, y), size);
    }
}
