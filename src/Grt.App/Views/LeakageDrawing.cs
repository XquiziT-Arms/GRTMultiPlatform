// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Grt.App.ViewModels;
using Grt.Engine;

namespace Grt.App.Views;

/// <summary>The barrel drawing in the gas leakage editor (GRT's dia/RenderLeakage, simplified: side view, no zoom, no
/// 3D): steel walls, the bore, the chamber shaded, each opening at its true place and width with a dimension line
/// from the bolt face; the selected leak in the preset's selection color, leaks with errors gray. A press on an
/// opening or its label raises LeakClicked; LeakageLayout does the geometry. The text, dimension lines, selection and
/// paper follow the color preset, the text size View ▸ Diagram size.</summary>
public sealed class LeakageDrawing : Control
{
    public static readonly StyledProperty<LeakagePicture?> PictureProperty =
        AvaloniaProperty.Register<LeakageDrawing, LeakagePicture?>(nameof(Picture));

    static LeakageDrawing()
    {
        AffectsRender<LeakageDrawing>(PictureProperty);
        AffectsMeasure<LeakageDrawing>(PictureProperty);
    }

    public LeakagePicture? Picture { get => GetValue(PictureProperty); set => SetValue(PictureProperty, value); }

    /// <summary>The index (in Picture.Leaks) of the leak pressed on.</summary>
    public event Action<int>? LeakClicked;

    const double Wall = 6;

    const double TextSize = 12;

    // The barrel's steel and the gas (the same on paper and screen), GRT's orange opening, gray for a leak in error.
    // Immutable: the type initializer may first run off the UI thread
    static readonly IBrush Steel = new ImmutableSolidColorBrush(Color.Parse("#7D7D7D"));
    static readonly IBrush Bore = new ImmutableSolidColorBrush(Color.Parse("#3A3A3A"));
    static readonly IBrush Chamber = new ImmutableSolidColorBrush(Color.Parse("#555555"));
    static readonly IBrush Opening = new ImmutableSolidColorBrush(Color.Parse("#F0962E"));
    static readonly IBrush Errored = new ImmutableSolidColorBrush(Color.Parse("#8A8A8A"));

    /// <summary>The preset's brushes: the paper, the text and dimension lines, the selected leak.</summary>
    sealed class Palette(PresetColours c)
    {
        public readonly IBrush Bg = c.Brush("color_drawing_bg"), Ink = c.Brush("color_drawing_text"), Chosen = c.Brush("color_drawing_selected");
        public readonly IPen Dim = new ImmutablePen(c.Brush("color_drawing_dimensions"), 1);
    }

    static readonly ConditionalWeakTable<PresetColours, Palette> Palettes = new();
    static Palette PaletteFor() => Palettes.GetValue(PresetBrushes.For(print: false), c => new Palette(c));

    /// <summary>The layout for the shown preset and text size: label widths as the labels are drawn.</summary>
    LeakageLayout Layout(LeakagePicture p, Size size) =>
        LeakageLayout.Of(p, size, PresetBrushes.TextScale, text => Text(text, Brushes.Black).Width);

    /// <summary>The layout as drawn now (tests), or null without a picture.</summary>
    public LeakageLayout? CurrentLayout => Picture is { } p ? Layout(p, Bounds.Size) : null;

    /// <summary>As tall as the barrel and all its label rows; the window scrolls it when they don't fit.</summary>
    protected override Size MeasureOverride(Size available) =>
        Picture is { } p && !double.IsInfinity(available.Width) ? new(0, Layout(p, available).Height) : default;

    public override void Render(DrawingContext ctx)
    {
        var k = PaletteFor();
        ctx.FillRectangle(k.Bg, new Rect(Bounds.Size));   // and presses anywhere reach OnPointerPressed
        if (Picture is not { } p) return;
        var lay = Layout(p, Bounds.Size);
        if (lay.IsEmpty)
        {
            ctx.DrawText(Text(Strings.Get("Leak_NoCaliber"), k.Ink), new Point(LeakageLayout.Margin, LeakageLayout.Top));
            return;
        }
        ctx.FillRectangle(Steel, lay.Barrel.Inflate(new Thickness(0, Wall)));
        ctx.FillRectangle(Bore, lay.Barrel);
        ctx.FillRectangle(Chamber, lay.Chamber);
        foreach (var o in lay.DrawOrder)
        {
            var leak = p.Leaks[o.Index];
            var brush = o.Index == p.Selected ? k.Chosen : leak.HasError ? Errored : Opening;
            if (leak.Type == Leak.HoleRound) ctx.DrawEllipse(brush, null, o.Shape.Center, o.Shape.Width / 2, o.Shape.Height / 2);
            else ctx.FillRectangle(brush, o.Shape);
            double y = o.Label.Y;   // the dimension line runs along the row's top, over the text
            ctx.DrawLine(k.Dim, new Point(o.Shape.X, lay.Barrel.Bottom + Wall), new Point(o.Shape.X, y));
            ctx.DrawLine(k.Dim, new Point(lay.Barrel.X, y), new Point(o.Shape.X, y));
            ctx.DrawText(Text(o.Text, brush == Opening ? k.Ink : brush), new Point(o.Label.X + 3, o.Label.Y + 2));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Picture is { } p && Layout(p, Bounds.Size).HitTest(e.GetPosition(this)) is int i)
        {
            LeakClicked?.Invoke(i);
            e.Handled = true;
        }
    }

    static FormattedText Text(string s, IBrush brush) => PresetBrushes.Label(s, brush, TextSize * PresetBrushes.TextScale);
}
