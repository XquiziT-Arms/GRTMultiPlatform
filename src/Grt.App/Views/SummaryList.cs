// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>One of GRT's result-value lists: "label:" then the value in a column, both in the quantity's color.
/// When the list is narrower than it wants, the labels give up room first (cut with "…", full text in the tooltip),
/// so the numbers stay whole (a long label like "Bullet Lead Time 10% pmax (BLT)" cut every value to "525…").
/// A row with a changeable unit (pressure, velocity, energy, impulse, force) has GRT's ruler after its value, shown
/// only while the mouse is over that row; a click cycles that quantity's result unit through <see cref="ChangeUnit"/>.
/// As in Gordon's (paintTextList keeps a switchUnit rect per such row: the value column, widest value, plus the ruler;
/// EventMouseMove/EventMouseDown hit it), the whole value and its ruler are one target: the mouse over it gets a hand
/// cursor and a highlight, and a click anywhere on it changes the unit.</summary>
public sealed class SummaryList : Panel
{
    public const double LabelGap = 8, RightMargin = 16, MinRowHeight = 17, RulerWidth = 16;
    const int Cells = 3;   // a row's children: the label, the value, the ruler (an empty Border without one)

    public static readonly StyledProperty<System.Collections.IEnumerable?> RowsProperty =
        AvaloniaProperty.Register<SummaryList, System.Collections.IEnumerable?>(nameof(Rows));

    /// <summary>The ruler's command: the row's <see cref="SummaryRow.Unit"/> is its parameter.</summary>
    public static readonly StyledProperty<ICommand?> ChangeUnitProperty =
        AvaloniaProperty.Register<SummaryList, ICommand?>(nameof(ChangeUnit));

    /// <summary>The list's SummaryRows (untyped so the item template can bind its whole DataContext).</summary>
    public System.Collections.IEnumerable? Rows
    {
        get => GetValue(RowsProperty);
        set => SetValue(RowsProperty, value);
    }

    public ICommand? ChangeUnit
    {
        get => GetValue(ChangeUnitProperty);
        set => SetValue(ChangeUnitProperty, value);
    }

    // the whole list, gaps included, sees the mouse: the ruler follows the row under it
    public SummaryList() => Background = Brushes.Transparent;

