// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Xunit;

namespace Grt.Core.Tests;

public class GunDataTests
{
    static LoadDocument Load()
    {
        var d = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
        d.Set("gun", "GunName", "My Rifle");
        d.ReplaceSection(new XElement("caliberfile",
            new XElement("var", new XAttribute("name", "name"), new XAttribute("value", "30-06%20Test"))));
        return d;
    }

    static XElement? Section(XDocument x, string name) => x.Root!.Element("InnerBallistikInput")!.Element(name);

    [SampleFact]
    public void FromLoad_CarriesCaliberCaliberfileAndGun_Only()
    {
        var load = Load();
        var x = XDocument.Parse(GunData.FromLoad(load, "Range Gun"));

        Assert.NotNull(Section(x, "caliber"));
        Assert.NotNull(Section(x, "caliberfile"));
        Assert.NotNull(Section(x, "gun"));
        Assert.NotNull(Section(x, "title"));
        Assert.Equal("CurveFocusIdx", (string?)Section(x, "config")!.Attribute("name"));
        Assert.Null(Section(x, "projectile"));
        Assert.Null(Section(x, "propellant"));
        var gun = GunData.Read(x.ToString())!;
        Assert.Equal("Range Gun", gun.Name);
        Assert.Equal(load.Get("caliber", "oal"), gun.Data.Get("caliber", "oal"));
        Assert.Equal(load.Get("gun", "xe"), gun.Data.Get("gun", "xe"));
        Assert.Equal("My Rifle", load.Get("gun", "GunName"));   // the load is not renamed
    }

    /// <summary>Barrel round count and tuner setting belong to the load, not the gun: the gun database leaves them out.</summary>
    [SampleFact]
    public void FromLoad_LeavesOutRoundCountAndTuner()
    {
        var load = Load();
        load.Set("gun", "roundcount", "1250", "", "integer");
        load.Set("gun", "tuner", "Tuner 3, +2 clicks");
        var gun = GunData.Read(GunData.FromLoad(load, "Range Gun"))!;
        Assert.Null(gun.Data.Get("gun", "roundcount"));
        Assert.Null(gun.Data.Get("gun", "tuner"));
        Assert.Equal(load.Get("gun", "xe"), gun.Data.Get("gun", "xe"));
        Assert.Equal("1250", load.Get("gun", "roundcount"));   // the load keeps them
    }

