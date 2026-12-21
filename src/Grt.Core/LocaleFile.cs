// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>One text of a language: id <c>Group.kName</c>.</summary>
public sealed class LocaleEntry
{
    internal LocaleEntry(string group, string name, string value) => (Group, Name, Value) = (group, name, value);

    public string Group { get; }
    public string Name { get; }
    public string Id => Group + "." + Name;
    public string Value { get; internal set; }
    /// <summary>Translated (edited="true" in a .locale, or set in the editor).</summary>
    public bool Edited { get; internal set; }
    /// <summary>Set since the last load or save.</summary>
    public bool Changed { get; internal set; }
    /// <summary>The text is a first translation shipped with GRTMultiPlatform (Prefill), to be checked.</summary>
    public bool FirstTranslation { get; internal set; }
}

/// <summary>An entry as it is now (for undo): its value and flags.</summary>
public readonly record struct LocaleEntryState(string Group, string Name, string Value, bool Edited, bool Changed);

/// <summary>A group of texts (a window or App), names sorted ordinal.</summary>
public sealed class LocaleGroup
{
    internal readonly List<LocaleEntry> List = [];

    internal LocaleGroup(string name) => Name = name;

    public string Name { get; }
    public IReadOnlyList<LocaleEntry> Entries => List;
    /// <summary>Entries not yet Edited (GRT's "Group (n)").</summary>
    public int Unedited => List.Count(e => !e.Edited);
}

/// <summary>Translate Application..: one language, from its .locale XML.
/// Only ids <c>Group.kName</c> (split at the first "."; the name starts with "k"); groups and names sorted ordinal.
/// Line endings are kept as \n.</summary>
public sealed class LocaleFile
{
    readonly List<LocaleGroup> _groups = [];
    readonly Dictionary<string, LocaleEntry> _byId = new(StringComparer.Ordinal);

    LocaleFile(string code) => Code = code;

    public string Code { get; }
    /// <summary>The file it was loaded from or saved to; null for a new language or one made from shipped files.</summary>
    public string? Path { get; set; }
    public string? LastEditGroup { get; set; }
    public string? LastEditName { get; set; }
    public IReadOnlyList<LocaleGroup> Groups => _groups;
    public bool HasChanges { get; private set; }
    /// <summary>Saves done (for undo: whether the file was written since).</summary>
    public int SaveCount { get; private set; }
    public int Count => _byId.Count;
    public int EditedCount => _byId.Values.Count(e => e.Edited);
    /// <summary>Share of Edited entries, 0..1 (0 when empty): the editor's progress bar.</summary>
    public double EditedShare => Count == 0 ? 0 : (double)EditedCount / Count;

    public LocaleEntry? Find(string id) => _byId.GetValueOrDefault(id);
    public LocaleEntry? Find(string group, string name) => Find(group + "." + name);

    /// <summary>Ids and texts (e.g. for GuiTranslation), optionally only the Edited ones.</summary>
    public Dictionary<string, string> Texts(bool editedOnly = false) =>
        _byId.Values.Where(e => !editedOnly || e.Edited).ToDictionary(e => e.Id, e => e.Value, StringComparer.Ordinal);

    /// <summary>A language from ids → texts; nothing Edited.</summary>
    public static LocaleFile FromTexts(string code, IReadOnlyDictionary<string, string> texts)
    {
        var f = new LocaleFile(code);
        foreach (var (id, text) in texts)
            if (Split(id) is ({} g, {} n)) f.Add(g, n, text, false);
        return f;
    }

    /// <summary>A new language: a copy of <paramref name="english"/>, nothing Edited.</summary>
    public static LocaleFile CreateFrom(string code, LocaleFile english)
    {
        var f = new LocaleFile(code);
        f.MergeDefaults(english);
        return f;
    }

    /// <summary>A .locale file; Path = <paramref name="path"/>.</summary>
    /// <exception cref="InvalidDataException">bad file</exception>
    public static LocaleFile Load(string path)
    {
        var f = Parse(BoundedFile.ReadAllText(path));
        f.Path = path;
        return f;
    }

