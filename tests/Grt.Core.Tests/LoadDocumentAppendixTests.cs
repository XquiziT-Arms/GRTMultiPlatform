// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

public class LoadDocumentAppendixTests
{
    static readonly string Base = Repo.Load("006");

    static LoadDocument Doc() => AppendixFixture.Doc(Base, MeasurementFixture.Xml);
    static XElement Tab(LoadDocument d, int position = MeasurementFixture.Position) => LoadAppendix.Element(d, position)!;
    static MeasurementTab Meas(LoadDocument d) => (MeasurementTab)LoadAppendix.Read(d)[0];

    [SampleFact]
    public void SetAppendixTab_IsOneUndoStep_AndRaisesValueChanged()
    {
        var d = Doc();
        var seen = new List<(string, string)>();
        d.ValueChanged += (_, s, n) => seen.Add((s, n));
        d.SetAppendixTab(1, MeasurementEdit.SetChargeNote(Tab(d), 0, "cold"));
        Assert.Equal([("appendix", "")], seen);
        Assert.True(d.Changed);
        Assert.True(d.CanUndo);
        Assert.Equal("cold", Meas(d).Charges[0].Note);
    }

    [SampleFact]
    public void SameContent_WritesNothing()
    {
        var d = Doc();
        var seen = 0;
        d.ValueChanged += (_, _, _) => seen++;
        d.SetAppendixTab(1, Tab(d));
        Assert.False(d.CanUndo);
        Assert.False(d.Changed);
        Assert.Equal(0, seen);
    }

    [SampleFact]
    public void Locked_Throws()
    {
        var d = Doc();
        d.Locked = true;
        Assert.Throws<InvalidOperationException>(() => d.SetAppendixTab(1, MeasurementEdit.AddCharge(Tab(d))));
    }

    [SampleFact]
    public void NoTabAtPosition_Throws()
    {
        var d = Doc();
        Assert.Throws<ArgumentOutOfRangeException>(() => d.SetAppendixTab(2, Tab(d)));
        Assert.Throws<ArgumentOutOfRangeException>(() => d.SetAppendixTab(-1, Tab(d)));
    }

    [SampleFact]
    public void Undo_RestoresTheMeasurementAndGalleryTabsInFull()
    {
        var d = Doc();
        var before = Tab(d);
        var galleryBefore = Tab(d, 0);
        d.SetAppendixTab(1, MeasurementEdit.DeleteCharge(Tab(d), 0));
        var gallery = Tab(d, 0);
        gallery.SetAttributeValue("title", "Photos");
        gallery.Add(new XElement("picture", new XAttribute("name", "new.png")));
        d.SetAppendixTab(0, gallery);
        d.Undo();
        d.Undo();
        Assert.True(XNode.DeepEquals(before, Tab(d)));
        Assert.True(XNode.DeepEquals(galleryBefore, Tab(d, 0)));
    }

    [SampleFact]
    public void Undo_RestoresAnotherTabsAttributes_ItsChildrenStayAsTheyAreNow()
    {
        var d = AppendixFixture.Doc(Base);
        const int report = 2;   // the fixture's <Report>, a tab the app does not edit
        var tab = Tab(d, report);
        tab.SetAttributeValue("title", "Moved");
        tab.Add(new XElement("group", new XAttribute("name", "g")));
        d.SetAppendixTab(report, tab);
        d.Undo();
        Assert.Equal("Old%20Report", (string?)Tab(d, report).Attribute("title"));
        Assert.Equal("g", (string?)Tab(d, report).Elements().Last().Attribute("name"));
    }

    [SampleFact]
    public void Redo_PutsTheEditBack()
    {
        var d = Doc();
        var edited = MeasurementEdit.AddCharge(Tab(d));
        d.SetAppendixTab(1, edited);
        d.Undo();
        Assert.Equal(3, Meas(d).Charges.Count);
        d.Redo();
        Assert.True(XNode.DeepEquals(edited, Tab(d)));
    }

    [SampleFact]
    public void TabsSharingAnIndex_TheOneAtPositionIsReplaced()
    {
        const string two = """
            <appendix>
              <Measurement index="1" title="A" />
              <Measurement index="1" title="B" />
            </appendix>
            """;
        var d = AppendixFixture.Doc(Base, two);
        d.SetAppendixTab(1, new XElement("Measurement", new XAttribute("index", "1"), new XAttribute("title", "C")));
        Assert.Equal(["A", "C"], LoadAppendix.Read(d).Select(t => t.Title));
    }

    [SampleFact]
    public void EditSaveReopen_OnlyTheEditedNoteDiffers()
    {
        var dir = Directory.CreateTempSubdirectory("grtmeasedit-").FullName;
        try
        {
            var src = AppendixFixture.Write(Base, Path.Combine(dir, "a.grtload"), MeasurementFixture.Xml);
            var dst = Path.Combine(dir, "b.grtload");
            var d = GrtLoadFile.Open(src);
            d.SetAppendixTab(1, MeasurementEdit.SetShotNote(LoadAppendix.Element(d, 1)!, 0, 0, "first"));
            GrtLoadFile.Save(d, dst);
            Assert.Equal("first", Meas(GrtLoadFile.Open(dst)).Charges[0].Shots[0].Note);
            var a = Appendix(src);
            var b = Appendix(dst);
            b.Elements().ElementAt(1).Elements("charge").First().Elements("shot").First().SetAttributeValue("note", "");
            Assert.Equal(a.ToString(SaveOptions.DisableFormatting), b.ToString(SaveOptions.DisableFormatting));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    // a save lays the file out in GRT's layout (GrtLoadFile.Write), so the XML is compared, not the whitespace
    static XElement Appendix(string path) =>
        XDocument.Load(path).Root!.Element("InnerBallistikInput")!.Element("appendix")!;
}
