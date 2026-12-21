// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>LabRadar V-columns: menu, menuvalue, V&lt;n&gt; shot attributes, tracks.</summary>
public class MeasurementColumnsTests
{
    const string Group = """
        <Measurement index="1" title="M">
          <charge name="Series 1" value="0" menu="V0;V20;V50" menuvalue="V20" menuunit="yard">
            <shot name="Shot0001" velocity="800" V0="800" V20="790.5" v50="780" KE0="9" />
            <shot name="Shot0002" velocity="810" V0="810" />
            <shot name="Shot0003" velocity="820" V0="820" V20="810.5" excludefromsummary="true">
              <track time="0" velo="820" dist="0" /><track time="1.25" velo="815" dist="1.02" />
            </shot>
          </charge>
          <charge name="Plain" value="0.003"><shot name="" velocity="700" /></charge>
        </Measurement>
        """;

    static MeasurementTab Tab(string xml = Group) => Assert.IsType<MeasurementTab>(LoadAppendix.Parse(XElement.Parse(xml)));

    static Charge Series(string attrs, string shots = """<shot velocity="800" V0="800" V20="790" />""") =>
        Tab($"""<Measurement index="1" title="M"><charge name="c" {attrs}>{shots}</charge></Measurement>""").Charges[0];

    [Fact]
    public void Parse_MenuAndColumns()
    {
        var c = Tab().Charges[0];
        Assert.Equal(["V0", "V20", "V50"], c.Menu);
        Assert.Equal("V20", c.MenuValue);
        Assert.Equal("yard", c.MenuUnit);
        var s = c.Shots[0];
        Assert.Equal(800, s.VelocityMs);
        Assert.Equal(new Dictionary<string, double> { ["V0"] = 800, ["V20"] = 790.5, ["V50"] = 780 }, s.Values);   // KE0 is not a V column
    }

    [Fact]
    public void Parse_PlainCharge_HasNoMenu()
    {
        var c = Tab().Charges[1];
        Assert.Empty(c.Menu);
        Assert.Equal(("", ""), (c.MenuValue, c.MenuUnit));
        Assert.Empty(c.Shots[0].Values);
        Assert.Empty(c.Shots[0].Track);
    }

    [Fact]
    public void Parse_Tracks()
    {
        Assert.Equal([new TrackPoint(0, 820, 0), new TrackPoint(1.25, 815, 1.02)], Tab().Charges[0].Shots[2].Track);
        Assert.Empty(Tab().Charges[0].Shots[0].Track);
    }

    [Fact]
    public void Parse_TrackNotANumber_TabIsUnknown() =>
        Assert.IsType<UnknownTab>(LoadAppendix.Parse(XElement.Parse(
            """<Measurement index="1" title="M"><charge name="c"><shot velocity="1"><track time="x" velo="1" dist="1" /></shot></charge></Measurement>""")));

    [Fact]
    public void Parse_EmptyMenuValue_IsTheFirstColumn() => Assert.Equal("V0", Series("""menu="V0;V20" menuvalue="" """).MenuValue);

    [Fact]
    public void Parse_PlainChargesMenuValue_IsNotAColumn() =>
        Assert.Equal(("", 0), (Series("""menu="m" menuvalue="40" menuunit="grain" """).MenuValue, Series("""menu="m" menuvalue="40" """).Menu.Count));

    [Fact]
    public void Parse_LegacyValueMenu_OverridesMenu() =>
        Assert.Equal(["V0", "V30"], Series("""menu="V0;V20" valuemenu="V0;V30" menuvalue="V0" """).Menu);

    [Fact]
    public void Parse_EmptyValueMenu_KeepsMenu() =>
        Assert.Equal(["V0", "V20"], Series("""menu="V0;V20" valuemenu="" menuvalue="V0" """).Menu);

    [Fact]
    public void Parse_V_IsReadAsV0()
    {
        var c = Series("""menu="V;V20" menuvalue="V" """);
        Assert.Equal(["V0", "V20"], c.Menu);
        Assert.Equal("V0", c.MenuValue);
    }

    [Fact]
    public void Velocity_FollowsTheChosenColumn()
    {
        var c = Tab().Charges[0];
        Assert.Equal([790.5, null, 810.5], c.Shots.Select(c.Velocity));
    }

    [Fact]
    public void Velocity_PlainCharge_IsTheShotsVelocity()
    {
        var c = Tab().Charges[1];
        Assert.Equal(700, c.Velocity(c.Shots[0]));
    }

    [Fact]
    public void Velocity_V0WithoutAttribute_IsTheShotsVelocity()
    {
        var c = Series("""menu="V0;V20" menuvalue="V0" """, """<shot velocity="801" />""");
        Assert.Equal(801, c.Velocity(c.Shots[0]));
    }

    [Fact]
    public void ShotsInUse_HaveTheColumnsVelocity_MissingIsZero() =>
        Assert.Equal([790.5, 0, 810.5], Tab().Charges[0].ShotsInUse.Select(s => s.VelocityMs));

    [Fact]
    public void Stats_FollowTheColumn_AShotWithoutItIsLeftOut()
    {
        var tab = Tab(Group.Replace(" excludefromsummary=\"true\"", ""));
        var st = ChargeStats.For(tab.Charges[0], null)!;
        Assert.Equal((800.5, 790.5, 810.5), (st.Velocity.Avg, st.Velocity.Min, st.Velocity.Max));
    }

