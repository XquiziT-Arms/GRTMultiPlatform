// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Grt.Core.Import;

/// <summary>One worksheet: its tab name and its rows of cell text.</summary>
public sealed record XlsxSheet(string Name, List<List<string>> Rows);

/// <summary>The cell text of an .xlsx workbook, no formatting: shared, inline and rich-text
/// strings, numbers and booleans as written in the file. A cell keeps its column (the gaps become ""); empty rows are
/// left out. Sheets come in the workbook's tab order. The file is untrusted: the limits of <see cref="XlsSheets"/> apply
/// (file size, sheets, columns A-IV, cells), each XML part may unpack to at most <see cref="MaxPart"/> bytes and all of them together to
/// <see cref="MaxTotal"/>, and a part
/// that several sheets name is read once (for the first of them).</summary>
public static class XlsxSheets
{
    static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace Pr = "http://schemas.openxmlformats.org/package/2006/relationships";

    const long MaxPart = 16 << 20, MaxTotal = 32 << 20;

    /// <summary>The sheets, or none when the stream is not a zip or holds no workbook. Throws InvalidDataException when
    /// the zip or its XML is damaged, or the workbook is over the limits.</summary>
    public static IReadOnlyList<XlsxSheet> Read(Stream stream)
    {
        if (!stream.CanSeek)
        {
            var copy = new MemoryStream();
            var buffer = new byte[81920];
            for (int n; (n = stream.Read(buffer)) > 0; copy.Write(buffer, 0, n))
                if (copy.Length + n > XlsSheets.MaxBytes) throw Damaged();   // as XlsSheets.Read bounds its copy
            copy.Position = 0;
            stream = copy;
        }
        if (stream.Length - stream.Position > XlsSheets.MaxBytes) throw Damaged();
        var start = stream.Position;
        var isZip = stream.ReadByte() == 'P' && stream.ReadByte() == 'K';
        stream.Position = start;
        if (!isZip) return [];
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            var unpack = MaxTotal;   // what the parts still read may unpack to, together
            if (Load(zip, "xl/workbook.xml", ref unpack) is not { } book) return [];
            var rels = Load(zip, "xl/_rels/workbook.xml.rels", ref unpack)?.Root?.Elements(Pr + "Relationship").ToList() ?? [];
            var sharedPart = rels.FirstOrDefault(r => ((string?)r.Attribute("Type") ?? "").EndsWith("/sharedStrings"));
            var shared = Load(zip, sharedPart != null ? Part(sharedPart) : "xl/sharedStrings.xml", ref unpack)?.Root?
                .Elements(M + "si").Select(Text).ToList() ?? [];

            var sheets = new List<XlsxSheet>();
            int cells = XlsSheets.MaxCells, chars = XlsSheets.MaxChars;
            var read = new HashSet<string>();   // sheets naming a part already read are left out
            foreach (var sheet in book.Descendants(M + "sheet"))
            {
                var id = (string?)sheet.Attribute(R + "id");
                if (rels.FirstOrDefault(r => (string?)r.Attribute("Id") == id) is not { } rel
                    || !read.Add(Part(rel)) || Load(zip, Part(rel), ref unpack) is not { } part) continue;
                if (sheets.Count == XlsSheets.MaxSheets) throw Damaged();
                sheets.Add(new((string?)sheet.Attribute("name") ?? "", Rows(part, shared, ref cells, ref chars)));
            }
            return sheets;
        }
        catch (XmlException) { throw Damaged(); }
    }

    static InvalidDataException Damaged() => new("the .xlsx workbook is damaged");

    // left: the cells the workbook may still give, the gaps counted; chars: the characters of cell text.
    static List<List<string>> Rows(XDocument sheet, List<string> shared, ref int left, ref int chars)
    {
        var rows = new List<List<string>>();
        foreach (var row in sheet.Descendants(M + "row"))
        {
            var cells = new List<string>();
            foreach (var c in row.Elements(M + "c"))
            {
                var col = Column((string?)c.Attribute("r")) ?? cells.Count;
                if (col >= XlsSheets.MaxColumns || col < cells.Count) continue;   // past IV; out of order: keep the first
                if ((left -= col + 1 - cells.Count) < 0) throw Damaged();
                while (cells.Count < col) cells.Add("");
                var v = (string?)c.Element(M + "v") ?? "";
                var text = (string?)c.Attribute("t") switch
                {
                    "s" => int.TryParse(v, out var i) && i >= 0 && i < shared.Count ? shared[i] : "",
                    "inlineStr" => c.Element(M + "is") is { } s ? Text(s) : "",
                    _ => v,
                };
                if ((chars -= text.Length) < 0) throw Damaged();   // a shared string counts in every cell showing it
                cells.Add(text);
            }
            while (cells.Count > 0 && cells[^1].Length == 0) cells.RemoveAt(cells.Count - 1);
            if (cells.Count > 0) rows.Add(cells);
        }
        return rows;
    }

    // "C12" → 2; null without a reference; int.MaxValue past the columns we keep.
    static int? Column(string? reference)
    {
        if (string.IsNullOrEmpty(reference) || !char.IsAsciiLetter(reference[0])) return null;
        var col = 0;
        foreach (var ch in reference.TakeWhile(char.IsAsciiLetter))
            if ((col = col * 26 + char.ToUpperInvariant(ch) - 'A' + 1) > XlsSheets.MaxColumns) return int.MaxValue;
        return col - 1;
    }

    // A string item: plain <t>, or rich-text runs <r><t>; phonetic runs (<rPh>) are left out.
    static string Text(XElement si) =>
        string.Concat(si.Elements(M + "t").Concat(si.Elements(M + "r").Elements(M + "t")).Select(t => t.Value));

    // A relationship target: relative to xl/, or absolute from the package root.
    static string Part(XElement rel)
    {
        var target = (string?)rel.Attribute("Target") ?? "";
        return target.StartsWith('/') ? target[1..] : "xl/" + target;
    }

    static XDocument? Load(ZipArchive zip, string path, ref long left)
    {
        if (zip.GetEntry(path) is not { } entry) return null;
        if (entry.Length > MaxPart || (left -= entry.Length) < 0) throw Damaged();
        // Count what is really unpacked too: the header's size is the file's own claim.
        using var s = entry.Open();
        var data = new MemoryStream();
        var buffer = new byte[81920];
        for (int n; (n = s.Read(buffer)) > 0; data.Write(buffer, 0, n))
            if (data.Length + n > entry.Length) throw Damaged();
        data.Position = 0;
        return GrtXml.Load(data);
    }
}
