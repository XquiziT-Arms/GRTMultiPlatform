// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

public partial class ExportDrawingWindow : Window
{
    ExportDrawingViewModel? _vm;
    static readonly Cursor WaitCursor = new(StandardCursorType.Wait);

    public ExportDrawingWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        CanResize = true;   // text grows with the GUI size setting
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as ExportDrawingViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnVmChanged;
        base.OnDataContextChanged(e);
    }

    // the view model may outlive the window: it no longer holds the closed window
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (_vm is not null) _vm.PropertyChanged -= OnVmChanged;
        _vm = null;
    }

    // GRT's wait cursor while Save image makes the picture
    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExportDrawingViewModel.Busy))
            Cursor = _vm!.Busy ? WaitCursor : null;
    }
}
