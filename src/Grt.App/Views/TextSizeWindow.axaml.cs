// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>View ▸ Text and Toolbar size... Apply and OK apply at once; Cancel
/// closes and keeps what was applied.</summary>
public partial class TextSizeWindow : Window
{
    public TextSizeWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
    }

    void OnApply(object? sender, RoutedEventArgs e) => (DataContext as TextSizeViewModel)?.Apply();

    void OnOk(object? sender, RoutedEventArgs e)
    {
        (DataContext as TextSizeViewModel)?.Apply();
        Close();
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