    [SampleFact]
    public void FromLoad_StartsWithGrtsDeclaration() =>
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?><GordonsReloadingTool",
            GunData.FromLoad(Load(), "x"));

    [SampleFact]
    public void FromLoad_KeepsBaseSections_AndDropsCaliberfileTheLoadLacks()
    {
        var baseDoc = XDocument.Parse(GunData.FromLoad(Load(), "Old"));
        baseDoc.Root!.Element("InnerBallistikInput")!.Add(new XElement("leakage",
            new XElement("input", new XAttribute("name", "gap"), new XAttribute("value", "0.1"))));
        var noFile = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
        noFile.Xml.Root!.Element("InnerBallistikInput")!.Element("caliberfile")?.Remove();   // the sample has one; this load must not

        var x = XDocument.Parse(GunData.FromLoad(noFile, "New", baseDoc.ToString()));

        Assert.Equal("0.1", (string?)Section(x, "leakage")!.Element("input")!.Attribute("value"));
        Assert.Null(Section(x, "caliberfile"));
        Assert.Equal("New", GunData.Read(x.ToString())!.Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not xml")]
    [InlineData("<GordonsReloadingTool/>")]
    public void Read_BadData_IsNull(string data) => Assert.Null(GunData.Read(data));

    [SampleFact]
    public void ApplyTo_SetsCaliberCaliberfileAndGunFields_Only()
    {
        var gunLoad = Load();
        gunLoad.Set("caliber", "oal", "71.5");
        gunLoad.Set("caliber", "CaliberName", "Other Cal");
        gunLoad.Set("gun", "xe", "610");
        gunLoad.Set("gun", "twistlen", "254");
        gunLoad.Set("gun", "mgun", "4.2");
        gunLoad.Set("gun", "gjump", "9.9");
        gunLoad.ReplaceSection(new XElement("caliberfile", new XElement("var", new XAttribute("name", "name"), new XAttribute("value", "Other"))));
        var gun = GunData.Read(GunData.FromLoad(gunLoad, "G"))!;

        var load = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
        var before = load.Snapshot();
        GunData.ApplyTo(gun, load);

        Assert.Equal("71.5", load.Get("caliber", "oal"));
        Assert.Equal("Other Cal", load.Get("caliber", "CaliberName"));
        Assert.Equal("G", load.Get("gun", "GunName"));
        Assert.Equal("610", load.Get("gun", "xe"));
        Assert.Equal("254", load.Get("gun", "twistlen"));
        Assert.Equal("4.2", load.Get("gun", "mgun"));
        Assert.Equal("Other", (string?)load.Xml.Root!.Element("InnerBallistikInput")!.Element("caliberfile")!.Element("var")!.Attribute("value"));
        Assert.Equal(new LoadDocument(before).Get("gun", "gjump"), load.Get("gun", "gjump"));
        Assert.NotEqual("9.9", load.Get("gun", "gjump"));
        Assert.True(XNode.DeepEquals(Section(before, "projectile"), Section(load.Snapshot(), "projectile")));
        Assert.True(XNode.DeepEquals(Section(before, "propellant"), Section(load.Snapshot(), "propellant")));
        Assert.True(load.Changed);
    }

    [SampleFact]
    public void ApplyTo_ThenMatches()
    {
        var gun = GunData.Read(GunData.FromLoad(Load(), "G"))!;
        var load = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
        Assert.False(GunData.Matches(gun, load));
        GunData.ApplyTo(gun, load);
        Assert.True(GunData.Matches(gun, load));
    }

    [SampleFact]
    public void Matches_FalseWhenNameOrOneValueDiffers()
    {
        var load = Load();
        var gun = GunData.Read(GunData.FromLoad(load, "My Rifle"))!;
        Assert.True(GunData.Matches(gun, load));

        load.Set("gun", "twistlen", "999");
        Assert.False(GunData.Matches(gun, load));

        var renamed = Load();
        renamed.Set("gun", "GunName", "Another");
        Assert.False(GunData.Matches(gun, renamed));

        var otherFile = Load();
        otherFile.ReplaceSection(new XElement("caliberfile", new XElement("var", new XAttribute("name", "name"), new XAttribute("value", "x"))));
        Assert.False(GunData.Matches(gun, otherFile));
    }

    [SampleFact]
    public void Matches_ComparesNumbersAsGrtReadsThem()
    {
        var load = Load();
        load.Set("gun", "xe", "650");
        var gun = GunData.Read(GunData.FromLoad(load, "My Rifle"))!;
        load.Set("gun", "xe", "650.0");
        Assert.True(GunData.Matches(gun, load));
    }

    [SampleFact]
    public void Matches_ValueMissingOnBoth_IsEqual()
    {
        var load = Load();
        load.Xml.Root!.Element("InnerBallistikInput")!.Element("gun")!.Elements("input")
            .Where(i => (string?)i.Attribute("name") == "mgun").Remove();
        Assert.Null(load.Get("gun", "mgun"));
        var gun = GunData.Read(GunData.FromLoad(load, "My Rifle"))!;
        Assert.Null(gun.Data.Get("gun", "mgun"));
        Assert.True(GunData.Matches(gun, load));
    }
    [SampleFact]
    public void ApplyTo_GunLackingWeightTwistCaliberInputAndCaliberfile_ThenMatches()
    {
        var gunLoad = Load();
        var inputs = gunLoad.Xml.Root!.Element("InnerBallistikInput")!;
        inputs.Element("gun")!.Elements("input").Where(i => (string?)i.Attribute("name") is "mgun" or "twistlen").Remove();
        inputs.Element("caliber")!.Elements("input").Where(i => (string?)i.Attribute("name") == "oal").Remove();
        inputs.Element("caliberfile")!.Remove();
        var gun = GunData.Read(GunData.FromLoad(gunLoad, "G"))!;
        Assert.Null(gun.Data.Get("gun", "mgun"));
        Assert.Null(gun.Data.Get("caliber", "oal"));

        var load = Load();   // keeps its gun weight, twist, oal and caliberfile
        load.Set("gun", "mgun", "7.257");
        load.Set("gun", "twistlen", "203");
        GunData.ApplyTo(gun, load);

        Assert.Equal("7.257", load.Get("gun", "mgun"));
        Assert.NotNull(load.Xml.Root!.Element("InnerBallistikInput")!.Element("caliberfile"));
        Assert.True(GunData.Matches(gun, load));
    }

    static GunSettings GunWithPs(string ps)
    {
        var gunLoad = Load();
        gunLoad.Set("caliber", "ps", ps, "bar", "decimal");
        return GunData.Read(GunData.FromLoad(gunLoad, "G"))!;
    }

    /// <summary>Gordon's Reloading Tool's gun pick (SetValuesFromGun) never sets the initial pressure: a gun's ps,
    /// 0 included (a gun with ps 0 ran the load at 0 bar), is neither carried to the load nor compared.</summary>
    [SampleTheory]
    [InlineData("0")]
    [InlineData("")]
    [InlineData("300")]
    public void ApplyTo_NeverSetsTheInitialPressure_ThenMatches(string ps)
    {
        var gun = GunWithPs(ps);
        var load = Load30();
        double before = load.GetNumber("caliber", "ps"), gpressure = load.GetNumber("projectile", "gpressure");
        Assert.True(before > 0);
        GunData.ApplyTo(gun, load);
        Assert.Equal(before, load.GetNumber("caliber", "ps"));
        Assert.Equal(gpressure, load.GetNumber("projectile", "gpressure"));
        Assert.True(GunData.Matches(gun, load));
    }

    [SampleFact]
    public void ApplyTo_IsOneUndoStep_RestoringTheLoadExactly()
    {
        var gun = GunData.Read(GunData.FromLoad(Load(), "G"))!;
        var load = new LoadDocument(XDocument.Load(Repo.Load("000 30-06")));
        var before = load.Snapshot();
        GunData.ApplyTo(gun, load);
        Assert.False(XNode.DeepEquals(before, load.Snapshot()));
        load.Undo();
        Assert.False(load.CanUndo);
        Assert.True(XNode.DeepEquals(before, load.Snapshot()));   // element order too: GRT interleaves <config>
    }

    static XElement Leaks(string pos = "300") => XElement.Parse(
        $"""<leakagegroup><leakage><var name="type" value="1" unit="" type="number" descr="" /><var name="position" value="{pos}" unit="mm" type="decimal" descr="" /><var name="width" value="2" unit="mm" type="decimal" descr="" /></leakage></leakagegroup>""");

    static LoadDocument Load30() => new(XDocument.Load(Repo.Load("000 30-06")));

    static GunSettings GunFrom(LoadDocument load) => GunData.Read(GunData.FromLoad(load, "G"))!;

    static XElement? Group(XDocument x) => Section(x, "gun")!.Element("leakagegroup");

    [SampleFact]
    public void FromLoad_CarriesTheLoadsLeakage()
    {
        var load = Load30();
        load.SetElement("gun", Leaks());
        Assert.True(XNode.DeepEquals(Leaks(), Group(GunFrom(load).Data.Snapshot())));
    }

    [SampleFact]
    public void FromLoad_LoadWithoutLeakage_DropsTheGunsOld()
    {
        var withLeak = Load30();
        withLeak.SetElement("gun", Leaks());
        var old = GunData.FromLoad(withLeak, "G");
        Assert.NotNull(Group(XDocument.Parse(old)));
        var x = XDocument.Parse(GunData.FromLoad(Load30(), "G", old));
        Assert.Null(Group(x));
    }

    [SampleFact]
    public void ApplyTo_AddsTheGunsLeakage_ThenMatches()
    {
        var src = Load30();
        src.SetElement("gun", Leaks());
        var gun = GunFrom(src);
        var load = Load30();
        Assert.False(GunData.Matches(gun, load));
        GunData.ApplyTo(gun, load);
        Assert.True(XNode.DeepEquals(Leaks(), Group(load.Snapshot())));
        Assert.True(GunData.Matches(gun, load));
    }

    [SampleFact]
    public void ApplyTo_ReplacesADifferentGroup()
    {
        var src = Load30();
        src.SetElement("gun", Leaks());
        var load = Load30();
        load.SetElement("gun", Leaks("400"));
        GunData.ApplyTo(GunFrom(src), load);
        Assert.True(XNode.DeepEquals(Leaks(), Group(load.Snapshot())));
    }

    [SampleFact]
    public void ApplyTo_GunWithoutLeakage_RemovesTheLoadsGroup()
    {
        var gun = GunFrom(Load30());
        var load = Load30();
        load.SetElement("gun", Leaks());
        Assert.False(GunData.Matches(gun, load));
        GunData.ApplyTo(gun, load);
        Assert.Null(Group(load.Snapshot()));
        Assert.True(GunData.Matches(gun, load));
    }

    [SampleFact]
    public void Matches_ALoadOpenedFromFile_ItsOwnGun()
    {
        var load = GrtLoadFile.Open(Repo.Load("031"));   // whitespace kept: the group is indented in the file
        var gun = GunData.Read(GunData.FromLoad(load, load.Get("gun", "GunName") ?? ""))!;
        Assert.True(GunData.Matches(gun, load));
    }

    [SampleFact]
    public void Matches_ADifferentLeak_IsNotTheGun()
    {
        var src = Load30();
        src.SetElement("gun", Leaks());
        var load = Load30();
        load.SetElement("gun", Leaks("400"));
        Assert.False(GunData.Matches(GunFrom(src), load));
    }

    [SampleFact]
    public void ApplyTo_Undo_RestoresNoGroup()
    {
        var src = Load30();
        src.SetElement("gun", Leaks());
        var load = Load30();
        GunData.ApplyTo(GunFrom(src), load);
        load.Undo();
        Assert.Null(Group(load.Snapshot()));
    }
}
