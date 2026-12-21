// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>Integrator state: position (m), velocity (m/s), time (s).</summary>
public readonly record struct State(Vec3 Position, Vec3 Velocity, double Time);

/// <summary>3-DOF point-mass integrator: drag opposing air-relative velocity plus gravity (and optional Coriolis),
/// constant atmosphere and wind, fixed-step RK4.</summary>
public sealed class PointMassIntegrator
{
    private readonly IDragModel _drag;
    private readonly Atmosphere _atmosphere;
    private readonly Vec3 _wind;
    private readonly Vec3? _earthRotation;
    private readonly Vec3 _gravity;
    private readonly double _dragScale;

    /// <summary>Time step, s.</summary>
    public double Dt { get; }

    /// <param name="gravity">Defaults to (0, −9.80665, 0) m/s².</param>
    public PointMassIntegrator(IDragModel drag, Atmosphere atmosphere, Vec3 wind = default, Vec3? earthRotation = null,
        Vec3? gravity = null, double dragScale = 1.0, double dt = 0.0005)
    {
        _drag = drag;
        _atmosphere = atmosphere;
        _wind = wind;
        _earthRotation = earthRotation;
        _gravity = gravity ?? new Vec3(0.0, -9.80665, 0.0);
        _dragScale = dragScale;
        Dt = dt;
    }

    public Vec3 Acceleration(Vec3 velocity)
    {
        var rel = velocity - _wind;
        double speed = rel.Magnitude;
        var dragAccel = speed <= 0.0 ? Vec3.Zero : rel * (-_drag.Retardation(speed, _atmosphere) * _dragScale / speed);
        var a = dragAccel + _gravity;
        // Coriolis: -2*(omega x v) = 2*(v x omega), on the ground velocity.
        if (_earthRotation is { } omega) a += velocity.Cross(omega) * 2.0;
        return a;
    }

    public State Step(State s)
    {
        double dt = Dt;
        var v = s.Velocity;
        var k1v = Acceleration(v);
        var k2v = Acceleration(v + k1v * (dt / 2.0));
        var k3v = Acceleration(v + k2v * (dt / 2.0));
        var k4v = Acceleration(v + k3v * dt);

        var k1p = v;
        var k2p = v + k1v * (dt / 2.0);
        var k3p = v + k2v * (dt / 2.0);
        var k4p = v + k3v * dt;

        var newVel = v + (k1v + k2v * 2.0 + k3v * 2.0 + k4v) * (dt / 6.0);
        var newPos = s.Position + (k1p + k2p * 2.0 + k3p * 2.0 + k4p) * (dt / 6.0);
        return new State(newPos, newVel, s.Time + dt);
    }
}
