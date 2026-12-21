// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>The Vieille factor searched on (GRT pref FindPropellantViaDataFactor_all: 1 Bp, 2 Br, else Brp).</summary>
public enum PowderFactor { Combined, Progressivity, Brisance }

/// <summary>Where the window sits around the value (FindPropellantViaDataRange 1/2/3).</summary>
public enum PowderRange { Both = 1, Above = 2, Below = 3 }

/// <summary>Which powders (FindPropellantViaDataFromDB): all, GRT's DB only, or the user's own only.</summary>
public enum PowderSource { All, Db, User }

/// <summary>A powder the search can offer, with its row for putting it into a load (PowderSynthesis.WithPropellant).</summary>
public sealed record PowderRow(BurnRatePropellant Info, bool User, Func<string, string> Get)
{
    public double Factor(PowderFactor f) => f switch
    {
        PowderFactor.Progressivity => Info.Bp,
        PowderFactor.Brisance => Info.Br,
        _ => Info.Brp,
    };
}

/// <summary>GRT's "Via powder data" search (viadata_Find): no simulation, just the
/// powders whose factor lies in a ‰ window around the load powder's.</summary>
public static class PowderSearch
{
    /// <summary>The window for a tolerance in ‰: both sides, above only or below only.</summary>
    public static (double Lo, double Hi) Range(double value, double permille, PowderRange range)
    {
        double t = permille / 1000;
        return range switch
        {
            PowderRange.Above => (value, value * (1 + t)),
            PowderRange.Below => (value * (1 - t), value),
            _ => (value * (1 - t), value * (1 + t)),
        };
    }

    /// <summary>The rows whose factor is within the window (SQL between: bounds included), in row order.</summary>
    public static IReadOnlyList<PowderRow> Find(IEnumerable<PowderRow> rows, PowderFactor factor, double value,
        double permille, PowderRange range, PowderSource source)
    {
        var (lo, hi) = Range(value, permille, range);
        return rows.Where(r => source == PowderSource.All || r.User == (source == PowderSource.User))
            .Where(r => r.Factor(factor) >= lo && r.Factor(factor) <= hi).ToList();
    }

    /// <summary>The load's own powder with its factors from its constants (as GRT's propellant object computes them).</summary>
    public static BurnRatePropellant OfLoad(LoadDocument doc)
    {
        var cols = DbEntry.FromLoad("propellant", doc).ToDictionary(c => c.Column, c => c.Value, StringComparer.OrdinalIgnoreCase);
        string Get(string c) => c is "Br" or "Bp" or "Brp" ? "" : cols.GetValueOrDefault(c, "");
        return BurnRateChart.FromColumns(Get)!;
    }

    /// <summary>Every powder to search: GRT's DB (id order), then the user's own; hidden ones left out.</summary>
    public static IReadOnlyList<PowderRow> Load(ReloadingDb db, UserDb? user) =>
        Rows(db.PropellantRows([.. DbEntry.Columns["propellant"]]),
            user != null && user.Error("propellant") == null ? user.Entries("propellant") : []);

    public static IReadOnlyList<PowderRow> Rows(IEnumerable<IReadOnlyDictionary<string, string>> db, IEnumerable<UserEntry> user)
    {
        var list = new List<PowderRow>();
        foreach (var r in db)
        {
            string Get(string c) => r.TryGetValue(c, out var v) ? v : "";
            if (BurnRateChart.FromColumns(Get) is { } info) list.Add(new(info, false, Get));
        }
        foreach (var e in user)
            if (BurnRateChart.FromColumns(e.Get) is { } info) list.Add(new(info, true, e.Get));
        return list;
    }
}
