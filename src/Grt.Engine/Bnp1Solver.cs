// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Engine;

/// <summary>
/// BNP1 mode: a lumped-parameter interior-ballistics solver (design spec "The model"). State (Z, x, v) is
/// integrated by fixed-step RK4 in time; the mean gas pressure comes from Résal's energy equation with covolume,
/// heat loss and bore friction. Inputs come from the same Work/Propellant as GRT mode, and the output fills the
/// same <see cref="Result"/> in GRT's units (bar, m, m/s, ms, J). One instance runs one load.
/// </summary>
public sealed class Bnp1Solver
{
    readonly Work W;
    readonly Propellant P;
    readonly Bnp1Options O;
    public Result R { get; } = new();
    internal Bnp1Powder Powder { get; }

    // SI working values, set by Setup (internal: tests recompute the energy balance from them)
    internal double C, Mb, A, D, V0, F, K, Eta, BaSi, T0, Twall, Pstart, XeEff, FricForce;
    /// <summary>Test hook: replaces Φ with PhiHook(Φ) (no real load reaches Φ ≤ 0).</summary>
    internal Func<double, double>? PhiHook { get; init; }

    /// <summary>OBT half nodes (Settings.HalfNodes), as in GRT mode.</summary>
    public bool HalfNodes { get; init; }

    // pressure-ratio constants
    /// <summary>Set when Φ ≤ 0, Pb is not finite or a moving bullet's Pmean ≤ 0 anywhere in a step: the run stops with invalidData.</summary>
    bool nonPhysical;

    public Bnp1Solver(Work w, Propellant p, Bnp1Powder powder, Bnp1Options? options = null)
    {
        W = w;
        P = p;
        Powder = powder;
        O = options ?? new Bnp1Options();
        if (O.ErosiveAddK > 0 && !(O.ErosiveWeb > 0))
            throw new ArgumentException("Bnp1Options.ErosiveAddK needs ErosiveWeb > 0 (the web thickness, m)", nameof(options));
        ErosAdd = O.ErosiveAddK > 0 ? 2 * O.ErosiveAddK / O.ErosiveWeb : 0;
    }

    /// <summary>The additive erosive term's coefficient, 1/m: 2·k/D, so it adds f(Z)·2·k·v/D to dZ/dt (0 = off).</summary>
    readonly double ErosAdd;

    // ---- setup -------------------------------------------------------------

    /// <summary>Inputs as GRT mode reads them (Solver.ComputeBaseValues), converted to SI.</summary>
    bool Setup()
    {
        var (tcc, tch) = Solver.Coefficients(P.tcc, P.tch);
        XeEff = Solver.XeEff(W);
        V0 = Geometry.VbSeated(W.casevol, W.Dbul, W.gdepth, W.gtaildiaA, W.gtaildiaB, W.gtailh,
            W.isShotShell ? 0 : W.gtailtype); // as Solver.VbSeated
        // A charge of a powder without a density has no load ratio: flag the powder, as Solver.ComputeMain does
        if (!W.isShotShell && P.mc > 0 && !(P.pcd > 0)) { R.LoadRatio = 0; R.invalidPropellant = true; return false; }
        R.LoadRatio = W.isShotShell ? 1.0 : P.mc > 0 ? P.mc / P.pcd / V0 : 0;   // no charge: invalid below, ratio 0
        if (XeEff > 0 && XeEff < W.xe) R.xpOffset = W.xe - XeEff;

        C = P.mc;
        Mb = W.mp;
        A = W.Aeff;
        // the groove diameter, as the book's heat loss and friction use (Aeff's diameter is 1-2 % under it)
        D = W.Dz > 0 ? W.Dz : Math.Sqrt(4 * A / Math.PI);
        F = Bnp1Model.Force(Powder.Base);
        K = Bnp1Model.K(Powder.Base);
        T0 = Bnp1Model.T0(Powder.Base);
        // the barrel starts at the load's temperature (the book's eq 7.32), not P-Max's fixed 0 °C
        Twall = P.pt + 273.15;
        // Covolume off = the classical ideal-gas baseline η = 1/ρ: burnt gas keeps the grains' own volume.
        Eta = O.Covolume ? Bnp1Model.Covolume : 1 / Bnp1Model.Density;
        // GRT's burn law is dZ/dt = Ba·p/po (Solver.fn_Z: Z = v·mS·Ba/(A·po)), so Ba/po is the SI vivacity, 1/(Pa·s)
        BaSi = Solver.BaPt(Powder.Ba, P.pt, tcc, tch) / W.po;
        Pstart = O.ShotStart ? O.ShotStartScale * Bnp1Model.ShotStartPressure : 0;   // scale 1 is exact
        // Kolbe's constant bore friction (the book, via BNP1); GRT's gfriction is not used in this mode
        FricForce = O.Friction ? O.FrictionScale * Bnp1Model.FrictionForce(Mb, D) : 0;   // scale 1 is exact

        return C > 0 && Mb > 0 && A > 0 && V0 > 0 && XeEff > 0 && BaSi > 0 && W.po > 0
               && FreeVolume(0, 0) > 0 && double.IsFinite(BaSi);
    }

