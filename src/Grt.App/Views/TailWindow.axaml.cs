// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Grt.App.ViewModels;

namespace Grt.App.Views;

public partial class TailWindow : Window
{
    public TailWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        // A ListBox treats Ctrl/Shift+click and Ctrl+Space as toggles; with AlwaysSelected a deselect jumps to the
        // first card (Flatbase). GRT's cards have no such modes, so these act like a plain click/do nothing.
        Cards.AddHandler(PointerPressedEvent, OnCardPressed, RoutingStrategies.Tunnel);
        Cards.AddHandler(KeyDownEvent, OnCardKey, RoutingStrategies.Tunnel);
    }

    void OnCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.None) return;
        e.Handled = true;
        if (DataContext is TailViewModel vm && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true) is { } item)
            vm.CardIndex = Cards.IndexFromContainer(item);
    }

    void OnCardKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && e.KeyModifiers != KeyModifiers.None) e.Handled = true;
    }

    void OnApply(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TailViewModel vm && vm.Apply()) Close(true);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
