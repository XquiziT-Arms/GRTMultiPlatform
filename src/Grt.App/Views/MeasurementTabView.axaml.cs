// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's Measurement tab: the Table sub-tab with in-place editing and GRT's right-click menus, and the Chart sub-tab.</summary>
public partial class MeasurementTabView : UserControl
{
    MeasurementRow? _menuRow;

    public MeasurementTabView()
    {
        InitializeComponent();
        // The row under the pointer, before the menu opens; empty space has the view model as its DataContext.
        Scroller.AddHandler(ContextRequestedEvent, (_, e) => _menuRow = (e.Source as StyledElement)?.DataContext as MeasurementRow,
            RoutingStrategies.Tunnel);
        RowMenu.Opening += OnMenuOpening;
        _title = new(TitleBox);
        // GRT's column borders: one width set for the header and every row; the header follows sideways scrolling
        ColumnsGrid.SetColumns(TableDock, _columns);
        Scroller.ScrollChanged += (_, _) =>
        {
            // The vertical scrollbar lies over the rows; keep the Note column (and its "..." button) clear of it
            var bar = Scroller.GetVisualDescendants().OfType<ScrollBar>()
                .FirstOrDefault(b => b.Orientation == Avalonia.Layout.Orientation.Vertical);
            var covered = bar != null && Scroller.Extent.Height > Scroller.Viewport.Height + 0.5 ? bar.Bounds.Width : 0;
            _columns.Viewport = Scroller.Viewport.Width - covered;
            HeaderScroller.Offset = new Vector(Scroller.Offset.X, 0);
        };
        foreach (var border in TableHeader.Children.OfType<Border>().Where(b => b.Classes.Contains("colborder")))
        {
            border.PointerPressed += OnBorderPressed;
            border.PointerMoved += OnBorderMoved;
            border.PointerReleased += (_, e) => { _drag = null; e.Pointer.Capture(null); };
        }
    }

    readonly TableColumns _columns = new(240, 150, 130, 200);
    (int Column, double X, double Width)? _drag;

    // Sizes from where the drag started, so the moving border does not skew the distance.
    void OnBorderPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border b || !e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) return;
        var column = Grid.GetColumn(b);
        _drag = (column, e.GetPosition(this).X, _columns.Width(column));
        e.Pointer.Capture(b);
        e.Handled = true;
    }

    void OnBorderMoved(object? sender, PointerEventArgs e)
    {
        if (_drag is { } d) _columns.SetWidth(d.Column, d.Width + e.GetPosition(this).X - d.X);
    }

    readonly AppendixTitleBox _title;

    /// <summary>The row's line is a selected one: the row and the view model's <see cref="MeasurementTabViewModel.Selection"/>.</summary>
    public static readonly IMultiValueConverter IsSelectedRow = new FuncMultiValueConverter<object?, bool>(values =>
    {
        var v = values.ToList();
        return v.Count == 2 && v[0] is MeasurementRow row
            && v[1] is IReadOnlyList<(MeasurementRowKind, int, int, int)> selection && selection.Contains(MeasurementTabViewModel.Key(row));
    });

    /// <summary>Enter / Tab moved the edit to the view model's pending cell: bring its line into view (the panel
    /// builds only the lines on screen) and open the cell once the rows are laid out.</summary>
    internal void OpenPending()
    {
        if (DataContext is not MeasurementTabViewModel { PendingOpen: { } p } vm) return;
        var rows = vm.Rows;
        for (var i = 0; i < rows.Count; i++)
            if (MeasurementTabViewModel.Key(rows[i]) == (p.Kind, p.Charge, p.Shot, p.Track))
            {
                Table.ScrollIntoView(i);
                break;
            }
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var cell in Table.GetVisualDescendants().OfType<CellEditor>()) cell.OpenIfPending();
        }, DispatcherPriority.Background);
    }

    MeasurementTabViewModel? _vm;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _title.Tab = DataContext as MeasurementTabViewModel;
        if (_vm != null) _vm.RowsChangedOutside -= CloseBoxes;
        _vm = DataContext as MeasurementTabViewModel;
        if (_vm != null) _vm.RowsChangedOutside += CloseBoxes;
    }

    // An undo or redo changed the lines: an open box closes unwritten, also on a line that kept its controls
    void CloseBoxes()
    {
        foreach (var cell in Table.GetVisualDescendants().OfType<CellEditor>()) cell.CloseUnwritten();
    }

    // A LabRadar series' picker: the chosen column is written; a rebuild sets the stored one back (OneWay), which writes nothing.
    void OnColumnChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { DataContext: MeasurementRow row, SelectedItem: string column } && DataContext is MeasurementTabViewModel vm)
            vm.SetColumn(row, column);
    }

    // GRT's ruler: the cell's unit to the next one. An open box commits first (it loses the focus), as in the property grid.
    void OnRulerClick(object? sender, RoutedEventArgs e)
    {
        TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
        if (sender is Button { DataContext: MeasurementRow row, Tag: MeasurementField field } && DataContext is MeasurementTabViewModel vm)
            vm.CycleUnit(row, field);
    }

    // The view model catches only file errors; anything else is a message, not a crash
    async void OnExportData(object? sender, RoutedEventArgs e) => await HandlerGuard.RunAsync(this, async () =>
    {
        if (DataContext is MeasurementTabViewModel vm)
            await vm.ExportDataAsync(path =>
            {
                Grt.Core.AtomicFile.WriteAllText(path, Chart.ChartData(), new System.Text.UTF8Encoding(false));
                return Task.CompletedTask;
            });
    });

    async void OnExportPicture(object? sender, RoutedEventArgs e) => await HandlerGuard.RunAsync(this, async () =>
    {
        if (DataContext is MeasurementTabViewModel vm)
            await vm.ExportPictureAsync(path => { Chart.SavePicture(path); return Task.CompletedTask; });
    });

    void OnMenuOpening(object? sender, CancelEventArgs e)
    {
        if (DataContext is not MeasurementTabViewModel vm)
        {
            e.Cancel = true;
            return;
        }
        RowMenu.ItemsSource = vm.MenuFor(_menuRow).Select(Item).ToList();
    }

    // a gallery file's name shows as it is (no access key), as on the "+" menu
    static MenuItem Item(MeasurementMenuItem i) => new()
    {
        Header = i.Parameter is GalleryImport ? new TextBlock { Text = i.Header } : i.Header,
        Command = i.Command,
        CommandParameter = i.Parameter,
        IsEnabled = i.IsEnabled,
        ToggleType = i.IsChecked is null ? MenuItemToggleType.None : MenuItemToggleType.CheckBox,
        IsChecked = i.IsChecked == true,
        ItemsSource = i.Children?.Select(Item).ToList(),
    };
}
