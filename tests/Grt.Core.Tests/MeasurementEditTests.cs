// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

public class MeasurementEditTests
{
    static readonly XElement Tab = MeasurementFixture.Tab();

    static XElement C(XElement t, int c) => t.Elements("charge").ElementAt(c);
    static XElement S(XElement t, int c, int s) => C(t, c).Elements("shot").ElementAt(s);
    static string? A(XElement e, string name) => (string?)e.Attribute(name);
    static IEnumerable<string> Names(XElement t) => t.Elements().Select(e => e.Name.LocalName + ":" + A(e, "name"));

    // The edit changed only this attribute: putting the old value back gives the fixture again, and the input is untouched.
    static void OnlyChanged(XElement edited, Func<XElement, XElement> target, string attribute)
    {
        var before = MeasurementFixture.Tab();
        Assert.True(XNode.DeepEquals(before, Tab), "the input changed");
        var e = new XElement(edited);
        target(e).SetAttributeValue(attribute, A(target(before), attribute));
        Assert.True(XNode.DeepEquals(before, e), e.ToString());
    }

    [Fact]
    public void SetChargeName_EscapesAndChangesOnlyTheName()
    {
        var e = MeasurementEdit.SetChargeName(Tab, 0, "50% load");
        Assert.Equal("50%25%20load", A(C(e, 0), "name"));
        Assert.Equal("50% load", ((MeasurementTab)LoadAppendix.Parse(e)).Charges[0].Name);
        OnlyChanged(e, t => C(t, 0), "name");
    }

    [Fact]
    public void SetExpanded_WritesShowShots()
    {
        var e = MeasurementEdit.SetExpanded(Tab, 1, true);
        Assert.Equal("true", A(C(e, 1), "expanded"));
        Assert.True(((MeasurementTab)LoadAppendix.Parse(e)).Charges[1].Expanded);
        OnlyChanged(e, t => C(t, 1), "expanded");
    }

    [Fact]
    public void SetShowStats_WritesShowSummary()
    {
        var e = MeasurementEdit.SetShowStats(Tab, 0, false);
        Assert.Equal("true", A(C(e, 0), "expandedstats"));   // GRT's own attribute stays as stored
        Assert.False(((MeasurementTab)LoadAppendix.Parse(e)).Charges[0].ShowStats);
        OnlyChanged(e, t => C(t, 0), "sourceoptions");
    }

    [Fact]
    public void SetShowStats_AddsTheMissingAttribute()
    {
        var e = MeasurementEdit.SetShowStats(Tab, 2, false);
        Assert.Equal("{\"ShowSummary\":false}", Uri.UnescapeDataString(A(C(e, 2), "sourceoptions")!));
        Assert.False(((MeasurementTab)LoadAppendix.Parse(e)).Charges[2].ShowStats);
        Assert.True(((MeasurementTab)LoadAppendix.Parse(MeasurementEdit.SetShowStats(e, 2, true))).Charges[2].ShowStats);
    }

    /// <summary>Old GRT files often have expandedstats="false", which GRT does not read as Show Summary off: GRT keeps
    /// Show Summary in sourceoptions, so such a charge shows its summary.</summary>
    [Fact]
    public void ExpandedStatsFalse_WithoutShowSummary_ShowsTheSummary()
    {
        var tab = XElement.Parse("""<Measurement index="1" title="M"><charge name="C" expanded="true" expandedstats="false" value="0" sourceoptions="%7B%7D"><shot name="1" velocity="900" /></charge></Measurement>""");
        Assert.True(((MeasurementTab)LoadAppendix.Parse(tab)).Charges[0].ShowStats);
    }

