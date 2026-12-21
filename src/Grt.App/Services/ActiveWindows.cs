// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;

namespace Grt.App.Services;

/// <summary>The app's windows in the order they were last activated, so a dialog is owned by the window the user
/// was in. A closed window leaves the list; a hidden or minimized one is skipped. A modal dialog that has just closed is
/// skipped too, so its owner (activated before it) is found even before the system activates the owner again.</summary>
static class ActiveWindows
{
    static readonly List<WeakReference<Window>> Order = [];

    static ActiveWindows()
    {
        WindowBase.IsActiveProperty.Changed.AddClassHandler<Window>((w, e) =>
        {
            if (e.NewValue is true) Activated(w);
        });
    }

    /// <summary>Starts the tracking (the static constructor); call once before any window shows.</summary>
    internal static void Install() { }

    internal static void Activated(Window w)
    {
        Order.RemoveAll(r => !r.TryGetTarget(out var o) || o == w);
        Order.Add(new WeakReference<Window>(w));
        w.Closed -= OnClosed;
        w.Closed += OnClosed;
    }

    static void OnClosed(object? sender, EventArgs e) => Order.RemoveAll(r => !r.TryGetTarget(out var o) || o == sender);

    /// <summary>The last activated window that is open, visible, not minimized and matches; null when none.</summary>
    internal static Window? Last(Func<Window, bool> match)
    {
        for (int i = Order.Count - 1; i >= 0; i--)
            if (Order[i].TryGetTarget(out var w) && w.IsVisible && w.WindowState != WindowState.Minimized && match(w))
                return w;
        return null;
    }
}
