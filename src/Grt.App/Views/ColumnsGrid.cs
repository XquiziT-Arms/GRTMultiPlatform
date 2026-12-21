// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Grt.App.Views;

/// <summary>A table's column widths, shared by its header and all its rows. The last column fills the rest of the
/// view; a column is never narrower than <see cref="MinWidth"/>.</summary>
public sealed class TableColumns(params double[] widths)
{
    public const double MinWidth = 40;
    readonly double[] _widths = [.. widths];
    double _viewport;

    public event Action? Changed;

    public int Count => _widths.Length;

    /// <summary>The visible width of the table; the last column stretches to it.</summary>
    public double Viewport
    {
        get => _viewport;
        set
        {
            if (Math.Abs(_viewport - value) < 0.5) return;
            _viewport = value;
            Changed?.Invoke();
        }
    }

    public double Width(int i) =>
        i < _widths.Length - 1 ? _widths[i] : Math.Max(_widths[i], _viewport - _widths[..^1].Sum());

    public void SetWidth(int i, double width)
    {
        _widths[i] = Math.Max(MinWidth, width);
        Changed?.Invoke();
    }
}

/// <summary>A grid whose columns follow the <see cref="TableColumns"/> set on it or an ancestor, with a thin line at each
/// column border, as in GRT's lists.</summary>
public class ColumnsGrid : Grid
{
    public static readonly AttachedProperty<TableColumns?> ColumnsProperty =
        AvaloniaProperty.RegisterAttached<ColumnsGrid, Control, TableColumns?>("Columns", inherits: true);

    public static readonly StyledProperty<IBrush?> LineBrushProperty =
        AvaloniaProperty.Register<ColumnsGrid, IBrush?>(nameof(LineBrush));

    public static void SetColumns(Control c, TableColumns? value) => c.SetValue(ColumnsProperty, value);
    public static TableColumns? GetColumns(Control c) => c.GetValue(ColumnsProperty);

    protected override Type StyleKeyOverride => typeof(Grid);

    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    TableColumns? _hooked;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ColumnsProperty) Hook();
        else if (change.Property == LineBrushProperty) UpdateLines();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Hook();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_hooked != null) _hooked.Changed -= Apply;
        _hooked = null;
    }

    void Hook()
    {
        var columns = TopLevel.GetTopLevel(this) != null ? GetColumns(this) : null;
        if (columns == _hooked) return;
        if (_hooked != null) _hooked.Changed -= Apply;
        _hooked = columns;
        if (columns != null) columns.Changed += Apply;
        Apply();
    }

    readonly List<Avalonia.Controls.Shapes.Rectangle> _lines = [];

    void Apply()
    {
        if (_hooked is not { } c) return;
        while (ColumnDefinitions.Count < c.Count) ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < c.Count; i++)
        {
            var w = new GridLength(c.Width(i));
            if (ColumnDefinitions[i].Width != w) ColumnDefinitions[i].Width = w;
        }
        // Panel.Render is sealed, so the border lines are 1px children at each column's right edge.
        while (_lines.Count < c.Count)
        {
            var line = new Avalonia.Controls.Shapes.Rectangle
            {
                Width = 1, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                IsHitTestVisible = false, Fill = LineBrush,
            };
            SetColumn(line, _lines.Count);
            _lines.Add(line);
            Children.Add(line);
        }
    }

    void UpdateLines()
    {
        foreach (var line in _lines) line.Fill = LineBrush;
    }
}
