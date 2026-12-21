// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Grt.App.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
    }

    void OnOk(object? sender, RoutedEventArgs e) => Close();
}
