// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.Views;

/// <summary>Extras ▸ Powder Calibration.. (Gordon's Specialist "Powder-Model Analysis &amp; Calibration"): the load
/// files by powder on the left, the burn-rate chart with draggable Ba, z1 and z2 over the model's values in the
/// middle, the offsets right (under the files in a window narrower than 1100 px). Load files can be dropped on it.</summary>
public partial class PowderCalibrationWindow : Window
{
    const double NarrowBelow = 1100;
    PowderCalibrationViewModel? _vm;
    bool _decided;   // the close is settled: no unsaved-fit question

    public PowderCalibrationWindow()
    {
        InitializeComponent();
        Chart.HandleDragged += OnHandleDragged;
        OffsetsView.ChargeToggled += (row, on) => _vm?.SetChargeOn(row, on);
        AddHandler(DragDrop.DropEvent, OnDrop);
        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
        Arrange(Width);
        LayoutUpdated += (_, _) => KeepParamsInView();
        Closing += OnClosing;
    }

    /// <summary>The chart/parameters border must not push the bottom parameters out of view, yet it must
    /// reach equal heights for the two. Dragged down, the border stops where all the parameters show or at half the
    /// pane, whichever is higher; past half the parameters scroll. The chart keeps at least its MinHeight. The window
    /// opens with all the parameters showing when they need more than half and there is room.</summary>
    void KeepParamsInView()
    {
        if (ParamsPane.Content is not Control content || Middle.Bounds.Height <= 0) return;
        var rows = Middle.RowDefinitions;
        var both = Middle.Bounds.Height - ChartSplitter.Bounds.Height;
        var room = both - Chart.MinHeight;
        var need = content.DesiredSize.Height;
        var min = Math.Max(0, Math.Min(Math.Min(need, both / 2), room));
        if (Math.Abs(rows[2].MinHeight - min) > 0.5) rows[2].MinHeight = min;   // changes only: setting it lays out again
        if (_split || need <= 0) return;
        _split = true;
        var start = Math.Min(need, room);
        if (start <= both / 2) return;   // equal halves (the XAML's) show them all
        rows[0].Height = new GridLength(both - start, GridUnitType.Star);
        rows[2].Height = new GridLength(start, GridUnitType.Star);
    }

    bool _split;   // the opening chart/parameters split is set

