// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

using Xunit;

namespace Grt.Engine.Tests.Exterior;

using Grt.Engine.Exterior;

/// <summary>strelok SolverTest, SolverFireControlTest, DragScaleTest, InclinationTest, LeadTest.</summary>
public sealed class SolverTests
{
    private static readonly double Yd100 = 100.0 * Units.YardToM;
    private static readonly double Yd1000 = 1000.0 * Units.YardToM;

    /// <summary>.308 175 gr SMK class, G7 0.243, 2600 fps, 100 yd zero.</summary>
    private static ShotInputs Inputs() => new()
    {
        DragModel = StandardDrag.G7(0.243),
        MuzzleVelocity = 2600.0 * Units.FpsToMps,
        SightHeight = 1.5 * Units.InchToM,
        ZeroRange = Yd100,
        MassKg = 175.0 * Units.GrainToKg,
        Atmosphere = Atmosphere.Standard,
        Wind = Vec3.Zero,
        Ranges = new[] { 0.0, 100.0, 300.0, 600.0, 1000.0 }.Select(r => r * Units.YardToM).ToArray(),
    };

    private static ShotInputs StabilityInputs() => Inputs() with
    {
        BulletDiameterM = 0.308 * Units.InchToM,
        BulletLengthM = 1.24 * Units.InchToM,
        TwistRateMPerTurn = 11.25 * Units.InchToM,
        TwistRightHand = true,
    };

    private static TrajectoryRow Last(ShotInputs i) => new Solver().Solve(i).Rows[^1];
    private static TrajectoryRow At(ShotInputs i, double range) => new Solver().Solve(i).Rows.First(r => System.Math.Abs(r.RangeM - range) < 0.01);

    [Fact]
    public void DopeTableShapeAndZeroBehavior()
    {
        var sol = new Solver().Solve(Inputs());
        Assert.Equal(5, sol.Rows.Count);
        var zeroRow = sol.Rows.First(r => System.Math.Abs(r.RangeM - Yd100) < 0.01);
        Near.Equal(0.0, zeroRow.DropM, 0.01);
        Near.Equal(0.0, zeroRow.ElevationMil, 0.05);
        for (int i = 1; i < sol.Rows.Count; i++) Assert.True(sol.Rows[i].Velocity <= sol.Rows[i - 1].Velocity);
    }

    [Fact]
    public void CrosswindProducesDownwindDrift()
    {
        var far = Last(Inputs() with { Wind = new Vec3(0.0, 0.0, 4.47) });
        Assert.True(far.WindM > 0.0, "left-to-right wind drifts impact right");
        Assert.True(far.WindageMil < 0.0, "wind from the left -> dial left");
    }

    [Fact]
    public void LongRangeRequiresComeUpAndLosesSupersonic()
    {
        var far = Last(Inputs());
        Assert.True(far.ElevationMil > 5.0);
        Assert.True(far.DropM < 0.0);
        Assert.True(far.TimeOfFlight > 1.0);
        Assert.True(far.Mach < 1.0);
        Assert.False(far.Supersonic);
    }

    [Fact]
    public void UnreachableRangesAreOmitted()
    {
        var sol = new Solver().Solve(Inputs() with { Ranges = [Yd100, 3000.0 * Units.YardToM], MaxTime = 2.0 });
        Assert.Single(sol.Rows);
        Near.Equal(Yd100, sol.Rows[0].RangeM, 0.01);
    }

    /// <summary>Applied Ballistics published 11.4 mil at 1000 yd for the .308 175 SMK at 2650 fps; within 0.5 mil.</summary>
    [Fact]
    public void MatchesPublishedReferenceAt1000yd() =>
        Near.Equal(11.4, At(Inputs() with { MuzzleVelocity = 2650.0 * Units.FpsToMps }, Yd1000).ElevationMil, 0.5);

    [Fact]
    public void RejectsInvalidInputs()
    {
        Assert.ThrowsAny<ArgumentException>(() => Inputs() with { MuzzleVelocity = 0.0 });
        Assert.ThrowsAny<ArgumentException>(() => Inputs() with { MassKg = -1.0 });
        Assert.ThrowsAny<ArgumentException>(() => Inputs() with { ZeroRange = 0.0 });
        Assert.ThrowsAny<ArgumentException>(() => Inputs() with { SightHeight = -0.01 });
        Assert.ThrowsAny<ArgumentException>(() => Inputs() with { TimeStep = 0.0 });
        Assert.ThrowsAny<ArgumentException>(() => Inputs() with { MaxTime = 0.0 });
        Assert.ThrowsAny<ArgumentException>(() => Inputs() with { BulletDiameterM = 0.0 });
        Assert.ThrowsAny<ArgumentException>(() => Inputs() with { BulletLengthM = -1.0 });
        Assert.ThrowsAny<ArgumentException>(() => Inputs() with { TwistRateMPerTurn = 0.0 });
        Assert.ThrowsAny<ArgumentException>(() => Inputs() with { LatitudeDeg = 91.0 });
        Assert.ThrowsAny<ArgumentException>(() => Inputs() with { MuzzleVelocity = double.NaN });
    }

