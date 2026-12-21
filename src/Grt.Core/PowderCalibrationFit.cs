// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;

namespace Grt.Core;

/// <summary>Fit settings. <paramref name="Locked"/> holds parameters the fit leaves alone (any of Ba, a0, z1, z2, k,
/// Qex, pc, pcd); <paramref name="Also"/> the opt-in ones (Qex, pc, pcd) it may move too (the window passes all
/// three and locks the ones whose lock box is ticked). <paramref name="Anchor"/>: the model the score's small pull
/// toward the start and the search's step sizes come from, the window's start model (the one Reset goes back to); null
/// = the model the fit starts on. With the same anchor, a Fit started on its own result has the same score to lower as
/// the one before it and gives that model back (the second Fit still moved pn, a0 and z1).</summary>
public sealed record FitOptions(double PressureWeight = 0.5, IReadOnlySet<string>? Locked = null, int MaxRuns = 2000,
    IReadOnlySet<string>? Also = null, PowderModel? Anchor = null);

/// <summary>Reported after each run: runs so far, the run limit, the best score yet.</summary>
public sealed record FitProgress(int Runs, int MaxRuns, double BestScore);

/// <summary>BNP1's fit: the Ba found, its offsets and score, how many runs it took, and whether the user aborted.</summary>
public sealed record Bnp1FitResult(double Ba, CalibrationResult Offsets, double Score, int Runs, bool Aborted);

/// <summary>The best model found, its offsets and score, how many runs it took, and whether the user aborted.</summary>
public sealed record FitResult(PowderModel Model, CalibrationResult Offsets, double Score, int Runs, bool Aborted);

/// <summary>The automatic fit a tester asked for: a bounded Nelder–Mead search for the Ba, a0, k
/// (and z1, z2 when any charge has a measured pressure; Qex, pc, pcd when unlocked) that make the offsets smallest.
/// Deterministic. k is fitted
/// as the OBT tool calibrates k and Ba.</summary>
public static class PowderCalibrationFit
{
    /// <summary>The parameters the fit moves (and the ones a lock applies to).</summary>
    public static readonly IReadOnlyList<string> Fitted = ["Ba", "a0", "z1", "z2", "k"];
    /// <summary>Parameters with a slider and a lock box that the fit moves only when asked (<see cref="FitOptions.Also"/>):
    /// Qex, pc and pcd, and the pressure exponent pn. Speeds alone cannot tell pc from Ba, or k − 1 from Qex at the same force, so the window starts
    /// their lock boxes ticked; unticked, the fit moves them like the others, and without a measured pressure the window warns.</summary>
    public static readonly IReadOnlyList<string> OptIn = ["Qex", "pc", "pcd", "pn"];
    static readonly Dictionary<string, (double Min, double Max)> Bounds = new()
    {
        ["Ba"] = (0.1, 20), ["a0"] = (-0.9, 99), ["z1"] = (0.1, 0.94), ["z2"] = (0.15, 0.999),
        ["k"] = (1.0001, 1.5),   // GRT's input clamp
        // The sliders' and the fit's range, wide enough for smokeless and black powders (kJ/kg, kg/m³). GRT has
        // no clamp for these, so a typed value is not clamped, only the slider and the fit stay inside.
        ["Qex"] = (1000, 8000), ["pc"] = (500, 2500), ["pcd"] = (100, 1500),
        ["pn"] = (0.8, 1.5),   // pressure exponent; BNP1: nitrocellulose 0.9-1.0
    };
    const double Penalty = 1e-4, FailedRow = 1.0;
    // The search, in scaled units (see Scale): steps of 10 % and 15 % of each value in turn, a search stops when every
    // corner of its simplex is within 0.3 % of the best one, and a fresh search from the best point follows until one
    // of each step size in a row gains less than 1 % of the score (never past FitOptions.MaxRuns runs).
    const double InitialStep = 0.1, RestartStep = 0.15, SimplexTol = 3e-3, RestartGain = 0.01;

    /// <summary>Σ vmax dev² + weight × Σ pmax dev² + 1e-4 × Σ((p − start)/range)² + 1 per failed row.</summary>
    public static double Score(CalibrationResult r, PowderModel m, PowderModel start, double pressureWeight)
    {
        double s = DataTerms(r, pressureWeight);
        foreach (var n in Fitted.Concat(OptIn))
        {
            var d = (m.Get(n) - start.Get(n)) / (Bounds[n].Max - Bounds[n].Min);
            s += Penalty * d * d;
        }
        return s;
    }

    // Σ vmax dev² + weight × Σ pmax dev² + 1 per failed row, over the ticked rows: shared by both models.
    static double DataTerms(CalibrationResult r, double pressureWeight)
    {
        double s = 0;
        foreach (var row in r.Rows)
        {
            if (row.Off) continue;
            if (row.Failed) { s += FailedRow; continue; }
            s += row.VmaxDev!.Value * row.VmaxDev.Value;
            if (row.PmaxDev is { } p) s += pressureWeight * p * p;
        }
        return s;
    }

