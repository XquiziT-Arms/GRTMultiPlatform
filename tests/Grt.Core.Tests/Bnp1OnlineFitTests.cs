// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>GMP's starting vivacities (every bnp1-*-fit.csv row) are a fresh fit of their rows in tools/bnp1-fit/jobs.csv,
/// ten of the makers' max loads per powder (fewer only for <see cref="Short"/>): the shipped value is the best 2-decimal
/// value for the least-squares relative speed misses on the base bnp1-book-powders.csv (or bnp1-extra-powders.csv, for a
/// powder not in the book) gives it, and gives the fit's model speeds. The loads are built from the
/// database of Gordon's Reloading Tool the way tools/bnp1-fit does; skipped without the database.
/// <see cref="EveryFit_IsOnTheBaseGmpRunsItOn"/> guards the bases without it.</summary>
public sealed class Bnp1OnlineFitTests
{
    readonly ITestOutputHelper _out;
    public Bnp1OnlineFitTests(ITestOutputHelper output) => _out = output;

    /// <summary>The powders whose makers publish fewer than ten usable max loads, with how many the fit has.</summary>
    static readonly Dictionary<(string Maker, string Powder), int> Short = new()
    {
        [("Accurate", "High Country Preliminary")] = 8,   // one cartridge (.25-06), eight max loads: Hodgdon's online data
        [("Alliant", "2400")] = 6,
        [("Alliant", "RL7")] = 2,
        [("Chemie Swiss", "RS 30")] = 9,
        [("Lovex", "S040-01")] = 6,
        [("Lovex", "S053")] = 9,
        [("Shooters World", "Blackout (D063-02)")] = 8,
        [("Somchem", "S265")] = 4,
        [("Vectan", "SP9")] = 4,
        [("Vihtavuori", "20N29")] = 6,
    };

    /// <summary>The powder rows the fits take their base from: the book's and the extra ones.</summary>
    static IEnumerable<string[]> Powders() => Bnp1Book.Rows("bnp1-book-powders.csv").Concat(Bnp1Book.Rows("bnp1-extra-powders.csv"));