    [Fact]
    public void CorrectionsOffLeaveBreakdownZero() =>
        Assert.All(new Solver().Solve(Inputs()).Rows, r => Assert.True(r.SpinDriftM == 0.0 && r.AeroJumpM == 0.0));

    [Fact]
    public void SpinDriftPushesRightForRightTwist()
    {
        var far = Last(StabilityInputs());
        Assert.True(far.SpinDriftM > 0.0);
        Assert.True(far.WindM > 0.0);
    }

    [Fact]
    // Litz: right twist, wind from the right (blowing right to left, -z) throws the bullet high, so less come-up.
    public void AeroJumpFromWindFromTheRightStrikesHighForRightTwist()
    {
        var wind = new Vec3(0.0, 0.0, -4.47);
        var withJump = Last(StabilityInputs() with { Wind = wind });
        var noStability = Last(Inputs() with { Wind = wind });
        Assert.True(withJump.AeroJumpM > 0.0);
        Assert.True(withJump.ElevationMil < noStability.ElevationMil);
    }

    [Fact]
    public void AeroJumpFromWindFromTheLeftStrikesLowForRightTwist()
    {
        var wind = new Vec3(0.0, 0.0, 4.47);
        var withJump = Last(StabilityInputs() with { Wind = wind });
        var noStability = Last(Inputs() with { Wind = wind });
        Assert.True(withJump.AeroJumpM < 0.0);
        Assert.True(withJump.ElevationMil > noStability.ElevationMil);
    }

    [Fact]
    public void CoriolisAddsRightDriftInNorthernHemisphere() =>
        Assert.True(Last(Inputs() with { LatitudeDeg = 45.0, AzimuthDeg = 0.0 }).WindM > Last(Inputs()).WindM);

    [Fact]
    public void WarmerPropellantReducesComeUp()
    {
        var cold = Last(Inputs() with { MuzzleVelocityTempCoeff = 0.5, PropellantTempC = -10.0 });
        var warm = Last(Inputs() with { MuzzleVelocityTempCoeff = 0.5, PropellantTempC = 40.0 });
        Assert.True(warm.ElevationMil < cold.ElevationMil);
    }

    [Fact]
    public void AllCorrectionsOnProducesSaneShifts()
    {
        var sol = new Solver().Solve(StabilityInputs() with
        {
            Wind = new Vec3(0.0, 0.0, 4.47),
            LatitudeDeg = 45.0, AzimuthDeg = 90.0,
            MuzzleVelocityTempCoeff = 0.5, PropellantTempC = 30.0,
        });
        Assert.Equal(5, sol.Rows.Count);
        var far = sol.Rows[^1];
        Assert.True(far.SpinDriftM > 0.0);
        Assert.True(far.AeroJumpM < 0.0);
        Assert.True(far.WindM > 0.0);
        Assert.True(far.TimeOfFlight > 1.0 && far.Velocity > 0.0);
    }

    [Fact]
    public void NoCorrectionPathReproducesPlan1Numbers()
    {
        var far = At(Inputs(), Yd1000);
        Near.Equal(12.000, far.ElevationMil, 0.01);
        Near.Equal(-10.973, far.DropM, 0.05);
        Near.Equal(331.8, far.Velocity, 0.5);
        Near.Equal(1.791, far.TimeOfFlight, 0.01);
        Near.Equal(0.0, far.WindM, 1e-9);
        Near.Equal(0.0, far.SpinDriftM, 0.0);
        Near.Equal(0.0, far.AeroJumpM, 0.0);
    }

    [Fact]
    public void SpinDriftIsPresentEvenAtTheZeroRange()
    {
        var zeroRow = At(StabilityInputs(), Yd100);
        Assert.True(zeroRow.SpinDriftM > 0.0);
        Near.Equal(0.0, zeroRow.AeroJumpM, 0.0);
    }

    // SolverFireControlTest
    private static ShotInputs FireControl() => StabilityInputs() with
    {
        Ranges = new[] { 0.0, 500.0, 1000.0 }.Select(r => r * Units.YardToM).ToArray(),
    };

    [Fact]
    public void SpinDriftFlagOffZeroesDrift()
    {
        Assert.True(Last(FireControl()).SpinDriftM > 0.0);
        Near.Equal(0.0, Last(FireControl() with { EnableSpinDrift = false }).SpinDriftM, 0.0);
    }

    [Fact]
    public void AeroJumpFlagOffZeroesJump()
    {
        var wind = new Vec3(0.0, 0.0, 4.47);
        Assert.True(Last(FireControl() with { Wind = wind }).AeroJumpM != 0.0);
        Near.Equal(0.0, Last(FireControl() with { Wind = wind, EnableAeroJump = false }).AeroJumpM, 0.0);
    }

    [Fact]
    public void CoriolisFlagOffMatchesNoLatAz()
    {
        var noData = Last(FireControl());
        var corOff = Last(FireControl() with { LatitudeDeg = 45.0, AzimuthDeg = 0.0, EnableCoriolis = false });
        Near.Equal(noData.WindM, corOff.WindM, 1e-9);
        Near.Equal(noData.ElevationMil, corOff.ElevationMil, 1e-9);
    }

