// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia;
using Grt.App.ViewModels;
using ScottPlot;
using ScottPlot.Plottables;

namespace Grt.App.Views;

/// <summary>ScottPlot needs imperative drawing: redraws when the document's Curves change. Pressure on the
/// left axis, velocity on the right; ladder steps thin, the load thick. Built-in drag zoom/pan (the wheel
/// scrolls the results column instead); a crosshair snaps to the load's pressure or velocity curve, whichever is
/// nearer the pointer, with an
/// velocity/pressure/energy/time/travel readout; a click
/// shows the next ladder charge. Fixed GRT-dark colors; Pmax lines and the engine's markers from the view model,
/// labeled in plain text as GRT does, and no legend (GRT has none).</summary>
public partial class ChartView : UserControl
{
    IChartSource? _vm;
    readonly ChartPainter _painter;
    bool _print;

    Crosshair? _cross => _painter.Cross;

    /// <summary>Paper: the light palette, and no p/x button or readout (set before the chart is shown).</summary>
    public bool Print
    {
        get => _print;
        set
        {
            if (_print == value) return;
            _print = value;
            Toolbar.IsVisible = !value;
            Restyle();
        }
    }

    /// <summary>The p/x button and readout; a picture of the chart (File ▸ Export results-diagram) has none.</summary>
    public bool ShowToolbar { get => Toolbar.IsVisible; set => Toolbar.IsVisible = value; }

    /// <summary>The hover crosshair and readout; off for the chart inside the report, a picture of the chart as in
    /// Gordon's Reloading Tool, where a crosshair stayed frozen on the page.</summary>
    public bool Hover { get; set; } = true;

    public ChartView()
    {
        InitializeComponent();
        _painter = new ChartPainter(Plot.Plot);
        AxisToggle.IsCheckedChanged += (_, _) =>
        {
            if (_vm == null) return;
            _vm.Axis = AxisToggle.IsChecked == true ? ChartAxis.Time : ChartAxis.Travel;
            AxisToggle.Content = AxisToggle.IsChecked == true ? "p/t" : "p/x";
        };
        // The results column scrolls with the wheel; zooming here too zoomed the chart whenever scrolling
        // brought it under the pointer. Drag-zoom and pan stay.
        Plot.UserInputProcessor.RemoveAll<ScottPlot.Interactivity.UserActionResponses.MouseWheelZoom>();
        // ScottPlot 5.1 marks every wheel event handled even with no wheel action left, so pass it on to the column.
        Plot.AddHandler(PointerWheelChangedEvent, (_, e) => e.Handled = false, RoutingStrategies.Bubble, handledEventsToo: true);
        // Quick clicks through the ladder must not open ScottPlot's benchmark overlay.
        Plot.UserInputProcessor.RemoveAll<ScottPlot.Interactivity.UserActionResponses.DoubleClickBenchmark>();
        Plot.PointerMoved += OnPointerMoved;
        Plot.PointerExited += (_, _) => HideReadout();
        // A left click (not a drag, which pans) shows the next ladder charge. ScottPlot handles the events.
        Plot.AddHandler(PointerPressedEvent, OnPlotPressed, handledEventsToo: true);
        Plot.AddHandler(PointerReleasedEvent, OnPlotReleased, handledEventsToo: true);
        Plot.SizeChanged += (_, e) =>
        {
            if (!_painter.HasLabels || e.PreviousSize == e.NewSize) return;
            _painter.PlaceLabels(Plot.Bounds.Width, Plot.Bounds.Height);
            Plot.Refresh();
        };
        DataContextChanged += (_, _) =>
        {
            if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
            _vm = DataContext as IChartSource;
            AxisToggle.IsChecked = _vm?.Axis == ChartAxis.Time;
            if (_vm != null && _attached) _vm.PropertyChanged += OnVmChanged;
            // drawn even detached: a picture's chart (File ▸ Save the results chart as an image) is rendered without
            // ever joining a visual tree; the attach redraws only if the look changed meanwhile
            Redraw();
        };
    }

    bool _attached;

