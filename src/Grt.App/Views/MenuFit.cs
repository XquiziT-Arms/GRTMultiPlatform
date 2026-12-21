// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Grt.App.Views;

/// <summary>Keeps a right-click menu or submenu from coming out a sliver too short for its items. On Windows with a scaled
/// screen a menu's popup window is sized a pixel or two under its items, and Fluent's menu scroller then shows its scroll-down
/// arrow over the last item ("Import" cut in half on the Measurement table's menu). Such a sliver is added to the menu's
/// scroller; a menu really taller than its room keeps scrolling.</summary>
public static class MenuFit
{
    /// <summary>The most a menu is grown (DIPs): pixel rounding, never a menu that doesn't fit its screen.</summary>
    public const double MaxSliver = 4;

    static bool _registered;

    /// <summary>Watches every menu's scroller (class handler, once a process: headless tests make a new App each).</summary>
    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        ScrollViewer.ScrollChangedEvent.AddClassHandler<ScrollViewer>((sv, _) => Fit(sv));
    }

    static void Fit(ScrollViewer sv)
    {
        if (sv.TemplatedParent is not (ContextMenu or MenuItem or MenuFlyoutPresenter)) return;
        if (MinHeight(sv.Bounds.Height, sv.Extent.Height, sv.Viewport.Height, sv.IsSet(Layoutable.MinHeightProperty)) is not { } h) return;
        if (double.IsNaN(h))
        {
            sv.ClearValue(Layoutable.MinHeightProperty);
            sv.ClearValue(ScrollViewer.VerticalScrollBarVisibilityProperty);
            return;
        }
        // The arrows, once shown, take their room from the items and so keep themselves shown: hidden for a sliver
        sv.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        sv.MinHeight = h;
    }

    /// <summary>The scroller's new MinHeight: its height plus the sliver and a DIP to spare when its items are taller
    /// than the scroller by no more than <see cref="MaxSliver"/> (measured against its height: the arrows it then
    /// shows take some 20 DIPs of the viewport); NaN (cleared, arrows back) once a grown scroller's items no longer
    /// match it (the menu was reopened with fewer or more items); null to leave it.</summary>
    public static double? MinHeight(double height, double extent, double viewport, bool grown)
    {
        var over = extent - height;
        if (extent - viewport > 0.01 && over > 0 && over <= MaxSliver) return Math.Ceiling(height + over + 1);
        if (grown && Math.Abs(over) > MaxSliver) return double.NaN;
        return null;
    }
}
