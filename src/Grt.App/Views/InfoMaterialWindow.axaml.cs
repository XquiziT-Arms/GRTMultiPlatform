// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's "Info - Projectile construction / material", the ◇ on Construction / Material.</summary>
public partial class InfoMaterialWindow : Window
{
    InfoMaterialViewModel? _vm;

    public InfoMaterialWindow() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as InfoMaterialViewModel;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
        ShowText();
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InfoMaterialViewModel.Selected)) ShowText();
    }

    // the type's text with its **bold** spans, as GRT draws it
    void ShowText() => Text.Inlines = _vm == null ? null : StyledText.Inlines(_vm.Selected.Description);

    void OnClose(object? sender, RoutedEventArgs e) => Close(true);
}
