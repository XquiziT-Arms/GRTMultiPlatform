// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>The Report Designer, opened by Dialogs.ShowReportDesigner. Close, Escape and the close box ask first
/// when the open design has unsaved edits.</summary>
public partial class ReportDesignerWindow : Window
{
    bool _decided;   // the close is settled: no unsaved-changes question

    public ReportDesignerWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
    }

    ReportDesignerViewModel? Vm => DataContext as ReportDesignerViewModel;

    void OnClose(object? sender, RoutedEventArgs e) => Close();

    void OnPickerDoubleTapped(object? sender, TappedEventArgs e) => Vm?.Add();

    /// <summary>The close is canceled while the question is open; a yes closes it again afterwards (posted, so it
    /// never re-enters this close).</summary>
    async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        // the owner closing or the app quitting: the main window asked already (ConfirmToolWindowsAsync)
        if (e.CloseReason is WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown) return;
        if (_decided || Vm is not { IsDirty: true } vm) return;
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
