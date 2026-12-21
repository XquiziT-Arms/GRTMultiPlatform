// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Sample load 006; the GRT numbers are from screenshots on the Windows PC (spec table).</summary>
public class ChargeSearchTests
{
    static readonly Settings S = new();
    static XDocument Xml() => XDocument.Load(Repo.Load("006 "));
    static double Psi(double v) => v * UnitCatalog.Psi.Factor;
    static double Fps(double v) => v * Units.Foot;
    static double Grains(ChargeSearchResult r) => Math.Round(r.ChargeKg / Units.Grain, 2);

    static ChargeSearchResult Find(ChargeTargets t, CancellationToken ct = default) => ChargeSearch.Find(Xml(), S, t, ct);

    [SampleFact]
    public void Pmax_MatchesGrt()
    {
        var r = Find(new(MaxPressure: Psi(54244)));
        Assert.False(r.Failed);
        Assert.Equal(57.37, Grains(r));
        Assert.Equal(ChargeLimit.MaxPressure, r.StoppedBy);
    }

    [SampleFact]
    public void MuzzleVelocity_MatchesGrt()
    {
        var r = Find(new(MuzzleVelocity: Fps(2950)));
        Assert.Equal(58.68, Grains(r));
        Assert.Equal(ChargeLimit.MuzzleVelocity, r.StoppedBy);
    }

    [SampleFact]
    public void BarrelTime_MatchesGrt()
    {
        var r = Find(new(BarrelTime: 1.50));
        Assert.InRange(Grains(r), 59.83, 59.85);
        Assert.Equal(ChargeLimit.BarrelTime, r.StoppedBy);
    }

    public static TheoryData<ChargeLimit> Limits => new()
        { ChargeLimit.LoadRatio, ChargeLimit.MaxPressure, ChargeLimit.MuzzleVelocity, ChargeLimit.BarrelTime, ChargeLimit.BulletLeadTime };

    static ChargeTargets One(ChargeLimit l) => l switch
    {
        ChargeLimit.LoadRatio => new(LoadRatio: 0.98),
        ChargeLimit.MaxPressure => new(MaxPressure: Psi(54244)),
        ChargeLimit.MuzzleVelocity => new(MuzzleVelocity: Fps(2950)),
        ChargeLimit.BarrelTime => new(BarrelTime: 1.50),
        _ => new(BulletLeadTime: 1.45),
    };

    [SampleTheory, MemberData(nameof(Limits))]
    public void EachTarget_ReachedAtResult_NotOneStepBelow(ChargeLimit limit)
    {
        var t = One(limit);
        var r = Find(t);
        Assert.False(r.Failed);
        Assert.Equal(limit, r.StoppedBy);
        Assert.Contains(limit, ChargeSearch.Reached(t, r.Result!));
        Assert.Empty(ChargeSearch.Reached(t, ChargeSearch.Trial(Xml(), S, r.ChargeKg - ChargeSearch.StepKg)));
    }

    [SampleFact]
    public void TwoTargets_FirstReachedWins()   // GRT gives 59.84; we stop at the first (spec, deliberate difference)
    {
        var r = Find(new(MuzzleVelocity: Fps(2950), BarrelTime: 1.50));
        Assert.Equal(58.68, Grains(r));
        Assert.Equal(ChargeLimit.MuzzleVelocity, r.StoppedBy);
    }

    [SampleFact]
    public void NoTargets_Error() => Assert.Equal(ChargeSearchFailure.NoTarget, Find(new()).Failure);

    [SampleFact]
    public void Unreachable_Error() =>
        Assert.Equal(ChargeSearchFailure.NotReached, Find(new(MuzzleVelocity: Fps(99999))).Failure);

    [SampleFact]
    public void ReachedAtSmallestCharge_Error() =>   // LR 0.166 % already at 0.10 gr
        Assert.Equal(ChargeSearchFailure.ReachedAtSmallest, Find(new(LoadRatio: 0.001)).Failure);

    [SampleFact]
    public void Cancelled_Error()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Equal(ChargeSearchFailure.Cancelled, Find(new(MuzzleVelocity: Fps(2950)), cts.Token).Failure);
    }

    [SampleFact]
    public void LadderInLoad_DoesNotChangeTheAnswer()
    {
        var doc = new LoadDocument(Xml());   // 006 has the ladder on
        doc.SetNumber("propellant", "laddercnt", 1);
        var off = ChargeSearch.Find(doc.Snapshot(), S, new(MuzzleVelocity: Fps(2950)));
        Assert.Equal(Grains(Find(new(MuzzleVelocity: Fps(2950)))), Grains(off));
    }

    [SampleFact]
    public void InvalidRun_ReachesOnlyLoadRatio()   // 87 gr: zeros with invalid flags, LR 1.444
    {
        var r = ChargeSearch.Trial(Xml(), S, 87 * Units.Grain);
        var all = new ChargeTargets(1.0, 1.0, 1.0, 99.0, 99.0);
        Assert.Equal(new[] { ChargeLimit.LoadRatio }, ChargeSearch.Reached(all, r));
    }
}
