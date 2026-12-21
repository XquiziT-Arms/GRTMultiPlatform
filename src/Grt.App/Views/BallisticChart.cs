// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>Extras ▸ Ballistic calculator's trajectory: drop against range over the line of sight (0), in the color
/// preset's diagram colors; the subsonic part dashed.</summary>
public sealed class BallisticChart : Control, IPresetColourKeys
{
    public IReadOnlyList<string> PresetKeys => DrawnKeys;
    static readonly string[] DrawnKeys =
    [
        "color_diagram_bg", "color_diagram_bg_graph", "color_diagram_border_light", "color_diagram_default_div",
        "color_diagram_text", "color_diagram_velocity"
    ];

    public static readonly StyledProperty<IReadOnlyList<BallisticPoint>?> PointsProperty =
        AvaloniaProperty.Register<BallisticChart, IReadOnlyList<BallisticPoint>?>(nameof(Points));
    public static readonly StyledProperty<string> RangeUnitProperty =
        AvaloniaProperty.Register<BallisticChart, string>(nameof(RangeUnit), "");
    public static readonly StyledProperty<string> DropUnitProperty =
        AvaloniaProperty.Register<BallisticChart, string>(nameof(DropUnit), "");

    static BallisticChart() => AffectsRender<BallisticChart>(PointsProperty, RangeUnitProperty, DropUnitProperty);

    public IReadOnlyList<BallisticPoint>? Points { get => GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public string RangeUnit { get => GetValue(RangeUnitProperty); set => SetValue(RangeUnitProperty, value); }
    public string DropUnit { get => GetValue(DropUnitProperty); set => SetValue(DropUnitProperty, value); }

    const double TextSize = 12, Left = 64, Right = 16, Top = 30, Bottom = 40;
    static ImmutableSolidColorBrush C(string key) => ViewLook.Current.Colours.Brush(key);
    static readonly ImmutableDashStyle Dotted = new([1, 2], 0), Dashed = new([4, 3], 0);

    static FormattedText Text(string s, IBrush brush) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, TextSize * PresetBrushes.TextScale, brush);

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

    public override void Render(DrawingContext ctx)
    {
        var ink = C("color_diagram_text");
        ctx.FillRectangle(C("color_diagram_bg"), new Rect(Bounds.Size));
        var plot = new Rect(Left, Top, Math.Max(1, Bounds.Width - Left - Right), Math.Max(1, Bounds.Height - Top - Bottom));
        ctx.FillRectangle(C("color_diagram_bg_graph"), plot);
        if (Points is not { Count: > 1 } pts) return;
        var x = MeasurementChartAxis.Of(pts.Select(p => p.Range).ToList());
        var y = MeasurementChartAxis.Of(pts.Select(p => p.Drop).Append(0).ToList());
        if (x is null || y is null) return;
        Point At(BallisticPoint p) => new(x.Map(p.Range, plot.Left, plot.Right), y.Map(p.Drop, plot.Bottom, plot.Top));

        var grid = PresetBrushes.Pen(C("color_diagram_default_div"), 1, Dotted);
        foreach (var v in y.Ticks())
        {
            var py = Math.Round(y.Map(v, plot.Bottom, plot.Top)) + 0.5;
            ctx.DrawLine(grid, new Point(plot.Left, py), new Point(plot.Right, py));
            var t = Text(y.Label(v), ink);
            ctx.DrawText(t, new Point(plot.Left - 6 - t.Width, py - t.Height / 2));
        }
        foreach (var v in x.Ticks())
        {
            var px = Math.Round(x.Map(v, plot.Left, plot.Right)) + 0.5;
            ctx.DrawLine(grid, new Point(px, plot.Top), new Point(px, plot.Bottom));
            var t = Text(x.Label(v), ink);
            ctx.DrawText(t, new Point(px - t.Width / 2, plot.Bottom + 4));
        }
        ctx.DrawRectangle(null, PresetBrushes.Pen(C("color_diagram_border_light"), 1), plot);
        // the line of sight
        var sight = Math.Round(y.Map(0, plot.Bottom, plot.Top)) + 0.5;
        ctx.DrawLine(PresetBrushes.Pen(ink, 1), new Point(plot.Left, sight), new Point(plot.Right, sight));
        var xt = Text(Strings.Format("Ballistic_ColRange", RangeUnit), ink);
        ctx.DrawText(xt, new Point(plot.Center.X - xt.Width / 2, plot.Bottom + 6 + xt.Height));
        var yt = Text(Strings.Format("Ballistic_ColDrop", DropUnit), ink);
        ctx.DrawText(yt, new Point(4, plot.Top - yt.Height - 6));

        var vel = C("color_diagram_velocity");
        var solid = PresetBrushes.Pen(vel, 2);
        var dashed = PresetBrushes.Pen(vel, 2, Dashed);
        for (int i = 1; i < pts.Count; i++)
            ctx.DrawLine(pts[i].Subsonic ? dashed : solid, At(pts[i - 1]), At(pts[i]));
    }
}
