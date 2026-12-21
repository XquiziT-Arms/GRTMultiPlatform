// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Engine;

/// <summary>One run of <see cref="BlackPowderModel"/>: muzzle velocity m/s, peak chamber pressure Pa, fraction burnt
/// at the muzzle.</summary>
public sealed record BlackPowderShot(double MuzzleVelocity, double MaxPressure, double BurntAtMuzzle);

/// <summary>One step of a <see cref="BlackPowderModel"/> run: time s from ignition, bullet travel m, velocity m/s,
/// chamber pressure Pa.</summary>
public readonly record struct BlackPowderPoint(double Time, double Travel, double Velocity, double Pressure);

/// <summary>Kolbe's numerical system for black powder (Classical Internal Ballistics §10.7, BNP1): BNP1 mode's
/// lumped model (Résal with Noble-Abel covolume, m + C/3 in the gas energy, Φ for the base pressure, heat loss, bore
/// friction) with a black powder burn law. Kernels are spheres whose radius burns back at dr/dt = 0.65·P^0.3 (in/s,
/// psi, chamber pressure), so Z = 1 − (r/r0)³. Powder properties are the book's Table 10.6, except force, bulk
/// density and flame temperature, which are BNP1's final settings. SI
/// throughout. Over the 21 measured round-ball loads of BNP1's table (Blackpowder Reloading Manual): mean 0.0%,
/// mean |error| 1.4%, rms 1.8%, worst +4.5%.</summary>
public static class BlackPowderModel
{
    const double Inch = 0.0254, Pound = 0.45359237, Psi = Units.Psi, PoundForce = 4.4482216152605;

    /// <summary>Ratio of specific heats (Table 10.6).</summary>
    public const double K = 1.22;
    /// <summary>Force, J/kg: 1.1e6 in-lb/lb (the book's p. 32 figure; Table 10.6's 935,000 is an
    /// error).</summary>
    public const double Force = 1.1e6 * Inch * PoundForce / Pound;
    /// <summary>Covolume, m³/kg: 18.2 in³/lb (Table 10.6).</summary>
    public const double Covolume = 18.2 * Inch * Inch * Inch / Pound;
    /// <summary>Kernel density, kg/m³: 0.0506 lb/in³ (Table 10.6).</summary>
    public const double Density = 0.0506 * Pound / (Inch * Inch * Inch);
    /// <summary>Bulk density, kg/m³: 0.033 lb/in³. The charge fills the chamber at this density.</summary>
    public const double BulkDensity = 0.033 * Pound / (Inch * Inch * Inch);
    /// <summary>Flame temperature, K, for the heat loss: BNP1's 1053 K (F·M/R with M = 32).</summary>
    public const double FlameTemperature = 1053;
    /// <summary>Barrel wall temperature, K, for the heat loss: BNP1's 60°F (288.7 K, 520°R).</summary>
    public const double WallTemperature = 288.7;
    /// <summary>Burn law dr/dt = BurnCoefficient·P^BurnExponent with r in inches, t in s, P in psi (eq. 10.27).</summary>
    public const double BurnCoefficient = 0.65, BurnExponent = 0.3;
    /// <summary>Shot-start pressure, Pa: 500 psi (1000 psi gives the same speeds).</summary>
    public const double ShotStartPressure = 500 * Psi;
    /// <summary>Bore friction as a constant resisting pressure, Pa: BNP1's 40 lb on the .50 ball (bore 0.500 in), about
    /// 204 psi. Constant in pressure rather than force, so the force (this times the bore area) falls with calibre. It
    /// slows the ball from shot start, and its work comes out of the gas energy.</summary>
    public const double FrictionPressure = 40 * PoundForce / (Math.PI / 4 * (0.5 * Inch) * (0.5 * Inch));

    /// <summary>Longest run, s, before giving up (the bullet stalls).</summary>
    const double TimeLimit = 0.05;

