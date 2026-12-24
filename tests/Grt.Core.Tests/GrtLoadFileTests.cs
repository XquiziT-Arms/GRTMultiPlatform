// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

public sealed class GrtLoadFileTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtcore-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    [SampleTheory]
    [MemberData(nameof(Repo.SampleLoadData), MemberType = typeof(Repo))]
    public void RoundTrip_KeepsXmlAndEngineInputs(string file)
    {
        var src = Path.Combine(Repo.LoadsDir, file);
        var dst = Path.Combine(_tmp, file);
        GrtLoadFile.Save(GrtLoadFile.Open(src), dst);
        var back = GrtLoadFile.Open(dst);
        // the root: the prolog is GRT's declaration line (Save_WritesUtf8WithoutBom_AndGrtDeclaration). The XML is the
        // same but for GRT's version on the root; the whitespace is GRT's layout (Save_NewLoad_InGrtsLayout), which
        // also evens out GRT's own uneven indent of <laddersteps>, and lays out a file an earlier GMP wrote on one line.
        var want = XDocument.Load(src).Root!;
        want.SetAttributeValue("version", LoadDocument.GrtVersion);
        LoadDescriptions.Fill(want.Document!);   // and the few inputs GRT left without a description get GMP's
        Assert.True(XNode.DeepEquals(want, XDocument.Load(dst).Root), "XML differs after save");
        var (w0, p0) = GrtLoad.Read(src);
        var (w1, p1) = back.ToEngineInputs();
        Assert.Empty(Repo.FieldDiffs(w0, w1).Concat(Repo.FieldDiffs(p0, p1)));
    }

    [Theory]
    [InlineData("/l/a.grtload", true, ".grtload")]
    [InlineData("/l/a.GMPLOAD", true, ".GMPLOAD")]
    [InlineData("/l/a.gmpload", true, ".gmpload")]
    [InlineData("/l/a.xml", false, ".grtload")]
    [InlineData("/l/grtload", false, ".grtload")]
    public void LoadNames_GrtloadOrGmpload(string path, bool isLoad, string copyExtension)
    {
        Assert.Equal(isLoad, GrtLoadFile.IsLoadPath(path));
        Assert.Equal(copyExtension, GrtLoadFile.ExtensionOf(path));
        Assert.Equal(".grtload", GrtLoadFile.ExtensionOf(null));
    }

    /// <summary>A .gmpload is the same file: it opens and saves back as itself.</summary>
    [SampleFact]
    public void Gmpload_OpensAndSaves_LikeAGrtload()
    {
        var path = Path.Combine(_tmp, "308 Win.gmpload");
        File.Copy(Repo.Load("006"), path);
        var doc = GrtLoadFile.Open(path);
        Assert.Equal(GrtLoad.Read(Repo.Load("006")).P.mc, doc.ToEngineInputs().P.mc);
        GrtLoadFile.Save(doc, path);
        Assert.Equal(path, doc.Path);
        Assert.Equal(Path.Combine(_tmp, "308 Win (1).gmpload"), doc.CreateCopy(withAppendix: false).CopyPath);
    }

    string Copy(string prefix)
    {
        var dst = Path.Combine(_tmp, "load.grtload");
        File.Copy(Repo.Load(prefix), dst);
        return dst;
    }

    /// <summary>Refresh: the last saved state comes back, with nothing left to undo.</summary>
    [SampleFact]
    public void Reload_BringsBackTheSavedFile_NotChangedNothingToUndo()
    {
        var doc = GrtLoadFile.Open(Copy("006 "));
        var saved = doc.GetNumber("propellant", "mc");
        doc.SetNumber("propellant", "mc", saved + 1);
        var raised = 0;
        doc.ValueChanged += (_, _, _) => raised++;
        GrtLoadFile.Reload(doc);
        Assert.Equal(saved, doc.GetNumber("propellant", "mc"));
        Assert.False(doc.Changed);
        Assert.False(doc.CanUndo);
        Assert.Equal(1, raised);
    }

    [SampleFact]
    public void Reload_PicksUpTheFileAsItIsOnDisk_AndSavesItBackUnchanged()
    {
        var path = Copy("006 ");
        var doc = GrtLoadFile.Open(path);
        var other = GrtLoadFile.Open(path);
        other.SetNumber("propellant", "mc", 3.5);
        GrtLoadFile.Save(other, path);
        GrtLoadFile.Reload(doc);
        Assert.Equal(3.5, doc.GetNumber("propellant", "mc"));
        var again = Path.Combine(_tmp, "again.grtload");
        GrtLoadFile.Save(doc, again);
        Assert.Equal(File.ReadAllBytes(path), File.ReadAllBytes(again));
    }

    /// <summary>Appendix names are stored raw (not URL-escaped): a pasted control character must fail as an IOException.</summary>
    [SampleFact]
    public void Write_TextWithAControlCharacter_ThrowsIOException_AndLeavesTheFile()
    {
        var path = Copy("006 ");
        var before = File.ReadAllBytes(path);
        var xml = XDocument.Load(path);
        xml.Root!.Add(new XElement("measurement", new XAttribute("title", "bad\u0001name")));
        Assert.Throws<IOException>(() => GrtLoadFile.Write(xml, path));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(_tmp));
    }

    [SampleFact]
    public void Reload_MissingFile_ThrowsAndKeepsTheEdits()
    {
        var path = Copy("006 ");
        var doc = GrtLoadFile.Open(path);
        doc.SetNumber("propellant", "mc", 3.5);
        File.Delete(path);
        Assert.ThrowsAny<IOException>(() => GrtLoadFile.Reload(doc));
        Assert.Equal(3.5, doc.GetNumber("propellant", "mc"));
        Assert.True(doc.Changed);
        Assert.True(doc.CanUndo);
    }

    [SampleFact]
    public void Edit_ChangesOnlyThatInput()
    {
        var src = Repo.Load("006 ");
        var doc = GrtLoadFile.Open(src);
        doc.SetNumber("propellant", "mc", 3.5);
        Assert.True(doc.Changed);
        var dst = Path.Combine(_tmp, "edit.grtload");
        GrtLoadFile.Save(doc, dst);
        Assert.False(doc.Changed);
        Assert.Equal(dst, doc.Path);

        var back = GrtLoadFile.Open(dst);
        Assert.Equal(3.5, back.GetNumber("propellant", "mc"));
        static XDocument WithoutMc(XDocument x)
        {
            var c = new XDocument(x);
            c.Descendants("input").Single(i => (string?)i.Attribute("name") == "mc").Remove();
            return c;
        }
        Assert.True(XNode.DeepEquals(WithoutMc(XDocument.Load(src, LoadOptions.PreserveWhitespace)), WithoutMc(back.Xml)));
    }

    [SampleFact]
    public void SpecialCharacters_SurviveSaveAndReopen()
    {
        const string odd = "<\"&'> ä ß 100% #2 (x), y";
        var doc = GrtLoadFile.Open(Repo.Load("006 "));
        doc.Set("projectile", "pname", odd);
        var dst = Path.Combine(_tmp, "odd.grtload");
        GrtLoadFile.Save(doc, dst);
        Assert.Equal(odd, GrtLoadFile.Open(dst).Get("projectile", "pname"));
    }

    /// <summary>GRT's first line: its spelling of the declaration (a space before "?>") with the root on the next
    /// line. GRT ends lines with CRLF, GMP with LF, so that is folded.</summary>
    [SampleFact]
    public void Save_WritesUtf8WithoutBom_AndGrtDeclaration()
    {
        var dst = Path.Combine(_tmp, "nobom.grtload");
        var src = Repo.Load("006 ");
        GrtLoadFile.Save(GrtLoadFile.Open(src), dst);
        var bytes = File.ReadAllBytes(dst);
        Assert.Equal((byte)'<', bytes[0]);
        var firstLine = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>\n<GordonsReloadingTool";
        static string Lf(string path) => File.ReadAllText(path).Replace("\r\n", "\n");
        Assert.StartsWith(firstLine, Lf(dst));
        Assert.StartsWith(firstLine, Lf(src));   // what GRT itself wrote
        GrtLoadFile.Save(LoadDocument.CreateEmpty(), dst);      // a new load: the line break is ours
        Assert.StartsWith(firstLine, Lf(dst));
    }

    /// <summary>A load GMP made was one long line with an old version on it. It saves as GRT 2021.2030 does:
    /// two-space indents, CRLF, the root on its own line and GRT's version on it.</summary>
    [Fact]
    public void Save_NewLoad_InGrtsLayout()
    {
        var dst = Path.Combine(_tmp, "new.grtload");
        var doc = LoadDocument.CreateNew();
        doc.Set("caliber", "CaliberName", "x");
        GrtLoadFile.Save(doc, dst);
        var lines = File.ReadAllText(dst).Split("\r\n");
        Assert.Equal("<GordonsReloadingTool version=\"2021.2030-NIGHTLY\">", lines[1]);
        Assert.Equal("  <InnerBallistikInput>", lines[2]);
        Assert.Contains("    <caliber>", lines);
        Assert.Contains(lines, l => l.StartsWith("      <input name=\"CaliberName\" value=\"x\""));
        Assert.Equal("</GordonsReloadingTool>", lines[^1]);
        Assert.DoesNotContain('\n', string.Join("", lines));
    }

    /// <summary>A load built in GMP saves with GMP's own description on each input (descr="" everywhere);
    /// a description the file already has, such as one Gordon's Reloading Tool wrote, stays.</summary>
    [Fact]
    public void Save_FillsEmptyDescriptions_KeepsTheFilesOwn()
    {
        var dst = Path.Combine(_tmp, "descr.grtload");
        File.WriteAllText(dst, "<GordonsReloadingTool version=\"1\"><InnerBallistikInput><caliber>" +
            "<input name=\"casevol\" value=\"4\" unit=\"cm3\" type=\"decimal\" descr=\"its own\" /></caliber>" +
            "<projectile><input name=\"mode\" value=\"userfile\" unit=\"\" type=\"string\" descr=\"\" /></projectile>" +
            "</InnerBallistikInput></GordonsReloadingTool>");
        var doc = GrtLoadFile.Open(dst);
        doc.Set("caliber", "oal", "70", "mm", "decimal");
        doc.Set("propellant", "mname", "Vihtavuori");
        doc.Set("projectile", "mname", "Berger");
        doc.Set("gun", "zzz", "1");
        GrtLoadFile.Save(doc, dst);
        var root = XDocument.Load(dst).Root!.Element("InnerBallistikInput")!;
        string Descr(string s, string n) =>
            (string)root.Element(s)!.Elements("input").Single(e => (string?)e.Attribute("name") == n).Attribute("descr")!;
        Assert.Equal("its own", Descr("caliber", "casevol"));
        Assert.Equal("cartridge overall length, case base to bullet tip", Descr("caliber", "oal"));
        Assert.Equal("powder manufacturer", Descr("propellant", "mname"));
        Assert.Equal("bullet manufacturer", Descr("projectile", "mname"));
        Assert.Equal("", Descr("projectile", "mode"));   // Gordon's Reloading Tool leaves it empty too
        Assert.Equal("", Descr("gun", "zzz"));
        Assert.Equal("", (string?)doc.Snapshot().Root!.Descendants("input").First(e => (string?)e.Attribute("name") == "oal").Attribute("descr"));   // the file only
    }

    /// <summary>Every input a new GMP load can have gets a description, so none saves as descr="".</summary>
    [Fact]
    public void Descriptions_CoverEveryFieldGmpWrites()
    {
        var names = new (string, string)[]
        {
            ("caliber", "CaliberName"), ("caliber", "oal"), ("caliber", "caselen"), ("caliber", "casevol"), ("caliber", "Dz"),
            ("caliber", "Aeff"), ("caliber", "pMaxZul"), ("caliber", "sebert"), ("caliber", "ps"), ("caliber", "shotshell"),
            ("gun", "GunName"), ("gun", "xe"), ("gun", "twistlen"), ("gun", "mgun"), ("gun", "gjump"), ("gun", "roundcount"), ("gun", "tuner"),
            ("projectile", "ProjectileName"), ("projectile", "mname"), ("projectile", "pname"), ("projectile", "lotid"),
            ("projectile", "Dbul"), ("projectile", "mp"), ("projectile", "gdepth"), ("projectile", "glen"), ("projectile", "gpressure"),
            ("projectile", "gtailh"), ("projectile", "gTailDiaA"), ("projectile", "gTailDiaB"), ("projectile", "gTailType"),
            ("projectile", "g1bc"), ("projectile", "g7bc"), ("projectile", "gUBCS"), ("projectile", "gfriction"),
            ("projectile", "cbto"), ("projectile", "bbto"),
            ("propellant", "mname"), ("propellant", "pname"), ("propellant", "lotid"), ("propellant", "Ba"), ("propellant", "Qex"),
            ("propellant", "k"), ("propellant", "a0"), ("propellant", "a1"), ("propellant", "z1"), ("propellant", "z2"),
            ("propellant", "pn"), ("propellant", "eta"), ("propellant", "pc"), ("propellant", "pcd"), ("propellant", "pt"),
            ("propellant", "tcc"), ("propellant", "tch"), ("propellant", "mc"), ("propellant", "laddercnt"),
            ("propellant", "laddermc"), ("propellant", "primer"), ("propellant", "brass"), ("config", "CurveFocusIdx"),
        };
        Assert.DoesNotContain(names, n => string.IsNullOrEmpty(LoadDescriptions.Of(n.Item1, n.Item2)));
        Assert.Equal("oal as the user typed it in (GMP only)", LoadDescriptions.Of("caliber", "oal" + Measured.EnteredSuffix));
        Assert.Equal("casevol as the user verified it (GMP only)", LoadDescriptions.Of("caliber", "casevol" + Measured.Suffix));
    }

    /// <summary>A text value's own whitespace is a value, not layout: it saves as it was.</summary>
    [Fact]
    public void Save_KeepsWhitespaceInsideAValue()
    {
        var dst = Path.Combine(_tmp, "ws.grtload");
        File.WriteAllText(dst, "<GordonsReloadingTool version=\"1\"><InnerBallistikInput><title>  </title>" +
            "</InnerBallistikInput></GordonsReloadingTool>");
        GrtLoadFile.Save(GrtLoadFile.Open(dst), dst);
        Assert.Contains("    <title>  </title>\r\n", File.ReadAllText(dst));
    }

    static string Xml(string caliber) =>
        "<GordonsReloadingTool><InnerBallistikInput><caliber>" + caliber + "</caliber><projectile>" +
        "<input name=\"gpressure\" value=\"250\" unit=\"bar\" type=\"decimal\" descr=\"\" />" +
        "</projectile></InnerBallistikInput></GordonsReloadingTool>";

    /// <summary>A load GMP saved with the bullet's initial pressure but no ps ran at 0 bar.</summary>
    [Fact]
    public void Open_NoPs_TakesTheBulletsInitialPressure()
    {
        var path = Path.Combine(_tmp, "nops.grtload");
        File.WriteAllText(path, Xml(""));
        var doc = GrtLoadFile.Open(path);
        Assert.Equal(250, doc.GetNumber("caliber", "ps"));
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void Open_WithPs_KeepsIt()
    {
        var path = Path.Combine(_tmp, "ps.grtload");
        File.WriteAllText(path, Xml("<input name=\"ps\" value=\"300\" unit=\"bar\" type=\"decimal\" descr=\"\" />"));
        Assert.Equal(300, GrtLoadFile.Open(path).GetNumber("caliber", "ps"));
    }

    /// <summary>Gordon's Reloading Tool shows and runs a file's ps, 0 included, whatever the bullet's gpressure says
    /// (its XmlImport sets gpressure from ps): GMP opens such a file unchanged, so both tools give the same result.</summary>
    [Theory]
    [InlineData("0", 0)]
    [InlineData("-5", -5)]
    [InlineData("", 0)]
    public void Open_PsZero_KeepsItLikeGordons(string ps, double want)
    {
        var path = Path.Combine(_tmp, "ps0.grtload");
        File.WriteAllText(path, Xml($"<input name=\"ps\" value=\"{ps}\" unit=\"bar\" type=\"decimal\" descr=\"initial gas pressure\" />"));
        var doc = GrtLoadFile.Open(path);
        Assert.Equal(want, doc.GetNumber("caliber", "ps"));
        Assert.Equal(250, doc.GetNumber("projectile", "gpressure"));   // the file's, kept for a round trip
        Assert.False(doc.CanUndo);
        Assert.False(doc.Changed);
    }

    [Fact]
    public void Reload_PsZero_KeepsIt()
    {
        var path = Path.Combine(_tmp, "ps0reload.grtload");
        File.WriteAllText(path, Xml("<input name=\"ps\" value=\"250\" unit=\"bar\" type=\"decimal\" descr=\"\" />"));
        var doc = GrtLoadFile.Open(path);
        File.WriteAllText(path, Xml("<input name=\"ps\" value=\"0\" unit=\"bar\" type=\"decimal\" descr=\"\" />"));
        GrtLoadFile.Reload(doc);
        Assert.Equal(0, doc.GetNumber("caliber", "ps"));
    }

    /// <summary>A .grtload is read through BoundedFile like every other user file: a huge one is refused, not parsed
    /// until memory runs out.</summary>
    [Fact]
    public void Open_OversizedFile_IsRefused()
    {
        var path = Path.Combine(_tmp, "huge.grtload");
        using (var fs = File.Create(path)) fs.SetLength(BoundedFile.MaxBytes + 1);   // sparse: no real bytes
        Assert.Throws<FileTooLargeException>(() => GrtLoadFile.Open(path));
    }

    [SampleFact]
    public void Save_Failure_LeavesTargetAndNoTempFile()
    {
        var doc = GrtLoadFile.Open(Repo.Load("006 "));
        doc.SetNumber("propellant", "mc", 3.5);
        var target = Path.Combine(_tmp, "blocked.grtload");
        Directory.CreateDirectory(target);                 // a directory where the file should go
        File.WriteAllText(Path.Combine(target, "keep.txt"), "x");

        Assert.ThrowsAny<IOException>(() => GrtLoadFile.Save(doc, target));

        Assert.True(File.Exists(Path.Combine(target, "keep.txt")));
        Assert.Equal(new[] { target }, Directory.GetFileSystemEntries(_tmp));
        Assert.True(doc.Changed);
    }

    [SampleFact]
    public void Save_AccessDenied_IsIOException()
    {
        if (OperatingSystem.IsWindows()) return;           // Windows: covered by Save_Failure_LeavesTargetAndNoTempFile
        var doc = GrtLoadFile.Open(Repo.Load("006 "));
        var dir = Directory.CreateDirectory(Path.Combine(_tmp, "ro")).FullName;
        File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.ThrowsAny<IOException>(() => GrtLoadFile.Save(doc, Path.Combine(dir, "x.grtload")));
            Assert.Empty(Directory.GetFileSystemEntries(dir));
        }
        finally { File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
    }

    [Fact]
    public void Open_NonGrtXml_Throws()
    {
        var bad = Path.Combine(_tmp, "bad.grtload");
        File.WriteAllText(bad, "<foo/>");
        Assert.Throws<FormatException>(() => GrtLoadFile.Open(bad));
    }

    /// <summary>SaveAsync writes the bytes Save writes and marks the document saved.</summary>
    [SampleFact]
    public async Task SaveAsync_WritesWhatSaveWrites()
    {
        var b = Path.Combine(_tmp, "b.grtload");
        var doc = GrtLoadFile.Open(Repo.Load("006"));
        doc.Set("gun", "tuner", "3.5");
        await GrtLoadFile.SaveAsync(doc, b);
        Assert.False(doc.Changed);
        Assert.Equal(b, doc.Path);
        Assert.Equal("3.5", GrtLoadFile.Open(b).Get("gun", "tuner"));
        var c = Path.Combine(_tmp, "c.grtload");
        GrtLoadFile.Save(doc, c);
        Assert.Equal(File.ReadAllBytes(c), File.ReadAllBytes(b));
    }

    /// <summary>An edit made while a save is being written stays unsaved; undoing it reads as saved.</summary>
    [SampleFact]
    public void MarkSaved_AfterAnEditDuringTheWrite_KeepsItUnsaved()
    {
        var path = Path.Combine(_tmp, "load.grtload");
        var doc = GrtLoadFile.Open(Repo.Load("006"));
        doc.Set("gun", "tuner", "3.5");
        var (_, version, stamp) = doc.SnapshotForSave();
        doc.Set("gun", "tuner", "3.6");
        doc.MarkSaved(path, version, stamp);
        Assert.True(doc.Changed);
        Assert.Equal(path, doc.Path);
        doc.Undo();
        Assert.False(doc.Changed);

        var (_, v2, s2) = doc.SnapshotForSave();
        doc.MarkSaved(path, v2, s2);
        Assert.False(doc.Changed);
    }
}
