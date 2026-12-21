// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>A chrono string for OBT Auto Fit: a measured charge (kg) with its average chronograph reading and the muzzle
/// velocity worked back from it (m/s), and its average measured pressure (bar) when it has one.</summary>
public sealed record AutoFitString(string Name, double ChargeKg, double ChronoMs, double MuzzleMs, double? PressureBar);

/// <summary>A string against a powder: the sim's muzzle velocity at its charge, null when the run failed.</summary>
public sealed record AutoFitPoint(AutoFitString String, double? SimMs)
{
    /// <summary>Chrono (at the muzzle) minus sim; positive: the sim is slow.</summary>
    public double? GapMs => SimMs is { } s ? String.MuzzleMs - s : null;
}

/// <summary>Every string against one powder, in charge order. The stats are over the ticked strings that ran:
/// AverageGapMs their average gap, LargestGapMs their largest gap either way, ToleranceMs the gap the tool calls close
/// (<see cref="ObtAutoFit.TolerancePercent"/> of their average speed). Close: every ticked gap within it. Straight: the
/// gaps lie on a straight line within it, so one powder can follow them (a broad ladder may not be).</summary>
public sealed record AutoFitCheck(IReadOnlyList<AutoFitPoint> Points, int Used, double? AverageGapMs, double? LargestGapMs,
    double ToleranceMs, bool Close, bool Straight);

/// <summary>OBT Auto Fit: fits the powder to all ticked chrono strings of the load at once, where OBT
/// itself scales Ba and k to one. It always starts from the original powder (the database's, not a tuned copy), the
/// user picks the charge range (the tool suggests the straight part), Chrono vs Sim is shown before and after, and
/// nothing is used until the user accepts it. The fit is the Powder Calibration one (Ba, a0, k; z1 and z2 with
/// pressure), on muzzle velocities worked back from the chronograph as OBT does.</summary>
public static class ObtAutoFit
{
    /// <summary>A gap of 0.5% of the speed (about 14 ft/s at 2800) is called close; also the straightness limit.</summary>
    public const double TolerancePercent = 0.5;

    /// <summary>The fewest ticked strings a fit takes.</summary>
    public const int MinStrings = 2;

    public const string NoStrings = "The load has no measured charge with a mass and a velocity.";

    /// <summary>The name without the dates a calibration or fit added ("N550 (fitted)" → "N550").</summary>
    public static string BaseName(string name) => Dated.Replace(name, "").Trim();

