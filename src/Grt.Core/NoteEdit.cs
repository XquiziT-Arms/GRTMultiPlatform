// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;

namespace Grt.Core;

/// <summary>Edits of a &lt;note&gt; appendix tab. Each returns an edited copy and never changes its input; other
/// attributes (selstart, sellength, scrollposition, config) stay as stored.</summary>
public static class NoteEdit
{
    /// <summary>GRT's "Add Note": title "Note", empty text, not in the report. LoadDocument.AddAppendixTab gives it
    /// its index.</summary>
    public static XElement NewTab() => new("note",
        new XAttribute("hasfocus", "false"), new XAttribute("showinreport", "false"), new XAttribute("reporttemplate", "false"),
        new XAttribute("title", "Note"), new XAttribute("text", ""));

    /// <summary>GRT's "Add Report (replaces default report)": a report-template note holding <paramref name="text"/>
    /// (GRT puts the report:default-full page there), not in the report.</summary>
    public static XElement NewReportTab(string text) => new("note",
        new XAttribute("hasfocus", "false"), new XAttribute("showinreport", "false"), new XAttribute("reporttemplate", "true"),
        new XAttribute("title", Uri.EscapeDataString("Custom-Report (replaces default report)")),
        new XAttribute("text", Uri.EscapeDataString(FileText(text))));

    /// <summary>The tab's title, URI-escaped as GRT writes it.</summary>
    public static XElement SetTitle(XElement tab, string title)
    {
        var copy = new XElement(tab);
        copy.SetAttributeValue("title", Uri.EscapeDataString(title));
        return copy;
    }

    /// <summary>Note text as GRT saves it: every line break CRLF.</summary>
    public static string FileText(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
}
