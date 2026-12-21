// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;

namespace Grt.Core;

/// <summary>One line of the Kolbe powders list: a powder's default, or one of the user's own lines of it (side by side, the default
/// locked). <paramref name="Own"/> is the User line (typed or fitted; null = the default's row), <paramref name="Starting"/> the
/// powder's default (<see cref="Bnp1PowderStore.Default"/>: fitted to load data, Kolbe's book less 3%, or the Editor's); with
/// neither the powder is seeded per load. <paramref name="SeedBase"/> is the base a powder without an entry takes: <see
/// cref="Bnp1BaseTable"/> (<paramref name="BaseChoice"/> says how it was found; null = Qex's guess). <paramref name="InDb"/>: a
/// powder of Gordon's Reloading Tool's database. <paramref name="IsUserPropellant"/>: the powder is one of the user's own
/// propellants (a calibrated or fitted copy …), not a database powder: it can be deleted.</summary>
public sealed record Bnp1ListRow(PowderName Powder, Bnp1Entry? Own, Bnp1Entry? Starting, Bnp1Base SeedBase,
    Bnp1BaseChoice? BaseChoice = null, bool InDb = false, bool IsUserPropellant = false)
{
    /// <summary>The values a load takes from this row; null = seeded per load.</summary>
    public Bnp1Entry? Shown => Own ?? Starting;

    public Bnp1Base Base => Shown?.Base ?? SeedBase;

    /// <summary>The powder's key (maker|name, lower case): the same for its default and its User lines.</summary>
    public string Key => Bnp1PowderStore.KeyOf(Powder);

    /// <summary>This row alone: the powder's key, with the User line's id after it.</summary>
    public string RowKey => Own is null ? Key : Key + "\n" + Own.Id;

    /// <summary>A shipped powder (a starting value, a base table row or a database powder): a Kolbe default.</summary>
    public bool IsShipped => Starting is not null || InDb || BaseChoice?.From == Bnp1BaseFrom.Table;

    /// <summary>The powder's default, not a User line: read-only unless the Editor's password is on.</summary>
    public bool IsDefault => Own is null && IsShipped;

    /// <summary>The base was guessed from Qex (no own entry, no starting value, no table row, rule or parent).</summary>
    public bool BaseGuessed => Shown is null && BaseChoice is null or { From: Bnp1BaseFrom.Guess };
}

/// <summary>The Kolbe powders list's rows: every powder of Gordon's Reloading Tool's database,
/// plus any powder only the user's Kolbe file has (since the user's own propellants come in only this way), by
/// maker then name: its default first, then its User lines by name.</summary>
public static class Bnp1PowderList
{
    /// <summary>The database's propellants (each maker and name once, first spelling) with their Qex (kJ/kg), for the seed's
    /// base. [] without a database. The user's own propellants are not listed (the Kolbe
    /// list holds Kolbe powders and Kolbe-fitted powders only); one comes in through its Kolbe line once it has one
    /// (<see cref="Rows"/>).</summary>
    public static IReadOnlyList<(PowderName Powder, double Qex)> Powders(ReloadingDb db)
    {
        var list = new List<(PowderName, double)>();
        var seen = new HashSet<PowderName>();
        foreach (var r in db.PropellantRows("mname", "pname", "Qex"))
        {
            var p = new PowderName(r.GetValueOrDefault("mname") ?? "", r.GetValueOrDefault("pname") ?? "");
            if (p.Name.Length == 0 || !seen.Add(p)) continue;
            list.Add((p, GrtLoad.Val(r.GetValueOrDefault("Qex") ?? "")));
        }
        return list;
    }

    /// <summary>The user's propellants the list shows (not "hidden"); [] without a user database or when it can't be read.</summary>
    static IEnumerable<UserEntry> Listed(UserDb? user) =>
        user is null || user.Error("propellant") is not null ? []
            : user.Entries("propellant").Where(e => !string.Equals((e.Get("mode") ?? "").Trim(), "hidden", StringComparison.OrdinalIgnoreCase));

    /// <summary>The user's own propellants by maker and name (any case).</summary>
    public static IReadOnlySet<PowderName> UserPropellants(UserDb? user) =>
        Listed(user).Select(e => new PowderName(e.Get("mname"), e.Get("pname"))).Where(p => p.Name.Length > 0).ToHashSet();

    /// <summary>The user's propellant entries named <paramref name="powders"/> (every lot), for Delete propellant….</summary>
    public static IReadOnlyList<UserEntry> UserEntriesOf(UserDb user, IEnumerable<PowderName> powders)
    {
        ArgumentNullException.ThrowIfNull(user);
        var want = powders.ToHashSet();
        return Listed(user).Where(e => want.Contains(new PowderName(e.Get("mname"), e.Get("pname")))).ToList();
    }

    /// <summary>The rows for <paramref name="powders"/> from the store: each powder's default, then its User lines. A powder
    /// without a default has only its User lines once it has one (it is no longer seeded). A powder the user saved a Ba for but
    /// no list has (a powder deleted since) gets its rows too, named from its key, so they can be deleted.
    /// <paramref name="db"/>: the database's powders, Kolbe defaults even without a table row; null = none known.
    /// <paramref name="user"/>: the user's own propellants (a database powder is never one).</summary>
    public static IReadOnlyList<Bnp1ListRow> Rows(IEnumerable<(PowderName Powder, double Qex)> powders, Bnp1PowderStore store,
        IReadOnlySet<PowderName>? db = null, IReadOnlySet<PowderName>? user = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        var lines = store.AllLines();
        var rows = new List<Bnp1ListRow>();
        var keys = new HashSet<string>();
        void Add(Bnp1ListRow row, IReadOnlyList<Bnp1Entry> own)
        {
            if (row.Starting is not null || own.Count == 0) rows.Add(row);
            rows.AddRange(own.Select(e => row with { Own = e }));
        }
        foreach (var (p, qex) in powders)
        {
            var k = Bnp1PowderStore.KeyOf(p);
            if (!keys.Add(k)) continue;
            bool inDb = db?.Contains(p) == true;
            var choice = store.BaseFor(p, qex, inDb);
            Add(new(p, null, store.Default(p), choice.Base, choice, inDb, !inDb && user?.Contains(p) == true), lines.GetValueOrDefault(k) ?? []);
        }
        foreach (var (k, own) in lines)
        {
            if (keys.Contains(k)) continue;
            // Since the user's own propellants come in here, once a Kolbe fit gave them a line: named as the user wrote
            // them, and deletable.
            var mine = user?.FirstOrDefault(u => Bnp1PowderStore.KeyOf(u) == k);
            var p = mine ?? Bnp1PowderStore.PowderOfKey(k);
            Add(new(p, null, store.Default(p), own[^1].Base, IsUserPropellant: mine is not null && db?.Contains(p) != true), own);
        }
        return rows.OrderBy(r => r.Powder.Maker, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.Powder.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.Key, StringComparer.Ordinal).ThenBy(r => r.Own is not null)
            .ThenBy(r => r.Own?.Name ?? "", StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Own?.Date).ToList();
    }
}
