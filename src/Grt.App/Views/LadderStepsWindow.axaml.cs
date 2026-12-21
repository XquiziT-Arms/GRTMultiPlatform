// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

public partial class LadderStepsWindow : Window
{
    public LadderStepsWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
    }

    void OnOk(object? sender, RoutedEventArgs e)
    {
        // A box being typed in commits on lost focus; move focus off it first so OK saves what is shown.
        FocusManager?.Focus(null);
        if (DataContext is LadderStepsViewModel vm && vm.Apply()) Close(true);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
