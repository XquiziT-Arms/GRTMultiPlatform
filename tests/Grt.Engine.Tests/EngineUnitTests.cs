// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Engine.Tests;

/// <summary>Small units the 98-load validation only covers indirectly: Val, the curve densifier and OBT nodes.</summary>
public sealed class EngineUnitTests
{
    [Theory]
    [InlineData("1.5", 1.5)]
    [InlineData(" -3.5e2x", -350)]
    [InlineData("1.2.3", 1.2)]
    [InlineData("1e", 1)]
    [InlineData("&hFF", 255)]
    [InlineData("&o17", 15)]
    [InlineData("&b101", 5)]
    [InlineData("abc", 0)]
    [InlineData(".", 0)]
    [InlineData("", 0)]
    public void Val_ParsesLongestNumericPrefix(string s, double want) => Assert.Equal(want, GrtLoad.Val(s));

    [Fact]
    public void CatmullRom_HitsInnerPointsAndIsLinearOnALine()
    {
        Assert.Equal(3, Solver.CatmullRom(1, 3, 7, 2, 0), 12);
        Assert.Equal(7, Solver.CatmullRom(1, 3, 7, 2, 1), 12);
        Assert.Equal(1.25, Solver.CatmullRom(0, 1, 2, 3, 0.25), 12);
    }

    [Fact]
    public void Densify_SamplesEachSegmentAndRejectsAbsurdOnes()
    {
        Assert.Empty(Solver.Densify([])!);
        Assert.Empty(Solver.Densify([(0, 0)])!);
        var dense = Solver.Densify([(0, 0), (10, 0)])!;
        Assert.Equal(10, dense.Count); // n = |P0-P3| = 10 samples, t = 0 .. 0.9
        Assert.Equal((0.0, 0.0), dense[0]);
        Assert.All(dense, p => Assert.Equal(0, p.y));
        Assert.True(dense.Zip(dense.Skip(1)).All(q => q.Second.x > q.First.x));
        Assert.Null(Solver.Densify([(0, 0), (0, 1e6)]));
    }

    [Fact]
    public void ObtNodes_CountNamesAndNearest()
    {
        Assert.Empty(Obt.Nodes(0, 1, false));
        Assert.Empty(Obt.Nodes(0.6, 0, false));
        Assert.Null(Obt.Nearest([]));
        Assert.Equal(32, Obt.Nodes(0.6, 1, false).Count);
        var half = Obt.Nodes(0.6, 1, true);
        Assert.Equal(63, half.Count);
        Assert.Equal("#4 ½", half.Single(n => n.Number == 4.5).Name);
        Assert.Equal("#-6", half[0].Name);
        var best = Obt.Nearest(half)!;
        Assert.Equal(half.Min(n => Math.Abs(n.Deviation)), Math.Abs(best.Deviation));
    }

    /// <summary>A half-node is N + ½ in Long's formula with the constants of the node below, as Gordon's works it
    /// out, not the time halfway between its neighbours (600 mm: node 4 1.0848, node 4½ 1.1356, node 5 1.2091 ms; the
    /// midpoint would be 1.1469). The help says so.</summary>
    [Fact]
    public void ObtHalfNode_IsLongsFormulaAtNPlusHalf_NotTheMidpoint()
    {
        var half = Obt.Nodes(0.6, 1, true);
        double T(double n) => half.Single(x => x.Number == n).Time;
        double L = 0.6 / 0.0254;
        Assert.Equal(0.0439015873 + 4.5 * -0.002401881 + L * (0.0268380952 + 4.5 * 0.00440803571), T(4.5), 12);
        Assert.Equal(1.0848, T(4), 4);
        Assert.Equal(1.1356, T(4.5), 4);
        Assert.Equal(1.2091, T(5), 4);
        Assert.True(Math.Abs(T(4.5) - (T(4) + T(5)) / 2) > 0.01);
    }

    // No gas (mc 0) or no/negative muzzle pressure gives no outflow, not NaN/Infinity
    [Theory]
    [InlineData(0.0, 85e5)]
    [InlineData(0.0025, -1e5)]
    [InlineData(0.0025, 0.0)]
    [InlineData(-1e-9, 85e5)]
    public void GasOutflow_NoGasOrPressure_IsZero(double mc, double pm) =>
        Assert.Equal(0, Solver.GasOutflowVelocity(1.25, 5e-5, pm, mc));

