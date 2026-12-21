// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.Views;

/// <summary>GRT's propellant mini-chart of a load's propellant: PropellantChart lays it
/// out, this paints it in the active color preset's diagram colors (Default on paper), its texts at the diagram text size, and redraws when the propellant changes (a pick, an
/// edit, a Pt/Ba assist, an undo). Powder Calibration gives it a <see cref="Column"/> instead of a load, a gray
/// <see cref="StartColumn"/> curve, and drags its three dots (<see cref="HandleDragged"/>); without a subscriber it
/// takes no mouse input.</summary>
public sealed class PropellantChartView : Control, IPresetColourKeys
{
    /// <summary>The preset keys it draws in, for the Appearance window's pick mode.</summary>
    public IReadOnlyList<string> PresetKeys => DrawnKeys;
    static readonly string[] DrawnKeys =
    [
        "color_diagram_bg_graph", "color_diagram_border_light", "color_diagram_default_div",
        "color_diagram_graph_legend_text", "color_diagram_graph_part1", "color_diagram_graph_part2",
        "color_diagram_graph_part3", "color_diagram_graph_point", "color_diagram_graph_point_line",
        "color_diagram_graph_tcc", "color_diagram_graph_tch", "color_diagram_text"
    ];

    public static readonly StyledProperty<LoadDocument?> DocumentProperty =
        AvaloniaProperty.Register<PropellantChartView, LoadDocument?>(nameof(Document));

    public static readonly StyledProperty<bool> PrintProperty =
        AvaloniaProperty.Register<PropellantChartView, bool>(nameof(Print));

    static PropellantChartView() => AffectsRender<PropellantChartView>(PrintProperty, DocumentProperty);

    /// <summary>Paper: the light preset's colors (white, dark lines) instead of the on-screen dark ones.</summary>
    public bool Print { get => GetValue(PrintProperty); set => SetValue(PrintProperty, value); }

    public LoadDocument? Document { get => GetValue(DocumentProperty); set => SetValue(DocumentProperty, value); }

    /// <summary>Powder Calibration: the propellant values to draw instead of <see cref="Document"/>'s.</summary>
    public Func<string, string?>? Column { get => _column; set { _column = value; InvalidateVisual(); } }
    Func<string, string?>? _column;

    /// <summary>Powder Calibration: the starting powder, drawn as a gray curve on the same axes.</summary>
    public Func<string, string?>? StartColumn { get => _start; set { _start = value; InvalidateVisual(); } }
    Func<string, string?>? _start;

    /// <summary>Powder Calibration in BNP1 mode: the fixed form function f(z); the chart draws Ba·f(z) without
    /// handles.</summary>
    public Func<double, double>? Form { get => _form; set { _form = value; InvalidateVisual(); } }
    Func<double, double>? _form;

    /// <summary>The load's BNP1 powder values. While BNP1 mode shows them (IsVisible), the chart draws BNP1's model,
    /// its Ba with the fixed form function, instead of GRT's BaΦ(z).</summary>
    public Grt.App.ViewModels.Bnp1PowderViewModel? Bnp1
    {
        get => _bnp1;
        set
        {
            if (ReferenceEquals(_bnp1, value)) return;
            if (_bnp1 != null && _attached) _bnp1.PropertyChanged -= OnBnp1Changed;
            _bnp1 = value;
            if (_bnp1 != null && _attached) _bnp1.PropertyChanged += OnBnp1Changed;
            InvalidateVisual();
        }
    }
    Grt.App.ViewModels.Bnp1PowderViewModel? _bnp1;

