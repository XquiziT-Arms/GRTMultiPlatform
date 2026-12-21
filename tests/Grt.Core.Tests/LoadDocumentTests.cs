// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

public class LoadDocumentTests
{
    static LoadDocument Sample(string prefix) => new(XDocument.Load(Repo.Load(prefix)), Repo.Load(prefix));

    static string Raw(LoadDocument d, string section, string name) =>
        (string)d.Xml.Root!.Element("InnerBallistikInput")!.Element(section)!.Elements("input")
            .Single(e => (string?)e.Attribute("name") == name).Attribute("value")!;

    [SampleFact]
    public void Get_DecodesGrtUrlEncoding_CaseInsensitive()
    {
        var d = Sample("000 30-06");
        Assert.Equal(".30-06 Spring. HXP 77 (30-06 Springfield, 30-06, 7,62 x 63)", d.Get("caliber", "CaliberName"));
        Assert.Equal(84.581999999999994, d.GetNumber("CALIBER", "OAL"));
        Assert.Null(d.Get("caliber", "nosuchkey"));
    }

    [SampleFact]
    public void GetVar_ReadsCaliberfileVars_Decoded() =>
        Assert.Equal("1 rimless", Sample("006").GetVar("caliberfile", "ciptype"));

    /// <summary>The neck's start from the case head (W.caselenL2, m): the load's caselenL2 input, else the caliber
    /// file's L2 (mm), as the plugin data rules; 0 without either.</summary>
    [Fact]
    public void CaselenL2_TakesTheInput_ElseTheCaliberFilesL2()
    {
        var d = LoadDocument.CreateEmpty();
        Assert.Equal(0, d.CaselenL2());
        d.SetVar("caliberfile", "L2", "41.8");
        Assert.Equal(0.0418, d.CaselenL2(), 12);
        d.Set("caliber", "caselenL2", "40", "mm", "decimal");
        Assert.Equal(0.040, d.CaselenL2(), 12);
    }

    [SampleFact]
    public void GetVar_Missing_IsNull()
    {
        Assert.Null(Sample("006").GetVar("caliberfile", "nosuchvar"));
        Assert.Null(LoadDocument.CreateEmpty().GetVar("caliberfile", "ciptype"));
    }

    [SampleFact]
    public void SetVar_ChangesTheVar_MarksChanged_RaisesValueChanged()
    {
        var d = Sample("006");
        var seen = new List<(string, string)>();
        d.ValueChanged += (_, s, n) => seen.Add((s, n));
        d.SetVar("caliberfile", "C_Z", "7.25");   // names match case-insensitively, as GetVar does
        Assert.Equal("7.25", d.GetVar("caliberfile", "c_Z"));
        Assert.True(d.Changed);
        Assert.Equal([("caliberfile", "C_Z")], seen);
    }

    [SampleFact]
    public void SetVar_SameValue_DoesNothing()
    {
        var d = Sample("006");
        var seen = 0;
        d.ValueChanged += (_, _, _) => seen++;
        d.SetVar("caliberfile", "c_Z", "7.21");
        Assert.False(d.Changed);
        Assert.Equal(0, seen);
    }

    [SampleFact]
    public void SetVar_EncodesLikeGrt()
    {
        var d = Sample("006");
        d.SetVar("caliberfile", "altname", "A B");
        var raw = d.Xml.Root!.Element("InnerBallistikInput")!.Element("caliberfile")!.Elements("var")
            .Single(e => (string?)e.Attribute("name") == "altname").Attribute("value")!.Value;
        Assert.Equal("A%20B", raw);
        Assert.Equal("A B", d.GetVar("caliberfile", "altname"));
    }

    [SampleFact]
    public void SetVar_AddsAMissingSectionAndVar()
    {
        var d = Sample("006");
        d.Xml.Root!.Element("InnerBallistikInput")!.Element("caliberfile")!.Remove();
        d.SetVar("caliberfile", "c_N", "6");
        Assert.Equal("6", d.GetVar("caliberfile", "c_N"));
        Assert.True(d.Changed);
    }

