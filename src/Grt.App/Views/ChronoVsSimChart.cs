// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>The Chrono vs Sim chart's geometry in pixels: x = charge, y = V₀ for both series (one axis). Sim holds only
/// the points with a sim value; <see cref="HitTest"/> gives the point index under the pointer.</summary>
public sealed class ChronoVsSimChartLayout
{
    public const double Left = 64, Right = 20, Top = 44, Bottom = 44, Reach = 8;

    public bool IsEmpty { get; private init; } = true;
    public Rect Plot { get; private init; }
    public MeasurementChartAxis X { get; private init; } = new(0, 1, 1);
    public MeasurementChartAxis Y { get; private init; } = new(0, 1, 1);
    public IReadOnlyList<Point> Measured { get; private init; } = [];
    public IReadOnlyList<Point> Sim { get; private init; } = [];
    IReadOnlyList<int> _simIndex = [];

    public static ChronoVsSimChartLayout Of(IReadOnlyList<ChronoVsSimPoint> points, Size size)
    {
        var plot = new Rect(Left, Top, Math.Max(1, size.Width - Left - Right), Math.Max(1, size.Height - Top - Bottom));
        var x = MeasurementChartAxis.Of(points.Select(p => p.Charge).ToList());
        var y = MeasurementChartAxis.Of(points.Select(p => p.Measured).Concat(points.Select(p => p.Sim).OfType<double>()).ToList());
        if (x is null || y is null) return new() { Plot = plot };
        Point At(double c, double v) => new(x.Map(c, plot.Left, plot.Right), y.Map(v, plot.Bottom, plot.Top));
        var sim = points.Select((p, i) => (p, i)).Where(t => t.p.Sim is not null).ToList();
        return new()
        {
            IsEmpty = false, Plot = plot, X = x, Y = y,
            Measured = points.Select(p => At(p.Charge, p.Measured)).ToList(),
            Sim = sim.Select(t => At(t.p.Charge, t.p.Sim!.Value)).ToList(),
            _simIndex = sim.Select(t => t.i).ToList(),
        };
    }

    /// <summary>The index of the nearest point (either series) within <see cref="Reach"/> px, else −1.</summary>
    public int HitTest(Point at) => Hit(at).Index;

    /// <summary>The nearest point within <see cref="Reach"/> px: its index and whether it is the sim dot; (−1, false)
    /// when none is.</summary>
    public (int Index, bool Sim) Hit(Point at)
    {
        (int, bool) best = (-1, false);
        double bestD = Reach * Reach;
        void Try(Point p, int i, bool sim)
        {
            var d = (p - at).X * (p - at).X + (p - at).Y * (p - at).Y;
            if (d <= bestD) (best, bestD) = ((i, sim), d);
        }
        for (int i = 0; i < Measured.Count; i++) Try(Measured[i], i, false);
        for (int i = 0; i < Sim.Count; i++) Try(Sim[i], _simIndex[i], true);
        return best;
    }

    /// <summary>Where point <paramref name="index"/> is drawn: its sim dot when <paramref name="sim"/> and it has one,
    /// else its measured dot.</summary>
    public Point Anchor(int index, bool sim)
    {
        int s = sim ? IndexOf(index) : -1;
        return s >= 0 ? Sim[s] : Measured[index];
    }

    int IndexOf(int index)
    {
        for (int i = 0; i < _simIndex.Count; i++) if (_simIndex[i] == index) return i;
        return -1;
    }

    /// <summary>The hover readout of <paramref name="box"/>'s size beside <paramref name="at"/>: inside the plot when
    /// it fits, never past the control's <paramref name="bounds"/> (from its left/top edge when wider/taller).</summary>
    public Rect ReadoutBox(Point at, Size box, Size bounds)
    {
        double x = Math.Max(Plot.Left, Math.Min(at.X + 12, Plot.Right - box.Width));
        double y = Math.Max(Plot.Top, at.Y - box.Height - 12);
        x = Math.Max(0, Math.Min(x, bounds.Width - box.Width));
        y = Math.Max(0, Math.Min(y, bounds.Height - box.Height));
        return new Rect(x, y, box.Width, box.Height);
    }
}

