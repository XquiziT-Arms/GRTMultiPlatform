// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using ScottPlot;
using ScottPlot.Plottables;

namespace Grt.App.Views;

/// <summary>GRT's results diagram on a ScottPlot plot: the on-screen chart (ChartView) and the PNG pictures (powder
/// search's results diagram) draw the same way. Pressure on the left axis, velocity on the right, energy on a second
/// right axis; ladder steps thin, the main curve thick; Pmax lines and the engine's markers labeled in plain text
/// as GRT does, and no legend (GRT has none).</summary>
public sealed class ChartPainter
{
    /// <summary>The chart's colors: the dark preset's on screen, and the light preset's for paper (white, dark axes
    /// and text, red/blue/teal curves).</summary>
    public sealed record Palette(Color BandText, Color FigureBg, Color DataBg, Color GridLine, Color Fg, Color Derived,
        Color Danger, Color PressureColor, Color VelocityColor, Color EnergyColor,
        Color AreaPmax, Color AreaPmax15, Color AreaPmax25);

    /// <summary>The preset key behind each palette color (likely; GRT draws its diagram from these keys).</summary>
    static readonly (string Key, Func<Palette, Color, Palette> Set)[] Keys =
    [
        ("color_diagram_pressure_info", (p, c) => p with { BandText = c }),
        ("color_diagram_bg", (p, c) => p with { FigureBg = c }),
        ("color_diagram_bg_diagram", (p, c) => p with { DataBg = c }),
        ("color_diagram_light_div", (p, c) => p with { GridLine = c }),
        ("color_diagram_text", (p, c) => p with { Fg = c }),
        ("color_diagram_cursor_line", (p, c) => p with { Derived = c }),
        ("color_diagram_text_error", (p, c) => p with { Danger = c }),
        ("color_diagram_pressure", (p, c) => p with { PressureColor = c }),
        ("color_diagram_velocity", (p, c) => p with { VelocityColor = c }),
        ("color_diagram_energy", (p, c) => p with { EnergyColor = c }),
        ("color_diagram_area_pmax", (p, c) => p with { AreaPmax = c }),
        ("color_diagram_area_pmax15", (p, c) => p with { AreaPmax15 = c }),
        ("color_diagram_area_pmax25", (p, c) => p with { AreaPmax25 = c }),
    ];

    public static readonly Palette Dark = Of(PresetColours.DefaultDark);
    public static readonly Palette Light = Of(PresetColours.Default);

    static Palette Of(PresetColours colours) =>
        Keys.Aggregate(new Palette(default, default, default, default, default, default, default, default, default, default,
                default, default, default),
            (p, k) => k.Set(p, Color.FromHex(colours.Hex(k.Key))));

    /// <summary>A preset's chart palette: Light or Dark by the preset, with each color the preset changed from its
    /// standard's taking that color.</summary>
    public static Palette PaletteFor(PresetColours colours)
    {
        var p = colours.Light ? Light : Dark;
        foreach (var (key, set) in Keys)
            if (colours.IsEdited(key)) p = set(p, Color.FromHex(colours.Hex(key)));
        return p;
    }

    readonly Plot _plot;
    readonly IYAxis _energyAxis;
    readonly List<VerticalLine> _markerLines = [];
    readonly List<Text> _markerValues = [];
    readonly List<HorizontalLine> _bandLines = [];
    readonly float _tickFont, _labelFont;

    public ChartPainter(Plot plot)
    {
        _plot = plot;
        _energyAxis = plot.Axes.AddRightAxis();   // once: Clear() keeps axes, so adding per redraw would stack them
        _tickFont = plot.Axes.Bottom.TickLabelStyle.FontSize;
        _labelFont = plot.Axes.Bottom.Label.FontSize;
        ApplyTheme();
        // under the grid and everything on it; once: Clear() keeps the render actions
        var actions = plot.RenderManager.RenderActions;
        actions.Insert(actions.FindIndex(a => a is ScottPlot.Rendering.RenderActions.RenderGridsBelowPlottables), new AreaFill(this));
        // a drag pan/zoom renders without a Draw: keep the marker values (Burnout's) at the plot's top edge
        plot.RenderManager.RenderStarting += (_, _) => PinMarkerValues();
    }

