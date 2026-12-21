// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;

namespace Grt.App.Views;

/// <summary>View > Reset Window Positions: puts each open window back to the size and place it opened with.
/// GMP does not save window places, so a window dragged off screen or resized badly comes back this way.</summary>
public static class WindowHome
{
    sealed record Home(PixelPoint Position, double Width, double Height, SizeToContent Sizing);

    static readonly ConditionalWeakTable<Window, Home> Homes = new();

    /// <summary>Records the window's place and size as it opened (after ScreenFit has fitted it).</summary>
    public static void Remember(Window w) =>
        Homes.AddOrUpdate(w, new Home(w.Position, w.Width, w.Height, w.SizeToContent));

    /// <summary>Puts the window back where it opened. A window never remembered is left alone.</summary>
    public static void Reset(Window w)
    {
        if (!Homes.TryGetValue(w, out var home)) return;
        w.WindowState = WindowState.Normal;
        w.SizeToContent = home.Sizing;
        (w.Width, w.Height) = (home.Width, home.Height);   // NaN for a window sized to its content
        w.Position = home.Position;
    }

    public static void ResetAll(IEnumerable<Window> windows)
    {
        foreach (var w in windows) Reset(w);
    }
}
