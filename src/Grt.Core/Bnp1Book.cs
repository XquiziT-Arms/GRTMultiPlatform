// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.Engine;

namespace Grt.Core;

/// <summary>BNP1 mode's starting powders, under GRT's powder names, from Geoffrey Kolbe's "Classical Internal Ballistics",
/// Table A4.1 (Data/bnp1-book-powders.csv, used with the author's permission). Since BNP1's n = 0.9 burn law a powder starts from a
/// vivacity fitted to the max loads of a reloading manual where one has data for it: Hodgdon's (Data/bnp1-hodgdon-fit.csv, Hodgdon's
/// powders, and Data/bnp1-imr-winchester-fit.csv, IMR's and Winchester's), Vihtavuori's (Data/bnp1-vihtavuori-fit.csv), Lyman's
/// (Data/bnp1-lyman-fit.csv) or Alliant's (Data/bnp1-alliant-fit.csv), Western's for Ramshot's powders (Data/bnp1-western-fit.csv),
/// Explosia's for Lovex's (Data/bnp1-explosia-fit.csv), ADI's (Data/bnp1-adi-fit.csv), Reload Swiss's
/// (Data/bnp1-reload-swiss-fit.csv), Vectan's (Data/bnp1-vectan-fit.csv) or Somchem's (Data/bnp1-somchem-fit.csv); also powders the
/// book does not list (Data/bnp1-extra-powders.csv, <see cref="IsExtra"/>), fitted the same way to their makers' load data
/// (Data/bnp1-accurate-fit.csv, -hodgdon-manual-, -vihtavuori-guide-, -rws- and
/// -shooters-world-fit.csv, and
/// rows in the ADI, Alliant, Explosia and Somchem files);
/// every other powder from the book's vivacity less 3% (<see cref="BookLessFactor"/>) until it is fitted. The fits are GMP's, to ten
/// max loads per powder by BNP1's rule; each file's ref_bar is the
/// burn law's reference pressure it was fitted at, and its values are rescaled exactly to
/// <see cref="Bnp1Model.ReferencePressure"/>, so a new reference is a one-line change there. Read-only.</summary>
public static class Bnp1Book
{
    /// <summary>GRT's Ba (1/(s·at), 1 at = 0.980665 bar) per book vivacity (1/(s·100 bar)): N150's 59.2 becomes 0.58055
    /// (shown as 0.592 per bar, <see cref="ToBookBa"/>).</summary>
    public const double BaPerVivacity = 0.00980665;

    /// <summary>Bar per technical atmosphere: GRT's Ba is per at, the book's per bar.</summary>
    public const double BarPerAt = 0.980665;

    /// <summary>A Ba (GRT's 1/(s·at), as stored and computed) in the book's units, 1/(s·bar), the vivacity per 100 bar
    /// / 100: N170's 37.8 shows as 0.378. BNP1 mode's Ba boxes and its powder chart show and take this.</summary>
    public static double ToBookBa(double ba) => ba / BarPerAt;

    /// <summary>A Ba typed in the book's units, 1/(s·bar), as GRT's 1/(s·at).</summary>
    public static double FromBookBa(double bookBa) => bookBa * BarPerAt;

    /// <summary>Above this vivacity (just past the table's fastest, 123) BNP1 mode warns: Geoffrey Kolbe does not consider
    /// the model suitable for fast rifle or pistol powders, and asked GMP to run them with a warning.</summary>
    public const double MaxVivacity = 125;

    /// <summary>BNP1: a powder without a fit starts from the book's vivacity times this (3% less) until it
    /// is fitted to load data. The book's vivacity is taken as holding at
    /// <see cref="Bnp1Model.ReferencePressure"/>, so it follows that constant without a rescale.</summary>
    public const double BookLessFactor = 0.97;

