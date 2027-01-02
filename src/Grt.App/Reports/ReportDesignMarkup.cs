// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Text.RegularExpressions;
using Grt.Core.Report;

namespace Grt.App.Reports;

/// <summary>A report design as a report page (DokuWiki markup with pragmas, filled by ReportValues): per section a
/// heading, its values as a full-width table of <see cref="ReportSection.Columns"/> label/value pairs per row, and
/// its pictures and notes on their own. Items the catalog doesn't know are skipped.</summary>
public static class ReportDesignMarkup
{
    public static string Build(ReportDesign design, ReportItemCatalog catalog)
    {
        var sb = new StringBuilder();
        foreach (var section in design.Sections)
        {
            // a page break on its own line; at the top of the first page it adds no page (Pagination drops empty slices)
            if (section.NewPage) sb.Append("~~PrinterPageBreak~~\n\n");
            var heading = section.Heading.Trim();
            if (heading.Length > 0) sb.Append("===== ").Append(Raw(heading)).Append(" =====\n");
            var row = new List<(string Label, string Value)>();
            foreach (var item in section.Items)
            {
                if (catalog.Find(item.Key) is not { } def) continue;
                if (item.NewPage)   // The values so far end, a new page starts at this item
                {
                    Table(sb, row, section);
                    sb.Append("~~PrinterPageBreak~~\n\n");
                }
                var label = item.Label is { Length: > 0 } own ? own : def.Label;
                switch (def.Kind)
                {
                    case ReportItemKind.Value:
                        row.Add((label, def.Markup(item.Decimals)));
                        break;
                    case ReportItemKind.Image:
                        Table(sb, row, section);
                        sb.Append(def.Markup(null)).Append("\n\n");
                        break;
                    case ReportItemKind.Notes:
                        Table(sb, row, section);
                        // the label goes in the code (escaped): gmp.notes prints it only above ticked notes
                        sb.Append("~~gmp.notes(\"").Append(Uri.EscapeDataString(label)).Append("\")~~\n\n");
                        break;
                    case ReportItemKind.Text:   // the design's own label (not "Text line") and text
                        row.Add((item.Label ?? "", TextMarkup(item.Text)));
                        break;
                    case ReportItemKind.Tabs:   // brings its own headings
                        Table(sb, row, section);
                        sb.Append(item.EachTabNewPage && def.Key == ReportItemCatalog.MarkedTabsKey
                            ? "~~gmp.tabs(\"" + ReportItemCatalog.NewPageArgument + "\")~~" : def.Markup(null)).Append("\n\n");
                        break;
                }
            }
            Table(sb, row, section);
            sb.Append('\n');
        }
        return sb.ToString();
    }

    static string Width(int? percent) => percent?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "*";

    /// <summary>The values so far as table rows (padded cells: an empty one would span), full width; then cleared.</summary>
    static void Table(StringBuilder sb, List<(string Label, string Value)> items, ReportSection section)
    {
        int columns = section.Columns;
        if (items.Count == 0) return;
        for (int i = 0; i < items.Count; i += columns)
        {
            sb.Append('|');
            for (int c = 0; c < columns; c++)
            {
                var (label, value) = i + c < items.Count ? items[i + c] : ("", "");
                sb.Append(' ').Append(Raw(label)).Append("  | ").Append(value).Append("  |");
            }
            sb.Append('\n');
        }
        // The label and value widths on GMP's width line (* = automatic)
        sb.Append("~~~");
        if (section.LabelWidth != null || section.ValueWidth != null)
            sb.Append(' ').Append(Width(section.LabelWidth)).Append(' ').Append(Width(section.ValueWidth));
        sb.Append("\n\n");
        items.Clear();
    }

    static string Raw(string text) => Literal(text);

    static readonly Regex BoldItalic = new(@"\*\*//(.+?)//\*\*", RegexOptions.CultureInvariant);

    /// <summary>A text line's text as printed: <c>**//x//**</c> bold italic (the legends' symbol references), the rest
    /// as written (<see cref="Literal"/>). Blank: one space, so the cell isn't empty (an empty cell would span).</summary>
    public static string TextMarkup(string? text)
    {
        text ??= "";
        var sb = new StringBuilder();
        int at = 0;
        foreach (Match m in BoldItalic.Matches(text))
        {
            sb.Append(Literal(text[at..m.Index])).Append("**//").Append(Literal(m.Groups[1].Value)).Append("//**");
            at = m.Index + m.Length;
        }
        sb.Append(Literal(text[at..]));
        return sb.Length == 0 ? " " : sb.ToString();
    }

    /// <summary>Text printed as written: no markup, no cell breaks, no pragmas (they are filled before the page is
    /// parsed, so <c>~~</c> is split by an empty <c>%%%%</c>); a <c>%%</c> in it becomes <c>%</c>.</summary>
    public static string Literal(string text)
    {
        text = text.Replace("\r", " ").Replace("\n", " ");
        while (text.Contains("%%", StringComparison.Ordinal)) text = text.Replace("%%", "%");
        return text.Length == 0 ? "" : "%%" + text.Replace("~", "~%%%%") + "%%";
    }
}
