// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

public partial class ExportDiagramWindow : Window
{
    public ExportDiagramWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        CanResize = true;   // text grows with the GUI size setting
    }

    void OnOk(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ExportDiagramViewModel vm && vm.Accept() is { } choice) Close(choice);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
