// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's Select picture..: closes with the chosen picture's uuid, or null.</summary>
public partial class PictureSelectWindow : Window
{
    public PictureSelectWindow() => InitializeComponent();

    void OnSelect(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PictureSelectViewModel { Selected: { } p }) Close(p.Uuid);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
