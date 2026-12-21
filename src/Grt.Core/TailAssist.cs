// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>GRT's four tail cards, in GRT's order (gtailselected 0–3).</summary>
public enum TailCard { Flatbase, Hollowbase, HollowbaseRound, Boattail }

/// <summary>What Apply saves: gTailType and the tail's length L and diameters A, B.</summary>
public sealed record TailValues(int TailType, double L, double A, double B);

/// <summary>GRT's "Assist - Projectile tail" rules (AssistGtailTypeWin).
/// Lengths are passed through, so any one unit works.</summary>
public static class TailAssist
{
    /// <summary>GRT's Constructor: code 2 → Boattail; code 1 → Hollowbase, or the semi-spherical card when exactly
    /// one of A, B is 0; anything else → Flatbase.</summary>
    public static TailCard CardFor(int tailType, double a, double b) => tailType switch
    {
        2 => TailCard.Boattail,
        1 => (a == 0) != (b == 0) ? TailCard.HollowbaseRound : TailCard.Hollowbase,
        _ => TailCard.Flatbase,
    };

    public static bool UsesL(TailCard card) => card != TailCard.Flatbase;
    public static bool UsesA(TailCard card) => card != TailCard.Flatbase;
    public static bool UsesB(TailCard card) => card is TailCard.Hollowbase or TailCard.Boattail;

    /// <summary>GRT's ok_Action: the card's code; the values it does not use are saved as 0.</summary>
    public static TailValues Values(TailCard card, double l, double a, double b) => card switch
    {
        TailCard.Hollowbase => new(1, l, a, b),
        TailCard.HollowbaseRound => new(1, l, a, 0),
        TailCard.Boattail => new(2, l, a, b),
        _ => new(0, 0, 0, 0),
    };
}
