// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Grt.App.ViewModels;
using ScottPlot;
using ScottPlot.Avalonia;
using ScottPlot.Plottables;

namespace Grt.App.Views;

/// <summary>Kolbe's black powder model in its own window (BNP1): pressure over time, pressure over travel and velocity
/// over travel, drawn from the calculator's run and redrawn as its inputs change. The results diagram's colors and
/// diagram text size; drag zoom and pan, no wheel zoom; the pointer shows the same step on all three graphs with a
/// t x v p readout. Modeless and resizable, owned by the calculator; F1 opens doku:bpcalculator.</summary>
public partial class BlackPowderGraphsWindow : Window
{
    BlackPowderViewModel? _vm;
    BlackPowderGraphs? _graphs;
    readonly AvaPlot[] _plots;
    readonly Crosshair?[] _cross = new Crosshair?[3];
    readonly float _tickFont, _labelFont;

    public BlackPowderGraphsWindow()
    {
        InitializeComponent();
        _plots = [PressureTime, PressureTravel, VelocityTravel];
        _tickFont = PressureTime.Plot.Axes.Bottom.TickLabelStyle.FontSize;
        _labelFont = PressureTime.Plot.Axes.Bottom.Label.FontSize;
        foreach (var p in _plots)
        {
            p.UserInputProcessor.RemoveAll<ScottPlot.Interactivity.UserActionResponses.MouseWheelZoom>();
            p.UserInputProcessor.RemoveAll<ScottPlot.Interactivity.UserActionResponses.DoubleClickBenchmark>();
            p.PointerMoved += OnPointerMoved;
            p.PointerExited += (_, _) => ShowStep(-1);
        }
        DataContextChanged += (_, _) =>
        {
            if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
            _vm = DataContext as BlackPowderViewModel;
            if (_vm != null) _vm.PropertyChanged += OnVmChanged;
            Redraw();
        };
        ViewLook.Current.PropertyChanged += OnLookChanged;
        Closed += (_, _) =>
        {
            ViewLook.Current.PropertyChanged -= OnLookChanged;
            if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        };
        Activated += (_, _) => Redraw();   // View ▸ Metric / Imperial may have changed in the main window
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) { e.Handled = true; Close(); }
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BlackPowderViewModel.KolbeTrace)) Redraw();
    }

    void OnLookChanged(object? sender, PropertyChangedEventArgs e) => Redraw();

    /// <summary>The graphs' data, for tests.</summary>
    internal BlackPowderGraphs? Graphs => _graphs;

    void Redraw()
    {
        _graphs = _vm?.KolbeTrace is { } trace ? new BlackPowderGraphs(trace, _vm.Units()) : null;
        var c = ChartPainter.PaletteFor(ViewLook.Current.Colours);
        var g = _graphs;
        Draw(0, g?.TimeMs, g?.Pressure, g?.TimeLabel, g?.PressureLabel, c.PressureColor, c);
        Draw(1, g?.Travel, g?.Pressure, g?.TravelLabel, g?.PressureLabel, c.PressureColor, c);
        Draw(2, g?.Travel, g?.Velocity, g?.TravelLabel, g?.VelocityLabel, c.VelocityColor, c);
        Readout.Text = "";
    }

    void Draw(int i, double[]? xs, double[]? ys, string? xLabel, string? yLabel, Color line, ChartPainter.Palette c)
    {
        var plot = _plots[i].Plot;
        double scale = ViewLook.Current.Sizes.Diagram;
        lock (plot.Sync)
        {
            plot.Clear();
            plot.HideLegend();
            _cross[i] = null;
            plot.FigureBackground.Color = c.FigureBg;
            plot.DataBackground.Color = c.DataBg;
            plot.Axes.Color(c.Fg);
            plot.Axes.Left.Label.ForeColor = line;
            plot.Grid.MajorLineColor = c.GridLine;
            foreach (var axis in new IAxis[] { plot.Axes.Bottom, plot.Axes.Left })
            {
                axis.TickLabelStyle.FontSize = (float)(_tickFont * scale);
                axis.Label.FontSize = (float)(_labelFont * scale);
            }
            if (plot.Axes.Left is ScottPlot.AxisPanels.YAxisBase y)
                y.PaddingOutsideAxisLabels = new PixelPadding((float)(_labelFont * scale / 2 + 3));
            plot.Axes.Bottom.Label.Text = xLabel ?? "";
            plot.Axes.Left.Label.Text = yLabel ?? "";
            if (xs is { Length: > 0 } && ys != null)
            {
                var s = plot.Add.Scatter(xs, ys);
                s.MarkerSize = 0;
                s.LineWidth = 2;
                s.Color = line;
                var cross = _cross[i] = plot.Add.Crosshair(0, 0);
                cross.IsVisible = false;
                cross.LineColor = c.Fg.WithAlpha(.6);
                // from zero, as the results diagram: the graph starts at ignition and at rest
                plot.Axes.SetLimitsX(0, xs.Max());
                plot.Axes.SetLimitsY(0, ys.Max() * 1.05);
            }
        }
        _plots[i].Refresh();
    }

    void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_graphs is not { } g || sender is not AvaPlot plot) return;
        var pos = e.GetPosition(plot);
        double x = plot.Plot.GetCoordinates(new Pixel((float)pos.X, (float)pos.Y)).X;
        ShowStep(BlackPowderGraphs.Nearest(plot == PressureTime ? g.TimeMs : g.Travel, x));
    }

    /// <summary>The crosshairs and the readout at step <paramref name="i"/> of the run; -1 hides them.</summary>
    void ShowStep(int i)
    {
        if (_graphs is not { } g) return;
        (double X, double Y)[] at = i < 0 ? [] : [(g.TimeMs[i], g.Pressure[i]), (g.Travel[i], g.Pressure[i]), (g.Travel[i], g.Velocity[i])];
        for (int k = 0; k < 3; k++)
        {
            if (_cross[k] is not { } cross) continue;
            lock (_plots[k].Plot.Sync)
            {
                cross.IsVisible = i >= 0;
                if (i >= 0) cross.Position = new Coordinates(at[k].X, at[k].Y);
            }
            _plots[k].Refresh();
        }
        Readout.Text = i < 0 ? "" : g.Readout(i);
    }
}
