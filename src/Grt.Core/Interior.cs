// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>The one place a load is run through an interior-ballistics model: GRT's <see cref="Solver"/> or, with
/// <see cref="Settings.Model"/> = Bnp1, the <see cref="Bnp1Solver"/>.</summary>
public static class Interior
{
    const string Bnp1Label = "BNP1 model";

    /// <summary>Parses the load fresh (the solvers mutate their inputs), applies <paramref name="adjust"/> to the
    /// propellant, and runs the chosen model. In BNP1 mode a missing resolver, a resolver that returns null or throws
    /// gives a Result with invalidPropellant and no exception.</summary>
    public static Result Run(XDocument load, Settings settings, Action<Propellant>? adjust = null)
    {
        var (w, p) = GrtLoad.Parse(load);
        adjust?.Invoke(p);
        if (settings.Model == InteriorModel.Grt)
        {
            var solver = new Solver(w, p, settings);
            solver.ComputeMain();
            return solver.R;
        }
        Bnp1Powder? powder = null;
        try { powder = settings.Bnp1Powder?.Invoke(load); }
        catch (Exception e) when (e is not OperationCanceledException) { /* a failing store lookup is an unknown powder; a cancel stops the run */ }
        if (powder is null) return new Result { invalidPropellant = true, ModelLabel = Bnp1Label };
        var bnp1 = new Bnp1Solver(w, p, powder, new Bnp1Options(HeatLoss: settings.Bnp1HeatLoss, Covolume: settings.Bnp1Covolume)) { HalfNodes = settings.HalfNodes };
        bnp1.ComputeMain();
        bnp1.R.ModelLabel = powder.Seeded ? Bnp1Label + ", Ba seeded from GRT" : Bnp1Label;
        bnp1.R.Bnp1FastPowder = powder.Ba > Bnp1Book.MaxVivacity * Bnp1Book.BaPerVivacity;
        return bnp1.R;
    }

    /// <summary>The load in BNP1 mode and in GRT's model, for Compare with GRT. The GRT part is the same as
    /// <see cref="Run"/> with Model = Grt (ModelLabel ""). A GRT side that throws gives an invalid Result (invalidData)
    /// and never fails the BNP1 part. <paramref name="grtRun"/> replaces the GRT run (tests; it gets the load without
    /// <paramref name="adjust"/>). <paramref name="adjust"/> changes the propellant of both runs, as in <see cref="Run"/>
    /// (a ladder step's charge).</summary>
    public static (Result Bnp1, Result Grt) RunBoth(XDocument load, Settings s, Func<XDocument, Settings, Result>? grtRun = null,
        Action<Propellant>? adjust = null)
    {
        var bnp1 = Run(load, s with { Model = InteriorModel.Bnp1 }, adjust);
        Result grt;
        try { grt = (grtRun ?? ((l, st) => Run(l, st, adjust)))(load, s with { Model = InteriorModel.Grt }); }
        catch (Exception e) when (e is not OperationCanceledException) { grt = new Result { invalidData = true }; }
        return (bnp1, grt);
    }
}
