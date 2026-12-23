// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>One measured charge against the load simulated at its mass (base units: kg, m/s). SdMs is null under 2
/// shots; SimMs is null when the run gave no numbers.</summary>
public sealed record ChronoVsSimRow(string Name, double ChargeKg, int Shots, double MeasuredMs, double? SdMs, double EsMs,
    double? SimMs)
{
    /// <summary>Measured minus simulated.</summary>
    public double? DiffMs => SimMs is { } s ? MeasuredMs - s : null;
}

/// <summary>Rows in tab order; MeanOffsetMs is the mean measured-minus-simulated over the Matched rows with a sim
/// result; Best is the row with the lowest SD among those with 2 shots or more. ModelLabel is the runs'
/// <see cref="Result.ModelLabel"/> ("" for GRT).</summary>
public sealed record ChronoVsSimResult(IReadOnlyList<ChronoVsSimRow> Rows, double? MeanOffsetMs, int Matched,
    ChronoVsSimRow? Best)
{
    public string ModelLabel { get; init; } = "";
}

/// <summary>The rifle runs well ahead of the model (<see cref="ChronoVsSim.Ahead(ChronoVsSimResult, double)"/>): over the
/// <paramref name="Strings"/> measured charges comparable to the load's charge (<paramref name="MinChargeKg"/> to
/// <paramref name="MaxChargeKg"/>), measured speeds are on average <paramref name="MeanGapMs"/> (m/s) and
/// <paramref name="MeanPercent"/> (of the measured speed) faster than the model's.</summary>
public sealed record SpeedAhead(double MeanGapMs, double MeanPercent, int Strings, double MinChargeKg, double MaxChargeKg);

/// <summary>Chrono vs Sim: each measured charge with a mass and an included velocity, against
/// the load run at that exact charge with the ladder off (<see cref="LadderDriver.RunAt"/>). Stats as the measurement
/// tab's (<see cref="ChargeStats"/>).</summary>
public static class ChronoVsSim
{
    public static bool Usable(IEnumerable<Charge> charges) => charges.Any(c => Stats(c) is not null);

    public static ChronoVsSimResult Compute(XDocument load, Settings settings, IEnumerable<Charge> charges) =>
        Compute(load, settings, charges, CancellationToken.None);

    /// <summary>As above; <paramref name="ct"/> stops it between charges (OperationCanceledException).</summary>
    public static ChronoVsSimResult Compute(XDocument load, Settings settings, IEnumerable<Charge> charges, CancellationToken ct)
    {
        var rows = new List<ChronoVsSimRow>();
        string label = "";
        foreach (var c in charges)
        {
            ct.ThrowIfCancellationRequested();
            if (Stats(c) is not { } v) continue;
            var r = LadderDriver.RunAt(load, settings, c.MassKg);
            if (label.Length == 0) label = r.ModelLabel;
            bool ok = !(r.invalidData || r.invalidPressure || r.invalidPropellant) && r.MuzzleVelocity > 0;
            rows.Add(new(c.Name, c.MassKg, Count(c), v.Avg, v.Sd, v.Es, ok ? r.MuzzleVelocity : null));
        }
        var diffs = rows.Select(r => r.DiffMs).OfType<double>().ToList();
        var best = rows.Where(r => r.SdMs is not null).MinBy(r => r.SdMs);
        return new(rows, diffs.Count > 0 ? diffs.Average() : null, diffs.Count, best) { ModelLabel = label };
    }

