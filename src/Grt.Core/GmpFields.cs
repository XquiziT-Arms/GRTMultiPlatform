// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>GMP's own load inputs (CBTO, BBTO, primer, brass, barrel round count, tuner, the BNP1 seed, the load's own Kolbe Ba) and the "GMP fields" note
/// that carries them through GRT. GRT skips inputs it doesn't know and leaves them out when it saves, but it keeps
/// notes. So a save also writes the fields as a note (GRT users can read them there), and an open takes the note out
/// again and puts back any field the file has lost. So GMP loads stay GRT-compatible.</summary>
public static class GmpFields
{
    public const string NoteTitle = "GMP fields";

    const string Header =
        "GRTMultiPlatform fields. Gordon's Reloading Tool doesn't keep these when it saves a load; GMP puts them back from this note.";

    /// <summary>The header older GMP versions wrote: a note that starts with it is still the generated one.</summary>
    const string OldHeader = "GRTMultiPlatform fields. GRT doesn't keep these when it saves a load; GMP puts them back from this note.";

    sealed record Field(string Section, string Name, string Label, bool Number);

    static readonly Field[] All =
    [
        new("projectile", "cbto", "CBTO", true), new("projectile", "bbto", "BBTO", true),
        new("propellant", "primer", "Primer", false), new("propellant", "brass", "Brass", false),
        new("propellant", "pn", "Pressure exponent", true),
        new("gun", "roundcount", "Barrel round count", true), new("gun", "tuner", "Tuner setting", false),
        // the load's own BNP1 seed (Bnp1LoadSeed)
        new(Bnp1LoadSeed.Section, Bnp1LoadSeed.BaseName, "BNP1 seed base", false),
        new(Bnp1LoadSeed.Section, Bnp1LoadSeed.BaName, "BNP1 seed Ba", true),
        new(Bnp1LoadSeed.Section, Bnp1LoadSeed.ForName, "BNP1 seed made for", false),
        new(Bnp1LoadSeed.Section, Bnp1LoadSeed.PowderKeyName, "BNP1 seed powder", false),
        // the load's own Kolbe Ba (Bnp1LoadBa)
        new(Bnp1LoadBa.Section, Bnp1LoadBa.BaseName, "Load's Kolbe base", false),
        new(Bnp1LoadBa.Section, Bnp1LoadBa.BaName, "Load's Kolbe Ba", true),
        new(Bnp1LoadBa.Section, Bnp1LoadBa.SourceName, "Load's Kolbe Ba source", false),
        new(Bnp1LoadBa.Section, Bnp1LoadBa.PowderKeyName, "Load's Kolbe Ba powder", false),
        new(Bnp1LoadBa.Section, Bnp1LoadBa.LineName, "Load's Kolbe Ba name", false),
        // the load's own model, kept while "Model applies to: This tab only" is on (LoadModel)
        new(LoadModel.Section, LoadModel.ModelName, "Load's model", false),
        new(LoadModel.Section, LoadModel.CompareName, "Load's compare with Gordon's", false),
        new(LoadModel.Section, LoadModel.HeatLossName, "Load's Kolbe heat loss", true),
        new(LoadModel.Section, LoadModel.CovolumeName, "Load's Kolbe covolume", false),
        // the load's trued BC (LoadTruedBc), beside the projectile's own BCs
        new(LoadTruedBc.Section, LoadTruedBc.BcName, "Trued BC", true),
        new(LoadTruedBc.Section, LoadTruedBc.ModelName, "Trued BC model", false),
        new(LoadTruedBc.Section, LoadTruedBc.MethodName, "Trued BC method", false),
        new(LoadTruedBc.Section, LoadTruedBc.DateName, "Trued BC date", false),
        new(LoadTruedBc.Section, LoadTruedBc.BulletName, "Trued BC bullet", false),
    ];

    /// <summary>The GMP inputs kept in <paramref name="section"/> (e.g. "propellant": primer, brass).</summary>
    public static IEnumerable<string> In(string section) =>
        All.Where(f => f.Section.Equals(section, StringComparison.OrdinalIgnoreCase)).Select(f => f.Name);

    static XElement? Root(XDocument x) => x.Root?.Element("InnerBallistikInput");

