// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

public class LadderDriverTests
{
    static readonly Settings S = new() { HalfNodes = true };   // as the validation references

    static XDocument Xml(string prefix) => XDocument.Load(Repo.Load(prefix));

    static void Near(double want, double got, double rel = 1e-12) =>
        Assert.True(Math.Abs(want - got) <= rel * Math.Abs(want), $"want {want:R}, got {got:R}");

    [SampleFact]
    public void StepCharges_Load006()
    {
        // mc 3.764816670985712 g, laddercnt 5 → 4 steps, laddermc 0.006479890999975 g (0.1 grain)
        var (_, p) = GrtLoad.Parse(Xml("006 "));
        var c = LadderDriver.StepCharges(p);
        double[] grams = { 3.758336779985737, 3.751856888985762, 3.745376997985787, 3.738897106985812 };
        Assert.Equal(grams.Length, c.Count);
        for (int i = 0; i < grams.Length; i++) Near(grams[i] / 1000, c[i]);
    }

    [SampleFact]
    public void StepCharges_EmptyWhenLadderOff()
    {
        var (_, p) = GrtLoad.Parse(Xml("004 "));        // laddercnt 1
        Assert.Empty(LadderDriver.StepCharges(p));
        p.laddercnt = 5; p.laddermc = 0;
        Assert.Empty(LadderDriver.StepCharges(p));
    }

    [SampleFact]
    public void StepCharges_AllowFifteenRuns()   // 14 steps plus the load itself
    {
        var (_, p) = GrtLoad.Parse(Xml("006 "));
        p.laddercnt = 20;
        Assert.Equal(14, LadderDriver.StepCharges(p).Count);
        Assert.Equal(14, LadderDriver.StepCharges(p, Enumerable.Repeat(1e-5, 20).ToArray()).Count);
        p.laddercnt = 15;
        Assert.Equal(14, LadderDriver.StepCharges(p).Count);
    }

    // GRT's kErr_laddermc. mc 3.764816670985712 g, laddercnt 5, laddermc 0.1 grain.
    [SampleFact]
    public void LadderError_NoneForAValidLadderOrNoLadder()
    {
        var (_, p) = GrtLoad.Parse(Xml("006 "));
        Assert.False(LadderDriver.LadderError(p));
        p.laddercnt = 1; p.laddermc = 0;
        Assert.False(LadderDriver.LadderError(p));    // only checked when laddercnt > 1
    }

    [SampleTheory]
    [InlineData(0.0)] [InlineData(-1e-5)]
    public void LadderError_GapNotAboveZero(double laddermc)
    {
        var (_, p) = GrtLoad.Parse(Xml("006 "));
        p.laddermc = laddermc;
        Assert.True(LadderDriver.LadderError(p));
    }

    [SampleFact]
    public void LadderError_GapTimesCountReachesTheCharge()
    {
        var (_, p) = GrtLoad.Parse(Xml("006 "));
        p.laddermc = p.mc / 4.5;                      // × laddercnt is above mc (× laddercnt − 1 would not be)
        Assert.True(LadderDriver.LadderError(p));
        p.laddermc = p.mc / 5.5;
        Assert.False(LadderDriver.LadderError(p));
    }

    [SampleFact]
    public void LadderError_CustomStepNotAboveZeroOrMissing()
    {
        var (_, p) = GrtLoad.Parse(Xml("006 "));      // 4 steps
        Assert.False(LadderDriver.LadderError(p, [1e-5, 2e-5, 1e-5, 3e-5]));
        Assert.True(LadderDriver.LadderError(p, [1e-5, 0, 1e-5, 3e-5]));
        Assert.True(LadderDriver.LadderError(p, [1e-5, 2e-5, 1e-5]));   // the fourth slot is unset
        Assert.False(LadderDriver.LadderError(p, [1e-5, 2e-5, 1e-5, 3e-5, 0]));   // beyond Count: not run, not checked
    }

    [SampleFact]
    public void LadderError_CustomStepsTakeTheChargeBelowZero()
    {
        var (_, p) = GrtLoad.Parse(Xml("006 "));
        p.laddermc = 1e-5;                            // the first gap passes the uniform check
        Assert.True(LadderDriver.LadderError(p, [1e-5, p.mc, 1e-5, 1e-5]));
    }

