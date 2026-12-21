// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Engine;

/// <summary>The case's shape from a load's caliberfile record (the C.I.P. drawing values, mm), as far as the
/// Primer Impulse Jump needs it. GMP's own rule, not GRT's: GRT offers the jump for every cartridge.</summary>
public static class CaseShape
{
    /// <summary>How much wider than the neck (H1, else H2) the shoulder diameter P2 must be to count as a shoulder:
    /// a tapered straight case that lists P2 at L1 is only a few tenths wider there.</summary>
    public const double MinShoulderStepMm = 0.5;

    /// <summary>True for a straight-wall case: the record has the body (P1 and L3 above 0), is not a shot shell
    /// (ciptype 7) and has no shoulder (L1 and P2 both above 0 with P2 at least <see cref="MinShoulderStepMm"/>
    /// wider than the neck, the cartridge drawing's bottleneck). No record, or no body, can't be told: false.
    /// <paramref name="column"/> gives a caliberfile value, null when missing.</summary>
    public static bool IsStraightWall(Func<string, string?> column)
    {
        double V(string name) => column(name) is { } s && GrtLoad.Val(s.Trim()) is var v && double.IsFinite(v) ? v : 0;
        if (V("ciptype") == 7) return false;
        if (!(V("P1") > 0 && V("L3") > 0)) return false;
        double neck = V("H1") > 0 ? V("H1") : V("H2");
        bool shoulder = V("L1") > 0 && V("P2") > 0 && V("P2") - neck >= MinShoulderStepMm;
        return !shoulder;
    }
}
