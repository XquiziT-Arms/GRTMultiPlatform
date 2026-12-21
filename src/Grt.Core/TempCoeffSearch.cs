// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>Velocities in m/s. Error is set (and Tcc/Tch unusable) when no fit was found.</summary>
/// <summary>Why the fit found no coefficients (None: it did); the app words it.</summary>
public enum TempCoeffFailure { None, NoValidResult, NoCold, NoHot }

public sealed record TempCoeffResult(double Tcc, double Tch, TempCoeffFailure Failure)
{
    public bool Failed => Failure != TempCoeffFailure.None;
}

/// <summary>GRT's "Propellant Temperature Coefficients" (AssistPtWin).
/// gap = model velocity at 21 °C − measured normal velocity. tcc is bisected so the run at the cold temperature gives
/// cold velocity + gap, then tch the same at the hot temperature with that tcc. The velocity rises steadily with tcc
/// below 21 °C and with tch above it (BaPt), so bisection finds the one match.</summary>
public static class TempCoeffSearch
{
    public const double Reference = 21;   // °C, BaPt's reference temperature
    public const double Min = -0.5, Max = 0.5;
    /// <summary>The engine's standard tch, held during the cold fit.</summary>
    public const double DefaultTch = Solver.DefaultTch;

    public static TempCoeffResult Fit(XDocument load, Settings settings,
        double coldT, double coldV, double normalV, double hotT, double hotV)
    {
        double Velocity(double t, double tcc, double tch)
        {
            var r = Trial(load, settings, t, tcc, tch);
            return r.invalidData || !(r.MuzzleVelocity > 0) ? 0 : r.MuzzleVelocity;
        }

        double reference = Velocity(Reference, 0, DefaultTch);
        if (reference <= 0) return new(0, 0, TempCoeffFailure.NoValidResult);
        double gap = reference - normalV;
        // Below about −61 °C a tcc of Min would make Ba negative, where the engine gives large velocities again: keep
        // tcc above −41/|dT| (BaPt's factor 1 + tcc·dT/(−41) stays positive).
        double coldMin = coldT < Reference ? Math.Max(Min, -41 / (Reference - coldT) + 1e-3) : Min;
        if (Solve(c => Velocity(coldT, c, DefaultTch), coldMin, coldV + gap) is not { } tcc)
            return new(0, 0, TempCoeffFailure.NoCold);
        if (Solve(h => Velocity(hotT, tcc, h), Min, hotV + gap) is not { } tch)
            return new(tcc, 0, TempCoeffFailure.NoHot);
        return new(tcc, tch, TempCoeffFailure.None);
    }

    /// <summary>The coefficient in [min, Max] whose run gives the target; null when there is none. Runs without a
    /// velocity count as 0, so the velocity can jump from 0 straight to a few hundred m/s: a target inside the jump
    /// converges onto its edge, which the closing check rejects.</summary>
    static double? Solve(Func<double, double> velocity, double min, double target)
    {
        double lo = min, hi = Max;
        if (!(velocity(lo) <= target && target <= velocity(hi))) return null;
        for (int i = 0; i < 60 && hi - lo > 1e-6; i++)
        {
            double mid = (lo + hi) / 2;
            if (velocity(mid) < target) lo = mid; else hi = mid;
        }
        double found = (lo + hi) / 2;
        return Math.Abs(velocity(found) - target) <= 0.5 ? found : null;
    }

    /// <summary>One engine run of the load at powder temperature t (°C) with these coefficients, ladder off (the
    /// ChargeSearch.Trial pattern).</summary>
    public static Result Trial(XDocument load, Settings settings, double t, double tcc, double tch)
    {
        return Interior.Run(load, settings, p =>
        {
            p.pt = t;
            // a 0 would run with the standard value (Solver.Coefficients): a trial of exactly 0 runs a hair off it
            p.tcc = tcc == 0 ? 1e-12 : tcc;
            p.tch = tch == 0 ? 1e-12 : tch;
            p.laddercnt = 1;
            p.laddermc = 0;
        });
    }
}
