// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using System.Text.RegularExpressions;
using Grt.Core.Report;

namespace Grt.App.Views;

/// <summary>Draws a parsed report page: TextBlocks with inline runs, a Grid per table (spans, shaded header cells,
/// cell borders), pictures from <see cref="Images"/>, a Separator per rule. Links raise <see cref="LinkClicked"/>.</summary>
public sealed class DokuPageView : StackPanel
{
    static readonly double[] HeadingSizes = [24, 20, 17, 15, 13];
    const double BodySize = 13;
    static readonly FontFamily Mono = new("Menlo, Consolas, DejaVu Sans Mono, monospace");

    /// <summary>The control for a picture, or null to leave it out.</summary>
    public Func<DokuImage, Control?>? Images { get; set; }

    /// <summary>The text size factor: a page on screen follows View ▸ Text size, the PDF stays at 1. Takes
    /// effect at the next <see cref="Show"/>.</summary>
    public double Scale { get; set; } = 1;

    /// <summary>The help search's words: every place on the page that holds them, ignoring case and runs of
    /// blanks, gets the hit list's marker colour. Null or blank marks nothing. Takes effect at the next <see cref="Show"/>.</summary>
    public string? Highlight { get; set; }

    /// <summary>The marker behind a search hit: the hit list's (HelpWindow.axaml).</summary>
    public static readonly IBrush HighlightBrush = new ImmutableSolidColorBrush(Color.Parse("#66FFC107"));

    public event Action<string>? LinkClicked;

    // The pictures on the shown page. Their decoded pixels live outside the garbage collector's view, so a
    // re-render (each edit, each resize) frees the old page's at once instead of letting them pile up.
    readonly List<Control> _pictures = [];

    /// <summary>Draws <paramref name="blocks"/> in place of the shown page; an empty list frees the pictures.</summary>
    public void Show(IReadOnlyList<DokuBlock> blocks)
    {
        FreePictures();
        Children.Clear();
        _blockControls.Clear();
        for (int i = 0; i < blocks.Count; i++)
        {
            if (Block(blocks[i]) is not { } c) continue;
            _blockControls[i] = c;
            // GRT: a left or right picture floats; the block after it sits beside it.
            if (blocks[i] is DokuImageBlock { Image.Align: DokuAlign.Left or DokuAlign.Right } img
                && i + 1 < blocks.Count && blocks[i + 1] is not DokuPageBreak && Block(blocks[i + 1]) is { } next)
            {
                _blockControls[i + 1] = next;
                c = new FloatPanel(c, next, img.Image.Align == DokuAlign.Right);
                i++;
            }
            Children.Add(c);
        }
    }

    readonly Dictionary<int, Control> _blockControls = [];

    /// <summary>The control drawing block <paramref name="index"/> of the shown page, or null when it draws nothing
    /// (the help search scrolls to it).</summary>
    public Control? BlockControl(int index) => _blockControls.GetValueOrDefault(index);

    /// <summary>A theme brush: the light and dark themes and a preset each set their own.</summary>
    static Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension Brush(string key) => new(key);

    void FreePictures()
    {
        foreach (var c in _pictures)
            if (c is Image { Source: IDisposable bitmap } image)
            {
                image.Source = null;
                bitmap.Dispose();
            }
        _pictures.Clear();
    }

    Control? MakePicture(DokuImage image)
    {
        if (Images?.Invoke(image) is not { } c) return null;
        _pictures.Add(c);
        return c;
    }

    Control? Block(DokuBlock b) => b switch
    {
        DokuHeading h => Heading(h),
        DokuParagraph p => Text(p.Inlines, margin: new Thickness(0, 0, 0, 8 * Scale)),
        DokuList l => ListOf(l),
        DokuTable t => TableOf(t),
        DokuImageBlock i => Picture(i.Image),
        DokuRule => new Separator { Margin = new Thickness(0, 8) },
        DokuPageBreak => new PageBreakMark(),
        _ => null,
    };

    /// <summary>The class a heading's text carries, so the printed pages keep it with the block after it.</summary>
    public const string HeadingClass = "heading";

    TextBlock Heading(DokuHeading h)
    {
        var tb = Text(h.Inlines, HeadingSizes[Math.Clamp(h.Level, 1, 5) - 1], true, new Thickness(0, 12 * Scale, 0, 6 * Scale));
        tb.Classes.Add(HeadingClass);
        return tb;
    }