    /// <summary>The source and chart type the axis limits belong to, and the limits AutoScale gave them: a Draw of
    /// the same view the user has zoomed or panned keeps that view.</summary>
    object? _view;
    double[]? _autoLimits;

    double[] Limits() =>
        [_plot.Axes.Bottom.Min, _plot.Axes.Bottom.Max, _plot.Axes.Left.Min, _plot.Axes.Left.Max,
         _plot.Axes.Right.Min, _plot.Axes.Right.Max, _energyAxis.Min, _energyAxis.Max];

    void SetLimits(double[] l)
    {
        _plot.Axes.SetLimitsX(l[0], l[1], _plot.Axes.Bottom);
        _plot.Axes.SetLimitsY(l[2], l[3], _plot.Axes.Left);
        _plot.Axes.SetLimitsY(l[4], l[5], _plot.Axes.Right);
        _plot.Axes.SetLimitsY(l[6], l[7], _energyAxis);
    }

    /// <summary>The pressure zones (ResultsChartLayout.Areas), painted on the data background, so the grid, the Pmax
    /// lines and the curves lie over them. Not a plottable: it takes no part in the axes' autoscale.</summary>
    sealed class AreaFill(ChartPainter painter) : IRenderAction
    {
        public void Render(RenderPack rp)
        {
            if (painter.Layout is not { Areas.Count: > 0 } layout) return;
            var data = rp.DataRect;
            using var paint = new SkiaSharp.SKPaint { Style = SkiaSharp.SKPaintStyle.Fill };
            foreach (var area in layout.Areas)
            {
                float At(double pressure) => Math.Clamp(rp.Plot.Axes.Left.GetPixel(pressure, data), data.Top, data.Bottom);
                float top = area.To is { } to ? At(to) : data.Top, bottom = At(area.From);
                if (!(bottom > top)) continue;
                paint.Color = painter.ColorOf(area.Role, null, 1).ToSKColor();
                rp.Canvas.DrawRect(new SkiaSharp.SKRect(data.Left, top, data.Right, bottom), paint);
            }
        }
    }

    void PinMarkerValues()
    {
        if (_markerValues.Count == 0) return;
        var top = _plot.Axes.Left.Max;
        foreach (var t in _markerValues) t.Location = new Coordinates(t.Location.X, top);
    }

    public Palette Colors { get; set; } = Dark;

    /// <summary>View ▸ Text and Toolbar size's diagram text factor (1 = ScottPlot's sizes); takes effect on the next
    /// Draw.</summary>
    public double TextScale { get; set; } = 1;

    /// <summary>The axes' tick label size in use.</summary>
    public float TickFontSize => _plot.Axes.Bottom.TickLabelStyle.FontSize;

    /// <summary>The crosshair of the last Draw (hidden), or null when nothing was drawn.</summary>
    public Crosshair? Cross { get; private set; }

    public bool HasLabels => _markerLines.Count + _bandLines.Count > 0;

    /// <summary>The marker values drawn under their labels (Burnout's), for tests.</summary>
    public IReadOnlyList<(string Text, double X, double Y)> MarkerValues =>
        _markerValues.Select(t => (t.LabelText, t.Location.X, t.Location.Y)).ToList();

    /// <summary>Redraws from the source (or clears without one). The size is the plot's in pixels, 0 when unknown;
    /// it places the labels.</summary>
    /// <remarks>The chart control renders on Avalonia's render thread under the plot's Sync lock, so every change
    /// to the plot here holds that lock too.</remarks>
    public void Draw(IChartSource? source, double width, double height)
    {
        lock (_plot.Sync) DrawLocked(source, width, height);
    }

