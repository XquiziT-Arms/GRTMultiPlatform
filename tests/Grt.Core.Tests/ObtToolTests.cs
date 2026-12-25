// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Extras ▸ Optimal Barrel Time. Sample load 006; the "measured" velocities are
/// made by the engine itself with a known powder factor. 008/016 and 019/023 are GRT's own OBT copies of a load.</summary>
public class ObtToolTests
{
    static readonly Settings S = new() { HalfNodes = true };
    static XDocument Xml(string prefix = "006 ") => XDocument.Load(Repo.Load(prefix));
    static string Input(XDocument d, string name) => Uri.UnescapeDataString((string)d.Descendants("input")
        .Single(e => string.Equals((string?)e.Attribute("name"), name, StringComparison.OrdinalIgnoreCase)).Attribute("value")!);
    static double V(XDocument d) => ObtTool.Run(d, S).MuzzleVelocity;

    /// <summary>GRT's screenshot: 2699 ft/s measured 0.3 m from the muzzle, BC 0.217 → 2700 ft/s.</summary>
    [Fact]
    public void MuzzleVelocity_MatchesGrtScreenshot()
    {
        Assert.Equal(2700, Math.Round(ObtTool.MuzzleVelocity(2699, 0.3 / Units.Foot, 0.217)));
        Assert.Equal(2699 * Math.Exp(10 / 0.5 / 8816), ObtTool.MuzzleVelocity(2699, 10, 0.5), 12);
    }

    [Theory]
    [InlineData(0, 0.3, 0.217)]
    [InlineData(2699, 0, 0.217)]
    [InlineData(2699, 0.3, 0)]
    [InlineData(2699, -1, 0.217)]
    [InlineData(2699, 0.3, -0.2)]
    public void MuzzleVelocity_AnInputNotAboveZero_IsTheMeasuredVelocity(double v, double d, double bc)
    {
        Assert.Equal(v, ObtTool.MuzzleVelocity(v, d, bc));
        Assert.Equal(v, ObtTool.MuzzleVelocityG7(v, d, bc));
    }

    /// <summary>G7 on the G7 table. A G7 BC about half the G1 one (typical for boat tails at rifle
    /// speeds) gives a loss close to GRT's G1 formula; the loss grows with the distance and shrinks with the BC.</summary>
    [Fact]
    public void MuzzleVelocityG7_IsTheLossOnTheG7Table()
    {
        double v = 823, g1 = ObtTool.MuzzleVelocity(v, 4.5 / Units.Foot, 0.5), g7 = ObtTool.MuzzleVelocityG7(v, 4.5, 0.25);
        Assert.InRange(g7 - v, 0.6 * (g1 - v), 1.4 * (g1 - v));
        Assert.True(ObtTool.MuzzleVelocityG7(v, 9, 0.25) > g7);
        Assert.True(ObtTool.MuzzleVelocityG7(v, 4.5, 0.4) < g7);
        // over a few metres the loss is nearly the drag at the chronograph's velocity times the distance
        double a = Grt.Engine.Exterior.StandardDrag.G7(0.25).Retardation(v, Grt.Engine.Exterior.Atmosphere.Standard);
        Assert.InRange(g7 - (v + a / v * 4.5), -0.05, 0.05);
    }

    /// <summary>G1 first, then G7; at 0 m no BC is needed; with neither BC there is none.</summary>
    [Fact]
    public void MuzzleVelocity_G1First_ThenG7_NoBcAtTheMuzzle()
    {
        Assert.Equal(ObtTool.MuzzleVelocity(860, 4.5 / Units.Foot, 0.5), ObtTool.MuzzleVelocity(860, 4.5, 0.5, 0.25));
        Assert.Equal(ObtTool.MuzzleVelocityG7(860, 4.5, 0.25), ObtTool.MuzzleVelocity(860, 4.5, 0, 0.25));
        Assert.Equal(860, ObtTool.MuzzleVelocity(860, 0, 0, 0));
        Assert.Null(ObtTool.MuzzleVelocity(860, 4.5, 0, 0));
    }

    /// <summary>GRT's copies scale Ba and k by the same factor, written with 7 decimals: 008 → 016 (−0.07 %),
    /// 019 → 023 (+0.9 %).</summary>
    [SampleTheory]
    [InlineData("008 ", -0.0007, "0.4673726", "1.2329363")]
    [InlineData("019 ", 0.009, "0.4533437", "1.2433907")]
    public void WithPowder_ScalesBaAndK_AsGrtsCopies(string load, double factor, string ba, string k)
    {
        var original = Xml(load);
        var scaled = ObtTool.WithPowder(original, factor);
        Assert.Equal(ba, Input(scaled, "Ba"));
        Assert.Equal(k, Input(scaled, "k"));
        Assert.NotEqual(ba, Input(original, "Ba"));   // a copy: the load itself is not touched
    }

