// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.Core.Report;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's "Info - Projectile bore resistance / friction", the ◇ on Bullet resistance. GRT's lock
/// checkbox and unlock button are not built: GRT shows them only in a locked mode, and a tester's window has Close
/// only.</summary>
public partial class InfoFrictionWindow : Window
{
    public InfoFrictionWindow()
    {
        InitializeComponent();
        Page.Scale = ViewLook.Current.Sizes.Gui;   // Follows View ▸ Text size
        Page.Show(DokuParser.Parse(Strings.Get("InfoFriction_Descr")));   // GRT's kTextDescr is doku text
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close(true);
}
