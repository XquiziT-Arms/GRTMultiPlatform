// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>A powder model calibrated to a velocity: Ba and k (from Ba0 and K0) both scaled by 1 + Factor, the
/// calibrated copy of the load and its run. Error is set (Load and Result null) when no factor gives the velocity.</summary>
public sealed record ObtCalibration(double Factor, double Ba0, double K0, double Ba, double K, XDocument? Load, Result? Result,
    string? Error);

/// <summary>Extras ▸ Optimal Barrel Time (GRT's OBTWin): muzzle velocity from a chronograph
/// reading, calibration of the powder model to it, and the charge that moves the lead time onto a node. Everything
/// works on copies of the load's XML.</summary>
public static class ObtTool
{
    public const string CalibrationFailed = "Error: the model cannot be calibrated to this velocity.";

    /// <summary>Charges closer than this (kg, about 0.008 gr) are the same charge.</summary>
    public const double SameChargeKg = 5e-7;

    /// <summary>The average measured velocity (m/s) of <paramref name="chargeKg"/> in the leftmost Measurements
    /// tab (<paramref name="appendix"/> in index order, as <see cref="LoadAppendix.Read"/> gives it); null when that
    /// tab has no such charge with a velocity. Later Measurements tabs are not looked at.</summary>
    public static double? MeasuredVelocity(IReadOnlyList<AppendixTab> appendix, double chargeKg) =>
        appendix.OfType<MeasurementTab>().FirstOrDefault()?.Charges
            .Where(c => c.MassKg > 0 && Math.Abs(c.MassKg - chargeKg) < SameChargeKg)
            .Select(c => ChargeStats.For(c, null)?.Velocity.Avg)
            .FirstOrDefault(v => v > 0);

    /// <summary>Calibration scales GRT's Ba and k; BNP1 mode fixes k by powder base, so it is GRT mode only.</summary>
    public const string CalibrationBnp1 = "Calibration to velocity works only with the model of Gordon's Reloading Tool. In Kolbe's model, fit Ba to your loads in Extras ▸ Powder Calibration… instead, or switch the model to Gordon's to calibrate here.";

    /// <summary>'s constant: v0 = v·exp(d / BC / 8816), d in ft.</summary>
    public const double ChronoConstant = 8816;

    /// <summary>Largest powder factor tried either way (GRT's limit is not known).</summary>
    public const double MaxFactor = 0.5;

    /// <summary>The calibrated run's velocity must be this close to the target (m/s), so it rounds to it at 0.1.</summary>
    public const double Tolerance = 0.05;

    public enum Powder { Same, More, Less }

    /// <summary>The velocity at the muzzle from one measured <paramref name="distanceFt"/> ft further on, in the
    /// measured velocity's unit; the measured velocity itself when any input is not above 0.</summary>
    public static double MuzzleVelocity(double velocity, double distanceFt, double bc) =>
        velocity > 0 && distanceFt > 0 && bc > 0 ? velocity * Math.Exp(distanceFt / bc / ChronoConstant) : velocity;

    /// <summary>The velocity (m/s) at the muzzle from one measured <paramref name="distanceM"/> m further
    /// on, for a G7 BC (lb/in²): the G7 drag table in the standard atmosphere (the ballistics calculator's), integrated
    /// back to the muzzle (RK4 on dv/dx = −a(v)/v). G1's GRT formula is this with a constant drag, and the G1 table gives
    /// it to about 0.3 % of the loss. The measured velocity itself when any input is not above 0.</summary>
    public static double MuzzleVelocityG7(double velocityMs, double distanceM, double bc)
    {
        if (!(velocityMs > 0 && distanceM > 0 && bc > 0)) return velocityMs;
        var drag = Grt.Engine.Exterior.StandardDrag.G7(bc);
        var air = Grt.Engine.Exterior.Atmosphere.Standard;
        double Slope(double v) => drag.Retardation(v, air) / v;   // the velocity's loss per metre
        int steps = Math.Max(10, (int)Math.Ceiling(distanceM / 0.05));
        double h = distanceM / steps, vel = velocityMs;
        for (int i = 0; i < steps; i++)
        {
            double k1 = Slope(vel), k2 = Slope(vel + h / 2 * k1), k3 = Slope(vel + h / 2 * k2), k4 = Slope(vel + h * k3);
            vel += h / 6 * (k1 + 2 * k2 + 2 * k3 + k4);
        }
        return vel;
    }

    /// <summary>The muzzle velocity (m/s) for the OBT tool. A chronograph at 0 m is the muzzle: the
    /// measured velocity, no BC needed. Further on, the G1 BC when there is one (GRT's formula), else the G7 BC; null
    /// when neither is above 0.</summary>
    public static double? MuzzleVelocity(double velocityMs, double distanceM, double g1, double g7) =>
        distanceM <= 0 ? velocityMs
        : g1 > 0 ? MuzzleVelocity(velocityMs, distanceM / Units.Foot, g1)
        : g7 > 0 ? MuzzleVelocityG7(velocityMs, distanceM, g7)
        : null;

