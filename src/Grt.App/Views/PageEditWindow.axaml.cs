// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's DokuTextEditWin: edits the report's shown page. Save and Restore close it when they succeed;
/// Cancel, Escape and the close box ask first when the text has unsaved changes.</summary>
public partial class PageEditWindow : Window
{
    bool _decided;   // the close is settled: no unsaved-changes question

    public PageEditWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
        Opened += (_, _) => Source.Focus();
    }

    PageEditViewModel? Vm => DataContext as PageEditViewModel;

    // A fault while saving or restoring the page is a message, not a crash
    async void OnSave(object? sender, RoutedEventArgs e) => await HandlerGuard.RunAsync(this, async () =>
    {
        if (Vm is { } vm && await vm.SaveAsync()) Finish(true);
    });

    async void OnRestore(object? sender, RoutedEventArgs e) => await HandlerGuard.RunAsync(this, async () =>
    {
        if (Vm is { } vm && await vm.RestoreAsync()) Finish(true);
    });

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);

    /// <summary>The close is canceled while the question is open; a yes closes it again afterwards (posted, so it
    /// never re-enters this close).</summary>
    async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_decided || Vm is not { IsDirty: true } vm) return;
        e.Cancel = true;
        if (await vm.CanCloseAsync()) Dispatcher.UIThread.Post(() => Finish(false));
    }

    void Finish(bool saved)
    {
        _decided = true;
        Close(saved);
    }
}
