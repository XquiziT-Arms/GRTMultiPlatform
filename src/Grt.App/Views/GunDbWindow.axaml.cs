// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's Gun Database: Apply to load data closes it after putting the selected gun on the load.</summary>
public partial class GunDbWindow : Window
{
    public GunDbWindow() => InitializeComponent();

    async void OnApply(object? sender, RoutedEventArgs e) => await HandlerGuard.RunAsync(this, async () =>
    {
        if (DataContext is GunDbViewModel vm && await vm.ApplyAsync()) Close(true);
    });

    void OnEdit(object? sender, TappedEventArgs e)
    {
        if (DataContext is GunDbViewModel vm && vm.EditCommand.CanExecute(null)) vm.EditCommand.Execute(null);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
