// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Grt.App.ViewModels;

namespace Grt.App.Views;

public partial class PowderMassWindow : Window
{
    public PowderMassWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        Closing += (_, _) => (DataContext as PowderMassViewModel)?.CalculateCommand.Cancel();
        Opened += (_, _) => this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => !b.IsReadOnly)?.Focus();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Enter in a target box calculates; elsewhere it is the default Apply.</summary>
    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Return) || e.KeyModifiers != KeyModifiers.None || e.Source is not TextBox { IsReadOnly: false }
            || DataContext is not PowderMassViewModel vm || !vm.CalculateCommand.CanExecute(null)) return;
        e.Handled = true;
        vm.CalculateCommand.Execute(null);
    }

    void OnApply(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PowderMassViewModel vm && vm.Apply()) Close(true);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
