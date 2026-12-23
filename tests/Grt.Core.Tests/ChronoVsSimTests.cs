// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Chrono vs Sim: each measured charge against the load simulated at that charge.</summary>
public class ChronoVsSimTests
{
    static readonly Settings S = new() { HalfNodes = true };

    static XDocument Load006() => XDocument.Load(Repo.Load("006 "));

    static Charge C(string name, double kg, params double[] v) =>
        new(name, kg, "", true, v.Select((x, i) => new Shot($"Shot #{i + 1}", x, 0, "")).ToList());

    [SampleFact]
    public void SimAtEachCharge_MatchesTheLadderRun()
    {
        var load = Load006();
        var ladder = LadderDriver.Compute(load, S);
        var step = ladder.Steps[1];
        var r = ChronoVsSim.Compute(load, S, [C("A", step.ChargeKg, 800, 810, 805)], TestContext.Current.CancellationToken);
        var row = Assert.Single(r.Rows);
        Assert.Equal(step.Result.MuzzleVelocity, row.SimMs!.Value, 9);
        Assert.Equal(805, row.MeasuredMs, 9);
        Assert.Equal(5, row.SdMs!.Value, 9);
        Assert.Equal(10, row.EsMs, 9);
        Assert.Equal(3, row.Shots);
        Assert.Equal(805 - step.Result.MuzzleVelocity, row.DiffMs!.Value, 9);
    }

    [SampleFact]
    public void MeanOffset_AndBest_LowestSdWithTwoShotsOrMore()
    {
        var load = Load006();
        var mc = LadderDriver.Compute(load, S).MainChargeKg;
        var r = ChronoVsSim.Compute(load, S,
            [C("A", mc, 800, 820), C("B", mc - 1e-4, 790, 792), C("One", mc - 2e-4, 780)], TestContext.Current.CancellationToken);
        Assert.Equal(3, r.Rows.Count);
        Assert.Equal("B", r.Best?.Name);   // "One" has no SD
        Assert.Equal(3, r.Matched);
        Assert.Equal(r.Rows.Average(x => x.DiffMs!.Value), r.MeanOffsetMs!.Value, 9);
    }

    [SampleFact]
    public void ChargesWithoutMassOrVelocity_AreLeftOut_ExcludedShotsToo()
    {
        var load = Load006();
        var mc = LadderDriver.Compute(load, S).MainChargeKg;
        var excluded = new Charge("X", mc, "", true, [new Shot("1", 800, 0, ""), new Shot("2", 900, 0, "", Excluded: true)]);
        var r = ChronoVsSim.Compute(load, S, [C("NoMass", 0, 800, 810), C("NoShots", mc), C("Zero", mc, 0), excluded], TestContext.Current.CancellationToken);
        var row = Assert.Single(r.Rows);
        Assert.Equal(("X", 1, 800.0), (row.Name, row.Shots, row.MeasuredMs));
        Assert.Null(row.SdMs);
        Assert.Null(r.Best);
    }

    [SampleFact]   // a charge the sim can't run is kept, without a sim, and left out of the offset
    public void ChargeWithAnInvalidSimRun_KeptWithoutSim_LeftOutOfTheOffset()
    {
        var load = Load006();
        var mc = LadderDriver.Compute(load, S).MainChargeKg;
        var r = ChronoVsSim.Compute(load, S, [C("Ok", mc, 800, 810), C("Tiny", 0.1 * 6.479891e-5, 300)], TestContext.Current.CancellationToken);
        Assert.Equal(2, r.Rows.Count);
        var tiny = r.Rows.Single(x => x.Name == "Tiny");
        Assert.Null(tiny.SimMs);
        Assert.Null(tiny.DiffMs);
        Assert.Equal(1, r.Matched);
        Assert.Equal(r.Rows.Single(x => x.Name == "Ok").DiffMs!.Value, r.MeanOffsetMs!.Value, 9);
    }

    [Fact]
    public void NoCharges_EmptyResult()
    {
        var r = ChronoVsSim.Compute(new XDocument(), S, [], TestContext.Current.CancellationToken);
        Assert.Empty(r.Rows);
        Assert.Null(r.MeanOffsetMs);
        Assert.Equal(0, r.Matched);
    }

    [Fact]
    public void Usable_NeedsAMassAndAVelocity()
    {
        Assert.False(ChronoVsSim.Usable([C("a", 0, 800), C("b", 0.003)]));
        Assert.True(ChronoVsSim.Usable([C("a", 0.003, 800)]));
    }
}
