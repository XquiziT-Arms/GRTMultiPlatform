// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>Gyroscopic stability via the Miller twist rule with velocity and density corrections.</summary>
public static class Stability
{
    /// <summary>Miller stability factor Sg; SI inputs.</summary>
    public static double MillerSg(double massKg, double diameterM, double lengthM, double twistRateMPerTurn,
        double muzzleVelocity, Atmosphere atmosphere)
    {
        double m = massKg / Units.GrainToKg;
        double d = diameterM / Units.InchToM;
        double lCal = lengthM / diameterM;
        double tCal = twistRateMPerTurn / diameterM;
        double v = muzzleVelocity / Units.FpsToMps;
        double sg0 = 30.0 * m / (tCal * tCal * d * d * d * lCal * (1.0 + lCal * lCal));
        double velocityCorrection = System.Math.Cbrt(v / 2800.0);
        double densityCorrection = Atmosphere.Standard.Density / atmosphere.Density;
        return sg0 * velocityCorrection * densityCorrection;
    }
}
