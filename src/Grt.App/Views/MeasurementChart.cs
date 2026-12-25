// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's Measurement chart: title, dotted grid, velocity on the left, pressure (red) on the right, charge mass
/// along the bottom (the shot number in a charge's view); squares per shot (hollow when excluded), the shots joined in v~p and a charge's view, dash-dot average lines (their
/// value at the end in a charge's view), brackets in v~p. Geometry comes
/// from <see cref="MeasurementChartLayout"/>. Hovering a charge's markers shows its info box at the plot's top left and a
/// click pins it (a click elsewhere unpins); on a marker the box frames that shot's value and a dotted line leads to the
/// marker, otherwise to the charge's markers; in a charge's view a box by the pointer reads out shot, velocity and pressure. The wheel
/// zooms (Shift only y, Ctrl only x); zoomed, a drag pans and the edge arrows scroll while held.</summary>
public sealed class MeasurementChart : Control, IPresetColourKeys
{
    /// <summary>The preset keys it draws in, for the Appearance window's pick mode.</summary>
    public IReadOnlyList<string> PresetKeys => DrawnKeys;
    static readonly string[] DrawnKeys =
    [
        "color_diagram_bg", "color_diagram_bg_graph", "color_diagram_border_light", "color_diagram_default_div",
        "color_diagram_force", "color_diagram_mousetip_bg", "color_diagram_mousetip_border",
        "color_diagram_pressure", "color_diagram_text", "color_diagram_velocity"
    ];

    // The active color preset's diagram colors (GRT's chart export's vcolor/pcolor/ccolor carry the same keys).
    static ImmutableSolidColorBrush C(string key) => ViewLook.Current.Colours.Brush(key);
    static IImmutableSolidColorBrush Back => C("color_diagram_bg");
    static IImmutableSolidColorBrush PlotBack => C("color_diagram_bg_graph");
    static IImmutableSolidColorBrush Ink => C("color_diagram_text");
    static IImmutableSolidColorBrush Velocity => C("color_diagram_velocity");
    static IImmutableSolidColorBrush Red => C("color_diagram_pressure");
    static IImmutableSolidColorBrush Mass => C("color_diagram_force");
    static ImmutablePen AxisPen => PresetBrushes.Pen(C("color_diagram_border_light"), 1);
    static readonly ImmutableDashStyle Dotted = new([1, 2], 0);
    static ImmutablePen GridPen => PresetBrushes.Pen(C("color_diagram_default_div"), 1, Dotted);
    static readonly ImmutableDashStyle DashDot = new([6, 3, 1, 3], 0);
    static IImmutableSolidColorBrush BoxFill => C("color_diagram_mousetip_bg");
    static ImmutablePen BoxPen => PresetBrushes.Pen(C("color_diagram_mousetip_border"), 1);

    public static readonly StyledProperty<MeasurementChartPicture?> PictureProperty =
        AvaloniaProperty.Register<MeasurementChart, MeasurementChartPicture?>(nameof(Picture));

    static MeasurementChart() => AffectsRender<MeasurementChart>(PictureProperty);

    public MeasurementChartPicture? Picture { get => GetValue(PictureProperty); set => SetValue(PictureProperty, value); }

    // Pointer state: the view's, reset when the picture changes (GRT clears hover and selection on a redraw).
    Point? _pointer;
    int _hover = -1, _pinned = -1;

    // View state kept across pictures, as GRT: the zoom, the wheel's part step, a pan in progress, a held arrow.
    ChartZoom _zoom = ChartZoom.None;
    double _wheel;
    (Point From, ChartZoom Start)? _pan;
    DispatcherTimer? _repeat;
    static readonly Cursor Move = new(StandardCursorType.SizeAll);

