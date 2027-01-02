// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>Rename.. for the round count and tuner setting: answers the setup, or null on Cancel.</summary>
public partial class RenameFieldWindow : Window
{
    public RenameFieldWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        Opened += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    void OnReset(object? sender, RoutedEventArgs e) => (DataContext as RenameFieldViewModel)?.Reset();

    void OnOk(object? sender, RoutedEventArgs e) => Close((DataContext as RenameFieldViewModel)?.Setting());

    void OnCancel(object? sender, RoutedEventArgs e) => Close((UserFieldSetting?)null);
}