    // ---- model -------------------------------------------------------------

    double FreeVolume(double x, double z) => V0 + A * x - C / Bnp1Model.Density * (1 - z) - Eta * C * z;

    // the factor scales P-Max's heat loss (1 = P-Max: x * 1.0 is exact, so the default runs as before)
    double HeatLoss(double x) => O.HeatLoss * Bnp1Model.HeatLoss(T0, x, D, C, Twall);

    /// <summary>Friction on the bullet, N: the full force once moving; at rest it only holds the bullet back
    /// (never more than the gas push, so it can't drive the bullet backwards).</summary>
    /// <summary>The erosive burn-rate factor at bullet speed v (m/s): 1 + k·max(0, v − v0); exactly 1 when off (the default).</summary>
    double Erosive(double v) => O.ErosiveK > 0 ? 1 + O.ErosiveK * Math.Max(0, v - O.ErosiveV0) : 1;

    /// <summary>The burn rate's Λ (dZ/dt = Λ·Pb) at burnt fraction z, bullet speed v, chamber pressure pb (Pa). Off (the
    /// default), the additive erosive term is skipped, so this is the old expression bit for bit.</summary>
    double Lambda(double z, double v, double pb)
    {
        double f = Bnp1Model.FormFunction(z);
        double l = BaSi * Erosive(v) * f * Bnp1Model.PressureFactor(pb, O.PressureExponent);
        return ErosAdd > 0 && pb > 0 ? l + ErosAdd * f * v / pb : l;
    }

    /// <summary>Checks: the additive erosive term's share of the Vieille burn rate at
    /// chamber pressure pb (Pa) and bullet speed v (m/s), k·v / (β·pⁿ) = (2k/D)·v / (Ba·pb·PF(pb)); 0 when off. Valid
    /// after <see cref="ComputeMain"/>.</summary>
    public double ErosiveAddGain(double pb, double v)
        => ErosAdd > 0 ? ErosAdd * v / (BaSi * pb * Bnp1Model.PressureFactor(pb, O.PressureExponent)) : 0;

    double FrictionForce(double v, double push) => v > 0 ? FricForce : Math.Clamp(push, 0, FricForce);

    /// <summary>State: Z, x, v, friction energy.</summary>
    struct State
    {
        public double Z, X, V, Ef;
        public static State operator +(State a, State b) => new() { Z = a.Z + b.Z, X = a.X + b.X, V = a.V + b.V, Ef = a.Ef + b.Ef };
        public static State operator *(double h, State a) => new() { Z = h * a.Z, X = h * a.X, V = h * a.V, Ef = h * a.Ef };
    }

