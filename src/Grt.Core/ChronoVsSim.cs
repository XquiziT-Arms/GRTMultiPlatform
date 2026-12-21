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

/// <summary>Chrono vs Sim: each measured charge with a mass and an included velocity, against
/// the load run at that exact charge with the ladder off (<see cref="LadderDriver.RunAt"/>). Stats as the measurement
/// tab's (<see cref="ChargeStats"/>).</summary>
public static class ChronoVsSim
{
    public static bool Usable(IEnumerable<Charge> charges) => charges.Any(c => Stats(c) is not null);

    public static ChronoVsSimResult Compute(XDocument load, Settings settings, IEnumerable<Charge> charges)
    {
        var rows = new List<ChronoVsSimRow>();
        string label = "";
        foreach (var c in charges)
        {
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

    // The velocity stats, or null without a mass or an included velocity.
    static Stat? Stats(Charge c) => c.MassKg > 0 && Count(c) > 0 ? ChargeStats.For(c, null)?.Velocity : null;

    static int Count(Charge c) => c.Shots.Count(s => !s.Excluded && c.Velocity(s) is > 0);
}
