// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>A cell of the burn rate chart's ranked list that is drawn for its line.</summary>
public abstract class BurnRateCell : Control
{
    public static readonly StyledProperty<BurnRateLineViewModel?> LineProperty =
        AvaloniaProperty.Register<BurnRateCell, BurnRateLineViewModel?>(nameof(Line));

    public BurnRateLineViewModel? Line { get => GetValue(LineProperty); set => SetValue(LineProperty, value); }

    static BurnRateCell() => AffectsRender<BurnRateCell>(LineProperty, TextElement.ForegroundProperty);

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
}

/// <summary>The powder's factor on the shade Gordon's table gives its line, in the color preset's burn chart colors.</summary>
public sealed class BurnRateValue : BurnRateCell, IPresetColourKeys
{
    public IReadOnlyList<string> PresetKeys => DrawnKeys;
    static readonly string[] DrawnKeys = ["color_burnchart_fast", "color_burnchart_mid", "color_burnchart_slow", "color_burnchart_text"];

    // the shades of a whole list, made once per length and preset: every line on the screen asks for one of them
    static (int Count, PresetColours Look, IReadOnlyList<string> Shades)? _shades;

    static IReadOnlyList<string> Shades(int count, PresetColours look)
    {
        if (_shades is { } s && s.Count == count && ReferenceEquals(s.Look, look)) return s.Shades;
        var made = BurnRateChartView.ShadesFor(count, look);
        _shades = (count, look, made);
        return made;
    }

    public override void Render(DrawingContext ctx)
    {
        if (Line is not { } l) return;
        var look = ViewLook.Current.Colours;
        var shades = Shades(l.Count, look);
        if (l.Index < shades.Count) ctx.FillRectangle(PresetBrushes.Hex(shades[l.Index]), new Rect(Bounds.Size));
        var text = new FormattedText(l.ValueText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default,
            TextElement.GetFontSize(this), look.Brush("color_burnchart_text"));
        ctx.DrawText(text, new Point((Bounds.Width - text.Width) / 2, (Bounds.Height - text.Height) / 2));
    }
}

/// <summary>Where the powder stands between the slowest (left) and the fastest (right) one: a dot on a logarithmic scale, so
/// the same step is the same percentage everywhere, and an upright line through all lines at the selected powder.</summary>
public sealed class BurnRatePosition : BurnRateCell
{
    internal const double Dot = 4;   // radius

    /// <summary>The middle of the dot for a position of 0..1.</summary>
    internal static double At(double position, double width) => Dot + position * Math.Max(0, width - 2 * Dot);

    public static readonly StyledProperty<double?> ReferenceProperty =
        AvaloniaProperty.Register<BurnRatePosition, double?>(nameof(Reference));

    /// <summary>The selected powder's position; null without one.</summary>
    public double? Reference { get => GetValue(ReferenceProperty); set => SetValue(ReferenceProperty, value); }

    static BurnRatePosition() => AffectsRender<BurnRatePosition>(ReferenceProperty);

    public override void Render(DrawingContext ctx)
    {
        if (Line is not { } l || Bounds.Width < 6 * Dot) return;
        var brush = TextElement.GetForeground(this) ?? Brushes.Gray;
        double w = Bounds.Width, h = Bounds.Height, y = Math.Round(h / 2);
        using (ctx.PushOpacity(0.2)) ctx.FillRectangle(brush, new Rect(0, y, w, 1));
        if (Reference is { } r)
            using (ctx.PushOpacity(0.6)) ctx.FillRectangle(brush, new Rect(Math.Round(At(r, w)), 0, 1, h));
        ctx.DrawEllipse(brush, null, new Point(At(l.Position, w), y + 0.5), Dot, Dot);
    }
}
