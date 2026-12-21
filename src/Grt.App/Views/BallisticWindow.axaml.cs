// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>Extras ▸ Ballistic calculator (ours): modeless, opened by Dialogs.ShowBallistic on the load tab chosen when
/// it opened. A normal resizable window (not DialogFrame.CloseOnly) with minimize and maximize. Inputs left, the chart, summary and dope table right; Copy table goes to the system clipboard.</summary>
public partial class BallisticWindow : Window
{
    public BallisticWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is BallisticViewModel vm) vm.CopyText = CopyAsync;
    }

    async Task CopyAsync(string text)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or IOException or ExternalException) { }
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();
}
