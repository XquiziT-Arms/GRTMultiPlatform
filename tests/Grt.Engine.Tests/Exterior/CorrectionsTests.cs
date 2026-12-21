// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

using Xunit;

namespace Grt.Engine.Tests.Exterior;

using Grt.Engine.Exterior;

/// <summary>strelok corrections tests: AeroJump, Coriolis, MuzzleVelocityTemp, SpinDrift, Stability.</summary>
public sealed class CorrectionsTests
{
    [Fact]
    public void AeroJumpMatchesLitzFormulaMagnitude()
    {
        const double sg = 1.9, lengthCal = 4.0, crosswindMps = 5.0;
        double moaPerMph = 0.01 * sg - 0.0024 * lengthCal + 0.032;
        double expectedRad = -(moaPerMph * (crosswindMps / Units.MphToMps)) * (System.Math.PI / 10800.0);
        Near.Equal(expectedRad, AeroJump.AngleRad(sg, lengthCal, crosswindMps, twistRightHand: true), 1e-12);
    }

    [Fact]
    // Litz: right twist, wind from the right (blowing right to left, -z) throws the bullet high; from the left, low.
    public void AeroJumpRightTwistWindFromTheRightStrikesHigh() => Assert.True(AeroJump.AngleRad(1.9, 4.0, -5.0, true) > 0.0);

    [Fact]
    public void AeroJumpRightTwistWindFromTheLeftStrikesLow() => Assert.True(AeroJump.AngleRad(1.9, 4.0, 5.0, true) < 0.0);

    [Fact]
    public void AeroJumpSignFlipsWithTwistAndWind()
    {
        double rightPlus = AeroJump.AngleRad(1.9, 4.0, 5.0, true);
        Near.Equal(-rightPlus, AeroJump.AngleRad(1.9, 4.0, 5.0, false), 1e-15);
        Near.Equal(-rightPlus, AeroJump.AngleRad(1.9, 4.0, -5.0, true), 1e-15);
    }

    [Fact]
    public void AeroJumpZeroCrosswindZeroJump() => Near.Equal(0.0, AeroJump.AngleRad(1.9, 4.0, 0.0, true), 0.0);

    [Fact]
    public void AeroJumpMagnitudeMatchesPublishedRuleOfThumb()
    {
        double moa = System.Math.Abs(AeroJump.AngleRad(1.9, 4.0, 10.0 * Units.MphToMps, true)) * (10800.0 / System.Math.PI);
        Assert.InRange(moa, 0.30, 0.50);
    }

    private const double Rate = 7.2921159e-5;
    private static double Rad(double deg) => deg * System.Math.PI / 180.0;

    [Fact]
    public void CoriolisOmegaComponentsNorthFire()
    {
        var o = Coriolis.Omega(45.0, 0.0);
        Near.Equal(Rate * System.Math.Cos(Rad(45.0)), o.X, 1e-12);
        Near.Equal(Rate * System.Math.Sin(Rad(45.0)), o.Y, 1e-12);
        Near.Equal(0.0, o.Z, 1e-12);
    }

    [Fact]
    public void CoriolisOmegaComponentsEastFire()
    {
        var o = Coriolis.Omega(30.0, 90.0);
        Near.Equal(0.0, o.X, 1e-12);
        Near.Equal(Rate * System.Math.Sin(Rad(30.0)), o.Y, 1e-12);
        Near.Equal(-Rate * System.Math.Cos(Rad(30.0)), o.Z, 1e-12);
    }

    [Fact]
    public void MuzzleVelocityLinearAdjustmentAboveAndBelowReference()
    {
        Near.Equal(812.5, MuzzleVelocityTemp.Adjusted(800.0, 0.5, 40.0, 15.0), 1e-9);
        Near.Equal(787.5, MuzzleVelocityTemp.Adjusted(800.0, 0.5, -10.0, 15.0), 1e-9);
    }

    [Fact]
    public void MuzzleVelocityAtReferenceTemperatureNoChange() => Near.Equal(800.0, MuzzleVelocityTemp.Adjusted(800.0, 0.5, 15.0, 15.0), 1e-12);

    [Fact]
    public void SpinDriftMatchesLitzFormula()
    {
        double expectedM = 1.25 * (1.9 + 1.2) * System.Math.Pow(1.5, 1.83) * Units.InchToM;
        Near.Equal(expectedM, SpinDrift.Metres(1.9, 1.5, true), 1e-9);
    }

    [Fact]
    public void SpinDriftRightTwistIsPositiveLeftTwistIsNegative()
    {
        double r = SpinDrift.Metres(1.9, 1.5, true);
        Assert.True(r > 0.0);
        Near.Equal(-r, SpinDrift.Metres(1.9, 1.5, false), 1e-12);
    }

    [Fact]
    public void SpinDriftRealisticMagnitudeAt1000yd() => Assert.InRange(SpinDrift.Metres(1.9, 1.79, true), 0.20, 0.35);

    private static readonly double MassKg = 175.0 * Units.GrainToKg;
    private static readonly double DiameterM = 0.308 * Units.InchToM;
    private static readonly double LengthM = 1.24 * Units.InchToM;
    private static readonly double TwistM = 11.25 * Units.InchToM;
    private static readonly double Mv = 2600.0 * Units.FpsToMps;

    [Fact]
    public void MillerSgMatchesPublishedRangeForThe175Smk() =>
        Near.Equal(1.9, Stability.MillerSg(MassKg, DiameterM, LengthM, TwistM, Mv, Atmosphere.Standard), 0.15);

    [Fact]
    public void ThinnerAirRaisesStability()
    {
        var thin = new Atmosphere(288.15, 70000.0);
        Assert.True(Stability.MillerSg(MassKg, DiameterM, LengthM, TwistM, Mv, thin) >
                    Stability.MillerSg(MassKg, DiameterM, LengthM, TwistM, Mv, Atmosphere.Standard));
    }

    [Fact]
    public void FasterMuzzleVelocityRaisesStability()
    {
        double slow = Stability.MillerSg(MassKg, DiameterM, LengthM, TwistM, 2400.0 * Units.FpsToMps, Atmosphere.Standard);
        double fast = Stability.MillerSg(MassKg, DiameterM, LengthM, TwistM, 3000.0 * Units.FpsToMps, Atmosphere.Standard);
        Assert.True(fast > slow);
    }
}
