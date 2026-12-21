// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>The text of a GRT user file (propellant.xml, projectile.xml, caliber.xml, gun.xml, or an exported
/// .projectile/.propellant/.caliber/.gun). Write produces exactly GRT's shape, so read → write is byte for byte.</summary>
public static class UserDbFile
{
    const string Root = "GordonsReloadingTool";
    const string Suffix = "file";

    /// <summary>Entries in file order with their table ("projectile" for &lt;projectilefile&gt;). Anything that is
    /// not a GRT user file throws FormatException.</summary>
    public static IReadOnlyList<(string Table, UserEntry Entry)> Parse(string xml)
    {
        XDocument doc;
        try { doc = GrtXml.Parse(xml); }
        catch (XmlException e) { throw new FormatException($"not XML: {e.Message}", e); }
        if (doc.Root?.Name.LocalName != Root) throw new FormatException($"not a user file of Gordon's Reloading Tool (root is not <{Root}>)");
        var list = new List<(string, UserEntry)>();
        foreach (var el in doc.Root.Elements())
        {
            var n = el.Name.LocalName;
            if (n.Length <= Suffix.Length || !n.EndsWith(Suffix, StringComparison.Ordinal))
                throw new FormatException($"unexpected element <{n}>");
            list.Add((n[..^Suffix.Length], ParseEntry(el, nested: true)));
        }
        return list;
    }

    /// <summary>The vars of one entry; with nested, also its *file children (GRT nests one level: a
    /// propellant's &lt;imagefile&gt;).</summary>
    static UserEntry ParseEntry(XElement el, bool nested)
    {
        var n = el.Name.LocalName;
        var fields = new List<(string, string)>();
        var children = new List<(string, UserEntry)>();
        foreach (var v in el.Elements())
        {
            var vn = v.Name.LocalName;
            if (vn == "var" && (string?)v.Attribute("name") is { } name)
                fields.Add((name, (string?)v.Attribute("value") ?? ""));
            else if (nested && vn.Length > Suffix.Length && vn.EndsWith(Suffix, StringComparison.Ordinal))
                children.Add((vn[..^Suffix.Length], ParseEntry(v, nested: false)));
            else
                throw new FormatException($"unexpected element <{vn}> in <{n}>");
        }
        return UserEntry.FromRaw(fields, children);
    }

    /// <summary>Reads as UTF-8; a BOM is accepted. Larger than BoundedFile.MaxBytes: FileTooLargeException.</summary>
    public static IReadOnlyList<(string Table, UserEntry Entry)> Read(string path) => Parse(BoundedFile.ReadAllText(path));

    public static string Write(IEnumerable<(string Table, UserEntry Entry)> entries)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>\r\n<").Append(Root).Append(">\r\n");
        foreach (var (table, entry) in entries) WriteEntry(sb, table, entry, "  ");
        sb.Append("</").Append(Root).Append('>');
        return sb.ToString();
    }

    /// <summary>GRT indents each level by two spaces: entry, its vars, then nested entries.</summary>
    static void WriteEntry(StringBuilder sb, string table, UserEntry entry, string indent)
    {
        sb.Append(indent).Append('<').Append(table).Append(Suffix).Append(">\r\n");
        foreach (var (name, raw) in entry.Fields)
            sb.Append(indent).Append("  <var name=\"").Append(Escape(name)).Append("\" value=\"").Append(Escape(raw)).Append("\" />\r\n");
        foreach (var (tag, child) in entry.Children) WriteEntry(sb, tag, child, indent + "  ");
        sb.Append(indent).Append("</").Append(table).Append(Suffix).Append(">\r\n");
    }

    /// <summary>UTF-8 without a BOM, as GRT writes.</summary>
    public static byte[] Encode(string text) => new UTF8Encoding(false).GetBytes(text);

    static string Escape(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}