    /// <summary>A shot: charge and bullet in kg, bore diameter, barrel length and average kernel diameter in m. The
    /// charge sits at bulk density behind the bullet, so the bullet travels the barrel less the charge column. Null
    /// when an input is not above zero, the charge column fills the barrel, or the bullet does not leave the barrel.
    /// Bore friction is <see cref="FrictionPressure"/> over the bore area. When the heat lost to the barrel (eq. 7.32,
    /// which grows with travel) uses up the gas energy before the muzzle, the gas can no longer push: the run ends there
    /// and the friction alone slows the bullet to the muzzle (null when it stops first).
    /// <paramref name="step"/> is the RK4 time step, s. <paramref name="trace"/>, when given, gets every step from
    /// ignition to the muzzle (BNP1's graphs).</summary>
    public static BlackPowderShot? Run(double charge, double bullet, double bore, double barrel, double kernel,
        double step = 2e-7, List<BlackPowderPoint>? trace = null)
    {
        if (!(charge > 0 && bullet > 0 && bore > 0 && barrel > 0 && kernel > 0 && step > 0)) return null;
        double a = Math.PI / 4 * bore * bore, v0 = charge / BulkDensity, travel = barrel - v0 / a, friction = FrictionPressure * a;
        if (!(travel > 0) || !double.IsFinite(travel)) return null;
        // dZ/dt = lambda·(1 − Z)^(2/3)·P^0.3 with P in Pa: 3·(dr/dt)/r0 in SI
        double lambda = 3 * BurnCoefficient * Inch / (kernel / 2) / Math.Pow(Psi, BurnExponent);

        double FreeVolume(double x, double z) => v0 + a * x - charge / Density * (1 - z) - Covolume * charge * z;
        double Chamber(double z, double x, double v) =>
            (Force * charge * z - (K - 1) * (0.5 * bullet * v * v + charge * v * v / 6
                + Bnp1Model.HeatLoss(FlameTemperature, x, bore, charge, WallTemperature) + friction * x)) / FreeVolume(x, z);
        double BurnRate(double z, double p) => z < 1 && p > 0 ? lambda * Math.Pow(1 - z, 2.0 / 3) * Math.Pow(p, BurnExponent) : 0;

        (double Z, double X, double V) Deriv((double Z, double X, double V) s, bool moving)
        {
            double z = Math.Clamp(s.Z, 0, 1), p = Chamber(z, s.X, s.V), dz = BurnRate(z, p);
            if (!moving) return (dz, 0, 0);
            double ps = p * Bnp1Model.PressureRatio(charge, bullet, a, s.V, p > 0 ? dz / p : 0, z);
            // friction resists the push; a ball at rest stays there while the push is below it
            return (dz, s.V, (a * ps - (s.V > 0 ? friction : Math.Clamp(a * ps, 0, friction))) / bullet);
        }

        // start from 1 bar in the chamber, the powder burnt to reach it (book §10.3, way a)
        double pIn = 1e5;
        var st = (Z: pIn * (v0 - charge / Density) / (Force * charge - pIn * (charge / Density - Covolume * charge)), X: 0.0, V: 0.0);
        double pMax = 0, t = 0, h = step, pLast = Chamber(st.Z, st.X, st.V);
        bool moving = false;
        trace?.Add(new(0, 0, 0, pLast));
        while (t < TimeLimit)
        {
            if (!moving && Chamber(st.Z, st.X, st.V) > ShotStartPressure) moving = true;
            var k1 = Deriv(st, moving);
            var k2 = Deriv((st.Z + h / 2 * k1.Z, st.X + h / 2 * k1.X, st.V + h / 2 * k1.V), moving);
            var k3 = Deriv((st.Z + h / 2 * k2.Z, st.X + h / 2 * k2.X, st.V + h / 2 * k2.V), moving);
            var k4 = Deriv((st.Z + h * k3.Z, st.X + h * k3.X, st.V + h * k3.V), moving);
            var n = (Z: Math.Clamp(st.Z + h / 6 * (k1.Z + 2 * k2.Z + 2 * k3.Z + k4.Z), 0, 1),
                X: st.X + h / 6 * (k1.X + 2 * k2.X + 2 * k3.X + k4.X),
                V: Math.Max(0, st.V + h / 6 * (k1.V + 2 * k2.V + 2 * k3.V + k4.V)));
            if (n.X >= travel)
            {
                double f = (travel - st.X) / (n.X - st.X);
                var m = (Z: st.Z + f * (n.Z - st.Z), X: travel, V: st.V + f * (n.V - st.V));
                trace?.Add(new(t + f * h, travel, m.V, Chamber(m.Z, travel, m.V)));
                return double.IsFinite(m.V) && double.IsFinite(pMax) ? new BlackPowderShot(m.V, pMax, m.Z) : null;
            }
            var prev = st;
            st = n;
            t += h;
            double p = Chamber(st.Z, st.X, st.V);
            if (!double.IsFinite(p)) return null;
            if (moving && p <= 0) return Coast(prev, t - h, pLast, p);
            pMax = Math.Max(pMax, p);
            pLast = p;
            trace?.Add(new(t, st.X, st.V, p));
        }
        return null;

        // The chamber pressure fell from pPrev > 0 to p <= 0 in the step from `from` (time t0) to st: the heat loss has
        // taken the gas energy. End where it reached 0 (linear in the step) and let the friction alone slow the bullet
        // to the muzzle; null when it stops first.
        BlackPowderShot? Coast((double Z, double X, double V) from, double t0, double pPrev, double p)
        {
            double f = pPrev / (pPrev - p);
            var m = (Z: from.Z + f * (st.Z - from.Z), X: from.X + f * (st.X - from.X), V: from.V + f * (st.V - from.V));
            double tm = t0 + f * h;
            if (!(m.V > 0) || !double.IsFinite(m.V + m.X + m.Z)) return null;
            double left = travel - m.X, v2 = m.V * m.V - 2 * friction / bullet * left;
            if (!(v2 > 0)) return null;   // the friction stops the bullet in the barrel
            double vMuzzle = Math.Sqrt(v2), tMuzzle = tm + 2 * left / (m.V + vMuzzle);
            if (!(tMuzzle < TimeLimit)) return null;   // as slowly as that, the bullet stalls (see TimeLimit)
            trace?.Add(new(tm, m.X, m.V, 0));
            trace?.Add(new(tMuzzle, travel, vMuzzle, 0));
            return new BlackPowderShot(vMuzzle, pMax, m.Z);
        }
    }
}
