// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>Help ▸ Keyboard shortcuts, modeless and single (MainWindow.OpenKeyboardShortcuts). Its own keys are
/// the table's (Shortcuts.Windows, "KeyboardShortcutsWindow.axaml"): Ctrl+F the filter, Ctrl+P Print, Esc closes. Down
/// in the filter goes to the list; the list scrolls with the arrows, Page Up/Down and Home/End.</summary>
public partial class KeyboardShortcutsWindow : Window
{
    public KeyboardShortcutsWindow()
    {
        InitializeComponent();
        var mac = OperatingSystem.IsMacOS();
        foreach (var row in Shortcuts.Windows.Single(s => s.Source == "KeyboardShortcutsWindow.axaml").Rows)
        {
            System.Windows.Input.ICommand? command = row.Key switch
            {
                "Keys_Filter" => new RelayCommand(FocusFilter),
                "Preview_Print" => new AsyncRelayCommand(PrintAsync),
                _ => null,   // Esc: the Close button (IsCancel) and OnKeyDown
            };
            if (command == null) continue;
            foreach (var key in row.Keys) KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(key.On(mac)), Command = command });
        }
        FilterBox.AddHandler(KeyDownEvent, OnFilterKeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) => FilterBox.Focus();
    }

    KeyboardShortcutsViewModel? Vm => DataContext as KeyboardShortcutsViewModel;

    /// <summary>The print preview's questions (a PDF name, a printer) are asked through these; set by the opener.</summary>
    public IDialogs? Dialogs { get; set; }

    void FocusFilter()
    {
        FilterBox.Focus();
        FilterBox.SelectAll();
    }

    void OnFilterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Down or Key.PageDown) || List.ItemCount == 0) return;
        e.Handled = true;
        List.SelectedIndex = Math.Max(List.SelectedIndex, 0);
        List.ScrollIntoView(List.SelectedIndex);
        (List.ContainerFromIndex(List.SelectedIndex) as Control ?? List).Focus(NavigationMethod.Directional);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) { e.Handled = true; Close(); }
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();

    async void OnCopy(object? sender, RoutedEventArgs e) => await HandlerGuard.RunAsync(this, CopyAsync);

    async Task CopyAsync()
    {
        if (Vm is { } vm && Clipboard is { } clipboard) await clipboard.SetTextAsync(vm.PlainText());
    }

    async void OnPrint(object? sender, RoutedEventArgs e) => await HandlerGuard.RunAsync(this, PrintAsync);

    /// <summary>The shown list in the print preview, which prints it and saves the PDF (as the help's Print).</summary>
    Task PrintAsync()
    {
        if (Vm is not { } vm || Dialogs is not { } dialogs) return Task.CompletedTask;
        var blocks = vm.Blocks();
        var preview = new PrintPreviewViewModel(size => ReportPdf.RenderAsync(blocks, ReportPageSetup.ForThisComputer(DateTime.Now, size)),
            now => ReportViewModel.SuggestedPdfName(null, vm.Title, now), dialogs);
        return new PrintPreviewWindow { DataContext = preview }.ShowDialog(this);
    }
}