    /// <summary>Base (Ps) and chamber/breech (Pb) pressure in Pa. As in P-Max (BNP1), the
    /// energy balance gives the chamber pressure, and the base pressure that drives the bullet is Ps = Φ·Pb.</summary>
    (double Ps, double Pb) Pressures(in State s)
    {
        double z = Math.Clamp(s.Z, 0, 1);
        double ke = 0.5 * Mb * s.V * s.V + C * s.V * s.V / 6;
        double pb = (F * C * z - (K - 1) * (ke + HeatLoss(s.X) + s.Ef)) / FreeVolume(s.X, z);
        double phi = O.BritishRatio ? Bnp1Model.BritishPressureRatio(C, Mb, z)
            : Bnp1Model.PressureRatio(C, Mb, A, s.V, Lambda(z, s.V, pb), z);
        if (PhiHook != null) phi = PhiHook(phi);
        double ps = pb * phi;
        // Non-physical: Φ ≤ 0, a non-finite pressure, or (once moving, v > 0) a chamber pressure at or below 0,
        // when (k−1)(KE + Eh) outgrows F·C·Z (light bullets; the heat-loss formula matches P-Max's).
        if (!(phi > 0) || !double.IsFinite(ps) || (s.V > 0 && pb <= 0)) nonPhysical = true;
        return (ps, pb);
    }

    /// <summary>The derivative at <paramref name="s"/>, whose Pressures(s) are <paramref name="p"/>.</summary>
    State Deriv(in State s, bool moving, (double Ps, double Pb) p)
    {
        var (ps, pb) = p;
        double z = Math.Clamp(s.Z, 0, 1);
        // Erosive(v) is exactly 1 when off, and BaSi * 1 == BaSi, so the default runs bit for bit as before
        var d = new State { Z = BaSi * Erosive(s.V) * Bnp1Model.FormFunction(z) * pb * Bnp1Model.PressureFactor(pb, O.PressureExponent) };
        // additive erosive term (off by default: skipped, so the default is unchanged): the regression rate k·v on the
        // same burning surface, f(Z)·(2/D)·k·v
        if (ErosAdd > 0) d.Z += ErosAdd * Bnp1Model.FormFunction(z) * s.V;
        if (moving)
        {
            double ff = FrictionForce(s.V, A * ps);
            d.X = s.V;
            d.V = (A * ps - ff) / Mb;
            d.Ef = ff * s.V;
        }
        return d;
    }

    State Deriv(in State s, bool moving) => Deriv(s, moving, Pressures(s));

    /// <summary>One step from <paramref name="s"/>, whose Pressures(s) the caller already has (<paramref name="p"/>):
    /// Pressures is pure, so reusing it for k1 gives the same bits as recomputing it.</summary>
    State Rk4(in State s, (double Ps, double Pb) p, double h, bool moving)
    {
        var k1 = Deriv(s, moving, p);
        var k2 = Deriv(s + (h / 2) * k1, moving);
        var k3 = Deriv(s + (h / 2) * k2, moving);
        var k4 = Deriv(s + h * k3, moving);
        var n = s + (h / 6) * (k1 + 2 * k2 + 2 * k3 + k4);
        n.Z = Math.Clamp(n.Z, 0, 1);
        n.V = Math.Max(0, n.V);
        return n;
    }

    /// <summary>Initial burnt fraction: enough powder burnt to fill the free volume at the shot-start pressure
    /// (1 bar if none), at most 5 %. Solves Pign·V(0, Z0) = F·C·Z0.</summary>
    double InitialZ()
    {
        double pIgn = Pstart > 0 ? Pstart : 1e5;
        double den = F * C - pIgn * (C / Bnp1Model.Density - Eta * C);
        double z0 = den > 0 ? pIgn * (V0 - C / Bnp1Model.Density) / den : 1;
        return Math.Clamp(z0, 0, 0.05);
    }

    /// <summary>The point at <paramref name="s"/>, whose chamber pressure Pressures(s).Pb is <paramref name="pb"/>.</summary>
    ResultPoint Point(in State s, double t, double pb)
    {
        double z = Math.Clamp(s.Z, 0, 1);
        return new ResultPoint
        {
            pressure = pb / 1e5, velocity = s.V, x = s.X, xp = R.xpOffset + s.X, z = z, time = t * 1000,
            energy = 0.5 * Mb * s.V * s.V, Eprop = F * C * z / (K - 1), Eheat = HeatLoss(s.X), Efriction = s.Ef,
        };
    }

    // ---- driver ------------------------------------------------------------

    /// <summary>Most points kept in R.Points: past this the spacing doubles and every other point is dropped.</summary>
    const int MaxPoints = 2000;

