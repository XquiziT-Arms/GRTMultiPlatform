// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Kolbe's Table A4.1 less 3%, with the values fitted to manual data over it, as BNP1 mode's starting powders (Bnp1Book) and the
/// store's fallback to them.</summary>
public sealed class Bnp1BookTests : IDisposable
{
    readonly ITestOutputHelper _out;
    readonly string dir = Path.Combine(Path.GetTempPath(), "bnp1book-" + Guid.NewGuid().ToString("N"));
    string File_ => Path.Combine(dir, "bnp1-powders.json");

    public Bnp1BookTests(ITestOutputHelper output) { _out = output; Directory.CreateDirectory(dir); }
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    static readonly PowderName N150 = new("Vihtavuori", "N150");
    static readonly PowderName N203B = new("Norma", "203B");   // a book powder without a fit: Norma's load data is withdrawn

    /// <summary>A book row's vivacity, from the embedded table (kept out of the test's source).</summary>
    static double BookVivacity(string maker, string powder) => double.Parse(Bnp1Book.Rows("bnp1-book-powders.csv")
        .Single(f => f[0] == maker && f[1] == powder)[3], System.Globalization.CultureInfo.InvariantCulture);

    static double Num(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Book_IsTheBooksVivacityLess3Percent_WithoutAFit()
    {
        var e = Bnp1Book.Get(new PowderName(" Norma ", "203b"))!;   // trimmed, any case
        Assert.Equal(Bnp1Entry.BookLessSource, e.Source);
        Assert.Equal(Bnp1Base.Double, e.Base);
        Assert.Equal(0.97, Bnp1Book.BookLessFactor);
        Assert.Equal(BookVivacity("Norma", "203B") * 0.97 * Bnp1Book.BaPerVivacity, e.Ba, 10);
        Assert.Equal("Norma 203B", e.FittedFrom);
        Assert.True(Bnp1Book.IsStarting(e));
        Assert.Equal(Bnp1Base.Double, Bnp1Book.Get(new PowderName("Alliant", "Reloder 15"))?.Base);
        Assert.Null(Bnp1Book.Get(new PowderName("Hodgdon", "H380")));   // in the book, not in GRT's DB
        Assert.Equal(161, Bnp1Book.All.Count);
    }

    [Fact]
    public void Book_AliasesShareTheBookRow()
    {
        Assert.Equal(Bnp1Book.Get(new PowderName("Vectan", "SP 11")), Bnp1Book.Get(new PowderName("Vectan", "SP11")));
        Assert.NotNull(Bnp1Book.Get(new PowderName("Winchester", "StaBALL Match")));
    }

    /// <summary>BNP1: a powder with manual data starts from the vivacity fitted to that manual's max loads, under every GRT name
    /// of its book row and in the row's base, with the file's source.</summary>
    [Theory]
    [InlineData("bnp1-hodgdon-fit.csv", Bnp1Entry.HodgdonSource, 15)]
    [InlineData("bnp1-vihtavuori-fit.csv", Bnp1Entry.VihtavuoriSource, 19)]
    [InlineData("bnp1-imr-winchester-fit.csv", Bnp1Entry.HodgdonSource, 14)]
    [InlineData("bnp1-lyman-fit.csv", Bnp1Entry.LymanSource, 1)]
    [InlineData("bnp1-alliant-fit.csv", Bnp1Entry.AlliantSource, 13)]
    [InlineData("bnp1-western-fit.csv", Bnp1Entry.WesternSource, 5)]
    [InlineData("bnp1-explosia-fit.csv", Bnp1Entry.ExplosiaSource, 11)]
    [InlineData("bnp1-adi-fit.csv", Bnp1Entry.AdiSource, 8)]
    [InlineData("bnp1-reload-swiss-fit.csv", Bnp1Entry.ReloadSwissSource, 10)]
    [InlineData("bnp1-vectan-fit.csv", Bnp1Entry.VectanSource, 6)]
    [InlineData("bnp1-somchem-fit.csv", Bnp1Entry.SomchemSource, 8)]
    [InlineData("bnp1-accurate-fit.csv", Bnp1Entry.WesternSource, 11)]
    [InlineData("bnp1-hodgdon-manual-fit.csv", Bnp1Entry.HodgdonSource, 11)]
    [InlineData("bnp1-vihtavuori-guide-fit.csv", Bnp1Entry.VihtavuoriSource, 1)]
    [InlineData("bnp1-rws-fit.csv", Bnp1Entry.RwsSource, 6)]
    [InlineData("bnp1-shooters-world-fit.csv", Bnp1Entry.ShootersWorldSource, 8)]
    public void FittedPowders_StartFromTheFit(string file, string source, int rows)
    {
        Assert.Contains((file, source), Bnp1Book.Fits);
        var fits = Bnp1Book.Rows(file);
        Assert.Equal(rows, fits.Count);
        var rows_ = Bnp1Book.Rows("bnp1-book-powders.csv").Concat(Bnp1Book.Rows("bnp1-extra-powders.csv")).ToList();
        var book = rows_.Where(f => f.Length == 7 && f[5].Length > 0).ToList();
        int named = 0;
        foreach (var f in fits)
        {
            Assert.Equal(4, f.Length);
            Assert.Equal(Bnp1Model.ReferencePressure, Num(f[3]) * 1e5);   // fitted at the burn law's reference
            var row = book.SingleOrDefault(b => b[0] == f[0] && b[1] == f[1]);
            var all = rows_.Where(b => b[0] == f[0] && b[1] == f[1]).ToList();
            Assert.Single(all);                                         // every fit has its book or extra row: a renamed one can't fall back
            if (row == null) continue;                                  // H380 and US869: no GRT name
            named++;
            foreach (var name in row[6].Split('|'))
            {
                var e = Bnp1Book.Get(new PowderName(row[5], name))!;
                Assert.Equal(source, e.Source);
                Assert.Equal(Num(f[2]) * Bnp1Book.BaPerVivacity, e.Ba, 10);
                Assert.Equal(Enum.Parse<Bnp1Base>(row[2]), e.Base);
                Assert.Equal($"{f[0]} {f[1]}", e.FittedFrom);
                Assert.True(Bnp1Book.IsStarting(e));
            }
        }
        Assert.True(named >= rows - 2);
    }

    /// <summary>No powder is fitted twice, every entry is fitted or the book's less 3%, ADI's versions of the Hodgdon
    /// powders (separate book rows) are fitted to ADI's own guide, and a maker without online data keeps the book's less
    /// 3%.</summary>
    [Fact]
    public void Sources_AreTheFitsOrTheBookLess3Percent()
    {
        var keys = Bnp1Book.Fits.SelectMany(x => Bnp1Book.Rows(x.File)).Select(f => (f[0], f[1])).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(147, keys.Count);
        Assert.All(Bnp1Book.All.Values, e => Assert.Contains(e.Source,
            Bnp1Entry.LoadDataSources.Append(Bnp1Entry.BookLessSource)));
        Assert.Equal(Bnp1Entry.LoadDataSources.Count, Bnp1Book.Fits.Select(x => x.Source).Distinct().Count());
        Assert.Equal(Bnp1Entry.VihtavuoriSource, Bnp1Book.Get(N150)!.Source);
        Assert.Equal(Bnp1Entry.LymanSource, Bnp1Book.Get(new PowderName("Alliant", "Reloder 7"))!.Source);
        Assert.Equal(Bnp1Entry.HodgdonSource, Bnp1Book.Get(new PowderName("IMR", "4064"))!.Source);
        Assert.Equal(Bnp1Entry.BookLessSource, Bnp1Book.Get(N203B)!.Source);   // withdrawn online
        Assert.Equal(Bnp1Entry.SomchemSource, Bnp1Book.Get(new PowderName("Somchem", "S321"))!.Source);
        Assert.Equal(Bnp1Base.Double, Bnp1Book.Get(new PowderName("Somchem", "S321"))!.Base);   // S..1 = double base ball
        Assert.Equal(Bnp1Entry.AdiSource, Bnp1Book.Get(new PowderName("ADI", "AR 2206H"))!.Source);
        Assert.Equal(Bnp1Entry.AlliantSource, Bnp1Book.Get(new PowderName("Alliant", "Reloder 15"))!.Source);
    }

    /// <summary>Powders the book does not list start from a fit to load data too, and are marked as not from
    /// the book. Every row of the extra table is fitted, none is in the book, and a book powder is never marked.</summary>
    [Fact]
    public void ExtraPowders_AreFittedToLoadData_AndNotFromTheBook()
    {
        var extra = Bnp1Book.Rows("bnp1-extra-powders.csv");
        Assert.Equal(44, extra.Count);
        var book = Bnp1Book.Rows("bnp1-book-powders.csv").Select(f => (f[0], f[1])).ToHashSet();
        var fitted = Bnp1Book.Fits.SelectMany(x => Bnp1Book.Rows(x.File)).Select(f => (f[0], f[1])).ToHashSet();
        foreach (var f in extra)
        {
            Assert.DoesNotContain((f[0], f[1]), book);
            Assert.Contains((f[0], f[1]), fitted);
            foreach (var name in f[6].Split('|'))
            {
                var p = new PowderName(f[5], name);
                Assert.True(Bnp1Book.IsExtra(p), p.ToString());
                Assert.Contains(Bnp1Book.Get(p)!.Source, Bnp1Entry.LoadDataSources);
            }
        }
        Assert.Equal(44, Bnp1Book.All.Keys.Count(k => Bnp1Book.IsExtra(Bnp1PowderStore.PowderOfKey(k))));
        Assert.False(Bnp1Book.IsExtra(N150));
        Assert.False(Bnp1Book.IsExtra(N203B));
        Assert.False(Bnp1Book.IsExtra(new PowderName("Accurate", "No 2")));   // no fit: GMP seeds it per load
        Assert.Null(Bnp1Book.Get(new PowderName("Accurate", "No 2")));
    }

    /// <summary>The old "book" source (GMP before) still counts as a starting value, so an entry with it is never
    /// taken for the user's own.</summary>
    [Fact]
    public void OldBookSource_IsStillAStartingValue()
    {
        Assert.True(Bnp1Book.IsStarting(new Bnp1Entry(Bnp1Base.Single, 0.5, Bnp1Entry.BookSource, "x", DateTime.UtcNow)));
        Assert.False(Bnp1Book.IsStarting(new Bnp1Entry(Bnp1Base.Single, 0.5, "user", null, DateTime.UtcNow)));
        Assert.False(Bnp1Book.IsStarting(new Bnp1Entry(Bnp1Base.Single, 0.5, "fitted", "a.grtload", DateTime.UtcNow)));
    }

    [SampleFact]
    public void Store_UsesTheFittedHodgdonValue_BesideTheUsersLine()
    {
        var h4895 = new PowderName("Hodgdon", "H4895");
        var fit = Num(Bnp1Book.Rows("bnp1-hodgdon-fit.csv").Single(f => f[1] == "H4895")[2]);
        var s = Bnp1PowderStore.Load(File_);
        s.SeedFunc = _ => throw new InvalidOperationException("must not seed a powder with a starting value");
        var load = Repo.WithPowder(XDocument.Load(Repo.Load("006 ")), "Hodgdon", "H4895");
        Assert.Equal(fit * Bnp1Book.BaPerVivacity, s.Resolve(load)!.Ba, 10);
        Assert.False(File.Exists(File_));                  // never written to the user's file
        s.Set(h4895, new Bnp1Entry(Bnp1Base.Single, 0.6816, "fitted", "a.grtload", DateTime.UtcNow));
        Assert.Equal(0.6816, Assert.Single(Bnp1PowderStore.Load(File_).Lines(h4895)).Ba);
        Assert.Equal(fit * Bnp1Book.BaPerVivacity, Bnp1PowderStore.Load(File_).Resolve(load)!.Ba, 10);   // the load's pick decides
        Assert.True(s.Remove(h4895));
        Assert.Equal(Bnp1Entry.HodgdonSource, s.Get(h4895)!.Source);
    }

    [SampleFact]
    public void Store_FallsBackToTheBook_WithoutSeedingOrSaving()
    {
        double ba = BookVivacity("Norma", "203B") * Bnp1Book.BookLessFactor * Bnp1Book.BaPerVivacity;
        var s = Bnp1PowderStore.Load(File_);
        s.SeedFunc = _ => throw new InvalidOperationException("must not seed a book powder");
        Assert.Equal(Bnp1Entry.BookLessSource, s.Get(N203B)!.Source);
        var load = Repo.WithPowder(XDocument.Load(Repo.Load("006 ")), "Norma", "203B");
        var r = s.Resolve(load)!;
        Assert.False(r.Seeded);
        Assert.Equal(ba, r.Ba, 10);
        Assert.Equal(ba, s.Resolve(load, persist: false, TestContext.Current.CancellationToken)!.Ba, 10);
        Assert.False(File.Exists(File_));                  // the book is never written to the user's file
        Assert.False(s.Remove(N203B));                   // nothing saved to forget
    }

    [Fact]
    public void Store_UserLineStaysBesideTheStartingValue_AndCanBeDeleted()
    {
        var s = Bnp1PowderStore.Load(File_);
        s.Set(N150, new Bnp1Entry(Bnp1Base.Double, 0.7, "user", null, DateTime.UtcNow));
        Assert.Equal(0.7, Assert.Single(Bnp1PowderStore.Load(File_).Lines(N150)).Ba);
        Assert.Equal(Bnp1Entry.VihtavuoriSource, Bnp1PowderStore.Load(File_).Get(N150)!.Source);
        Assert.True(s.Remove(N150));
        Assert.Empty(s.Lines(N150));
        Assert.Equal(Bnp1Entry.VihtavuoriSource, s.Get(N150)!.Source);
        Assert.Equal(Bnp1Entry.VihtavuoriSource, Bnp1PowderStore.Load(File_).Get(N150)!.Source);
    }

    /// <summary>The unit check: a starting Ba gives a muzzle speed near GRT's own for the sample loads the book covers (BNP1
    /// and GRT differ by a few percent; a wrong unit would be off by a factor of ten or more).</summary>
    [SampleFact]
    public void Book_BaGivesSpeedsNearGrts()
    {
        int n = 0;
        foreach (var path in Repo.SampleLoads())
        {
            if (Path.GetFileName(path).Contains("leak")) continue;   // GRT's gas-leak model, which BNP1 does not have
            var load = XDocument.Load(path);
            PowderName key;
            try { key = PowderModel.From(load).Key; } catch (InvalidDataException) { continue; }
            if (Bnp1Book.Get(key) is not { } e) continue;
            var grt = Interior.Run(load, new Settings { Model = InteriorModel.Grt });
            if (grt.invalidData || !(grt.MuzzleVelocity > 0)) continue;
            var powder = new Bnp1Powder(e.Base, e.Ba);
            var bnp1 = Interior.Run(load, new Settings { Model = InteriorModel.Bnp1, Bnp1Powder = _ => powder });
            double ratio = bnp1.MuzzleVelocity / grt.MuzzleVelocity;
            _out.WriteLine($"{Path.GetFileName(path)} {key}: GRT {grt.MuzzleVelocity:F0}, book {bnp1.MuzzleVelocity:F0} m/s ({ratio:P1})");
            Assert.InRange(ratio, 0.85, 1.15);
            n++;
        }
        Assert.True(n >= 5, $"only {n} sample loads use a book powder");
    }

    /// <summary>Every GRT name in the book list is a powder GRT's lists show, or one of GRT's hidden powders (kept: old
    /// loads still name them).</summary>
    [Fact]
    public void Book_NamesExistInGrtsDatabase()
    {
        string db = Path.Combine(Repo.Root, "GordonsReloadingTool.db");
        if (!File.Exists(db) || !Grt.DbCodec.GrtKey.HasGrtPassphrase) { _out.WriteLine("skipped: no GRT database"); return; }
        using var r = ReloadingDb.Open(db);
        var names = r.PropellantRows("mname", "pname").Select(x => new PowderName(x["mname"], x["pname"])).ToHashSet();
        string[] hidden = ["alliant|reloder 33", "hodgdon|cfe-223 (approx.)", "ramshot|wild boar", "vectan|tubal 8000",
            "vectan|sp 3", "vectan|sp 11",
            "accurate|high country preliminary"];   // in a tester's database, not in Gordon's
        var shown = names.Select(Bnp1PowderStore.KeyOf).ToHashSet();
        Assert.Empty(Bnp1Book.All.Keys.Where(k => !shown.Contains(k)).Except(hidden));
    }
}
