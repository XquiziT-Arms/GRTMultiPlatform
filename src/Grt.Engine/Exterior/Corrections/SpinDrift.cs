// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>Spin drift, Litz: SD (in) = 1.25 · (Sg + 1.2) · TOF^1.83.</summary>
public static class SpinDrift
{
    /// <summary>Lateral spin-drift offset (m); positive (right) for a right-hand twist.</summary>
    public static double Metres(double sg, double timeOfFlight, bool twistRightHand)
    {
        double inches = 1.25 * (sg + 1.2) * System.Math.Pow(timeOfFlight, 1.83);
        double m = inches * Units.InchToM;
        return twistRightHand ? m : -m;
    }
}
