// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's CaliberDesignWin: modeless, one per caliber (Dialogs.ShowCartridgeDesigner);
/// the live cartridge drawing on the left, the value tabs on the right. A value is stored when its field loses focus
/// or on Enter; as in the main window, a click selects the field's whole value and Enter again reselects it (FieldKeys).
/// Closing with unsaved changes asks first; the window's position is not kept.</summary>
public partial class CartridgeDesignerWindow : Window
{
    bool _decided;   // the close is settled: no unsaved-changes question

    public CartridgeDesignerWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
        DataContextChanged += (_, _) =>
        {
            if (Vm is { } vm) vm.CommitPendingEdit = () => FocusManager?.Focus(null);
        };
    }

    CartridgeDesignerViewModel? Vm => DataContext as CartridgeDesignerViewModel;

    /// <summary>Escape closes as the X button does, through the unsaved-changes question; an open
    /// drop-down or an editor that takes Escape itself handles it first.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) { e.Handled = true; Close(); }
    }

    /// <summary>The focused row is the selected one: its check message shows in the message bar.</summary>
    void OnRowFocus(object? sender, FocusChangedEventArgs e)
    {
        if (Vm is { } vm && sender is Control { DataContext: CaliberRowViewModel row }) vm.SelectedRow = row;
    }

    /// <summary>A clicked dimension label: its tab, its row scrolled into view, its field focused.</summary>
    void OnDimensionClicked(object? sender, string column)
    {
        if (Vm?.SelectColumn(column) is not { } row) return;
        Dispatcher.UIThread.Post(() =>
        {
            var list = this.FindControl<ItemsControl>(Vm.TabIndex switch { 0 => "GeneralList", 1 => "CartridgeList", _ => "ChamberList" });
            if (list?.ContainerFromItem(row) is not { } item) return;
            item.BringIntoView();
            if (item.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is not { } box) return;
            box.Focus();
            box.SelectAll();   // ready to type over, as a click into the field
        }, DispatcherPriority.Loaded);
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();

    /// <summary>The close is canceled while the question is open; Save/Don't save closes it again afterwards (posted,
    /// so it never re-enters this close).</summary>
    async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        // the owner closing or the app quitting: the main window asked already (ConfirmToolWindowsAsync)
        if (e.CloseReason is WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown) return;
        if (_decided) return;
        FocusManager?.Focus(null);   // a value still being typed is a change too
        if (Vm is not { Changed: true } vm) return;
        e.Cancel = true;
        // async void: a failure is shown and the window stays open, it never ends the app
        await HandlerGuard.RunAsync(this, async () =>
        {
            if (!await vm.CanCloseAsync()) return;
            _decided = true;
            Dispatcher.UIThread.Post(Close);
        });
    }
}
