// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Grt.App.Views;

/// <summary>The UBCS chart: OK closes with true, the code is the view model's.</summary>
public partial class UbcsWindow : Window
{
    public UbcsWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
    }

    void OnOk(object? sender, RoutedEventArgs e) => Close(true);

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