    void DrawLocked(IChartSource? source, double width, double height)
    {
        var plot = _plot;
        // A recompute (charge, ladder box, colors) of the same chart keeps a zoom or pan; another load, chart
        // type (p/x, p/t) or unit starts from the whole chart
        object? view = source == null ? null
            : (source, source.Axis, source.XLabel, source.PressureLabel, source.VelocityLabel, source.EnergyLabel);
        double[]? kept = view != null && Equals(view, _view) && _autoLimits is { } auto && !Limits().SequenceEqual(auto)
            ? Limits() : null;
        _view = view;
        plot.Clear();
        plot.HideLegend();   // GRT's chart has none; ScottPlot's is on by default
        plot.Legend.ManualItems.Clear();   // Clear leaves them; the legend's entries are all manual
        Cross = null;
        _markerLines.Clear();
        _markerValues.Clear();
        _bandLines.Clear();
        if (source == null) { ApplyTheme(); Layout = null; return; }
        var layout = ResultsChartLayout.Of(source, width, height, TextScale);
        Layout = layout;
        var c0 = Colors;
        foreach (var l in layout.Lines)
        {
            var s = plot.Add.Scatter(l.X, l.Y);
            s.MarkerSize = 0;
            s.LineWidth = l.Width;
            s.LineColor = ColorOf(l.Role, l.Hex, l.Alpha);
            if (l.Axis == ResultsChartAxis.Velocity) s.Axes.YAxis = plot.Axes.Right;
            else if (l.Axis == ResultsChartAxis.Energy) s.Axes.YAxis = _energyAxis;
            // Compare with GRT: the same hues as the load's lines, dashed; one legend entry "GRT" (the pressure line's)
            if (l.Dashed) s.LinePattern = LinePattern.Dashed;
            if (l.Legend != null)
                plot.Legend.ManualItems.Add(new LegendItem
                {
                    LabelText = l.Legend, LineColor = s.LineColor, LineWidth = l.Width,
                    LinePattern = l.Dashed ? LinePattern.Dashed : LinePattern.Solid, MarkerShape = MarkerShape.None,
                });
            if (l.Smooth) s.Smooth = true;
            // GRT's filled 5×5 squares on the main curve's energy line, about 20 px apart
            if (l.Quantity == "e" && l.Curve == layout.EnergySquaresCurve)
            {
                var m = plot.Add.Markers(layout.EnergySquares.Select(k => l.X[k]).ToArray(), layout.EnergySquares.Select(k => l.Y[k]).ToArray(),
                    MarkerShape.FilledSquare, (float)ResultsChartLayout.SquareSize, c0.EnergyColor);
                m.Axes.YAxis = _energyAxis;
            }
        }
        // BNP1's heat loss under the Compare entry, a line of text without a line sample; "Covolume" under it
        if (layout.Note != null)
            foreach (var line in layout.Note.Split('\n'))
                plot.Legend.ManualItems.Add(new LegendItem { LabelText = line, LineWidth = 0, MarkerShape = MarkerShape.None });
        // GRT's chart has no legend; it appears only for the GRT curves and the heat loss; at the upper right,
        // as at the left it covered the Pmax absolute label
        if (layout.ShowLegend) plot.ShowLegend(Alignment.UpperRight);
        foreach (var b in layout.Bands)
        {
            var h = plot.Add.HorizontalLine(b.Pressure);
            h.LineColor = ColorOf(ResultsChartRole.Danger, null, b.Alpha);
            h.LinePattern = b.Dashed ? LinePattern.Dashed : LinePattern.Solid;
            h.LabelText = b.Label;
            // Plain notes on the line: no box, small, light gray.
            h.LabelBackgroundColor = ScottPlot.Colors.Transparent;
            h.LabelFontColor = c0.BandText;
            h.LabelFontSize = (float)(ResultsChartLayout.BandFont * TextScale);
            h.LabelBold = false;
            h.LabelRotation = 0;   // GRT writes them flat inside the plot, at the left, not along the axis
            h.LabelOffsetX = (float)ResultsChartLayout.BandOffsetX;
            _bandLines.Add(h);
        }
        foreach (var m in layout.Markers)
        {
            var vl = plot.Add.VerticalLine(m.X);
            vl.LineColor = c0.Derived;
            vl.LinePattern = LinePattern.Dotted;
            vl.LabelText = m.Label;
            vl.LabelFontName = ChartView.LabelFont(m.Label);
            vl.LabelOppositeAxis = true;
            vl.LabelBackgroundColor = ScottPlot.Colors.Transparent;
            vl.LabelFontColor = c0.Fg;
            vl.LabelFontSize = (float)(vl.LabelFontSize * TextScale);
            _markerLines.Add(vl);
            if (m.Value is not { } value) continue;
            // The marker's value (Burnout's) under its label, inside the plot's top edge (PlaceLabels)
            var t = plot.Add.Text(value, m.X, 0);
            t.LabelFontName = vl.LabelFontName;
            t.LabelFontColor = c0.Fg;
            t.LabelBackgroundColor = ScottPlot.Colors.Transparent;
            t.LabelBorderColor = ScottPlot.Colors.Transparent;
            t.LabelFontSize = vl.LabelFontSize;
            t.LabelAlignment = Alignment.UpperCenter;
            t.LabelOffsetY = (float)ResultsChartLayout.MarkerValueOffsetY;
            _markerValues.Add(t);
        }
        plot.Axes.Bottom.Label.Text = layout.XLabel;
        plot.Axes.Left.Label.Text = layout.PressureLabel;
        plot.Axes.Right.Label.Text = layout.VelocityLabel;
        _energyAxis.Label.Text = layout.EnergyLabel;
        Cross = plot.Add.Crosshair(0, 0);
        Cross.IsVisible = false;
        if (kept != null) SetLimits(kept);
        else
        {
            plot.Axes.AutoScale();
            // GRT's x axis runs from 0 to the curves' end (ResultsChartLayout.X), not AutoScale's margin
            if (ResultsChartLayout.CurvesEnd(source) is { } end && end > 0 && layout.X is { } x)
                plot.Axes.SetLimitsX(x.Min, x.Max, plot.Axes.Bottom);
            // GRT's y axes start at 0: no negative pressure, velocity or energy labels from AutoScale's margin
            foreach (var (axis, range) in new[] { (plot.Axes.Left, layout.Pressure), (plot.Axes.Right, layout.Velocity), (_energyAxis, layout.Energy) })
                if (range is { Min: 0 } && axis.Min < 0) plot.Axes.SetLimitsY(0, axis.Max, axis);
            // An empty chart (a new load before its data are complete) has nothing to zoom into, and ScottPlot's
            // render gives it its default −10…10 axes, which would look like a zoom to keep: its first curves are fitted
            _autoLimits = layout.HasData ? Limits() : null;
        }
        PlaceLabels(width, height);
        ApplyTheme();
    }