    /// <summary>A copy of the load with the propellant's Ba and k times 1 + factor, rounded to 7 decimals as GRT's
    /// OBT copies have them (0.4677 · 0.9993 → 0.4673726).</summary>
    public static XDocument WithPowder(XDocument load, double factor)
    {
        var doc = new LoadDocument(new XDocument(load));
        foreach (var name in new[] { "Ba", "k" })
        {
            double v = doc.GetNumber("propellant", name);
            doc.Set("propellant", name, Scaled(v, factor).ToString("0.0######", CultureInfo.InvariantCulture), "", "decimal");
        }
        return doc.Xml;
    }

    static double Scaled(double v, double factor) => Math.Round(v * (1 + factor), 7, MidpointRounding.AwayFromZero);

    /// <summary>One engine run of the load as it is (its own charge), ladder off.</summary>
    public static Result Run(XDocument load, Settings settings)
    {
        var (_, p) = GrtLoad.Parse(load);
        return ChargeSearch.Trial(load, settings, p.mc);
    }

    static bool Valid(Result r) => !(r.invalidData || r.invalidPressure || r.invalidPropellant) && r.MuzzleVelocity > 0;

    /// <summary>GRT's calibrateToVelocity: the target is rounded to 0.1 m/s. GRT's step constants are not
    /// mapped; here the factor doubles from 1 % until the velocity passes the target (halving back towards the last good
    /// factor when a run has no valid result, as a weak powder gives none), then bisects (the velocity rises with the
    /// factor) until the run is within Tolerance.</summary>
    public static ObtCalibration CalibrateToVelocity(XDocument load, Settings settings, double targetMs, CancellationToken ct = default)
    {
        var (_, p0) = GrtLoad.Parse(load);
        double ba0 = p0.Ba, k0 = p0.k;
        ObtCalibration Fail() => new(0, ba0, k0, 0, 0, null, null, CalibrationFailed);
        if (settings.Model == InteriorModel.Bnp1) return new(0, ba0, k0, 0, 0, null, null, CalibrationBnp1);
        double target = Math.Round(targetMs, 1, MidpointRounding.AwayFromZero);
        if (!(target > 0) || !(ba0 > 0) || !(k0 > 0)) return Fail();

        (XDocument Load, Result R)? Try(double f)
        {
            ct.ThrowIfCancellationRequested();
            var doc = WithPowder(load, f);
            var r = Run(doc, settings);
            return Valid(r) ? (doc, r) : null;
        }
        ObtCalibration Done(double f, (XDocument Load, Result R) run) =>
            new(f, ba0, k0, Scaled(ba0, f), Scaled(k0, f), run.Load, run.R, null);

        try
        {
            if (Try(0) is not { } start) return Fail();
            if (Math.Abs(start.R.MuzzleVelocity - target) <= Tolerance) return Done(0, start);
            int dir = target > start.R.MuzzleVelocity ? 1 : -1;
            // inside: valid and short of the target; wall: the nearest factor found without a valid run
            double inside = 0, outside = double.NaN, wall = dir * 2 * MaxFactor, f = dir * 0.01;
            var last = start;
            for (int i = 0; i < 100 && double.IsNaN(outside); i++)
            {
                if (Try(f) is not { } run) wall = f;
                else if ((run.R.MuzzleVelocity - target) * dir >= 0) { outside = f; last = run; }
                else inside = f;
                if (Math.Abs(inside) >= MaxFactor || Math.Abs(wall - inside) < 1e-8) return Fail();
                f = Math.Abs(2 * inside) < Math.Abs(wall) ? dir * Math.Min(Math.Max(Math.Abs(2 * inside), 0.01), MaxFactor)
                    : (inside + wall) / 2;
            }
            if (double.IsNaN(outside)) return Fail();
            double found = outside;
            for (int i = 0; i < 60 && Math.Abs(last.R.MuzzleVelocity - target) > Tolerance / 5 && Math.Abs(outside - inside) > 1e-8; i++)
            {
                double mid = (inside + outside) / 2;
                if (Try(mid) is not { } run) return Fail();
                if ((run.R.MuzzleVelocity - target) * dir >= 0) outside = mid; else inside = mid;
                if (Math.Abs(run.R.MuzzleVelocity - target) < Math.Abs(last.R.MuzzleVelocity - target)) (found, last) = (mid, run);
            }
            return Math.Abs(last.R.MuzzleVelocity - target) <= Tolerance ? Done(found, last) : Fail();
        }
        catch (OperationCanceledException) { return Fail(); }
    }