    static readonly Regex Dated = new(@"(\s*\((calibrated|fitted) \d{4}-\d{2}-\d{2}\)( Copy\d+)?)+$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>"Name (fitted yyyy-MM-dd)", with any earlier dates replaced.</summary>
    public static string FittedName(string name, DateTime day) =>
        $"{BaseName(name)} (fitted {day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)})";

    /// <summary>The original powder's row: maker and name (dates taken off) as the load's, ignoring case, from Gordon's
    /// database first, else the user's own entry that is not itself a calibrated or fitted copy; the load's lot when
    /// one of them has it. Null when neither has the powder.</summary>
    public static PowderRow? FindOriginal(PowderName powder, IEnumerable<PowderRow> rows, string lot = "")
    {
        var name = BaseName(powder.Name);
        bool Same(PowderRow r) => string.Equals(r.Get("mname").Trim(), powder.Maker, StringComparison.OrdinalIgnoreCase)
            && string.Equals(r.Get("pname").Trim(), name, StringComparison.OrdinalIgnoreCase);
        var found = rows.Where(Same).ToList();
        var pick = found.Where(r => !r.User).ToList() is { Count: > 0 } db ? db : found;
        return pick.FirstOrDefault(r => string.Equals(r.Get("lotid").Trim(), lot.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? pick.FirstOrDefault();
    }

    /// <summary>The original powder as a model: the row put into a copy of the load, keeping the load's powder
    /// temperature (pt), which the strings were shot at.</summary>
    public static PowderModel Original(XDocument load, Func<string, string> get)
    {
        var model = PowderModel.From(PowderSynthesis.WithPropellant(load, get));
        return model.With("pt", PowderModel.From(load).Get("pt"));
    }

    /// <summary>The load's chrono strings in charge order (every Measurements tab, a charge copied into another tab
    /// counted once), the muzzle velocity worked back from <paramref name="chronoM"/> (m) with the G1 BC, else the G7.
    /// Throws InvalidDataException when there is none, or a string's muzzle velocity can't be worked out.</summary>
    public static IReadOnlyList<AutoFitString> Strings(XDocument load, double chronoM, double g1, double g7)
    {
        CalibrationFile file;
        try { file = PowderCalibration.Of("load", load); }
        catch (InvalidDataException) { throw new InvalidDataException(NoStrings); }
        return file.Charges
            .Select(c => new AutoFitString(c.Name, c.ChargeKg, c.VelocityMs,
                ObtTool.MuzzleVelocity(c.VelocityMs, chronoM, g1, g7) ?? throw new InvalidDataException(NoStrings), c.PressureBar))
            .OrderBy(s => s.ChargeKg).ToList();
    }

    /// <summary>The strings as a calibration file of <paramref name="load"/>, the unticked ones (indexes not in
    /// <paramref name="ticked"/>) off: run and shown, but left out of the stats and the fit.</summary>
    public static CalibrationFile File(XDocument load, IReadOnlyList<AutoFitString> strings, IReadOnlySet<int> ticked) =>
        new("", load, PowderModel.From(load).Key, strings
            .Select((s, i) => new CalibrationCharge(s.Name, s.ChargeKg, s.MuzzleMs, s.PressureBar) { Off = !ticked.Contains(i) })
            .ToList());

    /// <summary>Chrono vs Sim for every string with <paramref name="model"/>; the stats over the ticked ones.</summary>
    public static AutoFitCheck Check(PowderModel model, XDocument load, IReadOnlyList<AutoFitString> strings,
        IReadOnlySet<int> ticked, Settings settings, CancellationToken ct = default)
    {
        var rows = PowderCalibration.Compute(model, [File(load, strings, ticked)], settings, ct).Rows;
        var points = strings.Select((s, i) => new AutoFitPoint(s, i < rows.Count ? rows[i].PredictedMs : null)).ToList();
        return Stats(points, ticked);
    }

    /// <summary>The stats of <see cref="AutoFitCheck"/> over the ticked points that ran.</summary>
    public static AutoFitCheck Stats(IReadOnlyList<AutoFitPoint> points, IReadOnlySet<int> ticked)
    {
        var used = Enumerable.Range(0, points.Count).Where(i => ticked.Contains(i) && points[i].GapMs != null).ToList();
        var avgSpeed = used.Count > 0 ? used.Average(i => points[i].String.MuzzleMs)
            : points.Count > 0 ? points.Average(p => p.String.MuzzleMs) : 0;
        var tol = avgSpeed * TolerancePercent / 100;
        if (used.Count == 0) return new(points, 0, null, null, tol, false, false);
        var gaps = used.Select(i => points[i].GapMs!.Value).ToList();
        var largest = gaps.MaxBy(Math.Abs);
        return new(points, used.Count, gaps.Average(), largest, tol, Math.Abs(largest) <= tol,
            LineMiss(used.Select(i => (points[i].String.ChargeKg, points[i].GapMs!.Value)).ToList()) <= tol);
    }

    /// <summary>The largest miss of a straight line fitted through (charge, gap) by least squares; 0 under 3 points.</summary>
    public static double LineMiss(IReadOnlyList<(double X, double Y)> p)
    {
        if (p.Count < 3) return 0;
        double mx = p.Average(q => q.X), my = p.Average(q => q.Y);
        double sxx = p.Sum(q => (q.X - mx) * (q.X - mx)), sxy = p.Sum(q => (q.X - mx) * (q.Y - my));
        double slope = sxx > 0 ? sxy / sxx : 0;
        return p.Max(q => Math.Abs(q.Y - (my + slope * (q.X - mx))));
    }

    /// <summary>The charge range the tool suggests: the most strings in a row (charge order) whose gaps lie on a straight
    /// line within the tolerance; of two as long, the one at the higher charges (where a load is worked up to). Strings
    /// whose run failed are left out. Every string that ran when fewer than <see cref="MinStrings"/> did.</summary>
    public static IReadOnlySet<int> SuggestRange(IReadOnlyList<AutoFitPoint> points)
    {
        var ran = Enumerable.Range(0, points.Count).Where(i => points[i].GapMs != null).ToList();
        if (ran.Count <= MinStrings) return ran.ToHashSet();
        var tol = ran.Average(i => points[i].String.MuzzleMs) * TolerancePercent / 100;
        (int From, int To) best = (ran.Count - 1, ran.Count - 1);
        for (int a = 0; a < ran.Count; a++)
            for (int b = a + 1; b < ran.Count; b++)
            {
                var line = ran.Skip(a).Take(b - a + 1).Select(i => (points[i].String.ChargeKg, points[i].GapMs!.Value)).ToList();
                if (LineMiss(line) > tol) break;
                if (b - a > best.To - best.From || b - a == best.To - best.From && a > best.From) best = (a, b);
            }
        return ran.Skip(best.From).Take(best.To - best.From + 1).ToHashSet();
    }

    /// <summary>Fits <paramref name="original"/> to the ticked strings (Powder Calibration's fit: Ba, a0, k, and z1 and
    /// z2 when a ticked string has a pressure), always in Gordon's model (<see cref="Gordons"/>), whatever model the
    /// load runs in (Auto Fit fits both models).</summary>
    public static FitResult Fit(PowderModel original, XDocument load, IReadOnlyList<AutoFitString> strings,
        IReadOnlySet<int> ticked, Settings settings, IProgress<FitProgress>? progress, CancellationToken ct) =>
        PowderCalibrationFit.Run(original, [File(load, strings, ticked)], Gordons(settings), new FitOptions(), progress, ct);

    /// <summary>The settings with Gordon's model, for the Gordon's half of Auto Fit.</summary>
    public static Settings Gordons(Settings settings) => settings with { Model = InteriorModel.Grt };

    /// <summary>Chrono vs Sim for every string in Kolbe's model with <paramref name="powder"/> (its base and Ba); the
    /// stats over the ticked ones. <paramref name="load"/> holds the original powder.</summary>
    public static AutoFitCheck CheckKolbe(Bnp1Powder powder, XDocument load, IReadOnlyList<AutoFitString> strings,
        IReadOnlySet<int> ticked, Settings settings, CancellationToken ct = default)
    {
        var rows = PowderCalibration.Compute(PowderModel.From(load), [File(load, strings, ticked)], settings, powder, ct).Rows;
        var points = strings.Select((s, i) => new AutoFitPoint(s, i < rows.Count ? rows[i].PredictedMs : null)).ToList();
        return Stats(points, ticked);
    }

    /// <summary>Fits Kolbe's Ba to the ticked strings from <paramref name="start"/> (the powder's original Ba), its base
    /// kept: Powder Calibration's Kolbe fit.</summary>
    public static Bnp1FitResult FitKolbe(Bnp1Powder start, XDocument load, IReadOnlyList<AutoFitString> strings,
        IReadOnlySet<int> ticked, Settings settings, IProgress<FitProgress>? progress, CancellationToken ct) =>
        PowderCalibrationFit.RunBnp1(start.Base, start.Ba, [File(load, strings, ticked)], settings, progress, ct);

    /// <summary>The name of the Kolbe line Auto Fit saves: "Auto Fit yyyy-MM-dd".</summary>
    public static string KolbeLineName(DateTime day) => $"Auto Fit {day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    /// <summary>Percent change of each fitted value from the original (Ba, a0, z1, z2, k), for the summary.</summary>
    public static IReadOnlyList<(string Name, double Before, double After)> Changes(PowderModel original, PowderModel fitted) =>
        PowderCalibrationFit.Fitted.Select(n => (n, original.Get(n), fitted.Get(n)))
            .Where(c => c.Item2 != c.Item3).ToList();
}