    // Listen to the view model only while in the tree: a chart the report page discards must not stay
    // subscribed to the long-lived document.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        ViewLook.Current.PropertyChanged += OnLookChanged;
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.PropertyChanged += OnVmChanged;
        }
        Restyle();   // may have changed while detached
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        _drawn = null;   // unsubscribed from here on: the next attach redraws whatever changed meanwhile
        ViewLook.Current.PropertyChanged -= OnLookChanged;
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IChartSource.Curves)) Redraw();
        else if (e.PropertyName == nameof(IChartSource.Axis)) AxisToggle.IsChecked = _vm?.Axis == ChartAxis.Time;   // View ▸ Results & diagram
    }

    void OnLookChanged(object? sender, PropertyChangedEventArgs e) => Restyle();

    /// <summary>View ▸ Colors, Appearance's preset (paper: always the light palette; the OS theme does not matter)
    /// and View ▸ Text and Toolbar size's diagram text.</summary>
    void Restyle()
    {
        var colors = Print ? ChartPainter.Light : ChartPainter.PaletteFor(ViewLook.Current.Colours);
        var scale = ViewLook.Current.Sizes.Diagram;
        if (_drawn is { } d && ReferenceEquals(d.Source, _vm) && ReferenceEquals(d.Curves, _vm?.Curves)
            && d.Colors == colors && d.Scale == scale) return;
        _painter.Colors = colors;
        _painter.TextScale = scale;
        Redraw();
    }

    /// <summary>What the plot shows now: its source, the curves it had (a new list each compute, possibly made while
    /// the chart was detached and not listening) and the look; an attach with none of them changed draws nothing.</summary>
    (IChartSource? Source, object? Curves, ChartPainter.Palette Colors, double Scale)? _drawn;

    /// <summary>The painter, for tests.</summary>
    internal ChartPainter Painter => _painter;

    void Redraw()
    {
        _painter.Draw(_vm, Plot.Bounds.Width, Plot.Bounds.Height);
        _drawn = (_vm, _vm?.Curves, _painter.Colors, _painter.TextScale);
        Plot.Refresh();
    }

    /// <summary>A font that has every character of <paramref name="label"/>: the plot's text has no font fallback,
    /// so GRT's round/square hole symbols ("◉", "▣") would show as a box in the default font.</summary>
    public static string LabelFont(string label) => ScottPlot.Fonts.Detect(label);

    /// <summary>Row per label so that no two marker labels on a row overlap (ResultsChartLayout.LabelRows).</summary>
    public static int[] LabelRows(IReadOnlyList<(double X, string Label)> marks, double xMin, double xMax, double widthPx) =>
        ResultsChartLayout.LabelRows(marks, xMin, xMax, widthPx);

    /// <summary>Per band: whether its label goes below its line (ResultsChartLayout.BandLabelsBelow).</summary>
    public static bool[] BandLabelsBelow(IReadOnlyList<double> pressures, double yMin, double yMax, double heightPx) =>
        ResultsChartLayout.BandLabelsBelow(pressures, yMin, yMax, heightPx);

    void HideReadout()
    {
        if (_cross == null || !_cross.IsVisible) return;
        _cross.IsVisible = false;
        Readout.Text = "";
        Plot.Refresh();
    }

    Point? _pressedAt;

    void OnPlotPressed(object? sender, PointerPressedEventArgs e) =>
        _pressedAt = e.GetCurrentPoint(Plot).Properties.IsLeftButtonPressed ? e.GetPosition(Plot) : null;

    void OnPlotReleased(object? sender, PointerReleasedEventArgs e)
    {
        var at = _pressedAt;
        _pressedAt = null;
        if (at is not { } p || e.InitialPressMouseButton != MouseButton.Left || _print) return;
        var d = e.GetPosition(Plot) - p;
        if (Math.Abs(d.X) <= 4 && Math.Abs(d.Y) <= 4) _vm?.NextLadderRow();
    }

    void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_cross == null || _vm == null) return;
        if (!Hover) { HideReadout(); return; }
        var main = _vm.Curves.LastOrDefault(c => c.IsMain);
        var pos = e.GetPosition(Plot);
        var x = Plot.Plot.GetCoordinates(new Pixel((float)pos.X, (float)pos.Y)).X;
        var r = main == null ? null : ChartSeries.ReadoutAt(main, x, _vm.Units, _vm.Axis);
        if (r == null) { HideReadout(); return; }
        // ride the curve nearer the pointer: velocity on the right axis, else pressure on the left
        var axes = Plot.Plot.Axes;
        float py = Plot.Plot.GetPixel(new Coordinates(r.X, r.Pressure), axes.Bottom, axes.Left).Y;
        float vy = Plot.Plot.GetPixel(new Coordinates(r.X, r.Velocity), axes.Bottom, axes.Right).Y;
        bool velocity = Math.Abs(pos.Y - vy) < Math.Abs(pos.Y - py);
        var yAxis = velocity ? axes.Right : axes.Left;
        var at = new Coordinates(r.X, velocity ? r.Velocity : r.Pressure);
        // the crosshair already there (the pointer moved up or down the same pixel column): no new render
        if (_cross.IsVisible && _cross.Axes.YAxis == yAxis && _cross.Position == at && Readout.Text == r.Text) return;
        _cross.Axes.YAxis = yAxis;
        _cross.IsVisible = true;
        _cross.Position = at;
        Readout.Text = r.Text;
        Plot.Refresh();   // queues one InvalidateVisual: moves within a frame share its render
    }
}