    /// <summary>The date of the starting values (BNP1's n = 0.9 burn law and these fits).</summary>
    static readonly DateTime Recommended = new(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>The fitted vivacities used over the book's, each file with the source its entries show.</summary>
    internal static readonly (string File, string Source)[] Fits =
    [
        ("bnp1-hodgdon-fit.csv", Bnp1Entry.HodgdonSource), ("bnp1-vihtavuori-fit.csv", Bnp1Entry.VihtavuoriSource),
        ("bnp1-imr-winchester-fit.csv", Bnp1Entry.HodgdonSource), ("bnp1-lyman-fit.csv", Bnp1Entry.LymanSource),
        ("bnp1-alliant-fit.csv", Bnp1Entry.AlliantSource), ("bnp1-western-fit.csv", Bnp1Entry.WesternSource),
        ("bnp1-explosia-fit.csv", Bnp1Entry.ExplosiaSource), ("bnp1-adi-fit.csv", Bnp1Entry.AdiSource),
        ("bnp1-reload-swiss-fit.csv", Bnp1Entry.ReloadSwissSource), ("bnp1-vectan-fit.csv", Bnp1Entry.VectanSource),
        ("bnp1-somchem-fit.csv", Bnp1Entry.SomchemSource), ("bnp1-accurate-fit.csv", Bnp1Entry.WesternSource),
        ("bnp1-hodgdon-manual-fit.csv", Bnp1Entry.HodgdonSource), ("bnp1-vihtavuori-guide-fit.csv", Bnp1Entry.VihtavuoriSource),
        ("bnp1-rws-fit.csv", Bnp1Entry.RwsSource), ("bnp1-shooters-world-fit.csv", Bnp1Entry.ShootersWorldSource),
    ];

    static readonly Lazy<IReadOnlyDictionary<string, Bnp1Entry>> Table = new(Read);

    /// <summary>The powders of Data/bnp1-extra-powders.csv, by the store's key.</summary>
    static readonly Lazy<IReadOnlySet<string>> Extra = new(() => Rows("bnp1-extra-powders.csv")
        .SelectMany(f => f[6].Split('|').Select(name => Bnp1PowderStore.KeyOf(new PowderName(f[5], name)))).ToHashSet());

    /// <summary>True for a powder with a default that Kolbe's book does not list: its value comes from load data only.</summary>
    public static bool IsExtra(PowderName p) => Extra.Value.Contains(Bnp1PowderStore.KeyOf(p));

    /// <summary>The starting entry for a powder: fitted to load data (Source one of
    /// <see cref="Bnp1Entry.LoadDataSources"/>) or the book's less 3%
    /// (<see cref="Bnp1Entry.BookLessSource"/>); null when neither the book nor the table of extra powders lists it.</summary>
    public static Bnp1Entry? Get(PowderName p) => WithBase(p, Table.Value.GetValueOrDefault(Bnp1PowderStore.KeyOf(p)));

    /// <summary><see cref="Get"/> by the store's key (maker|name, lower case).</summary>
    internal static Bnp1Entry? GetKey(string key) =>
        Table.Value.TryGetValue(key, out var e) ? WithBase(Bnp1PowderStore.PowderOfKey(key), e) : null;

    /// <summary>The base table's base wins over the book's column (they agree as shipped; an imported check changes
    /// the table only).</summary>
    static Bnp1Entry? WithBase(PowderName p, Bnp1Entry? e) =>
        e is not null && Bnp1BaseTable.Current.Find(p) is { } row && row.Base != e.Base ? e with { Base = row.Base } : e;

    /// <summary>True for a default (a starting entry of this table, or the Editor's in its place): never the user's own, never saved in their file.</summary>
    public static bool IsStarting(Bnp1Entry? e) => e?.Source is Bnp1Entry.BookSource or Bnp1Entry.BookLessSource or Bnp1Entry.EditedSource
        || (e?.Source is { } s && Bnp1Entry.LoadDataSources.Contains(s));

    /// <summary>Every GRT powder with a starting entry, keyed "maker|name" in lower case.</summary>
    internal static IReadOnlyDictionary<string, Bnp1Entry> All =>
        Table.Value.ToDictionary(x => x.Key, x => WithBase(Bnp1PowderStore.PowderOfKey(x.Key), x.Value)!);

    /// <summary>The book's own base column, before the base table (for the test that they agree).</summary>
    internal static IReadOnlyDictionary<string, Bnp1Entry> BookColumn => Table.Value;

    static IReadOnlyDictionary<string, Bnp1Entry> Read()
    {
        // maker,powder,vivacity,ref_bar: rescaled from the reference it was fitted at to the burn law's
        var fitted = Fits.SelectMany(x => Rows(x.File).Select(f => (Key: (f[0], f[1]),
                Vivacity: Bnp1Model.BaAtReference(Number(f[2]), Number(f[3]) * 1e5), x.Source)))
            .ToDictionary(x => x.Key);
        var table = new Dictionary<string, Bnp1Entry>();
        // maker,powder,base,vivacity,page,grt_maker,grt_names
        foreach (var f in Rows("bnp1-book-powders.csv"))
        {
            if (f.Length != 7 || f[5].Length == 0) continue;
            bool isFitted = fitted.TryGetValue((f[0], f[1]), out var fit);
            var entry = new Bnp1Entry(Enum.Parse<Bnp1Base>(f[2]),
                (isFitted ? fit.Vivacity : Number(f[3]) * BookLessFactor) * BaPerVivacity,
                isFitted ? fit.Source : Bnp1Entry.BookLessSource, $"{f[0]} {f[1]}", Recommended);
            foreach (var name in f[6].Split('|'))
                table[Bnp1PowderStore.KeyOf(new PowderName(f[5], name))] = entry;
        }
        // powders the book does not list, same columns: always a fit (their vivacity column is only where its search starts)
        foreach (var f in Rows("bnp1-extra-powders.csv"))
        {
            var fit = fitted[(f[0], f[1])];
            foreach (var name in f[6].Split('|'))
                table.Add(Bnp1PowderStore.KeyOf(new PowderName(f[5], name)),
                    new(Enum.Parse<Bnp1Base>(f[2]), fit.Vivacity * BaPerVivacity, fit.Source, $"{f[0]} {f[1]}", Recommended));
        }
        return table;
    }

    static double Number(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>The data rows of an embedded CSV, without comments and the header row (no field holds a comma).</summary>
    internal static List<string[]> Rows(string file)
    {
        using var s = typeof(Bnp1Book).Assembly.GetManifestResourceStream("Grt.Core.Data." + file)
            ?? throw new InvalidOperationException(file + " is not embedded");
        using var r = new StreamReader(s);
        var rows = new List<string[]>();
        while (r.ReadLine() is { } line)
            if (line.Length > 0 && !line.StartsWith('#')) rows.Add(line.Split(','));
        return rows[1..];
    }
}
