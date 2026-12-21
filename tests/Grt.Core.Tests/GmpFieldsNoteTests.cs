// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT drops inputs it doesn't know when it saves a load, so GMP also writes its own fields into a
/// "GMP fields" note (GRT keeps notes) and puts them back when a file comes back without them.</summary>
public sealed class GmpFieldsNoteTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtcore-gmp-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    string PathOf(string name = "load.grtload") => Path.Combine(_tmp, name);

    static LoadDocument WithExtras()
    {
        var doc = LoadDocument.CreateNew();
        doc.SetNumber("projectile", "cbto", 52.3, "mm");
        doc.SetNumber("projectile", "bbto", 50.125, "mm");
        doc.Set("propellant", "primer", "CCI BR-4");
        doc.Set("propellant", "brass", "Lapua: once fired");
        doc.SetNumber("gun", "roundcount", 1200);
        doc.Set("gun", "tuner", "3.5");
        return doc;
    }

    static IEnumerable<XElement> Notes(XDocument x) =>
        x.Root!.Element("InnerBallistikInput")!.Element("appendix")?.Elements("note") ?? [];

    static XElement? GmpNote(XDocument x) =>
        Notes(x).SingleOrDefault(n => Uri.UnescapeDataString((string?)n.Attribute("title") ?? "") == GmpFields.NoteTitle);

    static string Text(XElement note) => Uri.UnescapeDataString((string?)note.Attribute("text") ?? "");

    /// <summary>What GRT does on save: every input it doesn't know is gone, notes stay.</summary>
    static void SaveAsGrt(string path)
    {
        var x = XDocument.Load(path, LoadOptions.PreserveWhitespace);
        foreach (var (section, name) in new[] { ("projectile", "cbto"), ("projectile", "bbto"), ("propellant", "primer"),
                     ("propellant", "brass"), ("gun", "roundcount"), ("gun", "tuner") })
            x.Root!.Element("InnerBallistikInput")!.Element(section)!.Elements("input")
                .Where(i => (string?)i.Attribute("name") == name).Remove();
        x.Save(path);
    }

    [Fact]
    public void Save_WritesGmpFieldsNote_ListingEachField()
    {
        var doc = WithExtras();
        GrtLoadFile.Save(doc, PathOf());
        var note = GmpNote(XDocument.Load(PathOf()));
        Assert.NotNull(note);
        var text = Text(note!);
        Assert.Contains("CBTO: 52.3 mm", text);
        Assert.Contains("BBTO: 50.125 mm", text);
        Assert.Contains("Primer: CCI BR-4", text);
        Assert.Contains("Brass: Lapua: once fired", text);
        Assert.Contains("Barrel round count: 1200", text);
        Assert.Contains("Tuner setting: 3.5", text);
        Assert.Equal("false", (string?)note!.Attribute("showinreport"));
    }

    /// <summary>A BBTO typed in inches (0.621 in) is stored as 15.773399999999999 mm; the note shows it
    /// as its box does, without the binary noise.</summary>
    [Fact]
    public void Save_NoteShowsComparatorLengthsWithoutBinaryNoise()
    {
        var doc = WithExtras();
        doc.Set("projectile", "bbto", (0.621 * 25.4).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        GrtLoadFile.Save(doc, PathOf());
        var text = Text(GmpNote(XDocument.Load(PathOf()))!);
        Assert.Contains("BBTO: 15.7734 mm", text);
        Assert.DoesNotContain("15.77339", text);
    }

    [Fact]
    public void Save_KeepsTheNoteOutOfTheOpenDocument()
    {
        var doc = WithExtras();
        GrtLoadFile.Save(doc, PathOf());
        Assert.Empty(LoadAppendix.Read(doc));
        Assert.False(doc.Changed);
    }

    [Fact]
    public void Save_WithoutGmpFields_WritesNoNote()
    {
        GrtLoadFile.Save(LoadDocument.CreateNew(), PathOf());
        Assert.Null(GmpNote(XDocument.Load(PathOf())));
    }

    [Fact]
    public void Save_Twice_KeepsOneNoteWithTheNewValue()
    {
        var doc = WithExtras();
        GrtLoadFile.Save(doc, PathOf());
        doc.SetNumber("projectile", "cbto", 52.4, "mm");
        GrtLoadFile.Save(doc, PathOf());
        var note = GmpNote(XDocument.Load(PathOf()));
        Assert.Contains("CBTO: 52.4 mm", Text(note!));
    }

    [Fact]
    public void Save_AfterFieldsCleared_DropsTheNote()
    {
        var doc = LoadDocument.CreateNew();
        doc.Set("propellant", "primer", "CCI 450");
        GrtLoadFile.Save(doc, PathOf());
        var back = GrtLoadFile.Open(PathOf());
        back.Set("propellant", "primer", "");
        GrtLoadFile.Save(back, PathOf());
        Assert.Null(GmpNote(XDocument.Load(PathOf())));
    }

    [Fact]
    public void Save_PutsTheNoteAfterTheLoadsOwnTabs()
    {
        var doc = WithExtras();
        doc.AddAppendixTab(new XElement("note", new XAttribute("title", "Mine"), new XAttribute("text", "x")));
        GrtLoadFile.Save(doc, PathOf());
        var notes = Notes(XDocument.Load(PathOf())).ToList();
        Assert.Equal(2, notes.Count);
        Assert.Equal("1", (string?)notes[0].Attribute("index"));
        Assert.Equal("2", (string?)notes[1].Attribute("index"));
        Assert.Equal(GmpFields.NoteTitle, Uri.UnescapeDataString((string?)notes[1].Attribute("title") ?? ""));
    }

    [Fact]
    public void Open_FileSavedByGmp_HidesTheNote_AndRestoresNothing()
    {
        GrtLoadFile.Save(WithExtras(), PathOf());
        var doc = GrtLoadFile.Open(PathOf());
        Assert.Empty(LoadAppendix.Read(doc));
        Assert.Empty(doc.TakeRestoredFields());
        Assert.False(doc.Changed);
        Assert.Equal(52.3, doc.GetNumber("projectile", "cbto"));
    }

    [Fact]
    public void Open_FileSavedByGmp_SavesBackTheSameXml()
    {
        GrtLoadFile.Save(WithExtras(), PathOf());
        var before = XDocument.Load(PathOf(), LoadOptions.PreserveWhitespace);
        GrtLoadFile.Save(GrtLoadFile.Open(PathOf()), PathOf("again.grtload"));
        Assert.True(XNode.DeepEquals(before, XDocument.Load(PathOf("again.grtload"), LoadOptions.PreserveWhitespace)));
    }

    [Fact]
    public void Open_AfterGrtDroppedTheFields_PutsThemBackFromTheNote()
    {
        GrtLoadFile.Save(WithExtras(), PathOf());
        SaveAsGrt(PathOf());
        var doc = GrtLoadFile.Open(PathOf());
        Assert.Equal(52.3, doc.GetNumber("projectile", "cbto"));
        Assert.Equal("mm", doc.UnitOf("projectile", "cbto"));
        Assert.Equal(50.125, doc.GetNumber("projectile", "bbto"));
        Assert.Equal("CCI BR-4", doc.Get("propellant", "primer"));
        Assert.Equal("Lapua: once fired", doc.Get("propellant", "brass"));
        Assert.Equal(1200, doc.GetNumber("gun", "roundcount"));
        Assert.Equal("3.5", doc.Get("gun", "tuner"));
        Assert.Empty(LoadAppendix.Read(doc));
        Assert.True(doc.Changed);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void Open_AfterGrtDroppedTheFields_NamesWhatCameBack_Once()
    {
        GrtLoadFile.Save(WithExtras(), PathOf());
        SaveAsGrt(PathOf());
        var doc = GrtLoadFile.Open(PathOf());
        Assert.Equal(["CBTO", "BBTO", "Primer", "Brass", "Barrel round count", "Tuner setting"], doc.TakeRestoredFields());
        Assert.Empty(doc.TakeRestoredFields());
    }

    [Fact]
    public void Open_KeepsAFieldTheFileStillHas_OverTheNote()
    {
        GrtLoadFile.Save(WithExtras(), PathOf());
        var x = XDocument.Load(PathOf(), LoadOptions.PreserveWhitespace);
        x.Root!.Element("InnerBallistikInput")!.Element("propellant")!.Elements("input")
            .Single(i => (string?)i.Attribute("name") == "primer").SetAttributeValue("value", "Federal%20210M");
        x.Save(PathOf());
        var doc = GrtLoadFile.Open(PathOf());
        Assert.Equal("Federal 210M", doc.Get("propellant", "primer"));
        Assert.Empty(doc.TakeRestoredFields());
    }

    [Fact]
    public void Open_IgnoresNoteLinesItDoesNotKnow()
    {
        GrtLoadFile.Save(WithExtras(), PathOf());
        SaveAsGrt(PathOf());
        var x = XDocument.Load(PathOf(), LoadOptions.PreserveWhitespace);
        var note = GmpNote(x)!;
        var header = Text(note).Split("\r\n")[0];
        note.SetAttributeValue("text", Uri.EscapeDataString(header + "\r\n\r\nCBTO: lots\r\nwhatever\r\nPrimer: CCI 400"));
        x.Save(PathOf());
        var doc = GrtLoadFile.Open(PathOf());
        Assert.Null(doc.Get("projectile", "cbto"));
        Assert.Equal("CCI 400", doc.Get("propellant", "primer"));
        Assert.Equal(["Primer"], doc.TakeRestoredFields());
    }

    /// <summary>A note the user happens to call "GMP fields" is theirs: only the generated one (its first line says
    /// so) is replaced on save and taken out on open.</summary>
    [Fact]
    public void Save_And_Open_LeaveTheUsersOwnGmpFieldsNoteAlone()
    {
        var doc = WithExtras();
        doc.AddAppendixTab(new XElement("note", new XAttribute("title", Uri.EscapeDataString(GmpFields.NoteTitle)),
            new XAttribute("text", Uri.EscapeDataString("my own notes"))));
        GrtLoadFile.Save(doc, PathOf());
        var notes = Notes(XDocument.Load(PathOf())).ToList();
        Assert.Equal(2, notes.Count);
        Assert.Equal("my own notes", Text(notes[0]));
        Assert.Contains("CBTO: 52.3 mm", Text(notes[1]));

        GrtLoadFile.Save(GrtLoadFile.Open(PathOf()), PathOf());   // and again: still one of each
        notes = Notes(XDocument.Load(PathOf())).ToList();
        Assert.Equal(2, notes.Count);
        Assert.Equal("my own notes", Text(notes[0]));

        SaveAsGrt(PathOf());
        var back = GrtLoadFile.Open(PathOf());
        Assert.Equal("CCI BR-4", back.Get("propellant", "primer"));
        Assert.Single(LoadAppendix.Read(back));
        Assert.Equal("my own notes", Uri.UnescapeDataString((string?)LoadAppendix.Element(back, 0)!.Attribute("text") ?? ""));
    }

    /// <summary>Review (03b B): the header now names Gordon's Reloading Tool; a note older GMP versions
    /// wrote (header "… GRT doesn't keep these …") is still the generated one, so a save replaces it.</summary>
    [Fact]
    public void Save_ReplacesTheNoteAnOlderGmpWrote()
    {
        var doc = WithExtras();
        doc.AddAppendixTab(new XElement("note", new XAttribute("title", Uri.EscapeDataString(GmpFields.NoteTitle)),
            new XAttribute("text", Uri.EscapeDataString("GRTMultiPlatform fields. GRT doesn't keep these when it saves a"
                + " load; GMP puts them back from this note.\r\n\r\nCBTO: 1 mm"))));
        GrtLoadFile.Save(doc, PathOf());
        var text = Text(Assert.Single(Notes(XDocument.Load(PathOf()))));
        Assert.StartsWith("GRTMultiPlatform fields. Gordon's Reloading Tool doesn't keep these", text);
        Assert.Contains("CBTO: 52.3 mm", text);
    }

    [Fact]
    public void Reload_AfterGrtDroppedTheFields_PutsThemBack()
    {
        var doc = WithExtras();
        GrtLoadFile.Save(doc, PathOf());
        SaveAsGrt(PathOf());
        GrtLoadFile.Reload(doc);
        Assert.Equal("CCI BR-4", doc.Get("propellant", "primer"));
        Assert.Empty(LoadAppendix.Read(doc));
        Assert.True(doc.Changed);
        Assert.NotEmpty(doc.TakeRestoredFields());
    }
}