    /// <summary>The layout of the last Draw (null when cleared): what was put on the plot.</summary>
    public ResultsChartLayout? Layout { get; private set; }

    Color ColorOf(ResultsChartRole role, string? hex, double alpha)
    {
        var c = Colors;
        var color = role switch
        {
            ResultsChartRole.Pressure => c.PressureColor,
            ResultsChartRole.Velocity => c.VelocityColor,
            ResultsChartRole.Energy => c.EnergyColor,
            ResultsChartRole.Danger => c.Danger,
            ResultsChartRole.Derived => c.Derived,
            ResultsChartRole.Fg => c.Fg,
            ResultsChartRole.BandText => c.BandText,
            ResultsChartRole.AreaPmax => c.AreaPmax,
            ResultsChartRole.AreaPmax15 => c.AreaPmax15,
            ResultsChartRole.AreaPmax25 => c.AreaPmax25,
            _ => Color.FromHex(hex!),
        };
        return alpha == 1 ? color : color.WithAlpha(alpha);
    }

    /// <summary>Puts each marker label on the first row above the chart where it doesn't overlap a label to its
    /// left, and makes the top margin as tall as the rows used; writes each band label above its line, or below it
    /// when there is no room. Pixel positions are estimated from the size less the axes, so a zoom can still bring
    /// two labels together.</summary>
    public void PlaceLabels(double width, double height)
    {
        lock (_plot.Sync) PlaceLabelsLocked(width, height);
    }

    void PlaceLabelsLocked(double width, double height)
    {
        var limits = _plot.Axes.GetLimits();
        PinMarkerValues();
        var (rows, top) = ResultsChartLayout.MarkerRows(_markerLines.Select(l => (l.X, l.LabelText)).ToList(),
            new ResultsChartRange(limits.Left, limits.Right), width, TextScale);
        var rowPx = ResultsChartLayout.RowPx * TextScale;
        for (int i = 0; i < rows.Length; i++) _markerLines[i].LabelOffsetY = -(float)(rows[i] * rowPx);
        _plot.Axes.Top.MinimumSize = (float)top;
        if (_bandLines.Count == 0) return;
        var below = ResultsChartLayout.BandSides(_bandLines.Select(l => l.Y).ToList(), new ResultsChartRange(limits.Bottom, limits.Top),
            height, _plot.Axes.Top.MinimumSize);
        for (int i = 0; i < below.Length; i++)
        {
            _bandLines[i].ManualLabelAlignment = below[i] ? Alignment.UpperLeft : Alignment.LowerLeft;
            _bandLines[i].LabelOffsetY = (float)(below[i] ? ResultsChartLayout.BandOffsetY : -ResultsChartLayout.BandOffsetY);
        }
    }

