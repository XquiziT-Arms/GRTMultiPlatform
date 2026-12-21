// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Grt.App.Views;

/// <summary>With one menu of the bar open, a click on another opened it on the way in (Avalonia opens
/// a menu the pointer enters while another is open) and the click then closed it again, so it took a second click.
/// A click on a menu of the bar now closes it only when a click opened it; a menu opened by hovering (or by the keys)
/// stays open on its first click, as in other programs' menu bars.</summary>
static class MenuBarClicks
{
    public static void Attach(Menu bar)
    {
        MenuItem? clicked = null;   // the menu of the bar the last click left open
        bar.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(bar).Properties.IsLeftButtonPressed) return;
            var item = (e.Source as Avalonia.Visual)?.FindAncestorOfType<MenuItem>(includeSelf: true);
            if (item == null || item.Parent != bar || !item.HasSubMenu) return;   // not a menu of the bar
            if (!item.IsSubMenuOpen) clicked = item;   // Avalonia opens it
            else if (item != clicked)
            {
                clicked = item;
                e.Handled = true;   // keep it open (Avalonia would close it)
            }
            else clicked = null;    // Avalonia closes it
        }, RoutingStrategies.Tunnel);
        bar.Closed += (_, _) => clicked = null;
    }
}
