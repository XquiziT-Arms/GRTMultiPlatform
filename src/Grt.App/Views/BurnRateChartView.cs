// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>GRT's InnerBallistikBurnRateChart, drawn: the header row (IsHeader) or the
/// rows. Row height = the small text's line height × 2.5; the left value column as wide as "  0.0000  " and shaded
/// with the row's color; one equal column per maker (wider where a name needs it) on the listbox's alternating backgrounds, the name bold above
/// "[lot]", a dotted line down the center of an empty cell. The color preset's colors, the text at the diagram text size.</summary>
public sealed class BurnRateChartView : Control, IPresetColourKeys
{
    /// <summary>The preset keys it draws in, for the Appearance window's pick mode.</summary>
    public IReadOnlyList<string> PresetKeys => DrawnKeys;
    static readonly string[] DrawnKeys =
    [
        "color_burnchart_fast", "color_burnchart_line", "color_burnchart_mid", "color_burnchart_slow",
        "color_burnchart_text", "color_listbox_bg", "color_listbox_bg_alt", "color_listbox_text",
        "color_listbox_title_bg", "color_listbox_title_border"
    ];

    public static readonly StyledProperty<BurnRateTable?> TableProperty =
        AvaloniaProperty.Register<BurnRateChartView, BurnRateTable?>(nameof(Table));

    public static readonly StyledProperty<bool> IsHeaderProperty =
        AvaloniaProperty.Register<BurnRateChartView, bool>(nameof(IsHeader));

    static BurnRateChartView()
    {
        AffectsRender<BurnRateChartView>(TableProperty, IsHeaderProperty);
        AffectsMeasure<BurnRateChartView>(TableProperty, IsHeaderProperty);
    }

    public BurnRateTable? Table { get => GetValue(TableProperty); set => SetValue(TableProperty, value); }
    public bool IsHeader { get => GetValue(IsHeaderProperty); set => SetValue(IsHeaderProperty, value); }