    public void ApplyTheme()
    {
        lock (_plot.Sync) ApplyThemeLocked();
    }

    void ApplyThemeLocked()
    {
        var c = Colors;
        _plot.FigureBackground.Color = c.FigureBg;
        _plot.DataBackground.Color = c.DataBg;
        _plot.Axes.Color(c.Fg);
        _plot.Axes.Left.Label.ForeColor = c.PressureColor;
        _plot.Axes.Right.Label.ForeColor = c.VelocityColor;
        _energyAxis.Label.ForeColor = c.EnergyColor;
        _plot.Grid.MajorLineColor = c.GridLine;
        foreach (var axis in new IAxis[] { _plot.Axes.Bottom, _plot.Axes.Left, _plot.Axes.Right, _energyAxis })
        {
            axis.TickLabelStyle.FontSize = (float)(_tickFont * TextScale);
            axis.Label.FontSize = (float)(_labelFont * TextScale);
        }
        // ScottPlot centers a side axis' turned title on its outer padding, so with the 2 px default half the title
        // (more with a bigger diagram text) fell off the chart's edge: the energy title on the right, the
        // pressure one on the left. Half the title's height plus a little keeps it whole at every text size.
        foreach (var axis in new IYAxis[] { _plot.Axes.Left, _plot.Axes.Right, _energyAxis })
            if (axis is ScottPlot.AxisPanels.YAxisBase y)
                y.PaddingOutsideAxisLabels = new PixelPadding((float)(_labelFont * TextScale / 2 + 3));
        if (Cross != null) Cross.LineColor = c.Fg.WithAlpha(.6);
    }

    /// <summary>The diagram's layout at a pixel size with the frame ScottPlot's render gives it there (data area,
    /// ticks, panel widths): what GMP Web paints the same diagram from. Null when the plot can't render here
    /// (no fonts).</summary>
    public static ResultsChartLayout? Measure(IChartSource source, int width, int height, double textScale, Palette? colors = null)
    {
        try
        {
            using var plot = new Plot();
            var painter = new ChartPainter(plot) { TextScale = textScale, Colors = colors ?? Dark };
            painter.Draw(source, width, height);
            return painter.Layout! with { Frame = painter.Render(width, height) };
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>The frame at a pixel size: <see cref="Measure"/>'s.</summary>
    public static ResultsChartFrame? Frame(IChartSource source, int width, int height, double textScale, Palette? colors = null) =>
        Measure(source, width, height, textScale, colors)?.Frame;

    ResultsChartFrame Render(int width, int height)
    {
        lock (_plot.Sync)
        {
            _plot.GetImage(width, height).Dispose();
            var r = _plot.RenderManager.LastRender;
            var d = r.DataRect;
            static List<ResultsChartTick> Ticks(IAxis a) =>
                a.TickGenerator.Ticks.Where(t => t.IsMajor).Select(t => new ResultsChartTick(t.Position, t.Label)).ToList();
            float Size(IPanel p) => r.Layout.PanelSizes.TryGetValue(p, out var s) ? s : 0;
            var marker = new VerticalLine().LabelFontSize * TextScale;
            return new(d.Left, d.Top, d.Right, d.Bottom, Ticks(_plot.Axes.Bottom), Ticks(_plot.Axes.Left), Ticks(_plot.Axes.Right),
                Ticks(_energyAxis), Size(_plot.Axes.Left), Size(_plot.Axes.Right), Size(_energyAxis), Size(_plot.Axes.Bottom),
                _tickFont * TextScale, _labelFont * TextScale, marker);
        }
    }

    /// <summary>The diagram as a PNG of the given pixel size, in the color preset's screen colors.</summary>
    public static byte[] Png(IChartSource source, int width, int height)
    {
        using var plot = new Plot();
        new ChartPainter(plot) { TextScale = ViewLook.Current.Sizes.Diagram, Colors = PaletteFor(ViewLook.Current.Colours) }
            .Draw(source, width, height);
        return plot.GetImageBytes(width, height, ImageFormat.Png);
    }
}
