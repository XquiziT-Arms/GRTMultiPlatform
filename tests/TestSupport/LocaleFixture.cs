// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;

namespace TestSupport;

/// <summary>Language files for the GUI language and translation editor tests, by GMP id ("GMP_Text.kGun").</summary>
public static class LocaleFixture
{
    /// <summary>A translator's .locale in <paramref name="dir"/> (default &lt;code&gt;.locale): every non-empty text
    /// Edited, or (<paramref name="edited"/> false) none, as the shipped first translations.</summary>
    public static string Language(string dir, string code, IEnumerable<(string Id, string Text)> entries, string? name = null,
        bool edited = true)
    {
        var path = Path.Combine(dir, name ?? code + ".locale");
        new XDocument(new XElement("GordonsReloadingTool", new XElement("localization", new XAttribute("isocode", code),
            entries.Select(e => new XElement("constant", new XAttribute("name", e.Id), new XAttribute("value", e.Text),
                new XAttribute("edited", edited && e.Text.Length > 0 ? "true" : "false")))))).Save(path);
        return path;
    }

    /// <summary>Our English by key, as GuiLanguages takes it: "GMP_Text.kGun" → "Text_Gun", "GMP.kAppTitle" → "AppTitle".</summary>
    public static Dictionary<string, string> Own(IEnumerable<(string Id, string Text)> entries) =>
        entries.ToDictionary(e => Key(e.Id), e => e.Text, StringComparer.Ordinal);

    public static string Key(string id)
    {
        var dot = id.IndexOf(".k", StringComparison.Ordinal);
        return id.StartsWith("GMP.k", StringComparison.Ordinal) ? id[5..] : id[4..dot] + "_" + id[(dot + 2)..];
    }
}