    /// <summary>A cancelled token stops the compute before it runs anything.</summary>
    [Fact]
    public void Compute_StopsOnACancelledToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            LadderDriver.Compute(LoadDocument.CreateEmpty().Snapshot(), S, null, cts.Token));
    }

    [SampleTheory]
    [InlineData("000 30-06")] [InlineData("001 ")] [InlineData("002 ")] [InlineData("003 ")]
    [InlineData("006 ")] [InlineData("007 ")] [InlineData("025 ")]
    public void Main_IsTheLoadItself_AndStepsDescend(string prefix)
    {
        var o = LadderDriver.Compute(Xml(prefix), S);
        var direct = Solver.Run(Repo.Load(prefix), S);
        Assert.Equal(direct.MaxPressure, o.Main.MaxPressure);
        Assert.Equal(direct.MuzzleVelocity, o.Main.MuzzleVelocity);
        Assert.Equal(direct.Points.Count, o.Main.Points.Count);
        var (_, p) = GrtLoad.Parse(Xml(prefix));
        Assert.Equal(p.laddercnt >= 2 && p.laddermc > 0 ? Math.Min(p.laddercnt - 1, LadderDriver.MaxSteps) : 0, o.Steps.Count);
        Assert.Null(o.Note);
        double prev = o.Main.MaxPressure;
        foreach (var s in o.Steps)
        {
            Assert.True(s.Result.MaxPressure < prev, $"{prefix} step {s.Index}: {s.Result.MaxPressure} !< {prev}");
            prev = s.Result.MaxPressure;
        }
    }

    [SampleFact]
    public void Outcome_CarriesTheMaxAllowedPressure() =>
        Assert.Equal(4049.980434006794, LadderDriver.Compute(Xml("000 30-06"), S).MaxAllowedPressure);

    [SampleFact]
    public void Step_EqualsLoadWithThatCharge()
    {
        var o = LadderDriver.Compute(Xml("006 "), S);
        var doc = new LoadDocument(Xml("006 "));
        doc.SetNumber("propellant", "mc", o.Steps[2].ChargeKg * 1000);
        doc.SetNumber("propellant", "laddercnt", 1);
        var solo = LadderDriver.Compute(doc.Snapshot(), S);
        Assert.Empty(solo.Steps);
        Near(solo.Main.MaxPressure, o.Steps[2].Result.MaxPressure, 1e-9);
        Near(solo.Main.MuzzleVelocity, o.Steps[2].Result.MuzzleVelocity, 1e-9);
    }

    [SampleFact(Timeout = 30000)]
    public async Task LadderBelowZero_RunsZeroCharges_NoThrowNoHang()
    {
        var doc = new LoadDocument(Xml("006 "));
        doc.SetNumber("propellant", "mc", 0.01);
        doc.SetNumber("propellant", "laddermc", 0.006);
        var o = await Task.Run(() => LadderDriver.Compute(doc.Snapshot(), S));
        Assert.Equal(4, o.Steps.Count);   // laddercnt 5 → 4 steps
        Near(0.004 / 1000, o.Steps[0].ChargeKg, 1e-9);
        Assert.All(o.Steps.Skip(1), s => Assert.Equal(0, s.ChargeKg));
    }

    /// <summary>A step is an error when its charge would not be above 0, whatever the load's own charge: GRT only checks
    /// when mc &gt; 0 and the charge is below 0, so with mc 0 it ran −gap, −2·gap ….</summary>
    [Fact]
    public void Charges_AStepAtOrBelowZero_IsAnError()
    {
        Assert.Equal([1.0, 0, 0], LadderDriver.Charges(2, [1, 1, 1]));     // the second would be exactly 0
        Assert.Equal([0.0, 0, 0], LadderDriver.Charges(0, [1, 1, 1]));
        Assert.Equal([0.0, 0], LadderDriver.Charges(-1, [1, 1]));
        Assert.Equal([2.0, 1], LadderDriver.Charges(3, [1, 1]));
    }

    [SampleFact]
    public void NoCharge_LadderStepsAreErrors_AndEveryRunIsInvalid()
    {
        var doc = new LoadDocument(Xml("006 "));
        doc.SetNumber("propellant", "mc", 0);
        doc.SetNumber("propellant", "laddermc", 0.2);
        var o = LadderDriver.Compute(doc.Snapshot(), S);
        Assert.Equal(4, o.Steps.Count);
        Assert.All(o.Steps, s => Assert.Equal(0, s.ChargeKg));
        Assert.All(o.Steps, s => Assert.True(s.Result.invalidData));
        Assert.True(o.Main.invalidData);
        var (_, p) = GrtLoad.Parse(doc.Snapshot());
        Assert.True(LadderDriver.LadderError(p));
    }

    const double Grain = 0.00006479891;   // kg

    static XElement Steps(params double[] grams) => new("laddersteps",
        grams.Select(g => new XElement("var", new XAttribute("name", "mcstep"),
            new XAttribute("value", g.ToString("R", System.Globalization.CultureInfo.InvariantCulture)),
            new XAttribute("unit", "g"), new XAttribute("type", "decimal"), new XAttribute("descr", ""))));

    /// <summary>The 6.5 CM N550 ladder from a Windows screenshot: mc 45.5 gr, laddercnt 10, saved steps 5 × 0.4 gr then
    /// 4 × 1.0 gr. GRT's ladder row read 39.50 40.50 41.50 42.50 43.50 43.90 44.30 44.70 45.10 and then the load at 45.50.</summary>
    static XDocument CustomLadder(XElement steps, int laddercnt = 10)
    {
        var doc = new LoadDocument(Xml("006 "));
        doc.SetNumber("propellant", "mc", 2.948350396009465);
        doc.SetNumber("propellant", "laddercnt", laddercnt);
        doc.SetNumber("propellant", "laddermc", 0.025919563999902);
        var x = doc.Snapshot();
        x.Root!.Element("InnerBallistikInput")!.Element("propellant")!.Add(steps);
        return x;
    }

    static readonly double[] SavedSteps = [0.025919563999902, 0.025919563999902, 0.025919563999902, 0.025919563999902,
        0.025919563999902, 0.064798909999754, 0.064798909999754, 0.064798909999754, 0.064798909999754];

    static void AssertGrains(double[] grains, ComputeOutcome o)
    {
        Assert.Null(o.Note);
        Assert.Equal(grains.Length, o.Steps.Count);
        for (int i = 0; i < grains.Length; i++) Assert.Equal(grains[i], o.Steps[i].ChargeKg / Grain, 6);
    }

    [SampleFact]
    public void CustomSteps_FollowTheSavedGaps_AsGrtShowsThem() =>
        AssertGrains([45.1, 44.7, 44.3, 43.9, 43.5, 42.5, 41.5, 40.5, 39.5],
            LadderDriver.Compute(CustomLadder(Steps(SavedSteps)), S));

    /// <summary>Load ratio = (charge / bulk density) / seated case volume. The formula reproduced all ten of GRT's
    /// figures (97.6 … 85.5 %, load 98.4 %) on the Windows PC's 6.5 CM file, which is not in the repo; this fixture is the
    /// .284 load, so here the ratio is pinned to scale with the charge from the load's value.</summary>
    [SampleFact]
    public void LoadRatio_ScalesWithTheCharge()
    {
        var o = LadderDriver.Compute(CustomLadder(Steps(SavedSteps)), S);
        Assert.Equal(75.5, Math.Round(o.Main.LoadRatio * 100, 1));
        foreach (var st in o.Steps)
            Near(o.Main.LoadRatio * st.ChargeKg / 0.002948350396009465, st.Result.LoadRatio, 1e-9);
    }

    [SampleFact]
    public void Outcome_CarriesTheLoadCharge() =>
        Assert.Equal(0.002948350396009465, LadderDriver.Compute(CustomLadder(Steps(SavedSteps)), S).MainChargeKg, 15);

    [SampleFact]
    public void CustomSteps_AlsoReadFromTheEncodedInput()
    {
        var file = new XDocument(new XElement("GordonsReloadingTool", new XElement("ladderstepsfile", Steps(SavedSteps))));
        var input = new XElement("input", new XAttribute("name", "laddersteps"),
            new XAttribute("value", Uri.EscapeDataString(file.ToString())));
        AssertGrains([45.1, 44.7, 44.3, 43.9, 43.5, 42.5, 41.5, 40.5, 39.5], LadderDriver.Compute(CustomLadder(input), S));
    }

    [SampleFact]
    public void CustomSteps_HonourTheUnit()
    {
        var steps = Steps(1, 2);
        steps.Elements().First().SetAttributeValue("unit", "grain");
        AssertGrains([44.5, 44.5 - 2 / (Grain * 1000)], LadderDriver.Compute(CustomLadder(steps, 3), S));
    }

    [SampleFact]
    public void CustomSteps_NonPositiveGap_RunsZeroCharge_AndLeavesTheRestAlone()
    {
        // HasValueError(i) for g ≤ 0: that run uses mc = 0 and the running charge is unchanged.
        var o = LadderDriver.Compute(CustomLadder(Steps(0.025919563999902, 0, 0.025919563999902), 4), S);
        Assert.Equal(3, o.Steps.Count);
        Assert.Equal(45.1, o.Steps[0].ChargeKg / Grain, 6);
        Assert.Equal(0, o.Steps[1].ChargeKg);
        Assert.Equal(44.7, o.Steps[2].ChargeKg / Grain, 6);
    }

    [SampleFact]
    public void CustomSteps_NegativeGap_CountsAsItsSize() =>   // Gradation stores Abs (Status)
        AssertGrains([45.1, 44.7], LadderDriver.Compute(CustomLadder(Steps(-0.025919563999902, 0.025919563999902), 3), S));

    /// <summary>GRT's Compute calls Count(laddercnt − 1) on saved steps too: a lower count runs fewer of
    /// them, a higher one adds steps whose gap was never set (0, an error: charge 0).</summary>
    [SampleTheory]
    [InlineData(4, new[] { 45.1, 44.7, 44.3 })]
    [InlineData(12, new[] { 45.1, 44.7, 44.3, 43.9, 43.5, 42.5, 41.5, 40.5, 39.5, 0, 0 })]
    public void CustomSteps_RunCountFollowsLaddercnt(int laddercnt, double[] grains) =>
        AssertGrains(grains, LadderDriver.Compute(CustomLadder(Steps(SavedSteps), laddercnt), S));

    [SampleFact]
    public void CustomSteps_Unreadable_LoadOnly_WithNote()
    {
        var input = new XElement("input", new XAttribute("name", "laddersteps"), new XAttribute("value", "%3Cnot xml"));
        var o = LadderDriver.Compute(CustomLadder(input), S);
        Assert.Empty(o.Steps);
        Assert.NotNull(o.Note);
    }

    [SampleFact]
    public void CustomSteps_LadderOff_NoSteps()
    {
        var x = CustomLadder(Steps(SavedSteps));
        x.Root!.Descendants("input").Single(e => (string?)e.Attribute("name") == "laddercnt").SetAttributeValue("value", "1");
        var o = LadderDriver.Compute(x, S);
        Assert.Empty(o.Steps);
        Assert.Null(o.Note);
    }

    [SampleFact]
    public void EmptyLadderStepsElement_GeneratesLadder()
    {
        var x = Xml("006 ");
        x.Root!.Element("InnerBallistikInput")!.Element("propellant")!.Add(new XElement("laddersteps"));
        var o = LadderDriver.Compute(x, S);
        Assert.Equal(4, o.Steps.Count);
        Assert.Null(o.Note);
    }

    [SampleFact]
    public void EmptyLadderStepsInput_GeneratesLadder()
    {
        var x = Xml("006 ");
        x.Root!.Element("InnerBallistikInput")!.Element("propellant")!.Add(new XElement("input",
            new XAttribute("name", "laddersteps"), new XAttribute("value", "")));
        var o = LadderDriver.Compute(x, S);
        Assert.Equal(4, o.Steps.Count);
        Assert.Null(o.Note);
    }
}
