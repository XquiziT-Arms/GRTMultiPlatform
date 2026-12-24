// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.ComponentModel;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

public partial class DocumentView : UserControl
{
    public DocumentView()
    {
        InitializeComponent();
        Drawing.ZoomRequested += (_, _) => (TopLevel.GetTopLevel(this) as MainWindow)?.OpenCartridgeDrawing();
        Drawing.ExportRequested += (_, _) =>
            ((TopLevel.GetTopLevel(this) as MainWindow)?.DataContext as MainWindowViewModel)?.ExportDrawingCommand.Execute(null);
        AddHandler(PointerMovedEvent, OnPointerMovedTunnel, RoutingStrategies.Tunnel, handledEventsToo: true);
        InfoBar.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && !InfoBar.IsVisible) ClearInfo(); };
        DetachedFromVisualTree += (_, _) => ClearInfo();
        // the tab's view stays while another tab is shown (DocumentHost): its line is blank when it comes back
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && !IsVisible) ClearInfo(); };
        AddHandler(Thumb.DragCompletedEvent, OnSplitDragged);
        ApplyPanels(Panels.ExpertLayout, PaneSplits.Default);
    }

    DocumentViewModel? _vm;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as DocumentViewModel;
        if (_vm is null) return;
        _vm.PropertyChanged += OnVmChanged;
        ApplyPanels(_vm.Panels, _vm.Splits);
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentViewModel.Panels) or nameof(DocumentViewModel.Splits) && _vm is not null)
            ApplyPanels(_vm.Panels, _vm.Splits);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ViewLook.Current.PropertyChanged += OnLookChanged;
        if (_appliedGui != ViewLook.Current.Sizes.Gui) ReapplyPanels();   // changed while detached
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ViewLook.Current.PropertyChanged -= OnLookChanged;
    }

    /// <summary>View ▸ Size of text and toolbar: the panels' smallest widths follow the text.</summary>
    void OnLookChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewLook.Sizes)) ReapplyPanels();
    }

    void ReapplyPanels() => ApplyPanels(_vm?.Panels ?? Panels.ExpertLayout, _vm?.Splits ?? PaneSplits.Default);

    /// <summary>The text factor the columns' smallest widths were made with.</summary>
    double _appliedGui = 1;

    /// <summary>A splitter let go: the shown panels' sizes become the mode's splits, for every tab and window (GRT keeps
    /// its arrangement's widths and heights).</summary>
    void OnSplitDragged(object? sender, VectorEventArgs e)
    {
        if (_vm is null) return;
        var s = _vm.Splits;
        if (e.Source is Thumb { Name: "ValueSplit" } line && line.FindAncestorOfType<PropertyGrid>() is { } list)
        {
            var w = list.ValueWidth / ViewLook.Current.Sizes.Gui;   // kept at 100 % text size
            var dragged = list == CompactGrid ? s with { CompactValue = w } : list == LeftGrid ? s with { CaliberValue = w }
                : list == ProjectileGrid ? s with { ProjectileValue = w } : list == PropellantGrid ? s with { PropellantValue = w } : s;
            (TopLevel.GetTopLevel(this)?.DataContext as MainWindowViewModel)?.KeepSplits(PaneSplits.Checked(dragged));
            return;
        }
        if (e.Source is not GridSplitter) return;
        double[] cols = [s.Compact, s.Left, s.Middle, s.Results];
        Control[] panels = [CompactGrid, LeftColumn, MiddleColumn, ResultsColumn];
        var shown = Enumerable.Range(0, 4).Where(i => panels[i].IsVisible).ToArray();
        var sized = PaneSplits.Rescale(shown.Select(i => cols[i]).ToArray(), shown.Select(i => panels[i].Bounds.Width).ToArray());
        for (int k = 0; k < shown.Length; k++) cols[shown[k]] = sized[k];
        var (lt, lb) = Rows(LeftGrid, DrawingPane, s.LeftTop, s.LeftBottom);
        var (mt, mb) = Rows(ProjectileGrid, PropellantGrid, s.MiddleTop, s.MiddleBottom);
        var kept = PaneSplits.Checked(s with
        {
            Compact = cols[0], Left = cols[1], Middle = cols[2], Results = cols[3],
            LeftTop = lt, LeftBottom = lb, MiddleTop = mt, MiddleBottom = mb,
        });
        (TopLevel.GetTopLevel(this)?.DataContext as MainWindowViewModel)?.KeepSplits(kept);
    }

    /// <summary>Two stacked panels' new weights; one alone keeps the old ones.</summary>
    static (double Top, double Bottom) Rows(Control top, Control bottom, double oldTop, double oldBottom)
    {
        if (!top.IsVisible || !bottom.IsVisible) return (oldTop, oldBottom);
        var w = PaneSplits.Rescale([oldTop, oldBottom], [top.Bounds.Height, bottom.Bounds.Height]);
        return (w[0], w[1]);
    }

    /// <summary>The splitters between the panel cards are their gutters.</summary>
    const double Gutter = 6;

    /// <summary>View ▸ Show property fields ▸: the shown panels get columns left to right with a splitter between
    /// each pair (GRT's widths were compact 44, caliber 21, projectile 23, results 56; narrow value column
    /// gives the results 60: compact 40, caliber 20, projectile 20); a column with one of its two
    /// panels hidden gives the other its whole height. The widths and heights are the mode's splits (PaneSplits).
    /// The smallest widths grow with View ▸ Size of text: the value and unit columns do (AppLook), so at 150 % a
    /// 240 px panel would leave the label column nothing.</summary>
    void ApplyPanels(Panels shown, PaneSplits sizes)
    {
        var gui = _appliedGui = ViewLook.Current.Sizes.Gui;
        CompactGrid.ValueWidth = sizes.CompactValue * gui;   // 0: the theme's width
        LeftGrid.ValueWidth = sizes.CaliberValue * gui;
        ProjectileGrid.ValueWidth = sizes.ProjectileValue * gui;
        PropellantGrid.ValueWidth = sizes.PropellantValue * gui;
        bool caliber = shown.HasFlag(Panels.Caliber), drawing = shown.HasFlag(Panels.Drawing);
        bool projectile = shown.HasFlag(Panels.Projectile), propellant = shown.HasFlag(Panels.Propellant);
        Stack(LeftColumn, LeftGrid, LeftSplit, DrawingPane, caliber, drawing, sizes.LeftTop, sizes.LeftBottom);
        Stack(MiddleColumn, ProjectileGrid, MiddleSplit, PropellantGrid, projectile, propellant, sizes.MiddleTop, sizes.MiddleBottom);
        var all = new (Control Panel, bool Shown, double Star)[]
        {
            (CompactGrid, shown.HasFlag(Panels.Compact), sizes.Compact), (LeftColumn, caliber || drawing, sizes.Left),
            (MiddleColumn, projectile || propellant, sizes.Middle), (ResultsColumn, shown.HasFlag(Panels.Results), sizes.Results),
        };
        var slots = sizes.Order().Select(i => all[i]);   // View ▸ Results & diagram ▸ Column: each column keeps its own width
        var splits = new[] { Split1, Split2, Split3 };
        var columns = new ColumnDefinitions();
        int s = 0;
        foreach (var (panel, on, star) in slots)
        {
            panel.IsVisible = on;
            if (!on) { Grid.SetColumn(panel, 0); continue; }   // a column past the new count crashes the Grid
            if (columns.Count > 0)
            {
                Grid.SetColumn(splits[s], columns.Count);
                splits[s++].IsVisible = true;
                columns.Add(new ColumnDefinition(Gutter, GridUnitType.Pixel));
            }
            Grid.SetColumn(panel, columns.Count);
            columns.Add(new ColumnDefinition(star, GridUnitType.Star) { MinWidth = (panel == ResultsColumn ? 420 : 240) * gui });
        }
        for (; s < splits.Length; s++)
        {
            splits[s].IsVisible = false;
            Grid.SetColumn(splits[s], 0);
        }
        PanelGrid.ColumnDefinitions = columns;
        _panelsMinWidth = columns.Sum(c => c.Width.IsAbsolute ? c.Width.Value : c.MinWidth);
        FitPanels();
    }

    /// <summary>The shown panels' smallest widths with their gutters (ApplyPanels).</summary>
    double _panelsMinWidth;

    void OnPanelScrollSizeChanged(object? sender, SizeChangedEventArgs e) => FitPanels();

    /// <summary>The panels fill the window; a window narrower than their smallest widths scrolls
    /// sideways (PanelScroll) instead of cutting the results off.</summary>
    void FitPanels()
    {
        var room = PanelScroll.Bounds.Width - PanelGrid.Margin.Left - PanelGrid.Margin.Right;
        if (room > 0) PanelGrid.Width = Math.Max(room, _panelsMinWidth);
    }

    /// <summary>Two panels over each other in one column; one alone takes the column's height.</summary>
    static void Stack(Grid column, Control top, Control split, Control bottom, bool topOn, bool bottomOn,
        double topStar, double bottomStar)
    {
        top.IsVisible = topOn;
        bottom.IsVisible = bottomOn;
        split.IsVisible = topOn && bottomOn;
        column.RowDefinitions[0].Height = topOn ? new GridLength(topStar, GridUnitType.Star) : new GridLength(0);
        column.RowDefinitions[1].Height = topOn && bottomOn ? new GridLength(Gutter) : new GridLength(0);
        column.RowDefinitions[2].Height = bottomOn ? new GridLength(bottomStar, GridUnitType.Star) : new GridLength(0);
    }

    /// <summary>How long the mouse must rest on a row's name or value before its help shows.</summary>
    internal static TimeSpan InfoSettle { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Counts the mouse's moves to a new row; a rest timed for an older move is dropped.</summary>
    int _infoMove;
    object? _infoRow, _pendingRow;
    string? _pendingInfo;

    /// <summary>GRT's info line follows the mouse: a property row's help while over it, blank elsewhere. The help shows
    /// only once the mouse has rested on the row for InfoSettle; going to another row clears the line at once, moving
    /// within the shown row keeps it. Nothing while View ▸ Inspector is off.</summary>
    void OnPointerMovedTunnel(object? sender, PointerEventArgs e)
    {
        var row = (e.Source as StyledElement)?.DataContext;
        var info = InfoBar.IsVisible ? row switch
        {
            FieldViewModel f => f.Info,
            InfoRow i => i.Info,
            _ => null,
        } : null;
        if (string.IsNullOrEmpty(info)) { ClearInfo(); return; }
        if (ReferenceEquals(row, _infoRow) && InfoLine.Text == info) return;
        InfoLine.Text = null;
        _infoRow = null;
        (_pendingRow, _pendingInfo) = (row, info);
        var move = ++_infoMove;
        // a posted job rather than a DispatcherTimer, so the headless tests' RunJobs sees it too
        _ = Task.Delay(InfoSettle).ContinueWith(_ => Dispatcher.UIThread.Post(() =>
        {
            if (move == _infoMove) (_infoRow, InfoLine.Text) = (_pendingRow, _pendingInfo);
        }), TaskScheduler.Default);
    }

    void ClearInfo()
    {
        _infoMove++;
        (_infoRow, _pendingRow, _pendingInfo, InfoLine.Text) = (null, null, null, null);
    }

    void OnPathDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is DocumentViewModel { Document.Path: { } path }) LoadFolder.Show(path);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ClearInfo();
    }
}
