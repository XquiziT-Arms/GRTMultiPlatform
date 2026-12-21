// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Grt.Core.Report;

/// <summary>DokuWiki page text → blocks, the subset GRT's report pages use (spec: report viewer design). CR, LF
/// and CRLF line ends. Anything it does not understand stays plain text; it never throws.</summary>
public static class DokuParser
{
    static readonly Regex Tags = new(@"</?(?:color|size|code|file|font)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex HeadingLine = new(@"^\s*(={2,})(.*?)(={2,})\s*$", RegexOptions.Compiled);
    static readonly Regex RuleLine = new(@"^\s*-{4,}\s*$", RegexOptions.Compiled);
    static readonly Regex ListLine = new(@"^( {2,}|\t+)([*-])\s?(.*)$", RegexOptions.Compiled);
    static readonly Regex Size = new(@"^(\d+)(?:x(\d+))?$", RegexOptions.Compiled);
    // GMP's own width line: ~~~ then two widths, each 1-100 (percent of the page) or * (automatic), not both *
    static readonly Regex WidthLine = new(@"^~~~ ([1-9]\d?|100|\*) ([1-9]\d?|100|\*)$", RegexOptions.Compiled);
    internal const string PageBreakKey = "PrinterPageBreak";
    static readonly Regex PageBreak = new(@"~~PrinterPageBreak~~", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Text typed in a note, with each line kept on its own line: a plain text line followed by another
    /// gets a forced break (<c>\\</c>). Tables, lists, headings, rules and blank lines are left as they are.
    /// GRT joins such lines into one paragraph; a tester asked for them kept.</summary>
    public static string KeepLineBreaks(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool Plain(string l)
        {
            var t = l.Trim();
            return t.Length > 0 && t != "~~~" && t != "~~~>" && !WidthLine.IsMatch(t) && !t.StartsWith('^') && !t.StartsWith('|') && !HeadingLine.IsMatch(l)
                && !RuleLine.IsMatch(l) && !ListLine.IsMatch(l) && !PageBreak.IsMatch(l);
        }
        for (int i = 0; i < lines.Length - 1; i++)
            if (Plain(lines[i]) && Plain(lines[i + 1]) && !lines[i].TrimEnd().EndsWith(@"\\", StringComparison.Ordinal))
                lines[i] = lines[i].TrimEnd() is var t && t.EndsWith('\\') ? t + @" \\" : t + @"\\";   // "D:\" keeps its backslash
        return string.Join("\n", lines);
    }

    public static IReadOnlyList<DokuBlock> Parse(string text)
    {
        var lines = Tags.Replace(text.Replace("\r\n", "\n").Replace('\r', '\n'), "").Split('\n');
        var blocks = new List<DokuBlock>();
        var para = new List<string>();
        var list = new List<DokuListItem>();
        var table = new List<string>();

        void FlushPara()
        {
            if (para.Count == 0) return;
            var inlines = Inlines(string.Join(" ", para));
            var content = inlines.Where(i => i is not DokuText { Text: var t } || t.Trim().Length > 0).ToList();
            blocks.Add(content is [DokuImageRun only] ? new DokuImageBlock(only.Image) : new DokuParagraph(inlines));
            para.Clear();
        }
        void FlushList()
        {
            if (list.Count == 0) return;
            blocks.Add(new DokuList(list.ToList()));
            list.Clear();
        }
        void FlushTable(bool fullWidth, bool stretchLast = false, IReadOnlyList<int?>? widths = null)
        {
            if (table.Count == 0) return;
            blocks.Add(TableOf(table, fullWidth) with { StretchLast = stretchLast, ColumnWidths = widths });
            table.Clear();
        }
        void FlushAll() { FlushPara(); FlushList(); FlushTable(false); }

        foreach (var raw in lines)
        {
            if (PageBreak.IsMatch(raw) && PageBreak.Replace(raw, "").Trim().Length == 0)
            {
                FlushAll();
                blocks.Add(new DokuPageBreak());
                continue;
            }
            var line = PageBreak.Replace(raw, "").TrimEnd();
            var trimmed = line.TrimStart();
            if (trimmed == "~~~")
            {
                if (table.Count > 0) FlushTable(true);
                else if (blocks.Count > 0 && blocks[^1] is DokuTable last) blocks[^1] = last with { FullWidth = true };
                continue;
            }
            if (trimmed == "~~~>")   // GMP's own: the last column runs to the right margin
            {
                if (table.Count > 0) FlushTable(false, true);
                else if (blocks.Count > 0 && blocks[^1] is DokuTable last) blocks[^1] = last with { StretchLast = true };
                continue;
            }
            if (WidthLine.Match(trimmed) is { Success: true } wl && wl.Groups[1].Value + wl.Groups[2].Value != "**")
            {
                int? Pct(Group g) => g.Value == "*" ? null : int.Parse(g.Value, CultureInfo.InvariantCulture);
                int?[] widths = [Pct(wl.Groups[1]), Pct(wl.Groups[2])];
                if (table.Count > 0) { FlushTable(true, widths: widths); continue; }
                if (blocks.Count > 0 && blocks[^1] is DokuTable last) { blocks[^1] = last with { FullWidth = true, ColumnWidths = widths }; continue; }
            }
            if (trimmed.StartsWith('^') || trimmed.StartsWith('|'))
            {
                FlushPara(); FlushList();
                table.Add(trimmed);
                continue;
            }
            if (trimmed.Length == 0) { FlushAll(); continue; }
            if (HeadingLine.Match(line) is { Success: true } h)
            {
                FlushAll();
                blocks.Add(new DokuHeading(7 - Math.Min(6, h.Groups[1].Length), Inlines(h.Groups[2].Value.Trim())));
                continue;
            }
            if (RuleLine.IsMatch(line)) { FlushAll(); blocks.Add(new DokuRule()); continue; }
            if (ListLine.Match(line) is { Success: true } l)
            {
                FlushPara(); FlushTable(false);
                var indent = l.Groups[1].Value;
                int depth = indent[0] == '\t' ? indent.Length : indent.Length / 2;
                list.Add(new DokuListItem(depth, l.Groups[2].Value == "-", Inlines(l.Groups[3].Value)));
                continue;
            }
            FlushList(); FlushTable(false);
            para.Add(trimmed);
        }
        FlushAll();
        return blocks;
    }

    sealed class Cell(int row, int column, bool header, DokuAlign align, string text)
    {
        public int Row = row, Column = column, RowSpan = 1, ColSpan = 1;
        public bool Header = header;
        public DokuAlign Align = align;
        public string Text = text;
    }

    static DokuTable TableOf(List<string> rows, bool fullWidth)
    {
        var cells = new List<Cell>();
        int columns = 0;
        for (int r = 0; r < rows.Count; r++)
        {
            var line = rows[r];
            if (line.EndsWith("~~~", StringComparison.Ordinal)) { fullWidth = true; line = line[..^3].TrimEnd(); }
            int col = 0;
            Cell? previous = null;
            foreach (var (header, content) in SplitCells(line))
            {
                if (content.Length == 0 && previous != null) { previous.ColSpan++; col++; continue; }
                if (content.Trim() == ":::" &&
                    cells.LastOrDefault(c => c.Column <= col && col < c.Column + c.ColSpan && c.Row + c.RowSpan == r) is { } above)
                {
                    above.RowSpan++;
                    previous = null;
                    col++;
                    continue;
                }
                var text = content.Trim() == ":::" ? "" : content;
                previous = new Cell(r, col, header, AlignOf(text), text.Trim());
                cells.Add(previous);
                col++;
            }
            columns = Math.Max(columns, col);
        }
        return new DokuTable(rows.Count, columns, fullWidth,
            cells.Select(c => new DokuTableCell(c.Row, c.Column, c.RowSpan, c.ColSpan, c.Header, c.Align, Inlines(c.Text))).ToList());
    }

    /// <summary>The cells of one row: (opened by ^, text up to the next separator). Separators inside
    /// <c>[[ ]]</c>, <c>{{ }}</c> and <c>%% %%</c> don't count; text after the last separator is dropped.</summary>
    static List<(bool Header, string Content)> SplitCells(string line)
    {
        var parts = new List<(bool, string)>();
        var sb = new StringBuilder();
        char? open = null;
        int links = 0, images = 0;
        bool nowiki = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (At(line, i, "%%")) { nowiki = !nowiki; sb.Append("%%"); i++; continue; }
            if (!nowiki)
            {
                if (At(line, i, "[[")) { links++; sb.Append("[["); i++; continue; }
                if (At(line, i, "]]") && links > 0) { links--; sb.Append("]]"); i++; continue; }
                if (At(line, i, "{{")) { images++; sb.Append("{{"); i++; continue; }
                if (At(line, i, "}}") && images > 0) { images--; sb.Append("}}"); i++; continue; }
                if (links == 0 && images == 0 && line[i] is '^' or '|')
                {
                    if (open != null) parts.Add((open == '^', sb.ToString()));
                    sb.Clear();
                    open = line[i];
                    continue;
                }
            }
            sb.Append(line[i]);
        }
        return parts;
    }

    static DokuAlign AlignOf(string content)
    {
        bool left = content.StartsWith("  ", StringComparison.Ordinal), right = content.EndsWith("  ", StringComparison.Ordinal);
        return left && right ? DokuAlign.Center : left ? DokuAlign.Right : right ? DokuAlign.Left : DokuAlign.None;
    }

    internal static IReadOnlyList<DokuInline> Inlines(string s)
    {
        var result = new List<DokuInline>();
        var sb = new StringBuilder();
        var style = InlineStyle.None;
        void Emit()
        {
            if (sb.Length == 0) return;
            result.Add(new DokuText(sb.ToString(), style));
            sb.Clear();
        }

        int i = 0;
        while (i < s.Length)
        {
            if (At(s, i, "%%") && s.IndexOf("%%", i + 2, StringComparison.Ordinal) is var nw and >= 0)
            {
                sb.Append(s, i + 2, nw - i - 2);
                i = nw + 2;
                continue;
            }
            if (At(s, i, "[[") && s.IndexOf("]]", i + 2, StringComparison.Ordinal) is var le and >= 0)
            {
                Emit();
                var body = s[(i + 2)..le];
                int bar = body.IndexOf('|');
                var target = (bar < 0 ? body : body[..bar]).Trim();
                var label = bar < 0 ? target : body[(bar + 1)..].Trim();
                result.Add(new DokuLink(target, label.Length > 0 ? label : target, style));
                i = le + 2;
                continue;
            }
            if (At(s, i, "{{") && s.IndexOf("}}", i + 2, StringComparison.Ordinal) is var ie and >= 0)
            {
                Emit();
                result.Add(new DokuImageRun(ImageOf(s[(i + 2)..ie])));
                i = ie + 2;
                continue;
            }
            if (At(s, i, @"\\"))
            {
                Emit();
                result.Add(new DokuBreak());
                i += 2;
                if (i < s.Length && s[i] == ' ') i++;
                continue;
            }
            if (Marker(s, i) is { } flag)
            {
                var marker = s.Substring(i, 2);
                bool url = marker == "//" && i > 0 && s[i - 1] == ':';
                bool closes = (style & flag) != 0;
                if (!url && (closes || s.IndexOf(marker, i + 2, StringComparison.Ordinal) >= 0))
                {
                    Emit();
                    style ^= flag;
                    i += 2;
                    continue;
                }
            }
            sb.Append(s[i]);
            i++;
        }
        Emit();
        return result;
    }

    static bool At(string s, int i, string token) => string.CompareOrdinal(s, i, token, 0, token.Length) == 0;

    static InlineStyle? Marker(string s, int i) =>
        At(s, i, "**") ? InlineStyle.Bold
        : At(s, i, "//") ? InlineStyle.Italic
        : At(s, i, "__") ? InlineStyle.Underline
        : At(s, i, "''") ? InlineStyle.Mono
        : null;

    static DokuImage ImageOf(string body)
    {
        int bar = body.IndexOf('|');
        var title = bar < 0 ? "" : body[(bar + 1)..].Trim();
        var src = bar < 0 ? body : body[..bar];
        bool left = src.StartsWith(' '), right = src.EndsWith(' ');
        var align = left && right ? DokuAlign.Center : left ? DokuAlign.Right : right ? DokuAlign.Left : DokuAlign.None;
        src = src.Trim();
        int q = src.IndexOf('?');
        var name = q < 0 ? src : src[..q];
        int? w = null, h = null, pct = null, appendix = null, group = null, shot = null;
        if (q >= 0)
            foreach (var p in src[(q + 1)..].Split('&'))
            {
                // appendixID=, group=, shot=, any case
                int eq = p.IndexOf('=');
                if (eq > 0)
                {
                    int? v = int.TryParse(p[(eq + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var iv) ? iv : null;
                    switch (p[..eq].Trim().ToLowerInvariant())
                    {
                        case "appendixid": appendix = v; break;
                        case "group": group = v; break;
                        case "shot": shot = v; break;
                    }
                }
                else if (p.EndsWith('%') && int.TryParse(p[..^1], out var n)) pct = n;
                else if (Size.Match(p) is { Success: true } m)
                {
                    if (int.TryParse(m.Groups[1].Value, out var pw)) w = pw;
                    if (m.Groups[2].Success && int.TryParse(m.Groups[2].Value, out var ph)) h = ph;
                }
            }
        return new DokuImage(name, w, h, pct, align, title) { AppendixId = appendix, Group = group, Shot = shot };
    }
}
