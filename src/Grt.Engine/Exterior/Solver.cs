// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>3-DOF point-mass firing solution.</summary>
public sealed class Solver
{
    /// <summary>Zeroes the rifle, fires one trajectory at the zero angle and samples a row at each requested range.
    /// Ranges not reached within <see cref="ShotInputs.MaxTime"/> are omitted; match rows by
    /// <see cref="TrajectoryRow.RangeM"/>, not by index.</summary>
    public TrajectorySolution Solve(ShotInputs inputs)
    {
        double mv = inputs.MuzzleVelocityTempCoeff is { } coeff && inputs.PropellantTempC is { } propT
            ? MuzzleVelocityTemp.Adjusted(inputs.MuzzleVelocity, coeff, propT, inputs.MuzzleVelocityRefTempC)
            : inputs.MuzzleVelocity;

        Vec3? omega = inputs.LatitudeDeg is { } lat && inputs.AzimuthDeg is { } az && inputs.EnableCoriolis
            ? Coriolis.Omega(lat, az)
            : null;

        double? sg = inputs.BulletDiameterM is { } dia && inputs.BulletLengthM is { } len && inputs.TwistRateMPerTurn is { } twist
            ? Stability.MillerSg(inputs.MassKg, dia, len, twist, mv, inputs.Atmosphere)
            : null;
        double? lengthCal = inputs.BulletDiameterM is { } d2 && inputs.BulletLengthM is { } l2 ? l2 / d2 : null;

        // Inclined fire: gravity in the line-of-sight frame (x along the inclined bore, y perpendicular).
        const double gAccel = 9.80665;
        double inclRad = inputs.InclinationDeg * Units.DegToRad;
        var gravityVec = new Vec3(-gAccel * System.Math.Sin(inclRad), -gAccel * System.Math.Cos(inclRad), 0.0);
        var integ = new PointMassIntegrator(inputs.DragModel, inputs.Atmosphere, inputs.Wind, omega, gravityVec,
            inputs.DragScale, inputs.TimeStep);

        // The rifle is zeroed on the flat: solve the bore-to-sight angle with level gravity, then fire it along the incline.
        var zeroInteg = inclRad == 0.0
            ? integ
            : new PointMassIntegrator(inputs.DragModel, inputs.Atmosphere, inputs.Wind, omega, new Vec3(0.0, -gAccel, 0.0),
                inputs.DragScale, inputs.TimeStep);
        double theta0 = Zeroing.ZeroAngle(zeroInteg, mv, inputs.ZeroRange, inputs.SightHeight, inputs.MaxTime);

        var sortedRanges = inputs.Ranges.OrderBy(r => r).ToArray();
        var rows = new List<TrajectoryRow>(sortedRanges.Length);

        var s = new State(Vec3.Zero, new Vec3(mv * System.Math.Cos(theta0), mv * System.Math.Sin(theta0), 0.0), 0.0);
        var prev = s;
        int idx = 0;
        double crosswind = inputs.Wind.Z;
        double speedOfSound = inputs.Atmosphere.SpeedOfSound;

        void Emit(double range, State a, State b)
        {
            double dx = b.Position.X - a.Position.X;
            double t = dx > 0.0 ? (range - a.Position.X) / dx : 0.0;
            double Lerp(double p, double q) => p + t * (q - p);
            var pos = new Vec3(range, Lerp(a.Position.Y, b.Position.Y), Lerp(a.Position.Z, b.Position.Z));
            var vel = new Vec3(Lerp(a.Velocity.X, b.Velocity.X), Lerp(a.Velocity.Y, b.Velocity.Y), Lerp(a.Velocity.Z, b.Velocity.Z));
            double tof = Lerp(a.Time, b.Time);
            double speed = vel.Magnitude;

            // Spin drift and aero jump ride on a calm-air zero (nonzero even at the zero range); Coriolis is integrated.
            double spinM = sg is { } sgS && inputs.EnableSpinDrift ? SpinDrift.Metres(sgS, tof, inputs.TwistRightHand) : 0.0;
            double jumpRad = sg is { } sgJ && lengthCal is { } lc && inputs.EnableAeroJump
                ? AeroJump.AngleRad(sgJ, lc, crosswind, inputs.TwistRightHand)
                : 0.0;
            double jumpM = jumpRad * range;

            double totalZ = pos.Z + spinM;
            double rel = (pos.Y - inputs.SightHeight) + jumpM;
            // No come-up at the muzzle (strelok held the zero range's angle there, a bogus first dope line).
            double elevationRad = range > 0.0 ? System.Math.Atan2(-rel, range) : 0.0;
            // Windage is the dial correction (into the wind), the mirror of the drift.
            double windageRad = range > 0.0 ? System.Math.Atan2(-totalZ, range) : 0.0;
            double leadRad = inputs.TargetSpeedMps != 0.0 && range > 0.0
                ? System.Math.Atan2(inputs.TargetSpeedMps * tof, range)
                : 0.0;
            rows.Add(new TrajectoryRow(
                RangeM: range,
                DropM: rel,
                WindM: totalZ,
                Velocity: speed,
                Mach: speed / speedOfSound,
                EnergyJ: 0.5 * inputs.MassKg * speed * speed,
                TimeOfFlight: tof,
                ElevationMil: Units.RadToMil(elevationRad),
                ElevationMoa: Units.RadToMoa(elevationRad),
                WindageMil: Units.RadToMil(windageRad),
                WindageMoa: Units.RadToMoa(windageRad),
                Supersonic: speed > speedOfSound,
                SpinDriftM: spinM,
                AeroJumpM: jumpM,
                LeadMil: Units.RadToMil(leadRad),
                LeadMoa: Units.RadToMoa(leadRad)));
        }

        while (idx < sortedRanges.Length && sortedRanges[idx] <= 0.0)
        {
            Emit(sortedRanges[idx], s, s);
            idx++;
        }

        while (idx < sortedRanges.Length && s.Time < inputs.MaxTime)
        {
            prev = s;
            s = integ.Step(s);
            while (idx < sortedRanges.Length && s.Position.X >= sortedRanges[idx])
            {
                Emit(sortedRanges[idx], prev, s);
                idx++;
            }
        }

        return new TrajectorySolution(theta0, rows);
    }
}
