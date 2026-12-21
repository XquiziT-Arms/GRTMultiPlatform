// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.Core.Report;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's "Info - Projectile Jump" behind the locked Bullet jump. Closes with true
/// when the user ticks "Read &amp; understood" and presses Unlock; Close (or Esc) closes with false.</summary>
public partial class InfoGjumpWindow : Window
{
    public InfoGjumpWindow()
    {
        InitializeComponent();
        Page.Scale = ViewLook.Current.Sizes.Gui;   // Follows View ▸ Text size
        Page.Show(DokuParser.Parse(Strings.Get("InfoGjump_Descr")));   // GRT's kTextDescr is doku text, worded as a tester's GRT
    }

    void OnUnlock(object? sender, RoutedEventArgs e) { if (Understood.IsChecked == true) Close(true); }
    void OnClose(object? sender, RoutedEventArgs e) => Close(false);
}