    [SampleFact]
    public void Calibrate_FindsTheFactorThatGivesTheVelocity()
    {
        var load = Xml();
        double measured = V(ObtTool.WithPowder(load, -0.03));
        var c = ObtTool.CalibrateToVelocity(load, S, measured);
        Assert.Null(c.Error);
        Assert.Equal(-0.03, c.Factor, 3);
        Assert.InRange(c.Result!.MuzzleVelocity, Math.Round(measured, 1) - 0.05, Math.Round(measured, 1) + 0.05);
        Assert.Equal(c.Result.MuzzleVelocity, V(c.Load!), 9);   // the result is the calibrated load's own run
        Assert.Equal(c.Ba0 * (1 + c.Factor), c.Ba, 6);
        Assert.Equal(c.K0 * (1 + c.Factor), c.K, 6);
        Assert.Equal(GrtLoad.Val(Input(load, "Ba")), c.Ba0);
    }

    /// <summary>−12 % made this load "charge too small" from 1.1.34 (no result, as Gordon's), so the slow side is −5 %.</summary>
    [SampleTheory]
    [InlineData(0.05)]
    [InlineData(-0.05)]
    [InlineData(0)]
    public void Calibrate_BothDirections(double factor)
    {
        var load = Xml();
        double measured = V(ObtTool.WithPowder(load, factor));
        var c = ObtTool.CalibrateToVelocity(load, S, measured);
        Assert.Null(c.Error);
        Assert.Equal(Math.Round(measured, 1), c.Result!.MuzzleVelocity, 0.05);
    }

    /// <summary>One m/s off the load's own velocity is not "close enough": the run must round to the target.</summary>
    [SampleTheory]
    [InlineData(1)]
    [InlineData(-0.3)]
    public void Calibrate_SmallDifference_ReachesTheTargetToATenth(double dv)
    {
        var load = Xml();
        double target = Math.Round(V(load) + dv, 1);
        var c = ObtTool.CalibrateToVelocity(load, S, target);
        Assert.Null(c.Error);
        Assert.NotEqual(0, c.Factor);
        Assert.Equal(target, Math.Round(c.Result!.MuzzleVelocity, 1));
    }

    /// <summary>BNP1 mode fixes k by powder base and keeps Ba in its own store: scaling the load's Ba and k means
    /// nothing there, so it says so at once instead of searching and failing.</summary>
    [SampleFact]
    public void Calibrate_InBnp1Mode_SaysItIsGrtModeOnly()
    {
        var bnp1 = S with { Model = InteriorModel.Bnp1, Bnp1Powder = _ => throw new InvalidOperationException("must not run") };
        var c = ObtTool.CalibrateToVelocity(Xml(), bnp1, 800);
        Assert.Equal(ObtTool.CalibrationBnp1, c.Error);
        Assert.Null(c.Load);
    }

    [SampleTheory]
    [InlineData(5000)]
    [InlineData(10)]
    public void Calibrate_ImpossibleVelocity_IsGrtsError(double ms)
    {
        var c = ObtTool.CalibrateToVelocity(Xml(), S, ms);
        Assert.Equal(ObtTool.CalibrationFailed, c.Error);
        Assert.Null(c.Load);
    }

    [SampleFact]
    public void Nodes_AreTheSolversNodes_NearestIsItsObt()
    {
        var load = Xml();
        var r = ObtTool.Run(load, S);
        var (w, _) = GrtLoad.Parse(load);
        var nodes = Obt.Nodes(w.xe, r.BulletLeadTime10Pmax, halfNodes: true);
        Assert.Equal(63, nodes.Count);   // -6 .. 25 in halves
        Assert.Equal(32, Obt.Nodes(w.xe, r.BulletLeadTime10Pmax, halfNodes: false).Count);
        var nearest = Obt.Nearest(nodes)!;
        Assert.Equal(r.OptimalBarrelTime, nearest.Time);
        Assert.Equal(r.OptimalBarrelTimeNode, nearest.Name);
        Assert.Equal(1 - r.BulletLeadTime10Pmax / nearest.Time, nearest.Deviation);
        Assert.All(nodes, n => Assert.True(Math.Abs(n.Deviation) >= Math.Abs(nearest.Deviation)));
    }