    /// <summary>BNP1 score: the same data terms, plus 1e-4 × (ln(Ba ÷ start Ba) ÷ ln 16)² (ln 16 = the bracket width).
    /// The start is the powder's original Ba (the book's or a maker's fit, else the seed from Gordon's model), so the
    /// small pull is towards it: it settles a score the data leave flat (every ticked charge failing, or a loss stepped
    /// by the solver's fixed time step near its minimum) on the original instead of anywhere, and moves a fit the data
    /// do settle by far less than they can tell apart (at 2 × the start it adds 6e-6, a 0.25 % speed miss on one charge).</summary>
    public static double ScoreBnp1(CalibrationResult r, double ba, double startBa, double pressureWeight)
    {
        var d = Math.Log(ba / startBa) / BracketWidth;
        return DataTerms(r, pressureWeight) + Penalty * d * d;
    }

    static readonly double BracketWidth = Math.Log(16);
    const double GoldenTol = 1e-4;   // log-Ba interval at which the search stops (0.01 %)

    /// <summary>The grid's points over the 16× bracket: 25, about 12 % apart in Ba, with the start itself the middle one.
    /// With the narrowing search between the best one's neighbours (19 runs) a fit takes 44 runs, each running every
    /// charge of the ticked files once (the golden-section search alone, before the grid, took 24).</summary>
    public const int Bnp1GridPoints = 25;

    /// <summary>BNP1 fit: only Ba moves, over start × 0.25 to start × 4: first a coarse grid, <see cref="Bnp1GridPoints"/>
    /// points log-spaced (tools/bnp1-fit's grid, there 161 points even in Ba), then a golden-section search on ln Ba between
    /// the best grid point's neighbours, so a second dip in the score can't hold the fit;
    /// at most <see cref="FitOptions.MaxRuns"/> runs. The base is the caller's and never changes.</summary>
    public static Bnp1FitResult RunBnp1(Bnp1Base b, double startBa, IReadOnlyList<CalibrationFile> files,
        Settings settings, IProgress<FitProgress>? progress, CancellationToken ct, FitOptions? options = null)
    {
        options ??= new FitOptions();
        var model = PowderModel.From(files[0].Load);   // the GRT fields are not used by BNP1 except as the load's own inputs
        double best = double.PositiveInfinity, bestBa = startBa;
        CalibrationResult? bestOffsets = null;
        int runs = 0;
        bool aborted = false;

        double Eval(double lnBa)
        {
            if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
            if (runs >= options.MaxRuns) throw new StopFit(false);
            var ba = Math.Exp(lnBa);
            var r = PowderCalibration.Compute(model, files, settings, new Bnp1Powder(b, ba), ct);
            var s = ScoreBnp1(r, ba, startBa, options.PressureWeight);
            runs++;
            if (s < best) { best = s; bestBa = ba; bestOffsets = r; }
            progress?.Report(new FitProgress(runs, options.MaxRuns, best));
            return s;
        }

        try { GridThenGolden(Eval, Math.Log(startBa * 0.25), Math.Log(startBa * 4), Bnp1GridPoints); }
        catch (OperationCanceledException) { aborted = true; }
        catch (StopFit stop) { aborted = stop.Aborted; }

        return new(bestBa, bestOffsets ?? new CalibrationResult([], null, null), best, runs, aborted);
    }

    /// <summary>The x in [<paramref name="lo"/>, <paramref name="hi"/>] where <paramref name="f"/> is lowest: f at
    /// <paramref name="points"/> evenly spaced x (both ends included), then a golden-section search between the best
    /// one's neighbours down to <see cref="GoldenTol"/>; the lowest x it ran. Two points: golden-section over the whole
    /// range, the search before the grid.</summary>
    internal static double GridThenGolden(Func<double, double> f, double lo, double hi, int points)
    {
        double step = (hi - lo) / (points - 1), bestX = lo, bestF = double.PositiveInfinity;
        double F(double x)
        {
            var y = f(x);
            if (y < bestF) { bestF = y; bestX = x; }
            return y;
        }
        int top = 0;
        double topF = double.PositiveInfinity;
        for (int i = 0; i < points; i++)
            if (F(lo + i * step) is var y && y < topF) { topF = y; top = i; }
        double a = lo + Math.Max(0, top - 1) * step, c = lo + Math.Min(points - 1, top + 1) * step;
        double phi = (Math.Sqrt(5) - 1) / 2;
        double x1 = c - phi * (c - a), x2 = a + phi * (c - a);
        double f1 = F(x1), f2 = F(x2);
        while (c - a > GoldenTol)
        {
            if (f1 <= f2) { c = x2; x2 = x1; f2 = f1; x1 = c - phi * (c - a); f1 = F(x1); }
            else { a = x1; x1 = x2; f1 = f2; x2 = a + phi * (c - a); f2 = F(x2); }
        }
        return bestX;
    }

