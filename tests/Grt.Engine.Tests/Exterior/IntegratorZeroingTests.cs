// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

using Xunit;

namespace Grt.Engine.Tests.Exterior;

using Grt.Engine.Exterior;

/// <summary>strelok IntegratorTest, ZeroingTest.</summary>
public sealed class IntegratorZeroingTests
{
    private static State Run(PointMassIntegrator integ, Vec3 v0, int steps)
    {
        var s = new State(Vec3.Zero, v0, 0.0);
        for (int i = 0; i < steps; i++) s = integ.Step(s);
        return s;
    }

    [Fact]
    public void VacuumTrajectoryMatchesAnalyticParabola()
    {
        const double g = 9.80665, v0 = 800.0, angle = 0.05;
        var integ = new PointMassIntegrator(FuncDrag.None, Atmosphere.Standard, dt: 0.0005);
        var s = Run(integ, new Vec3(v0 * System.Math.Cos(angle), v0 * System.Math.Sin(angle), 0.0), 1000);
        double t = s.Time;
        Near.Equal(v0 * System.Math.Cos(angle) * t, s.Position.X, 1e-4);
        Near.Equal(v0 * System.Math.Sin(angle) * t - 0.5 * g * t * t, s.Position.Y, 1e-4);
    }

    [Fact]
    public void DragRemovesEnergy()
    {
        var integ = new PointMassIntegrator(new FuncDrag(speed => 0.5 * speed), Atmosphere.Standard, dt: 0.0005);
        Assert.True(Run(integ, new Vec3(800.0, 0.0, 0.0), 100).Velocity.X < 800.0);
    }

    [Fact]
    public void WindIsWiredIntoAcceleration()
    {
        var integ = new PointMassIntegrator(FuncDrag.None, Atmosphere.Standard, wind: new Vec3(0.0, 0.0, 5.0), dt: 0.0005);
        Near.Equal(0.0, Run(integ, new Vec3(800.0, 0.0, 0.0), 200).Position.Z, 1e-9);
    }

    [Fact]
    public void LinearDragMatchesAnalyticExponential()
    {
        const double k = 0.5, v0 = 800.0;
        var integ = new PointMassIntegrator(FuncDrag.Linear(k), Atmosphere.Standard, gravity: Vec3.Zero, dt: 0.0005);
        var s = Run(integ, new Vec3(v0, 0.0, 0.0), 2000);
        double t = s.Time;
        Near.Equal(v0 * System.Math.Exp(-k * t), s.Velocity.X, 1e-3);
        Near.Equal((v0 / k) * (1.0 - System.Math.Exp(-k * t)), s.Position.X, 1e-3);
    }

    [Fact]
    public void CrosswindWithDragDeflectsDownwind()
    {
        var integ = new PointMassIntegrator(FuncDrag.Linear(0.5), Atmosphere.Standard, wind: new Vec3(0.0, 0.0, 5.0),
            gravity: Vec3.Zero, dt: 0.0005);
        Assert.True(Run(integ, new Vec3(800.0, 0.0, 0.0), 500).Position.Z > 0.0);
    }

    [Fact]
    public void HeadwindIncreasesDragVersusTailwind()
    {
        const double w = 30.0;
        double FinalVx(Vec3 wind) => Run(new PointMassIntegrator(FuncDrag.Linear(0.5), Atmosphere.Standard, wind: wind,
            gravity: Vec3.Zero, dt: 0.0005), new Vec3(800.0, 0.0, 0.0), 500).Velocity.X;
        Assert.True(FinalVx(new Vec3(-w, 0.0, 0.0)) < FinalVx(new Vec3(w, 0.0, 0.0)));
    }

    [Fact]
    public void CoriolisDefaultsToNoEffect()
    {
        var integ = new PointMassIntegrator(FuncDrag.None, Atmosphere.Standard, dt: 0.0005);
        Near.Equal(0.0, Run(integ, new Vec3(800.0, 0.0, 0.0), 200).Position.Z, 1e-9);
    }

    [Fact]
    public void CoriolisDriftsRightInNorthernHemisphere()
    {
        var integ = new PointMassIntegrator(FuncDrag.None, Atmosphere.Standard, gravity: Vec3.Zero,
            earthRotation: Coriolis.Omega(45.0, 0.0), dt: 0.0005);
        Assert.True(Run(integ, new Vec3(800.0, 0.0, 0.0), 2000).Position.Z > 0.0);
    }

    [Fact]
    public void CoriolisLiftsOnEastFire()
    {
        var integ = new PointMassIntegrator(FuncDrag.None, Atmosphere.Standard, gravity: Vec3.Zero,
            earthRotation: Coriolis.Omega(0.0, 90.0), dt: 0.0005);
        Assert.True(Run(integ, new Vec3(800.0, 0.0, 0.0), 2000).Position.Y > 0.0, "east fire must lift (Eotvos)");
    }

    [Fact]
    public void FiringAtZeroAngleHitsSightHeightAtZeroRange()
    {
        var integ = new PointMassIntegrator(FuncDrag.None, Atmosphere.Standard, dt: 0.0005);
        double theta = Zeroing.ZeroAngle(integ, 800.0, 91.44, 0.05);
        Near.Equal(0.05, Zeroing.HeightAtRange(integ, 800.0, theta, 91.44), 1e-3);
    }

    [Fact]
    public void ZeroesCorrectlyWithRealDrag()
    {
        var integ = new PointMassIntegrator(StandardDrag.G7(0.243), Atmosphere.Standard, dt: 0.0005);
        double v0 = 2600.0 * Units.FpsToMps, zeroRange = 100.0 * Units.YardToM;
        double theta = Zeroing.ZeroAngle(integ, v0, zeroRange, 0.04);
        Near.Equal(0.04, Zeroing.HeightAtRange(integ, v0, theta, zeroRange), 1e-3);
    }

    [Fact]
    public void HeightAtRangeIsNaNWhenNotReached()
    {
        var integ = new PointMassIntegrator(StandardDrag.G7(0.243), Atmosphere.Standard);
        Assert.True(double.IsNaN(Zeroing.HeightAtRange(integ, 800.0, 0.01, 5000.0, maxTime: 1.0)));
    }

    [Fact]
    public void ZeroAngle_UnreachableZero_GivesUpAfterTheTwoBracketingShots()
    {
        int calls = 0;
        var integ = new PointMassIntegrator(new FuncDrag(speed => { calls++; return 0.5 * speed; }), Atmosphere.Standard, dt: 0.0005);
        Assert.Throws<InvalidOperationException>(() => Zeroing.ZeroAngle(integ, 800.0, 5000.0, 0.04, maxTime: 1.0));
        int perShot = 4 * (int)(1.0 / 0.0005) + 8;   // RK4: 4 drag evaluations a step, 2000 steps
        Assert.True(calls <= 2 * perShot, $"{calls} drag evaluations, more than two shots");
    }
}
