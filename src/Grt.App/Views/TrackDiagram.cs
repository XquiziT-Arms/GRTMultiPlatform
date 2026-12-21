// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Rendering;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's LabRadar tracking diagram: TrackDiagramLayout lays it out, this
/// paints it in the active color preset's diagram colors (Default on paper), its texts at the diagram text size. Hovering the plot highlights the nearest point's
/// shot and shows its time, velocity and distance.</summary>
public sealed class TrackDiagram : Control, ICustomHitTest, IPresetColourKeys
{
    /// <summary>The preset keys it draws in, for the Appearance window's pick mode.</summary>
    public IReadOnlyList<string> PresetKeys => DrawnKeys;
    static readonly string[] DrawnKeys =
    [
        "color_diagram_bg_diagram", "color_diagram_border_light", "color_diagram_light_div",
        "color_diagram_mousetip_bg", "color_diagram_mousetip_border", "color_diagram_mousetip_text",
        "color_diagram_range", "color_diagram_range_div", "color_diagram_text", "color_diagram_text_highlight"
    ];

    public static readonly StyledProperty<TrackDiagramPicture?> PictureProperty =
        AvaloniaProperty.Register<TrackDiagram, TrackDiagramPicture?>(nameof(Picture));

    public static readonly StyledProperty<bool> PrintProperty =
        AvaloniaProperty.Register<TrackDiagram, bool>(nameof(Print));

    static TrackDiagram() => AffectsRender<TrackDiagram>(PictureProperty, PrintProperty);

    public TrackDiagramPicture? Picture { get => GetValue(PictureProperty); set => SetValue(PictureProperty, value); }

    /// <summary>Paper: the light preset's colors instead of the on-screen dark ones.</summary>
    public bool Print { get => GetValue(PrintProperty); set => SetValue(PrintProperty, value); }

    /// <summary>The point under the pointer; null when not hovering the plot.</summary>
    public TrackHit? Hover { get; private set; }

    // View ▸ Text and Toolbar size's diagram text
    static double FontSize => 12 * PresetBrushes.TextScale;

    // a shot's curve color, cycling by shot index (GRT's own generator is unknown)
    static readonly ImmutableSolidColorBrush[] Curves =
        new[] { "#4FC3F7", "#FFB74D", "#81C784", "#E57373", "#BA68C8", "#FFF176", "#4DB6AC", "#F06292", "#A1887F", "#90A4AE" }
            .Select(h => new ImmutableSolidColorBrush(Color.Parse(h))).ToArray();
    static readonly ImmutablePen[] CurvePens = Curves.Select(b => new ImmutablePen(b, 1.25, lineJoin: PenLineJoin.Round)).ToArray();
    static readonly ImmutablePen[] HighlightPens = Curves.Select(b => new ImmutablePen(b, 3, lineJoin: PenLineJoin.Round)).ToArray();

    /// <summary>The colors of one preset: the active one on screen, Default on paper.</summary>
    sealed class Palette
    {
        readonly Grt.App.ViewModels.PresetColours _colours;
        public readonly IBrush Bg, Text, Range, TipBg, TipText;
        public readonly IPen Frame, Grid, DistGrid, Marker, TipBorder, HoverLine;

        public Palette(Grt.App.ViewModels.PresetColours colours)
        {
            _colours = colours;
            Bg = C("color_diagram_bg_diagram");
            Text = C("color_diagram_text");
            Range = C("color_diagram_range");
            TipBg = C("color_diagram_mousetip_bg");
            TipText = C("color_diagram_mousetip_text");
            Frame = new ImmutablePen(C("color_diagram_border_light"), 1);
            Grid = new ImmutablePen(C("color_diagram_light_div"), 1);
            DistGrid = new ImmutablePen(C("color_diagram_range_div"), 1, new ImmutableDashStyle([4, 3], 0));
            Marker = new ImmutablePen(C("color_diagram_text_highlight"), 1, new ImmutableDashStyle([4, 3], 0));
            TipBorder = new ImmutablePen(C("color_diagram_mousetip_border"), 1);
            HoverLine = new ImmutablePen(C("color_diagram_text_highlight"), 1, new ImmutableDashStyle([2, 2], 0));
        }

        ImmutableSolidColorBrush C(string key) => _colours.Brush(key);
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Grt.App.ViewModels.PresetColours, Palette> Palettes = new();

    /// <summary>Paper's colors (the light preset), or the active preset's on screen.</summary>
    static Palette PaletteFor(bool print) => Palettes.GetValue(PresetBrushes.For(print), c => new Palette(c));


    static FormattedText Text(string s, IBrush brush) => PresetBrushes.Label(s, brush, FontSize);

    // the layout measures every label on each pointer move: laid out once (PresetBrushes.Label)
    static Size Measure(string s) => Text(s, Brushes.Black) is var t ? new Size(t.Width, t.Height) : default;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Grt.App.ViewModels.ViewLook.Current.PropertyChanged += OnLookChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Grt.App.ViewModels.ViewLook.Current.PropertyChanged -= OnLookChanged;
    }

