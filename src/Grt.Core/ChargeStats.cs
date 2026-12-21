// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>One quantity's statistics over a charge's included shots. Sd is the sample SD (n−1), null under 2 shots;
/// Delta is this avg minus the previous charge's avg over its included shots (0 when it has none).</summary>
public sealed record Stat(double Avg, double? Sd, double Es, double Min, double Max, double Delta);

/// <summary>GRT's avg/sd/es/min/max/delta rows for a charge, in base units (m/s, bar). Excluded shots are left out, and so
/// is a shot with no value for the quantity (speed ≤ 0, or pressure ≤ 0).</summary>
public sealed record ChargeStats(Stat Velocity, Stat Pressure)
{
    /// <summary>Null when the charge has no included shot.</summary>
    public static ChargeStats? For(Charge charge, Charge? previous)
    {
        var shots = Included(charge);
        if (shots.Count == 0) return null;
        var prevVel = previous == null ? [] : Velocities(previous);
        var prevPres = previous == null ? [] : Pressures(previous);
        return new(
            Of(Velocities(charge), prevVel.Count > 0 ? prevVel.Average() : null),
            Of(Pressures(charge), prevPres.Count > 0 ? prevPres.Average() : null));
    }

    static List<Shot> Included(Charge c) => c.Shots.Where(s => !s.Excluded).ToList();

    // The velocity column in use; a shot without a value in it, or with v ≤ 0, is left out (GRT)
    static List<double> Velocities(Charge c) => Included(c).Select(c.Velocity).OfType<double>().Where(v => v > 0).ToList();

    // A shot with no pressure reading (0 bar) is left out the same way, as Powder Calibration and the chart do
    static List<double> Pressures(Charge c) => Included(c).Select(s => s.PressureBar).Where(p => p > 0).ToList();

    static Stat Of(IReadOnlyList<double> v, double? previousAvg)
    {
        if (v.Count == 0) return new(0, null, 0, 0, 0, 0);
        var avg = v.Average();
        double? sd = v.Count < 2 ? null : Math.Sqrt(v.Sum(x => (x - avg) * (x - avg)) / (v.Count - 1));
        return new(avg, sd, v.Max() - v.Min(), v.Min(), v.Max(), previousAvg is { } a ? avg - a : 0);
    }
}