    [Fact]
    public void DefaultFlagsReproduceAllCorrections()
    {
        var withLatAz = FireControl() with { LatitudeDeg = 45.0, AzimuthDeg = 0.0 };
        var implicitRow = Last(withLatAz);
        var explicitRow = Last(withLatAz with { EnableSpinDrift = true, EnableAeroJump = true, EnableCoriolis = true });
        Near.Equal(implicitRow.WindM, explicitRow.WindM, 1e-12);
        Near.Equal(implicitRow.SpinDriftM, explicitRow.SpinDriftM, 1e-12);
        Near.Equal(implicitRow.AeroJumpM, explicitRow.AeroJumpM, 1e-12);
    }

    // DragScaleTest, InclinationTest, LeadTest: G7 0.3, 800 m/s, 0.05 m sight, 100 yd zero, 11.6 g.
    private static ShotInputs Simple(double range) => new()
    {
        DragModel = StandardDrag.G7(0.3),
        MuzzleVelocity = 800.0, SightHeight = 0.05, ZeroRange = 91.44, MassKg = 0.0116,
        Ranges = [range],
    };

    private static TrajectoryRow Exact(ShotInputs i, double range) => new Solver().Solve(i).Rows.First(r => r.RangeM == range);

    [Fact]
    public void MoreDragMeansMoreDropAndLessVelocity()
    {
        var nominal = Exact(Simple(914.4) with { DragScale = 1.0 }, 914.4);
        var draggy = Exact(Simple(914.4) with { DragScale = 1.2 }, 914.4);
        Assert.True(draggy.ElevationMil > nominal.ElevationMil);
        Assert.True(draggy.Velocity < nominal.Velocity);
    }

    [Fact]
    public void UnitScaleMatchesTheDefaultPath()
    {
        var explicitRow = Exact(Simple(914.4) with { DragScale = 1.0 }, 914.4);
        var implicitRow = Exact(Simple(914.4), 914.4);
        Near.Equal(implicitRow.Velocity, explicitRow.Velocity, 1e-9);
        Near.Equal(implicitRow.ElevationMil, explicitRow.ElevationMil, 1e-9);
    }

    [Fact]
    public void UphillReducesComeUp()
    {
        var flat = Exact(Simple(914.4), 914.4);
        var up30 = Exact(Simple(914.4) with { InclinationDeg = 30.0 }, 914.4);
        Assert.True(up30.ElevationMil < flat.ElevationMil);
        // With the level zero kept, true inclined fire lands close to the rifleman's (cosine) rule.
        double cosRule = flat.ElevationMil * System.Math.Cos(30.0 * System.Math.PI / 180.0);
        Assert.InRange(up30.ElevationMil / cosRule, 0.98, 1.02);
    }

    [Theory]
    [InlineData(30.0)]
    [InlineData(-45.0)]
    public void InclinedShotKeepsTheLevelZero(double incline)
    {
        // The rifle is zeroed on the flat: the bore-to-sight angle is the level zero angle at any incline,
        // so at the zero range an inclined shot needs a small hold under, not 0.
        var level = new Solver().Solve(Simple(91.44));
        var inclined = new Solver().Solve(Simple(91.44) with { InclinationDeg = incline });
        Near.Equal(level.ZeroAngleRad, inclined.ZeroAngleRad, 1e-12);
        Assert.True(inclined.Rows.Single().ElevationMoa < -0.01, $"zero-range hold {inclined.Rows.Single().ElevationMoa} MOA");
    }

    [Fact]
    public void DownhillAlsoReducesComeUp() =>
        Assert.True(Exact(Simple(914.4) with { InclinationDeg = -30.0 }, 914.4).ElevationMil < Exact(Simple(914.4), 914.4).ElevationMil);

    [Fact]
    public void ZeroSpeedZeroLead()
    {
        var row = Exact(Simple(457.2), 457.2);
        Near.Equal(0.0, row.LeadMil, 1e-9);
        Near.Equal(0.0, row.LeadMoa, 1e-9);
    }

    [Fact]
    public void LeadMatchesSpeedTimesTof()
    {
        var row = Exact(Simple(457.2) with { TargetSpeedMps = 4.47 }, 457.2);
        Near.Equal(Units.RadToMil(System.Math.Atan2(4.47 * row.TimeOfFlight, 457.2)), row.LeadMil, 1e-6);
        Assert.True(row.LeadMil > 0.0);
    }

    [Fact]
    public void MuzzleRow_HasNoComeUp()
    {
        var row = new Solver().Solve(Inputs() with { Wind = new Vec3(0.0, 0.0, 3.0) }).Rows[0];
        Assert.Equal(0.0, row.RangeM);
        Near.Equal(-1.5 * Units.InchToM, row.DropM, 1e-9);   // drop is still the sight height
        Assert.Equal(0.0, row.ElevationMil);
        Assert.Equal(0.0, row.ElevationMoa);
        Assert.Equal(0.0, row.WindageMil);
        Assert.Equal(0.0, row.WindageMoa);
    }
}