    static double N(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    [FitFact]
    public void ShippedVivacities_AreAFreshFitOfTheirJobs()
    {
        string dbPath = Path.Combine(Repo.Root, "GordonsReloadingTool.db");
        if (!File.Exists(dbPath) || !Grt.DbCodec.GrtKey.HasGrtPassphrase) { _out.WriteLine("skipped: no GRT database"); return; }
        using var db = ReloadingDb.Open(dbPath);
        if (!db.Available) { _out.WriteLine("skipped: " + db.Reason); return; }

        var book = Powders().ToDictionary(f => (f[0], f[1]), f => Enum.Parse<Bnp1Base>(f[2]));
        var jobs = Read(Path.Combine(Repo.Root, "tools", "bnp1-fit", "jobs.csv")).Where(j => j["file"] != "check").ToList();
        var doc = Read(Path.Combine(Repo.Root, "docs", "bnp1-mode-n09-fits.csv"))
            .Where(j => j["file"] != "check")
            .ToDictionary(r => (r["file"], r["book_powder"], r["cal_id"], r["bul_id"], r["charge_gr"]), r => N(r["model_fps"]));
        var loads = jobs.Select(j => (Row: j, Load: Build(db, j), Fps: N(j["fps"]))).ToList();

        int powders = 0;
        foreach (var (file, _) in Bnp1Book.Fits)
        {
            var shipped = Bnp1Book.Rows(file).ToList();
            Assert.NotEmpty(shipped);
            Assert.Equal(shipped.Sum(f => Short.GetValueOrDefault((f[0], f[1]), 10)), loads.Count(l => l.Row["file"] == file));
            foreach (var f in shipped)
            {
                var list = loads.Where(l => l.Row["file"] == file && l.Row["book_maker"] == f[0] && l.Row["book_powder"] == f[1]).ToList();
                Assert.Equal(Short.GetValueOrDefault((f[0], f[1]), 10), list.Count);
                var b = book[(f[0], f[1])];
                double viv = N(f[2]);
                double Sum(double v) => list.Sum(l => Math.Pow(Miss(Run(l.Load, b, v), l.Fps), 2));
                // the shipped value is the best 2-decimal value: its loss is below both 0.01 neighbours (the loss is stepped,
                // flat to ~1e-9, near its minimum, so an edge test at v ± 0.005 can fail for every 2-decimal value)
                Assert.True(Sum(viv - 0.01) >= Sum(viv) - 1e-12, $"{file} {f[1]}: {viv - 0.01:0.00} fits better");
                Assert.True(Sum(viv + 0.01) >= Sum(viv) - 1e-12, $"{file} {f[1]}: {viv + 0.01:0.00} fits better");
                foreach (var l in list)
                {
                    var r = Run(l.Load, b, viv);
                    double want = doc[(file, f[1], l.Row["cal_id"], l.Row["bul_id"], l.Row["charge_gr"])];
                    Assert.True(Math.Abs(r.MuzzleVelocity / Units.Foot - want) < 0.06, $"{file} {f[1]}: {r.MuzzleVelocity / Units.Foot:F2} fps, doc {want}");
                }
                powders++;
            }
        }
        _out.WriteLine($"{powders} powders, {loads.Count} loads");
        Assert.Equal(loads.Count, jobs.Select(j => (j["book_maker"], j["book_powder"], j["cal_id"], j["bul_id"], j["charge_gr"])).Distinct().Count());
    }

    /// <summary>Every starting vivacity in a bnp1-*-fit.csv is fitted on bnp1-book-powders.csv's (or
    /// bnp1-extra-powders.csv's) base, so that base must be the shipped base table's (kolbe-powder-base.csv, which wins over
    /// the book's column), under every GRT name of the powder. A powder whose base changes must be refitted: change the
    /// base there too and rerun tools/bnp1-fit with --write.</summary>
    [FitFact]
    public void EveryFit_IsOnTheBaseGmpRunsItOn()
    {
        var book = Powders().ToDictionary(f => (f[0], f[1]));
        var table = Bnp1BaseTable.Shipped();
        int checkedRows = 0;
        foreach (var (file, _) in Bnp1Book.Fits)
            foreach (var f in Bnp1Book.Rows(file))
            {
                var b = book[(f[0], f[1])];
                var fittedOn = Enum.Parse<Bnp1Base>(b[2]);
                if (b.Length < 7 || b[5].Length == 0) continue;   // H380, US869: no GRT name, so GMP never runs them
                foreach (var name in b[6].Split('|'))
                {
                    var runs = table.Find(new PowderName(b[5], name))?.Base ?? fittedOn;
                    Assert.True(fittedOn == runs, $"{file} {f[1]}: fitted on {fittedOn} base, GMP runs {name} on {runs}; refit it");
                }
                checkedRows++;
            }
        Assert.True(checkedRows >= 143, $"{checkedRows} rows");
        _out.WriteLine($"{checkedRows} fitted powders on the base GMP runs them on");
    }

    static XDocument Build(ReloadingDb db, Dictionary<string, string> j)
    {
        var d = LoadDocument.CreateNew();
        db.Apply("caliber", long.Parse(j["cal_id"], CultureInfo.InvariantCulture), d);
        db.Apply("projectile", long.Parse(j["bul_id"], CultureInfo.InvariantCulture), d);
        db.Apply("propellant", long.Parse(j["pow_id"], CultureInfo.InvariantCulture), d);
        d.SetNumber("gun", "xe", N(j["barrel_mm"]), "mm");
        double col = N(j["col_mm"]);
        d.SetNumber("caliber", "oal", col, "mm");
        d.SetNumber("projectile", "gdepth", d.GetNumber("caliber", "caselen") + d.GetNumber("projectile", "glen") - col, "mm");
        d.SetNumber("propellant", "mc", N(j["charge_gr"]) * Units.Grain * 1000, "g");
        return d.Snapshot();
    }

    static Result Run(XDocument load, Bnp1Base b, double viv) => Interior.Run(load, new Settings
    { Model = InteriorModel.Bnp1, Bnp1Powder = _ => new Bnp1Powder(b, viv * Bnp1Book.BaPerVivacity) });

    static double Miss(Result r, double fps) => r.invalidData || r.invalidPressure || r.invalidPropellant || !(r.MuzzleVelocity > 0)
        ? 1 : (r.MuzzleVelocity / Units.Foot - fps) / fps;

    static List<Dictionary<string, string>> Read(string path)
    {
        var lines = File.ReadAllLines(path).Where(l => l.Length > 0 && l[0] != '#').ToList();
        var head = Split(lines[0]);
        return lines.Skip(1).Select(l => { var f = Split(l); return head.Select((k, i) => (k, v: i < f.Count ? f[i] : ""))
            .ToDictionary(t => t.k, t => t.v); }).ToList();
    }

    static List<string> Split(string line)
    {
        var r = new List<string>(); var sb = new StringBuilder(); bool q = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (q) { if (c == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = false; } else sb.Append(c); }
            else if (c == '"') q = true; else if (c == ',') { r.Add(sb.ToString()); sb.Clear(); } else sb.Append(c);
        }
        r.Add(sb.ToString());
        return r;
    }
}
