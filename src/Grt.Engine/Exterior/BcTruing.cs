// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Engine.Exterior;

/// <summary>How a drop is given: the correction dialed up to hit (an angle, in MOA or mil), or the distance the bullet
/// landed under the aim (inches or cm).</summary>
public enum TruingDropUnit { Moa, Mil, Inch, Cm }

/// <summary>One measured point: the distance from the muzzle (m) and the speed there (m/s), or the drop there in its base
/// unit (an angle in radians for MOA and mil, a length in m for inches and cm; + is below the line of sight).</summary>
public readonly record struct TruingPoint(double RangeM, double Value);

/// <summary>Why a truing found no BC. <see cref="TruingOutcome.Point"/> says which point (0-based) for the ones about a
/// point.</summary>
public enum TruingProblem
{
    None,
    /// <summary>Speeds need two points at least; drops one.</summary>
    TooFew,
    /// <summary>A number that is not a number, or out of reach (no distance above 0, no speed above 0, …).</summary>
    BadPoint,
    /// <summary>Two points at the same distance.</summary>
    SameRange,
    /// <summary>A speed down range that is not below the nearest speed.</summary>
    NotSlower,
    /// <summary>A drop at or inside the zero range: it says next to nothing about the drag.</summary>
    InsideZero,
    /// <summary>A drop that is not below the line of sight (0 or up).</summary>
    NotBelow,
    /// <summary>No BC in the searched span matches the point.</summary>
    NoSolution,
}

/// <summary>A found BC (lb/in², for the model asked for), the root mean square of what is left between the flight and the
/// points (m/s, or the drops' base unit), and the flight's value at each point in the points' own order.</summary>
public sealed record TruingResult(double Bc, double Rms, IReadOnlyList<double> Fitted);

public sealed record TruingOutcome(TruingResult? Result, TruingProblem Problem, int Point = -1)
{
    public bool Ok => Result != null;
}

/// <summary>Trues a projectile's G1 or G7 BC from what was measured: the BC that makes the point-mass flight (the same
/// <see cref="Solver"/> and <see cref="PointMassIntegrator"/> as the trajectory, in the shot's air and wind) give the
/// measured speeds or drops. One point is matched exactly (bisection); several in the least-squares sense (the sum of the
/// squared misses is smallest). The flight's values rise or fall with the BC at every point, so the answer for several
/// points lies between the ones for each point alone and is searched for there (golden section). Nothing here changes the
/// shot, the load or a database.</summary>
public static class BcTruing
{
    /// <summary>The BC span searched (lb/in²).</summary>
    public const double MinBc = 0.02, MaxBc = 2.0;

    /// <summary>MOA (1/60 degree) and mil (a milliradian) in radians.</summary>
    public const double MoaRad = Math.PI / 10800.0, MilRad = 0.001;

    /// <summary>A drop as typed in <paramref name="unit"/> to its base unit (rad or m).</summary>
    public static double DropToBase(double typed, TruingDropUnit unit) => unit switch
    {
        TruingDropUnit.Moa => typed * MoaRad,
        TruingDropUnit.Mil => typed * MilRad,
        TruingDropUnit.Inch => typed * 0.0254,
        _ => typed * 0.01,
    };

    /// <summary>A drop in its base unit as shown in <paramref name="unit"/>.</summary>
    public static double DropFromBase(double baseValue, TruingDropUnit unit) => unit switch
    {
        TruingDropUnit.Moa => baseValue / MoaRad,
        TruingDropUnit.Mil => baseValue / MilRad,
        TruingDropUnit.Inch => baseValue / 0.0254,
        _ => baseValue / 0.01,
    };

    public static bool Angular(TruingDropUnit unit) => unit is TruingDropUnit.Moa or TruingDropUnit.Mil;

    /// <summary>The standard drag model for <paramref name="bc"/>.</summary>
    public static IDragModel Drag(bool g7, double bc) => g7 ? StandardDrag.G7(bc) : StandardDrag.G1(bc);

