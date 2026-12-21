// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

public static class Zeroing
{
    /// <summary>Bullet height (m) at downrange distance <paramref name="range"/> fired from the origin at
    /// <paramref name="theta"/> rad; NaN if not reached within <paramref name="maxTime"/>.</summary>
    public static double HeightAtRange(PointMassIntegrator integrator, double muzzleVelocity, double theta, double range,
        double maxTime = 12.0)
    {
        var s = new State(Vec3.Zero, new Vec3(muzzleVelocity * System.Math.Cos(theta), muzzleVelocity * System.Math.Sin(theta), 0.0), 0.0);
        var prev = s;
        while (s.Position.X < range && s.Time < maxTime)
        {
            prev = s;
            s = integrator.Step(s);
        }
        if (s.Position.X < range) return double.NaN;
        double dx = s.Position.X - prev.Position.X;
        if (dx <= 0.0) return s.Position.Y;
        double t = (range - prev.Position.X) / dx;
        return prev.Position.Y + t * (s.Position.Y - prev.Position.Y);
    }

    /// <summary>Bore elevation angle (rad) that puts the bullet at <paramref name="sightHeight"/> at
    /// <paramref name="zeroRange"/> (secant method).</summary>
    public static double ZeroAngle(PointMassIntegrator integrator, double muzzleVelocity, double zeroRange, double sightHeight,
        double maxTime = 12.0)
    {
        double theta0 = System.Math.Atan2(sightHeight, zeroRange);
        double a = theta0 - 0.02;
        double b = theta0 + 0.02;
        double fa = HeightAtRange(integrator, muzzleVelocity, a, zeroRange, maxTime) - sightHeight;
        double fb = HeightAtRange(integrator, muzzleVelocity, b, zeroRange, maxTime) - sightHeight;
        if (double.IsNaN(fa) && double.IsNaN(fb))   // neither bracketing shot reaches: don't run 50 more full flights
            throw new InvalidOperationException($"zeroAngle: zero range {zeroRange} m not reached");
        for (int i = 0; i < 50; i++)
        {
            if (fb - fa == 0.0) return b;
            double c = b - fb * (b - a) / (fb - fa);
            double fc = HeightAtRange(integrator, muzzleVelocity, c, zeroRange, maxTime) - sightHeight;
            a = b; fa = fb;
            b = c; fb = fc;
            if (System.Math.Abs(fc) < 1e-6) return c;
        }
        if (!(System.Math.Abs(fb) < 1e-4))
            throw new InvalidOperationException($"zeroAngle failed to converge (residual={fb} m)");
        return b;
    }
}
