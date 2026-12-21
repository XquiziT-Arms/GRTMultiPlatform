// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>Air state. Density by partial pressures with the Alduchov–Eskridge Magnus saturation formula.</summary>
public sealed class Atmosphere
{
    /// <summary>Temperature, K.</summary>
    public double TemperatureK { get; }
    /// <summary>Absolute station pressure, Pa.</summary>
    public double PressurePa { get; }
    /// <summary>Relative humidity, 0..1.</summary>
    public double RelativeHumidity { get; }
    /// <summary>Air density, kg/m³.</summary>
    public double Density { get; }
    /// <summary>Speed of sound (dry-air approximation), m/s.</summary>
    public double SpeedOfSound { get; }

    public Atmosphere(double temperatureK, double pressurePa, double relativeHumidity = 0.0)
    {
        if (!(temperatureK > 0.0))
            throw new ArgumentOutOfRangeException(nameof(temperatureK), temperatureK, $"temperatureK must be > 0 (Kelvin), was {temperatureK}");
        if (!(pressurePa > 0.0))
            throw new ArgumentOutOfRangeException(nameof(pressurePa), pressurePa, $"pressurePa must be > 0, was {pressurePa}");
        TemperatureK = temperatureK;
        PressurePa = pressurePa;
        RelativeHumidity = relativeHumidity;
        double tc = temperatureK - 273.15;
        double pSat = 610.94 * System.Math.Exp(17.625 * tc / (tc + 243.04));
        double pv = System.Math.Clamp(relativeHumidity, 0.0, 1.0) * pSat;
        if (!(pv < pressurePa))   // physically impossible air (e.g. inHg typed into an hPa box on a hot humid day)
            throw new ArgumentOutOfRangeException(nameof(pressurePa), pressurePa, $"vapour pressure {pv} Pa must be below the station pressure {pressurePa} Pa");
        double pd = pressurePa - pv;
        const double rd = 287.058;
        const double rv = 461.495;
        Density = pd / (rd * temperatureK) + pv / (rv * temperatureK);
        SpeedOfSound = System.Math.Sqrt(1.4 * rd * temperatureK);
    }

    /// <summary>ICAO sea level: 15 °C, 1013.25 hPa, dry.</summary>
    public static readonly Atmosphere Standard = new(288.15, 101325.0, 0.0);
}
