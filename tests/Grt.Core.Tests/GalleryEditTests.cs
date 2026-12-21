// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

public class GalleryEditTests
{
    const int Gallery = 0;   // the fixture's file order: gallery first

    static LoadDocument Doc() => AppendixFixture.Doc(Repo.Load("006"));
    static XElement Tab(LoadDocument d) => LoadAppendix.Element(d, Gallery)!;
    static GalleryTab Read(LoadDocument d) => (GalleryTab)LoadAppendix.Parse(Tab(d));

    static GalleryTab SavedAndRead(LoadDocument d)
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("grt-gallery-").FullName, "a.grtload");
        GrtLoadFile.Save(d, path);
        return LoadAppendix.Read(GrtLoadFile.Open(path)).OfType<GalleryTab>().Single();
    }

    [SampleFact]
    public void AddPicturesTab_EachAddMakesANewTab_BesideTheOldOnes()
    {
        var d = Doc();
        var before = LoadAppendix.Read(d).OfType<GalleryTab>().Select(g => (g.Title, g.Items.Count)).ToList();
        Assert.True(GalleryEdit.AddPicturesTab(d, "Chrono vs Sim", GalleryEdit.Picture("c.jpg", 2, 1, [7])));
        Assert.True(GalleryEdit.AddPicturesTab(d, "Chrono vs Sim", GalleryEdit.Picture("d.jpg", 2, 1, [7])));
        var galleries = LoadAppendix.Read(d).OfType<GalleryTab>().ToList();
        Assert.Equal(before, galleries.Take(before.Count).Select(g => (g.Title, g.Items.Count)));   // old tabs as they were
        Assert.Equal(before.Count + 2, galleries.Count);
        Assert.Equal("Chrono vs Sim", galleries[^2].Title);
        Assert.Equal("c.jpg", Assert.Single(galleries[^2].Items).Name);
        Assert.Equal("Chrono vs Sim", galleries[^1].Title);
        Assert.Equal("d.jpg", Assert.Single(galleries[^1].Items).Name);
        d.Undo();   // one undo step each
        Assert.Equal("c.jpg", Assert.Single(LoadAppendix.Read(d).OfType<GalleryTab>().Last().Items).Name);
    }

    [SampleFact]
    public void AddPicturesTab_MakesATab_WhenTheLoadHasNone_AndNothingWhenLocked()
    {
        var d = AppendixFixture.Doc(Repo.Load("006"), "<appendix />");
        Assert.Empty(LoadAppendix.Read(d).OfType<GalleryTab>());
        Assert.True(GalleryEdit.AddPicturesTab(d, "Chrono vs Sim", GalleryEdit.Picture("c.jpg", 2, 1, [7])));
        var tab = Assert.Single(LoadAppendix.Read(d).OfType<GalleryTab>());
        Assert.Equal("Chrono vs Sim", tab.Title);
        Assert.Single(tab.Items);
        d.Locked = true;
        Assert.False(GalleryEdit.AddPicturesTab(d, "Chrono vs Sim", GalleryEdit.Picture("d.jpg", 2, 1, [7])));
        Assert.Single(LoadAppendix.Read(d).OfType<GalleryTab>());
    }

    [Fact]
    public void NewTab_IsAnEmptyGalleryTitledPictures()
    {
        var tab = GalleryEdit.NewTab();
        Assert.Equal("gallery", tab.Name.LocalName);
        var gallery = Assert.IsType<GalleryTab>(LoadAppendix.Parse(tab));
        Assert.Equal("Pictures", gallery.Title);
        Assert.False(gallery.ShowInReport);
        Assert.Empty(gallery.Items);
        Assert.Equal(["hasfocus", "showinreport", "title"], tab.Attributes().Select(a => a.Name.LocalName));
    }

    [SampleFact]
    public void Rename_WritesTheEscapedName_KeepsTheRest()
    {
        var tab = GalleryEdit.Rename(Tab(Doc()), 1, "Sheet 2 & more.xls");
        var item = tab.Elements().ElementAt(1);
        Assert.Equal("picture", item.Name.LocalName);
        Assert.Equal("Sheet%202%20%26%20more.xls", (string?)item.Attribute("name"));
        Assert.Equal("AAECAw==", (string?)item.Attribute("data"));
        Assert.Equal("xls", (string?)item.Attribute("type"));
    }

    [SampleFact]
    public void Remove_TakesOutTheItems_InputUnchanged()
    {
        var before = Tab(Doc());
        var tab = GalleryEdit.Remove(before, [0]);
        Assert.Equal(["sheet.xls"], ((GalleryTab)LoadAppendix.Parse(tab)).Items.Select(i => i.Name));
        Assert.Equal(2, before.Elements().Count());
        Assert.Empty(GalleryEdit.Remove(before, [1, 0]).Elements());
    }

    [SampleFact]
    public void Append_AddsAtTheEnd()
    {
        var tab = GalleryEdit.Append(Tab(Doc()), [GalleryEdit.File("x.ptc", [1, 2, 3])]);
        Assert.Equal(["dot.png", "sheet.xls", "x.ptc"], ((GalleryTab)LoadAppendix.Parse(tab)).Items.Select(i => i.Name));
    }

    [Fact]
    public void Picture_IsGrtsPictureElement()
    {
        var e = GalleryEdit.Picture("Shot 1.png", 3, 2, [9, 8]);
        Assert.Equal("""<picture name="Shot%201.png" type="jpeg" width="3" height="2" data="CQg=" />""", e.ToString());
    }

    [Fact]
    public void File_IsGrtsFileElement_TheIconSizeAndNoType()
    {
        var e = GalleryEdit.File("a b.ptc", [1]);
        Assert.Equal("""<file name="a%20b.ptc" width="128" height="128" data="AQ==" />""", e.ToString());
    }

    [SampleFact]
    public void Replace_PutsTheNewItemInPlace()
    {
        var tab = GalleryEdit.Replace(Tab(Doc()), 0, GalleryEdit.Picture("dot.png", 2, 1, [7]));
        var items = ((GalleryTab)LoadAppendix.Parse(tab)).Items;
        Assert.Equal(["dot.png", "sheet.xls"], items.Select(i => i.Name));
        Assert.Equal((2, 1, "jpeg"), (items[0].Width, items[0].Height, items[0].Type));
        Assert.Equal([7], items[0].Data);
    }

    [SampleFact]
    public void OutOfRange_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GalleryEdit.Rename(Tab(Doc()), 2, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => GalleryEdit.Remove(Tab(Doc()), [5]));
    }

    [SampleFact]
    public void Edits_SurviveASaveAndReadBack()
    {
        var d = Doc();
        d.SetAppendixTab(Gallery, GalleryEdit.Rename(Tab(d), 0, "Target 1.png"));
        d.SetAppendixTab(Gallery, GalleryEdit.Replace(Tab(d), 0, GalleryEdit.Picture("Target 1.png", 1, 1, [1, 2])));
        d.SetAppendixTab(Gallery, GalleryEdit.Remove(Tab(d), [1]));
        d.SetAppendixTab(Gallery, GalleryEdit.Append(Tab(d), [GalleryEdit.File("log.ptc", [5]), GalleryEdit.Picture("p.jpg", 4, 3, [6])]));
        var g = SavedAndRead(d);
        Assert.Equal("Pictures", g.Title);
        Assert.True(g.ShowInReport);
        Assert.Equal(["Target 1.png", "log.ptc", "p.jpg"], g.Items.Select(i => i.Name));
        Assert.Equal([[1, 2], [5], [6]], g.Items.Select(i => i.Data));
        Assert.Equal([true, false, true], g.Items.Select(i => i.IsPicture));
    }

    [SampleFact]
    public void Undo_BringsTheGalleryContentBack_Redo_AppliesItAgain()
    {
        var d = Doc();
        var before = Tab(d).ToString();
        d.SetAppendixTab(Gallery, GalleryEdit.Rename(Tab(d), 0, "renamed.png"));
        d.SetAppendixTab(Gallery, GalleryEdit.Remove(Tab(d), [1]));
        d.Undo();
        Assert.Equal(["renamed.png", "sheet.xls"], Read(d).Items.Select(i => i.Name));
        d.Undo();
        Assert.Equal(before, Tab(d).ToString());
        d.Redo();
        d.Redo();
        Assert.Equal(["renamed.png"], Read(d).Items.Select(i => i.Name));
    }
}