    /// <summary>The main window's speed caution (outside review): a 25 Sherman MEGA load's strings ran 5.6–6.1 %
    /// (188–203 ft/s) faster than Gordon's model, and the result said 50,767 psi, 79 % of the limit, while the rifle
    /// showed pressure signs; a powder fitted to those strings said 62,125 psi (97 %). A rifle faster than the model is
    /// burning the powder faster than the model thinks, so its real pressure is higher than the figure shown.
    /// The caution fires when, over the strings comparable to the load's charge (<see cref="NearPercent"/>), the measured
    /// speeds are on average more than this percent (of the measured speed) above the model's. Why 2 %: chronographs read
    /// to about ±0.5–1 %, and powder lots and temperature move a load about 1 %, so a smaller gap is the noise of a good
    /// match (Auto Fit calls ±0.5 % a good fit; 2 % is four times that); past 2 % the gap is the powder (for a fixed
    /// charge pressure moves roughly 2–3 % per 1 % of speed, so 2 % faster is about 5 % more pressure than shown, the
    /// margin most loads keep under the limit). At 3,000 ft/s that is 60 ft/s. The share is of the
    /// measured speed. The 25 Sherman trips it. The review's 7 Creedmoor strings
    /// (44.0–45.8 gr) only span 4 %, so at any charge from about 43.6 to 46.3 gr all ten are comparable and their
    /// average (under 1 % on Gordon's model here) stays quiet; only a charge well above them, where just the top strings
    /// are comparable, can trip it. The speeds are compared as measured (the Chrono vs Sim window's way, no
    /// chrono-distance correction), which can only make the gap look smaller, never larger.</summary>
    public const double AheadPercent = 2;

    /// <summary>A measured string is comparable to the load's charge when its charge is within this percent of it; when
    /// none is, the nearest string stands in.</summary>
    public const double NearPercent = 5;

    /// <summary>Every charge on the load's Measurement tabs, in tab order.</summary>
    public static IReadOnlyList<Charge> Charges(XDocument load) =>
        load.Descendants("appendix").Elements().Select(LoadAppendix.Parse).OfType<MeasurementTab>()
            .OrderBy(t => t.Index).SelectMany(t => t.Charges).ToList();

    /// <summary>The strings of <paramref name="result"/> comparable to <paramref name="chargeKg"/>: those with a sim result
    /// within <see cref="NearPercent"/> of it, or the nearest one with a sim result when none is. Empty without any.</summary>
    public static IReadOnlyList<ChronoVsSimRow> Comparable(ChronoVsSimResult result, double chargeKg)
    {
        var with = result.Rows.Where(r => r.DiffMs is not null && r.MeasuredMs > 0).ToList();
        if (with.Count == 0 || !(chargeKg > 0)) return [];
        var near = with.Where(r => Math.Abs(r.ChargeKg - chargeKg) / chargeKg <= NearPercent / 100).ToList();
        return near.Count > 0 ? near : [with.MinBy(r => Math.Abs(r.ChargeKg - chargeKg))!];
    }

    /// <summary>The speed caution at the load's charge <paramref name="chargeKg"/>: null unless the strings comparable to it
    /// (<see cref="Comparable"/>) are on average more than <see cref="AheadPercent"/> faster than the model (a slower
    /// rifle, or one within it, gets none).</summary>
    public static SpeedAhead? Ahead(ChronoVsSimResult result, double chargeKg)
    {
        var rows = Comparable(result, chargeKg);
        if (rows.Count == 0) return null;
        double percent = rows.Average(r => r.DiffMs!.Value / r.MeasuredMs) * 100;
        return percent > AheadPercent
            ? new(rows.Average(r => r.DiffMs!.Value), percent, rows.Count, rows.Min(r => r.ChargeKg), rows.Max(r => r.ChargeKg))
            : null;
    }

    /// <summary>The speed caution for a load at its charge <paramref name="chargeKg"/>: its measured strings (every
    /// Measurement tab) against the load run at each string's charge with <paramref name="settings"/>; null without usable
    /// strings. One engine run per measured charge.</summary>
    public static SpeedAhead? Ahead(XDocument load, Settings settings, double chargeKg, CancellationToken ct = default)
    {
        var charges = Charges(load);
        return Usable(charges) && chargeKg > 0 ? Ahead(Compute(load, settings, charges, ct), chargeKg) : null;
    }

    // The velocity stats, or null without a mass or an included velocity.
    static Stat? Stats(Charge c) => c.MassKg > 0 && Count(c) > 0 ? ChargeStats.For(c, null)?.Velocity : null;

    static int Count(Charge c) => c.Shots.Count(s => !s.Excluded && c.Velocity(s) is > 0);
}
