// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>("There are massive errors in the Base selections"): single or double base comes from
/// one shipped table (a tester's corrections, Lovex's D/S codes, Shooters World's Lovex code, Vihtavuori's N500 series), a
/// user's copy takes its parent's base, Qex's guess comes last, and a check file goes out and comes back.</summary>
public sealed class PowderBaseTableTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "grt-test-" + Guid.NewGuid().ToString("N"));
    readonly ITestOutputHelper output;

    public PowderBaseTableTests(ITestOutputHelper output)
    {
        this.output = output;
        Directory.CreateDirectory(dir);
    }

    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    static Bnp1BaseTable Shipped => Bnp1BaseTable.Shipped();

    static PowderName P(string maker, string name) => new(maker, name);

    [Theory]
    [InlineData("Lovex", "D037-02", Bnp1Base.Double)]
    [InlineData("Lovex", "D999-01", Bnp1Base.Double)]
    [InlineData("Lovex", "S999-01", Bnp1Base.Single)]
    [InlineData("LOVEX", "s 070-02", Bnp1Base.Single)]
    [InlineData("Shooters World", "Precision Rifle (D073-05)", Bnp1Base.Double)]
    [InlineData("ShootersWorld", "Something (S065-01)", Bnp1Base.Single)]
    [InlineData("Vihtavuori", "N530", Bnp1Base.Double)]
    [InlineData("Vihtavuori", "N599", Bnp1Base.Double)]   // no table row (N555 has one: single)
    [InlineData("Vihtavuori", "N5xx test", Bnp1Base.Single)]   // not a number: not the N500 series
    [InlineData("Vihtavuori", "N565", Bnp1Base.Double)]
    [InlineData("Vihtavuori", "3N37", Bnp1Base.Single)]
    [InlineData("Vihtavuori", "3N38", Bnp1Base.Single)]
    [InlineData("Vihtavuori", "N32C", Bnp1Base.Single)]
    [InlineData("Vihtavuori", "N340", Bnp1Base.Single)]
    [InlineData("Vihtavuori", "N170", Bnp1Base.Single)]
    [InlineData("Somchem", "S121", Bnp1Base.Double)]   // S series ending in 1 = double base ball
    [InlineData("Somchem", "S361", Bnp1Base.Double)]
    [InlineData("Somchem", "S265", Bnp1Base.Single)]   // ending in 5 = single base extruded
    [InlineData("Somchem", "S355", Bnp1Base.Single)]
    [InlineData("Somchem", "MS200", Bnp1Base.Double)]  // pistol flake
    [InlineData("Somchem", "MP 200", Bnp1Base.Double)]
    public void MakerRules_GiveTheBase(string maker, string name, Bnp1Base expected)
    {
        var rule = Bnp1BaseTable.Rule(P(maker, name));
        Assert.NotNull(rule);
        Assert.Equal(expected, rule.Base);
        // the same base when the table is asked, Qex saying otherwise
        Assert.Equal(expected, Shipped.Resolve(P(maker, name), expected == Bnp1Base.Double ? 3000 : 5000, inDb: true).Base);
    }

    [Fact]
    public void ShootersWorld_WithoutACode_HasNoRule_AndStaysUnverified()
    {
        Assert.Null(Bnp1BaseTable.Rule(P("Shooters World", "Clean Shot")));
        var c = Shipped.Resolve(P("Shooters World", "Clean Shot"), 4200, inDb: true);
        Assert.Equal(Bnp1BaseFrom.Unverified, c.From);
        Assert.Equal(Bnp1Base.Double, c.Base);   // the base GMP used before (Qex ≥ 4100)
        Assert.Equal(Bnp1BaseTable.UnverifiedNote, c.Row!.Note);
        Assert.Null(Bnp1BaseTable.Rule(P("Hodgdon", "D063")));   // a D prefix means nothing for another maker
    }

    public static TheoryData<string, string, Bnp1Base> CheckedCorrections()
    {
        var d = new TheoryData<string, string, Bnp1Base>();
        foreach (var n in new[] { "1680", "2230", "2460", "2520", "High Country", "High Country Preliminary", "No 9" }) d.Add("Accurate", n, Bnp1Base.Double);
        foreach (var n in new[] { "3100", "LT-30", "Solo 1000" }) d.Add("Accurate", n, Bnp1Base.Single);
        d.Add("Alliant", "1200-R", Bnp1Base.Double);
        foreach (var n in new[] { "CFE-223", "CFE-Pistol", "H110", "HP-38", "LeverEvolution", "Longshot", "Superformance", "Titegroup" })
            d.Add("Hodgdon", n, Bnp1Base.Double);
        d.Add("Lovex", "D037-02", Bnp1Base.Double);
        d.Add("Lovex", "S015-02", Bnp1Base.Single);
        d.Add("Lovex", "S020-02", Bnp1Base.Single);
        foreach (var n in new[] { "AR Plus", "Blackout", "Buffalo Rifle", "Heavy Pistol", "Match Rifle", "Tactical Rifle" })
            d.Add("Shooters World", n, Bnp1Base.Double);
        foreach (var n in new[] { "231", "244", "296", "AutoComp" }) d.Add("Winchester", n, Bnp1Base.Double);
        return d;
    }

    /// <summary>Every base a tester marked wins, whatever Qex says; Shooters World's Lovex code in brackets may follow the
    /// name, and spaces and punctuation don't matter.</summary>
    [Theory, MemberData(nameof(CheckedCorrections))]
    public void CheckedCorrections_Win(string maker, string name, Bnp1Base expected)
    {
        var row = Shipped.Find(P(maker, name));
        Assert.NotNull(row);
        Assert.Equal(expected, row.Base);
        Assert.Equal(Bnp1BaseTable.CharlieSource, row.Source);
        foreach (var qex in new[] { 3000.0, 5000.0 })
            Assert.Equal(expected, Shipped.Resolve(P(maker, name), qex).Base);
        if (maker == "Shooters World")
            Assert.Equal(expected, Shipped.Resolve(P(maker, name + " (D073-04)"), 3000).Base);
        Assert.Equal(expected, Shipped.Resolve(P(maker.ToUpperInvariant(), name.Replace('-', ' ')), 3000).Base);
    }

    [Fact]
    public void Cfe_KeepsTheBooksBa_WithTheTablesBase_AndTheBooksBaseInTheNote()
    {
        var p = P("Hodgdon", "CFE-223");
        var row = Shipped.Find(p)!;
        Assert.Equal(Bnp1Base.Double, row.Base);
        Assert.Equal(Bnp1BaseTable.CharlieSource, row.Source);
        Assert.EndsWith("; book: single", row.Note, StringComparison.Ordinal);
        var e = Bnp1Book.Get(p)!;
        Assert.Equal(Bnp1Base.Double, e.Base);
        Assert.True(Bnp1Book.IsStarting(e));
    }

    /// <summary>N555 is single base again, as the book has it: a tester's PTii pressure test (#general).</summary>
    [Fact]
    public void N555_IsSingleBase_AsTheBook()
    {
        var p = P("Vihtavuori", "N555");
        var row = Shipped.Find(p)!;
        Assert.Equal(Bnp1Base.Single, row.Base);
        Assert.Equal(Bnp1BaseTable.CharlieSource, row.Source);
        Assert.DoesNotContain("book:", row.Note, StringComparison.Ordinal);
        Assert.Equal(Bnp1Base.Double, Bnp1BaseTable.Rule(p)!.Base);   // the N500 rule says double; a tester's row wins
        Assert.Equal(Bnp1Base.Single, Shipped.Resolve(p, 3000, inDb: true).Base);
        var e = Bnp1Book.Get(p)!;
        Assert.Equal(Bnp1Base.Single, e.Base);
        Assert.True(Bnp1Book.IsStarting(e));
    }

    /// <summary>The book's base column and every maker fit's (taken from the book's row) agree with the base table.</summary>
    [Fact]
    public void BookAndFits_AgreeWithTheTable()
    {
        var table = Shipped;
        var problems = new List<string>();
        foreach (var f in Bnp1Book.Rows("bnp1-book-powders.csv").Concat(Bnp1Book.Rows("bnp1-extra-powders.csv")).Where(f => f.Length == 7 && f[5].Length > 0))
            foreach (var name in f[6].Split('|'))
            {
                var row = table.Find(P(f[5], name));
                if (row is null) problems.Add($"{f[5]} {name}: no table row");
                else if (row.Base != Enum.Parse<Bnp1Base>(f[2])) problems.Add($"{f[5]} {name}: book {f[2]}, table {row.Base}");
            }
        foreach (var (k, e) in Bnp1Book.BookColumn)
        {
            var p = Bnp1PowderStore.PowderOfKey(k);
            if (table.Find(p) is { } row && row.Base != e.Base) problems.Add($"{k} ({e.Source}): {e.Base}, table {row.Base}");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void ACalibratedCopy_TakesItsParentsBase()
    {
        // H110: double, not in the book: a copy with Qex saying single still takes double
        var c = Shipped.Resolve(P("Hodgdon", "H110 (calibrated 2026-12-01)"), 3000);
        Assert.Equal(Bnp1Base.Double, c.Base);
        Assert.Equal(Bnp1BaseFrom.Parent, c.From);
        Assert.Equal(P("Hodgdon", "H110"), c.Parent);
        // N550 (fitted …) of Vihtavuori: the N500 series
        Assert.Equal(Bnp1Base.Double, Shipped.Resolve(P("Vihtavuori", "N550 (fitted 2026-12-09)"), 3000).Base);
        // another maker's powder of that name is not its parent
        Assert.Equal(Bnp1BaseFrom.Guess, Shipped.Resolve(P("Nobody", "H110 (calibrated)"), 3000).From);

        // the parent's own entry (the user's base) comes first
        var store = Bnp1PowderStore.Load(Path.Combine(dir, "bnp1-powders.json"));
        store.Set(P("Nobody", "Powder X"), new Bnp1Entry(Bnp1Base.Double, 0.5, "user", null, DateTime.UtcNow));
        var mine = store.BaseFor(P("Nobody", "Powder X (calibrated 2026-12-01)"), 3000);
        Assert.Equal(Bnp1Base.Double, mine.Base);
        Assert.Equal(Bnp1BaseFrom.Parent, mine.From);
        // a powder GMP knows nothing about: Qex's guess
        Assert.Equal(Bnp1BaseFrom.Guess, store.BaseFor(P("Nobody", "Powder Y"), 3000).From);
        Assert.Equal(Bnp1Base.Single, store.BaseFor(P("Nobody", "Powder Y"), 3000).Base);

        // the Kolbe powders list: the copy's base is its parent's, not guessed, and not a Kolbe default
        var rows = Bnp1PowderList.Rows([(P("Hodgdon", "H110 (calibrated 2026-12-01)"), 3000), (P("Nobody", "Powder Y"), 3000),
            (P("Hodgdon", "H110"), 3000)], store, new HashSet<PowderName> { P("Hodgdon", "H110") });
        var copy = rows.Single(r => r.Powder.Name.StartsWith("H110 (", StringComparison.Ordinal));
        Assert.Equal(Bnp1Base.Double, copy.Base);
        Assert.False(copy.BaseGuessed);
        Assert.False(copy.IsDefault);
        Assert.True(rows.Single(r => r.Powder.Name == "Powder Y").BaseGuessed);
        Assert.True(rows.Single(r => r.Powder.Name == "H110").IsDefault);
    }

    /// <summary>A seed now takes the table's base: H110 (double) is seeded double though its Qex says single.</summary>
    [SampleFact]
    public void Seed_TakesTheTablesBase()
    {
        var load = Repo.WithPowder(System.Xml.Linq.XDocument.Load(Repo.SampleLoads().First()), "Hodgdon", "H110");
        var (_, prop) = GrtLoad.Parse(load);
        var store = Bnp1PowderStore.Load(Path.Combine(dir, "seed.json"));
        Assert.Equal(Bnp1Base.Double, store.BaseFor(P("Hodgdon", "H110"), prop.Qex).Base);
        var seeded = store.Resolve(load, persist: false, TestContext.Current.CancellationToken);
        if (seeded is null) { output.WriteLine("the sample load did not seed"); return; }
        Assert.Equal(Bnp1Base.Double, seeded.Base);
    }

    static IReadOnlyList<Bnp1CheckRow> CheckRows(Bnp1PowderStore store, IReadOnlyList<(PowderName, double)> db) =>
        Bnp1BaseCheck.RowsOf(Bnp1PowderList.Rows(db, store, db.Select(x => x.Item1).ToHashSet()));

    static readonly IReadOnlyList<(PowderName, double)> Db =
    [
        (P("Hodgdon", "H4350"), 3700), (P("Hodgdon", "H110"), 3800), (P("Vihtavuori", "N555"), 4000),
        (P("Shooters World", "Clean Shot"), 4200), (P("Norma", "Unknown 1"), 3600), (P("Acme, Inc.", "Powder \"X\""), 3900),
    ];

    [Fact]
    public void Export_IsUtf8WithBom_OneRowPerPowder_SortedByMakerThenPowder()
    {
        var store = Bnp1PowderStore.Load(Path.Combine(dir, "p.json"));
        var path = Path.Combine(dir, "check.csv");
        Bnp1BaseCheck.Write(path, CheckRows(store, Db));
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var lines = File.ReadAllText(path).TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Maker,Powder,Base,Ba,Source,Note,Charlie's base,Charlie's note", lines[0]);
        Assert.Equal(Db.Count + 1, lines.Length);
        Assert.StartsWith("\"Acme, Inc.\",\"Powder \"\"X\"\"\",", lines[1]);   // quoted where needed
        Assert.StartsWith("Hodgdon,H110,Double,0.", lines[2]);
        Assert.Contains(",Charlie,Ball type,,", lines[2]);
        Assert.StartsWith("Hodgdon,H4350,Single,0.", lines[3]);
        Assert.Contains("Shooters World,Clean Shot,Double,,GMP,unverified,,", lines);   // seeded per load: no Ba
        Assert.Contains("Vihtavuori,N555,Single,", lines[6]);
    }

    [Fact]
    public void ExportThenImport_ChangesNothing()
    {
        var store = Bnp1PowderStore.Load(Path.Combine(dir, "p.json"));
        var rows = CheckRows(store, Db);
        Assert.Empty(Bnp1BaseCheck.Changes(Bnp1BaseCheck.Export(rows), rows));
        // the same with semicolons and decimal commas (a spreadsheet in another language saved it)
        var semi = string.Join("\r\n", Bnp1BaseCheck.Export(rows).Split("\r\n").Select(l =>
            string.Join(';', CsvText.Records(l).FirstOrDefault() is { } f ? f.Select(x => x.Contains('.') && double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? x.Replace('.', ',') : x.Contains(';') ? "\"" + x + "\"" : x) : [])));
        Assert.Empty(Bnp1BaseCheck.Changes(semi, rows));
    }

    [Fact]
    public void ImportWithOneChangedBase_ChangesOnlyThatRow()
    {
        var store = Bnp1PowderStore.Load(Path.Combine(dir, "p.json"));
        var rows = CheckRows(store, Db);
        var lines = Bnp1BaseCheck.Export(rows).Split("\r\n").ToList();
        int i = lines.FindIndex(l => l.StartsWith("Hodgdon,H4350,", StringComparison.Ordinal));
        Assert.EndsWith(",,", lines[i]);
        lines[i] = lines[i][..^1] + "double,ball powder";   // A tester's base and note, the last two columns
        var changes = Bnp1BaseCheck.Changes(string.Join("\r\n", lines), rows);
        var c = Assert.Single(changes);
        Assert.Equal(P("Hodgdon", "H4350"), c.Powder);
        Assert.Equal(Bnp1Base.Single, c.OldBase);
        Assert.Equal(Bnp1Base.Double, c.NewBase);
        Assert.Null(c.NewBa);   // the Ba column was not changed
        Assert.Equal(new Bnp1BaseRow(P("Hodgdon", "H4350"), Bnp1Base.Double, Bnp1BaseTable.CharlieSource, "ball powder"), c.Row);
        Assert.Equal("Hodgdon H4350: Single → Double, “ball powder”", Bnp1BaseCheck.Describe(c, b => b.ToString()));

        // applied: the user's copy of the table has it, every other row as shipped
        var file = Path.Combine(dir, Bnp1BaseTable.FileName);
        var table = Bnp1BaseTable.Load(file);
        table.Save(changes.Select(x => x.Row!).ToList());
        var again = Bnp1BaseTable.Load(file);
        Assert.Equal(Bnp1Base.Double, again.Find(P("Hodgdon", "H4350"))!.Base);
        var shipped = Shipped.Rows.ToDictionary(r => Bnp1BaseTable.Key(r.Powder));
        Assert.All(again.Rows.Where(r => !r.Powder.Equals(P("Hodgdon", "H4350"))), r => Assert.Equal(shipped[Bnp1BaseTable.Key(r.Powder)], r));
        Assert.Equal(shipped.Count, again.Rows.Count);
        Assert.Contains("Hodgdon,H4350,double,Charlie,ball powder", File.ReadAllText(file));
        // and a store on that table seeds H4350 double
        store.BaseTable = again;
        Assert.Equal(Bnp1Base.Double, store.BaseFor(P("Hodgdon", "H4350"), 3700).Base);
    }

    [Fact]
    public void Import_ChangedBaOrBaseColumn_ConfirmedBase_AndBadFiles()
    {
        var store = Bnp1PowderStore.Load(Path.Combine(dir, "p.json"));
        var rows = CheckRows(store, Db);
        var lines = Bnp1BaseCheck.Export(rows).Split("\r\n").ToList();
        int h = lines.FindIndex(l => l.StartsWith("Hodgdon,H4350,", StringComparison.Ordinal));
        var f = CsvText.Records(lines[h]).First().ToArray();
        f[3] = "0.6";                                          // the Ba changed
        lines[h] = string.Join(',', f);
        int n = lines.FindIndex(l => l.StartsWith("Norma,Unknown 1,", StringComparison.Ordinal));
        lines[n] = lines[n].Replace("Norma,Unknown 1,Single,", "Norma,Unknown 1,Double,", StringComparison.Ordinal);   // the Base column changed
        int s = lines.FindIndex(l => l.StartsWith("Shooters World,Clean Shot,", StringComparison.Ordinal));
        lines[s] = lines[s][..^1] + "Double,";               // A tester confirms the base
        var changes = Bnp1BaseCheck.Changes(string.Join("\n", lines), rows);
        Assert.Equal(3, changes.Count);
        var ba = changes.Single(c => c.Powder.Name == "H4350");
        Assert.Null(ba.Row);
        Assert.Equal(Bnp1Book.FromBookBa(0.6), ba.NewBa!.Value, 12);
        var norma = changes.Single(c => c.Powder.Name == "Unknown 1");
        Assert.Equal(Bnp1Base.Double, norma.NewBase);
        Assert.Equal(Bnp1BaseTable.EditedSource, norma.Row!.Source);
        var sw = changes.Single(c => c.Powder.Name == "Clean Shot");
        Assert.Null(sw.NewBase);
        Assert.Equal(new Bnp1BaseRow(P("Shooters World", "Clean Shot"), Bnp1Base.Double, Bnp1BaseTable.CharlieSource, ""), sw.Row);

        Assert.Throws<FormatException>(() => Bnp1BaseCheck.Changes("a,b,c\n1,2,3", rows));
        Assert.Throws<FormatException>(() => Bnp1BaseCheck.Changes("Maker,Powder,Base\nHodgdon,H4350,triple", rows));
        Assert.Empty(Bnp1BaseCheck.Changes("Maker,Powder,Base\nNobody,Nothing,Double", rows));   // not a listed powder
    }

    [Fact]
    public void TableCsv_RoundTrips_AndAShippedRowFileIsComplete()
    {
        var rows = Shipped.Rows;
        Assert.True(rows.Count >= 140);
        Assert.Equal(rows, Bnp1BaseTable.ReadCsv(Bnp1BaseTable.WriteCsv(rows)));
        Assert.All(rows, r => Assert.True(r.Source.Length > 0, r.Powder.ToString()));
        // every a tester row is single or double as he marked; none is a duplicate
        Assert.Equal(rows.Count, rows.Select(r => Bnp1BaseTable.Key(r.Powder)).Distinct().Count());
        // Complete adds one row per database powder it has none for, rule first, then unverified
        var full = Shipped.Complete([(P("Lovex", "S999-09"), 4500), (P("Nobody", "Thing"), 4500), (P("Hodgdon", "H110"), 3000)]);
        Assert.Equal(rows.Count + 2, full.Count);
        Assert.Equal(new Bnp1BaseRow(P("Lovex", "S999-09"), Bnp1Base.Single, Bnp1BaseTable.LovexSource, ""), full.Single(r => r.Powder.Name == "S999-09"));
        Assert.Equal(new Bnp1BaseRow(P("Nobody", "Thing"), Bnp1Base.Double, Bnp1BaseTable.GmpSource, "unverified"), full.Single(r => r.Powder.Name == "Thing"));
    }

    /// <summary>Every propellant of Gordon's Reloading Tool's database gets a shipped base (a table row, a maker's rule or, until
    /// tools/kolbe-base adds its row, the old base noted "unverified"), never a guess, and the check file lists each once.
    /// Skipped without the database.</summary>
    [Fact]
    public void EveryDatabasePropellant_HasAShippedBase_AndACheckRow()
    {
        var path = new[] { Environment.GetEnvironmentVariable("GRT_DB"), Path.Combine(Repo.Root, "GordonsReloadingTool.db"),
                Path.Combine(Repo.Root, "..", "..", "GordonsReloadingTool.db") }
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p));
        if (path is null || !Grt.DbCodec.GrtKey.HasGrtPassphrase) { output.WriteLine("skipped: no GordonsReloadingTool.db"); return; }
        using var db = ReloadingDb.Open(path);
        var powders = Bnp1PowderList.Powders(db);
        Assert.NotEmpty(powders);
        var store = Bnp1PowderStore.Load(Path.Combine(dir, "db.json"));
        var set = powders.Select(p => p.Powder).ToHashSet();
        var rows = Bnp1PowderList.Rows(powders, store, set);
        Assert.All(rows, r => Assert.True(!r.BaseGuessed && r.IsDefault, r.Powder.ToString()));
        Assert.Equal(set.Count, Bnp1BaseCheck.RowsOf(rows).Count);
        var table = Shipped;
        int missing = powders.Count(p => table.Find(p.Powder) is null);
        output.WriteLine($"{powders.Count} propellants, {missing} without a table row (run tools/kolbe-base)");
        foreach (var r in table.Rows.Where(r => !set.Any(p => table.Find(p) == r)))
            output.WriteLine($"table row with no database propellant: {r.Powder.Maker} | {r.Powder.Name}");
    }

    [Theory]
    [InlineData("S321")]
    [InlineData("S341")]
    public void SomchemBallPowders_InTheBook_AreDoubleBase(string name) =>
        Assert.Equal(Bnp1Base.Double, Bnp1BaseTable.Current.Shipped(new PowderName("Somchem", name))!.Base);
}