    /// <summary>A running fit stops on close; an unsaved fit is asked about first.</summary>
    async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_vm is not { } vm) return;
        // the owner closing or the app quitting: the main window asked already (ConfirmToolWindowsAsync)
        if (_decided || e.CloseReason is WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown
            || !vm.HasUnsavedFit)
        {
            vm.Cancel();
            return;
        }
        e.Cancel = true;
        // async void: a failure is shown and the window stays open, it never ends the app
        await HandlerGuard.RunAsync(this, async () =>
        {
            if (!await vm.CanCloseAsync()) return;
            _decided = true;
            Dispatcher.UIThread.Post(Close);
        });
    }

    /// <summary>Ctrl+A is Apply and Ctrl+C is Clear (Cmd on a Mac), except in a text box, where they stay select
    /// all and copy. Fit, Abort, Reset and Save are the window's KeyBindings.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _vm is not { } vm || FocusManager?.GetFocusedElement() is TextBox) return;
        var command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (e.KeyModifiers != command) return;
        System.Windows.Input.ICommand? run = e.Key switch
        {
            Key.A => vm.ApplyToFilesCommand,
            Key.C => vm.ClearCommand,
            _ => null,
        };
        if (run == null) return;
        e.Handled = true;
        if (run.CanExecute(null)) run.Execute(null);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.Log.CollectionChanged -= OnLogChanged;
        }
        _vm = DataContext as PowderCalibrationViewModel;
        if (_vm == null) return;
        _vm.PropertyChanged += OnVmChanged;
        _vm.Log.CollectionChanged += OnLogChanged;
        ShowModel();
        MarkSelectedPowder();
    }

    /// <summary>The tree marks the powder that Fit and Save work on (a powder picked by the window was unmarked).
    /// A picked file of that powder stays picked.</summary>
    void MarkSelectedPowder()
    {
        if (_vm is not { SelectedPowder: { } p }) return;
        if (FileTree.SelectedItem == p || FileTree.SelectedItem is CalibrationFileNode f && p.Files.Contains(f)) return;
        FileTree.SelectedItem = p;
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PowderCalibrationViewModel.SelectedPowder)) MarkSelectedPowder();
        if (e.PropertyName is nameof(PowderCalibrationViewModel.Model) or nameof(PowderCalibrationViewModel.StartModel)
            or nameof(PowderCalibrationViewModel.ShowKolbe) or nameof(PowderCalibrationViewModel.Bnp1Ba))
            ShowModel();
    }

    /// <summary>The chart draws the model, and the powder as it was (gray) once the model moved away from it. BNP1
    /// mode draws its Ba with BNP1's fixed form function instead (no start curve, no handles).</summary>
    void ShowModel()
    {
        Chart.TemperatureUnit = _vm == null ? null : CalibrationParam.UnitOf("pt", _vm.Units);
        bool bnp1 = _vm?.ShowKolbe == true;
        Chart.Form = bnp1 ? Bnp1Model.FormFunction : null;
        Chart.Column = _vm?.Model is not { } m ? null
            : !bnp1 ? m.Text
            : PropellantChart.Bnp1Column(m.Text, _vm.Bnp1Ba);   // no BNP1 Ba yet: nothing drawn
        Chart.StartColumn = !bnp1 && _vm?.StartModel is { } s && _vm.Model != null && !Equals(s, _vm.Model) ? s.Text : null;
        // with no powder there is nothing to draw: an empty column, not the (absent) document's
        Chart.Column ??= _ => null;
    }

    void OnHandleDragged(ChartHandleDrag d)
    {
        if (_vm is not { Model: { } m, Busy: false }) return;
        _vm.EditModel(d.Name switch
        {
            "Ba" => PowderCalibrationHandles.DragBa(m, d.Y),
            "z1" => PowderCalibrationHandles.DragZ1(m, d.Z, d.Shift ? null : d.Y),
            "z2" => PowderCalibrationHandles.DragZ2(m, d.Z),
            _ => m,
        });
    }

    async void OnTreeSelection(object? sender, SelectionChangedEventArgs e)
    {
        if (_vm is not { } vm) return;
        vm.SelectedNode = FileTree.SelectedItem;
        var powder = FileTree.SelectedItem switch
        {
            CalibrationPowderNode p => p,
            CalibrationFileNode f => vm.Powders.FirstOrDefault(p => p.Files.Contains(f)),
            _ => null,
        };
        if (powder == null || powder == vm.SelectedPowder) return;
        // unsaved changes to the model are asked about first; kept, the tree goes back to their powder
        await HandlerGuard.RunAsync(this, async () =>
        {
            if (!await vm.SelectPowderAsync(powder)) FileTree.SelectedItem = vm.SelectedPowder;
        });
    }

    // Delete takes the picked file or powder off the list, as the Remove button
    void OnTreeKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || _vm?.RemoveCommand.CanExecute(null) != true) return;
        _vm.RemoveCommand.Execute(null);
        e.Handled = true;
    }

    void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_vm is { Log.Count: > 0 } vm) LogList.ScrollIntoView(vm.Log.Count - 1);
    }

    async void OnDrop(object? sender, DragEventArgs e)
    {
        if (_vm is not { Busy: false }) return;   // no new files while a fit runs on the list
        var paths = e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>()
            .Where(GrtLoadFile.IsLoadPath).ToList();
        if (paths is { Count: > 0 }) await HandlerGuard.RunAsync(this, () => _vm.AddFilesAsync(paths));
    }

    /// <summary>Wide: files, chart and offsets side by side, a third each. Narrow: the offsets under the files, so
    /// the chart keeps its width. Only a switch between the two resets the widths; a resize keeps dragged borders.</summary>
    void Arrange(double width)
    {
        if (double.IsNaN(width)) return;
        bool narrow = width < NarrowBelow;
        if (narrow == _narrow) return;
        _narrow = narrow;
        var cols = Body.ColumnDefinitions;
        var rows = Body.RowDefinitions;
        cols[0].Width = cols[2].Width = new GridLength(1, GridUnitType.Star);
        cols[3].Width = new GridLength(narrow ? 0 : 5);
        cols[4].MinWidth = narrow ? 0 : 200;
        cols[4].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        rows[1].Height = narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        OffsetsSplitter.IsVisible = !narrow;
        Grid.SetColumn(Offsets, narrow ? 0 : 4);
        Grid.SetRow(Offsets, narrow ? 1 : 0);
        Grid.SetRowSpan(Offsets, narrow ? 1 : 2);
        Offsets.Margin = narrow ? new Avalonia.Thickness(0, 6, 0, 0) : default;
    }

    bool? _narrow;

    void OnClose(object? sender, RoutedEventArgs e) => Close();
}