    TextBlock Text(IReadOnlyList<DokuInline> inlines, double size = BodySize, bool bold = false, Thickness margin = default)
    {
        // selectable, so a page's text can be copied
        var tb = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, FontSize = size * Scale, Margin = margin, Inlines = new InlineCollection() };
        if (bold) tb.FontWeight = FontWeight.Bold;
        var marks = Marks(inlines);
        int at = 0;   // where the inline starts in the line's plain text (as Marks reads it)
        foreach (var i in inlines)
        {
            int length = PlainLength(i);
            switch (i)
            {
                case DokuText t:
                    foreach (var (from, to, marked) in Pieces(marks, at, t.Text.Length))
                    {
                        var run = RunOf(t.Text[from..to], t.Style);
                        if (marked) run.Background = HighlightBrush;
                        tb.Inlines!.Add(run);
                    }
                    break;
                case DokuBreak:
                    tb.Inlines!.Add(new LineBreak());
                    break;
                case DokuLink l:
                    var link = LinkOf(l);
                    if (length > 0 && marks.Any(m => m.Start < at + length && m.End > at)) link.Background = HighlightBrush;
                    tb.Inlines!.Add(new InlineUIContainer(link));
                    break;
                case DokuImageRun r when MakePicture(r.Image) is { } c:
                    tb.Inlines!.Add(new InlineUIContainer(c));
                    break;
            }
            at += length;
        }
        return tb;
    }

    /// <summary>An inline's length in the line's plain text: its text, a link's label, a break as one blank.</summary>
    static int PlainLength(DokuInline i) => i switch
    {
        DokuText t => t.Text.Length,
        DokuLink l => l.Text.Length,
        DokuBreak => 1,
        _ => 0,
    };

    /// <summary>Where <see cref="Highlight"/> stands in the line's plain text (start, end), ignoring case, any run of
    /// blanks matching any other; a match may run across styles and links, as the search's passage text does.</summary>
    List<(int Start, int End)> Marks(IReadOnlyList<DokuInline> inlines)
    {
        var words = (Highlight ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];
        var plain = string.Concat(inlines.Select(i => i switch
        {
            DokuText t => t.Text,
            DokuLink l => l.Text,
            DokuBreak => " ",
            _ => "",
        }));
        var pattern = string.Join(@"\s+", words.Select(Regex.Escape));
        return [.. Regex.Matches(plain, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            .Select(m => (m.Index, m.Index + m.Length))];
    }

    /// <summary>A text of <paramref name="length"/> starting at <paramref name="at"/> in the line, cut into marked
    /// and unmarked pieces (offsets in the text); no marks = the whole text, unmarked.</summary>
    static IEnumerable<(int From, int To, bool Marked)> Pieces(List<(int Start, int End)> marks, int at, int length)
    {
        int pos = 0;
        foreach (var (start, end) in marks)
        {
            int s = Math.Max(Math.Clamp(start - at, 0, length), pos), e = Math.Clamp(end - at, 0, length);
            if (e <= s) continue;
            if (s > pos) yield return (pos, s, false);
            yield return (s, e, true);
            pos = e;
        }
        if (pos < length || length == 0) yield return (pos, length, false);
    }

    static Run RunOf(string text, InlineStyle s)
    {
        var run = new Run(text);
        if (s.HasFlag(InlineStyle.Bold)) run.FontWeight = FontWeight.Bold;
        if (s.HasFlag(InlineStyle.Italic)) run.FontStyle = FontStyle.Italic;
        if (s.HasFlag(InlineStyle.Underline)) run.TextDecorations = TextDecorations.Underline;
        if (s.HasFlag(InlineStyle.Mono)) run.FontFamily = Mono;
        return run;
    }

    Button LinkOf(DokuLink l)
    {
        var b = new Button
        {
            Tag = l.Target,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Content = new TextBlock { Text = l.Text, TextDecorations = TextDecorations.Underline, [!TextBlock.ForegroundProperty] = Brush("GrtLink") },
        };
        ToolTip.SetTip(b, l.Target);
        b.Click += (_, _) => LinkClicked?.Invoke(l.Target);
        return b;
    }

    Control ListOf(DokuList l)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 8 * Scale) };
        var counters = new Dictionary<int, int>();
        foreach (var item in l.Items)
        {
            foreach (var deeper in counters.Keys.Where(d => d > item.Depth).ToList()) counters.Remove(deeper);
            string prefix;
            if (item.Ordered)
            {
                counters[item.Depth] = counters.GetValueOrDefault(item.Depth) + 1;
                prefix = counters[item.Depth] + ". ";
            }
            else
            {
                counters.Remove(item.Depth);
                prefix = "• ";
            }
            var tb = Text([new DokuText(prefix, InlineStyle.None), .. item.Inlines]);
            tb.Margin = new Thickness(20 * Scale * Math.Max(0, item.Depth - 1), 0, 0, 2 * Scale);
            panel.Children.Add(tb);
        }
        return panel;
    }

    Control TableOf(DokuTable t)
    {
        var grid = new DokuTableGrid(t.FullWidth, t.StretchLast && !t.FullWidth, t.ColumnWidths)
        {
            Margin = new Thickness(0, 0, 0, 8),
            // widths all set: as wide as they add up to; an automatic one takes the rest of the page
            HorizontalAlignment = t.ColumnWidths is { } cw ? (cw.Contains(null) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left)
                : t.FullWidth || t.StretchLast ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
        };
        for (int c = 0; c < t.Columns; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(t.FullWidth ? GridLength.Star : GridLength.Auto));
        for (int r = 0; r < t.Rows; r++)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        foreach (var cell in t.Cells)
        {
            var text = Text(cell.Inlines, bold: cell.Header);
            text.TextAlignment = cell.Align switch
            {
                DokuAlign.Center => TextAlignment.Center,
                DokuAlign.Right => TextAlignment.Right,
                _ => TextAlignment.Left,
            };
            var border = new DokuCell
            {
                [!Border.BorderBrushProperty] = Brush("GrtDokuTableBorder"),
                BorderThickness = new Thickness(0.5),
                UseLayoutRounding = false,   // at scale 1 (the offscreen PDF, a 100 % screen) 0.5 rounds to no border at all
                Padding = new Thickness(4 * Scale, 2 * Scale),
                Child = text,
            };
            if (cell.Header) border[!Border.BackgroundProperty] = Brush("GrtDokuHeadingBg");
            Grid.SetRow(border, cell.Row);
            Grid.SetColumn(border, cell.Column);
            Grid.SetRowSpan(border, Math.Max(1, cell.RowSpan));
            Grid.SetColumnSpan(border, Math.Max(1, cell.ColSpan));
            grid.Children.Add(border);
        }
        return grid;
    }

    Control? Picture(DokuImage image)
    {
        if (MakePicture(image) is not { } c) return null;
        c.HorizontalAlignment = image.Align switch
        {
            DokuAlign.Right => HorizontalAlignment.Right,
            DokuAlign.Center => HorizontalAlignment.Center,
            _ => HorizontalAlignment.Left,
        };
        c.Margin = new Thickness(0, 0, 0, 8);
        return c;
    }
}