    /// <summary>The view's zoom now.</summary>
    public ChartZoom Zoom => _zoom;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ViewLook.Current.PropertyChanged += OnLookChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ViewLook.Current.PropertyChanged -= OnLookChanged;
        StopDrag();   // a held arrow's repeat must not outlive the chart
    }

    void OnLookChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => InvalidateVisual();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PictureProperty) _hover = _pinned = -1;
    }

    /// <summary>GRT's chart JSON for the picture as drawn now (see <see cref="MeasurementChartData"/>).</summary>
    public string ChartData() => Picture is { } p ? MeasurementChartData.Json(p, Bounds.Size, _zoom) : "{}";

    /// <summary>GRT's "Export chart data.. (Picture)": the chart as shown (zoom kept), at its size and the screen's
    /// scaling like Chrono vs Sim, without the hover/pinned info box or the pointer readout (GRT re-renders the chart
    /// alone), as JPEG for .jpg/.jpe/.jpeg and PNG otherwise.</summary>
    public void SavePicture(string path)
    {
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling is > 0 and var s ? s : 1;
        var size = new PixelSize(Math.Max(1, (int)Math.Ceiling(Bounds.Width * scale)),
            Math.Max(1, (int)Math.Ceiling(Bounds.Height * scale)));
        var (hover, pinned, pointer) = (_hover, _pinned, _pointer);
        _hover = _pinned = -1;
        _pointer = null;
        try
        {
            using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
            bitmap.Render(this);
            using var png = new MemoryStream();
            bitmap.Save(png, PngBitmapEncoderOptions.Default);
            PictureFile.Write(path, png.ToArray());
        }
        finally
        {
            (_hover, _pinned, _pointer) = (hover, pinned, pointer);
        }
    }

    MeasurementChartLayout? Layout() => Picture is { } p ? MeasurementChartLayout.Of(p, Bounds.Size, _zoom) : null;

    void SetZoom(ChartZoom z)
    {
        _zoom = z;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        var before = _pointer;
        _pointer = at;
        var zoom = _zoom;
        var l = Layout();
        if (_pan is { } pan && l != null)
        {
            _zoom = pan.Start.Pan(at - pan.From, l.Plot.Size);
            if (_zoom != zoom) l = Layout();
        }
        var hover = l == null ? -1 : ChargeAt(l, at);
        // repaint only for a new info box or hovered marker, a pan, or the readout (it follows the pointer)
        var repaint = hover != _hover || _zoom != zoom || ShowsReadout(l, before) || ShowsReadout(l, at)
            || l?.MarkerAt(at) != (before is { } b ? l?.MarkerAt(b) : null);
        _hover = hover;
        // GRT's open hand over a zoomed plot; Avalonia has no hand cursors, so the move cursor
        Cursor = l != null && _zoom.IsZoomed && l.Plot.Contains(at) && l.ArrowAt(at) == null ? Move : null;
        if (repaint) InvalidateVisual();
    }

    // the marker's charge first: where charges crowd, the nearest cluster may be another's
    static int ChargeAt(MeasurementChartLayout l, Point at) => l.MarkerAt(at)?.Charge ?? l.ClusterAt(at);

    /// <summary>Whether <see cref="Render"/> draws the pointer readout with the pointer at <paramref name="at"/>.</summary>
    static bool ShowsReadout(MeasurementChartLayout? l, Point? at) =>
        l != null && at is { } p && l.ArrowAt(p) == null && l.ReadoutAt(p) != null;

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        // Shift+wheel arrives sideways on macOS
        _wheel += e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X;
        var steps = (int)Math.Truncate(_wheel);
        if (steps == 0) return;
        _wheel -= steps;
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        SetZoom(_zoom.Wheel(steps, x: !shift || ctrl, y: !ctrl || shift));
        e.Handled = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointer = null;
        _hover = -1;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Layout() is not { } l) return;
        var at = e.GetPosition(this);
        if (l.ArrowAt(at) is { } side)
        {
            // one step now, then GRT's auto-repeat while held: after 20 ticks, then every 5 (1/60 s each)
            SetZoom(_zoom.Scroll(side));
            _repeat?.Stop();   // one repeat at a time
            _repeat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(333) };
            _repeat.Tick += (_, _) =>
            {
                _repeat!.Interval = TimeSpan.FromMilliseconds(83);
                SetZoom(_zoom.Scroll(side));
            };
            _repeat.Start();
            e.Pointer.Capture(this);
            return;
        }
        _pinned = ChargeAt(l, at);
        if (_zoom.IsZoomed && l.Plot.Contains(at))
        {
            _pan = (at, _zoom);
            e.Pointer.Capture(this);
        }
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        StopDrag();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        StopDrag();
    }

    void StopDrag()
    {
        _pan = null;
        _repeat?.Stop();
        _repeat = null;
    }

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(Back, new Rect(Bounds.Size));
        if (Picture is not { } p) return;
        var l = MeasurementChartLayout.Of(p, Bounds.Size, _zoom);
        ctx.DrawText(Text(p.Title, Ink), new Point(MeasurementChartLayout.Left, 6));
        if (l.IsEmpty)
        {
            var t = Text(Strings.Get("Meas_ChartEmpty"), Ink);
            ctx.DrawText(t, new Point((Bounds.Width - t.Width) / 2, (Bounds.Height - t.Height) / 2));
            return;
        }
        var plot = l.Plot;
        ctx.FillRectangle(PlotBack, plot);
        foreach (var t in l.XTicks)
        {
            ctx.DrawLine(GridPen, new Point(t.At, plot.Top), new Point(t.At, plot.Bottom));
            var f = Text(t.Label, Mass);
            ctx.DrawText(f, new Point(t.At - f.Width / 2, plot.Bottom + 4));
        }
        foreach (var t in l.VelocityTicks)
        {
            ctx.DrawLine(GridPen, new Point(plot.Left, t.At), new Point(plot.Right, t.At));
            var f = Text(t.Label, Velocity);
            ctx.DrawText(f, new Point(plot.Left - f.Width - 4, t.At - f.Height / 2));
        }
        foreach (var t in l.PressureTicks)
        {
            var f = Text(t.Label, Red);
            ctx.DrawText(f, new Point(plot.Right + 4, t.At - f.Height / 2));
        }
        ctx.DrawRectangle(null, AxisPen, plot);
        var v = Text(p.Velocity.Symbol, Velocity);
        // units on the title row: the top tick's label reaches up past plot.Top
        ctx.DrawText(v, new Point(plot.Left - v.Width - 4, 6));
        ctx.DrawText(Text(p.Pressure.Symbol, Red), new Point(plot.Right + 4, 6));
        var m = Text(l.IsShotView ? Strings.Get("Meas_ChartShot") : p.Mass.Label, Mass);
        ctx.DrawText(m, new Point(plot.Right - m.Width, plot.Bottom + 4 + m.Height));

        // a zoom pushes data past the plot's edges: clip it there
        using (ctx.PushClip(plot))
        {
            Polyline(ctx, l.VelocityLine, PresetBrushes.Pen(Velocity, 1, DashDot));
            Polyline(ctx, l.PressureLine, PresetBrushes.Pen(Red, 1, DashDot));
            foreach (var line in l.ShotLines)
                Polyline(ctx, line.Points, PresetBrushes.Pen(line.IsPressure ? Red : Velocity, 2));
            foreach (var a in l.AverageLabels) AverageLabel(ctx, l.Plot, a);
            var tick = p.Mode == ChartMode.VP && !l.IsShotView;
            foreach (var marker in l.Markers) Marker(ctx, marker, tick);
            foreach (var b in l.Brackets)
            {
                var pen = PresetBrushes.Pen(Ink, 1);
                ctx.DrawLine(pen, new Point(b.Left, b.Y - MeasurementChartLayout.BracketTick), new Point(b.Left, b.Y));
                ctx.DrawLine(pen, new Point(b.Left, b.Y), new Point(b.Right, b.Y));
                ctx.DrawLine(pen, new Point(b.Right, b.Y), new Point(b.Right, b.Y - MeasurementChartLayout.BracketTick));
                var f = Text(b.Label, Ink);
                ctx.DrawText(f, new Point((b.Left + b.Right - f.Width) / 2, b.Y + 3));
            }
        }
        foreach (var a in l.Arrows) Arrow(ctx, a);

        var over = _pointer is { } on ? l.MarkerAt(on) : null;
        var pinned = _pinned >= 0 ? InfoBox(ctx, p, l, _pinned, over, null) : null;
        if (_hover >= 0 && _hover != _pinned) InfoBox(ctx, p, l, _hover, over, pinned);
        if (_pointer is { } at && l.ArrowAt(at) == null && l.ReadoutAt(at) is { } r) Readout(ctx, p, l, at, r);
    }

    // GRT's small filled box with the average, centred on the end of its line and kept on the plot.
    static void AverageLabel(DrawingContext ctx, Rect plot, ChartAverageLabel a)
    {
        var t = Text(a.Text, Ink);
        const double pad = 4;
        var w = t.Width + 2 * pad;
        var x = Math.Clamp(a.At.X - w / 2, plot.Left + 1, Math.Max(plot.Left + 1, plot.Right - w - 1));
        var box = new Rect(x, a.At.Y - t.Height / 2 - 2, w, t.Height + 4);
        Box(ctx, box);
        ctx.DrawText(t, new Point(x + pad, box.Y + 2));
    }

    // ◀ ▶ ▲ ▼ in a small framed square
    static void Arrow(DrawingContext ctx, ChartArrow a)
    {
        Box(ctx, a.At);
        var r = a.At.Deflate(4);
        Point[] pts = a.Side switch
        {
            'L' => [new(r.Right, r.Top), new(r.Left, r.Center.Y), new(r.Right, r.Bottom)],
            'R' => [new(r.Left, r.Top), new(r.Right, r.Center.Y), new(r.Left, r.Bottom)],
            'T' => [new(r.Left, r.Bottom), new(r.Center.X, r.Top), new(r.Right, r.Bottom)],
            _ => [new(r.Left, r.Top), new(r.Center.X, r.Bottom), new(r.Right, r.Top)],
        };
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(pts[0], true);
            c.LineTo(pts[1]);
            c.LineTo(pts[2]);
            c.EndFigure(true);
        }
        ctx.DrawGeometry(Ink, null, g);
    }

    // The charge's markers outlined larger, and its info box at the plot's top left (right of the box beside). The
    // hovered marker's value is framed and joined to it; without one a line leads to the charge's markers.
    Rect? InfoBox(DrawingContext ctx, MeasurementChartPicture p, MeasurementChartLayout l, int charge,
        Views.ChartMarker? over, Rect? beside)
    {
        if (l.Clusters.FirstOrDefault(c => c.Charge == charge) is not { } cluster
            || MeasurementChartLayout.Info(p, charge) is not { } info) return null;
        const double s = MeasurementChartLayout.Square + 4;
        foreach (var m in l.Markers.Where(m => m.Charge == charge))
            ctx.DrawRectangle(null, PresetBrushes.Pen(m.IsPressure ? Red : Velocity, 1.5), new Rect(m.At.X - s / 2, m.At.Y - s / 2, s, s));

        var title = Text(info.Title, Ink);
        var cells = info.Rows.Select(row => row.Select((c, i) => Text(c, i == 2 ? Red : i == 1 ? Velocity : Ink)).ToArray()).ToList();
        var widths = Enumerable.Range(0, 3).Select(i => cells.Max(row => row[i].Width)).ToArray();
        const double pad = 4, gap = 10;
        var lineH = title.Height;
        var w = Math.Max(title.Width, widths.Sum() + 2 * gap) + 2 * pad;
        var h = (cells.Count + 1) * lineH + 2 * pad;
        var box = new Rect(MeasurementChartLayout.InfoBoxAt(l.Plot, new Size(w, h), Bounds.Size, beside), new Size(w, h));
        var (x, y) = (box.X, box.Y);
        Box(ctx, box);
        ctx.DrawText(title, new Point(x + pad, y + pad));
        Rect? framed = null;
        for (var r = 0; r < cells.Count; r++)
        {
            var cx = x + pad;
            for (var i = 0; i < 3; i++)
            {
                var top = y + pad + (r + 1) * lineH;
                // the number column left-aligned, values right-aligned
                ctx.DrawText(cells[r][i], new Point(i == 0 ? cx : cx + widths[i] - cells[r][i].Width, top));
                // row 0 is the header; column 1 velocity, 2 pressure
                if (over?.Charge == charge && r == over.Shot + 1 && i == (over.IsPressure ? 2 : 1))
                    framed = new Rect(cx - 2, top, widths[i] + 4, lineH);
                cx += widths[i] + gap;
            }
        }
        var leader = PresetBrushes.Pen(Ink, 1, Dotted);
        if (framed is { } f)
        {
            ctx.DrawRectangle(null, PresetBrushes.Pen(Ink, 1), f);
            ctx.DrawLine(leader, Nearest(f, over!.At), over.At);
        }
        else if (!box.Intersects(cluster.Bounds))
        {
            var to = Nearest(cluster.Bounds, Nearest(box, cluster.Bounds.Center));
            using (ctx.PushClip(l.Plot)) ctx.DrawLine(leader, Nearest(box, to), to);
        }
        return box;
    }

    static Point Nearest(Rect r, Point p) => new(Math.Clamp(p.X, r.Left, r.Right), Math.Clamp(p.Y, r.Top, r.Bottom));

    // GRT's pointer readout in a charge's view: 24 px right of and 12 px below the pointer, flipped to stay on the plot.
    static void Readout(DrawingContext ctx, MeasurementChartPicture p, MeasurementChartLayout l, Point at, ChartReadout r)
    {
        var lines = new List<FormattedText>
        {
            Text($"{Strings.Get("Meas_ChartShot")} {r.Shot.ToString("0.0", CultureInfo.InvariantCulture)}", Ink),
        };
        if (r.Velocity is { } v) lines.Add(Text($"{v.ToString("0.0", CultureInfo.InvariantCulture)} {p.Velocity.Symbol}", Velocity));
        if (r.Pressure is { } pr) lines.Add(Text($"{pr.ToString("0.0", CultureInfo.InvariantCulture)} {p.Pressure.Symbol}", Red));
        const double pad = 4;
        var w = lines.Max(t => t.Width) + 2 * pad;
        var h = lines.Sum(t => t.Height) + 2 * pad;
        var x = at.X + 24 + w > l.Plot.Right ? at.X - 24 - w : at.X + 24;
        var y = at.Y + 12 + h > l.Plot.Bottom ? at.Y - 12 - h : at.Y + 12;
        Box(ctx, new Rect(x, y, w, h));
        foreach (var t in lines)
        {
            ctx.DrawText(t, new Point(x + pad, y + pad));
            y += t.Height;
        }
    }

    static void Box(DrawingContext ctx, Rect r) => ctx.DrawRectangle(BoxFill, BoxPen, r);

    static void Marker(DrawingContext ctx, Views.ChartMarker m, bool tick)
    {
        var brush = m.IsPressure ? Red : Velocity;
        const double s = MeasurementChartLayout.Square;
        var r = new Rect(m.At.X - s / 2, m.At.Y - s / 2, s, s);
        if (m.Hollow) ctx.DrawRectangle(null, PresetBrushes.Pen(brush, 1), r);
        else ctx.FillRectangle(brush, r);
        if (tick) ctx.DrawLine(PresetBrushes.Pen(brush, 1), new Point(m.At.X - s, m.At.Y), new Point(m.At.X + s, m.At.Y));
    }

    static void Polyline(DrawingContext ctx, IReadOnlyList<Point> points, IPen pen)
    {
        for (var i = 1; i < points.Count; i++) ctx.DrawLine(pen, points[i - 1], points[i]);
    }

    static FormattedText Text(string s, IBrush brush) => PresetBrushes.Label(s, brush, 12 * PresetBrushes.TextScale);
}