    // ── speeds ──────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Trues the BC from speeds measured at two or more distances: the nearest speed is where the flight starts
    /// (level, in the shot's air, wind, drag scale and time step), and the others are matched. The shot's muzzle velocity,
    /// zero and sight are not used.</summary>
    public static TruingOutcome FromSpeeds(ShotInputs shot, bool g7, IReadOnlyList<TruingPoint> points)
    {
        if (points.Count < 2) return new(null, TruingProblem.TooFew);
        for (int i = 0; i < points.Count; i++)
            if (!double.IsFinite(points[i].RangeM) || points[i].RangeM < 0 || points[i].RangeM > 5000
                || !double.IsFinite(points[i].Value) || points[i].Value <= 0 || points[i].Value > 3000)
                return new(null, TruingProblem.BadPoint, i);
        var order = Enumerable.Range(0, points.Count).OrderBy(i => points[i].RangeM).ToList();
        for (int k = 1; k < order.Count; k++)
            if (Math.Abs(points[order[k]].RangeM - points[order[k - 1]].RangeM) < 0.01) return new(null, TruingProblem.SameRange, order[k]);
        var near = points[order[0]];
        for (int k = 1; k < order.Count; k++)
            if (points[order[k]].Value >= near.Value) return new(null, TruingProblem.NotSlower, order[k]);
        var far = order.Skip(1).ToList();
        var offsets = far.Select(i => points[i].RangeM - near.RangeM).ToList();
        double[] Model(double bc)
        {
            var integ = new PointMassIntegrator(Drag(g7, bc), shot.Atmosphere, shot.Wind, null, new Vec3(0.0, -9.80665, 0.0),
                shot.DragScale, shot.TimeStep);
            var speeds = FlyLevel(integ, near.Value, offsets, shot.MaxTime);
            // a distance not reached within the flight time: as good as stopped
            return offsets.Select((_, j) => j < speeds.Count ? speeds[j] : 0.0).ToArray();
        }
        var outcome = Fit(far.Select(i => points[i].Value).ToArray(), Model, far);
        if (outcome.Result is not { } r) return outcome;
        // the fitted values in the points' own order; the nearest point is where the flight starts, so it fits itself
        var fitted = new double[points.Count];
        fitted[order[0]] = near.Value;
        for (int j = 0; j < far.Count; j++) fitted[far[j]] = r.Fitted[j];
        return new(r with { Fitted = fitted }, TruingProblem.None);
    }

    /// <summary>The speed at each distance (ascending) of a level flight from <paramref name="speed"/>, stepped as the
    /// trajectory is and interpolated linearly between steps; distances not reached are left out.</summary>
    static List<double> FlyLevel(PointMassIntegrator integ, double speed, IReadOnlyList<double> ranges, double maxTime)
    {
        var speeds = new List<double>(ranges.Count);
        var s = new State(Vec3.Zero, new Vec3(speed, 0.0, 0.0), 0.0);
        int idx = 0;
        while (idx < ranges.Count && ranges[idx] <= 0.0) { speeds.Add(speed); idx++; }
        while (idx < ranges.Count && s.Time < maxTime)
        {
            var prev = s;
            s = integ.Step(s);
            while (idx < ranges.Count && s.Position.X >= ranges[idx])
            {
                double dx = s.Position.X - prev.Position.X;
                double t = dx > 0.0 ? (ranges[idx] - prev.Position.X) / dx : 0.0;
                double Lerp(double p, double q) => p + t * (q - p);
                speeds.Add(new Vec3(Lerp(prev.Velocity.X, s.Velocity.X), Lerp(prev.Velocity.Y, s.Velocity.Y),
                    Lerp(prev.Velocity.Z, s.Velocity.Z)).Magnitude);
                idx++;
            }
        }
        return speeds;
    }

    // ── drops ───────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Trues the BC from drops measured past the zero range, flown by <see cref="Solver"/> from the shot's muzzle
    /// velocity and zeroed as the trajectory is (the shot's sight height, zero range, air, wind and the rest). Angular drops
    /// are the trajectory's elevation (the come-up); linear ones its drop under the line of sight. A drop truing also takes
    /// up any error of the muzzle velocity, the zero or the scope's clicks, so the muzzle velocity should be right first.</summary>
    public static TruingOutcome FromDrops(ShotInputs shot, bool g7, IReadOnlyList<TruingPoint> points, bool angular)
    {
        if (points.Count < 1) return new(null, TruingProblem.TooFew);
        for (int i = 0; i < points.Count; i++)
            if (!double.IsFinite(points[i].RangeM) || points[i].RangeM <= 0 || points[i].RangeM > 5000 || !double.IsFinite(points[i].Value)
                || Math.Abs(points[i].Value) > (angular ? 0.5 : 1000))
                return new(null, TruingProblem.BadPoint, i);
        var order = Enumerable.Range(0, points.Count).OrderBy(i => points[i].RangeM).ToList();
        for (int k = 1; k < order.Count; k++)
            if (Math.Abs(points[order[k]].RangeM - points[order[k - 1]].RangeM) < 0.01) return new(null, TruingProblem.SameRange, order[k]);
        for (int i = 0; i < points.Count; i++)
            if (points[i].RangeM <= shot.ZeroRange * 1.000001) return new(null, TruingProblem.InsideZero, i);
        for (int i = 0; i < points.Count; i++)
            if (points[i].Value <= 0) return new(null, TruingProblem.NotBelow, i);
        var ranges = order.Select(i => points[i].RangeM).ToList();
        var solver = new Solver();
        double[] Model(double bc)
        {
            TrajectorySolution solution;
            try { solution = solver.Solve(shot with { DragModel = Drag(g7, bc), Ranges = ranges }); }
            // no zero reachable: as much drag as can be, the drop without end
            catch (InvalidOperationException) { return ranges.Select(_ => double.PositiveInfinity).ToArray(); }
            var rows = solution.Rows;
            // a range not reached: as far under as can be
            return ranges.Select((_, j) => j < rows.Count
                ? angular ? rows[j].ElevationMil * MilRad : -rows[j].DropM
                : double.PositiveInfinity).ToArray();
        }
        var outcome = Fit(order.Select(i => points[i].Value).ToArray(), Model, order);
        if (outcome.Result is not { } r) return outcome;
        var fitted = new double[points.Count];
        for (int j = 0; j < order.Count; j++) fitted[order[j]] = r.Fitted[j];
        return new(r with { Fitted = fitted }, TruingProblem.None);
    }