/// <summary>A floated picture and the block beside it, at the page's left or right edge. The block keeps its own
/// width; on a narrower page the picture shrinks to half its size, and below that the two stack.</summary>
public sealed class FloatPanel : Panel
{
    const double Gap = 8;
    readonly Control _next;
    readonly Viewbox _picture;
    readonly bool _right;
    bool _stacked;

    public FloatPanel(Control picture, Control next, bool pictureRight)
    {
        picture.Margin = default;
        _picture = new Viewbox { Child = picture, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
            VerticalAlignment = VerticalAlignment.Top };
        _next = next;
        _right = pictureRight;
        Margin = new Thickness(0, 0, 0, 8);
        Children.Add(next);
        Children.Add(_picture);
    }

    protected override Size MeasureOverride(Size available)
    {
        _picture.Measure(Size.Infinity);
        var full = _picture.DesiredSize;
        _next.Measure(Size.Infinity);
        double nextWidth = _next.DesiredSize.Width;
        double besideFull = available.Width - full.Width - Gap;
        if (!double.IsInfinity(available.Width) && nextWidth > besideFull && _next is TextBlock && besideFull >= full.Width)
        {
            // Text wraps beside the whole picture.
            _stacked = false;
            _next.Measure(new Size(besideFull, double.PositiveInfinity));
            return new Size(available.Width, Math.Max(full.Height, _next.DesiredSize.Height));
        }
        double room = double.IsInfinity(available.Width) ? full.Width : available.Width - nextWidth - Gap;
        _stacked = room < full.Width / 2;
        if (_stacked)
        {
            _picture.Measure(available);
            _next.Measure(available);
            return new Size(Math.Max(_picture.DesiredSize.Width, _next.DesiredSize.Width),
                _picture.DesiredSize.Height + Gap + _next.DesiredSize.Height);
        }
        _picture.Measure(new Size(Math.Min(room, full.Width), double.PositiveInfinity));
        return new Size(double.IsInfinity(available.Width) ? nextWidth + Gap + full.Width : available.Width,
            Math.Max(_picture.DesiredSize.Height, _next.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var p = _picture.DesiredSize;
        var n = _next.DesiredSize;
        if (_stacked)
        {
            _picture.Arrange(new Rect(_right ? final.Width - p.Width : 0, 0, p.Width, p.Height));
            _next.Arrange(new Rect(0, p.Height + Gap, final.Width, n.Height));
            return final;
        }
        double nextWidth = final.Width - p.Width - Gap;
        _picture.Arrange(new Rect(_right ? final.Width - p.Width : 0, 0, p.Width, p.Height));
        _next.Arrange(new Rect(_right ? 0 : p.Width + Gap, 0, nextWidth, n.Height));
        return final;
    }
}

/// <summary>A table cell. It asks for a pixel more than its text measured: in an Auto column that is exactly as wide
/// as its widest cell, a cell ending in a bold-italic letter (the drawing-letter pages' **//L3//**) still came up a
/// fraction short with the app's font, so its last word wrapped onto a second line the one-line row hid.</summary>
public sealed class DokuCell : Border
{
    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        return size.WithWidth(Math.Min(Math.Ceiling(size.Width) + 1, availableSize.Width));
    }
}

/// <summary>A report table. Its Auto columns take their natural widths while the table fits the room; when it is
/// wider, each column gets a fixed width, at least its longest word where the room allows and the rest shared by how
/// much more each wants (as a browser lays out a table), so cell text wraps inside the page instead of running past
/// the right margin. A word wider than its column breaks. A full-width table's Star columns already fit.</summary>
public sealed class DokuTableGrid : Grid
{
    readonly bool _fullWidth, _stretchLast;
    readonly IReadOnlyList<int?>? _percents;

