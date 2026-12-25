// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's ShotGroupWin: modeless and single (Dialogs.ShowShotGroups), the list on the left, the picture field
/// on the right. A picture comes from File ▸ Load Picture, a dropped file or the clipboard. Closing with unsaved
/// changes asks first (GRT's "Content changed"); the window's position is not kept.</summary>
public partial class ShotGroupWindow : Window
{
    bool _decided;   // the close is settled: no unsaved-changes question

    public ShotGroupWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
        Body.OpenDroppedSheet = (vm, path) => OpenDroppedAsync(vm, path).Forget();
    }

    ShotGroupViewModel? Vm => DataContext as ShotGroupViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Vm is { } vm) vm.PictureWriter = path => ShotGroupView.WritePicture(vm, path);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            Close();   // as the X button: the unsaved-changes question first
            return;
        }
        if (e.Handled || Vm is null || FocusManager?.GetFocusedElement() is TextBox) return;
        var command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (e.Key is Key.Delete or Key.Back)
            e.Handled = Body.DeleteKey(FocusManager?.GetFocusedElement());
        else if (command && e.Key == Key.V)
        {
            PasteAsync().Forget();
            e.Handled = true;
        }
    }

    void OnPaste(object? sender, RoutedEventArgs e) => PasteAsync().Forget();

    /// <summary>A picture from the clipboard: image data (PNG and the like) or a copied file.</summary>
    public Task PasteAsync() => Body.PasteAsync();

    internal Task PasteAsync(IEnumerable<string> formats, Func<string, Task<object?>> getData) => Body.PasteAsync(formats, getData);

    static async Task OpenDroppedAsync(ShotGroupViewModel vm, string path)
    {
        if (await vm.CanCloseAsync()) await vm.OpenFileAsync(path);
    }

    void OnFit(object? sender, RoutedEventArgs e) => Body.PictureField.Fit();

    void OnClose(object? sender, RoutedEventArgs e) => Close();

    /// <summary>The close is canceled while the question is open; Yes/Discard closes it again afterwards (posted, so
    /// it never re-enters this close).</summary>
    async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        // the owner closing or the app quitting: the main window asked already (ConfirmToolWindowsAsync)
        if (e.CloseReason is WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown) return;
        if (_decided || Vm is not { Modified: true } vm) return;
        e.Cancel = true;
        // a save that fails in a way WriteAsync doesn't catch is shown over the window, which stays open
        await HandlerGuard.RunAsync(this, async () =>
        {
            if (!await vm.CanCloseAsync()) return;
            _decided = true;
            Dispatcher.UIThread.Post(Close);
        });
    }
}