    [Fact]
    public void GasOutflow_Normal_IsPositiveAndFinite()
    {
        double v = Solver.GasOutflowVelocity(1.25, 5e-5, 85e6, 0.0025);
        Assert.True(double.IsFinite(v) && v > 0, v.ToString());
    }

    // Any non-finite summary value (recoil, outflow, times) flags the result
    [Theory]
    [InlineData(nameof(Result.RecoilImpulse))]
    [InlineData(nameof(Result.RecoilEnergy))]
    [InlineData(nameof(Result.RecoilAcceleration))]
    [InlineData(nameof(Result.RecoilForce))]
    [InlineData(nameof(Result.OutflowVelocity))]
    [InlineData(nameof(Result.MuzzleTime))]
    [InlineData(nameof(Result.Pmax10Time))]
    [InlineData(nameof(Result.BulletLeadTime10Pmax))]
    public void SummaryFinite_FalseForANonFiniteField(string field)
    {
        var r = new Result();
        Assert.True(Solver.SummaryFinite(r));
        typeof(Result).GetField(field)!.SetValue(r, double.NaN);
        Assert.False(Solver.SummaryFinite(r));
        typeof(Result).GetField(field)!.SetValue(r, double.PositiveInfinity);
        Assert.False(Solver.SummaryFinite(r));
    }

    [Fact]
    public void SummaryFinite_ChecksPointTimes()
    {
        var r = new Result();
        r.Points.Add(new ResultPoint { time = double.PositiveInfinity });
        Assert.False(Solver.SummaryFinite(r));
    }

    /// <summary>GRT's editUpdate_gdepthc: a boattail's tail is not held, nothing else
    /// is cut; no neck clamp.</summary>
    [Theory]
    [InlineData(0, 0.0108, 0.003, 0.0108)]     // flatbase: the seating depth
    [InlineData(1, 0.0108, 0.003, 0.0108)]     // hollowbase: the seating depth
    [InlineData(2, 0.0108, 0.003, 0.0078)]     // boattail: less the tail
    [InlineData(2, 0.0108, 0.0, 0.0108)]       // boattail without a tail length
    [InlineData(2, 0.002, 0.003, 0.0)]         // tail longer than the seating depth: 0
    [InlineData(0, -0.001, 0.0, -0.001)]       // flatbase keeps GRT's sign (no Max there)
    [InlineData(2, 0.02, 0.003, 0.017)]        // base past the neck (in the shoulder): not clamped
    public void GuidedSeatingDepth_AsGrtsListWorksItOut(int tailType, double gdepth, double tailH, double want) =>
        Assert.Equal(want, Geometry.GuidedSeatingDepth(gdepth, tailType, tailH), 12);

    /// <summary>The cell's percentage: guided depth over the neck (case length less L2), rounded half away from zero;
    /// none without a neck.</summary>
    [Theory]
    [InlineData(0.0078, 0.04877, 0.0418, 112)]      // base in the shoulder
    [InlineData(0.003, 0.04877, 0.0418, 43)]
    [InlineData(0.03125, 0.5, 0.25, 13)]            // 12.5 rounds up
    [InlineData(-0.03125, 0.5, 0.25, -13)]          // and away from zero
    [InlineData(0.0, 0.5, 0.25, 0)]
    public void GuidedSeatingDepthPercent_IsOfTheNeck(double gdepthc, double caselen, double caselenL2, int want) =>
        Assert.Equal(want, Geometry.GuidedSeatingDepthPercent(gdepthc, caselen, caselenL2));

    [Theory]
    [InlineData(0.04877, 0.0)]       // no L2: GRT shows no percentage
    [InlineData(0.04877, 0.04877)]   // neck 0
    [InlineData(0.04877, 0.05)]      // L2 past the case length
    [InlineData(0.0, -0.001)]
    public void GuidedSeatingDepthPercent_NeedsANeck(double caselen, double caselenL2) =>
        Assert.Null(Geometry.GuidedSeatingDepthPercent(0.005, caselen, caselenL2));
}
