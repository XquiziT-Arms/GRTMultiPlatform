// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's OBTWin: modeless, opened by Dialogs.ShowObt on the load tab chosen when it opened. Page 1 (inputs)
/// and page 2 (results) swap on the view model's IsResults.</summary>
public partial class ObtWindow : Window
{
    public ObtWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        Closing += (_, _) => (DataContext as ObtViewModel)?.Cancel();
    }

    /// <summary>The reading is typed first; Tab then goes to the distance, the BC and Compute.</summary>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        VelocityBox.Focus();
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();
}
