// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

public class LoadAppendixTests
{
    static readonly string Plain = Repo.Load("006");

    static IReadOnlyList<AppendixTab> Read(string xml = AppendixFixture.Xml) => LoadAppendix.Read(AppendixFixture.Doc(Plain, xml));

    [SampleFact]
    public void Exists_TellsWhetherTheTabIsStillThere_WithoutACopy()
    {
        var doc = AppendixFixture.Doc(Plain, AppendixFixture.Xml);
        var id = LoadAppendix.Read(doc)[0].Id;
        Assert.True(LoadAppendix.Exists(doc, id));
        Assert.False(LoadAppendix.Exists(doc, id + 1000));
        doc.RemoveAppendixTab(LoadAppendix.Find(doc, id)!.Value.Position);
        Assert.False(LoadAppendix.Exists(doc, id));
    }

    [SampleFact]
    public void Tabs_AreInIndexOrder_WithDecodedTitles()
    {
        Assert.Equal(["My Note", "Imported Measurement", "Pictures", "Group 1", "Old Report"], Read().Select(t => t.Title));
    }

    [SampleFact]
    public void EachKind_ParsesToItsRecord()
    {
        var t = Read();
        Assert.IsType<NoteTab>(t[0]);
        Assert.IsType<MeasurementTab>(t[1]);
        Assert.IsType<GalleryTab>(t[2]);
        Assert.False(Assert.IsType<ShotGroupTab>(t[3]).HasPicture);
        Assert.Equal("Report", Assert.IsType<UnknownTab>(t[4]).ElementName);
    }

    /// <summary>A Shot group tab says whether it holds a picture (the report prints one that does), without
    /// decoding it; an empty data attribute is no picture.</summary>
    [Fact]
    public void ShotGroupTab_HasPicture_WhenItsPictureHasData()
    {
        static ShotGroupTab Parse(string inner) =>
            Assert.IsType<ShotGroupTab>(LoadAppendix.Parse(System.Xml.Linq.XElement.Parse("<shotgroup title=\"G\">" + inner + "</shotgroup>")));
        Assert.True(Parse("<picture name=\"t.png\" type=\"png\" width=\"1\" height=\"1\" data=\"AAEC\" />").HasPicture);
        Assert.False(Parse("<picture name=\"t.png\" type=\"png\" width=\"1\" height=\"1\" data=\"\" />").HasPicture);
        Assert.False(Parse("<group name=\"Group 1\" />").HasPicture);
    }

    [SampleFact]
    public void Flags_AreRead()
    {
        var t = Read();
        Assert.True(t[1].HasFocus);
        Assert.False(t[1].ShowInReport);
        Assert.False(t[0].HasFocus);
        Assert.True(t[0].ShowInReport);
    }

    [SampleFact]
    public void Note_TextIsDecoded()
    {
        Assert.Equal("Seated 10 thou off\r\nlands", ((NoteTab)Read()[0]).Text);
    }

    [SampleFact]
    public void Measurement_ChargesAndShots_InBaseUnits()
    {
        var m = (MeasurementTab)Read()[1];
        Assert.Equal(2, m.Charges.Count);
        var c = m.Charges[0];
        Assert.Equal("41.90 gr", c.Name);
        Assert.Equal(0.002715074329, c.MassKg);
        Assert.Equal("first", c.Note);
        Assert.True(c.Expanded);
        Assert.False(m.Charges[1].Expanded);
        Assert.Equal([807.81144, 806.89704, 809.30496], c.Shots.Select(s => s.VelocityMs));
        Assert.Equal("PF=344.5", c.Shots[0].Note);
        Assert.Equal([3000.0, 3100.0], m.Charges[1].Shots.Select(s => s.PressureBar));
    }

