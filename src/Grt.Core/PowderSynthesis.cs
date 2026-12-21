// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>One quantity's target and tolerance window; 0 = not set. Units as the Result fields: bar, m/s, ms.</summary>
public readonly record struct SynthBand(double Target, double Min = 0, double Max = 0);

/// <summary>The "Via shot development" targets: pressure, velocity, barrel time, bullet lead time, the load ratio
/// window and the burnt powder minimum (fractions, 0 = not set).</summary>
public sealed record SynthTargets(SynthBand P = default, SynthBand V = default, SynthBand Bt = default,
    SynthBand Blt = default, double LvMin = 0, double LvMax = 0, double ZMin = 0)
{
    public bool Any => P.Target + V.Target + Bt.Target + Blt.Target > 0;

    /// <summary>As viasynth_Compute passes them: a missing target is the middle of its window, a target without both
    /// a min and a max is dropped, and a load ratio max under the min becomes 1. A load ratio max over
    /// <see cref="MaxLoadRatio"/> (or not a number) is capped there.</summary>
    public SynthTargets Normalized() => this with
    {
        P = Mid(P), V = Mid(V), Bt = Mid(Bt), Blt = Mid(Blt),
        LvMax = CapLv(LvMax < LvMin ? 1 : LvMax),
    };

    /// <summary>200 %: no charge fills a case twice over, so a higher "Lv max" (a typo such as 1000000 %) only
    /// makes the charge grid huge (minutes of trials, or an int overflow at 1e300).</summary>
    public const double MaxLoadRatio = 2;

    internal static double CapLv(double lv) => double.IsNaN(lv) || lv > MaxLoadRatio ? MaxLoadRatio : lv;

    static SynthBand Mid(SynthBand b)
    {
        if (b.Target == 0 && b.Min > 0 && b.Min < b.Max) b = b with { Target = (b.Min + b.Max) / 2 };
        return b.Min > 0 && b.Max > 0 ? b : b with { Target = 0 };
    }
}

/// <summary>What Analyse reads from one run. BltValid: the shot start pressure is under 10 % of Pmax.</summary>
public readonly record struct SynthSample(double P, double V, double Bt, double Blt, bool BltValid, double Lv, double Z = 0);

/// <summary>The "Discard results with …" boxes: drop a result under its target's min or over its max.</summary>
public readonly record struct SynthFilters(bool PMin = false, bool PMax = false, bool VMin = false, bool VMax = false,
    bool BtMin = false, bool BtMax = false, bool BltMin = false, bool BltMax = false, bool LvMin = false,
    bool LvMax = false, bool ZMin = false);

/// <summary>One result value's mark: it had a target (✔/✘ and a deviation), it is out of tolerance (✘), and its
/// deviation from the target in %, one decimal.</summary>
public readonly record struct SynthMark(bool Targeted, bool Out, double Deviation);

/// <summary>The marks of one result's p, v, BT, BLT, load ratio and burnt powder.</summary>
public readonly record struct SynthMarks(SynthMark P, SynthMark V, SynthMark Bt, SynthMark Blt, SynthMark Lv, SynthMark Z)
{
    public bool AnyOut => P.Out || V.Out || Bt.Out || Blt.Out || Lv.Out || Z.Out;
}

/// <summary>Charge grid in 0.01 gr: the maximum, the start and the index of the first step.</summary>
public readonly record struct SynthSteps(int Max, int Start, int FirstStep);

/// <summary>One powder's answer. Error is set (and the rest unusable) when the search failed.</summary>
public sealed record SynthResult(double ChargeKg, Result? Result, bool BottomUp, string? Error);

/// <summary>GRT's parametric powder search engine, InnerBallistikToleranceSynthesis:
/// steps the charge up (or down) with a shrinking step while Analyse holds, and keeps the last charge on the
/// 0.01 gr grid where it held. Integer hundredths of a grain keep the grid exact.</summary>
public static class PowderSynthesis
{
    static readonly int[] Steps = [5000, 3000, 2000, 1000, 500, 300, 100, 50, 10, 5, 1];
    /// <summary>The same steps in grains (GRT's table), for the tests.</summary>
    internal static double[] StepsGrain => Array.ConvertAll(Steps, s => s / 100.0);

    const double Eps = 1e-9;

    /// <summary>InitSteps: max = capacity (× Lv max) truncated to 0.1 gr; bottom-up starts at max·Lv min truncated
    /// to 0.1 gr (or 1 gr) with the first step under max/8; top-down starts at max with the first step under max/16.</summary>
    public static SynthSteps InitSteps(double capacityKg, double lvMin, double lvMax, bool bottomUp)
    {
        lvMax = SynthTargets.CapLv(lvMax);
        double maxGr = capacityKg / Units.Grain * (lvMax > 0 ? lvMax : 1);
        int max = Tenths(maxGr);
        int start = !bottomUp ? max : lvMin > 0 ? Tenths(max / 100.0 * lvMin) : 100;
        double limit = max / (bottomUp ? 8.0 : 16.0);
        int first = Array.FindIndex(Steps, s => s < limit);
        return new(max, start, first < 0 ? Steps.Length - 1 : first);
    }

