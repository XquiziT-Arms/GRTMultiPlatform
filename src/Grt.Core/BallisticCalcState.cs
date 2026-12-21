// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>Extras ▸ Ballistic calculator's rifle, scope and conditions (ours: GRT has no ballistic calculator), kept
/// app-wide in the session, never in the .grtload. All SI: m, m/s, Pa, °C, % humidity, degrees. WindDirectionDeg is
/// where the wind comes from, clockwise from 12 o'clock (0 = head wind, 90 = from the right); WindClock shows it as a
/// clock hour. UseAltitude takes the station pressure from AltitudeM instead of PressurePa. PowderTempCorrection
/// corrects the muzzle velocity for a powder temperature other than the load's (the window's own field).</summary>
public sealed record BallisticCalcState(
    double SightHeightM, double ZeroRangeM, double RangeStartM, double RangeStepM, double RangeMaxM,
    double TemperatureC, bool UseAltitude, double PressurePa, double AltitudeM, double HumidityPct,
    double WindSpeedMs, double WindDirectionDeg, bool WindClock, double InclinationDeg,
    bool Coriolis, double LatitudeDeg, double AzimuthDeg, bool SpinDrift, bool AeroJump,
    bool TwistRightHand, bool PowderTempCorrection)
{
    const double Yard = Grt.Engine.Units.Yard, Inch = 0.0254;

    /// <summary>A 1.5 in scope, zeroed at 100 m (100 yd with <paramref name="imperial"/>), rows every 100 out to 1000;
    /// ICAO standard air (15 °C, 1013.25 hPa, 0 %), no wind, level, spin drift and aero jump on, Coriolis off.</summary>
    public static BallisticCalcState Default(bool imperial)
    {
        double u = imperial ? Yard : 1;
        return new(1.5 * Inch, 100 * u, 100 * u, 100 * u, 1000 * u, 15, false, 101325, 0, 0, 0, 90, true, 0,
            false, 0, 0, true, true, true, false);
    }

    /// <summary>The station pressure in Pa: PressurePa, or the ICAO standard atmosphere's at AltitudeM.</summary>
    public double StationPressurePa => UseAltitude ? 101325 * Math.Pow(1 - 2.25577e-5 * AltitudeM, 5.25588) : PressurePa;

    /// <summary>Usable as it is: a value that is not finite, or out of its range, takes <paramref name="fallback"/>'s.</summary>
    public BallisticCalcState Checked(BallisticCalcState fallback) => new(
        Ok(SightHeightM, 0, 1, fallback.SightHeightM), Ok(ZeroRangeM, 1e-3, 1e5, fallback.ZeroRangeM),
        Ok(RangeStartM, 0, 1e5, fallback.RangeStartM), Ok(RangeStepM, 1e-3, 1e5, fallback.RangeStepM),
        Ok(RangeMaxM, 0, 1e5, fallback.RangeMaxM), Ok(TemperatureC, -100, 100, fallback.TemperatureC), UseAltitude,
        Ok(PressurePa, 1, 2e5, fallback.PressurePa), Ok(AltitudeM, -1000, 20000, fallback.AltitudeM),
        Ok(HumidityPct, 0, 100, fallback.HumidityPct), Ok(WindSpeedMs, 0, 1000, fallback.WindSpeedMs),
        Ok(WindDirectionDeg, -360, 360, fallback.WindDirectionDeg), WindClock, Ok(InclinationDeg, -90, 90, fallback.InclinationDeg),
        Coriolis, Ok(LatitudeDeg, -90, 90, fallback.LatitudeDeg), Ok(AzimuthDeg, -360, 360, fallback.AzimuthDeg),
        SpinDrift, AeroJump, TwistRightHand, PowderTempCorrection);

    static double Ok(double v, double lo, double hi, double fallback) => double.IsFinite(v) && v >= lo && v <= hi ? v : fallback;
}
