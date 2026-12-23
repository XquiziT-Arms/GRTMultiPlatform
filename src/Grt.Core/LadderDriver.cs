// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>One ladder run. Compare is GRT's result at the step's charge, as <see cref="ComputeOutcome.Compare"/> is for
/// the load: only in BNP1 mode with Compare with GRT on and both sides with numbers, else null.</summary>
public sealed record LadderStep(int Index, double ChargeKg, Result Result, Result? Compare = null);

/// <summary>Main is the load itself; Steps are the ladder runs in GRT's order (empty when
/// the ladder is off); Note explains why steps were not computed. MaxAllowedPressure is the
/// load's caliber pMaxZul in bar (0 = not set); MainChargeKg is the load's own charge; Compare is GRT's result for
/// the load, only in BNP1 mode with Compare with GRT on and a GRT result with numbers (else null); each ladder step
/// carries its own. Ahead is the speed caution (<see cref="ChronoVsSim.Ahead(XDocument, Settings, CancellationToken)"/>):
/// set by the workspace's compute when the load's measured strings run well ahead of the model, else null.</summary>
public sealed record ComputeOutcome(Result Main, IReadOnlyList<LadderStep> Steps, string? Note = null,
    double MaxAllowedPressure = 0, double MainChargeKg = 0, Result? Compare = null, SpeedAhead? Ahead = null);

/// <summary>Port of InnerBallistikCore.Compute: when laddercnt ≥ 2 and
/// laddermc > 0, one run per ladder step (the load's saved &lt;laddersteps&gt; gaps, else laddermc each)
/// with that charge and the ladder switched off, then the load itself.</summary>
public static class LadderDriver
{
    /// <summary>Most ladder steps run besides the load itself. GRT runs 9; we allow 14 so a ladder has up to 15 charges.</summary>
    public const int MaxSteps = 14;

    public static ComputeOutcome Compute(XDocument load, Settings settings) => Compute(load, settings, null);

    /// <param name="grtRun">Replaces the GRT run of Compare with GRT (tests).</param>
    public static ComputeOutcome Compute(XDocument load, Settings settings, Func<XDocument, Settings, Result>? grtRun) =>
        Compute(load, settings, grtRun, CancellationToken.None);

    /// <summary>As <see cref="Compute(XDocument, Settings, Func{XDocument, Settings, Result})"/>; <paramref name="ct"/>
    /// stops it between ladder steps (OperationCanceledException), so a stale compute does not run every step.
    /// The numbers of a run that finishes are the same.</summary>
    public static ComputeOutcome Compute(XDocument load, Settings settings, Func<XDocument, Settings, Result>? grtRun,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (main, compare) = RunMain(load, settings, grtRun);
        var (w, p) = GrtLoad.Parse(load);
        double pMax = w.pMaxZul, mc = p.mc;
        var custom = GrtLoad.LadderSteps(load);
        if (custom is null)
            return new(main, [], "The saved ladder steps (<laddersteps>) could not be read.", pMax, mc, compare);
        var charges = StepCharges(p, custom);

        var steps = new List<LadderStep>(charges.Count);
        for (int i = 0; i < charges.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var (r, cmp) = RunMain(load, settings, grtRun, Charge(charges[i]));
            steps.Add(new(i, charges[i], r, cmp));
        }
        return new(main, steps, MaxAllowedPressure: pMax, MainChargeKg: mc, Compare: compare);
    }

    /// <summary>The load's own result (with <paramref name="adjust"/>, a ladder step's) and, in BNP1 mode with Compare
    /// with GRT on, GRT's answer at the same charge (null when either side has no numbers). every
    /// ladder step is compared, not only the load.</summary>
    static (Result Main, Result? Compare) RunMain(XDocument load, Settings settings, Func<XDocument, Settings, Result>? grtRun,
        Action<Propellant>? adjust = null)
    {
        if (!settings.CompareGrt || settings.Model != InteriorModel.Bnp1) return (Interior.Run(load, settings, adjust), null);
        var (bnp1, grt) = Interior.RunBoth(load, settings, grtRun, adjust);
        static bool Ok(Result r) => !(r.invalidData || r.invalidPressure || r.invalidPropellant);
        return (bnp1, Ok(bnp1) && Ok(grt) ? grt : null);   // no compare data when either side has no numbers
    }

