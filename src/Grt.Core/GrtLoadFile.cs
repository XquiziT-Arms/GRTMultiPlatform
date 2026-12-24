// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>Reads and writes .grtload files. A file saves in GRT's layout (<see cref="Write"/>), so one GRT wrote
/// saves back to the same XML.</summary>
public static class GrtLoadFile
{
    /// <summary>GRT's declaration, as it spells it (a space before "?>").</summary>
    internal const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>";

    /// <summary>Gordon's Reloading Tool's own extension, the default: a file saved with it opens in both programs.</summary>
    public const string Extension = ".grtload";

    /// <summary>A load is the same XML under either name; .gmpload is GMP's name for it (the content decides, not the name).</summary>
    public static readonly IReadOnlyList<string> Extensions = [Extension, ".gmpload"];

    /// <summary>Whether the file's name ends in a load's extension, in any case.</summary>
    public static bool IsLoadPath(string path) => Extensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    /// <summary>The extension a copy of the load keeps: its file's own when that is a load's, else .grtload.</summary>
    public static string ExtensionOf(string? path) => path != null && IsLoadPath(path) ? Path.GetExtension(path) : Extension;

    public static LoadDocument Open(string path)
    {
        var full = Path.GetFullPath(path);
        var xml = Load(full);
        var restored = GmpFields.TakeNote(xml);
        FillMissingPs(xml);
        var doc = new LoadDocument(xml, full);
        doc.MarkRestored(restored);
        return doc;
    }

    /// <summary>A load saved by an older GMP could have the bullet's initial pressure but no caliber/ps, the one the
    /// solver reads, so it ran at 0 bar. Such a file gets ps from gpressure; Gordon's Reloading Tool always
    /// writes ps, so its files are untouched. A ps the file has is kept as it is, 0 included: Gordon's Reloading Tool
    /// shows and runs the file's ps, whatever the bullet's gpressure says (its XmlImport sets gpressure from ps).</summary>
    internal static void FillMissingPs(XDocument xml)
    {
        var root = xml.Root?.Element("InnerBallistikInput");
        XElement? Section(string name) =>
            root?.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));
        static XElement? Input(XElement? section, string name) => section?.Elements("input")
            .FirstOrDefault(e => string.Equals((string?)e.Attribute("name"), name, StringComparison.OrdinalIgnoreCase));
        var caliber = Section("caliber");
        if (caliber == null || Input(caliber, "ps") != null) return;
        var value = (string?)Input(Section("projectile"), "gpressure")?.Attribute("value") ?? "";
        if (!(Engine.GrtLoad.Val(value) > 0)) return;
        caliber.Add(new XElement("input", new XAttribute("name", "ps"), new XAttribute("value", value),
            new XAttribute("unit", "bar"), new XAttribute("type", "decimal"), new XAttribute("descr", "")));
    }

    /// <summary>GRT writes no DTD, so one is refused (XmlException): no entity is expanded or fetched, which matters
    /// because a plugin's Load_File can name any file.</summary>
    static readonly XmlReaderSettings ReadSettings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    static XDocument Load(string path)
    {
        // bounded like every user file: a plugin's Load_File can name any file
        using var stream = new MemoryStream(BoundedFile.ReadAllBytes(path));
        using var reader = XmlReader.Create(stream, ReadSettings);
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

    /// <summary>Refresh: reads the document's file back into it, the last saved state. Unsaved changes and the undo
    /// history are gone. An unreadable file throws as Open does and leaves the document as it was.</summary>
    public static void Reload(LoadDocument doc)
    {
        var path = doc.Path ?? throw new InvalidOperationException("an untitled document has no file to reload");
        var xml = Load(path);
        var restored = GmpFields.TakeNote(xml);
        FillMissingPs(xml);
        doc.Revert(xml);
        doc.MarkRestored(restored);
    }

    /// <summary>Writes a temp file next to the target, then renames it over the target. The file also gets the
    /// "GMP fields" note (<see cref="GmpFields"/>); the document doesn't.
    /// If anything fails the target is untouched, the temp file is removed and the
    /// failure is thrown as an IOException (access denied included; the document stays Changed).</summary>
    public static void Save(LoadDocument doc, string path)
    {
        var full = Path.GetFullPath(path);
        try
        {
            var xml = doc.Snapshot();
            GmpFields.AddNote(xml);
            Write(xml, full);
        }
        catch (UnauthorizedAccessException e)
        {
            throw new IOException(e.Message, e);
        }
        doc.MarkSaved(full);
    }

    /// <summary><see cref="Save"/> with the file written on a pool thread (a load with pictures can be tens of
    /// MB). The content is copied first, on the caller's thread; an edit made while the file is written stays unsaved.
    /// Failures are thrown as in Save.</summary>
    public static async Task SaveAsync(LoadDocument doc, string path)
    {
        var full = Path.GetFullPath(path);
        var (xml, version, stamp) = doc.SnapshotForSave();
        try
        {
            GmpFields.AddNote(xml);
            await Task.Run(() => Write(xml, full));
        }
        catch (UnauthorizedAccessException e)
        {
            throw new IOException(e.Message, e);
        }
        doc.MarkSaved(full, version, stamp);
    }

    /// <summary>Writes the XML as a .grtload, as Save does, but leaves the document's path and Changed alone (the
    /// crash-recovery copy).</summary>
    public static void Write(XDocument xml, string path)
    {
        var utf8 = new UTF8Encoding(false);
        // GRT's layout, so the file reads the same in a text editor (GMP's was one long line): two-space
        // indents, CRLF, the root on the line after the declaration and GRT's version on it. A file GRT wrote keeps
        // its whitespace this way; only the whitespace between elements is redone, never a value's.
        var copy = new XDocument(xml);
        copy.Nodes().OfType<XText>().Remove();
        copy.Descendants().Where(e => e.HasElements).SelectMany(e => e.Nodes().OfType<XText>())
            .Where(t => string.IsNullOrWhiteSpace(t.Value)).Remove();
        if (copy.Root?.Name.LocalName == "GordonsReloadingTool")
            copy.Root.SetAttributeValue("version", LoadDocument.GrtVersion);
        LoadDescriptions.Fill(copy);   // an empty descr gets GMP's own text, for someone reading the file
        // XmlWriter would spell the encoding "utf-8"; GRT writes "UTF-8", so the declaration is ours.
        var settings = new XmlWriterSettings
        {
            Encoding = utf8, OmitXmlDeclaration = true, Indent = true, IndentChars = "  ", NewLineChars = "\r\n",
        };
        try
        {
            AtomicFile.Write(path, fs =>
            {
                fs.Write(utf8.GetBytes(Declaration + "\r\n"));
                using var w = XmlWriter.Create(fs, settings);
                copy.Save(w);
            });
        }
        catch (ArgumentException e)   // a character XML can't hold (a control character pasted into a text field)
        {
            throw new IOException($"The load has a character that cannot be saved: {e.Message}", e);
        }
    }
}
