// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's "Print - Preview" (DokuPrintPreviewWin): modal over the report or help window; lays the pages out
/// when it opens, closes on Close or Esc. The Text size box lists GRT's steps of 5 and also takes a typed whole
/// percent, committed by Enter or by leaving the box.</summary>
public partial class PrintPreviewWindow : Window
{
    PrintPreviewViewModel? _vm;
    bool _showingTextSize;

    public PrintPreviewWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as PrintPreviewViewModel);
        Scroller.PropertyChanged += (_, e) => { if (e.Property == ScrollViewer.ViewportProperty) SetViewport(); };
        TextSizeBox.SelectionChanged += (_, _) =>
        {
            if (!_showingTextSize && _vm != null && TextSizeBox.SelectedItem is int size) _vm.TextSize = size;
        };
        TextSizeBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || TextSizeBox.IsDropDownOpen) return;   // Enter in the open list picks, as before
            CommitTextSize();
            e.Handled = true;   // not the Print button (the window's default)
        }, RoutingStrategies.Tunnel);
        TextSizeBox.LostFocus += (_, _) => CommitTextSize();
        Opened += async (_, _) => { if (_vm is { Report: null } vm) await vm.RefreshAsync(); };
        Closed += (_, _) =>
        {
            var vm = _vm;
            Attach(null);
            vm?.Dispose();   // no more layouts; the pages are let go
        };
    }

    void Attach(PrintPreviewViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.CloseRequested -= Close;
            _vm.PropertyChanged -= OnVmChanged;
            _vm.AfterFrames = null;
        }
        _vm = vm;
        if (vm == null) return;
        vm.CloseRequested += Close;
        vm.PropertyChanged += OnVmChanged;
        vm.AfterFrames = AfterFrames;
        SetViewport();
        TextSizeBox.ItemsSource = vm.TextSizes;   // before the size is shown (a binding would arrive after this handler)
        ShowTextSize();
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PrintPreviewViewModel.TextSize)) ShowTextSize();
    }

    /// <summary>The typed text becomes the size (a text without a number is dropped); the box then shows the size.</summary>
    void CommitTextSize()
    {
        _vm?.TypeTextSize(TextSizeBox.Text);
        ShowTextSize();
    }

    /// <summary>The box shows the view model's size: selected in the list when it is one of GRT's steps, else typed only.</summary>
    void ShowTextSize()
    {
        if (_vm == null) return;
        _showingTextSize = true;
        try
        {
            int size = _vm.TextSize;
            TextSizeBox.SelectedItem = _vm.TextSizes.Contains(size) ? size : null;
            TextSizeBox.Text = size.ToString(CultureInfo.InvariantCulture);
        }
        finally { _showingTextSize = false; }
    }

    /// <summary>Runs <paramref name="action"/> a few frames on, when the frame that dropped replaced pages has been
    /// drawn and the renderer no longer holds them.</summary>
    void AfterFrames(Action action)
    {
        int left = 3;
        void Tick(TimeSpan _)
        {
            if (--left > 0) RequestAnimationFrame(Tick);
            else action();
        }
        RequestAnimationFrame(Tick);
    }

    /// <summary>The scroller's viewport (its area less any scrollbar that takes room): the pages wrap to it, and Fit
    /// width / Fit page fill it.</summary>
    void SetViewport()
    {
        var size = Scroller.Viewport;
        Pages.Viewport = size;
        if (_vm == null) return;
        _vm.ViewportWidth = size.Width;
        _vm.ViewportHeight = size.Height;
    }
}