    /// <summary>GRT's CheckErrors limit: a calibrated k or Ba this far or further off its start value is an error.</summary>
    public const double MaxDeviation = 0.045;

    /// <summary>GRT's CheckErrors (kTextErrFactorDeviation): the names, "k" then "Ba", whose calibrated value is
    /// MaxDeviation or more off the start value (|1 − value/start|).</summary>
    public static IEnumerable<string> DeviationErrors(ObtCalibration c)
    {
        if (Math.Abs(1 - c.K / c.K0) >= MaxDeviation) yield return "k";
        if (Math.Abs(1 - c.Ba / c.Ba0) >= MaxDeviation) yield return "Ba";
    }

    /// <summary>GRT's ComputeOBT check: the lead time from 10 % Pmax means nothing when the shot starts at or above it.</summary>
    public static bool ShotStartTooHigh(XDocument load, Result r) => GrtLoad.Parse(load).W.ps >= 0.1 * r.MaxPressure;

    /// <summary>GRT's calibrateToCharge: the smallest charge on ChargeSearch's 0.01 grain grid whose lead time is at most
    /// the node's time (ms); Failed when there is none.</summary>
    public static ChargeSearchResult AdjustCharge(XDocument calibrated, Settings settings, double targetObt, CancellationToken ct = default)
    {
        return ChargeSearch.Find(calibrated, settings, new ChargeTargets(BulletLeadTime: targetObt), ct);
    }

    /// <summary>GRT's node item: "+#.00%" of the deviation ratio, always signed, two decimals.</summary>
    public static string DeviationText(double ratio) =>
        (ratio * 100).ToString("+0.00;-0.00;+0.00", CultureInfo.InvariantCulture) + "%";

    /// <summary>The node list starts at node 1; node 0 and the negative nodes are left out.</summary>
    public const double FirstListedNode = 1;

    /// <summary>Entries listed each side of the nearest node (2½ nodes in half-node mode).</summary>
    public const int ListSpan = 5;

    /// <summary>Nodes above this (7½ counts) are doubtful: the barrel's energy dies away and the echoes mix.</summary>
    public const double DoubtfulAbove = 7;

    /// <summary>Nodes above this are shown red.</summary>
    public const double UnreliableAbove = 10;

    public enum NodeLevel { Normal, Doubtful, Unreliable }

    /// <summary>Yellow above node 7, red above node 10.</summary>
    public static NodeLevel Level(ObtNode node) =>
        node.Number > UnreliableAbove ? NodeLevel.Unreliable : node.Number > DoubtfulAbove ? NodeLevel.Doubtful : NodeLevel.Normal;

    /// <summary>The nodes the OBT window lists: from node 1 up, the nearest of those (the one the tool selects)
    /// and <see cref="ListSpan"/> entries each side of it, cut short at node 1 or the last node. With no nearest node
    /// the list starts at node 1.</summary>
    public static (IReadOnlyList<ObtNode> Nodes, ObtNode? Nearest) Listed(IReadOnlyList<ObtNode> nodes)
    {
        var from1 = nodes.Where(n => n.Number >= FirstListedNode).ToList();
        if (from1.Count == 0) return ([], null);
        var nearest = Obt.Nearest(from1);
        int i = nearest == null ? 0 : from1.IndexOf(nearest);
        int lo = Math.Max(0, i - ListSpan), hi = Math.Min(from1.Count - 1, i + ListSpan);
        return (from1.GetRange(lo, hi - lo + 1), nearest);
    }

    /// <summary>A node before the nearest one has a shorter barrel time, so it needs a shorter lead time: more powder.</summary>
    public static Powder Direction(ObtNode node, ObtNode nearest) =>
        node.Number < nearest.Number ? Powder.More : node.Number > nearest.Number ? Powder.Less : Powder.Same;

    /// <summary>The copy's suggested name: the load's name as written plus "-OBT", as GRT's own copies are named.</summary>
    public static string CopyName(string loadPath) => Path.GetFileNameWithoutExtension(loadPath) + "-OBT" + GrtLoadFile.ExtensionOf(loadPath);

    /// <summary>A copy of the load with its charge set to <paramref name="chargeKg"/> (written in g, full precision).</summary>
    public static XDocument WithCharge(XDocument load, double chargeKg)
    {
        var doc = new LoadDocument(new XDocument(load));
        doc.Set("propellant", "mc", LoadDocument.Format(chargeKg * 1000), "g", "decimal");
        return doc.Xml;
    }

    /// <summary>Writes the calibrated load (and the adjusted charge, kg, when there is one) as a new .grtload.</summary>
    public static void WriteCopy(XDocument calibrated, double? chargeKg, string path) =>
        GrtLoadFile.Save(new LoadDocument(chargeKg is { } kg ? WithCharge(calibrated, kg) : new XDocument(calibrated)), path);
}
