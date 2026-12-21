// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's EditTranslationWin: modeless and single (Dialogs.ShowTranslate), the tree on the left, the value on
/// the right. Closing asks for every language with unsaved changes; the size is not kept.</summary>
public partial class TranslateWindow : Window
{
    bool _decided;   // the close is settled: no unsaved-changes question

    public TranslateWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);   // before the translation box takes the Enter
        NextUnprocessedButton.Click += (_, _) => FocusTranslation();
        ConfirmButton.Click += (_, _) => FocusTranslation();
    }

    /// <summary>Ctrl+Enter (Cmd+Enter on macOS), also in the translation box: Translation correct where it can, else
    /// Next unprocessed item.</summary>
    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var command = this.GetPlatformSettings()?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;
        if (e.Key is not (Key.Enter or Key.Return) || e.KeyModifiers != command || Vm is not { } vm) return;
        e.Handled = true;
        vm.ConfirmOrNext();
        FocusTranslation();
    }

    /// <summary>Escape closes as the X button does, asking about every language with unsaved changes.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) { e.Handled = true; Close(); }
    }

    /// <summary>The next text is typed or checked right away.</summary>
    void FocusTranslation() => Dispatcher.UIThread.Post(() => TranslationBox.Focus());

    /// <summary>A .locale file that could not be read is reported now, with this window as the owner.</summary>
    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (Vm is { } vm) await HandlerGuard.RunAsync(this, vm.ShowLoadErrorsAsync);
    }

    TranslateViewModel? Vm => DataContext as TranslateViewModel;

    void OnClose(object? sender, RoutedEventArgs e) => Close();

    /// <summary>The close is canceled while the questions are open; it closes again afterwards (posted, so it never
    /// re-enters this close).</summary>
    async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        // the owner closing or the app quitting: the main window asked already (ConfirmToolWindowsAsync)
        if (e.CloseReason is WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown) return;
        if (_decided || Vm is not { HasChanges: true } vm) return;
        e.Cancel = true;
        if (!await vm.CanCloseAsync()) return;
        _decided = true;
        Dispatcher.UIThread.Post(Close);
    }
}