    /// <summary>Grains truncated to 0.1 gr, in 0.01 gr; kept in 0 .. 20000 gr (far above any case) so the cast cannot wrap.</summary>
    static int Tenths(double grains) =>
        (int)Math.Floor(Math.Clamp(double.IsNaN(grains) ? 0 : grains, 0, MaxGrains) * 10 + Eps) * 10;

    const double MaxGrains = 20_000;

    /// <summary>mCompute_Analyse modes 1 (bottom-up) and 2 (top-down): true while some set target is still ahead and
    /// every other targeted quantity is inside its window, and the load ratio is within its bound.</summary>
    public static bool Analyse(SynthSample s, SynthTargets t, bool bottomUp)
    {
        // Bottom-up: p and v grow toward the target, BT and BLT shrink. Top-down is the mirror.
        bool Up(double x, double bound) => bottomUp ? x <= bound : x >= bound;
        bool Down(double x, double bound) => bottomUp ? x >= bound : x <= bound;
        bool Ok(double x, SynthBand b, Func<double, double, bool> f) => (b.Max > 0 && f(x, b.Max)) || (b.Min > 0 && f(x, b.Min));

        bool lvOk = bottomUp ? t.LvMax == 0 || s.Lv <= t.LvMax : t.LvMin == 0 || s.Lv >= t.LvMin;
        if (!lvOk) return false;

        bool okP = Ok(s.P, t.P, Up), okV = Ok(s.V, t.V, Up), okBt = Ok(s.Bt, t.Bt, Down);
        bool okBlt = s.BltValid && Ok(s.Blt, t.Blt, Down);

        bool Others(int skip) =>
            (skip == 0 || t.P.Target == 0 || okP) && (skip == 1 || t.V.Target == 0 || okV) &&
            (skip == 2 || t.Bt.Target == 0 || okBt) && (skip == 3 || t.Blt.Target == 0 || okBlt);

        return (t.P.Target > 0 && Up(s.P, t.P.Target) && Others(0))
            || (t.V.Target > 0 && Up(s.V, t.V.Target) && Others(1))
            || (t.Bt.Target > 0 && Down(s.Bt, t.Bt.Target) && Others(2))
            || (t.Blt.Target > 0 && s.BltValid && Down(s.Blt, t.Blt.Target) && Others(3));
    }

    /// <summary>The Compute loop: `while Analyse: last = mc; mc += step`, then back off to the last charge and take
    /// the next smaller step. The answer is the last charge where Analyse held, or null when it fails at the start.
    /// Charges outside 0 &lt; mc ≤ max fail Analyse (its gate).</summary>
    public static double? Search(Func<double, SynthSample> run, SynthTargets targets, bool bottomUp, double capacityKg,
        CancellationToken ct = default)
    {
        var steps = InitSteps(capacityKg, targets.LvMin, targets.LvMax, bottomUp);
        var seen = new Dictionary<int, bool>();
        bool Holds(int mc)
        {
            if (seen.TryGetValue(mc, out var ok)) return ok;
            ct.ThrowIfCancellationRequested();
            ok = mc > 0 && mc <= steps.Max && Analyse(run(mc / 100.0 * Units.Grain), targets, bottomUp);
            return seen[mc] = ok;
        }

        int last = steps.Start;
        if (!Holds(last)) return null;
        for (int i = steps.FirstStep; i < Steps.Length; i++)
        {
            int step = bottomUp ? Steps[i] : -Steps[i];
            while (Holds(last + step)) last += step;
        }
        return last / 100.0 * Units.Grain;
    }

    /// <summary>One powder on a load: the capacity and the direction from a run at the load's own charge, then the
    /// search. Targets are normalized here. <paramref name="trial"/> sees each charge tried and its result (GRT's
    /// live diagram); it runs on the calling thread.</summary>
    public static SynthResult Compute(XDocument load, Settings settings, SynthTargets targets, CancellationToken ct = default,
        Action<double, Result>? trial = null)
    {
        targets = targets.Normalized();
        if (!targets.Any) return Fail("Set at least one target.");
        var (w, p) = GrtLoad.Parse(load);
        if (!(p.pcd > 0)) return Fail("The powder has no bulk density.");
        var r0 = ChargeSearch.Trial(load, settings, p.mc);
        // the capacity is pcd·Vb whatever the charge (GRT's InitSteps): a load with no charge yet is probed at 1 gr
        var (probeKg, probe) = p.mc > 0 ? (p.mc, r0) : (Units.Grain, ChargeSearch.Trial(load, settings, Units.Grain));
        if (!(probe.LoadRatio > 0) || !double.IsFinite(probe.LoadRatio)) return Fail(NoCaseVolume);
        double capacity = probeKg / probe.LoadRatio;
        bool bottomUp = targets.LvMin > 0 || r0.MaxPressure > 1.3 * w.pMaxZul;

        SynthSample Run(double kg)
        {
            var r = ChargeSearch.Trial(load, settings, kg);
            trial?.Invoke(kg, r);
            return new(r.MaxPressure, r.MuzzleVelocity, r.MuzzleTime, r.BulletLeadTime10Pmax,
                w.ps < 0.1 * r.MaxPressure, r.LoadRatio);   // BLT is invalid when the shot starts above 10 % Pmax
        }
        if (Search(Run, targets, bottomUp, capacity, ct) is not { } charge)
            return new(0, null, bottomUp, "No charge meets the targets.");
        return new(charge, ChargeSearch.Trial(load, settings, charge), bottomUp, null);
    }

