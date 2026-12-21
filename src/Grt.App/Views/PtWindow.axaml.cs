// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

public partial class PtWindow : Window
{
    public PtWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        Opened += (_, _) => ColdV.Focus();
    }

    void OnOk(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PtViewModel vm && vm.Apply()) Close(true);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
