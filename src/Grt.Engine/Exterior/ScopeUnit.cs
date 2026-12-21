// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>Per-profile scope adjustment unit; carries its own display rounding.</summary>
/// <remarks>Not wired into GMP yet (tests only), so internal until a feature uses it.</remarks>
internal enum ScopeUnit
{
    Mrad, Mrad1_10, Mrad1_20,
    Moa, Moa1_2, Moa1_3, Moa1_4, Moa1_8,
    Smoa, Inches, Cm,
}

/// <summary>One formatted hold.</summary>
internal readonly record struct FormattedHold(double Value, string Label);

internal static class ScopeUnitExtensions
{
    /// <summary>Angular base for grids; linear units fall to the MIL base.</summary>
    public static bool IsMoa(this ScopeUnit u) =>
        u is ScopeUnit.Moa or ScopeUnit.Moa1_2 or ScopeUnit.Moa1_3 or ScopeUnit.Moa1_4 or ScopeUnit.Moa1_8 or ScopeUnit.Smoa;

    public static bool IsMil(this ScopeUnit u) => !u.IsMoa();

    /// <summary>Render one hold (signed, + = up/right). Linear units derive the miss from the angle and range.</summary>
    public static FormattedHold Format(this ScopeUnit u, double angleMil, double angleMoa, double rangeM)
    {
        double linM = System.Math.Tan(angleMil / 1000.0) * rangeM;
        switch (u)
        {
            case ScopeUnit.Mrad: return new(angleMil, "MIL");
            case ScopeUnit.Mrad1_10: return new(RoundTo(angleMil, 0.1), "0.1 MIL");
            case ScopeUnit.Mrad1_20: return new(RoundTo(angleMil, 0.05), "0.05 MIL");
            case ScopeUnit.Moa: return new(angleMoa, "MOA");
            case ScopeUnit.Moa1_2: return new(RoundTo(angleMoa, 0.5), "1/2 MOA");
            case ScopeUnit.Moa1_3: return new(RoundTo(angleMoa, 1.0 / 3.0), "1/3 MOA");
            case ScopeUnit.Moa1_4: return new(RoundTo(angleMoa, 0.25), "1/4 MOA");
            case ScopeUnit.Moa1_8: return new(RoundTo(angleMoa, 0.125), "1/8 MOA");
            case ScopeUnit.Smoa:
                double rangeHundredYd = (rangeM / Units.YardToM) / 100.0;
                double iphy = rangeHundredYd > 0.0 ? (linM / 0.0254) / rangeHundredYd : 0.0;
                return new(iphy, "IPHY");
            case ScopeUnit.Inches: return new(linM / 0.0254, "IN");
            case ScopeUnit.Cm: return new(linM * 100.0, "CM");
            default: throw new ArgumentOutOfRangeException(nameof(u), u, null);
        }
    }

    /// <summary>Half-to-even rounding to a step, as Kotlin round().</summary>
    private static double RoundTo(double value, double step) => System.Math.Round(value / step, MidpointRounding.ToEven) * step;
}
