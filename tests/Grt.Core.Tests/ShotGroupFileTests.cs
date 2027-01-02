// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's .shotgroup file: read GRT's schema, write it back the same way, never
/// throw on a bad file.</summary>
public sealed class ShotGroupFileTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "grt-sg-" + Guid.NewGuid().ToString("N"));

    public ShotGroupFileTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    string Write(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>A group as GRT writes it (picture data: a 1 × 1 PNG), with a URL-encoded title and note.</summary>
    const string GrtSample = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes" ?>
        <GordonsReloadingTool>
          <InnerBallistikInput>
            <appendix>
        <shotgroup index="0" hasfocus="true" title="Group%20A" zoom="0.5" scrollPositionX="12" scrollPositionY="-3" refPoint1X="0.1" refPoint1Y="0.2" refPoint2X="0.3" refPoint2Y="0.2" refDistance="25" shootDistance="100" pointSize="6.5" statisticSize="1" darkenImageAlpha="0.3" showQuickHelp="true" unknownAttr="x">
        <picture name="target.png" type="png" width="1" height="1" data="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==" />
        <group name="Group%201" expanded="true" expandedNotes="false" expandedOptions="false" showinreport="true" color="#00ff00" showPOA="true" showSD1="true" showSD2="false" showSD3="true" showES="true" showStatsText="true" showOscillationTendency="false" showFlyerTendency="true" showSizeRect="true" showPointCaption="false" statsTextLeft="0.6" statsTextTop="0.1" foreColor="#000000">
        <point x="0.41" y="0.52" flyer="false" score="10X" foreColor="#00ff00" PointOfAim="false" caption="1" />
        <point x="0.43" y="0.5" flyer="true" score="" foreColor="#ff6868" PointOfAim="false" caption="2" />
        <point x="0.42" y="0.4" flyer="false" score="" foreColor="#ff80ff" PointOfAim="true" caption="" />
        <unknownChild />
        <note x="0.1" y="0.8" w="0.2" h="0.1" border="1" borderColor="#ffffff" foreColor="#ffffff" backColor="#3c53bf" text="ES%20~~Group.ES~~%0D%0Aline%202" textSize="12" textFont="System" alpha="0.8" />
        </group>
        </shotgroup>
            </appendix>
          </InnerBallistikInput>
        </GordonsReloadingTool>
        """;

    /// <summary>Some Gordon's Reloading Tool files name the sheet &lt;ShotGroup&gt; (capital S and G): read like &lt;shotgroup&gt;.</summary>
    [Fact]
    public void Read_CapitalizedShotGroupTag_LoadsTheSheet()
    {
        var text = GrtSample.Replace("<shotgroup ", "<ShotGroup ").Replace("</shotgroup>", "</ShotGroup>");
        var r = ShotGroupFile.Load(Write("caps.shotgroup", text));
        Assert.Null(r.Error);
        var s = Assert.Single(r.Sheets);
        Assert.Equal("Group A", s.Title);
        Assert.NotNull(s.Picture);
        Assert.Equal(3, Assert.Single(s.Groups).Points.Count);
    }

    [Fact]
    public void Read_GrtSample_EveryValue()
    {
        var r = ShotGroupFile.Load(Write("a.shotgroup", GrtSample));
        Assert.Null(r.Error);
        var s = Assert.Single(r.Sheets);
        Assert.Equal("Group A", s.Title);
        Assert.True(s.HasFocus);
        Assert.Equal((0.5, 12.0, -3.0), (s.Zoom, s.ScrollX, s.ScrollY));
        Assert.Equal((0.1, 0.2, 0.3, 0.2), (s.Ref1X, s.Ref1Y, s.Ref2X, s.Ref2Y));
        Assert.Equal((25.0, 100.0, 6.5, 1.0, 0.3), (s.RefDistanceMm, s.ShootDistanceM, s.PointSize, s.StatisticSize, s.DarkenImageAlpha));
        Assert.True(s.ShowQuickHelp);
        Assert.Equal(("target.png", "png", 1, 1), (s.Picture!.Name, s.Picture.Type, s.Picture.Width, s.Picture.Height));
        Assert.Equal(0x89, s.Picture.Data[0]);
        Assert.Equal(70, s.Picture.Data.Length);

        var g = Assert.Single(s.Groups);
        Assert.Equal(("Group 1", "#00ff00", "#000000"), (g.Name, g.Color, g.ForeColor));
        Assert.True(g.Expanded && !g.ExpandedNotes && !g.ExpandedOptions && g.ShowInReport);
        Assert.True(g.ShowPoa && g.ShowSd1 && !g.ShowSd2 && g.ShowSd3 && g.ShowEs && g.ShowStatsText);
        Assert.True(!g.ShowOscillationTendency && g.ShowFlyerTendency && g.ShowSizeRect && !g.ShowPointCaption);
        Assert.Equal((0.6, 0.1), (g.StatsTextLeft, g.StatsTextTop));
        Assert.Equal(3, g.Points.Count);
        Assert.Equal((0.41, 0.52, false, "10X", "#00ff00", false, "1"),
            (g.Points[0].X, g.Points[0].Y, g.Points[0].Flyer, g.Points[0].Score, g.Points[0].ForeColor, g.Points[0].PointOfAim, g.Points[0].Caption));
        Assert.True(g.Points[1].Flyer);
        Assert.True(g.Points[2].PointOfAim);
        Assert.Same(g.Points[2], g.Poa);
        var n = Assert.Single(g.Notes);
        Assert.Equal((0.1, 0.8, 0.2, 0.1), (n.X, n.Y, n.W, n.H));
        Assert.Equal("ES ~~Group.ES~~\r\nline 2", n.Text);
        Assert.Equal((1, "#ffffff", "#ffffff", "#3c53bf", 12.0, "System", 0.8),
            (n.Border, n.BorderColor, n.ForeColor, n.BackColor, n.TextSize, n.TextFont, n.Alpha));
    }

    [Fact]
    public void Write_GrtSchema_TagsAttributesAndEncoding()
    {
        var s = ShotGroupFile.Load(Write("a.shotgroup", GrtSample)).Sheets[0];
        var path = Path.Combine(_dir, "b.shotgroup");
        ShotGroupFile.Save(path, [s]);
        var text = File.ReadAllText(path);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>", text);
        var x = XDocument.Parse(text);
        var e = x.Root!.Element("InnerBallistikInput")!.Element("appendix")!.Element("shotgroup")!;
        Assert.Equal("GordonsReloadingTool", x.Root.Name.LocalName);
        Assert.Equal(["index", "hasfocus", "title", "zoom", "scrollPositionX", "scrollPositionY", "refPoint1X", "refPoint1Y",
            "refPoint2X", "refPoint2Y", "refDistance", "shootDistance", "pointSize", "statisticSize", "darkenImageAlpha", "showQuickHelp"],
            e.Attributes().Select(a => a.Name.LocalName));
        Assert.Equal("Group%20A", e.Attribute("title")!.Value);
        Assert.Equal("0.3", e.Attribute("darkenImageAlpha")!.Value);
        Assert.Equal("true", e.Attribute("showQuickHelp")!.Value);
        Assert.Equal(["picture", "group"], e.Elements().Select(c => c.Name.LocalName));
        var g = e.Element("group")!;
        Assert.Equal("Group%201", g.Attribute("name")!.Value);
        Assert.Equal("false", g.Attribute("showSD2")!.Value);
        Assert.Equal(["point", "point", "point", "note"], g.Elements().Select(c => c.Name.LocalName));
        Assert.Equal("ES%20~~Group.ES~~%0D%0Aline%202", g.Element("note")!.Attribute("text")!.Value);
        Assert.Equal("true", g.Elements("point").ElementAt(2).Attribute("PointOfAim")!.Value);
        Assert.Equal("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==",
            e.Element("picture")!.Attribute("data")!.Value);
    }

    [Fact]
    public void RoundTrip_SameFileAgain()
    {
        var a = Path.Combine(_dir, "a.shotgroup");
        var b = Path.Combine(_dir, "b.shotgroup");
        ShotGroupFile.Save(a, ShotGroupFile.Load(Write("src.shotgroup", GrtSample)).Sheets);
        ShotGroupFile.Save(b, ShotGroupFile.Load(a).Sheets);
        Assert.Equal(File.ReadAllText(a), File.ReadAllText(b));
    }

    [Fact]
    public void Numbers_InvariantAndFull()
    {
        var s = new ShotGroupSheet("t") { ShootDistanceM = 91.44, RefDistanceMm = 1.0 / 3, Zoom = 1 };
        var e = ShotGroupFile.Element(s, 0);
        Assert.Equal("91.44", e.Attribute("shootDistance")!.Value);
        Assert.Equal("0.333333333333333", e.Attribute("refDistance")!.Value);
        Assert.Equal("0", e.Attribute("scrollPositionX")!.Value);
        Assert.Null(e.Element("picture"));
    }

    [Fact]
    public void Several_EveryShotgroupNodeRead_AllWritten()
    {
        var path = Path.Combine(_dir, "two.shotgroup");
        ShotGroupFile.Save(path, [new ShotGroupSheet("one"), new ShotGroupSheet("two")]);
        var r = ShotGroupFile.Load(path);
        Assert.Equal(["one", "two"], r.Sheets.Select(s => s.Title));
        Assert.Equal(["0", "1"], XDocument.Load(path).Descendants("shotgroup").Select(e => e.Attribute("index")!.Value));
    }

    [Theory]
    [InlineData("not xml at all")]
    [InlineData("<GordonsReloadingTool><InnerBallistikInput><appendix /></InnerBallistikInput></GordonsReloadingTool>")]
    [InlineData("")]
    public void Load_BadFile_ErrorNoThrow(string text)
    {
        var r = ShotGroupFile.Load(Write("bad.shotgroup", text));
        Assert.NotNull(r.Error);
        Assert.Empty(r.Sheets);
    }

    [Fact]
    public void Load_Missing_ErrorNoThrow()
    {
        var r = ShotGroupFile.Load(Path.Combine(_dir, "nope.shotgroup"));
        Assert.NotNull(r.Error);
    }

    /// <summary>Bad values fall back to their defaults; bad picture data drops the picture, not the file.</summary>
    [Fact]
    public void Load_BadValues_Defaults()
    {
        var r = ShotGroupFile.Load(Write("v.shotgroup", """
            <GordonsReloadingTool><InnerBallistikInput><appendix>
            <shotgroup title="t" shootDistance="abc" refDistance="5">
            <picture name="p" type="png" width="1" height="1" data="***" />
            <group name="g"><point x="0.5" y="zz" /></group>
            </shotgroup></appendix></InnerBallistikInput></GordonsReloadingTool>
            """));
        Assert.Null(r.Error);
        var s = r.Sheets[0];
        Assert.Equal(100, s.ShootDistanceM);
        Assert.Equal(5, s.RefDistanceMm);
        Assert.Null(s.Picture);
        Assert.Equal((0.5, 0.0), (s.Groups[0].Points[0].X, s.Groups[0].Points[0].Y));
    }

    [Fact]
    public void Load_HugePictureSize_IsClamped()
    {
        var r = ShotGroupFile.Load(Write("h.shotgroup", """
            <GordonsReloadingTool><InnerBallistikInput><appendix>
            <shotgroup title="t"><picture name="p" type="png" width="1e300" height="-7" data="AA==" /></shotgroup>
            </appendix></InnerBallistikInput></GordonsReloadingTool>
            """));
        Assert.Equal((65535, 0), (r.Sheets[0].Picture!.Width, r.Sheets[0].Picture!.Height));
    }

    [Fact]
    public void Element_EditsOfTheSamePicture_ShareOneBase64String()
    {
        var sheet = new ShotGroupSheet("t") { Picture = new("p.jpg", "jpg", 2, 2, new byte[3000]) };
        var a = ShotGroupFile.Element(sheet, 0);
        var b = ShotGroupFile.Element(sheet with { Zoom = 2 }, 0);
        Assert.Same(a.Element("picture")!.Attribute("data")!.Value, b.Element("picture")!.Attribute("data")!.Value);

        // A sheet read back from its element (undo, reopen) shares the string too.
        var read = ShotGroupFile.Sheet(a);
        Assert.Same(a.Element("picture")!.Attribute("data")!.Value,
            ShotGroupFile.Element(read, 0).Element("picture")!.Attribute("data")!.Value);
    }

    [Fact]
    public void Save_ReplacesTheFile_NeverRewritesItInPlace()
    {
        var path = Path.Combine(_dir, "keep.shotgroup");
        ShotGroupFile.Save(path, [new ShotGroupSheet("old")]);
        Atomic.AssertReplaced(path, () => ShotGroupFile.Save(path, [new ShotGroupSheet("one"), new ShotGroupSheet("two")]));
        Assert.Equal(["one", "two"], ShotGroupFile.Load(path).Sheets.Select(s => s.Title));
    }

    [Fact]
    public void Text_UsesOnlyLineFeeds() =>
        Assert.DoesNotContain('\r', ShotGroupFile.Text([new ShotGroupSheet("a"), new ShotGroupSheet("b")]));

    /// <summary>Each &lt;group&gt; carries its own reference; the sheet's attributes are the first group's.</summary>
    [Fact]
    public void GroupReference_RoundTrip_SheetFromFirstGroup()
    {
        ShotReference r1 = new(0.1, 0.2, 0.3, 0.2, 25), r2 = new(0.4, 0.5, 0.6, 0.5, 10);
        var s = new ShotGroupSheet("t")
        {
            Ref1X = 0.9, RefDistanceMm = 99,
            Groups = [new ShotGroup("a") { Reference = r1 }, new ShotGroup("b") { Reference = r2 }],
        };
        var e = ShotGroupFile.Element(s, 0);
        Assert.Equal(("0.1", "25"), (e.Attribute("refPoint1X")!.Value, e.Attribute("refDistance")!.Value));
        var g = e.Elements("group").ToList();
        Assert.Equal(("0.4", "0.5", "0.6", "0.5", "10"), (g[1].Attribute("refPoint1X")!.Value, g[1].Attribute("refPoint1Y")!.Value,
            g[1].Attribute("refPoint2X")!.Value, g[1].Attribute("refPoint2Y")!.Value, g[1].Attribute("refDistance")!.Value));
        var back = ShotGroupFile.Sheet(e);
        Assert.Equal([r1, r2], back.Groups.Select(x => x.Reference));
        Assert.Equal(r1, back.Reference);
    }

    /// <summary>A group's own stats box size is written on its &lt;group&gt; and read back; a group without one (as in
    /// a Gordon's file) takes the sheet's.</summary>
    [Fact]
    public void GroupStatisticSize_RoundTrip_ElseTheSheets()
    {
        var s = new ShotGroupSheet("t") { StatisticSize = 1.5, Groups = [new ShotGroup("a"), new ShotGroup("b") { StatisticSize = 3 }] };
        var e = ShotGroupFile.Element(s, 0);
        var g = e.Elements("group").ToList();
        Assert.Null(g[0].Attribute("statisticSize"));
        Assert.Equal("3", g[1].Attribute("statisticSize")!.Value);
        var back = ShotGroupFile.Sheet(e);
        Assert.Equal([null, 3.0], back.Groups.Select(x => x.StatisticSize));
        Assert.Equal([1.5, 3.0], back.Groups.Select(back.StatisticSizeOf));
        var grt = ShotGroupFile.Load(Write("a.shotgroup", GrtSample)).Sheets[0];
        Assert.All(grt.Groups, x => Assert.Null(x.StatisticSize));
    }

    /// <summary>A GRT file has one reference per sheet: every group takes it.</summary>
    [Fact]
    public void GroupReference_GrtFile_EveryGroupTakesTheSheets()
    {
        var s = ShotGroupFile.Load(Write("a.shotgroup", GrtSample)).Sheets[0];
        Assert.NotEmpty(s.Groups);
        Assert.All(s.Groups, g => Assert.Equal(new ShotReference(0.1, 0.2, 0.3, 0.2, 25), g.Reference));
    }

    /// <summary>A Shot group tab's kept view (zoom, scroll, GMP's field size) is written and read back; a fitted view
    /// takes the field size out, so the tab opens fitted, as a Gordon's file without one does.</summary>
    [Fact]
    public void TheKeptView_RoundTrips_AndFittedTakesItOut()
    {
        var e = ShotGroupFile.Element(new ShotGroupSheet("G"), 1);
        Assert.Null(ShotGroupFile.Sheet(e).ViewWidth);
        Assert.True(ShotGroupFile.SetView(e, (2.5, 120.25, 40, 800, 600)));
        Assert.False(ShotGroupFile.SetView(e, (2.5, 120.25, 40, 800, 600)));   // nothing new
        var s = ShotGroupFile.Sheet(e);
        Assert.Equal((2.5, 120.25, 40.0, 800.0, 600.0), (s.Zoom, s.ScrollX, s.ScrollY, s.ViewWidth!.Value, s.ViewHeight!.Value));
        var again = ShotGroupFile.Sheet(ShotGroupFile.Element(s, 1));
        Assert.Equal((800.0, 600.0), (again.ViewWidth!.Value, again.ViewHeight!.Value));

        Assert.True(ShotGroupFile.SetView(e, null));
        Assert.Null(ShotGroupFile.Sheet(e).ViewWidth);
        Assert.Null(e.Attribute("viewHeight"));
    }
}
