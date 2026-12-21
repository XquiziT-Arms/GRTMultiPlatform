// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core.Report;

[Flags]
public enum InlineStyle { None = 0, Bold = 1, Italic = 2, Underline = 4, Mono = 8 }

public enum DokuAlign { None, Left, Right, Center }

/// <summary>An image reference <c>{{name?W|?WxH|?N%|title}}</c>; Align from the spaces inside the braces.</summary>
public sealed record DokuImage(string Name, int? Width, int? Height, int? Percent, DokuAlign Align, string Title)
{
    /// <summary>GRT's appendixID option: the appendix tab (its Index) an appendix picture shows.</summary>
    public int? AppendixId { get; init; }
    /// <summary>GRT's group option: the measurement series, 1-based.</summary>
    public int? Group { get; init; }
    /// <summary>GRT's shot option: the shot to highlight, 1-based.</summary>
    public int? Shot { get; init; }
}

public abstract record DokuInline;
public sealed record DokuText(string Text, InlineStyle Style) : DokuInline;
public sealed record DokuBreak : DokuInline;
public sealed record DokuImageRun(DokuImage Image) : DokuInline;

public sealed record DokuLink(string Target, string Text, InlineStyle Style) : DokuInline
{
    public bool IsExternal => Target.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                              || Target.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
}

public abstract record DokuBlock;
/// <summary>Level 1 (<c>======</c>) … 5 (<c>==</c>).</summary>
public sealed record DokuHeading(int Level, IReadOnlyList<DokuInline> Inlines) : DokuBlock;
public sealed record DokuParagraph(IReadOnlyList<DokuInline> Inlines) : DokuBlock;
/// <summary>Depth 1 = two spaces of indent.</summary>
public sealed record DokuListItem(int Depth, bool Ordered, IReadOnlyList<DokuInline> Inlines);
public sealed record DokuList(IReadOnlyList<DokuListItem> Items) : DokuBlock;
public sealed record DokuTableCell(int Row, int Column, int RowSpan, int ColSpan, bool Header, DokuAlign Align,
    IReadOnlyList<DokuInline> Inlines);
/// <summary>FullWidth: the table ended with <c>~~~</c> (GRT: stretch to the page). StretchLast: GMP's own <c>~~~></c>
/// line after the table; the columns keep their own width and the last one runs to the right margin.</summary>
public sealed record DokuTable(int Rows, int Columns, bool FullWidth, IReadOnlyList<DokuTableCell> Cells) : DokuBlock
{
    public bool StretchLast { get; init; }
    /// <summary>GMP's own <c>~~~ 20 30</c> line after the table: column widths in percent of the page, the
    /// pattern repeating across the columns; null = automatic. Null when the table has no such line.</summary>
    public IReadOnlyList<int?>? ColumnWidths { get; init; }
}
public sealed record DokuImageBlock(DokuImage Image) : DokuBlock;
public sealed record DokuRule : DokuBlock;
/// <summary><c>~~PrinterPageBreak~~</c> on its own line: the printed page ends here.</summary>
public sealed record DokuPageBreak : DokuBlock;