    [Fact]
    public void Nodes_NoLeadTimeOrBarrel_None()
    {
        Assert.Empty(Obt.Nodes(0.8, 0, true));
        Assert.Empty(Obt.Nodes(0, 1.4, true));
        Assert.Null(Obt.Nearest([]));
    }

    [Fact]
    public void NodeName_HalfNodes()
    {
        Assert.Equal("#4", new ObtNode(4, 1, 0).Name);
        Assert.Equal("#4 ½", new ObtNode(4.5, 1, 0).Name);
        Assert.True(new ObtNode(4.5, 1, 0).IsHalf);
        Assert.Equal("#-3 ½", new ObtNode(-3.5, 1, 0).Name);
    }

    /// <summary>Nodes −6 … 25 whose deviation grows away from <paramref name="nearest"/>.</summary>
    static List<ObtNode> FakeNodes(double nearest, bool half)
    {
        var nodes = new List<ObtNode>();
        for (double n = -6; n <= 25; n += half ? 0.5 : 1) nodes.Add(new ObtNode(n, 1 + n / 10, (n - nearest) * 0.01));
        return nodes;
    }

    static double[] Numbers(IReadOnlyList<ObtNode> nodes) => nodes.Select(n => n.Number).ToArray();

    /// <summary>5 entries each side of the nearest node, whole or half nodes.</summary>
    [Theory]
    [InlineData(false, new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 })]
    [InlineData(true, new double[] { 3.5, 4, 4.5, 5, 5.5, 6, 6.5, 7, 7.5, 8, 8.5 })]
    public void Listed_FiveEntriesEachSideOfTheNearest(bool half, double[] expected)
    {
        var (nodes, nearest) = ObtTool.Listed(FakeNodes(6, half));
        Assert.Equal(expected, Numbers(nodes));
        Assert.Equal(6, nearest!.Number);
    }

    /// <summary>The list starts at node 1 and is cut short there: node 2 shows node 1 below and 5 above.</summary>
    [Fact]
    public void Listed_StartsAtNode1_CutShortNearTheBottom()
    {
        Assert.Equal(new double[] { 1, 2, 3, 4, 5, 6, 7 }, Numbers(ObtTool.Listed(FakeNodes(2, false)).Nodes));
        Assert.Equal(new double[] { 1, 1.5, 2, 2.5, 3, 3.5, 4, 4.5 }, Numbers(ObtTool.Listed(FakeNodes(2, true)).Nodes));
        // nearest at node 0 or below: node 1 is the nearest listed one
        var (nodes, nearest) = ObtTool.Listed(FakeNodes(-2, false));
        Assert.Equal(new double[] { 1, 2, 3, 4, 5, 6 }, Numbers(nodes));
        Assert.Equal(1, nearest!.Number);
        // cut short at the top too
        Assert.Equal(new double[] { 20, 21, 22, 23, 24, 25 }, Numbers(ObtTool.Listed(FakeNodes(25, false)).Nodes));
        Assert.Empty(ObtTool.Listed([]).Nodes);
    }

    /// <summary>Yellow above node 7 (7½ counts), red above node 10.</summary>
    [Theory]
    [InlineData(1, ObtTool.NodeLevel.Normal)]
    [InlineData(7, ObtTool.NodeLevel.Normal)]
    [InlineData(7.5, ObtTool.NodeLevel.Doubtful)]
    [InlineData(10, ObtTool.NodeLevel.Doubtful)]
    [InlineData(10.5, ObtTool.NodeLevel.Unreliable)]
    [InlineData(25, ObtTool.NodeLevel.Unreliable)]
    public void Level_YellowAbove7_RedAbove10(double node, ObtTool.NodeLevel level) =>
        Assert.Equal(level, ObtTool.Level(new ObtNode(node, 1, 0)));

    [Theory]
    [InlineData(-0.00503, "-0.50%")]
    [InlineData(0.0123, "+1.23%")]
    [InlineData(0, "+0.00%")]
    public void DeviationText_SignedPercentTwoDecimals(double r, string text) =>
        Assert.Equal(text, ObtTool.DeviationText(r));

    /// <summary>A shorter barrel time than the nearest node needs a shorter lead time: more powder.</summary>
    [Fact]
    public void Direction_RelativeToTheNearestNode()
    {
        var nearest = new ObtNode(4.5, 1.39, -0.005);
        Assert.Equal(ObtTool.Powder.More, ObtTool.Direction(new ObtNode(4, 1.3, 0.1), nearest));
        Assert.Equal(ObtTool.Powder.Less, ObtTool.Direction(new ObtNode(5, 1.5, 0.1), nearest));
        Assert.Equal(ObtTool.Powder.Same, ObtTool.Direction(nearest, nearest));
    }

    [SampleFact]
    public void ShotStart_AtOrAbove10PercentPmax_IsInvalid()
    {
        var load = Xml();
        var r = ObtTool.Run(load, S);
        Assert.False(ObtTool.ShotStartTooHigh(load, r));
        var high = new XDocument(load);
        high.Descendants("input").Single(e => (string?)e.Attribute("name") == "ps")
            .SetAttributeValue("value", (0.1 * r.MaxPressure).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(ObtTool.ShotStartTooHigh(high, r));
    }

    /// <summary>The smallest 0.01 grain charge whose lead time is at most the node's time.</summary>
    [SampleFact]
    public void AdjustCharge_ReachesTheNode()
    {
        var c = ObtTool.CalibrateToVelocity(Xml(), S, V(ObtTool.WithPowder(Xml(), 0.02)));
        var (w, _) = GrtLoad.Parse(c.Load!);
        var node = Obt.Nodes(w.xe, c.Result!.BulletLeadTime10Pmax, true).Last(n => n.Time < c.Result.BulletLeadTime10Pmax - 0.05);
        var a = ObtTool.AdjustCharge(c.Load!, S, node.Time);
        Assert.False(a.Failed);
        Assert.True(a.Result!.BulletLeadTime10Pmax <= node.Time);
        Assert.True(ChargeSearch.Trial(c.Load!, S, a.ChargeKg - ChargeSearch.StepKg).BulletLeadTime10Pmax > node.Time);
        Assert.True(a.ChargeKg > GrtLoad.Parse(c.Load!).P.mc);   // a shorter time: more powder
    }

    [SampleFact]
    public void AdjustCharge_Unreachable_IsGrtsError()
    {
        var load = Xml();
        Assert.True(ObtTool.AdjustCharge(load, S, 0.001).Failed);
    }

    /// <summary>A ladder step's charge (the selected box) becomes the copy's own charge, in g; the original is untouched.</summary>
    [SampleFact]
    public void WithCharge_SetsTheChargeOnACopy()
    {
        var load = Xml();
        var step = ObtTool.WithCharge(load, 45.3 * Units.Grain);
        Assert.Equal(45.3 * Units.Grain, GrtLoad.Parse(step).P.mc, 12);
        Assert.Equal(ObtTool.Run(step, S).MuzzleVelocity, ChargeSearch.Trial(load, S, 45.3 * Units.Grain).MuzzleVelocity, 9);
        Assert.NotEqual(Input(load, "mc"), Input(step, "mc"));
    }

    [Theory]
    [InlineData("/x/My load.grtload", "My load-OBT.grtload")]
    [InlineData("/x/RPR-140-HYTG-OBT-PT2-OBT.grtload", "RPR-140-HYTG-OBT-PT2-OBT-OBT.grtload")]
    [InlineData("/x/a.b [1].grtload", "a.b [1]-OBT.grtload")]
    [InlineData("/x/My load.gmpload", "My load-OBT.gmpload")]
    public void CopyName_GrtsSuffix(string path, string name) => Assert.Equal(name, ObtTool.CopyName(path));

    [SampleFact]
    public void WriteCopy_CalibratedPowderAndCharge_RestUnchanged()
    {
        var dir = Path.Combine(Path.GetTempPath(), "grt-obt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var load = Xml();
            var cal = ObtTool.WithPowder(load, 0.01);
            string path = Path.Combine(dir, "copy.grtload");
            ObtTool.WriteCopy(cal, 50 * Units.Grain, path);
            var back = XDocument.Load(path);
            Assert.Equal(Input(cal, "Ba"), Input(back, "Ba"));
            Assert.Equal(Input(cal, "k"), Input(back, "k"));
            Assert.Equal(50 * Units.Grain, GrtLoad.Val(Input(back, "mc")) / 1000, 12);
            Assert.Equal(Input(load, "xe"), Input(back, "xe"));

            ObtTool.WriteCopy(cal, null, path);   // no charge adjustment: the load's charge
            Assert.Equal(Input(load, "mc"), Input(XDocument.Load(path), "mc"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
