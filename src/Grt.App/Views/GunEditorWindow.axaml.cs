// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's gun editor; closes with true on OK (only while the name isn't blank and no field is invalid).</summary>
public partial class GunEditorWindow : Window
{
    public GunEditorWindow() => InitializeComponent();

    void OnOk(object? sender, RoutedEventArgs e)
    {
        if (DataContext is GunEditorViewModel { CanSave: true }) Close(true);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
