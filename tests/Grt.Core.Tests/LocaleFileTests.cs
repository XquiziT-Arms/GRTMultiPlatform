// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Translate Application..: one language as GRT's .locale XML.</summary>
public sealed class LocaleFileTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtlocale-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    static readonly Dictionary<string, string> En = new()
    {
        ["App.kTextCaliber"] = "Caliber",
        ["App.kCaptionTest"] = "&Test",
        ["MainEditWin.kTitle"] = "Load",
        ["AssistAeffWin.ibg.kTitle"] = "x",   // split at the first ".": name "ibg.kTitle" isn't a k name
        ["App.noK"] = "skip",
        ["NoDot"] = "skip",
        [""] = "header",
    };

    const string Sample = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes" ?>
        <GordonsReloadingTool>
         <localization isocode="de">
         <config name="lastEditGroup" value="MainEditWin" />
         <config name="lastEditName" value="kTitle" />
         <constant name="App.kCaptionTest" value="&amp;Test &lt;a&gt; &quot;b&quot;&#10;line 2&#9;tab" edited="true" />
         <constant name="App.kTextCaliber" value="Kaliber" edited="false" />
         </localization>
        </GordonsReloadingTool>
        """;

    static LocaleFile Parse(string xml) => LocaleFile.Parse(xml);

    [Fact]
    public void FromTexts_KeepsGroupKNames_SortedOrdinal()
    {
        var f = LocaleFile.FromTexts("en", En);
        Assert.Equal(["App", "MainEditWin"], f.Groups.Select(g => g.Name));
        Assert.Equal(["kCaptionTest", "kTextCaliber"], f.Groups[0].Entries.Select(e => e.Name));
        Assert.Equal("App.kCaptionTest", f.Groups[0].Entries[0].Id);
        Assert.Equal(3, f.Count);
        Assert.Null(f.Path);
        Assert.False(f.HasChanges);
    }

    [Fact]
    public void FromTexts_NormalisesLineEndings_NothingEdited()
    {
        var f = LocaleFile.FromTexts("de", new Dictionary<string, string> { ["App.kTextNote"] = "a\r\nb\rc" });
        Assert.Equal("de", f.Code);
        Assert.Equal("a\nb\nc", f.Find("App.kTextNote")!.Value);
        Assert.False(f.Find("App.kTextNote")!.Edited || f.Find("App.kTextNote")!.Changed);
    }

    /// <summary>A language with Edited texts, as a translator's .locale has them.</summary>
    static LocaleFile Edited(string code, params (string Id, string Text)[] texts) =>
        Parse(Xml(code, texts.Select(t => $"""<constant name="{t.Id}" value="{t.Text}" edited="true" />""").ToArray()));

    [Fact]
    public void Remove_LeavesOutTheIds_AndEmptyGroups()
    {
        var f = LocaleFile.FromTexts("en", En);
        f.Remove(id => id.StartsWith("App.", StringComparison.Ordinal));
        Assert.Equal(["MainEditWin"], f.Groups.Select(g => g.Name));
        Assert.Null(f.Find("App.kTextCaliber"));
        Assert.Equal(1, f.Count);
    }

    [Fact]
    public void Parse_ReadsIsoCodeConfigAndConstants_Unescaped()
    {
        var f = Parse(Sample);
        Assert.Equal("de", f.Code);
        Assert.Equal("MainEditWin", f.LastEditGroup);
        Assert.Equal("kTitle", f.LastEditName);
        var t = f.Find("App", "kCaptionTest")!;
        Assert.Equal("&Test <a> \"b\"\nline 2\ttab", t.Value);
        Assert.True(t.Edited);
        Assert.False(t.Changed);
        Assert.False(f.Find("App.kTextCaliber")!.Edited);
        Assert.False(f.HasChanges);
    }

    /// <summary>GRT saves every value with EncodeURLComponent (a tester's 2030.en.locale).</summary>
    [Fact]
    public void Parse_GrtsUrlEncoding_IsDecoded()
    {
        var f = Parse(Xml("en", """<constant name="App.kX" value="%5B1%5D%5BImportant%20Note%3A%7C%26No%5D%0D%0Dline%202%20%C3%A4%E2%82%AC" edited="true" />"""));
        Assert.Equal("[1][Important Note:|&No]\n\nline 2 ä€", f.Find("App.kX")!.Value);
    }

    [Theory]
    [InlineData("100% sure", "100% sure")]
    [InlineData("%ZZ %4", "%ZZ %4")]
    [InlineData("half %C3 a char", "half %C3 a char")]
    [InlineData("optimal%2520barrel", "optimal%20barrel")]
    public void Parse_APercentThatIsntAnEscape_IsKept(string value, string expected) =>
        Assert.Equal(expected, Parse(Xml("de", $"""<constant name="App.kX" value="{value}" edited="true" />""")).Find("App.kX")!.Value);

    [Fact]
    public void ToXml_WritesAPercentAs25() =>
        Assert.Contains("""value="optimal%2520barrel" """, Write("optimal%20barrel"));

    static string Write(string value)
    {
        var f = LocaleFile.FromTexts("de", new Dictionary<string, string>());
        f.Set("App", "kX", value);
        return f.ToXml();
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("1", true)]
    [InlineData("false", false)]
    [InlineData("0", false)]
    [InlineData("", false)]
    public void Parse_EditedLiteral(string literal, bool edited) =>
        Assert.Equal(edited, Parse(Xml("de", $"""<constant name="App.kX" value="x" edited="{literal}" />""")).Find("App.kX")!.Edited);

    [Fact]
    public void Parse_EmptyIsoCode_IsUnknown_AndSkipsNonKNames()
    {
        var f = Parse(Xml("  ", """<constant name="App.noK" value="x" edited="true" />""", """<constant name="App.kY" value="y" edited="true" />"""));
        Assert.Equal("unknown", f.Code);
        Assert.Equal(1, f.Count);
    }

    static string Xml(string code, params string[] constants) =>
        $"<GordonsReloadingTool><localization isocode=\"{code}\">{string.Concat(constants)}</localization></GordonsReloadingTool>";

    [Theory]
    [InlineData("<GordonsReloadingTool><localization")]                  // not XML
    [InlineData("<GordonsReloadingTool></GordonsReloadingTool>")]         // no <localization>
    [InlineData("<Other><localization isocode=\"de\" /></Other>")]         // wrong root
    public void Parse_BadFile_IsInvalidData_WithAMessage(string xml)
    {
        var e = Assert.Throws<InvalidDataException>(() => Parse(xml));
        Assert.False(string.IsNullOrWhiteSpace(e.Message));
    }

    [Fact]
    public void Parse_NoLocalization_SaysWhichNode() =>
        Assert.Contains("<localization>", Assert.Throws<InvalidDataException>(() => Parse("<GordonsReloadingTool />")).Message);

    [Fact]
    public void ToXml_IsGrtsFormat()
    {
        var f = LocaleFile.CreateFrom("de", LocaleFile.FromTexts("en", En));
        f.Set("App", "kCaptionTest", "&Test <a> \"b\"\r\nline 2\ttab");
        f.LastEditGroup = "MainEditWin";
        f.LastEditName = "kTitle";
        Assert.Equal(string.Join("\n",
            """<?xml version="1.0" encoding="UTF-8" standalone="yes" ?>""",
            "<GordonsReloadingTool>",
            """ <localization isocode="de">""",
            """ <config name="lastEditGroup" value="MainEditWin" />""",
            """ <config name="lastEditName" value="kTitle" />""",
            """ <constant name="App.kCaptionTest" value="&amp;Test &lt;a&gt; &quot;b&quot;&#10;line 2&#9;tab" edited="true" />""",
            """ <constant name="App.kTextCaliber" value="Caliber" edited="false" />""",
            """ <constant name="MainEditWin.kTitle" value="Load" edited="false" />""",
            " </localization>",
            "</GordonsReloadingTool>"), f.ToXml());
    }

    [Theory]
    [InlineData("  lead", "  lead")]
    [InlineData("trail  ", "trail  ")]
    [InlineData("it's", "it's")]
    [InlineData("a\tb", "a\tb")]
    [InlineData("& < > \"", "& < > \"")]
    [InlineData("line 1\r\nline 2\rline 3", "line 1\nline 2\nline 3")]
    [InlineData("x\u000By\u001Bz\u0001", "xyz")]   // XML 1.0 can't hold them: dropped
    [InlineData("pair \uD83D\uDE00", "pair \uD83D\uDE00")]
    [InlineData("100% sure, optimal%20barrel%2", "100% sure, optimal%20barrel%2")]   // a literal % survives GRT's decoding
    public void RoundTrip_KeepsTheValue(string value, string expected)
    {
        var f = LocaleFile.FromTexts("de", new Dictionary<string, string>());
        f.Set("App", "kText", value);
        Assert.Equal(expected, f.Find("App.kText")!.Value);
        var back = Parse(f.ToXml());
        Assert.Equal(expected, back.Find("App.kText")!.Value);
        Assert.True(back.Find("App.kText")!.Edited);
    }

    [Fact]
    public void Set_DropsALoneSurrogate()   // not as InlineData: attribute data can't hold one
    {
        var f = LocaleFile.FromTexts("de", new Dictionary<string, string>());
        f.Set("App", "kText", "lone " + '\uD800' + " surrogate");
        Assert.Equal("lone  surrogate", Parse(f.ToXml()).Find("App.kText")!.Value);
    }

    [Fact]
    public void RoundTrip_SampleValues()
    {
        var back = Parse(Parse(Sample).ToXml());
        Assert.Equal("&Test <a> \"b\"\nline 2\ttab", back.Find("App.kCaptionTest")!.Value);
        Assert.Equal("Kaliber", back.Find("App.kTextCaliber")!.Value);
        Assert.Equal(("MainEditWin", "kTitle"), (back.LastEditGroup, back.LastEditName));
    }

    [Fact]
    public void Parse_UpperCaseIsoCode_IsLowerCased() =>
        Assert.Equal("de", Parse(Sample.Replace("isocode=\"de\"", "isocode=\" DE \"")).Code);

    [Fact]
    public void Load_BomAndCrLf_UnknownElements_BareConstant()
    {
        var path = Path.Combine(_dir, "x.locale");
        var xml = Sample.Replace("\r\n", "\n").Replace("\n", "\r\n")
            .Replace(" </localization>", " <other a=\"1\" />\r\n <constant name=\"App.kBare\" />\r\n </localization>");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(xml)]);
        var f = LocaleFile.Load(path);
        Assert.Equal("de", f.Code);
        Assert.Equal("Kaliber", f.Find("App.kTextCaliber")!.Value);
        Assert.Equal("&Test <a> \"b\"\nline 2\ttab", f.Find("App.kCaptionTest")!.Value);
        Assert.Equal("", f.Find("App.kBare")!.Value);
        Assert.False(f.Find("App.kBare")!.Edited);
    }

    [Fact]
    public void Save_WritesUtf8WithoutBom_SetsPath_ClearsChanges()
    {
        var f = LocaleFile.CreateFrom("de", LocaleFile.FromTexts("en", En));
        f.Set("App", "kTextCaliber", "Kaliber ä");
        var path = Path.Combine(_dir, "de.locale");
        Assert.Equal(path, f.Save(path));
        var bytes = File.ReadAllBytes(path);
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal(f.ToXml(), Encoding.UTF8.GetString(bytes));
        Assert.Equal(path, f.Path);
        Assert.False(f.HasChanges);
        Assert.False(f.Find("App.kTextCaliber")!.Changed);
        Assert.True(f.Find("App.kTextCaliber")!.Edited);
        Assert.Equal("Kaliber ä", LocaleFile.Load(path).Find("App.kTextCaliber")!.Value);
    }

    [Theory]
    [InlineData("Deutsch v1.2", "Deutsch v1.2.locale")]
    [InlineData("de.mo", "de.mo.locale")]
    [InlineData("de.locale", "de.locale")]
    [InlineData("de.LOCALE", "de.LOCALE")]
    public void LocaleName_KeepsTheTypedName(string name, string expected) =>
        Assert.Equal(expected, LocaleFile.LocaleName(name));

    [Fact]
    public void Save_ToANameWithADot_AppendsLocale()
    {
        var f = LocaleFile.FromTexts("de", En);
        var written = f.Save(Path.Combine(_dir, "Deutsch v1.2"));
        Assert.Equal(Path.Combine(_dir, "Deutsch v1.2.locale"), written);
        Assert.True(File.Exists(written));
    }

    [Fact]
    public void Save_WithoutAPath_Throws() =>
        Assert.Throws<InvalidOperationException>(() => LocaleFile.FromTexts("de", En).Save());

    [Fact]
    public void Save_CountsTheSaves()
    {
        var f = LocaleFile.FromTexts("de", En);
        Assert.Equal(0, f.SaveCount);
        f.Save(Path.Combine(_dir, "de.locale"));
        f.Save();
        Assert.Equal(2, f.SaveCount);
    }

    [Fact]
    public void Set_MarksEditedAndChanged_AndNormalisesLineEndings()
    {
        var f = LocaleFile.FromTexts("de", En);
        f.Set("App", "kTextCaliber", "a\r\nb");
        var e = f.Find("App.kTextCaliber")!;
        Assert.Equal("a\nb", e.Value);
        Assert.True(e.Edited);
        Assert.True(e.Changed);
        Assert.True(f.HasChanges);
    }

    [Fact]
    public void Set_ANewName_AddsItSorted()
    {
        var f = LocaleFile.FromTexts("de", En);
        f.Set("Aaa", "kNew", "n");
        Assert.Equal(["Aaa", "App", "MainEditWin"], f.Groups.Select(g => g.Name));
        Assert.Equal("n", f.Find("Aaa.kNew")!.Value);
    }

    [Fact]
    public void Set_NotAKName_Throws() =>
        Assert.Throws<ArgumentException>(() => LocaleFile.FromTexts("de", En).Set("App", "noK", "x"));

    [Fact]
    public void CreateFrom_IsACopyOfEnglish_NothingEdited()
    {
        var en = LocaleFile.FromTexts("en", En);
        en.Set("App", "kTextCaliber", "Caliber");   // edited in English doesn't make it edited in the copy
        var f = LocaleFile.CreateFrom("xh", en);
        Assert.Equal("xh", f.Code);
        Assert.Null(f.Path);
        Assert.Equal(3, f.Count);
        Assert.All(f.Groups.SelectMany(g => g.Entries), e => Assert.False(e.Edited || e.Changed));
        Assert.Equal("Caliber", f.Find("App.kTextCaliber")!.Value);
        Assert.False(f.HasChanges);
        Assert.Equal(0, f.EditedShare);
        f.Set("App", "kTextCaliber", "Kaliber");
        Assert.Equal("Caliber", en.Find("App.kTextCaliber")!.Value);   // a copy, not shared entries
    }

    [Fact]
    public void MergeDefaults_AddsMissingIdsAsEnglish_NotEdited()
    {
        var de = Edited("de", ("App.kTextCaliber", "Kaliber"));
        de.MergeDefaults(LocaleFile.FromTexts("en", En));
        Assert.Equal(3, de.Count);
        Assert.Equal("Kaliber", de.Find("App.kTextCaliber")!.Value);
        var added = de.Find("MainEditWin.kTitle")!;
        Assert.Equal("Load", added.Value);
        Assert.False(added.Edited || added.Changed);
        Assert.False(de.HasChanges);
    }

    [Fact]
    public void Counts_UneditedPerGroup_AndEditedShare()
    {
        var de = Edited("de", ("App.kTextCaliber", "Kaliber"));
        de.MergeDefaults(LocaleFile.FromTexts("en", En));
        Assert.Equal([1, 1], de.Groups.Select(g => g.Unedited));
        Assert.Equal(1 / 3.0, de.EditedShare, 6);
        Assert.Equal(1, de.EditedCount);
    }

    [Fact]
    public void Overlay_LaysEditedEntriesOver_NotChanged()
    {
        var de = Edited("de", ("App.kTextCaliber", "Kaliber"), ("App.kCaptionTest", "&amp;Test"));
        var mine = Parse(Xml("de", """<constant name="App.kTextCaliber" value="Mein Kaliber" edited="true" />""",
            """<constant name="App.kCaptionTest" value="&amp;Test" edited="false" />""",
            """<constant name="App.kTextNew" value="Neu" edited="true" />"""));
        mine.LastEditGroup = "App";
        de.Overlay(mine);
        Assert.Equal("Mein Kaliber", de.Find("App.kTextCaliber")!.Value);
        Assert.Equal("Neu", de.Find("App.kTextNew")!.Value);
        Assert.True(de.Find("App.kTextNew")!.Edited);
        Assert.False(de.HasChanges);
        Assert.Equal("App", de.LastEditGroup);
    }

    [Fact]
    public void Prefill_FillsTheUneditedOfTheChosenIds_StillUnedited()
    {
        var de = Edited("de", ("App.kTextCaliber", "Kaliber"));
        de.MergeDefaults(LocaleFile.FromTexts("en", new Dictionary<string, string> { ["GMP_Cmd.kA"] = "A", ["GMP_Cmd.kB"] = "B" }));
        de.Set("GMP_Cmd", "kB", "Mein B");
        var shipped = Parse(Xml("de", """<constant name="GMP_Cmd.kA" value="Erstes A" edited="false" />""",
            """<constant name="GMP_Cmd.kB" value="Erstes B" edited="false" />""",
            """<constant name="GMP_Cmd.kC" value="Erstes C" edited="false" />""",
            """<constant name="GMP_Cmd.kD" value="" edited="false" />""",
            """<constant name="App.kTextCaliber" value="Kal" edited="false" />""",
            """<constant name="GMP_Cmd.kE" value="Geprüft" edited="true" />"""));
        de.Prefill(shipped, id => id.StartsWith("GMP_", StringComparison.Ordinal));
        Assert.Equal("Erstes A", de.Find("GMP_Cmd.kA")!.Value);
        Assert.False(de.Find("GMP_Cmd.kA")!.Edited);
        Assert.True(de.Find("GMP_Cmd.kA")!.FirstTranslation);
        Assert.False(de.Find("GMP_Cmd.kB")!.FirstTranslation);  // edited here
        Assert.False(de.Find("App.kTextCaliber")!.FirstTranslation);
        Assert.Equal("Mein B", de.Find("GMP_Cmd.kB")!.Value);    // edited here: kept
        Assert.Equal("Erstes C", de.Find("GMP_Cmd.kC")!.Value);  // added
        Assert.False(de.Find("GMP_Cmd.kC")!.Edited);
        Assert.Null(de.Find("GMP_Cmd.kD"));                       // empty: not a translation
        Assert.Null(de.Find("GMP_Cmd.kE"));                       // edited: Overlay's job
        Assert.Equal("Kaliber", de.Find("App.kTextCaliber")!.Value);   // not chosen
    }

    [Fact]
    public void Texts_AreTheIdsForGuiTranslation()
    {
        var f = Parse(Sample);
        Assert.Equal("Kaliber", f.Texts()["App.kTextCaliber"]);
        Assert.Equal(["App.kCaptionTest"], f.Texts(editedOnly: true).Keys.ToList());
    }

    /// <summary>Undo of a replace: the values, Edited and Changed flags and HasChanges as they were.</summary>
    [Fact]
    public void Restore_PutsValuesFlagsAndHasChangesBack()
    {
        var f = Parse(Sample);   // kCaptionTest Edited, kTextCaliber not; nothing Changed
        var before = new[] { f.State("App.kCaptionTest")!.Value, f.State("App.kTextCaliber")!.Value };
        Assert.Null(f.State("App.kNone"));
        f.Set("App", "kTextCaliber", "Kal.");
        f.Set("App", "kCaptionTest", "Test");
        Assert.True(f.HasChanges);

        f.Restore(before, hasChanges: false);
        var cal = f.Find("App.kTextCaliber")!;
        Assert.Equal(("Kaliber", false, false), (cal.Value, cal.Edited, cal.Changed));
        var test = f.Find("App.kCaptionTest")!;
        Assert.Equal(("&Test <a> \"b\"\nline 2\ttab", true, false), (test.Value, test.Edited, test.Changed));
        Assert.False(f.HasChanges);

        f.Set("App", "kTextCaliber", "A");
        var changed = f.State("App.kTextCaliber")!.Value;
        f.Set("App", "kTextCaliber", "B");
        f.Restore([changed], hasChanges: true);
        Assert.Equal(("A", true, true), (f.Find("App.kTextCaliber")!.Value, f.Find("App.kTextCaliber")!.Edited, f.Find("App.kTextCaliber")!.Changed));
        Assert.True(f.HasChanges);
        // an entry changed since (not restored) keeps HasChanges
        var caption = f.State("App.kCaptionTest")!.Value;
        f.Set("App", "kTextCaliber", "C");
        f.Restore([f.State("App.kTextCaliber")!.Value with { Changed = false }, caption], hasChanges: false);
        Assert.False(f.HasChanges);
        f.Set("App", "kCaptionTest", "D");
        f.Restore([f.State("App.kTextCaliber")!.Value], hasChanges: false);
        Assert.True(f.HasChanges);
    }
}
