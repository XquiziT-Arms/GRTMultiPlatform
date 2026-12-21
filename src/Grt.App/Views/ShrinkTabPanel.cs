// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;

namespace Grt.App.Views;

/// <summary>
/// GRT's tab strip: one row, never wrapping. When the headers don't fit, the widest ones shrink to an
/// equal share of the room (the narrow ones keep their size), and their titles trim. Unlike GRT, headers
/// stop shrinking at <see cref="MinTabWidth"/>; past that the strip scrolls with the mouse wheel and
/// always scrolls the selected tab into view. With <see cref="MinTitle"/> set, the minimum is instead the width the
/// tab would have with that title. <see cref="Offset"/>, <see cref="ScrollMaximum"/> and
/// <see cref="ViewportWidth"/> drive a scroll bar.
/// </summary>
public sealed class ShrinkTabPanel : Panel
{
    public const double MinTabWidth = 64;
    const double WheelStep = 48;

    double[] _widths = [];
    double _viewWidth;
    double _offset, _scrollMaximum;
    bool _revealSelected = true;   // on the next arrange (a new tab may not be measured yet)

    /// <summary>When set, no tab shrinks below the width it would have with this title (its trimming title text
    /// swapped for this one).</summary>
    public static readonly StyledProperty<string?> MinTitleProperty =
        AvaloniaProperty.Register<ShrinkTabPanel, string?>(nameof(MinTitle));

    public static readonly DirectProperty<ShrinkTabPanel, double> OffsetProperty =
        AvaloniaProperty.RegisterDirect<ShrinkTabPanel, double>(nameof(Offset), p => p.Offset, (p, v) => p.Offset = v);

    public static readonly DirectProperty<ShrinkTabPanel, double> ScrollMaximumProperty =
        AvaloniaProperty.RegisterDirect<ShrinkTabPanel, double>(nameof(ScrollMaximum), p => p.ScrollMaximum);

    public static readonly DirectProperty<ShrinkTabPanel, double> ViewportWidthProperty =
        AvaloniaProperty.RegisterDirect<ShrinkTabPanel, double>(nameof(ViewportWidth), p => p.ViewportWidth);

    public string? MinTitle { get => GetValue(MinTitleProperty); set => SetValue(MinTitleProperty, value); }

    /// <summary>How far the strip is scrolled to the right.</summary>
    public double Offset
    {
        get => _offset;
        set { if (SetAndRaise(OffsetProperty, ref _offset, Clamp(value))) InvalidateArrange(); }
    }

    /// <summary>The largest <see cref="Offset"/>; 0 when every tab fits.</summary>
    public double ScrollMaximum { get => _scrollMaximum; private set => SetAndRaise(ScrollMaximumProperty, ref _scrollMaximum, value); }

    /// <summary>The width of the strip that shows.</summary>
    public double ViewportWidth => _viewWidth;

    static ShrinkTabPanel()
    {
        AffectsMeasure<ShrinkTabPanel>(MinTitleProperty);
        TabItem.IsSelectedProperty.Changed.AddClassHandler<TabItem>((t, e) =>
        {
            if (e.NewValue is true && t.GetVisualParent() is ShrinkTabPanel p) { p._revealSelected = true; p.InvalidateArrange(); }
        });
    }

    public ShrinkTabPanel() => ClipToBounds = true;

    double Extent => _widths.Sum();

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = Children;
        var natural = new double[children.Count];
        for (var i = 0; i < children.Count; i++)
        {
            children[i].Measure(new Size(double.PositiveInfinity, availableSize.Height));
            natural[i] = children[i].DesiredSize.Width;
        }

        var cap = Cap(natural, availableSize.Width);
        _widths = new double[children.Count];
        double height = 0;
        for (var i = 0; i < children.Count; i++)
        {
            _widths[i] = Math.Min(natural[i], Math.Max(cap, MinWidthOf(children[i], natural[i])));
            if (_widths[i] < natural[i]) children[i].Measure(new Size(_widths[i], availableSize.Height));
            height = Math.Max(height, children[i].DesiredSize.Height);
        }
        return new Size(Math.Min(Extent, availableSize.Width), height);
    }

    /// <summary>The narrowest <paramref name="child"/> may get; <paramref name="natural"/> is its unshrunk width.</summary>
    double MinWidthOf(Control child, double natural)
    {
        var title = MinTitle is null ? null
            : child.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.TextTrimming != TextTrimming.None);
        if (title is null) return MinTabWidth;
        var text = new TextLayout(MinTitle, new Typeface(title.FontFamily, title.FontStyle, title.FontWeight, title.FontStretch),
            title.FontSize, null).WidthIncludingTrailingWhitespace;
        var titleChrome = title.Padding.Left + title.Padding.Right + title.Margin.Left + title.Margin.Right;
        return natural - title.DesiredSize.Width + text + titleChrome;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // a resize keeps the selected tab in view, unless it was already scrolled out
        var selected = IndexOfSelected();
        var keep = _revealSelected || finalSize.Width != _viewWidth && IsInView(selected);
        _revealSelected = false;
        if (_viewWidth != finalSize.Width)
        {
            var old = _viewWidth;
            _viewWidth = finalSize.Width;
            RaisePropertyChanged(ViewportWidthProperty, old, _viewWidth);
        }
        ScrollMaximum = Math.Max(0, Extent - _viewWidth);
        Offset = Offset;
        if (keep) Reveal(selected);

        var x = -Offset;
        for (var i = 0; i < Children.Count && i < _widths.Length; i++)
        {
            Children[i].Arrange(new Rect(x, 0, _widths[i], finalSize.Height));
            x += _widths[i];
        }
        return finalSize;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Extent <= _viewWidth) return;
        // wheel down or a trackpad swipe left scrolls right
        Offset -= (e.Delta.Y + e.Delta.X) * WheelStep;
        e.Handled = true;
    }

    /// <summary>Scrolls just far enough that the tab at <paramref name="index"/> is fully visible.</summary>
    void Reveal(int index)
    {
        if (index < 0 || index >= _widths.Length) return;
        var left = _widths.Take(index).Sum();
        var right = left + _widths[index];
        if (left < Offset) Offset = left;
        else if (right > Offset + _viewWidth) Offset = right - _viewWidth;
    }

    bool IsInView(int index)
    {
        if (index < 0 || index >= _widths.Length) return false;
        var left = _widths.Take(index).Sum();
        return left >= Offset - 0.5 && left + _widths[index] <= Offset + _viewWidth + 0.5;
    }

    int IndexOfSelected()
    {
        for (var i = 0; i < Children.Count; i++)
            if (Children[i] is TabItem { IsSelected: true }) return i;
        return -1;
    }

    double Clamp(double offset) => Math.Clamp(offset, 0, Math.Max(0, Extent - _viewWidth));

    /// <summary>The largest width each header may take so they all fit in <paramref name="room"/>.</summary>
    static double Cap(double[] natural, double room)
    {
        if (double.IsInfinity(room) || natural.Sum() <= room) return double.PositiveInfinity;
        var sorted = natural.OrderBy(w => w).ToArray();
        for (var k = 0; k < sorted.Length; k++)
        {
            var share = room / (sorted.Length - k);
            if (sorted[k] > share) return share;
            room -= sorted[k];
        }
        return double.PositiveInfinity;
    }
}
