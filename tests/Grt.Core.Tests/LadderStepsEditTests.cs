// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>The "Loading ladder steps" dialog's model.</summary>
public class LadderStepsEditTests
{
    const double Grain = 0.00006479891;   // kg
    const double Gap04 = 0.025919563999902, Gap10 = 0.064798909999754;   // 0.4 and 1.0 gr, in g

    /// <summary>Load 006 set to mc 45.5 gr, laddercnt <paramref name="laddercnt"/>, laddermc 0.4 gr, with
    /// <paramref name="grams"/> saved as its custom steps when given.</summary>
    static XDocument Load(int laddercnt = 10, params double[] grams)
    {
        var doc = new LoadDocument(XDocument.Load(Repo.Load("006 ")));
        doc.SetNumber("propellant", "mc", 2.948350396009465);
        doc.SetNumber("propellant", "laddercnt", laddercnt);
        doc.SetNumber("propellant", "laddermc", Gap04);
        var x = doc.Snapshot();
        if (grams.Length > 0)
            x.Root!.Element("InnerBallistikInput")!.Element("propellant")!.Add(new XElement("laddersteps",
                grams.Select(g => new XElement("var", new XAttribute("name", "mcstep"),
                    new XAttribute("value", g.ToString("R", CultureInfo.InvariantCulture)), new XAttribute("unit", "g"),
                    new XAttribute("type", "decimal"), new XAttribute("descr", "")))));
        return x;
    }

    static readonly double[] Saved = [Gap04, Gap04, Gap04, Gap04, Gap04, Gap10, Gap10, Gap10, Gap10];

    static double Gr(double kg) => Math.Round(kg / Grain, 6);

    [SampleFact]
    public void UniformLoad_OpensAutomatically_EveryGapIsLaddermc()
    {
        var e = LadderStepsEdit.Open(Load());
        Assert.False(e.Custom);
        Assert.Equal(9, e.Count);
        Assert.Equal(45.5, Gr(e.Mc));
        Assert.All(Enumerable.Range(0, 9), i => Assert.Equal(0.4, Gr(e.Gap(i))));
        Assert.Equal(45.1, Gr(e.Charge(0)));
        Assert.Equal(41.9, Gr(e.Charge(8)));
    }

    [SampleFact]
    public void SavedSteps_OpenCustom_WithTheirGapsAndCharges()
    {
        var e = LadderStepsEdit.Open(Load(10, Saved));
        Assert.True(e.Custom);
        Assert.Equal([45.1, 44.7, 44.3, 43.9, 43.5, 42.5, 41.5, 40.5, 39.5], Enumerable.Range(0, 9).Select(i => Gr(e.Charge(i))));
        Assert.Equal(1.0, Gr(e.Gap(5)));
    }

    [SampleFact]
    public void OpenedAsIs_IsNotChanged()
    {
        Assert.False(LadderStepsEdit.Open(Load()).Changed);
        Assert.False(LadderStepsEdit.Open(Load(10, Saved)).Changed);
    }

    [SampleFact]
    public void Changed_FollowsTheGapsAndTheMode()
    {
        var e = LadderStepsEdit.Open(Load(10, Saved));
        var was = e.Gap(5);
        e.SetGap(5, was);                   // the same gap again
        Assert.False(e.Changed);
        e.SetGap(5, 2 * Grain);
        Assert.True(e.Changed);
        e.SetGap(5, was);
        Assert.False(e.Changed);
        e.Custom = false;
        Assert.True(e.Changed);
        e.Custom = true;
        Assert.False(e.Changed);
    }

    [SampleFact]
    public void Automatically_IgnoresTheGaps_CustomOnAUniformLoadIsAChange()
    {
        var e = LadderStepsEdit.Open(Load());
        e.SetGap(0, 1 * Grain);
        Assert.False(e.Changed);            // "Automatically" saves no gaps
        e.Custom = true;
        Assert.True(e.Changed);
    }

    [SampleTheory]
    [InlineData(4, 3)]     // fewer runs than saved steps: the rest are kept but not shown
    [InlineData(1, 0)]     // ladder off: main charge only
    [InlineData(20, 14)]   // capped at MaxSteps
    public void Count_FollowsLaddercnt(int laddercnt, int count) =>
        Assert.Equal(count, LadderStepsEdit.Open(Load(laddercnt, Saved)).Count);

    [SampleFact]
    public void MoreRunsThanSavedSteps_TheNewOnesHaveGap0_ChargeZero()
    {
        var e = LadderStepsEdit.Open(Load(12, Saved));
        Assert.Equal(11, e.Count);
        Assert.Equal(0, e.Gap(9));
        Assert.Equal(0, e.Charge(9));
    }