    // ── the search ──────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The BC whose flight matches <paramref name="measured"/> best. <paramref name="model"/> gives the flight's
    /// value at every point for a BC; <paramref name="ids"/> names each point for a problem.</summary>
    static TruingOutcome Fit(double[] measured, Func<double, double[]> model, IReadOnlyList<int> ids)
    {
        double lo = MinBc, hi = MaxBc;
        var atLo = model(lo);
        var atHi = model(hi);
        var roots = new double[measured.Length];
        for (int j = 0; j < measured.Length; j++)
        {
            double mLo = atLo[j] - measured[j], mHi = atHi[j] - measured[j];
            if (double.IsNaN(mLo) || double.IsNaN(mHi) || mLo != 0 && mHi != 0 && Math.Sign(mLo) == Math.Sign(mHi))
                return new(null, TruingProblem.NoSolution, ids[j]);
            int jj = j;
            if (Root(lo, hi, mLo, v => model(v)[jj] - measured[jj]) is not { } root) return new(null, TruingProblem.NoSolution, ids[j]);
            roots[j] = root;
        }
        double best = roots[0];
        if (measured.Length > 1)
        {
            double a = roots.Min(), b = roots.Max();
            double Sse(double v)
            {
                var m = model(v);
                double s = 0;
                for (int j = 0; j < m.Length; j++) { double d = m[j] - measured[j]; s += double.IsFinite(d) ? d * d : double.PositiveInfinity; }
                return s;
            }
            best = b / a - 1 < 1e-12 ? a : Golden(Math.Log(a), Math.Log(b), x => Sse(Math.Exp(x)));
        }
        var fit = model(best);
        if (fit.Any(f => !double.IsFinite(f))) return new(null, TruingProblem.NoSolution, ids[0]);
        double rms = Math.Sqrt(fit.Select((f, j) => (f - measured[j]) * (f - measured[j])).Average());
        return new(new TruingResult(best, rms, fit), TruingProblem.None);
    }

    /// <summary>Bisection on the log of the BC between <paramref name="lo"/> and <paramref name="hi"/> for the miss's
    /// change of sign; null when a miss can't be worked out.</summary>
    static double? Root(double lo, double hi, double missLo, Func<double, double> miss)
    {
        if (missLo == 0) return lo;
        double a = Math.Log(lo), b = Math.Log(hi);
        int signLo = Math.Sign(missLo);
        for (int i = 0; i < 200 && b - a > 1e-13; i++)
        {
            double m = 0.5 * (a + b);
            double f = miss(Math.Exp(m));
            if (double.IsNaN(f)) return null;
            if (f == 0) return Math.Exp(m);
            if (Math.Sign(f) == signLo) a = m; else b = m;
        }
        return Math.Exp(0.5 * (a + b));
    }

    /// <summary>Golden-section search for the smallest of <paramref name="f"/> between <paramref name="a"/> and
    /// <paramref name="b"/> (logs of BCs); returns the BC.</summary>
    static double Golden(double a, double b, Func<double, double> f)
    {
        double g = (Math.Sqrt(5) - 1) / 2;
        double c = b - g * (b - a), d = a + g * (b - a);
        double fc = f(c), fd = f(d);
        for (int i = 0; i < 200 && b - a > 1e-13; i++)
        {
            if (fc <= fd) { b = d; d = c; fd = fc; c = b - g * (b - a); fc = f(c); }
            else { a = c; c = d; fc = fd; d = a + g * (b - a); fd = f(d); }
        }
        return Math.Exp(0.5 * (a + b));
    }
}