    /// <summary>GRT's .locale XML. isocode trimmed and lower-cased, empty = "unknown"; edited is true / 1 in any case.
    /// Values are URL-decoded, as GRT does (it saves them with EncodeURLComponent: space %20, line break %0D);
    /// a % that doesn't start a UTF-8 %XX sequence is kept.</summary>
    /// <exception cref="InvalidDataException">not XML, or no &lt;GordonsReloadingTool&gt;&lt;localization&gt;</exception>
    public static LocaleFile Parse(string xml)
    {
        XDocument doc;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            doc = XDocument.Load(reader);
        }
        catch (XmlException e) { throw new InvalidDataException(e.Message, e); }
        if (doc.Root?.Name != "GordonsReloadingTool") throw new InvalidDataException("can't find node <GordonsReloadingTool>");
        var loc = doc.Root.Element("localization") ?? throw new InvalidDataException("can't find node <localization>");
        var code = ((string?)loc.Attribute("isocode") ?? "").Trim().ToLowerInvariant();
        var f = new LocaleFile(code.Length == 0 ? "unknown" : code);
        foreach (var c in loc.Elements("config"))
        {
            var v = Decode((string?)c.Attribute("value"));
            switch ((string?)c.Attribute("name"))
            {
                case "lastEditGroup": f.LastEditGroup = v; break;
                case "lastEditName": f.LastEditName = v; break;
            }
        }
        foreach (var c in loc.Elements("constant"))
        {
            if (Split((string?)c.Attribute("name") ?? "") is not ({} g, {} n)) continue;
            var edited = ((string?)c.Attribute("edited") ?? "").Trim();
            f.Add(g, n, Decode((string?)c.Attribute("value")) ?? "",
                edited.Equals("true", StringComparison.OrdinalIgnoreCase) || edited == "1");
        }
        return f;
    }

    /// <summary>Adds the ids this language lacks with <paramref name="english"/>'s texts, not Edited.</summary>
    public void MergeDefaults(LocaleFile english)
    {
        foreach (var e in english._byId.Values)
            if (!_byId.ContainsKey(e.Id)) Add(e.Group, e.Name, e.Value, false);
    }

    /// <summary>Lays <paramref name="other"/>'s Edited entries over this one (Edited, not Changed), and its last
    /// edited entry when it has one.</summary>
    public void Overlay(LocaleFile other)
    {
        foreach (var e in other._byId.Values.Where(e => e.Edited))
        {
            var mine = Find(e.Id) ?? Add(e.Group, e.Name, e.Value, true);
            mine.Value = e.Value;
            mine.Edited = true;
        }
        if (other.LastEditGroup != null) (LastEditGroup, LastEditName) = (other.LastEditGroup, other.LastEditName);
    }

    /// <summary>Leaves out the entries whose id <paramref name="which"/> takes (and groups left empty).</summary>
    public void Remove(Func<string, bool> which)
    {
        foreach (var e in _byId.Values.Where(e => which(e.Id)).ToList())
        {
            _byId.Remove(e.Id);
            var g = _groups.First(g => g.Name == e.Group);
            g.List.Remove(e);
            if (g.List.Count == 0) _groups.Remove(g);
        }
    }

    /// <summary>First translations: <paramref name="other"/>'s texts that aren't Edited, of the ids <paramref name="which"/>
    /// takes, become the text of entries this one hasn't Edited (added when missing), still not Edited but FirstTranslation.</summary>
    public void Prefill(LocaleFile other, Func<string, bool> which)
    {
        foreach (var e in other._byId.Values.Where(e => !e.Edited && e.Value.Length > 0 && which(e.Id)))
        {
            var mine = Find(e.Id) ?? Add(e.Group, e.Name, e.Value, false);
            if (!mine.Edited) (mine.Value, mine.FirstTranslation) = (e.Value, true);
        }
    }

    /// <summary>A translation: Value, Edited and Changed; adds the entry when missing.</summary>
    /// <exception cref="ArgumentException">not a Group.kName id</exception>
    public void Set(string group, string name, string value)
    {
        if (Split(group + "." + name) is not ({} g, {} n) || g != group) throw new ArgumentException($"not a text id: {group}.{name}");
        var e = Find(group, name) ?? Add(g, n, "", false);
        e.Value = Normalise(value);
        e.Edited = e.Changed = HasChanges = true;
    }

    /// <summary>The entry's value and flags now, or null when there is no such entry.</summary>
    public LocaleEntryState? State(string id) =>
        Find(id) is { } e ? new LocaleEntryState(e.Group, e.Name, e.Value, e.Edited, e.Changed) : null;

    /// <summary>Undo: puts the entries back as <paramref name="states"/> (adding missing ones) and HasChanges as
    /// <paramref name="hasChanges"/>, or true while another entry is still Changed.</summary>
    public void Restore(IEnumerable<LocaleEntryState> states, bool hasChanges)
    {
        foreach (var s in states)
        {
            var e = Find(s.Group, s.Name) ?? Add(s.Group, s.Name, s.Value, s.Edited);
            e.Value = Normalise(s.Value);
            (e.Edited, e.Changed) = (s.Edited, s.Changed);
        }
        HasChanges = hasChanges || _byId.Values.Any(e => e.Changed);
    }

    /// <summary>GRT's .locale XML: one space indent, lines joined with \n. Values are plain text (XML-escaped) except
    /// % → %25, so GRT's URL decoding and ours read them back as written.</summary>
    public string ToXml()
    {
        var lines = new List<string>
        {
            """<?xml version="1.0" encoding="UTF-8" standalone="yes" ?>""",
            "<GordonsReloadingTool>",
            $""" <localization isocode="{Escape(Code)}">""",
            $""" <config name="lastEditGroup" value="{Escape(LastEditGroup ?? "")}" />""",
            $""" <config name="lastEditName" value="{Escape(LastEditName ?? "")}" />""",
        };
        foreach (var e in _groups.SelectMany(g => g.List))
            lines.Add($""" <constant name="{Escape(e.Id)}" value="{Escape(e.Value)}" edited="{(e.Edited ? "true" : "false")}" />""");
        lines.Add(" </localization>");
        lines.Add("</GordonsReloadingTool>");
        return string.Join("\n", lines);
    }

    /// <summary>Saves as .locale (UTF-8, no BOM) to <paramref name="path"/> or Path (.locale added when it has another
    /// ending). Path = the file written; Changed and HasChanges are cleared, SaveCount goes up.</summary>
    /// <returns>the file written</returns>
    /// <exception cref="InvalidOperationException">no path given and Path is null</exception>
    public string Save(string? path = null)
    {
        path ??= Path ?? throw new InvalidOperationException("no file to save to");
        path = LocaleName(path);
        AtomicFile.WriteAllText(path, ToXml(), new UTF8Encoding(false));
        Path = path;
        foreach (var e in _byId.Values) e.Changed = false;
        HasChanges = false;
        SaveCount++;
        return path;
    }

    LocaleEntry Add(string group, string name, string value, bool edited)
    {
        var e = new LocaleEntry(group, name, Normalise(value)) { Edited = edited };
        var gi = BinaryFind(_groups, group, g => g.Name);
        if (gi < 0) _groups.Insert(gi = ~gi, new LocaleGroup(group));
        var list = _groups[gi].List;
        var ni = BinaryFind(list, name, x => x.Name);
        if (ni >= 0) list[ni] = e;
        else list.Insert(~ni, e);
        _byId[e.Id] = e;
        return e;
    }

    static int BinaryFind<T>(List<T> list, string key, Func<T, string> keyOf)
    {
        int lo = 0, hi = list.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2, c = string.CompareOrdinal(keyOf(list[mid]), key);
            if (c == 0) return mid;
            if (c < 0) lo = mid + 1;
            else hi = mid - 1;
        }
        return ~lo;
    }

    static (string Group, string Name)? Split(string id)
    {
        var dot = id.IndexOf('.');
        if (dot <= 0) return null;
        var name = id[(dot + 1)..];
        return name.StartsWith('k') ? (id[..dot], name) : null;
    }

    /// <summary>The .locale for a name the user typed: one ending .locale is kept, anything else ("Deutsch v1.2") gets
    /// .locale added.</summary>
    public static string LocaleName(string name) =>
        name.EndsWith(".locale", StringComparison.OrdinalIgnoreCase) ? name : name + ".locale";

    /// <summary>Line endings as \n; characters XML 1.0 can't hold (control characters, lone surrogates) dropped, so
    /// the saved file can always be read back.</summary>
    static string Normalise(string s)
    {
        s = s.Replace("\r\n", "\n").Replace('\r', '\n');
        var b = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            if (i + 1 < s.Length && XmlConvert.IsXmlSurrogatePair(s[i + 1], s[i])) b.Append(s, i++, 2);
            else if (XmlConvert.IsXmlChar(s[i])) b.Append(s[i]);
        }
        return b.Length == s.Length ? s : b.ToString();
    }

    static string? Decode(string? s) => s?.Contains('%') == true ? Uri.UnescapeDataString(s) : s;

    static string Escape(string s) => new StringBuilder(s)
        .Replace("%", "%25").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;")
        .Replace("\n", "&#10;").Replace("\r", "&#13;").Replace("\t", "&#9;").ToString();
}
