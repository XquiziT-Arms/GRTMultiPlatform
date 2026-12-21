// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>One line of the ranked list: the powder's place (1 = fastest; powders of the same value share it), its factor
/// and where it stands between the slowest (0) and the fastest one (1) on a logarithmic scale.</summary>
public sealed record BurnRateRank(int Place, PowderRow Powder, double Value, double Position);

/// <summary>The burn rate chart as a list, one line per powder, in the order and with the values of Gordon's table
/// (BurnRateChart.Build), which spreads the same powders over a column per maker.</summary>
public static class BurnRateRanking
{
    /// <summary>The powders by the sort's factor, highest first (equal ones in the given order, as in the table).</summary>
    public static IReadOnlyList<BurnRateRank> Rank(IEnumerable<PowderRow> powders, BurnRateSort sort)
    {
        var ordered = powders.OrderByDescending(p => p.Info.Value(sort)).ToList();
        var logs = ordered.Select(p => p.Info.Value(sort)).Where(v => v > 0).Select(v => Math.Log(v)).ToList();
        double slowest = logs.Count > 0 ? logs[^1] : 0, span = logs.Count > 0 ? logs[0] - slowest : 0;
        var list = new List<BurnRateRank>(ordered.Count);
        foreach (var p in ordered)
        {
            double v = p.Info.Value(sort);
            int place = list.Count > 0 && list[^1].Value == v ? list[^1].Place : list.Count + 1;
            list.Add(new(place, p, v, v <= 0 ? 0 : span > 0 ? (Math.Log(v) - slowest) / span : 1));
        }
        return list;
    }

    /// <summary>Every word of the search is in the maker, the name or the lot, whatever its case; an empty search finds all.</summary>
    public static bool Matches(BurnRatePropellant p, string search)
    {
        var text = $"{p.Maker} {p.Name} {p.LotId}";
        return search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>A load's powder in the list: the same maker and name, the one of the same lot first; null when neither the
    /// database nor the user's file has it.</summary>
    public static PowderRow? Find(IEnumerable<PowderRow> powders, PowderName powder, string lot)
    {
        if (powder.Name.Length == 0) return null;
        var same = powders.Where(p => new PowderName(p.Info.Maker, p.Info.Name).Equals(powder)).ToList();
        return same.FirstOrDefault(p => string.Equals(p.Info.LotId.Trim(), lot.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? same.FirstOrDefault();
    }

    /// <summary>How much higher (+) or lower (−) a value is than the reference, in percent; null without a reference above 0.</summary>
    public static double? Difference(double value, double reference) => reference > 0 ? (value / reference - 1) * 100 : null;
}