    [Fact]
    public void SetFolded_WritesFolded_UnfoldingRemovesIt()
    {
        Assert.False(((MeasurementTab)LoadAppendix.Parse(Tab)).Charges[0].Folded);   // a file without it
        var e = MeasurementEdit.SetFolded(Tab, 0, true);
        Assert.Equal("true", A(C(e, 0), "folded"));
        Assert.True(((MeasurementTab)LoadAppendix.Parse(e)).Charges[0].Folded);
        OnlyChanged(e, t => C(t, 0), "folded");
        Assert.True(XNode.DeepEquals(Tab, MeasurementEdit.SetFolded(e, 0, false)));
    }

    [Fact]
    public void SameChargeMass_AllowsRoundingOnly_NeverAMissingMass()
    {
        Assert.True(MeasurementEdit.SameChargeMass(0.00259195641, 0.002592));   // 40 gr typed as 2.592 g
        Assert.False(MeasurementEdit.SameChargeMass(0.00259195641, 0.0025984));   // 40.0 and 40.1 gr
        Assert.False(MeasurementEdit.SameChargeMass(0, 0));
    }

    [Fact]
    public void MergeCharges_MovesShotsAndTraceFilesIntoTheFirst_InTableOrder()
    {
        var tab = XElement.Parse("<Measurement><charge name='a' value='1'><shot name='1'/><PressureTraceFile name='x'/></charge>"
            + "<charge name='b' value='1'><shot name='2'/></charge><charge name='c' value='1' note='n'><shot name='3'/><PressureTraceFile name='y'/></charge></Measurement>");
        var e = MeasurementEdit.MergeCharges(tab, [2, 0]);
        Assert.Equal(["a", "b"], e.Elements("charge").Select(c => A(c, "name")!));
        Assert.Equal(["shot:1", "shot:3", "PressureTraceFile:x", "PressureTraceFile:y"], Names(C(e, 0)));
        Assert.Null(A(C(e, 0), "note"));
        Assert.Equal(3, tab.Elements().Count());   // the input is untouched
    }

    [Fact]
    public void AppendShots_IntoAChargeWithoutShots_PutsThemBeforeItsTraceFile()
    {
        var tab = XElement.Parse("<Measurement><charge><PressureTraceFile name='x'/></charge></Measurement>");
        var from = XElement.Parse("<charge><shot name='1'/><shot name='2'/></charge>");
        Assert.Equal(["shot:1", "shot:2", "PressureTraceFile:x"], Names(C(MeasurementEdit.AppendShots(tab, 0, [from]), 0)));
    }

    [Fact]
    public void SetChargeMass_WritesTheInvariantNumber()
    {
        var e = MeasurementEdit.SetChargeMass(Tab, 0, 0.0026);
        Assert.Equal("0.0026", A(C(e, 0), "value"));
        OnlyChanged(e, t => C(t, 0), "value");
    }

    [Fact]
    public void SetChargeNote_ChangesOnlyTheNote()
    {
        var e = MeasurementEdit.SetChargeNote(Tab, 1, "cold");
        Assert.Equal("cold", A(C(e, 1), "note"));
        OnlyChanged(e, t => C(t, 1), "note");
    }

    [Fact]
    public void SetShotVelocity_KeepsDatetimeAndTrack()
    {
        var e = MeasurementEdit.SetShotVelocity(Tab, 0, 0, 822.96);
        Assert.Equal("822.96", A(S(e, 0, 0), "velocity"));
        OnlyChanged(e, t => S(t, 0, 0), "velocity");
    }

    [Fact]
    public void SetShotPressure_WritesBar()
    {
        var e = MeasurementEdit.SetShotPressure(Tab, 1, 1, 3700);
        Assert.Equal("3700", A(S(e, 1, 1), "pressure"));
        OnlyChanged(e, t => S(t, 1, 1), "pressure");
    }

    [Fact]
    public void SetShotNote_ChangesOnlyTheNote()
    {
        var e = MeasurementEdit.SetShotNote(Tab, 0, 2, "ok");
        Assert.Equal("ok", A(S(e, 0, 2), "note"));
        OnlyChanged(e, t => S(t, 0, 2), "note");
    }