/// <summary>Chrono vs Sim V₀, drawn in the color preset's diagram colors: the chrono averages solid with dots in the
/// velocity color, the simulated V₀ dashed with hollow dots in the text color, a legend and a hover readout.</summary>
public sealed class ChronoVsSimChart : Control, IPresetColourKeys
{
    public IReadOnlyList<string> PresetKeys => DrawnKeys;
    static readonly string[] DrawnKeys =
    [
        "color_diagram_bg", "color_diagram_bg_graph", "color_diagram_border_light", "color_diagram_default_div",
        "color_diagram_mousetip_bg", "color_diagram_mousetip_border", "color_diagram_text", "color_diagram_velocity"
    ];

    public static readonly StyledProperty<IReadOnlyList<ChronoVsSimPoint>?> PointsProperty =
        AvaloniaProperty.Register<ChronoVsSimChart, IReadOnlyList<ChronoVsSimPoint>?>(nameof(Points));
    public static readonly StyledProperty<string> ChargeUnitProperty =
        AvaloniaProperty.Register<ChronoVsSimChart, string>(nameof(ChargeUnit), "");
    public static readonly StyledProperty<string> VelocityUnitProperty =
        AvaloniaProperty.Register<ChronoVsSimChart, string>(nameof(VelocityUnit), "");

    static ChronoVsSimChart() => AffectsRender<ChronoVsSimChart>(PointsProperty, ChargeUnitProperty, VelocityUnitProperty);