    void OnLookChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        _layout = _hoverLayout = null;   // the text size may have changed: the labels measure again
        InvalidateVisual();
    }

    // a new picture may not have the hovered point (or draw no curves at all): the next move finds it again
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PictureProperty) Hover = null;
    }

    // hoverable over its whole area, whether or not it has been painted yet
    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var hit = Layout()?.Nearest(e.GetPosition(this));
        if (hit == Hover) return;
        Hover = hit;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (Hover is null) return;
        Hover = null;
        InvalidateVisual();
    }

    // the picture at the control's size; null when there is nothing to draw
    TrackDiagramLayout? Layout() =>
        Picture is { } p && Bounds.Width >= 40 && Bounds.Height >= 40 ? LayoutOf(p, p.Highlight) : null;

    // The last layouts, kept: the picture's own, and the one with the hovered shot highlighted. A pointer
    // move and the render it causes reuse them; a new picture, size or look lays out again.
    TrackDiagramLayout? _layout, _hoverLayout;
    (TrackDiagramPicture Picture, Size Size, int Highlight) _layoutKey, _hoverLayoutKey;

    TrackDiagramLayout LayoutOf(TrackDiagramPicture p, int highlight)
    {
        var key = (p, Bounds.Size, highlight);
        if (highlight == p.Highlight)
        {
            if (_layout == null || !Same(_layoutKey, key)) (_layout, _layoutKey) = (TrackDiagramLayout.Of(p, key.Size, Measure), key);
            return _layout;
        }
        if (_hoverLayout == null || !Same(_hoverLayoutKey, key))
            (_hoverLayout, _hoverLayoutKey) = (TrackDiagramLayout.Of(p with { Highlight = highlight }, key.Size, Measure), key);
        return _hoverLayout;
    }

    static bool Same((TrackDiagramPicture Picture, Size Size, int Highlight) a, (TrackDiagramPicture Picture, Size Size, int Highlight) b) =>
        ReferenceEquals(a.Picture, b.Picture) && a.Size == b.Size && a.Highlight == b.Highlight;

    public override void Render(DrawingContext ctx)
    {
        var all = new Rect(Bounds.Size);
        if (Layout() is not { } layout || Picture is not { } p) return;
        var k = PaletteFor(Print);
        // the hovered shot is drawn highlighted
        var hover = Hover is { } h && h.Shot < p.Tracks.Count && h.Point < p.Tracks[h.Shot].Count ? h : null;
        var l = hover is null ? layout : LayoutOf(p, hover.Shot);
        var plot = l.Plot;

        ctx.FillRectangle(k.Bg, all);
        foreach (var t in l.VelocityTicks)
        {
            ctx.DrawLine(k.Grid, new Point(plot.Left, t.At), new Point(plot.Right, t.At));
            var ft = Text(t.Label, k.Text);
            ctx.DrawText(ft, new Point(plot.Left - 5 - ft.Width, t.At - ft.Height / 2));
        }
        foreach (var t in l.DistanceTicks)
        {
            ctx.DrawLine(k.DistGrid, new Point(t.At, plot.Top), new Point(t.At, plot.Bottom));
            if (t.Label.Length == 0) continue;
            var ft = Text(t.Label, k.Range);
            ctx.DrawText(ft, new Point(Math.Max(plot.Left, t.At - ft.Width / 2), plot.Top - ft.Height - 2));
        }
        foreach (var t in l.TimeTicks)
        {
            var ft = Text(t.Label, k.Text);
            var x = Math.Clamp(t.At - ft.Width / 2, plot.Left, Math.Max(plot.Left, all.Width - ft.Width));   // clear of the velocity labels
            ctx.DrawText(ft, new Point(x, plot.Bottom + 2));
        }

        using (ctx.PushClip(plot))
        {
            foreach (var c in l.Curves)
            {
                if (c.Points.Count < 2) continue;
                var g = new StreamGeometry();
                using (var gc = g.Open())
                {
                    gc.BeginFigure(c.Points[0], false);
                    foreach (var pt in c.Points.Skip(1)) gc.LineTo(pt);
                    gc.EndFigure(false);
                }
                ctx.DrawGeometry(null, (c.Highlight ? HighlightPens : CurvePens)[c.Shot % Curves.Length], g);
            }
            if (l.Marker is { } m)
            {
                ctx.DrawLine(k.Marker, new Point(m.X, plot.Top), new Point(m.X, plot.Bottom));
                ctx.DrawText(Text(m.Label, k.Text), new Point(m.X + 3, plot.Top + 2));
            }
            var highlight = hover?.Shot ?? p.Highlight;
            foreach (var d in l.DistanceLabels(highlight))
            {
                ctx.DrawEllipse(k.Range, null, d.At, 2, 2);
                ctx.DrawText(Text(d.Text, k.Range), new Point(d.At.X + 4, d.At.Y - FontSize - 6));
            }
            if (hover is not null && l.Curves.FirstOrDefault(c => c.Shot == hover.Shot) is { } hc && hover.Point < hc.Points.Count)
            {
                var at = hc.Points[hover.Point];
                ctx.DrawLine(k.HoverLine, new Point(at.X, plot.Top), new Point(at.X, plot.Bottom));
                ctx.DrawEllipse(Curves[hover.Shot % Curves.Length], k.Frame, at, 4, 4);
                var r = l.Readout(hover);
                ctx.DrawRectangle(k.TipBg, k.TipBorder, r.Box);
                for (var i = 0; i < r.Lines.Count; i++)
                    ctx.DrawText(Text(r.Lines[i], k.TipText), new Point(r.Box.X + 8, r.Box.Y + 8 + i * r.LineHeight));
            }
        }
        ctx.DrawRectangle(null, k.Frame, plot);
        ctx.DrawRectangle(null, k.Frame, all.Deflate(0.5));
    }
}
