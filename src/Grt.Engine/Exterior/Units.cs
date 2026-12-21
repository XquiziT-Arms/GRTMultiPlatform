// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>Conversion constants and helpers. Internal math is strictly SI.</summary>
public static class Units
{
    public const double FpsToMps = Grt.Engine.Units.Foot;
    public const double YardToM = Grt.Engine.Units.Yard;
    public const double InchToM = 0.0254;
    public const double GrainToKg = 0.00006479891;
    /// <summary>lb/in² to kg/m² (BC units).</summary>
    public const double LbIn2ToKgM2 = 703.0696;
    public const double MphToMps = 0.44704;

    /// <summary>Java Math.toRadians factor.</summary>
    internal const double DegToRad = 0.017453292519943295;

    public static double CelsiusToKelvin(double c) => c + 273.15;
    internal static double FahrenheitToKelvin(double f) => (f - 32.0) * 5.0 / 9.0 + 273.15;

    /// <summary>Radians to true milliradians (1 rad = 1000 mrad), not NATO 6400-mil.</summary>
    public static double RadToMil(double rad) => rad * 1000.0;

    /// <summary>Radians to arcminutes.</summary>
    public static double RadToMoa(double rad) => rad * (10800.0 / System.Math.PI);
}
