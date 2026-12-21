// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>Aerodynamic (crosswind) jump, Litz: (0.01·Sg − 0.0024·L + 0.032) MOA per mph of crosswind.</summary>
public static class AeroJump
{
    /// <summary>Vertical jump angle (rad). Litz: with a right twist, wind from the right (blowing right to left, −z) throws the
    /// bullet high (positive); wind from the left (+z), low. A left twist reverses it.</summary>
    /// <param name="sg">Gyroscopic stability factor.</param>
    /// <param name="lengthCalibers">Bullet length / diameter.</param>
    /// <param name="crosswindMps">Crosswind to the shooter's right (+z), m/s.</param>
    public static double AngleRad(double sg, double lengthCalibers, double crosswindMps, bool twistRightHand)
    {
        double moaPerMph = 0.01 * sg - 0.0024 * lengthCalibers + 0.032;
        double crosswindMph = crosswindMps / Units.MphToMps;
        double twistSign = twistRightHand ? 1.0 : -1.0;
        double moa = -twistSign * moaPerMph * crosswindMph;
        return moa * (System.Math.PI / 10800.0);
    }
}