    [SampleFact]
    public void SetVar_OnALockedDocument_Throws()
    {
        var d = Sample("006");
        d.Locked = true;
        Assert.Throws<InvalidOperationException>(() => d.SetVar("caliberfile", "c_Z", "7.25"));
        Assert.Equal("7.21", d.GetVar("caliberfile", "c_Z"));
    }

    [SampleFact]
    public void Set_EncodesLikeGrt_AndRoundTrips()
    {
        var d = Sample("000 30-06");
        d.Set("caliber", "CaliberName", "A (b), c #1");
        Assert.Equal("A%20%28b%29%2C%20c%20%231", Raw(d, "caliber", "CaliberName"));
        const string odd = "<\"&'> ä 100% #2";
        d.Set("projectile", "pname", odd);
        Assert.Equal(odd, d.Get("projectile", "pname"));
    }

    [SampleFact]
    public void SetNumber_UsesInvariantDot_UnderGermanCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var d = Sample("000 30-06");
            d.SetNumber("propellant", "mc", 1234.5678);
            Assert.Equal("1234.5678", Raw(d, "propellant", "mc"));
            Assert.Equal(1234.5678, d.GetNumber("propellant", "mc"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Fact]
    public void Format_RoundTripsEveryDouble()
    {
        foreach (var v in new[] { 0.003239945499988, 84.581999999999994, 1e-7, 4400.027261780926, -0.0214 })
            Assert.Equal(v, GrtLoad.Val(LoadDocument.Format(v)));
    }

    [SampleFact]
    public void Set_RaisesEventAndChanged_OnlyWhenValueDiffers()
    {
        var d = Sample("000 30-06");
        var events = new List<string>();
        d.ValueChanged += (_, s, n) => events.Add($"{s}/{n}");
        d.Set("caliber", "CaliberName", d.Get("caliber", "CaliberName")!);
        Assert.Empty(events);
        Assert.False(d.Changed);
        d.SetNumber("propellant", "mc", 3.0);
        Assert.Equal(new[] { "propellant/mc" }, events);
        Assert.True(d.Changed);
    }

    [SampleFact]
    public void Set_MissingInput_IsAddedWithUnitAndType()
    {
        var d = Sample("000 30-06");
        d.SetNumber("gun", "gjump", 0.5, "mm");
        var e = d.Xml.Descendants("input").Single(i => (string?)i.Attribute("name") == "gjump" && i.Parent!.Name == "gun");
        Assert.Equal("mm", (string?)e.Attribute("unit"));
        Assert.Equal("decimal", (string?)e.Attribute("type"));
        Assert.Equal(0.5, d.GetNumber("gun", "gjump"));
    }

    [SampleFact]
    public void Set_OnLockedDocument_Throws_AndChangesNothing()
    {
        var d = Sample("000 30-06");
        d.Locked = true;
        Assert.Throws<InvalidOperationException>(() => d.SetNumber("propellant", "mc", 1));
        Assert.False(d.Changed);
    }

    [SampleFact]
    public void InvalidFields_FlagsNonNumericDecimals()
    {
        var d = Sample("000 30-06");
        Assert.Empty(d.InvalidFields());
        d.Set("caliber", "oal", "12,5mm", type: "decimal");
        Assert.Equal(new[] { ("caliber", "oal") }, d.InvalidFields());
    }

    /// <summary>The answer is kept between calls, and any change to the XML (an edit, undo,
    /// or a write straight into <see cref="LoadDocument.Xml"/>) brings a fresh one.</summary>
    [SampleFact]
    public void InvalidFields_FollowEveryChangeAfterACachedAnswer()
    {
        var d = Sample("000 30-06");
        Assert.Same(d.InvalidFields(), d.InvalidFields());
        d.Set("caliber", "oal", "12,5mm", type: "decimal");
        Assert.Equal(new[] { ("caliber", "oal") }, d.InvalidFields());
        d.Undo();
        Assert.Empty(d.InvalidFields());
        var oal = d.Xml.Root!.Element("InnerBallistikInput")!.Element("caliber")!.Elements("input")
            .First(i => (string?)i.Attribute("name") == "oal");
        oal.SetAttributeValue("value", "junk");
        Assert.Equal(new[] { ("caliber", "oal") }, d.InvalidFields());
        oal.SetAttributeValue("value", "70.5");
        Assert.Empty(d.InvalidFields());
    }

    /// <summary>"Infinity" parses, but GRT and the solver read it as 0.</summary>
    [SampleFact]
    public void InvalidFields_FlagsInfinityAndNaN()
    {
        var d = Sample("000 30-06");
        d.Set("caliber", "oal", "Infinity", type: "decimal");
        d.Set("caliber", "casevol", "NaN", type: "decimal");
        Assert.Equal(new[] { ("caliber", "oal"), ("caliber", "casevol") }, d.InvalidFields());
    }

    [SampleFact]
    public void ToEngineInputs_MatchesEngineReader()
    {
        var path = Repo.Load("006 ");
        var (w, p) = new LoadDocument(XDocument.Load(path), path).ToEngineInputs();
        var (w0, p0) = GrtLoad.Read(path);
        Assert.Empty(Repo.FieldDiffs(w0, w).Concat(Repo.FieldDiffs(p0, p)));
    }

    [SampleFact]
    public void Handles_AreUnique_AndCaptionIsFileName()
    {
        var a = Sample("006 ");
        var b = Sample("006 ");
        Assert.NotEqual(a.Handle, b.Handle);
        Assert.Equal("006 Brux-01 284 Shehane 180 H4831sc-Lapua 8.5T", a.Caption);
        Assert.Equal("noname", LoadDocument.CreateEmpty().Caption);
    }

    [Fact]
    public void Constructor_RejectsNonGrtXml()
    {
        Assert.Throws<FormatException>(() => new LoadDocument(XDocument.Parse("<foo/>")));
    }

    [Fact]
    public void UnitOf_ReadsTheUnitAttribute()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("projectile", "mp", 180, "grain");
        Assert.Equal("grain", doc.UnitOf("projectile", "MP"));
        Assert.Null(doc.UnitOf("projectile", "glen"));
    }

