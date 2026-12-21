// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

public enum ChargeLimit { LoadRatio, MaxPressure, MuzzleVelocity, BarrelTime, BulletLeadTime }

/// <summary>Null = target not set. Each target is in the unit of the Result field it is compared with:
/// LoadRatio fraction, MaxPressure bar, MuzzleVelocity m/s, MuzzleTime ms, BulletLeadTime10Pmax ms.</summary>
public sealed record ChargeTargets(double? LoadRatio = null, double? MaxPressure = null, double? MuzzleVelocity = null,
    double? BarrelTime = null, double? BulletLeadTime = null)
{
    public bool Any => LoadRatio != null || MaxPressure != null || MuzzleVelocity != null || BarrelTime != null || BulletLeadTime != null;
}

/// <summary>Error is set (and ChargeKg/Result unusable) when no answer was found.</summary>
/// <summary>Why the search found no charge (None: it did); the app words it.</summary>
public enum ChargeSearchFailure { None, NoTarget, NotReached, ReachedAtSmallest, Cancelled }

public sealed record ChargeSearchResult(double ChargeKg, ChargeLimit? StoppedBy, Result? Result, ChargeSearchFailure Failure)
{
    public bool Failed => Failure != ChargeSearchFailure.None;
}

/// <summary>GRT's "Assist - Propellant Mass" (spec): the smallest charge on a 0.01 grain grid where the
/// first target is reached. Only a window of charges gives valid runs (load 006: about 16–73 gr), so no bisection:
/// a 0.10 gr scan up from 0.10 gr, then each 0.01 gr step after the last miss. About 0.5 ms a run.</summary>
public static class ChargeSearch
{
    public const double StepKg = Units.Grain / 100;
    const int First = 10;    // 0.10 gr
    const int Coarse = 10;   // 0.10 gr
    const int MaxSteps = 1_000_000;   // 10 000 gr: far beyond any case

    public static ChargeSearchResult Find(XDocument load, Settings settings, ChargeTargets targets, CancellationToken ct = default)
    {
        if (!targets.Any) return Fail(ChargeSearchFailure.NoTarget);
        try
        {
            Result Run(int step) { ct.ThrowIfCancellationRequested(); return Trial(load, settings, step * StepKg); }

            double lr1 = Run(100).LoadRatio;   // the load ratio is linear in the charge
            if (!(lr1 > 0)) return Fail(ChargeSearchFailure.NotReached);
            double lastD = Math.Ceiling(1.5 / lr1 * 100);   // 150 % load ratio
            if (!(lastD < MaxSteps)) return Fail(ChargeSearchFailure.NotReached);
            int last = (int)lastD;

            if (Reached(targets, Run(First)).Count > 0) return Fail(ChargeSearchFailure.ReachedAtSmallest);
            for (int miss = First; miss < last;)
            {
                int next = Math.Min(miss + Coarse, last);
                if (Reached(targets, Run(next)).Count == 0) { miss = next; continue; }
                for (int s = miss + 1; s <= next; s++)
                {
                    var r = Run(s);
                    var hit = Reached(targets, r);
                    if (hit.Count > 0) return new(s * StepKg, hit[0], r, ChargeSearchFailure.None);
                }
            }
            return Fail(ChargeSearchFailure.NotReached);
        }
        catch (OperationCanceledException) { return Fail(ChargeSearchFailure.Cancelled); }
    }

    /// <summary>One engine run of the load with this charge, ladder off (the LadderDriver.Run pattern).</summary>
    public static Result Trial(XDocument load, Settings settings, double chargeKg)
    {
        return Interior.Run(load, settings, p =>
        {
            p.mc = chargeKg;
            p.laddercnt = 1;
            p.laddermc = 0;
        });
    }

    /// <summary>The set targets this run reaches, in ChargeLimit order. The load ratio is set on every run; the
    /// others only count when the projectile leaves the barrel with valid numbers.</summary>
    public static IReadOnlyList<ChargeLimit> Reached(ChargeTargets t, Result r)
    {
        var hit = new List<ChargeLimit>();
        if (t.LoadRatio is { } lr && r.LoadRatio >= lr) hit.Add(ChargeLimit.LoadRatio);
        if (r.invalidData || r.invalidPressure || r.invalidPropellant || !(r.MuzzleVelocity > 0)) return hit;
        if (t.MaxPressure is { } p && r.MaxPressure >= p) hit.Add(ChargeLimit.MaxPressure);
        if (t.MuzzleVelocity is { } v && r.MuzzleVelocity >= v) hit.Add(ChargeLimit.MuzzleVelocity);
        if (t.BarrelTime is { } bt && r.MuzzleTime <= bt) hit.Add(ChargeLimit.BarrelTime);
        if (t.BulletLeadTime is { } blt && r.BulletLeadTime10Pmax <= blt) hit.Add(ChargeLimit.BulletLeadTime);
        return hit;
    }

    static ChargeSearchResult Fail(ChargeSearchFailure why) => new(0, null, null, why);
}