    public void ComputeMain()
    {
        if (!Setup()) { R.invalidData = true; return; }

        double h = O.Step, t = 0, spacing = 1e-6, tLast = 0;
        var s = new State { Z = InitialZ() };
        bool moving = Pstart <= 0, atMuzzle = false;
        // Pressures of the current state, computed once per accepted state and reused (start check, k1, points)
        var ps = Pressures(s);
        var pts = new List<ResultPoint> { Point(s, 0, ps.Pb) };
        double pMax = ps.Pb;
        ResultPoint? peak = pts[0], burnout = null;
        while (true)
        {
            if (!moving && ps.Ps > Pstart) moving = true;
            var n = Rk4(s, ps, h, moving);
            double tn = t + h;
            if (n.X >= XeEff)
            {
                // land exactly at the muzzle (linear in the last step)
                double f = (XeEff - s.X) / (n.X - s.X);
                n = s + f * (n + (-1.0) * s);
                n.X = XeEff;
                tn = t + f * h;
                atMuzzle = true;
            }
            s = n;
            t = tn;
            ps = Pressures(s);
            double pb = ps.Pb;
            // non-physical pressure (see Pressures) or a non-finite state: stop and flag, muzzle values stay 0
            if (nonPhysical || !double.IsFinite(s.Z + s.X + s.V)) { R.invalidData = true; break; }

            ResultPoint? pt = null;
            if (pb > pMax) { pMax = pb; peak = pt = Point(s, t, pb); }
            if (burnout == null && s.Z >= 1) burnout = pt ??= Point(s, t, pb);
            if (atMuzzle || t - tLast >= spacing)
            {
                pts.Add(pt ?? Point(s, t, pb));
                tLast = t;
                if (pts.Count > MaxPoints)
                {
                    // drops every other point, from the next-to-last down to index 1 (the first and the last stay):
                    // the points the old RemoveAt loop dropped, in one pass
                    int count = pts.Count, kept = 0;
                    for (int i = 0; i < count; i++)
                        if (i == 0 || i == count - 1 || (count - 2 - i) % 2 != 0) pts[kept++] = pts[i];
                    pts.RemoveRange(kept, count - kept);
                    spacing *= 2;
                }
            }
            if (atMuzzle) break;
            if (t >= O.TimeLimit) { R.invalidPressure = true; R.Bnp1TimedOut = true; break; }
        }

        // the peak and burnout steps always appear, in time order
        foreach (var sp in new[] { peak, burnout })
            if (sp != null && !pts.Contains(sp))
            {
                int i = pts.FindIndex(q => q.time > sp.time);
                pts.Insert(i < 0 ? pts.Count : i, sp);
            }
        R.Points.AddRange(pts);
        R.PointIdxPmax = peak == null ? -1 : R.Points.IndexOf(peak);
        R.MaxPressure = peak?.pressure ?? 0;
        R.BurnoutInBarrel = burnout != null && atMuzzle && burnout.x < XeEff;
        R.PointIdxBurnout = burnout != null ? R.Points.IndexOf(burnout) : R.Points.Count - 1;
        if (R.invalidData) return;
        if (!R.Points.All(q => double.IsFinite(q.pressure) && double.IsFinite(q.velocity))) { R.invalidData = true; return; }
        if (!atMuzzle) return; // time limit: muzzle values stay 0

        var last = R.Points[^1];
        R.MuzzleVelocity = last.velocity;
        R.MaxVelocity = R.Points.Max(q => q.velocity);
        R.MuzzlePressure = last.pressure;
        R.MuzzleEnergy = last.energy;
        R.MuzzleTime = last.time;
        R.z = last.z;
        // GRT's Ekin and Eprop are taken at the end of burning (burnout, or the muzzle if still burning)
        var end = R.BurnoutInBarrel ? burnout! : last;
        R.Ekin = 0.5 * (Mb + C / 3) * end.velocity * end.velocity;
        R.Eprop = end.Eprop;
        R.Efficiency = R.MuzzleEnergy / (F * C / (K - 1));
        R.PointIdxVmax = R.Points.FindIndex(q => q.velocity == R.MaxVelocity);
        Solver.Summarize(R, W, K, C, V0 + A * XeEff, HalfNodes);
    }
}