    static XElement CaliberFile(string value) =>
        new("caliberfile", new XElement("var", new XAttribute("name", "name"), new XAttribute("value", value)));

    [Fact]
    public void ReplaceSection_AddsThenReplacesACopy_AndRaises()
    {
        var d = LoadDocument.CreateEmpty();
        var raised = new List<(string, string)>();
        d.ValueChanged += (_, s, n) => raised.Add((s, n));
        var first = CaliberFile("A");
        d.ReplaceSection(first);
        first.Element("var")!.SetAttributeValue("value", "changed after");   // the document holds a copy
        d.ReplaceSection(CaliberFile("B"));

        var sections = d.Xml.Root!.Element("InnerBallistikInput")!.Elements("caliberfile").ToList();
        Assert.Single(sections);
        Assert.Equal("B", (string?)sections[0].Element("var")!.Attribute("value"));
        Assert.True(d.Changed);
        Assert.Equal([("caliberfile", ""), ("caliberfile", "")], raised);
    }

    [Fact]
    public void ReplaceSection_MatchesNameInAnyCase()
    {
        var d = LoadDocument.CreateEmpty();
        d.ReplaceSection(new XElement("CALIBER", new XElement("input", new XAttribute("name", "oal"), new XAttribute("value", "70"))));
        Assert.Single(d.Xml.Root!.Element("InnerBallistikInput")!.Elements(),
            e => e.Name.LocalName.Equals("caliber", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("70", d.Get("caliber", "oal"));
    }

    [Fact]
    public void ReplaceSection_SameContent_ChangesNothing()
    {
        var d = LoadDocument.CreateEmpty();
        d.ReplaceSection(CaliberFile("A"));
        // MarkSaved is internal and Grt.Core grants no InternalsVisibleTo, so start from a clean reload of the same XML.
        var clean = new LoadDocument(XDocument.Parse(d.Xml.ToString()));
        var raised = 0;
        clean.ValueChanged += (_, _, _) => raised++;
        clean.ReplaceSection(CaliberFile("A"));
        Assert.False(clean.Changed);
        Assert.Equal(0, raised);
    }

    [Fact]
    public void ReplaceSection_Locked_Throws()
    {
        var d = LoadDocument.CreateEmpty();
        d.Locked = true;
        Assert.Throws<InvalidOperationException>(() => d.ReplaceSection(CaliberFile("A")));
    }

    [Fact]
    public void CurveFocusIdx_MissingIsZero_SetAddsGrtsElement_WithoutChangingTheDocument()
    {
        var doc = LoadDocument.CreateEmpty();
        var changed = 0;
        doc.ValueChanged += (_, _, _) => changed++;
        Assert.Equal(0, doc.CurveFocusIdx);
        doc.CurveFocusIdx = 3;
        Assert.Equal(3, doc.CurveFocusIdx);
        Assert.False(doc.Changed);
        Assert.Equal(0, changed);
        var e = Assert.Single(doc.Xml.Root!.Element("InnerBallistikInput")!.Elements("config"));
        Assert.Equal("CurveFocusIdx", (string?)e.Attribute("name"));
        Assert.Equal("3", (string?)e.Attribute("value"));
        Assert.Equal("integer", (string?)e.Attribute("type"));
        Assert.Equal("selected ladder curve for display", (string?)e.Attribute("descr"));
        doc.CurveFocusIdx = 1;
        Assert.Single(doc.Xml.Root!.Element("InnerBallistikInput")!.Elements("config"));
    }

    [Theory]
    [InlineData("x")]
    [InlineData("-2")]
    [InlineData("1.5")]
    public void CurveFocusIdx_ReadsJunkAsZero(string value)
    {
        var doc = LoadDocument.CreateEmpty();
        doc.Xml.Root!.Element("InnerBallistikInput")!.Add(new XElement("config",
            new XAttribute("name", "CurveFocusIdx"), new XAttribute("value", value)));
        Assert.Equal(0, doc.CurveFocusIdx);
    }

    [Fact]
    public void CurveFocusIdx_LockedDocument_IsLeftAlone()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.Locked = true;
        doc.CurveFocusIdx = 2;
        Assert.Equal(0, doc.CurveFocusIdx);
    }

    static XElement Group() => XElement.Parse(
        """<leakagegroup><leakage><var name="type" value="0" unit="" type="number" descr="" /></leakage></leakagegroup>""");

    static XElement? GunGroup(XDocument x) =>
        x.Root!.Element("InnerBallistikInput")!.Element("gun")!.Element("leakagegroup");

    [SampleFact]
    public void Leakagegroup_InTheGun_SurvivesSave()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".grtload");
        try
        {
            var doc = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
            doc.SetElement("gun", Group());
            GrtLoadFile.Save(doc, path);
            Assert.True(XNode.DeepEquals(Group(), GunGroup(XDocument.Load(path))));
        }
        finally { File.Delete(path); }
    }

    [SampleFact]
    public void SetElement_AddsThenReplaces_RaisesValueChanged_AndUndoes()
    {
        var doc = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
        var seen = new List<(string, string)>();
        doc.ValueChanged += (_, s, n) => seen.Add((s, n));
        doc.SetElement("gun", Group());
        var other = Group();
        other.Add(new XElement("leakage"));
        doc.SetElement("Gun", other);
        Assert.True(XNode.DeepEquals(other, GunGroup(doc.Snapshot())));
        Assert.Single(doc.Snapshot().Root!.Element("InnerBallistikInput")!.Element("gun")!.Elements("leakagegroup"));
        Assert.Equal([("gun", "leakagegroup"), ("Gun", "leakagegroup")], seen);
        doc.Undo();
        Assert.True(XNode.DeepEquals(Group(), GunGroup(doc.Snapshot())));
    }

    [SampleFact]
    public void SetElement_Same_IsNoStep()
    {
        var doc = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
        doc.SetElement("gun", Group());
        doc.SetElement("gun", Group());
        doc.Undo();
        Assert.Null(GunGroup(doc.Snapshot()));
        Assert.False(doc.CanUndo);
    }

    [SampleFact]
    public void RemoveElement_RemovesIt_RaisesValueChanged_AndUndoes()
    {
        var doc = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
        doc.SetElement("gun", Group());
        var seen = new List<(string, string)>();
        doc.ValueChanged += (_, s, n) => seen.Add((s, n));
        doc.RemoveElement("gun", "LeakageGroup");
        Assert.Null(GunGroup(doc.Snapshot()));
        Assert.NotNull(doc.Get("gun", "xe"));
        Assert.Equal([("gun", "LeakageGroup")], seen);
        doc.Undo();
        Assert.NotNull(GunGroup(doc.Snapshot()));
    }

    [SampleFact]
    public void RemoveElement_Absent_IsNoStep()
    {
        var doc = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
        doc.RemoveElement("gun", "leakagegroup");
        doc.RemoveElement("nosuchsection", "leakagegroup");
        Assert.False(doc.CanUndo);
        Assert.False(doc.Changed);
    }

    [SampleFact]
    public void RemoveInput_RemovesIt_RaisesValueChanged_AndUndoes()
    {
        var doc = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
        var seen = new List<(string, string)>();
        doc.ValueChanged += (_, s, n) => seen.Add((s, n));
        doc.RemoveInput("gun", "XE");
        Assert.Null(doc.Get("gun", "xe"));
        Assert.True(doc.Changed);
        Assert.Equal([("gun", "XE")], seen);
        doc.Undo();
        Assert.NotNull(doc.Get("gun", "xe"));
    }

    [SampleFact]
    public void RemoveInput_Absent_IsNoStep()
    {
        var doc = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
        doc.RemoveInput("gun", "nosuchinput");
        doc.RemoveInput("nosuchsection", "xe");
        Assert.False(doc.CanUndo);
        Assert.False(doc.Changed);
    }

    // GRT's own files are not always encoded the way Uri.EscapeDataString would: validation/loads/001 and 098 keep
    // a raw space (lotid "M2 BALL RESIZED", method "Piezo CIP") and GRT writes "~" as %7E. Setting the same value again
    // must not mark the document Changed or rewrite the bytes.
    static LoadDocument GrtEncoded() => new(XDocument.Parse(
        "<GordonsReloadingTool version=\"1\"><InnerBallistikInput><caliber>" +
        "<input name=\"method\" value=\"Piezo CIP\" unit=\"\" type=\"string\" descr=\"\" />" +
        "<input name=\"note\" value=\"a%7Eb\" unit=\"\" type=\"string\" descr=\"\" />" +
        "</caliber><caliberfile><var name=\"ciptype\" value=\"1 rimless\" /></caliberfile>" +
        "</InnerBallistikInput></GordonsReloadingTool>"));

    [Fact]
    public void Set_SameValue_GrtEncodedDifferently_NotChanged_BytesKept()
    {
        var d = GrtEncoded();
        var before = d.Xml.ToString();
        var seen = 0;
        d.ValueChanged += (_, _, _) => seen++;
        d.Set("caliber", "method", "Piezo CIP");
        d.Set("caliber", "note", "a~b");
        d.SetVar("caliberfile", "ciptype", "1 rimless");
        Assert.False(d.Changed);
        Assert.Equal(0, seen);
        Assert.Equal(before, d.Xml.ToString());
    }

    [Fact]
    public void Set_ChangedValue_GrtEncodedDifferently_WritesOurEncoding()
    {
        var d = GrtEncoded();
        d.Set("caliber", "method", "Piezo SAAMI");
        d.SetVar("caliberfile", "ciptype", "2 rimmed");
        Assert.True(d.Changed);
        Assert.Equal("Piezo%20SAAMI", Raw(d, "caliber", "method"));
        Assert.Equal("Piezo SAAMI", d.Get("caliber", "method"));
        Assert.Equal("2%20rimmed", (string)d.Xml.Root!.Element("InnerBallistikInput")!.Element("caliberfile")!
            .Element("var")!.Attribute("value")!);
    }
}
