// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>OBT ▸ Auto Fit…: modal over the OBT window, opened by Dialogs.ShowObtAutoFitAsync. The view model's
/// three steps swap in place; closing stops a running check or fit and changes nothing.</summary>
public partial class ObtAutoFitWindow : Window
{
    public ObtAutoFitWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        CanResize = true;
        Closing += (_, _) => (DataContext as ObtAutoFitViewModel)?.Cancel();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is ObtAutoFitViewModel vm) vm.CloseRequested += (_, _) => Close();
    }
}