    [SampleFact]
    public void SetGap_StoresTheSize_AndLaterChargesShift()
    {
        var e = LadderStepsEdit.Open(Load());
        e.SetGap(2, -1.0 * Grain);   // Gradation stores Abs
        Assert.Equal(1.0, Gr(e.Gap(2)));
        Assert.Equal(43.7, Gr(e.Charge(2)));
        Assert.Equal(43.3, Gr(e.Charge(3)));
    }

    [SampleFact]
    public void SetCharge_SetsThisGapFromThePreviousCharge_LaterGapsStay()
    {
        var e = LadderStepsEdit.Open(Load());
        e.SetCharge(1, 44.0 * Grain);
        Assert.Equal(1.1, Gr(e.Gap(1)));    // 45.1 − 44.0
        Assert.Equal(0.4, Gr(e.Gap(2)));
        Assert.Equal(43.6, Gr(e.Charge(2)));
    }

    [SampleFact]
    public void SetCharge_FirstStep_CountsFromTheMainCharge()
    {
        var e = LadderStepsEdit.Open(Load());
        e.SetCharge(0, 45.0 * Grain);
        Assert.Equal(0.5, Gr(e.Gap(0)));
    }

    [SampleFact]
    public void SetCharge_AboveThePrevious_GivesANegativeGap_AnErrorStepWithChargeZero()
    {
        // GRT: gap = prev − v with no Abs; CheckValues then flags g ≤ 0 and Charge shows 0.
        var e = LadderStepsEdit.Open(Load());
        e.SetCharge(1, 46.0 * Grain);
        Assert.True(e.Gap(1) < 0);
        Assert.Equal(0, e.Charge(1));
        Assert.Equal(44.7, Gr(e.Charge(2)));   // the error step leaves the running charge alone
    }

    [SampleFact]
    public void SetCharge_AfterAnErrorStep_CountsFromTheMainCharge()
    {
        // prev ≤ 0 → prev = mc.
        var e = LadderStepsEdit.Open(Load());
        e.SetGap(0, 0);
        e.SetCharge(1, 45.0 * Grain);
        Assert.Equal(0.5, Gr(e.Gap(1)));
    }

    [SampleFact]
    public void Xml_Custom_IsOneMcstepInGramsPerStep()
    {
        var e = LadderStepsEdit.Open(Load(4));
        e.Custom = true;
        e.SetGap(1, 1.0 * Grain);
        var x = e.Xml();
        Assert.Equal("laddersteps", x.Name.LocalName);
        var vars = x.Elements("var").ToList();
        Assert.Equal(3, vars.Count);
        Assert.All(vars, v =>
        {
            Assert.Equal("mcstep", (string?)v.Attribute("name"));
            Assert.Equal("g", (string?)v.Attribute("unit"));
            Assert.Equal("decimal", (string?)v.Attribute("type"));
            Assert.Equal("", (string?)v.Attribute("descr"));
        });
        Assert.Equal(1.0, Math.Round(GrtLoad.Val((string)vars[1].Attribute("value")!) / 1000 / Grain, 9));
        Assert.Equal(0.4 * Grain, e.FirstGap!.Value, 15);
    }

    /// <summary>GRT keeps all gap slots when laddercnt drops, so OK must not lose the
    /// hidden ones: raising laddercnt later brings them back.</summary>
    [SampleTheory]
    [InlineData(5)]   // 4 shown, 9 saved
    [InlineData(1)]   // ladder off: none shown
    public void Xml_Custom_KeepsSavedStepsBeyondCount(int laddercnt)
    {
        var e = LadderStepsEdit.Open(Load(laddercnt, Saved));
        var x = Load(10);
        x.Root!.Element("InnerBallistikInput")!.Element("propellant")!.Add(e.Xml());
        Assert.Equal([45.1, 44.7, 44.3, 43.9, 43.5, 42.5, 41.5, 40.5, 39.5],
            LadderDriver.StepCharges(GrtLoad.Parse(x).Item2, GrtLoad.LadderSteps(x)).Select(Gr));
    }

    [SampleFact]
    public void Xml_Automatically_IsEmpty_AndThereIsNoFirstGap()
    {
        var e = LadderStepsEdit.Open(Load(10, Saved));
        e.Custom = false;
        Assert.Empty(e.Xml().Elements());
        Assert.Null(e.FirstGap);
    }

    [SampleFact]
    public void Xml_RoundTrips_ThroughTheLadder()
    {
        var e = LadderStepsEdit.Open(Load());
        e.Custom = true;
        for (int i = 5; i < 9; i++) e.SetGap(i, 1.0 * Grain);
        var x = Load();
        x.Root!.Element("InnerBallistikInput")!.Element("propellant")!.Add(e.Xml());
        var (_, p) = GrtLoad.Parse(x);
        Assert.Equal([45.1, 44.7, 44.3, 43.9, 43.5, 42.5, 41.5, 40.5, 39.5],
            LadderDriver.StepCharges(p, GrtLoad.LadderSteps(x)).Select(Gr));
    }
}