    /// <summary>Charge (kg) of each ladder step in run order; empty when the ladder is off.
    /// Formula: <paramref name="customSteps"/> are the saved gaps (kg) when the
    /// load has its own steps; otherwise every gap is laddermc. Either way there are min(laddercnt − 1, MaxSteps)
    /// steps, as GRT's Count(laddercnt − 1): extra saved gaps are not run, missing ones are 0 (an error step).</summary>
    public static IReadOnlyList<double> StepCharges(Propellant p, IReadOnlyList<double>? customSteps = null) =>
        p.laddercnt < 2 || !(p.laddermc > 0) ? [] : Charges(p.mc, Gaps(p, customSteps));

    /// <summary>GRT's kErr_laddermc check, which marks the powder mass row: with
    /// laddercnt &gt; 1, the gap is not above 0 or gap × laddercnt reaches mc; or a custom step has an error.</summary>
    public static bool LadderError(Propellant p, IReadOnlyList<double>? customSteps = null)
    {
        if (p.laddercnt > 1 && (!(p.laddermc > 0) || p.laddermc * p.laddercnt >= p.mc)) return true;
        return customSteps is { Count: > 0 } && StepErrors(p.mc, Gaps(p, customSteps)).Any(e => e);
    }

    /// <summary>The gaps (kg) of the min(laddercnt − 1, MaxSteps) steps: the saved ones (Abs, as Gradation stores;
    /// a missing one is 0), else laddermc each.</summary>
    static double[] Gaps(Propellant p, IReadOnlyList<double>? customSteps)
    {
        int count = Math.Clamp(p.laddercnt - 1, 0, MaxSteps);
        return customSteps is { Count: > 0 }
            ? Enumerable.Range(0, count).Select(i => i < customSteps.Count ? Math.Abs(customSteps[i]) : 0).ToArray()
            : Enumerable.Repeat(Math.Abs(p.laddermc), count).ToArray();
    }

    /// <summary>Step charges (kg) for gaps (kg) taken as given: GRT's CheckValues + Charge. A step whose gap is
    /// not above 0, or whose charge would not be above 0, has charge 0 and leaves the running charge alone.</summary>
    public static double[] Charges(double mc, IReadOnlyList<double> gaps)
    {
        var errors = StepErrors(mc, gaps);
        var charges = new double[gaps.Count];
        double run = mc;
        for (int i = 0; i < charges.Length; i++)
            if (!errors[i]) { run -= gaps[i]; charges[i] = run; }   // HasValueError(i): GRT runs mc = 0, running mc unchanged
        return charges;
    }

    /// <summary>GRT's CheckValues, with GMP's charge check: HasValueError(i) ⇔ gap ≤ 0 (or NaN), or the
    /// step's charge, mc − Σ of the positive gaps so far, is not above 0. GRT only errs when mc &gt; 0 and that charge is
    /// below 0, so with mc 0 it ran −3 g, −6 g … as real loads; the solver now marks a
    /// charge ≤ 0 invalid, and this marks the step.</summary>
    static bool[] StepErrors(double mc, IReadOnlyList<double> gaps)
    {
        var errors = new bool[gaps.Count];
        double rem = mc;
        for (int i = 0; i < errors.Length; i++)
        {
            double g = gaps[i];
            if (g > 0) rem -= g;
            errors[i] = !(g > 0) || !(rem > 0);
        }
        return errors;
    }

    /// <summary>The load run once with charge <paramref name="chargeKg"/> and the ladder switched off, as one ladder step.</summary>
    public static Result RunAt(XDocument load, Settings settings, double chargeKg) =>
        Interior.Run(load, settings, Charge(chargeKg));

    /// <summary>Sets one ladder step's charge, with the ladder switched off.</summary>
    static Action<Propellant> Charge(double chargeKg) => p =>
    {
        p.mc = chargeKg;
        p.laddercnt = 1;
        p.laddermc = 0;
    };
}