    /// <param name="stretchLast">The first column keeps its own width, the middle ones get at least a seventh of the page and the last takes what is left.</param>
    /// <param name="percents">GMP's width line: each column's width in percent of the page, the pattern
    /// repeating; null ones share the rest.</param>
    public DokuTableGrid(bool fullWidth, bool stretchLast = false, IReadOnlyList<int?>? percents = null)
    {
        (_fullWidth, _stretchLast, _percents) = (fullWidth, stretchLast, percents is { Count: > 0 } ? percents : null);
        // The cells lay out unrounded (their half-pixel border), so a cell asks for, say, 36.4 wide. A rounding grid
        // gave that column 36, less than the text had measured: its last letters wrapped into a row one line high
        // and were cut, "Shot" printed as "Sho". Unrounded, each column is exactly as wide as its cells ask.
        UseLayoutRounding = false;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_percents != null && !double.IsInfinity(availableSize.Width))
        {
            var widths = Percent(availableSize.Width);
            for (int i = 0; i < ColumnDefinitions.Count; i++)
            {
                var want = widths[i] is { } w ? new GridLength(w, GridUnitType.Pixel) : GridLength.Star;
                if (ColumnDefinitions[i].Width != want) ColumnDefinitions[i].Width = want;
            }
        }
        else if (!_fullWidth)
        {
            var widths = double.IsInfinity(availableSize.Width) ? null : Fit(availableSize.Width);
            bool stretch = _stretchLast && widths is null && !double.IsInfinity(availableSize.Width);
            for (int i = 0; i < ColumnDefinitions.Count; i++)
            {
                var want = widths is not null ? new GridLength(widths[i], GridUnitType.Pixel)
                    : stretch && i == ColumnDefinitions.Count - 1 ? GridLength.Star : GridLength.Auto;
                if (ColumnDefinitions[i].Width != want) ColumnDefinitions[i].Width = want;
                // the middle columns get room to write a reading in by hand (a blank sheet)
                double min = stretch && i > 0 && i < ColumnDefinitions.Count - 1 ? availableSize.Width / 7 : 0;
                if (ColumnDefinitions[i].MinWidth != min) ColumnDefinitions[i].MinWidth = min;
            }
        }
        return base.MeasureOverride(availableSize);
    }

    /// <summary>The set columns' widths in <paramref name="room"/> (null: shares the rest). Set widths over the room
    /// shrink to fit it, or to four fifths of it when there are shared columns too.</summary>
    double?[] Percent(double room)
    {
        int n = ColumnDefinitions.Count;
        var widths = Enumerable.Range(0, n).Select(i => _percents![i % _percents.Count] is { } p ? room * p / 100 : (double?)null).ToArray();
        double set = widths.Sum(w => w ?? 0), most = widths.Any(w => w == null) ? room * 0.8 : room;
        if (set > most)
            for (int i = 0; i < n; i++) widths[i] *= most / set;
        return widths;
    }