    public static FitResult Run(PowderModel start, IReadOnlyList<CalibrationFile> files, Settings settings,
        FitOptions options, IProgress<FitProgress>? progress, CancellationToken ct)
    {
        var locked = options.Locked ?? new HashSet<string>();
        bool pressure = files.Any(f => f.Charges.Any(c => !c.Off && c.PressureBar is not null));
        string[] free = Fitted.Where(n => (pressure || n is "Ba" or "a0" or "k") && !locked.Contains(n))
            .Concat(OptIn.Where(n => options.Also?.Contains(n) == true && !locked.Contains(n))).ToArray();

        PowderModel origin = Clamp(start);
        // the pull and the step sizes stay with the anchor, so where a fit starts does not change what it lowers
        PowderModel anchor = options.Anchor is { } a ? Clamp(a) : origin;
        PowderModel? bestModel = null;
        CalibrationResult? bestOffsets = null;
        double best = double.PositiveInfinity;
        int runs = 0;
        bool aborted = false;
        // The search works in scaled units u = (x − start) ÷ scale, so one unit is about as big a change for every
        // value (Ba 0.6 and pc 1600 alike, k by its k − 1).
        var x0 = free.Select(origin.Get).ToArray();
        var scale = free.Select(n => Scale(n, anchor.Get(n))).ToArray();

        PowderModel ModelOf(double[] u)
        {
            var m = origin;
            for (int i = 0; i < free.Length; i++)
            {
                var x = x0[i] + u[i] * scale[i];
                m = m.With(free[i], OptIn.Contains(free[i]) ? Math.Clamp(x, Bounds[free[i]].Min, Bounds[free[i]].Max) : x);
            }
            return Clamp(m);
        }

        // u moved back inside the bounds
        double[] Snap(double[] u)
        {
            var m = ModelOf(u);
            return free.Select((n, i) => (m.Get(n) - x0[i]) / scale[i]).ToArray();
        }

        (double F, CalibrationResult R) Eval(double[] u)
        {
            if (ct.IsCancellationRequested) throw new StopFit(true);
            if (runs >= options.MaxRuns) throw new StopFit(false);
            var m = ModelOf(u);
            CalibrationResult r;
            try { r = PowderCalibration.Compute(m, files, settings, ct); }
            catch (OperationCanceledException) { throw new StopFit(true); }
            var s = Score(r, m, anchor, options.PressureWeight);
            runs++;
            if (s < best) { best = s; bestModel = m; bestOffsets = r; }
            progress?.Report(new FitProgress(runs, options.MaxRuns, best));
            return (s, r);
        }

        try
        {
            var u0 = new double[free.Length];
            var (f0, r0) = Eval(u0);
            var top = (U: u0, F: f0, R: r0);
            // The solver's fixed time step makes the score rough on a small scale (a 0.01 % step can move it by
            // several percent), and where the data leave the values free to trade off against each other (pressure
            // weight 0.5) the score is nearly flat along a valley, so a search settles in a dent of that roughness and
            // a fresh one from there finds another a little lower. Fresh searches from the best point, with each step
            // size in turn, go on until one of each in a row finds no clearly better score; only a clear gain moves the
            // best point. A Fit started on its own result makes those same two searches, finds nothing clearly better
            // and gives the same model back: pressing Fit again does not walk the valley.
            for (int pass = 0, misses = 0; misses < 2 && free.Length > 0; pass++)
            {
                var found = Search(top.U, top.F, top.R, pass % 2 == 0 ? InitialStep : RestartStep);
                if (found.F < top.F * (1 - RestartGain)) { top = found; misses = 0; }
                else misses++;
            }
            // the settled point, not a lower dent the last searches touched
            bestModel = ModelOf(top.U);
            bestOffsets = top.R;
            best = top.F;
        }
        catch (StopFit stop) { aborted = stop.Aborted; }

        // Aborted before the first run: the start, unscored.
        bestModel ??= origin;
        bestOffsets ??= new CalibrationResult([], null, null);
        return new(bestModel, bestOffsets, best, runs, aborted);

        // One Nelder–Mead search from u (score f): n + 1 corners, one step along each value (inward when the step
        // outward would leave the bounds, so a value that starts on its bound still moves), until every corner is
        // within SimplexTol of the best one.
        (double[] U, double F, CalibrationResult R) Search(double[] u, double f, CalibrationResult r, double step)
        {
            var simplex = new List<(double[] X, double F, CalibrationResult R)> { (u, f, r) };
            for (int i = 0; i < free.Length; i++)
            {
                var x = (double[])u.Clone();
                x[i] += step;
                x = Snap(x);
                if (Math.Abs(x[i] - u[i]) < step / 2)
                {
                    var inward = (double[])u.Clone();
                    inward[i] -= step;
                    inward = Snap(inward);
                    if (Math.Abs(inward[i] - u[i]) > Math.Abs(x[i] - u[i])) x = inward;
                }
                var (fx, rx) = Eval(x);
                simplex.Add((x, fx, rx));
            }
            while (true)
            {
                simplex.Sort((a, b) => a.F.CompareTo(b.F));
                if (Size(simplex) < SimplexTol) return simplex[0];
                var worst = simplex[^1];
                var c = Centroid(simplex.Take(simplex.Count - 1).Select(v => v.X).ToList());
                var xr = Snap(Lerp(c, worst.X, -1));
                var (fr, rr) = Eval(xr);
                if (fr < simplex[0].F)
                {
                    var xe = Snap(Lerp(c, worst.X, -2));
                    var (fe, re) = Eval(xe);
                    simplex[^1] = fe < fr ? (xe, fe, re) : (xr, fr, rr);
                }
                else if (fr < simplex[^2].F) simplex[^1] = (xr, fr, rr);
                else
                {
                    var xc = Snap(fr < worst.F ? Lerp(c, xr, 0.5) : Lerp(c, worst.X, 0.5));
                    var (fc, rc) = Eval(xc);
                    if (fc < Math.Min(fr, worst.F)) simplex[^1] = (xc, fc, rc);
                    else
                        for (int i = 1; i < simplex.Count; i++)
                        {
                            var xs = Snap(Lerp(simplex[0].X, simplex[i].X, 0.5));
                            var (fs, rs) = Eval(xs);
                            simplex[i] = (xs, fs, rs);
                        }
                }
            }
        }
    }

