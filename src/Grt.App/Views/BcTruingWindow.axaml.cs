// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>Ballistic calculator ▸ True the BC…: true when Keep in load is clicked with a BC found.</summary>
public partial class BcTruingWindow : Window
{
    public BcTruingWindow() => InitializeComponent();

    void OnKeep(object? sender, RoutedEventArgs e)
    {
        if (DataContext is BcTruingViewModel { CanKeep: true }) Close(true);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