    const double TextSize = 12;
    static readonly Typeface Bold = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);

    // the active preset's colors (GRT's burn chart and listbox keys) and the diagram text size
    static PresetColours Look => ViewLook.Current.Colours;
    static IBrush TextBrush => Look.Brush("color_burnchart_text");
    static IBrush Bg => Look.Brush("color_listbox_bg");
    static IBrush BgAlt => Look.Brush("color_listbox_bg_alt");
    static IBrush TitleBg => Look.Brush("color_listbox_title_bg");
    static IBrush TitleText => Look.Brush("color_listbox_text");
    static readonly ImmutableDashStyle Dotted = new([1, 2], 0);
    static IPen LinePen => PresetBrushes.Pen(Look.Brush("color_burnchart_line"), 1, Dotted);
    static IPen TitleBorder => PresetBrushes.Pen(Look.Brush("color_listbox_title_border"), 1);

    static FormattedText Text(string s, IBrush brush, Typeface? face = null) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face ?? Typeface.Default,
            TextSize * ViewLook.Current.Sizes.Gui, brush);   // an on-screen list: the GUI size, not the diagram's

    /// <summary>One "#rrggbb" per row: GRT's burn chart colors of the preset, fast (top) to slow.</summary>
    public static IReadOnlyList<string> ShadesFor(int rows, PresetColours c) =>
        BurnRateChart.Shades(rows, c.Hex("color_burnchart_fast"), c.Hex("color_burnchart_mid"), c.Hex("color_burnchart_slow"));

    public double RowHeight => Math.Round(Text("Ag", TextBrush).Height * 2.5);
    public double ValueWidth => Math.Ceiling(Text("  0.0000  ", TextBrush).WidthIncludingTrailingWhitespace);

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

    void OnLookChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>As wide as the columns need (<see cref="NaturalWidth"/>): the window's scroll viewer stretches it to its
    /// width, or scrolls sideways when the columns need more.</summary>
    protected override Size MeasureOverride(Size availableSize) =>
        new(NaturalWidth, IsHeader ? RowHeight : (Table?.Rows.Count ?? 0) * RowHeight);

    // a column's room beyond its widest text, so neighbouring names don't touch
    const double ColumnPad = 8;

    (BurnRateTable Table, double Size, double[] Needs)? _needs;

    /// <summary>Each maker column's width for its widest text: the maker's name in the header, a powder's bold name or
    /// its "[lot]" in the rows.</summary>
    internal double[] Needs()
    {
        if (Table is not { } t) return [];
        var size = ViewLook.Current.Sizes.Gui;
        if (_needs is { } n && ReferenceEquals(n.Table, t) && n.Size == size) return n.Needs;
        var needs = new double[t.Makers.Count];
        for (int c = 0; c < needs.Length; c++) needs[c] = Text(t.Makers[c], TitleText).WidthIncludingTrailingWhitespace;
        foreach (var row in t.Rows)
            for (int c = 0; c < row.Cells.Count && c < needs.Length; c++)
                if (row.Cells[c] is { } cell)
                    needs[c] = Math.Max(needs[c], Math.Max(Text(cell.Name, TextBrush, Bold).WidthIncludingTrailingWhitespace,
                        Text(cell.Lot, TextBrush).WidthIncludingTrailingWhitespace));
        for (int c = 0; c < needs.Length; c++) needs[c] = Math.Ceiling(needs[c] + ColumnPad);
        _needs = (t, size, needs);
        return needs;
    }

    /// <summary>The value column and every maker column at its widest text's width.</summary>
    public double NaturalWidth => ValueWidth + Needs().Sum();

    /// <summary>The maker columns' widths across <paramref name="width"/>: GRT's equal columns while every text fits in
    /// one; else each column its text's width plus an equal share of what is left, so no name
    /// or "[lot]" is cut. Narrower than <see cref="NaturalWidth"/>, the view scrolls.</summary>
    internal double[] ColumnWidths(double width)
    {
        var needs = Needs();
        if (needs.Length == 0) return [];
        var room = Math.Max(0, width - ValueWidth);
        var share = room / needs.Length;
        if (needs.Max() <= share) return needs.Select(_ => share).ToArray();
        var extra = Math.Max(0, room - needs.Sum()) / needs.Length;
        return needs.Select(n => n + extra).ToArray();
    }

    /// <summary>Centered on (cx, cy), but never starting left of <paramref name="left"/>: a text wider than its column
    /// shows its start.</summary>
    static void Centred(DrawingContext ctx, FormattedText t, double cx, double cy, double left = double.MinValue) =>
        ctx.DrawText(t, new Point(Math.Max(left, cx - t.Width / 2), cy - t.Height / 2));

    public override void Render(DrawingContext ctx)
    {
        if (Table is not { } t) return;
        double h = RowHeight;
        var widths = ColumnWidths(Bounds.Width);
        var lefts = new double[widths.Length];
        for (int c = 1; c < widths.Length; c++) lefts[c] = lefts[c - 1] + widths[c - 1];
        // the value column stays in view when the view scrolls sideways: drawn last, over the maker columns
        double vx = Math.Clamp(ValueOffset, 0, Math.Max(0, Bounds.Width - ValueWidth));
        if (IsHeader)
        {
            ctx.FillRectangle(TitleBg, new Rect(Bounds.Size));
            for (int c = 0; c < t.Makers.Count; c++)
            {
                double x = ValueWidth + lefts[c], cw = widths[c];
                ctx.DrawLine(TitleBorder, new Point(x + 0.5, 0), new Point(x + 0.5, h));
                using (ctx.PushClip(new Rect(x + 1, 0, Math.Max(0, cw - 2), h)))
                    Centred(ctx, Text(t.Makers[c], TitleText), x + cw / 2, h / 2, x + 2);
            }
            ctx.FillRectangle(TitleBg, new Rect(vx, 0, ValueWidth, h));
            ctx.DrawLine(TitleBorder, new Point(vx + ValueWidth + 0.5, 0), new Point(vx + ValueWidth + 0.5, h));
            Centred(ctx, Text(t.Header, TitleText), vx + ValueWidth / 2, h / 2);
            return;
        }
        var shades = ShadesFor(t.Rows.Count, Look);
        for (int r = 0; r < t.Rows.Count; r++)
        {
            var row = t.Rows[r];
            double y = r * h, cy = y + h / 2;
            var shade = r < shades.Count ? PresetBrushes.Hex(shades[r]) : Bg;
            ctx.FillRectangle(r % 2 == 0 ? Bg : BgAlt, new Rect(ValueWidth, y, Math.Max(0, Bounds.Width - ValueWidth), h));
            for (int c = 0; c < row.Cells.Count && c < widths.Length; c++)
            {
                double x = ValueWidth + lefts[c], cw = widths[c];
                double cx = Math.Floor(x + cw / 2) + 0.5;
                if (row.Cells[c] is { } cell)
                {
                    // each column is as wide as its widest text; the clip only keeps a stray pixel in its column
                    using (ctx.PushClip(new Rect(x, y, cw, h)))
                    {
                        Centred(ctx, Text(cell.Name, TextBrush, Bold), cx, cy - h / 5, x + 2);
                        Centred(ctx, Text(cell.Lot, TextBrush), cx, cy + h / 5, x + 2);
                    }
                }
                else ctx.DrawLine(LinePen, new Point(cx, y), new Point(cx, y + h));
            }
            ctx.FillRectangle(shade, new Rect(vx, y, ValueWidth, h));
            Centred(ctx, Text(row.Value, TextBrush), vx + ValueWidth / 2, cy);
        }
    }

    double _valueOffset;

    /// <summary>How far the window has scrolled the view sideways: the value column is drawn that far in, so it stays at
    /// the left edge.</summary>
    public double ValueOffset
    {
        get => _valueOffset;
        set { if (_valueOffset != value) { _valueOffset = value; InvalidateVisual(); } }
    }
}
