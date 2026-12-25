// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Grt.App.Views;

public partial class ImportBulletListWindow : Window
{
    public ImportBulletListWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
    }

    void OnImport(object? sender, RoutedEventArgs e) => Close(true);

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