    double _label, _value, _row;   // the widest label and value and the row height, from the last measure
    double _hotLeft, _hotRight;   // the value-and-ruler target's left and right edges, from the last arrange
    int _hover = -1;   // the row under the mouse, -1 for none
    int _hot = -1;   // the row whose value-and-ruler target the mouse is over, -1 for none

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RowsProperty) Build();
    }

    // The rows' cells are reused: a new compute changes their text and color, not the controls.
    void Build()
    {
        var rows = Rows?.OfType<SummaryRow>().ToList() ?? [];
        while (Children.Count > rows.Count * Cells) Children.RemoveAt(Children.Count - 1);
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            int at = i * Cells;
            if (at == Children.Count)
            {
                Children.Add(Cell("label"));
                Children.Add(Cell("value"));
                Children.Add(Ruler(r));
            }
            else if (r.HasRuler != Children[at + 2] is Button) Children[at + 2] = Ruler(r);
            var label = (TextBlock)Children[at];
            Show(label, r, r.Label + ":");
            ToolTip.SetTip(label, r.Label);
            Show((TextBlock)Children[at + 1], r, r.Value);
            Children[at + 2].Tag = r.Unit;
        }
        Hover(_hover);   // new rows (a changed unit) under a resting mouse keep their ruler
        if (_hot >= 0 && (_hot * Cells + Cells - 1 >= Children.Count || Children[_hot * Cells + Cells - 1] is not Button)) Hot(-1);
        else Tint();
    }

    static TextBlock Cell(string part)
    {
        var t = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        t.Classes.Add(part);
        return t;
    }

    static void Show(TextBlock t, SummaryRow r, string text)
    {
        t.Text = text;
        t.Classes.Set("pressure", r.IsPressure);
        t.Classes.Set("velocity", r.IsVelocity);
        t.Classes.Set("energy", r.IsEnergy);
        t.Classes.Set("time", r.IsTime);
    }

    /// <summary>GRT's ruler after a value with a changeable unit (looks as the property grid's: classes "ruler icon",
    /// styled by the host); hidden until the mouse is over its row. An empty Border where the row has none. The row's
    /// quantity is the Tag, set by <see cref="Build"/>.</summary>
    Control Ruler(SummaryRow r)
    {
        if (!r.HasRuler) return new Border { IsHitTestVisible = false };
        var icon = new PathIcon { Data = Application.Current!.TryFindResource("IconRuler", out var g) ? g as Geometry : null };
        var b = new Button { Content = icon, IsVisible = false, IsTabStop = false, Classes = { "ruler", "icon" } };
        ToolTip.SetTip(b, Strings.Get("Field_ChangeUnit"));
        b.Click += (_, _) => { if (b.Tag is Quantity q && ChangeUnit is { } c && c.CanExecute(q)) c.Execute(q); };
        return b;
    }

    /// <summary>The rulers of row <paramref name="row"/> show, every other row's hides.</summary>
    void Hover(int row)
    {
        _hover = row;
        for (int i = Cells - 1; i < Children.Count; i += Cells)
            if (Children[i] is Button b) b.IsVisible = i / Cells == row;
    }

    /// <summary>The row whose value or ruler is at <paramref name="p"/> when that row has a ruler, else -1.</summary>
    int HotRow(Point p)
    {
        if (_row <= 0 || p.Y < 0 || p.X < _hotLeft || p.X >= _hotRight) return -1;
        int row = (int)(p.Y / _row), ruler = row * Cells + Cells - 1;
        return ruler < Children.Count && Children[ruler] is Button ? row : -1;
    }

    /// <summary>Gordon's highlight: the hand cursor, and the value and ruler of <paramref name="row"/> on a tint.</summary>
    void Hot(int row)
    {
        if (row == _hot) return;
        _hot = row;
        Cursor = row >= 0 ? new Cursor(StandardCursorType.Hand) : null;
        Tint();
    }

    /// <summary>The hot row's value and ruler get the accent tint, every other row's none.</summary>
    void Tint()
    {
        var tint = _hot >= 0 && this.TryFindResource("GrtAccentSoft", ActualThemeVariant, out var f) ? f as IBrush : null;
        for (int i = 0; i + Cells - 1 < Children.Count; i += Cells)
        {
            var brush = i / Cells == _hot ? tint : null;
            ((TextBlock)Children[i + 1]).Background = brush;
            if (Children[i + Cells - 1] is Button b) b.Background = brush ?? Brushes.Transparent;
        }
    }

    /// <summary>Changes the unit of <paramref name="row"/>'s quantity, as its ruler does.</summary>
    void Change(int row)
    {
        if (Children[row * Cells + Cells - 1].Tag is Quantity q && ChangeUnit is { } c && c.CanExecute(q)) c.Execute(q);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        Hover(_row > 0 && p.Y >= 0 ? (int)(p.Y / _row) : -1);
        Hot(HotRow(p));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Hover(-1);
        Hot(-1);
    }

    // a press on the value text (the ruler handles its own) changes the unit, as Gordon's EventMouseDown does
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        int row = HotRow(e.GetPosition(this));
        if (row < 0) return;
        e.Handled = true;
        Change(row);
    }

    /// <summary>The label and value column widths for a list whose widest label and value are
    /// <paramref name="label"/> and <paramref name="value"/>, in <paramref name="width"/>: both whole when they fit,
    /// else the label shrinks and the value keeps its width (unless even the value alone does not fit).</summary>
    public static (double Label, double Value) Split(double label, double value, double width) => Split(label, value, width, RightMargin);

    static (double Label, double Value) Split(double label, double value, double width, double margin)
    {
        if (!double.IsFinite(width) || width >= label + LabelGap + value + margin) return (label, value);
        double room = Math.Max(0, width - LabelGap - margin);
        double v = Math.Min(value, room);
        return (room - v, v);
    }

    /// <summary>The ruler's width at View ▸ Text size, and the row's right margin: GRT's 16, or the ruler when the
    /// text is enlarged (the ruler sits in that margin, right after the widest value, so a list without one lays out
    /// as before).</summary>
    (double Ruler, double Margin) Edge()
    {
        double ruler = RulerWidth * ViewLook.Current.Sizes.Gui;
        return (ruler, Math.Max(RightMargin, ruler));
    }

    protected override Size MeasureOverride(Size available)
    {
        _label = _value = 0;
        _row = MinRowHeight;
        var (ruler, margin) = Edge();
        for (int i = 0; i < Children.Count; i++)
        {
            var c = Children[i];
            c.Measure(Size.Infinity);
            switch (i % Cells)
            {
                case 0: _label = Math.Max(_label, c.DesiredSize.Width); break;
                case 1: _value = Math.Max(_value, c.DesiredSize.Width); break;
                default: continue;   // the ruler takes the row's height, never sets it
            }
            _row = Math.Max(_row, c.DesiredSize.Height);
        }
        int rows = (Children.Count + Cells - 1) / Cells;
        if (rows == 0) return default;
        var (lw, vw) = Split(_label, _value, available.Width, margin);
        for (int i = 0; i < Children.Count; i++)
            Children[i].Measure(new Size((i % Cells) switch { 0 => lw, 1 => vw, _ => ruler }, _row));
        return new Size(Math.Min(lw + LabelGap + vw + margin, available.Width), rows * _row);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (ruler, margin) = Edge();
        var (lw, _) = Split(_label, _value, final.Width, margin);
        double x = lw + LabelGap, vw = Math.Max(0, final.Width - x - margin);
        double rx = x + Math.Min(vw, _value);   // the ruler right after the widest value, in the margin
        _hotLeft = x;
        _hotRight = rx + ruler;
        for (int i = 0; i < Children.Count; i++)
        {
            double y = i / Cells * _row;
            Children[i].Arrange((i % Cells) switch
            {
                0 => new Rect(0, y, lw, _row),
                1 => new Rect(x, y, Math.Min(vw, _value), _row),   // no wider than the widest value: its tint meets the ruler
                _ => new Rect(rx, y, ruler, _row),
            });
        }
        return final;
    }
}