    /// <summary>synth.ReadResultsRounded: p 0 decimals, v 1, BT and BLT 4 (ms), load ratio 5; z as is.</summary>
    public static SynthSample Rounded(Result r, double ps) => new(Math.Round(r.MaxPressure), Math.Round(r.MuzzleVelocity, 1),
        Math.Round(r.MuzzleTime, 4), Math.Round(r.BulletLeadTime10Pmax, 4), ps < 0.1 * r.MaxPressure,
        Math.Round(r.LoadRatio, 5), r.z);

    /// <summary>SynthResultCheckFilters_IsValid on a rounded sample: each box on a targeted row drops a value
    /// strictly past its bound. The load ratio max needs a load ratio min; z is compared at 2 decimals; a BLT box
    /// also drops an invalid BLT. GRT tests the BLT boxes against the BT window, which reads as a slip; the BLT
    /// window is used here.</summary>
    public static bool IsValid(SynthSample s, SynthTargets t, SynthFilters f)
    {
        bool Bad(double x, SynthBand b, bool min, bool max) => b.Target > 0 && ((min && x < b.Min) || (max && x > b.Max));
        if (Bad(s.P, t.P, f.PMin, f.PMax) || Bad(s.V, t.V, f.VMin, f.VMax) || Bad(s.Bt, t.Bt, f.BtMin, f.BtMax))
            return false;
        if (t.Blt.Target > 0 && (f.BltMin || f.BltMax) && (!s.BltValid || Bad(s.Blt, t.Blt, f.BltMin, f.BltMax)))
            return false;
        if (t.LvMin > 0 && ((f.LvMin && s.Lv < t.LvMin) || (f.LvMax && t.LvMax > 0 && s.Lv > t.LvMax))) return false;
        return !(t.ZMin > 0 && f.ZMin && Math.Round(s.Z, 2) < Math.Round(t.ZMin, 2));
    }

    /// <summary>SynthResultDisplayValues_Create's marks on a rounded sample. The load ratio and z only check their
    /// min, and their deviation is Min(min, x) / min, so never positive. An invalid BLT is always out.</summary>
    public static SynthMarks Marks(SynthSample s, SynthTargets t)
    {
        static double Dev(double ratio) => Math.Round((ratio - 1) * 100, 1);
        static SynthMark Band(double x, SynthBand b) => b.Target > 0
            ? new(true, (b.Min > 0 && x < b.Min) || (b.Max > 0 && x > b.Max), Dev(x / b.Target)) : default;
        static SynthMark Floor(double x, double min, bool @out) => min > 0 ? new(true, @out, Dev(Math.Min(min, x) / min)) : default;

        return new(Band(s.P, t.P), Band(s.V, t.V), Band(s.Bt, t.Bt),
            s.BltValid ? Band(s.Blt, t.Blt) : new(false, true, 0),
            Floor(s.Lv, t.LvMin, s.Lv < t.LvMin),
            Floor(s.Z, t.ZMin, Math.Round(s.Z, 2) < Math.Round(t.ZMin, 2)));
    }

    /// <summary>The color step of a deviation (helper): |d| under 1, 3, 5, 10, 20 %, else (or NaN) 5.</summary>
    public static int DeviationBand(double deviation)
    {
        double d = Math.Abs(deviation);
        return d < 1 ? 0 : d < 3 ? 1 : d < 5 ? 2 : d < 10 ? 3 : d < 20 ? 4 : 5;
    }

    /// <summary>A copy of the load with a propellant row's data in it; the load itself is untouched.</summary>
    public static XDocument WithPropellant(XDocument load, Func<string, string> get)
    {
        var doc = new LoadDocument(new XDocument(load));
        DbEntry.Apply("propellant", get, doc);
        return doc.Xml;
    }

    /// <summary>The error of a case with no room for powder (no case volume, or the bullet fills it): no powder can
    /// be searched on that load.</summary>
    public const string NoCaseVolume = "The case has no volume for powder.";

    static SynthResult Fail(string error) => new(0, null, false, error);
}