    void OnBnp1Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Grt.App.ViewModels.Bnp1PowderViewModel.IsVisible)
            or nameof(Grt.App.ViewModels.Bnp1PowderViewModel.ChartBa))
            Dispatcher.UIThread.Post(InvalidateVisual);
    }

    /// <summary>A dot (Ba, z1 or z2) dragged to a point in chart units (x = z, y = Ba·Φ).</summary>
    UnitDef? _temperature;
    /// <summary>The unit of the temperature ticks (Powder Calibration); null keeps GRT's °C.</summary>
    public UnitDef? TemperatureUnit { get => _temperature; set { _temperature = value; InvalidateVisual(); } }

    public event Action<ChartHandleDrag>? HandleDragged;

    internal void RaiseHandleDragged(ChartHandleDrag d) => HandleDragged?.Invoke(d);

    string? _dragging;

    /// <summary>The dot within 8 px of the pointer, if any.</summary>
    string? HandleAt(Point at)
    {
        if (Picture is not { Empty: false } p || p.Markers.Count < 3) return null;
        string[] names = ["Ba", "z1", "z2"];
        for (int i = 2; i >= 0; i--)
            if (Math.Abs(p.Markers[i].At.X - at.X) <= 8 && Math.Abs(p.Markers[i].At.Y - at.Y) <= 8) return names[i];
        return null;
    }

    /// <summary>A pixel point in chart units, or null without a plot.</summary>
    internal (double Z, double Y)? ToChart(Point at) => Picture is { Empty: false, Plot: var plot } p && plot.W > 0 && p.YPerBa > 0
        ? ((at.X - plot.X) / plot.W, (plot.Y + plot.H - at.Y) / p.YPerBa)
        : null;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (HandleDragged == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (HandleAt(e.GetPosition(this)) is not { } name) return;
        _dragging = name;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging is not { } name || ToChart(e.GetPosition(this)) is not var (z, y)) return;
        HandleDragged?.Invoke(new ChartHandleDrag(name, z, y, e.KeyModifiers.HasFlag(KeyModifiers.Shift)));
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging == null) return;
        _dragging = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = null;
    }

    /// <summary>The layout of the last render; null when the control was under 40 px.</summary>
    public PropellantPicture? Picture { get; private set; }

    /// <summary>The colors of one preset: the active one on screen, Default (white, dark lines) on paper.</summary>
    sealed class Palette
    {
        readonly Grt.App.ViewModels.PresetColours _colours;
        public readonly IBrush Bg;
        public readonly IPen BorderPen, GridPen, MarkerPen;

        public Palette(Grt.App.ViewModels.PresetColours colours)
        {
            _colours = colours;
            Bg = C("color_diagram_bg_graph");
            BorderPen = new ImmutablePen(C("color_diagram_border_light"), 1);
            GridPen = new ImmutablePen(C("color_diagram_default_div"), 1, new ImmutableDashStyle([1, 2], 0));
            MarkerPen = new ImmutablePen(C("color_diagram_graph_point_line"), 1, new ImmutableDashStyle([4, 3], 0));
        }

        public ImmutableSolidColorBrush C(string key) => _colours.Brush(key);
        public ImmutableSolidColorBrush B(ChartColour c) => C(Key(c));

        public IPen Pen(ChartLine l) => l.Stroke switch
        {
            ChartStroke.Dotted => PresetBrushes.Pen(B(l.Colour), 1.5, DottedLine),
            ChartStroke.Dashed => PresetBrushes.Pen(B(l.Colour), 1, DashedLine),
            _ => PresetBrushes.Pen(B(l.Colour), PropellantChart.CurveWidth, join: PenLineJoin.Round),
        };

        static readonly ImmutableDashStyle DottedLine = new([1, 1.5], 0), DashedLine = new([4, 3], 0);
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Grt.App.ViewModels.PresetColours, Palette> Palettes = new();

    /// <summary>Paper's colors (the light preset), or the active preset's on screen.</summary>
    static Palette PaletteFor(bool print) => Palettes.GetValue(PresetBrushes.For(print), c => new Palette(c));

    /// <summary>The preset key of each color role.</summary>
    public static string Key(ChartColour c) => c switch
    {
        ChartColour.Text => "color_diagram_text",
        ChartColour.LegendText => "color_diagram_graph_legend_text",
        ChartColour.Part1 => "color_diagram_graph_part1",
        ChartColour.Part2 => "color_diagram_graph_part2",
        ChartColour.Part3 => "color_diagram_graph_part3",
        ChartColour.Point => "color_diagram_graph_point",
        ChartColour.PointLine => "color_diagram_graph_point_line",
        ChartColour.Tcc => "color_diagram_graph_tcc",
        ChartColour.Tch => "color_diagram_graph_tch",
        _ => "color_diagram_text",
    };

    bool _attached;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Grt.App.ViewModels.ViewLook.Current.PropertyChanged += OnLookChanged;
        if (Document is { } d) d.ValueChanged += OnValueChanged;
        if (_bnp1 != null) _bnp1.PropertyChanged += OnBnp1Changed;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Grt.App.ViewModels.ViewLook.Current.PropertyChanged -= OnLookChanged;
        if (Document is { } d) d.ValueChanged -= OnValueChanged;
        if (_bnp1 != null) _bnp1.PropertyChanged -= OnBnp1Changed;
    }

    void OnLookChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => InvalidateVisual();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != DocumentProperty || !_attached) return;
        if (change.OldValue is LoadDocument old) old.ValueChanged -= OnValueChanged;
        if (change.NewValue is LoadDocument now) now.ValueChanged += OnValueChanged;
    }

    /// <summary>A propellant edit, a whole-section replace, or an undo/redo (section ""); may come from any thread.</summary>
    void OnValueChanged(LoadDocument doc, string section, string name)
    {
        if (section == "" || section.Equals("propellant", StringComparison.OrdinalIgnoreCase))
            Dispatcher.UIThread.Post(InvalidateVisual);
    }

    public override void Render(DrawingContext ctx)
    {
        var doc = Document;
        var k = PaletteFor(Print);
        var scale = PresetBrushes.TextScale;   // View ▸ Text and Toolbar size's diagram text
        // The results' chart in BNP1 mode draws BNP1's model, not GRT's
        bool bnp1 = Column == null && _bnp1 is { IsVisible: true };
        var form = Form ?? (bnp1 ? Bnp1Model.FormFunction : null);
        var texts = new ChartTexts(Strings.Get("PropChart_AxisZ"),
            Strings.Get(form == null ? "PropChart_Model" : "PropChart_Bnp1Model"),
            Strings.Get("PropChart_TempDeviation"));
        // the propellant values are the load's <input>s (Get), not computed vars
        var column = Column ?? (n => doc?.Get("propellant", n));
        if (bnp1) column = PropellantChart.Bnp1Column(column, _bnp1!.ChartBa);
        var p = Picture = PropellantChart.Layout(column, Bounds.Width, Bounds.Height,
            (t, size) => CartridgeDrawingView.MeasureText(t, size * scale), texts, TemperatureUnit, form);
        if (p.Frame is not { } f) { Picture = null; return; }
        var all = new Rect(f.X, f.Y, f.W, f.H);
        using (ctx.PushClip(all))
        {
            ctx.FillRectangle(k.Bg, all);
            if (!p.Empty)
            {
                foreach (var s in p.Grid) ctx.DrawLine(k.GridPen, P(s.A), P(s.B));
                foreach (var s in p.MarkerLines) ctx.DrawLine(k.MarkerPen, P(s.A), P(s.B));
                if (StartColumn is { } start && Line(StartCurve(start, p)) is { } g)
                    ctx.DrawGeometry(null, StartPen, g);
                foreach (var l in p.Curve.Concat(p.TempLine).Concat(p.LegendLines)) Polyline(ctx, l, k);
                foreach (var d in p.Markers.Concat(p.TempDots).Concat(p.LegendDots))
                    ctx.DrawEllipse(k.B(d.Colour), null, P(d.At), d.Size / 2, d.Size / 2);
                foreach (var s in p.Swatches) ctx.FillRectangle(k.B(s.Colour), new Rect(s.Box.X, s.Box.Y, s.Box.W, s.Box.H));
            }
            foreach (var t in p.Texts)
                ctx.DrawText(Text(t.Text, k.B(t.Colour), t.Size * scale), new Point(t.Box.X, t.Box.Y));
        }
        ctx.DrawRectangle(null, k.BorderPen, all.Deflate(0.5));
    }

    static readonly IPen StartPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(160, 150, 150, 150)), 1.5);

    /// <summary>The start powder's Ba·Φ curve on <paramref name="p"/>'s axes; empty when it can't be drawn.</summary>
    internal static List<Pt> StartCurve(Func<string, string?> column, PropellantPicture p)
    {
        double V(string n) => GrtLoad.Val(column(n) ?? "") is var v && double.IsFinite(v) ? v : 0;
        var q = new Propellant { Ba = V("Ba"), a0 = V("a0"), a1 = V("a1"), z1 = V("z1"), z2 = V("z2") };
        if (!(q.Ba > 0) || !PropellantChart.ZbInReach(q)) return [];
        var plot = p.Plot;
        q.AutoCompute_zb();
        double z1 = Math.Clamp(q.z1, 0, 1), bottom = plot.Y + plot.H;
        var pts = new List<Pt>();
        for (int i = 0; i <= 100; i++)
        {
            var z = i / 100.0;
            var phi = z <= z1 ? q.PhiProg(z) : q.PhiDeg(z);
            pts.Add(new Pt(plot.X + plot.W * z, Math.Clamp(bottom - q.Ba * phi * p.YPerBa, plot.Y, bottom)));
        }
        return pts;
    }

    static void Polyline(DrawingContext ctx, ChartLine l, Palette k)
    {
        if (Line(l.Points) is { } g) ctx.DrawGeometry(null, k.Pen(l), g);
    }

    /// <summary>An open line through the points; null without any.</summary>
    internal static StreamGeometry? Line(IReadOnlyList<Pt> points)
    {
        if (points.Count == 0) return null;
        var g = new StreamGeometry();
        using (var gc = g.Open())
        {
            gc.BeginFigure(P(points[0]), false);
            foreach (var pt in points.Skip(1)) gc.LineTo(P(pt));
            gc.EndFigure(false);
        }
        return g;
    }

    static Point P(Pt p) => new(p.X, p.Y);

    static FormattedText Text(string s, IBrush brush, double size) =>
        new(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);
}

/// <summary>A chart dot dragged to (<paramref name="Z"/>, <paramref name="Y"/>) in chart units; Shift held when <paramref name="Shift"/>.</summary>
public sealed record ChartHandleDrag(string Name, double Z, double Y, bool Shift);
