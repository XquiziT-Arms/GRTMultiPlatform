// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>Density altitude from field atmospherics, using the ICAO standard-atmosphere density relation.</summary>
/// <remarks>Not wired into GMP yet (tests only), so internal until a feature uses it.</remarks>
internal static class DensityAltitude
{
    private const double RDry = 287.058;
    private const double RVap = 461.495;
    private const double T0 = 288.15;
    private const double P0 = 101325.0;
    private const double L = 0.0065;
    private const double G = 9.80665;
    private const double MToFt = 3.280839895;

    /// <summary>Saturation vapour pressure (Pa), Tetens formula.</summary>
    private static double SaturationVapourPa(double tC) => 610.78 * System.Math.Pow(10.0, 7.5 * tC / (tC + 237.3));

    /// <summary>Density altitude in feet.</summary>
    public static double Feet(double temperatureC, double stationPressurePa, double relativeHumidity)
    {
        double tK = temperatureC + 273.15;
        double pv = System.Math.Clamp(relativeHumidity, 0.0, 1.0) * SaturationVapourPa(temperatureC);
        double pd = stationPressurePa - pv;
        double density = pd / (RDry * tK) + pv / (RVap * tK);
        double rho0 = P0 / (RDry * T0);
        double exponent = G / (RDry * L) - 1.0;
        double ratio = density / rho0;
        double hMeters = (T0 / L) * (1.0 - System.Math.Pow(ratio, 1.0 / exponent));
        return hMeters * MToFt;
    }
}