    [Fact]
    public void SetShotExcluded_TrueWritesTheAttribute_FalseRemovesIt()
    {
        var on = MeasurementEdit.SetShotExcluded(Tab, 0, 0, true);
        Assert.Equal("true", A(S(on, 0, 0), "excludefromsummary"));
        OnlyChanged(on, t => S(t, 0, 0), "excludefromsummary");
        var off = MeasurementEdit.SetShotExcluded(Tab, 0, 2, false);
        Assert.Null(S(off, 0, 2).Attribute("excludefromsummary"));
        OnlyChanged(off, t => S(t, 0, 2), "excludefromsummary");
    }

    [Fact]
    public void SetShotDiagramInReport_WritesTrueOrFalse()
    {
        var off = MeasurementEdit.SetShotDiagramInReport(Tab, 0, 1, false);
        Assert.Equal("false", A(S(off, 0, 1), "showtrackdiagraminreport"));
        OnlyChanged(off, t => S(t, 0, 1), "showtrackdiagraminreport");
        var on = MeasurementEdit.SetShotDiagramInReport(off, 0, 1, true);
        Assert.Equal("true", A(S(on, 0, 1), "showtrackdiagraminreport"));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.SetShotDiagramInReport(Tab, 0, 9, true));
    }

    [Fact]
    public void AddCharge_AppendsChargeNAfterTheLastCharge()
    {
        var e = MeasurementEdit.AddCharge(Tab);
        var added = e.Elements().Last();
        Assert.Equal(["name", "showinreport", "expanded", "expandedstats", "note", "value", "menu", "menuvalue", "menuunit", "source", "sourceoptions"],
            added.Attributes().Select(a => a.Name.LocalName));
        Assert.Equal("Charge%204", A(added, "name"));
        Assert.Equal("0", A(added, "value"));
        Assert.Equal("true", A(added, "expanded"));
        var rest = new XElement(e);
        rest.Elements().Last().Remove();
        Assert.True(XNode.DeepEquals(Tab, rest));
        Assert.Equal("Charge%201", A(MeasurementEdit.AddCharge(new XElement("Measurement")).Elements().Single(), "name"));
        Assert.Equal("0.0025", A(MeasurementEdit.AddCharge(Tab, 0.0025).Elements().Last(), "value"));
    }

    [Fact]
    public void AddShot_AppendsAnEmptyShotAfterTheLastShot()
    {
        var e = MeasurementEdit.AddShot(Tab, 1);
        var shot = S(e, 1, 2);
        Assert.Equal(["name", "velocity", "pressure", "note"], shot.Attributes().Select(a => a.Name.LocalName));
        Assert.Equal(["", "0", "0", ""], shot.Attributes().Select(a => a.Value));
        Assert.Single(C(MeasurementEdit.AddShot(Tab, 2), 2).Elements("shot"));
    }

    [Fact]
    public void Delete_RemovesOnlyThatElement()
    {
        Assert.Equal(["charge:39.5%20gr", "charge:Charge%203"],
            MeasurementEdit.DeleteCharge(Tab, 0).Elements("charge").Select(c => "charge:" + A(c, "name")));
        Assert.Single(MeasurementEdit.DeleteCharge(Tab, 0).Elements("madeup"));
        Assert.Equal(["800", "900"], C(MeasurementEdit.DeleteShot(Tab, 0, 1), 0).Elements("shot").Select(s => A(s, "velocity")!));
    }

    [Fact]
    public void MoveCharge_SwapsChargeSlots_OtherChildrenStay()
    {
        var e = MeasurementEdit.MoveCharge(Tab, 0, 1);
        Assert.Equal(["charge:39.5%20gr", "madeup:", "charge:40.0%20gr", "charge:Charge%203"], Names(e));
        Assert.NotNull(S(e, 1, 0).Element("track"));
        Assert.Equal(["charge:40.0%20gr", "madeup:", "charge:Charge%203", "charge:39.5%20gr"], Names(MeasurementEdit.MoveCharge(Tab, 2, -1)));
    }

    [Fact]
    public void MoveCharge_AtEitherEnd_ChangesNothing()
    {
        Assert.True(XNode.DeepEquals(Tab, MeasurementEdit.MoveCharge(Tab, 0, -1)));
        Assert.True(XNode.DeepEquals(Tab, MeasurementEdit.MoveCharge(Tab, 2, 1)));
    }

    [Fact]
    public void SortCharges_ByMass_StableForEqualMasses()
    {
        Assert.Equal(["charge:39.5%20gr", "madeup:", "charge:Charge%203", "charge:40.0%20gr"], Names(MeasurementEdit.SortCharges(Tab, true)));
        Assert.Equal(["charge:40.0%20gr", "madeup:", "charge:39.5%20gr", "charge:Charge%203"], Names(MeasurementEdit.SortCharges(Tab, false)));
        Assert.True(XNode.DeepEquals(Tab, MeasurementFixture.Tab()));
    }

    [Fact]
    public void SortOrder_IsStable()
    {
        Assert.Equal([1, 2, 0], MeasurementEdit.SortOrder([2, 1, 1], true));
        Assert.Equal([0, 1, 2], MeasurementEdit.SortOrder([2, 1, 1], false));
    }

    [Fact]
    public void InsertCharge_PutsACopyAfterThatCharge()
    {
        var charge = C(Tab, 2);
        var e = MeasurementEdit.InsertCharge(Tab, 0, charge);
        Assert.Equal(["charge:40.0%20gr", "charge:Charge%203", "madeup:", "charge:39.5%20gr", "charge:Charge%203"], Names(e));
        Assert.Same(Tab, charge.Parent);   // the argument is copied, not moved
        Assert.True(XNode.DeepEquals(Tab, MeasurementFixture.Tab()));
    }

    [Fact]
    public void InsertCharge_AfterTheLast_KeepsEverythingItCarries()
    {
        var e = MeasurementEdit.InsertCharge(Tab, 2, C(Tab, 0));
        Assert.Equal(["charge:40.0%20gr", "madeup:", "charge:39.5%20gr", "charge:Charge%203", "charge:40.0%20gr"], Names(e));
        Assert.True(XNode.DeepEquals(C(Tab, 0), C(e, 3)));   // track, datetime, menu*, source* included
    }

    [Fact]
    public void InsertShot_AfterAShot_OrAfterTheLastShot()
    {
        IEnumerable<string?> V(XElement t, int c) => C(t, c).Elements("shot").Select(s => A(s, "velocity"));
        Assert.Equal(["800", "794", "810", "900"], V(MeasurementEdit.InsertShot(Tab, 0, 0, S(Tab, 1, 1)), 0));
        var e = MeasurementEdit.InsertShot(Tab, 1, -1, S(Tab, 0, 0));
        Assert.Equal(["790", "794", "800"], V(e, 1));
        Assert.NotNull(S(e, 1, 2).Element("track"));
        Assert.Equal(["800"], V(MeasurementEdit.InsertShot(Tab, 2, -1, S(Tab, 0, 0)), 2));
        Assert.True(XNode.DeepEquals(Tab, MeasurementFixture.Tab()));
    }

    [Fact]
    public void ElementCopies_AreDetachedAndEqual()
    {
        var charge = MeasurementEdit.ChargeElement(Tab, 0);
        var shot = MeasurementEdit.ShotElement(Tab, 0, 0);
        Assert.Null(charge.Parent);
        Assert.Null(shot.Parent);
        Assert.True(XNode.DeepEquals(C(Tab, 0), charge));
        Assert.True(XNode.DeepEquals(S(Tab, 0, 0), shot));
    }

    [Fact]
    public void IndexOutOfRange_Throws()
    {
        var shot = S(Tab, 0, 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.InsertCharge(Tab, 3, C(Tab, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.InsertShot(Tab, 0, 3, shot));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.InsertShot(Tab, 0, -2, shot));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.InsertShot(Tab, 3, -1, shot));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.ChargeElement(Tab, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.ShotElement(Tab, 2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.SetChargeName(Tab, 3, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.SetShotNote(Tab, 2, 0, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.DeleteCharge(Tab, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.MoveCharge(Tab, 5, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.AddShot(Tab, 3));
    }

    [Fact]
    public void NewTab_IsAnEmptyMeasurementTab_WithoutIndex()
    {
        var t = MeasurementEdit.NewTab();
        Assert.Equal("<Measurement showinreport=\"false\" title=\"Measurement\" />", t.ToString());
        var parsed = Assert.IsType<MeasurementTab>(LoadAppendix.Parse(t));
        Assert.Empty(parsed.Charges);
        Assert.False(parsed.ShowInReport);
    }

    [Fact]
    public void SetTitle_EscapesAndChangesOnlyTheTitle()
    {
        var e = MeasurementEdit.SetTitle(Tab, "50% load");
        Assert.Equal("50%25%20load", A(e, "title"));
        Assert.Equal("50% load", LoadAppendix.Parse(e).Title);
        OnlyChanged(e, t => t, "title");
        Assert.Equal("Measurement", LoadAppendix.Parse(MeasurementEdit.SetTitle(Tab, "")).Title);   // empty reads as the name
    }

    [Fact]
    public void InsertCharge_MinusOne_GoesBeforeTheFirst_OrIntoAnEmptyTab()
    {
        var e = MeasurementEdit.InsertCharge(Tab, -1, C(Tab, 2));
        Assert.Equal(["charge:Charge%203", "charge:40.0%20gr", "madeup:", "charge:39.5%20gr", "charge:Charge%203"], Names(e));
        var empty = MeasurementEdit.InsertCharge(MeasurementEdit.NewTab(), -1, C(Tab, 0));
        Assert.True(XNode.DeepEquals(C(Tab, 0), empty.Elements().Single()));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementEdit.InsertCharge(Tab, -2, C(Tab, 0)));
    }

    static XElement TabWith(params string[] charges) =>
        new("Measurement", new XAttribute("title", "M"),
            charges.Select(n => new XElement("charge", new XAttribute("name", n))),
            new XElement("other"));

    [Fact]
    public void AppendCharges_AfterTheLastCharge_InOrder_InputUnchanged()
    {
        var tab = TabWith("a", "b");
        var added = new[] { new XElement("charge", new XAttribute("name", "c")), new XElement("charge", new XAttribute("name", "d")) };
        var result = MeasurementEdit.AppendCharges(tab, added);
        Assert.Equal(["a", "b", "c", "d", null], result.Elements().Select(e => (string?)e.Attribute("name")));
        Assert.Equal(["a", "b", null], tab.Elements().Select(e => (string?)e.Attribute("name")));
        Assert.Null(added[0].Parent);   // copies went in, not the caller's elements
    }

    [Fact]
    public void AppendCharges_IntoATabWithNone()
    {
        var result = MeasurementEdit.AppendCharges(new XElement("Measurement"), [new XElement("charge", new XAttribute("name", "c"))]);
        Assert.Equal(["c"], result.Elements("charge").Select(e => (string?)e.Attribute("name")));
    }

    [Fact]
    public void AddChargeAndAddShot_WriteTheSameElementsAsBefore()
    {
        var tab = MeasurementEdit.AddShot(MeasurementEdit.AddCharge(new XElement("Measurement")), 0);
        Assert.Equal(
            """<charge name="Charge%201" showinreport="true" expanded="true" expandedstats="true" note="" value="0" menu="" menuvalue="" menuunit="" source="" sourceoptions=""><shot name="" velocity="0" pressure="0" note="" /></charge>""",
            tab.Element("charge")!.ToString(SaveOptions.DisableFormatting));
    }
}
