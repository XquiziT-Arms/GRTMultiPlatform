// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's GasLeakageWin. Resizable (no DialogFrame.CloseOnly); the type menus are built here because their
/// items pass the type number to the view model's commands.</summary>
public partial class LeakageWindow : Window
{
    public LeakageWindow()
    {
        InitializeComponent();
        Notes.Inlines = StyledText.Inlines(Strings.Get("Leak_Notes"));
        Drawing.LeakClicked += i => (DataContext as LeakageViewModel)?.Select(i);
        // the list menu acts on the selected leak: only on a leak (a right press selects it), not on empty space
        List.AddHandler(ContextRequestedEvent, (_, e) =>
        {
            if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) == null) e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not LeakageViewModel vm) return;
        var add = new MenuFlyout();
        foreach (var item in TypeItems(vm.AddCommand)) add.Items.Add(item);
        AddButton.Flyout = add;
        var change = new MenuItem { Header = Strings.Get("Leak_ChangeTo") };
        foreach (var item in TypeItems(vm.ChangeTypeCommand)) change.Items.Add(item);
        var menu = new ContextMenu();
        menu.Items.Add(change);
        menu.Items.Add(new MenuItem { Header = Strings.Get("Leak_Delete"), Command = vm.DeleteCommand });
        List.ContextMenu = menu;
    }

    /// <summary>The four leak types in GRT's order, each passing its number to <paramref name="command"/>.</summary>
    static IEnumerable<MenuItem> TypeItems(ICommand command) =>
        Enumerable.Range(0, 4).Select(t => new MenuItem { Header = LeakText.Long(t), Command = command, CommandParameter = t });

    void OnApply(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LeakageViewModel vm) return;
        vm.Apply();
        Close(true);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