    [SampleFact]
    public void Gallery_ItemsWithDataAndKind()
    {
        var g = (GalleryTab)Read()[2];
        Assert.Equal(["dot.png", "sheet.xls"], g.Items.Select(i => i.Name));
        Assert.True(g.Items[0].IsPicture);
        Assert.False(g.Items[1].IsPicture);
        Assert.Equal(70, g.Items[0].Data.Length);
        Assert.Equal(new byte[] { 0, 1, 2, 3 }, g.Items[1].Data);
        Assert.Equal((1, 1), (g.Items[0].Width, g.Items[0].Height));
        Assert.Equal(0, g.Items[0].SizeKb);
    }

    [Theory]
    [InlineData("PNG", true)]
    [InlineData("jpeg", true)]
    [InlineData("Jpg", true)]
    [InlineData("gif", true)]
    [InlineData("bmp", true)]
    [InlineData("xls", false)]
    public void IsPicture_ByTypeIgnoringCase(string type, bool picture)
    {
        Assert.Equal(picture, new GalleryItem("x", type, 0, 0, Array.Empty<byte>()).IsPicture);
    }

    [Fact]
    public void SizeKb_IsRounded()
    {
        Assert.Equal(2, new GalleryItem("x", "png", 0, 0, new byte[1536]).SizeKb);
        Assert.Equal(1, new GalleryItem("x", "png", 0, 0, new byte[1535]).SizeKb);
    }

    [SampleFact]
    public void Measurement_ReadsExcludedShowStatsAndPosition()
    {
        var tabs = LoadAppendix.Read(AppendixFixture.Doc(Plain, MeasurementFixture.Xml));
        var m = Assert.IsType<MeasurementTab>(tabs[0]);   // index 1 sorts before the gallery's 2
        Assert.Equal(1, m.Position);
        Assert.Equal(0, tabs[1].Position);
        Assert.Equal([false, false, true], m.Charges[0].Shots.Select(s => s.Excluded));
        Assert.Equal([true, false, true], m.Charges.Select(c => c.ShowStats));   // sourceoptions ShowSummary; missing = true
    }

    /// <summary>GRT's charge showinreport and shot showtrackdiagraminreport: missing or empty = true; otherwise
    /// <c>Val(s) &lt;&gt; 0 or s = "true"</c> (Xojo compares strings ignoring case).</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("1", true)]
    [InlineData("-2.5", true)]
    [InlineData("3abc", true)]
    [InlineData("false", false)]
    [InlineData("0", false)]
    [InlineData("0.0", false)]
    [InlineData("yes", false)]
    public void Measurement_ReportFlags_ReadAsGrt(string? value, bool expected)
    {
        var charge = new XElement("charge", new XAttribute("name", "c"),
            new XElement("shot", new XAttribute("velocity", "800"), new XElement("track", new XAttribute("time", "0"))));
        if (value != null)
        {
            charge.SetAttributeValue("showinreport", value);
            charge.Element("shot")!.SetAttributeValue("showtrackdiagraminreport", value);
        }
        var m = Assert.IsType<MeasurementTab>(LoadAppendix.Parse(new XElement("Measurement", charge)));
        Assert.Equal(expected, m.Charges[0].ShowInReport);
        Assert.Equal(expected, m.Charges[0].Shots[0].ShowTrackDiagramInReport);
    }

    [Fact]
    public void Measurement_ColumnTwiceInDifferentCase_FirstWins()
    {
        var charge = new XElement("charge", new XAttribute("name", "c"),
            new XElement("shot", new XAttribute("V0", "800"), new XAttribute("v0", "801"), new XAttribute("v1", "790")));
        var m = Assert.IsType<MeasurementTab>(LoadAppendix.Parse(new XElement("Measurement", charge)));
        var values = m.Charges[0].Shots[0].Values;
        Assert.Equal(800, values["V0"]);
        Assert.Equal(790, values["V1"]);
        Assert.Equal(2, values.Count);
    }

