// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

using Xunit;

namespace Grt.Engine.Tests.Exterior;

using Grt.Engine.Exterior;

/// <summary>strelok UnitsTest, AtmosphereTest, DensityAltitudeTest, BulletLengthTest.</summary>
public sealed class UnitsAtmosphereTests
{
    [Fact]
    public void UnitConversions()
    {
        const double tol = 1e-9;
        Near.Equal(0.9144, Units.YardToM, tol);
        Near.Equal(304.8, 1000.0 * Units.FpsToMps, 1e-6);
        Near.Equal(288.15, Units.FahrenheitToKelvin(59.0), 1e-6);
        Near.Equal(288.15, Units.CelsiusToKelvin(15.0), 1e-6);
        Near.Equal(1000.0, Units.RadToMil(1.0), 1e-9);
        Near.Equal(10800.0 / System.Math.PI, Units.RadToMoa(1.0), 1e-6);
        Near.Equal(0.44704, Units.MphToMps, tol);
    }

    [Fact]
    public void StandardAtmosphereDensityAndSpeedOfSound()
    {
        var a = Atmosphere.Standard;
        Near.Equal(1.2250, a.Density, 0.0015);
        Near.Equal(340.3, a.SpeedOfSound, 0.1);
    }

    [Fact]
    public void HumidAirIsLessDenseThanDryAir()
    {
        var dry = new Atmosphere(303.15, 101325.0, 0.0);
        var humid = new Atmosphere(303.15, 101325.0, 1.0);
        Assert.True(humid.Density < dry.Density, "moist air must be less dense at equal T,P");
    }

    [Fact]
    public void ColderAirIsDenser()
    {
        var warm = new Atmosphere(303.15, 101325.0, 0.0);
        var cold = new Atmosphere(273.15, 101325.0, 0.0);
        Assert.True(cold.Density > warm.Density);
    }

    [Fact]
    public void AtmosphereRejectsNonPositiveInputs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Atmosphere(0.0, 101325.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Atmosphere(288.15, 0.0));
    }

    [Fact]
    public void DensityAltitudeStandardSeaLevelIsAboutZero() => Near.Equal(0.0, DensityAltitude.Feet(15.0, 101325.0, 0.0), 75.0);

    [Fact]
    public void DensityAltitudeHotLowPressureRaisesDa()
    {
        double standard = DensityAltitude.Feet(15.0, 101325.0, 0.0);
        double hot = DensityAltitude.Feet(35.0, 85000.0, 0.5);
        Assert.True(hot > standard + 3000.0, $"hot/low-pressure DA {hot} should be well above {standard}");
    }

    [Fact]
    public void BulletLengthEstimates175gr308Around1_24in()
    {
        double inches = BulletLength.EstimateM(175.0 * Units.GrainToKg, 0.308 * Units.InchToM) / Units.InchToM;
        Assert.InRange(inches, 1.0, 1.5);
    }

    [Fact]
    public void BulletLengthMonotonicInWeightAndDiameter()
    {
        double d = 0.308 * Units.InchToM;
        Assert.True(BulletLength.EstimateM(200.0 * Units.GrainToKg, d) > BulletLength.EstimateM(150.0 * Units.GrainToKg, d));
        double m = 175.0 * Units.GrainToKg;
        Assert.True(BulletLength.EstimateM(m, 0.224 * Units.InchToM) > BulletLength.EstimateM(m, 0.338 * Units.InchToM));
    }

    [Fact]
    public void VapourPressureAtOrAboveStationPressure_IsRejected_NotNegativeDensity()
    {
        // 29.92 typed into an hPa box (2992 Pa) at 45 °C, 100 %: saturation ≈ 9592 Pa > P.
        Assert.Throws<ArgumentOutOfRangeException>(() => new Atmosphere(318.15, 2992.0, 1.0));
        Assert.True(new Atmosphere(318.15, 2992.0, 0.0).Density > 0);   // dry air at the same pressure is fine
    }
}
