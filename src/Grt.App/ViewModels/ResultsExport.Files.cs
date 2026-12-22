// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>The export tree as GRT's formats. CSV uses invariant '.' decimals; ODS
/// is a real OpenDocument spreadsheet (GRT's ".ods" was Excel 2003 XML).</summary>
public static partial class ResultsExport
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly UTF8Encoding Utf8 = new(false);
    static readonly string[] Specs = ["caliber", "caliberspec", "gun", "projectile", "propellant"];

    /// <summary>Writes the tree in <paramref name="format"/> (xml, json, csv, ods). Returns what was written: the
    /// file, or for CSV the folder named after it.</summary>
    public static string Write(string path, JsonObject tree, string format)
    {
        switch (format)
        {
            case "json": AtomicFile.WriteAllText(path, Json(tree), Utf8); return path;
            case "csv":
                var folder = CsvFolder(path);
                Csv(folder, tree);
                return folder;
            case "ods": AtomicFile.WriteAllBytes(path, Ods(tree)); return path;
            default: AtomicFile.WriteAllText(path, Xml(tree), Utf8); return path;
        }
    }

    /// <summary>Where a CSV export of <paramref name="path"/> goes: the folder named like the file, without its extension.</summary>
    public static string CsvFolder(string path) => Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path));

    public static string Json(JsonObject tree) =>
        tree.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    static string Text(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.String
        ? v.GetValue<string>() : n?.ToJsonString() ?? "";

    static bool IsNumber(string s) =>
        double.TryParse(s, NumberStyles.Float, Inv, out var d) && double.IsFinite(d);

    /// <summary>GRT's XML_Value: "3735 bar" is value 3735, unit bar, a number. Only a number before the space is split
    /// (GRT splits any text, so "6.5 Creedmoor" became 6.5 + unit Creedmoor).</summary>
    static (string Value, string? Unit, bool Number) Split(string text)
    {
        int space = text.IndexOf(' ');
        if (space > 0 && IsNumber(text[..space])) return (text[..space], text[(space + 1)..], true);
        return (text, null, IsNumber(text));
    }

    /// <summary>The results as their items: the `ladder` array, or the tree itself for the load alone.</summary>
    static IEnumerable<JsonObject> Items(JsonObject tree) =>
        tree["ladder"] is JsonArray ladder ? ladder.OfType<JsonObject>() : [tree];

    /// <summary>Names made unique in order: a second "Results 2.600 g" becomes "Results 2.600 g (2)".</summary>
    static List<string> Unique(IEnumerable<string> names)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (var name in names)
        {
            var n = name;
            for (int i = 2; !seen.Add(n); i++) n = $"{name} ({i})";
            list.Add(n);
        }
        return list;
    }

    static string ResultsName(JsonObject item, char[] invalid)
    {
        var name = "Results " + Text(item["charge"]);
        return new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
    }

    // ---------- XML ----------

    public static string Xml(JsonObject tree)
    {
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>\n<GordonsReloadingTool>\n");
        XmlChildren(sb, tree, 2);
        return sb.Append("</GordonsReloadingTool>\n").ToString();
    }

    static void XmlChildren(StringBuilder sb, JsonObject o, int indent)
    {
        var pad = new string(' ', indent);
        foreach (var (key, node) in o)
            switch (node)
            {
                case JsonObject child:
                    sb.Append(pad).Append('<').Append(key).Append(">\n");
                    XmlChildren(sb, child, indent + 2);
                    sb.Append(pad).Append("</").Append(key).Append(">\n");
                    break;
                case JsonArray items when key == "ladder":
                    foreach (var item in items.OfType<JsonObject>())
                    {
                        sb.Append(pad).Append("<ladder charge=\"").Append(SecurityElement.Escape(Text(item["charge"]))).Append("\">\n");
                        var rest = new JsonObject();
                        foreach (var (k, v) in item) if (k != "charge") rest[k] = v?.DeepClone();
                        XmlChildren(sb, rest, indent + 2);
                        sb.Append(pad).Append("</ladder>\n");
                    }
                    break;
                case JsonArray points when key == "datapoints":
                    sb.Append(pad).Append("<datapoints>\n");
                    for (int i = 0; i < points.Count; i++)
                    {
                        sb.Append(pad).Append("  <point index=\"").Append(i.ToString(Inv)).Append('"');
                        if (points[i] is JsonObject p)
                            foreach (var (k, v) in p) sb.Append(' ').Append(k).Append("=\"").Append(SecurityElement.Escape(Text(v))).Append('"');
                        sb.Append(" />\n");
                    }
                    sb.Append(pad).Append("</datapoints>\n");
                    break;
                case JsonArray items when key is "errors" or "warnings":
                    foreach (var item in items) XmlEntry(sb, pad, key[..^1], null, Text(item));
                    break;
                case JsonArray items:
                    sb.Append(pad).Append('<').Append(key).Append(">\n");
                    for (int i = 0; i < items.Count; i++)
                        if (items[i] is JsonObject child)
                            XmlChildren(sb, new JsonObject { ["idx" + i.ToString(Inv)] = child.DeepClone() }, indent + 2);
                        else XmlEntry(sb, pad + "  ", "value", null, Text(items[i]));
                    sb.Append(pad).Append("</").Append(key).Append(">\n");
                    break;
                default:
                    XmlEntry(sb, pad, "value", key, Text(node));
                    break;
            }
    }

    /// <summary>GRT's XmlEntry: &lt;tag name= value= unit= type= /&gt;; name only when it is not the tag.</summary>
    static void XmlEntry(StringBuilder sb, string pad, string tag, string? name, string text)
    {
        var (value, unit, number) = Split(text);
        sb.Append(pad).Append('<').Append(tag);
        if (name != null && name != tag) sb.Append(" name=\"").Append(SecurityElement.Escape(name)).Append('"');
        sb.Append(" value=\"").Append(SecurityElement.Escape(value)).Append('"');
        if (unit != null) sb.Append(" unit=\"").Append(SecurityElement.Escape(unit)).Append('"');
        sb.Append(" type=\"").Append(number ? "number" : "string").Append("\" />\n");
    }

    // ---------- CSV ----------

    /// <summary>GRT's CSV export: a folder with one file per spec section, and per result a "Results &lt;charge&gt;"
    /// folder with results, messages, datapointsinfo and datapoints.</summary>
    /// <summary>Built in a new sibling folder, then put in place: an earlier export of the same name is replaced whole
    /// (no stale results), and a folder holding anything else is refused untouched.</summary>
    static void Csv(string folder, JsonObject tree)
    {
        if (CsvTaken(folder)) throw new IOException(Strings.Format("ExpRes_CsvNotExport", folder));
        var temp = folder + ".export-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            CsvInto(temp, tree);
            if (!Directory.Exists(folder)) { Directory.Move(temp, folder); return; }
            // the earlier export goes aside first, so a failed move never leaves the user with neither
            var old = folder + ".old-" + Guid.NewGuid().ToString("N")[..8];
            Directory.Move(folder, old);
            try { Directory.Move(temp, folder); }
            catch { Directory.Move(old, folder); throw; }
            try { Directory.Delete(old, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        catch
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>A file, or a folder that is not an earlier export, already has the CSV folder's name: the export would
    /// be refused, so it is said before any "Replace it?" question.</summary>
    internal static bool CsvTaken(string folder) => File.Exists(folder) || Directory.Exists(folder) && !IsCsvExport(folder);

    static readonly string[] ResultFiles = ["results", "messages", "datapointsinfo", "datapoints"];

    /// <summary>Only what <see cref="CsvInto"/> writes: the spec .csv files, and "Results …" folders of the result .csv
    /// files (hidden files such as .DS_Store aside). An empty folder holds nothing to lose.</summary>
    static bool IsCsvExport(string folder)
    {
        static bool Only(string d, string[] names) => Directory.EnumerateFiles(d).All(f => Path.GetFileName(f) is var n
            && (n.StartsWith('.') || Path.GetExtension(n).Equals(".csv", StringComparison.OrdinalIgnoreCase)
                && names.Contains(Path.GetFileNameWithoutExtension(n), StringComparer.OrdinalIgnoreCase)));
        return Only(folder, Specs) && Directory.EnumerateDirectories(folder).All(d =>
            Path.GetFileName(d).StartsWith("Results ", StringComparison.Ordinal) && Only(d, ResultFiles) && !Directory.EnumerateDirectories(d).Any());
    }

    static void CsvInto(string folder, JsonObject tree)
    {
        Directory.CreateDirectory(folder);
        foreach (var key in Specs)
            if (tree[key] is JsonObject section) CsvFile(Path.Combine(folder, key + ".csv"), l => CsvValues(l, section));
        var items = Items(tree).ToList();
        var names = Unique(items.Select(i => ResultsName(i, Path.GetInvalidFileNameChars())));
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var dir = Path.Combine(folder, names[i]);
            Directory.CreateDirectory(dir);
            var results = item["results"] as JsonObject
                ?? new JsonObject { ["error"] = Text(item["error"]) };
            CsvFile(Path.Combine(dir, "results.csv"), l => CsvValues(l, results));
            if (item["messages"] is JsonObject messages)
                CsvFile(Path.Combine(dir, "messages.csv"), l =>
                {
                    foreach (var (k, v) in messages) if (v is JsonArray a) CsvArray(l, k, a);
                });
            if (item["datapointsinfo"] is JsonObject info) CsvFile(Path.Combine(dir, "datapointsinfo.csv"), l => CsvValues(l, info));
            if (item["datapoints"] is JsonArray points) CsvFile(Path.Combine(dir, "datapoints.csv"), l => CsvArray(l, "value", points));
        }
    }

    static void CsvFile(string path, Action<List<string>> fill)
    {
        var lines = new List<string>();
        fill(lines);
        AtomicFile.WriteAllText(path, string.Concat(lines.Select(l => l + Environment.NewLine)), Utf8);
    }

    static string Cell(string text) =>
        IsNumber(text) ? text : "\"" + text.Replace("\"", "\"\"") + "\"";

    /// <summary>GRT's CSV_AddValues: header name,value, rows "key",value; child objects and arrays follow.</summary>
    static void CsvValues(List<string> lines, JsonObject o)
    {
        if (lines.Count > 0) lines.Add("");
        lines.Add("name,value");
        foreach (var (k, v) in o)
            if (v is not JsonObject and not JsonArray) lines.Add(Cell(k).StartsWith('"') ? Cell(k) + "," + Cell(Text(v)) : "\"" + k + "\"," + Cell(Text(v)));
        foreach (var (k, v) in o)
            if (v is JsonObject child) CsvValues(lines, child);
            else if (v is JsonArray a) CsvArray(lines, k, a);
    }

    /// <summary>GRT's CSV_AddArray: header index,&lt;keys…&gt; (objects) or index,&lt;name&gt; (texts).</summary>
    static void CsvArray(List<string> lines, string name, JsonArray a)
    {
        if (lines.Count > 0) lines.Add("");
        var keys = a.FirstOrDefault() is JsonObject first ? first.Select(kv => kv.Key).ToList() : null;
        lines.Add("index," + string.Join(",", keys ?? [name]));
        for (int i = 0; i < a.Count; i++)
            lines.Add(i.ToString(Inv) + "," + (a[i] is JsonObject o && keys != null
                ? string.Join(",", keys.Select(k => Cell(Text(o[k]))))
                : Cell(Text(a[i]))));
    }

    // ---------- ODS ----------

    static readonly XNamespace Office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    static readonly XNamespace Table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    static readonly XNamespace TextNs = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    const string OdsMime = "application/vnd.oasis.opendocument.spreadsheet";

    /// <summary>An OpenDocument spreadsheet: "Cartridge Specs" (section, name, value, unit), for a ladder a "Ladder"
    /// sheet with every charge side by side, then one sheet per result (results, messages, datapoints info and the data
    /// points), numbers as number cells.</summary>
    public static byte[] Ods(JsonObject tree)
    {
        var sheets = new List<(string Name, List<string?[]> Rows)>();
        var specs = new List<string?[]> { new[] { "Section", "Name", "Value", "Unit" } };
        foreach (var key in Specs)
            if (tree[key] is JsonObject section)
                foreach (var (k, v) in section) specs.Add(Row(key, k, Text(v)));
        sheets.Add(("Cartridge Specs", specs));

        var items = Items(tree).ToList();
        if (tree["ladder"] is JsonArray) sheets.Add(("Ladder", LadderRows(items)));
        var names = Unique(items.Select(i => ResultsName(i, ['[', ']', '*', '?', ':', '/', '\\', '\''])));
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var rows = new List<string?[]> { new[] { "Name", "Value", "Unit" } };
            rows.Add(Row(null, "charge", Text(item["charge"]))[1..]);
            if (item["error"] is { } error) rows.Add(["error", Text(error)]);
            if (item["results"] is JsonObject results)
                foreach (var (k, v) in results) rows.Add(Row(null, k, Text(v))[1..]);
            if (item["messages"] is JsonObject messages)
            {
                rows.Add([]);
                rows.Add(["MsgType", "Message"]);
                foreach (var (k, v) in messages)
                    if (v is JsonArray a) foreach (var msg in a) rows.Add([k[..^1], Text(msg)]);
            }
            if (item["datapointsinfo"] is JsonObject info)
            {
                rows.Add([]);
                rows.Add(["Datapoints Info", "Value"]);
                foreach (var (k, v) in info) rows.Add([k, Text(v)]);
            }
            if (item["datapoints"] is JsonArray points && points.FirstOrDefault() is JsonObject first)
            {
                rows.Add([]);
                var keys = first.Select(kv => kv.Key).ToList();
                rows.Add(["index", .. keys]);
                for (int p = 0; p < points.Count; p++)
                    rows.Add([p.ToString(Inv), .. keys.Select(k => (string?)Text(points[p]![k]))]);
            }
            sheets.Add((names[i], rows));
        }

        var content = new XDocument(new XElement(Office + "document-content",
            new XAttribute(XNamespace.Xmlns + "office", Office), new XAttribute(XNamespace.Xmlns + "table", Table),
            new XAttribute(XNamespace.Xmlns + "text", TextNs), new XAttribute(Office + "version", "1.2"),
            new XElement(Office + "body", new XElement(Office + "spreadsheet",
                sheets.Select(s => new XElement(Table + "table", new XAttribute(Table + "name", s.Name),
                    new XElement(Table + "table-column", new XAttribute(Table + "number-columns-repeated",
                        Math.Max(1, s.Rows.Max(r => r.Length)))),
                    s.Rows.Select(r => new XElement(Table + "table-row",
                        r.Length == 0 ? new XElement(Table + "table-cell") : null,
                        r.Select(OdsCell)))))))));

        XNamespace m = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
        var manifest = new XDocument(new XElement(m + "manifest", new XAttribute(XNamespace.Xmlns + "manifest", m),
            new XAttribute(m + "version", "1.2"),
            new XElement(m + "file-entry", new XAttribute(m + "full-path", "/"), new XAttribute(m + "version", "1.2"),
                new XAttribute(m + "media-type", OdsMime)),
            new XElement(m + "file-entry", new XAttribute(m + "full-path", "content.xml"), new XAttribute(m + "media-type", "text/xml"))));

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            // ODF: "mimetype" first and stored, so the file's type can be read at a fixed offset.
            using (var s = zip.CreateEntry("mimetype", CompressionLevel.NoCompression).Open()) s.Write(Encoding.ASCII.GetBytes(OdsMime));
            using (var s = zip.CreateEntry("META-INF/manifest.xml").Open()) manifest.Save(s);
            using (var s = zip.CreateEntry("content.xml").Open()) content.Save(s);
        }
        return ms.ToArray();
    }

    /// <summary>The "Ladder" sheet: one column per charge ("Charge 1", "Charge 2", …, the same names every export) and
    /// one row per value (the charge first), each value's unit in the Unit column, so the ladder can be copied into
    /// another spreadsheet whole. A value a charge lacks is left empty.</summary>
    static List<string?[]> LadderRows(List<JsonObject> items)
    {
        var keys = new List<string> { "charge" };
        foreach (var item in items)
        {
            if (item["error"] is not null && !keys.Contains("error")) keys.Add("error");
            if (item["results"] is JsonObject results)
                foreach (var (k, v) in results) if (v is not JsonObject and not JsonArray && !keys.Contains(k)) keys.Add(k);
        }
        List<string?[]> rows = [["Name", "Unit", .. items.Select((_, i) => (string?)$"Charge {i + 1}")]];
        foreach (var key in keys)
        {
            string? unit = null;
            var cells = items.Select(item =>
            {
                var node = key switch { "charge" => item["charge"], "error" => item["error"], _ => (item["results"] as JsonObject)?[key] };
                if (node is null) return null;
                var (value, u, _) = key == "error" ? (Text(node), null, false) : Split(Text(node));
                unit ??= u;
                return (string?)value;
            }).ToList();
            rows.Add([key, unit, .. cells]);
        }
        return rows;
    }

    /// <summary>[section, name, value, unit]: a number with a unit is split so the value cell is a number.</summary>
    static string?[] Row(string? section, string name, string text)
    {
        var (value, unit, _) = Split(text);
        return [section, name, value, unit];
    }

    static XElement OdsCell(string? text) => text is null ? new XElement(Table + "table-cell")
        : IsNumber(text)
            ? new XElement(Table + "table-cell", new XAttribute(Office + "value-type", "float"),
                new XAttribute(Office + "value", text), new XElement(TextNs + "p", text))
            : new XElement(Table + "table-cell", new XAttribute(Office + "value-type", "string"), new XElement(TextNs + "p", text));
}