    [Theory]
    [InlineData("""<charge name="c"><shot velocity="Infinity" /></charge>""")]
    [InlineData("""<charge name="c"><shot velocity="-Infinity" /></charge>""")]
    [InlineData("""<charge name="c" value="NaN" />""")]
    [InlineData("""<charge name="c"><shot V0="1e400" /></charge>""")]
    [InlineData("""<charge name="c"><shot velocity="800"><track time="0" velo="NaN" dist="0" /></shot></charge>""")]
    public void Measurement_NonFiniteNumber_IsUnknown(string charge)
    {
        var tab = LoadAppendix.Parse(XElement.Parse($"<Measurement title=\"m\">{charge}</Measurement>"));
        Assert.Equal("Measurement", Assert.IsType<UnknownTab>(tab).ElementName);
    }

    [Fact]
    public void Measurement_ColumnBeyondIntRange_IsKeptByName()
    {
        var charge = new XElement("charge", new XAttribute("name", "c"),
            new XElement("shot", new XAttribute("V0", "800"), new XAttribute("v999999999999", "790")));
        var m = Assert.IsType<MeasurementTab>(LoadAppendix.Parse(new XElement("Measurement", charge)));
        Assert.Equal(790, m.Charges[0].Shots[0].Values["V999999999999"]);
    }

    [Theory]
    [InlineData("1e300", "-1e300", 65535, 0)]
    [InlineData("70000", "-5", 65535, 0)]
    [InlineData("640", "480", 640, 480)]
    public void Gallery_HugeOrNegativeSize_IsClamped(string width, string height, int w, int h)
    {
        var g = Assert.IsType<GalleryTab>(LoadAppendix.Parse(XElement.Parse(
            $"""<gallery title="g"><picture name="a" type="png" width="{width}" height="{height}" data="AA==" /></gallery>""")));
        Assert.Equal((w, h), (g.Items[0].Width, g.Items[0].Height));
    }

    [SampleFact]
    public void Element_IsACopyOfTheChildAtPosition()
    {
        var doc = AppendixFixture.Doc(Plain, MeasurementFixture.Xml);
        var e = LoadAppendix.Element(doc, 1)!;
        Assert.Equal("Measurement", e.Name.LocalName);
        e.SetAttributeValue("title", "changed");
        Assert.Equal("Imported Sessions", LoadAppendix.Read(doc)[0].Title);
        Assert.Null(LoadAppendix.Element(doc, 2));
        Assert.Null(LoadAppendix.Element(doc, -1));
    }

    [Fact]
    public void Parse_ReadsOneElement()
    {
        var m = Assert.IsType<MeasurementTab>(LoadAppendix.Parse(MeasurementFixture.Tab()));
        Assert.Equal("Imported Sessions", m.Title);
        Assert.Equal(3, m.Charges.Count);
    }

    [SampleFact]
    public void NoAppendix_IsEmpty()
    {
        Assert.Empty(LoadAppendix.Read(new LoadDocument(XDocument.Load(Plain), Plain)));
    }

    [SampleFact]
    public void MissingOrBadIndex_SortsLast_KeepingFileOrder()
    {
        var t = Read("""<appendix><note title="A" /><note index="x" title="B" /><note index="1" title="C" /></appendix>""");
        Assert.Equal(["C", "A", "B"], t.Select(x => x.Title));
    }

    [SampleFact]
    public void ElementNames_MatchIgnoringCase()
    {
        var t = Read("""<appendix><NOTE index="1" title="n" text="t" /><measurement index="2" title="m" /><Gallery index="3" title="g" /><shotgroup index="4" title="s" /></appendix>""");
        Assert.IsType<NoteTab>(t[0]);
        Assert.IsType<MeasurementTab>(t[1]);
        Assert.IsType<GalleryTab>(t[2]);
        Assert.IsType<ShotGroupTab>(t[3]);
    }

    [SampleFact]
    public void MissingTitle_FallsBackToElementName()
    {
        var t = Read("""<appendix><note index="1" text="x" /><Measurement index="2" title="" /></appendix>""");
        Assert.Equal(["note", "Measurement"], t.Select(x => x.Title));
    }