    public IReadOnlyList<ChronoVsSimPoint>? Points { get => GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public string ChargeUnit { get => GetValue(ChargeUnitProperty); set => SetValue(ChargeUnitProperty, value); }
    public string VelocityUnit { get => GetValue(VelocityUnitProperty); set => SetValue(VelocityUnitProperty, value); }

    const double TextSize = 12, Dot = 4.5;
    /// <summary>Paper: the light Default preset's colors, whatever preset the screen shows.</summary>
    public bool Print
    {
        get => _print;
        set { if (_print == value) return; _print = value; InvalidateVisual(); }
    }
    bool _print;

    ImmutableSolidColorBrush C(string key) => (Print ? PresetColours.Default : ViewLook.Current.Colours).Brush(key);
    static readonly ImmutableDashStyle Dotted = new([1, 2], 0), Dashed = new([4, 3], 0);

    (int Index, bool Sim) _hover = (-1, false);

    static FormattedText Text(string s, IBrush brush, bool bold = false) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            bold ? new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold) : Typeface.Default,
            TextSize * PresetBrushes.TextScale, brush);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ViewLook.Current.PropertyChanged += OnLookChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ViewLook.Current.PropertyChanged -= OnLookChanged;
    }

    void OnLookChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => InvalidateVisual();

    ChronoVsSimChartLayout Layout() => ChronoVsSimChartLayout.Of(Points ?? [], Bounds.Size);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var hit = Layout().Hit(e.GetPosition(this));
        if (hit == _hover) return;
        _hover = hit;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover.Index < 0) return;
        _hover = (-1, false);
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        var ink = C("color_diagram_text");
        var vel = C("color_diagram_velocity");
        ctx.FillRectangle(C("color_diagram_bg"), new Rect(Bounds.Size));
        var l = Layout();
        var plot = l.Plot;
        ctx.FillRectangle(C("color_diagram_bg_graph"), plot);
        if (l.IsEmpty || Points is not { } pts) return;

        // grid, ticks and axes: recessive, the data on top
        var grid = PresetBrushes.Pen(C("color_diagram_default_div"), 1, Dotted);
        var axis = PresetBrushes.Pen(C("color_diagram_border_light"), 1);
        foreach (var v in l.Y.Ticks())
        {
            var y = Math.Round(l.Y.Map(v, plot.Bottom, plot.Top)) + 0.5;
            ctx.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
            var t = Text(l.Y.Label(v), ink);
            ctx.DrawText(t, new Point(plot.Left - 6 - t.Width, y - t.Height / 2));
        }
        foreach (var v in l.X.Ticks())
        {
            var x = Math.Round(l.X.Map(v, plot.Left, plot.Right)) + 0.5;
            ctx.DrawLine(grid, new Point(x, plot.Top), new Point(x, plot.Bottom));
            var t = Text(l.X.Label(v), ink);
            ctx.DrawText(t, new Point(x - t.Width / 2, plot.Bottom + 4));
        }
        ctx.DrawRectangle(null, axis, plot);
        var xt = Text(Strings.Format("ChronoVsSim_AxisCharge", ChargeUnit), ink);
        ctx.DrawText(xt, new Point(plot.Center.X - xt.Width / 2, plot.Bottom + 6 + xt.Height));
        var yt = Text(Strings.Format("ChronoVsSim_AxisVelocity", VelocityUnit), ink);
        ctx.DrawText(yt, new Point(4, plot.Top - yt.Height - 6));

        // sim first (dashed, hollow dots), the measured line over it (solid, filled dots)
        var simPen = PresetBrushes.Pen(ink, 2, Dashed);
        for (int i = 1; i < l.Sim.Count; i++) ctx.DrawLine(simPen, l.Sim[i - 1], l.Sim[i]);
        var ring = PresetBrushes.Pen(ink, 2);
        var back = C("color_diagram_bg_graph");
        foreach (var p in l.Sim) ctx.DrawEllipse(back, ring, p, Dot - 1, Dot - 1);
        var line = PresetBrushes.Pen(vel, 2);
        for (int i = 1; i < l.Measured.Count; i++) ctx.DrawLine(line, l.Measured[i - 1], l.Measured[i]);
        var halo = PresetBrushes.Pen(back, 2);
        foreach (var p in l.Measured) ctx.DrawEllipse(vel, halo, p, Dot, Dot);

        Legend(ctx, plot, ink, vel, simPen, line, back);
        if (_hover.Index >= 0 && _hover.Index < pts.Count) Readout(ctx, l, pts[_hover.Index], _hover.Index, _hover.Sim);
    }

    void Legend(DrawingContext ctx, Rect plot, ImmutableSolidColorBrush ink, IBrush vel, IPen simPen, IPen line, IBrush back)
    {
        var a = Text(Strings.Get("ChronoVsSim_LegendMeasured"), ink);
        var b = Text(Strings.Get("ChronoVsSim_LegendSim"), ink);
        double sw = 22, gap = 16, y = plot.Top - a.Height - 8;
        double x = plot.Right - (sw + 6 + a.Width + gap + sw + 6 + b.Width);
        var cy = y + a.Height / 2;
        ctx.DrawLine(line, new Point(x, cy), new Point(x + sw, cy));
        ctx.DrawEllipse(vel, null, new Point(x + sw / 2, cy), Dot, Dot);
        ctx.DrawText(a, new Point(x + sw + 6, y));
        x += sw + 6 + a.Width + gap;
        ctx.DrawLine(simPen, new Point(x, cy), new Point(x + sw, cy));
        ctx.DrawEllipse(back, PresetBrushes.Pen(ink, 2), new Point(x + sw / 2, cy), Dot - 1, Dot - 1);
        ctx.DrawText(b, new Point(x + sw + 6, y));
    }

    /// <summary>A difference with its sign, rounded first so a tiny value reads "0.0", not "+0.0".</summary>
    internal static string Signed(double v)
    {
        var x = Math.Round(v, 1);
        if (x == 0) x = 0;   // no "-0.0"
        return (x > 0 ? "+" : "") + x.ToString("0.0", CultureInfo.InvariantCulture);
    }

    void Readout(DrawingContext ctx, ChronoVsSimChartLayout l, ChronoVsSimPoint p, int index, bool sim)
    {
        var ink = C("color_diagram_text");
        string N(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
        var lines = new List<string>
        {
            $"{p.Name}  {p.Charge.ToString("0.0##", CultureInfo.InvariantCulture)} {ChargeUnit}",
            $"{Strings.Get("ChronoVsSim_LegendMeasured")}: {N(p.Measured)} {VelocityUnit}",
        };
        if (p.Sim is { } s)
        {
            lines.Add($"{Strings.Get("ChronoVsSim_LegendSim")}: {N(s)} {VelocityUnit}");
            lines.Add($"{Strings.Get("ChronoVsSim_Diff")}: {Signed(p.Measured - s)} {VelocityUnit}");
        }
        var texts = lines.Select((t, i) => Text(t, ink, i == 0)).ToList();
        double w = texts.Max(t => t.Width) + 12, h = texts.Sum(t => t.Height) + 8;
        var box = l.ReadoutBox(l.Anchor(index, sim), new Size(w, h), Bounds.Size);
        ctx.DrawRectangle(C("color_diagram_mousetip_bg"), PresetBrushes.Pen(C("color_diagram_mousetip_border"), 1), box);
        double ty = box.Y + 4;
        foreach (var t in texts)
        {
            ctx.DrawText(t, new Point(box.X + 6, ty));
            ty += t.Height;
        }
    }
}
