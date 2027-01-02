// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's PropellantSynthesisWin: modeless, one per call (GRT opens a new one each time), on the load tab
/// chosen when it opened. Closing cancels a running search.</summary>
public partial class PowderSynthesisWindow : Window
{
    public PowderSynthesisWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        CanResize = true;   // the powders-to-develop list takes the height the targets leave; drag it taller for more rows
        Closing += (_, _) => (DataContext as PowderSynthesisViewModel)?.Cancel();
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();

    /// <summary>A double click on a found powder adds it, as the Add button.</summary>
    void OnAddFound(object? sender, TappedEventArgs e)
    {
        if (DataContext is PowderSynthesisViewModel vm && vm.AddCommand.CanExecute(null)) vm.AddCommand.Execute(null);
    }
}