    static XElement? Section(XElement root, string name) =>
        root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));

    static XElement? Input(XElement root, Field f) =>
        Section(root, f.Section)?.Elements("input").FirstOrDefault(i => (string?)i.Attribute("name") == f.Name);

    static string Decode(XElement e, string attr) => Uri.UnescapeDataString((string?)e.Attribute(attr) ?? "");

    /// <summary>The generated notes only: title and the header line. A note the user called "GMP fields" is theirs.</summary>
    static List<XElement> Notes(XElement root) =>
        Section(root, "appendix")?.Elements().Where(e => e.Name.LocalName.Equals("note", StringComparison.OrdinalIgnoreCase)
            && Decode(e, "title") == NoteTitle && Decode(e, "text") is var text
            && (text.StartsWith(Header, StringComparison.Ordinal) || text.StartsWith(OldHeader, StringComparison.Ordinal))).ToList() ?? [];

    /// <summary>The file's copy (Save): replaces any GMP fields note with one listing the fields that have a value,
    /// as the appendix's last tab; no note when none has.</summary>
    internal static void AddNote(XDocument x)
    {
        if (Root(x) is not { } root) return;
        Notes(root).ForEach(n => n.Remove());
        var lines = All.Select(f => (f, Input: Input(root, f)))
            .Where(p => p.Input != null && Decode(p.Input, "value").Trim().Length > 0)
            .Select(p => Line(p.f, p.Input!)).ToList();
        if (lines.Count == 0) return;
        var appendix = Section(root, "appendix");
        if (appendix == null) root.Add(appendix = new XElement("appendix"));
        var index = appendix.Elements().Select(e => LoadAppendix.IndexOf(e)).Where(i => i != int.MaxValue)
            .DefaultIfEmpty(0).Max() + 1;
        appendix.Add(new XElement("note",
            new XAttribute("index", index.ToString(CultureInfo.InvariantCulture)), new XAttribute("hasfocus", "false"),
            new XAttribute("showinreport", "false"), new XAttribute("reporttemplate", "false"),
            new XAttribute("title", Uri.EscapeDataString(NoteTitle)),
            new XAttribute("text", Uri.EscapeDataString(string.Join("\r\n", (string[])[Header, "", .. lines])))));
    }

    static string Line(Field f, XElement input)
    {
        var value = Decode(input, "value").ReplaceLineEndings(" ").Trim();
        // the comparator lengths (not solver inputs) without binary noise, as their boxes show them:
        // "BBTO: 15.7734 mm", not 15.773399999999999
        if (f.Name is "cbto" or "bbto" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && double.IsFinite(v))
            value = v.ToString("G10", CultureInfo.InvariantCulture);
        var unit = f.Number ? Decode(input, "unit").Trim() : "";
        return $"{f.Label}: {value}{(unit.Length > 0 ? " " + unit : "")}";
    }

    /// <summary>The opened file (Open, Reload): takes the GMP fields note out and adds back each field it lists that
    /// the file has no input for. Returns the labels of the fields put back, in note order. Lines it can't read are
    /// skipped.</summary>
    internal static IReadOnlyList<string> TakeNote(XDocument x)
    {
        if (Root(x) is not { } root) return [];   // not a load: LoadDocument refuses it
        var notes = Notes(root);
        if (notes.Count == 0) return [];
        var text = Decode(notes[0], "text");
        notes.ForEach(n => n.Remove());
        var restored = new List<string>();
        foreach (var line in text.Split(["\r\n", "\r", "\n"], StringSplitOptions.None))
        {
            var f = All.FirstOrDefault(f => line.StartsWith(f.Label + ": ", StringComparison.Ordinal));
            if (f == null || restored.Contains(f.Label) || Input(root, f) != null) continue;
            var value = line[(f.Label.Length + 2)..].Trim();
            var unit = "";
            if (f.Number)
            {
                var parts = value.Split(' ', 2, StringSplitOptions.TrimEntries);
                if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || !double.IsFinite(v)) continue;
                value = parts[0];
                unit = parts.Length > 1 ? parts[1] : "";
            }
            if (value.Length == 0) continue;
            var section = Section(root, f.Section);
            if (section == null) root.Add(section = new XElement(f.Section));
            section.Add(new XElement("input", new XAttribute("name", f.Name), new XAttribute("value", Uri.EscapeDataString(value)),
                new XAttribute("unit", unit), new XAttribute("type", f.Number ? "decimal" : "string"), new XAttribute("descr", "")));
            restored.Add(f.Label);
        }
        return restored;
    }
}