    /// <summary>The column widths that fit <paramref name="room"/>, or null when the natural widths already do.
    /// Each column wants the width of its own (one-column) cells; a cell spanning columns wants them wider still.
    /// When the columns' own widths fit, the spanning cells share what is left; when they do not, the widest
    /// columns give way first, none below its longest word unless even those do not fit; then the longest words
    /// break first.</summary>
    double[]? Fit(double room)
    {
        int n = ColumnDefinitions.Count;
        if (n == 0) return null;
        var own = new double[n];     // natural width of the column's one-column cells
        var most = new double[n];    // ... widened for the cells spanning it
        var least = new double[n];   // longest words
        foreach (var cell in Children.OrderBy(c => GetColumnSpan(c)))
        {
            int col = Math.Clamp(GetColumn(cell), 0, n - 1), span = Math.Clamp(GetColumnSpan(cell), 1, n - col);
            Spread(least, col, span, Narrowest(cell));
            cell.Measure(Size.Infinity);
            if (span == 1) own[col] = Math.Max(own[col], cell.DesiredSize.Width);
            Spread(most, col, span, cell.DesiredSize.Width);
        }
        for (int i = 0; i < n; i++)
        {
            own[i] = Math.Max(own[i], least[i]);
            most[i] = Math.Max(most[i], own[i]);
        }
        if (most.Sum() <= room) return null;
        if (own.Sum() <= room)
        {
            double grow = (room - own.Sum()) / (most.Sum() - own.Sum());
            return Enumerable.Range(0, n).Select(i => own[i] + (most[i] - own[i]) * grow).ToArray();
        }
        // Even the longest words do not fit: only the columns with the longest words break, down to a common cap
        // (Σ min(least, cap) = room); a short one ("Shot" beside a long note) keeps its word whole.
        if (least.Sum() >= room) return Capped(n, room, least.Max(), (i, cap) => Math.Min(least[i], cap));
        // The cap the widest columns shrink to: Σ max(least, min(own, cap)) = room.
        return Capped(n, room, own.Max(), (i, cap) => Math.Max(least[i], Math.Min(own[i], cap)));
    }

    /// <summary>The widths <paramref name="width"/> gives at the cap (0..<paramref name="hi"/>) where they add up
    /// to <paramref name="room"/>, found by halving.</summary>
    static double[] Capped(int n, double room, double hi, Func<int, double, double> width)
    {
        double lo = 0;
        for (int k = 0; k < 60; k++)
        {
            double mid = (lo + hi) / 2;
            if (Enumerable.Range(0, n).Sum(i => width(i, mid)) > room) hi = mid; else lo = mid;
        }
        return Enumerable.Range(0, n).Select(i => width(i, lo)).ToArray();
    }

    /// <summary>The cell's width with every line broken where it may be: its longest word (or inline picture).</summary>
    static double Narrowest(Control cell)
    {
        if (cell is not Border { Child: TextBlock text } border)
        {
            cell.Measure(Size.Infinity);
            return cell.DesiredSize.Width;
        }
        double widest = 0;
        foreach (var inline in text.Inlines ?? [])
        {
            if (inline is InlineUIContainer { Child: { } child })
            {
                child.Measure(Size.Infinity);
                widest = Math.Max(widest, child.DesiredSize.Width);
            }
            else if (inline is Run { Text: { } t } run)
                foreach (var word in t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                {
                    var probe = new TextBlock
                    {
                        Text = word, FontSize = text.FontSize, FontFamily = run.FontFamily,
                        FontWeight = run.IsSet(TextElement.FontWeightProperty) ? run.FontWeight : text.FontWeight,
                        FontStyle = run.FontStyle,
                    };
                    probe.Measure(Size.Infinity);
                    widest = Math.Max(widest, probe.DesiredSize.Width);
                }
        }
        return Math.Ceiling(widest) + border.Padding.Left + border.Padding.Right
            + border.BorderThickness.Left + border.BorderThickness.Right;
    }

    /// <summary>Widens columns <paramref name="col"/>..+<paramref name="span"/> evenly until together they are
    /// <paramref name="need"/> wide.</summary>
    static void Spread(double[] widths, int col, int span, double need)
    {
        double have = 0;
        for (int i = col; i < col + span; i++) have += widths[i];
        if (need <= have) return;
        for (int i = col; i < col + span; i++) widths[i] += (need - have) / span;
    }
}

/// <summary>Where a <see cref="DokuPageBreak"/> sits: zero size on screen, a forced page end in the PDF.</summary>
public sealed class PageBreakMark : Control;