    [SampleFact]
    public void MissingNumbers_AreZero()
    {
        var m = (MeasurementTab)Read("""<appendix><Measurement index="1" title="m"><charge name="c"><shot name="" /></charge></Measurement></appendix>""")[0];
        Assert.Equal(0, m.Charges[0].MassKg);
        Assert.Equal((0.0, 0.0), (m.Charges[0].Shots[0].VelocityMs, m.Charges[0].Shots[0].PressureBar));
    }

    [SampleTheory]
    [InlineData("""<gallery index="1" title="Pics"><picture name="a" type="png" data="not base64!" /></gallery>""", "gallery", "Pics")]
    [InlineData("""<Measurement index="1" title="M"><charge name="c" value="0.003"><shot velocity="fast" /></charge></Measurement>""", "Measurement", "M")]
    [InlineData("""<Measurement index="1" title="M"><charge name="c" value="x" /></Measurement>""", "Measurement", "M")]
    [InlineData("""<gallery index="1" title="Pics"><picture name="a" type="png" width="wide" data="AA==" /></gallery>""", "gallery", "Pics")]
    public void DamagedElement_IsUnknown_OthersStillRead(string damaged, string element, string title)
    {
        var t = Read($"""<appendix>{damaged}<note index="2" title="ok" text="t" /></appendix>""");
        var u = Assert.IsType<UnknownTab>(t[0]);
        Assert.Equal((element, title), (u.ElementName, u.Title));
        Assert.IsType<NoteTab>(t[1]);
    }

    [SampleFact]
    public void Read_LeavesPicturesUndecodedUntilAsked()
    {
        // every appendix write re-reads the tabs (DocumentViewModel.SyncTabs): GRT keeps photos at full size
        var data = new byte[4 << 20];
        var doc = AppendixFixture.Doc(Plain, $"""<appendix><gallery index="1" title="Pics"><picture name="a" type="png" data="{Convert.ToBase64String(data)}" /></gallery></appendix>""");
        LoadAppendix.Read(doc);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var g = (GalleryTab)LoadAppendix.Read(doc)[0];
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < data.Length / 4);
        Assert.Equal(data.Length, g.Items[0].Data.Length);
        Assert.Equal(4096, g.Items[0].SizeKb);
    }

    [SampleFact]
    public void Read_NeverChangesTheDocument()
    {
        var doc = AppendixFixture.Doc(Plain);
        var before = doc.Xml.ToString();
        LoadAppendix.Read(doc);
        Assert.Equal(before, doc.Xml.ToString());
        Assert.False(doc.Changed);
    }

    [SampleTheory]
    [MemberData(nameof(Repo.SampleLoadData), MemberType = typeof(Repo))]
    public void SampleLoads_HaveNoUnknownTabs(string name)
    {
        var path = Repo.Load(name);
        Assert.DoesNotContain(LoadAppendix.Read(new LoadDocument(XDocument.Load(path), path)), t => t is UnknownTab);
    }

    [SampleFact]
    public void OpenThenSave_KeepsTheAppendixUnchanged()
    {
        var dir = Directory.CreateTempSubdirectory("grt-appendix-").FullName;
        try
        {
            var src = AppendixFixture.Write(Plain, Path.Combine(dir, "a.grtload"));
            var dst = Path.Combine(dir, "b.grtload");
            var doc = GrtLoadFile.Open(src);
            LoadAppendix.Read(doc);
            GrtLoadFile.Save(doc, dst);
            // a save lays the file out in GRT's layout (GrtLoadFile.Write): the XML is compared, not the whitespace
            static XElement Appendix(string p) =>
                XDocument.Load(p).Root!.Element("InnerBallistikInput")!.Element("appendix")!;
            Assert.Equal(Appendix(src).ToString(SaveOptions.DisableFormatting), Appendix(dst).ToString(SaveOptions.DisableFormatting));
        }
        finally { Directory.Delete(dir, true); }
    }
}