    [Fact]
    public void Stats_DeltaUsesThePreviousChargesColumn()
    {
        var tab = Tab();
        var st = ChargeStats.For(tab.Charges[1], tab.Charges[0])!;
        Assert.Equal(700 - 790.5, st.Velocity.Delta, 6);
    }

    [Fact]
    public void Stats_NoShotHasTheColumn_VelocityIsZero()
    {
        var st = ChargeStats.For(Series("""menu="V0;V90" menuvalue="V90" """), null)!;
        Assert.Equal((0.0, (double?)null, 0.0), (st.Velocity.Avg, st.Velocity.Sd, st.Velocity.Es));
    }

    [Fact]
    public void Edit_SetMenuValue()
    {
        var tab = MeasurementEdit.SetMenuValue(XElement.Parse(Group), 0, "V50");
        Assert.Equal("V50", Tab(tab.ToString()).Charges[0].MenuValue);
    }

    [Fact]
    public void Edit_SetShotColumn_WritesThatColumn()
    {
        var tab = Tab(MeasurementEdit.SetShotColumn(XElement.Parse(Group), 0, 1, "V20", 805).ToString());
        Assert.Equal(805, tab.Charges[0].Shots[1].Values["V20"]);
        Assert.Equal(810, tab.Charges[0].Shots[1].VelocityMs);
    }

    [Fact]
    public void Edit_SetShotColumn_SpellingAsStored()
    {
        var tab = MeasurementEdit.SetShotColumn(XElement.Parse(Group), 0, 0, "V50", 777);
        var shot = tab.Elements("charge").First().Elements("shot").First();
        Assert.Equal("777", (string?)shot.Attribute("v50"));
        Assert.Null(shot.Attribute("V50"));
    }

    [Fact]
    public void Edit_SetShotColumnV0_AlsoSetsVelocity()
    {
        var shot = Tab(MeasurementEdit.SetShotColumn(XElement.Parse(Group), 0, 0, "V0", 799).ToString()).Charges[0].Shots[0];
        Assert.Equal((799.0, 799.0), (shot.VelocityMs, shot.Values["V0"]));
    }

    [Theory]
    [InlineData("time", 2.5, 2.5, 815, 1.02)]
    [InlineData("velo", 812, 1.25, 812, 1.02)]
    [InlineData("dist", 1.5, 1.25, 815, 1.5)]
    public void Edit_SetTrack(string field, double value, double time, double velo, double dist)
    {
        var tab = Tab(MeasurementEdit.SetTrack(XElement.Parse(Group), 0, 2, 1, field, value).ToString());
        Assert.Equal(new TrackPoint(time, velo, dist), tab.Charges[0].Shots[2].Track[1]);
    }

    [Fact]
    public void Edit_SetTrack_OutOfRange_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.SetTrack(XElement.Parse(Group), 0, 2, 2, "time", 1));
    [Fact]
    public void HasTrack_AnyShotWithTrackPoints() =>
        Assert.Equal((true, false), (Tab().Charges[0].HasTrack, Tab().Charges[1].HasTrack));

    [Theory]
    [InlineData("", true)]
    [InlineData("not json", true)]
    [InlineData("[1]", true)]
    [InlineData("{}", true)]
    [InlineData("%7B%22ShowTrackingDiagram%22%3Afalse%7D", false)]
    [InlineData("%7B%22ShowTrackingDiagram%22%3Atrue%7D", true)]
    [InlineData("%7B%22ShowTrackingDiagram%22%3A%22x%22%7D", true)]
    public void Parse_ShowTrackingDiagram_MissingOrBadIsTrue(string options, bool shown) =>
        Assert.Equal(shown, Series($"""sourceoptions="{options}" """).ShowTrackingDiagram);

    [Fact]
    public void Parse_NoSourceOptions_ShowsTheDiagram() => Assert.True(Series("").ShowTrackingDiagram);

    [Fact]
    public void Edit_SetSourceOption_KeepsOtherKeys()
    {
        var xml = Group.Replace("menuunit=\"yard\"", "menuunit=\"yard\" sourceoptions=\"%7B%22ShowShots%22%3Atrue%2C%22X%22%3A1.50%7D\"");
        var tab = MeasurementEdit.SetSourceOption(XElement.Parse(xml), 0, "ShowTrackingDiagram", false);
        Assert.False(Tab(tab.ToString()).Charges[0].ShowTrackingDiagram);
        var stored = Uri.UnescapeDataString((string)tab.Elements("charge").First().Attribute("sourceoptions")!);
        Assert.Equal("""{"ShowShots":true,"X":1.50,"ShowTrackingDiagram":false}""", stored);
        var back = MeasurementEdit.SetSourceOption(tab, 0, "ShowTrackingDiagram", true);
        Assert.True(Tab(back.ToString()).Charges[0].ShowTrackingDiagram);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    public void Edit_SetSourceOption_BadOrMissingStartsANewObject(string options)
    {
        var xml = Group.Replace("menuunit=\"yard\"", $"menuunit=\"yard\" sourceoptions=\"{options}\"");
        var tab = MeasurementEdit.SetSourceOption(XElement.Parse(xml), 0, "ShowTrackingDiagram", false);
        Assert.Equal("""{"ShowTrackingDiagram":false}""",
            Uri.UnescapeDataString((string)tab.Elements("charge").First().Attribute("sourceoptions")!));
    }

    [Fact]
    public void Edit_SetSourceOption_OutOfRange_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.SetSourceOption(XElement.Parse(Group), 5, "k", true));
}