    // The search's unit for each value: its start size for Ba, Qex, pc and pcd; k − 1 for k (the force is Qex·(k − 1));
    // 1 + a0 for a0 (the form function's 1 + a0·z); 1 for z1 and z2 (fractions of the charge burnt).
    static double Scale(string name, double x) => name switch
    {
        "k" => Math.Max(x - 1, 0.05),
        "a0" => Math.Max(1 + x, 0.1),
        "z1" or "z2" => 1,
        _ => Math.Max(Math.Abs(x), (Bounds[name].Max - Bounds[name].Min) / 100),
    };

    // How far the farthest corner is from the best one, in the value it is farthest in (scaled units).
    static double Size(List<(double[] X, double F, CalibrationResult R)> simplex) =>
        simplex.Skip(1).Max(v => v.X.Select((x, i) => Math.Abs(x - simplex[0].X[i])).Max());

    /// <summary>The range Clamp keeps a value in, for this model (z2 starts 0.05 above its z1); null for a value
    /// with no limit.</summary>
    public static (double Min, double Max)? Range(string name, PowderModel m) => name switch
    {
        "z2" => (Math.Clamp(m.Get("z1"), Bounds["z1"].Min, Bounds["z1"].Max) + 0.05, 0.999),
        _ => Bounds.TryGetValue(name, out var b) ? b : null,
    };

    static readonly Dictionary<string, double> Steps = new()
    {
        ["Ba"] = 0.001, ["a0"] = 0.1, ["k"] = 0.001, ["z1"] = 0.01, ["z2"] = 0.01,
        ["Qex"] = 1, ["pc"] = 1, ["pcd"] = 1, ["pn"] = 0.01,   // 1 kJ/kg, 1 kg/m³ (the window converts pc and pcd to its unit)
    };

    /// <summary>How far one arrow-key press moves this value's slider; null for a value with no range.</summary>
    public static double? Step(string name) => Steps.TryGetValue(name, out var s) ? s : null;

    /// <summary>The model inside the handle bounds and GRT's k range: each value clamped, then z2 kept 0.05 above z1.</summary>
    public static PowderModel Clamp(PowderModel m)
    {
        double C(string n) => Math.Clamp(m.Get(n), Bounds[n].Min, Bounds[n].Max);
        var z1 = C("z1");
        return m.With("Ba", C("Ba")).With("a0", C("a0")).With("k", C("k")).With("z1", z1).With("z2", Math.Clamp(m.Get("z2"), z1 + 0.05, 0.999));
    }

    static double[] Centroid(List<double[]> xs) =>
        Enumerable.Range(0, xs[0].Length).Select(i => xs.Average(x => x[i])).ToArray();

    // a + t (b − a)
    static double[] Lerp(double[] a, double[] b, double t) => a.Select((v, i) => v + t * (b[i] - v)).ToArray();

    sealed class StopFit(bool aborted) : Exception
    {
        public bool Aborted { get; } = aborted;
    }
}
