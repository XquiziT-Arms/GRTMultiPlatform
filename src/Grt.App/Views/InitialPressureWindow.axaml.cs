// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

public partial class InitialPressureWindow : Window
{
    public InitialPressureWindow()
    {
        InitializeComponent();
        Descr.Inlines = StyledText.Inlines(Strings.Get("Assist_Ps_Descr"));   // GRT's kTextDescr with its **bold** spans
    }

    void OnApply(object? sender, RoutedEventArgs e)
    {
        if (DataContext is InitialPressureViewModel vm && vm.Apply()) Close(true);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
