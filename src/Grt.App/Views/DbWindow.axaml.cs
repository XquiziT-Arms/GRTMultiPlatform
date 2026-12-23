// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>GRT's database window for one table (DbPickerViewModel): modal from a load, where a double click or
/// "Use in the load" closes it with the pick, or modeless from Extras, where a double click edits and Close closes.</summary>
public partial class DbWindow : Window
{
    DbPickerViewModel? _vm;

    public DbWindow()
    {
        InitializeComponent();
        // Tunnel, so the list's own key handling and the default button don't take these first.
        List.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        SetUpColumns();
        Splitter.DragCompleted += (_, _) => KeepSplit();
        List.AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) => FitList());
        Opened += (_, _) => FitHeaders();
        SearchBox.AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Enter) RunSearch(); }, RoutingStrategies.Tunnel);
        OpenDatasheet = info => DatasheetViewer.Shared?.ShowAsync(info.Pdf, info.Org) ?? Task.CompletedTask;
        PropellantTabs.SizeChanged += (_, _) => KeepPictureRoom();
        DrawingTabs.SizeChanged += (_, _) => KeepPictureRoom();
        DataContextChanged += (_, _) =>
        {
            if (_vm != null)
            {
                _vm.DesignRequested -= OnDesignRequested;
                _vm.PropertyChanged -= OnPickerChanged;
            }
            _vm = DataContext as DbPickerViewModel;
            if (_vm != null)
            {
                SetUpSplit(_vm.Table);
                _vm.DesignRequested += OnDesignRequested;
                _vm.PropertyChanged += OnPickerChanged;
            }
            PropellantChart.Bnp1 = _vm?.ChartPowder;
        };
    }

    /// <summary>A star row gives its content less than the content's minimum height in a
    /// short window, and the propellant chart or caliber drawing then spilled over the values below. The top row's
    /// minimum is the shown tab strip (its height follows the text size) plus the chart's or drawing's minimum.</summary>
    void KeepPictureRoom()
    {
        static double Need(Control tabs, Control picture) =>
            tabs.IsVisible && tabs.Bounds.Height > 0 ? tabs.Bounds.Height + tabs.Margin.Top + tabs.Margin.Bottom + picture.MinHeight : 0;
        PicturePane.RowDefinitions[0].MinHeight = Math.Max(Need(PropellantTabs, PropellantChart), Need(DrawingTabs, Drawing));
    }

    /// <summary>Each list header's columns and the class its rows carry, per table.</summary>
    (string Table, Grid Header, string RowClass)[] ColumnSets => [("caliber", CaliberHeaders, "caliberCols"),
        ("projectile", ProjectileHeaders, "bulletCols"), ("propellant", PropellantHeaders, "plainCols")];

    readonly HashSet<Grid> _rows = new();

    /// <summary>A drag handle at the right of each header column (after the user mark)
    /// resizes it; the rows follow the header and the widths are kept (GRT's WinListColumnWidths). A drag
    /// changes only the column left of the handle; the others keep their widths and the ones to the right move.</summary>
    void SetUpColumns()
    {
        foreach (var (table, header, rowClass) in ColumnSets)
        {
            _kept[header] = DbColumnPrefs.Get(table) != null;
            if (DbColumnPrefs.Get(table) is { } saved && GridLength.ParseLengths(saved).ToList() is { } widths
                && widths.Count is var n && (n == header.ColumnDefinitions.Count || n == header.ColumnDefinitions.Count - 1))
                for (int i = 0; i < n; i++) header.ColumnDefinitions[i].Width = widths[i];   // widths kept by an older version lack the filler
            for (int i = 1; i < header.ColumnDefinitions.Count - 1; i++)
            {
                var column = header.ColumnDefinitions[i];
                column.MinWidth = Math.Max(column.MinWidth, MinColumn);
                column.PropertyChanged += (_, e) =>
                {
                    if (e.Property == ColumnDefinition.WidthProperty) OnHeaderWidthChanged(table, header, rowClass);
                };
                header.Children.Add(ColumnHandle(header, i));
            }
        }
    }

    /// <summary>A handle on the right edge of column <paramref name="index"/>. On the first move every column is
    /// fixed at its shown width (a star column would take up the change) and the empty last column takes the
    /// rest of the row (Avalonia spreads leftover space over fixed columns); then only this column follows the mouse.</summary>
    static Border ColumnHandle(Grid header, int index)
    {
        var handle = new Border
        {
            Width = 5, HorizontalAlignment = HorizontalAlignment.Right, Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeWestEast), ZIndex = 1,
        };
        Grid.SetColumn(handle, index);
        double? startX = null, startWidth = null;
        handle.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;
            startX = e.GetPosition(header).X;
            startWidth = header.ColumnDefinitions[index].ActualWidth;
            e.Pointer.Capture(handle);
            e.Handled = true;
        };
        handle.PointerMoved += (_, e) =>
        {
            if (startX is not { } x0 || startWidth is not { } w0) return;
            var filler = header.ColumnDefinitions[^1];
            foreach (var c in header.ColumnDefinitions.Where(c => c != filler && !c.Width.IsAbsolute))
                c.Width = new GridLength(c.ActualWidth);
            if (filler.Width.Value == 0) filler.Width = GridLength.Star;
            var column = header.ColumnDefinitions[index];
            column.Width = new GridLength(Math.Max(column.MinWidth, w0 + e.GetPosition(header).X - x0));
        };
        handle.PointerReleased += (_, e) => { startX = null; e.Pointer.Capture(null); };
        handle.PointerCaptureLost += (_, _) => startX = null;
        return handle;
    }

    const double MinColumn = 24;

    /// <summary>The name column's least width before the list scrolls sideways.</summary>
    const double NameMin = 150;

    /// <summary>The space between a header's text and the next column.</summary>
    const double HeaderGap = 8;

    readonly Dictionary<Grid, bool> _kept = new();
    bool _fitting;

    void OnHeaderWidthChanged(string table, Grid header, string rowClass)
    {
        foreach (var row in _rows.Where(r => r.Classes.Contains(rowClass))) CopyWidths(header, row);
        if (!_fitting) DbColumnPrefs.Set(table, string.Join(",", header.ColumnDefinitions.Select(c => Format(c.Width))));
        FitList();
    }

    /// <summary>A fixed column starts at least as wide as its header's text ("Datasheet",
    /// "Charge/lot", in every language). Widths the user dragged are kept as they are, and the fit is not kept.</summary>
    void FitHeaders()
    {
        _fitting = true;
        foreach (var (_, header, _) in ColumnSets.Where(s => !_kept[s.Header]))
            foreach (var child in header.Children.Where(c => c is not Border))
            {
                var column = header.ColumnDefinitions[Grid.GetColumn(child)];
                if (!column.Width.IsAbsolute) continue;
                child.Measure(Size.Infinity);
                var need = Math.Ceiling(child.DesiredSize.Width + HeaderGap);
                if (column.Width.Value < need) column.Width = new GridLength(need);
                child.InvalidateMeasure();
            }
        _fitting = false;
    }

    /// <summary>The least width of a header's columns: the fixed ones and the name column's minimum.</summary>
    static double Need(Grid header) => header.ColumnDefinitions.Take(header.ColumnDefinitions.Count - 1)
        .Sum(c => c.Width.IsAbsolute ? c.Width.Value : Math.Max(c.MinWidth, NameMin));

    /// <summary>The rows are as wide as the pane, or as their columns need when that is
    /// wider; the list then scrolls sideways and the header follows its offset (it sits outside the list).</summary>
    void FitList()
    {
        if (List.Scroll is not ScrollViewer scroll) return;
        foreach (var (_, header, rowClass) in ColumnSets)
        {
            // The header's margins are the list item's padding plus the row's own margin.
            var width = Math.Max(Need(header), scroll.Viewport.Width - header.Margin.Left - header.Margin.Right);
            if (width <= 0) continue;
            header.Width = width;
            foreach (var row in _rows.Where(r => r.Classes.Contains(rowClass))) row.Width = width;
        }
        HeaderScroll.Margin = new Thickness(0, 0, Math.Max(0, scroll.Bounds.Width - scroll.Viewport.Width), 0);
        HeaderScroll.Offset = new Vector(scroll.Offset.X, 0);
    }

    static string Format(GridLength width) => width.GridUnitType switch
    {
        GridUnitType.Auto => "Auto",
        GridUnitType.Star => width.Value == 1 ? "*" : width.Value.ToString("0.###", CultureInfo.InvariantCulture) + "*",
        _ => width.Value.ToString("0.###", CultureInfo.InvariantCulture),
    };

    static void CopyWidths(Grid header, Grid row)
    {
        if (row.ColumnDefinitions.Count != header.ColumnDefinitions.Count) return;
        for (int i = 0; i < row.ColumnDefinitions.Count; i++)
            row.ColumnDefinitions[i].Width = header.ColumnDefinitions[i].Width;
    }

    /// <summary>A shown row takes the header's widths; the list recycles rows, so only the shown ones are kept.</summary>
    void OnRowAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is not Grid row || !_rows.Add(row)) return;
        if (ColumnSets.FirstOrDefault(s => row.Classes.Contains(s.RowClass)).Header is { } header)
        {
            CopyWidths(header, row);
            if (!double.IsNaN(header.Width)) row.Width = header.Width;
        }
    }

    void OnRowDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is Grid row) _rows.Remove(row);
    }

    /// <summary>The search runs once the typing pauses, not on every key: each search re-reads the user's file and
    /// rebuilds the whole list. Enter runs it at once.</summary>
    static readonly TimeSpan SearchPause = TimeSpan.FromMilliseconds(250);
    int _typed;   // a newer key cancels the wait of an older one

    void OnSearchTyped(object? sender, TextChangedEventArgs e)
    {
        var typed = ++_typed;
        if (Vm is not { } vm || (SearchBox.Text ?? "") == vm.SearchText) return;
        // a posted job rather than a DispatcherTimer, so the headless tests' RunJobs sees it too
        _ = Task.Delay(SearchPause).ContinueWith(_ => Dispatcher.UIThread.Post(() =>
        {
            if (typed == _typed) RunSearch();
        }), TaskScheduler.Default);
    }

    void RunSearch()
    {
        _typed++;
        if (Vm is { } vm && IsVisible) vm.SearchText = SearchBox.Text ?? "";
    }

    /// <summary>The divider between the list and the selected entry's values (GRT's WinMoverH prefs): kept per table
    /// for the next window, as the two sides' shares. The projectile window has no drawing or picture on the right,
    /// only the values, so its list starts wider.</summary>
    void SetUpSplit(string table)
    {
        var (list, values) = SplitPrefs(table) ?? (table == "projectile" ? (7.0, 3.0) : (3.0, 2.0));
        Split.ColumnDefinitions[0].Width = new GridLength(list, GridUnitType.Star);
        Split.ColumnDefinitions[2].Width = new GridLength(values, GridUnitType.Star);
    }

    static string SplitKey(string table) => table + ".split";

    static (double List, double Values)? SplitPrefs(string table)
    {
        if (DbColumnPrefs.Get(SplitKey(table)) is not { } saved) return null;
        var parts = GridLength.ParseLengths(saved).ToList();
        return parts is [{ IsStar: true, Value: > 0 } list, { IsStar: true, Value: > 0 } values] ? (list.Value, values.Value) : null;
    }

    /// <summary>A drag on the divider is kept for this table's next window.</summary>
    void KeepSplit()
    {
        var (list, values) = (Split.ColumnDefinitions[0].ActualWidth, Split.ColumnDefinitions[2].ActualWidth);
        if (Vm is not { } vm || list <= 0 || values <= 0) return;
        DbColumnPrefs.Set(SplitKey(vm.Table), string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{Math.Round(list)}*,{Math.Round(values)}*"));
    }

    /// <summary>The list stops following the user's file once the window is gone.</summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _typed++;
        if (_vm == null) return;
        _vm.DesignRequested -= OnDesignRequested;
        _vm.Detach();
        _vm.PropertyChanged -= OnPickerChanged;
    }

    /// <summary>Kolbe's model in use: the vivacity chart draws Kolbe's curve (BNP1).</summary>
    void OnPickerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DbPickerViewModel.ChartPowder)) PropellantChart.Bnp1 = _vm?.ChartPowder;
    }

    /// <summary>Shows a caliber's datasheet (downloaded once into the cache, then opened, as Load Data ▸ Show caliber
    /// datasheet); tests swap it out.</summary>
    public Func<CaliberInfo, Task> OpenDatasheet { get; set; }

    DbPickerViewModel? Vm => DataContext as DbPickerViewModel;

    /// <summary>The picker opens at the load's current entry, scrolled into view. the
    /// cursor sits in the search field, however the window was opened. Except when a filled load
    /// section found its entry or similar ones; then, as before, that entry (or the first similar one) is selected and
    /// has the focus.</summary>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        var sel = Vm?.SelectedRow;
        if (sel != null)
        {
            List.ScrollIntoView(sel);
            List.UpdateLayout();
        }
        if (Vm is not { IsPicker: true, OpensAtMatch: true }) { FocusSearch(); return; }
        if (sel == null && Vm.Rows.FirstOrDefault(r => !r.IsMaker) is { } first)
        {
            // Show similar: the first similar entry is selected as a direct match is, so Down goes on to the second
            Vm.SelectedRow = sel = first;
            List.ScrollIntoView(first);
            List.UpdateLayout();
        }
        if (sel != null && List.ContainerFromItem(sel) is Control row) row.Focus(NavigationMethod.Directional);
        else FocusSearch();
    }

    /// <summary>Puts the cursor in the search field, its text selected so typing replaces it.</summary>
    public void FocusSearch()
    {
        SearchBox.Focus(NavigationMethod.Tab);
        SearchBox.SelectAll();
    }

    /// <summary>Ctrl+click (Cmd on a Mac), Shift+click and Shift+Up/Down select several rows.</summary>
    void OnRowsSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (Vm is { } vm) vm.SelectedRows = List.SelectedItems?.OfType<PickerRow>().ToList() ?? [];
    }

    /// <summary>A click on a maker opens or closes it. A double click is one click and one double tap, so it
    /// opens the maker once too; a double tap on an item chooses it. With Ctrl, Cmd or Shift held a click only
    /// selects: opening a maker rebuilds the list, which would drop the selection.</summary>
    void OnTapped(object? sender, TappedEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None) return;
        if ((e.Source as Control)?.DataContext is PickerRow { IsMaker: true } row) Toggle(row);
    }

    /// <summary>On a selected maker: Enter or Space opens or closes it, Right opens it, Left closes it.</summary>
    void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || Vm is not { IsMulti: false, SelectedRow: { IsMaker: true } row }) return;
        var toggle = e.Key switch
        {
            Key.Enter or Key.Space => true,
            Key.Right => !row.IsExpanded,
            Key.Left => row.IsExpanded,
            _ => false,
        };
        if (!toggle) return;
        Toggle(row);
        e.Handled = true;
    }

    /// <summary>Toggling rebuilds the list, which drops the focused row; give the focus back to the maker's
    /// new row so the arrow keys carry on from it.</summary>
    void Toggle(PickerRow row)
    {
        if (Vm is not { } vm) return;
        vm.Toggle(row);
        List.UpdateLayout();
        if (vm.SelectedRow is { } sel) (List.ContainerFromItem(sel) as Control)?.Focus(NavigationMethod.Directional);
    }

    void OnChoose(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || e is TappedEventArgs { KeyModifiers: not KeyModifiers.None }) return;   // quick Ctrl+clicks only select
        if (vm.IsStandalone) vm.Open();
        else if (vm is { CanChoose: true, Selected: { } item }) Close(item);
    }

    void OnHelp(object? sender, TappedEventArgs e) => Help.Open(Help.Topic(this));

    async void OnDatasheet(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PickerRow { Item.Info: { HasDatasheet: true } info })
            await HandlerGuard.RunAsync(this, () => OpenDatasheet(info));   // a failure is shown, it never ends the app
    }

    /// <summary>A propellant row's picture icon opens its .jpg in the system viewer.</summary>
    async void OnPicture(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PickerRow { HasPicture: true } row && _vm is { } vm)
            await HandlerGuard.RunAsync(this, () => vm.OpenPictureAsync(row));
    }

    /// <summary>A double click on the datasheet or picture button opens it; it doesn't choose the entry.</summary>
    void OnDatasheetDoubleTapped(object? sender, TappedEventArgs e) => e.Handled = true;

    void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

    /// <summary>A clicked propellant picture opens in the system viewer, as GRT's.</summary>
    void OnPhotoTapped(object? sender, TappedEventArgs e)
    {
        if (_vm?.Details?.Photos is { } p && p.ShowCommand.CanExecute(null)) p.ShowCommand.Execute(null);
    }

    /// <summary>A clicked chamber dimension selects its value row (the designer's link).</summary>
    internal void OnDimensionClicked(object? sender, string column)
    {
        if (_vm?.SelectColumn(column) is not { } row) return;
        Dispatcher.UIThread.Post(() => this.FindControl<ListBox>("DetailList")?.ContainerFromItem(row)?.BringIntoView(),
            DispatcherPriority.Loaded);
    }

    /// <summary>A caliber goes to the Cartridge Designer: the modal picker closes first without a pick; the database
    /// window stays open (it follows the designer's saves).</summary>
    void OnDesignRequested(DbItem? item)
    {
        if (Vm?.DesignCaliber is not { } design) return;
        if (Vm.IsStandalone)
        {
            design(item);
            return;
        }
        Close(null);
        Dispatcher.UIThread.Post(() => design(item));
    }
}
