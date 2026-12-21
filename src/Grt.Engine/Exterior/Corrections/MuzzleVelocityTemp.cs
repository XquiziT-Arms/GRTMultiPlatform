// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>Linear propellant-temperature sensitivity of muzzle velocity.</summary>
public static class MuzzleVelocityTemp
{
    /// <summary>Muzzle velocity (m/s) at <paramref name="propellantTempC"/>, given <paramref name="coeffMpsPerC"/> m/s per °C
    /// from the velocity measured at <paramref name="refTempC"/>.</summary>
    public static double Adjusted(double muzzleVelocity, double coeffMpsPerC, double propellantTempC, double refTempC) =>
        muzzleVelocity + coeffMpsPerC * (propellantTempC - refTempC);
}
