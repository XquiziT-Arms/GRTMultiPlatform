// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>Earth-rotation (Coriolis) support.</summary>
public static class Coriolis
{
    /// <summary>Earth's sidereal rotation rate, rad/s.</summary>
    public const double EarthRate = 7.2921159e-5;

    /// <summary>Earth's rotation vector in the shooting frame (x downrange, y up, z right) for latitude (deg, +N) and
    /// azimuth (deg from true north, clockwise).</summary>
    public static Vec3 Omega(double latitudeDeg, double azimuthDeg)
    {
        double phi = latitudeDeg * Units.DegToRad;
        double az = azimuthDeg * Units.DegToRad;
        return new Vec3(
            EarthRate * System.Math.Cos(phi) * System.Math.Cos(az),
            EarthRate * System.Math.Sin(phi),
            -EarthRate * System.Math.Cos(phi) * System.Math.Sin(az));
    }
}
