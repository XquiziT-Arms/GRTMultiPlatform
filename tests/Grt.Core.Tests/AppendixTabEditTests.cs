// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

public class AppendixTabEditTests
{
    static LoadDocument Doc(string appendix = AppendixFixture.Xml) => AppendixFixture.Doc(Repo.Load("006"), appendix);

    static XElement Appendix(LoadDocument d) => d.Xml.Root!.Element("InnerBallistikInput")!.Element("appendix")!;
    static IEnumerable<string> Titles(LoadDocument d) => LoadAppendix.Read(d).Select(t => t.Title);
    static IEnumerable<string> FileOrder(LoadDocument d) => LoadAppendix.Read(d).OrderBy(t => t.Position).Select(t => t.Title);
    static long IdOf(LoadDocument d, string title) => LoadAppendix.Read(d).Single(t => t.Title == title).Id;

    static XElement Saved(LoadDocument d)
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("grt-tabids-").FullName, "a.grtload");
        GrtLoadFile.Save(d, path);
        // the XML, not GRT's layout the save added (GrtLoadFile.Write)
        return XDocument.Load(path).Root!.Element("InnerBallistikInput")!.Element("appendix")!;
    }

    [SampleFact]
    public void Read_GivesEveryTabADistinctId_StableAcrossReads()
    {
        var d = Doc();
        var ids = LoadAppendix.Read(d).Select(t => t.Id).ToList();
        Assert.Equal(5, ids.Distinct().Count());
        Assert.DoesNotContain(0L, ids);
        Assert.Equal(ids, LoadAppendix.Read(d).Select(t => t.Id));
    }

    [SampleFact]
    public void SetAppendixTab_KeepsTheId()
    {
        var d = Doc();
        var id = IdOf(d, "Imported Measurement");
        var tab = LoadAppendix.Element(d, 3)!;
        d.SetAppendixTab(3, MeasurementEdit.SetChargeNote(tab, 0, "x"));
        Assert.Equal(id, IdOf(d, "Imported Measurement"));
    }

    [SampleFact]
    public void Remove_TakesOutThatTab_OthersKeepTheirIndex()
    {
        var d = Doc();
        var before = Appendix(d).Elements().Select(e => e.ToString()).ToList();
        d.RemoveAppendixTab(1);
        Assert.Equal(["Imported Measurement", "Pictures", "Group 1", "Old Report"], Titles(d));
        before.RemoveAt(1);
        Assert.Equal(before, Appendix(d).Elements().Select(e => e.ToString()));
        Assert.True(d.Changed);
    }

    [SampleFact]
    public void Remove_UndoBringsItBackInFullInPlace_RedoClosesItAgain()
    {
        var d = Doc();
        var original = new XElement(Appendix(d));
        var id = IdOf(d, "Pictures");
        d.RemoveAppendixTab(0);   // the gallery with its pictures (kept as a stub by the undo capture)
        d.Undo();
        Assert.True(XNode.DeepEquals(original, Appendix(d)), Appendix(d).ToString());
        Assert.Equal(id, IdOf(d, "Pictures"));
        d.Redo();
        Assert.DoesNotContain("Pictures", Titles(d));
        d.Undo();
        Assert.True(XNode.DeepEquals(original, Appendix(d)));
    }

    [SampleFact]
    public void Remove_ThenAnotherEdit_OneUndoKeepsItClosed_TheNextBringsItBack()
    {
        var d = Doc();
        d.RemoveAppendixTab(1);   // My Note
        d.SetNumber("caliber", "oal", 71);
        d.Undo();
        Assert.DoesNotContain("My Note", Titles(d));
        d.Undo();
        Assert.Equal(["My Note", "Imported Measurement", "Pictures", "Group 1", "Old Report"], Titles(d));
        Assert.Equal(["Pictures", "My Note", "Old Report", "Imported Measurement", "Group 1"], FileOrder(d));
    }

    [SampleFact]
    public void Remove_AMeasurementTab_UndoBringsItBackWithItsCharges()
    {
        var d = Doc();
        var tab = LoadAppendix.Element(d, 3)!;
        d.RemoveAppendixTab(3);
        d.Undo();
        Assert.True(XNode.DeepEquals(tab, LoadAppendix.Element(d, 3)));
    }

    [SampleFact]
    public void Remove_IsOneUndoStep_AndRefusesLockedOrMissing()
    {
        var d = Doc();
        Assert.Throws<ArgumentOutOfRangeException>(() => d.RemoveAppendixTab(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => d.RemoveAppendixTab(-1));
        d.Locked = true;
        Assert.Throws<InvalidOperationException>(() => d.RemoveAppendixTab(0));
        d.Locked = false;
        Assert.False(d.CanUndo);
        string? raised = null;
        d.ValueChanged += (_, section, name) => raised = section + "/" + name;
        d.RemoveAppendixTab(0);
        Assert.Equal("appendix/", raised);
        d.Undo();
        Assert.False(d.CanUndo);
    }

    [SampleFact]
    public void SharedIndexes_CloseTheSecond_UndoPutsItBackInItsPlace()
    {
        var d = Doc("""
            <appendix>
              <note index="1" title="A" text="a" />
              <note index="1" title="B" text="b" />
              <note index="x" title="C" text="c" />
            </appendix>
            """);
        d.RemoveAppendixTab(1);
        Assert.Equal(["A", "C"], FileOrder(d));
        d.Undo();
        Assert.Equal(["A", "B", "C"], FileOrder(d));
        Assert.Equal("b", (string?)Appendix(d).Elements().ElementAt(1).Attribute("text"));
    }

    [SampleFact]
    public void Saved_HasNoTraceOfTheIds()
    {
        var d = Doc();
        var original = new XElement(Appendix(d));
        _ = LoadAppendix.Read(d);
        d.RemoveAppendixTab(1);
        d.Undo();
        var saved = Saved(d);
        Assert.True(XNode.DeepEquals(original, saved), saved.ToString());
    }

    [Fact]
    public void Undo_OfAStepFromBeforeTheAppendixExisted_KeepsTheTabIds()
    {
        var d = new LoadDocument(XDocument.Parse(
            "<GordonsReloadingTool><InnerBallistikInput><title />" +
            "<caliber><input name=\"oal\" value=\"70\" unit=\"mm\" type=\"decimal\" descr=\"\" /></caliber>" +
            "</InnerBallistikInput></GordonsReloadingTool>"));
        d.SetNumber("caliber", "oal", 71);
        d.ReplaceSection(new XElement("appendix", new XElement("note", new XAttribute("index", "1"), new XAttribute("title", "N"))));
        var id = IdOf(d, "N");
        d.Undo();
        d.Undo();
        Assert.Equal(id, IdOf(d, "N"));
    }

    static LoadDocument NoAppendix() => new(XDocument.Parse(
        "<GordonsReloadingTool><InnerBallistikInput><title />" +
        "<caliber><input name=\"oal\" value=\"70\" unit=\"mm\" type=\"decimal\" descr=\"\" /></caliber>" +
        "</InnerBallistikInput></GordonsReloadingTool>"));

    static XElement? AppendixOrNull(LoadDocument d) => d.Xml.Root!.Element("InnerBallistikInput")!.Element("appendix");

    [SampleFact]
    public void Add_AppendsLast_IndexIsHighestPlusOne_First()
    {
        var d = Doc();
        var id = d.AddAppendixTab(MeasurementEdit.NewTab());
        var added = Appendix(d).Elements().Last();
        Assert.Equal("<Measurement index=\"6\" showinreport=\"false\" title=\"Measurement\" />", added.ToString());
        Assert.Equal(id, LoadAppendix.Read(d).Last().Id);
        Assert.Equal("Measurement", LoadAppendix.Read(d).Last().Title);
        Assert.True(d.Changed);
    }

    [SampleTheory]
    [InlineData("<appendix />", "1")]
    [InlineData("<appendix><note index=\"x\" title=\"A\" /></appendix>", "1")]
    [InlineData("<appendix><note index=\"7\" /><note index=\"-2\" /><note /></appendix>", "8")]
    public void Add_Index_OneWhenNoneIsANumber(string appendix, string index)
    {
        var d = Doc(appendix);
        d.AddAppendixTab(new XElement("Measurement", new XAttribute("title", "M"), new XAttribute("index", "99")));
        var added = Appendix(d).Elements().Last();
        Assert.Equal(index, (string?)added.Attribute("index"));
        Assert.Equal(["index", "title"], added.Attributes().Select(a => a.Name.LocalName));
    }

    [SampleFact]
    public void AddedNotes_UndoThenRedo_ComeBackWithTheirText()
    {
        var d = Doc();
        var before = LoadAppendix.Read(d).Count;
        d.AddAppendixTab(NoteEdit.NewReportTab("first"));
        d.AddAppendixTab(NoteEdit.NewReportTab("second"));
        d.Undo();
        d.Undo();
        Assert.Equal(before, LoadAppendix.Read(d).Count);
        d.Redo();
        d.Redo();
        Assert.Equal(["first", "second"], LoadAppendix.Read(d).Skip(before).Select(t => ((NoteTab)t).Text));
    }

    [Fact]
    public void Add_CreatesTheAppendix_UndoLeavesItEmpty_RedoAddsAgain()
    {
        var d = NoAppendix();
        d.AddAppendixTab(MeasurementEdit.NewTab());
        Assert.Single(Appendix(d).Elements());
        d.Undo();
        Assert.Empty(AppendixOrNull(d)!.Elements());
        Assert.False(d.CanUndo);
        d.Redo();
        Assert.Single(Appendix(d).Elements());
    }

    [SampleFact]
    public void Add_IsOneUndoStep_UndoOfAnEarlierStepDropsTheAddedTab()
    {
        var d = Doc();
        d.SetNumber("caliber", "oal", 71);
        d.AddAppendixTab(MeasurementEdit.NewTab());
        d.Undo();
        Assert.Equal(5, LoadAppendix.Read(d).Count);
        d.Redo();
        Assert.Equal(6, LoadAppendix.Read(d).Count);
        d.Undo();
        d.Undo();
        Assert.Equal(5, LoadAppendix.Read(d).Count);
    }

    [Fact]
    public void Add_InsideAStepOpenedBeforeTheAppendixExisted_UndoRemovesIt()
    {
        var d = NoAppendix();
        using (d.UndoStep())
        {
            d.SetNumber("caliber", "oal", 71);
            d.AddAppendixTab(MeasurementEdit.NewTab());
        }
        d.Undo();
        Assert.Equal(70, d.GetNumber("caliber", "oal"));
        Assert.Empty(AppendixOrNull(d)?.Elements() ?? []);
    }

    [SampleFact]
    public void Add_Locked_Throws_AndRaisesAppendixChanged()
    {
        var d = Doc();
        d.Locked = true;
        Assert.Throws<InvalidOperationException>(() => d.AddAppendixTab(MeasurementEdit.NewTab()));
        d.Locked = false;
        Assert.False(d.CanUndo);
        string? raised = null;
        d.ValueChanged += (_, section, name) => raised = section + "/" + name;
        d.AddAppendixTab(MeasurementEdit.NewTab());
        Assert.Equal("appendix/", raised);
    }

    [SampleFact]
    public void Added_IsSavedWithoutTheId()
    {
        var d = Doc();
        d.AddAppendixTab(MeasurementEdit.NewTab());
        Assert.Equal(["index", "showinreport", "title"], Saved(d).Elements().Last().Attributes().Select(a => a.Name.LocalName));
    }

    [SampleFact]
    public void ShotGroupEdit_UndoRestoresTheSheet_RedoTheEdit()
    {
        var d = Doc();
        var (tab, pos) = LoadAppendix.Find(d, IdOf(d, "Group 1"))!.Value;
        var edited = new XElement(tab);
        edited.Add(new XElement("group", new XAttribute("name", "A")));
        d.SetAppendixTab(pos, edited);
        d.Undo();
        Assert.True(XNode.DeepEquals(tab, LoadAppendix.Find(d, IdOf(d, "Group 1"))!.Value.Tab));
        d.Redo();
        Assert.True(XNode.DeepEquals(edited, LoadAppendix.Find(d, IdOf(d, "Group 1"))!.Value.Tab));
    }

    [SampleFact]
    public void Move_PutsTheTabInItsNewPlace_AndRenumbersTheIndexesInRowOrder()
    {
        var d = Doc();
        var ids = LoadAppendix.Read(d).Select(t => t.Id).ToList();
        d.MoveAppendixTab(0, 2);   // My Note after Pictures
        Assert.Equal(["Imported Measurement", "Pictures", "My Note", "Group 1", "Old Report"], Titles(d));
        Assert.Equal([1, 2, 3, 4, 5], LoadAppendix.Read(d).Select(t => t.Index));
        Assert.Equal(["Pictures", "My Note", "Old Report", "Imported Measurement", "Group 1"], FileOrder(d));   // file order kept
        Assert.Equal(ids.ToHashSet(), LoadAppendix.Read(d).Select(t => t.Id).ToHashSet());
        Assert.True(d.Changed);
        d.MoveAppendixTab(4, 0);   // Old Report first
        Assert.Equal(["Old Report", "Imported Measurement", "Pictures", "My Note", "Group 1"], Titles(d));
    }

    [SampleFact]
    public void Move_IsOneUndoStep_TheSamePlaceWritesNothing_AndRefusesLockedOrMissing()
    {
        var d = Doc();
        var original = new XElement(Appendix(d));
        d.MoveAppendixTab(1, 1);
        Assert.False(d.CanUndo);
        Assert.Throws<ArgumentOutOfRangeException>(() => d.MoveAppendixTab(0, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => d.MoveAppendixTab(-1, 0));
        d.Locked = true;
        Assert.Throws<InvalidOperationException>(() => d.MoveAppendixTab(0, 1));
        d.Locked = false;
        string? raised = null;
        d.ValueChanged += (_, section, name) => raised = section + "/" + name;
        d.MoveAppendixTab(3, 0);
        Assert.Equal("appendix/", raised);
        d.Undo();
        Assert.True(XNode.DeepEquals(original, Appendix(d)), Appendix(d).ToString());
        Assert.False(d.CanUndo);
        d.Redo();
        Assert.Equal("Group 1", Titles(d).First());
    }

    [SampleFact]
    public void Move_SharedAndMissingIndexes_GetDistinctOnesInRowOrder()
    {
        var d = Doc("""
            <appendix>
              <note title="C" text="c" />
              <note index="1" title="A" text="a" />
              <note index="1" title="B" text="b" />
            </appendix>
            """);
        Assert.Equal(["A", "B", "C"], Titles(d));
        d.MoveAppendixTab(2, 1);
        Assert.Equal(["A", "C", "B"], Titles(d));
        Assert.Equal("index", Appendix(d).Elements().First().FirstAttribute!.Name.LocalName);   // added first, as AddAppendixTab
        Assert.Equal(["2", "1", "3"], Appendix(d).Elements().Select(e => (string)e.Attribute("index")!));
    }
}
