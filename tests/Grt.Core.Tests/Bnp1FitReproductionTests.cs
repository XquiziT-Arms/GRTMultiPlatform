// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>GMP's BNP1 mode at its defaults (n = 0.9, British pressure ratio) gives the muzzle speeds of
/// an earlier fit (files that aren't published) for the Hodgdon and Vihtavuori max loads. GMP doesn't ship that fit's
/// vivacities (it has ten loads per powder now, <see cref="Bnp1OnlineFitTests"/>); this keeps the model where it was. The
/// loads are built from the database of Gordon's Reloading Tool the way the fit's own tool does; skipped without the database
/// and those files.</summary>
public sealed class Bnp1FitReproductionTests
{
    readonly ITestOutputHelper _out;
    public Bnp1FitReproductionTests(ITestOutputHelper output) => _out = output;

    static double N(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    [FitFact]
    public void Bnp1Mode_ReproducesThe3DecVersionBFit()
    {
        string db = Path.Combine(Repo.Root, "GordonsReloadingTool.db");
        if (!File.Exists(db) || !Grt.DbCodec.GrtKey.HasGrtPassphrase) { _out.WriteLine("skipped: no GRT database"); return; }
        using var r = ReloadingDb.Open(db);
        if (!r.Available) { _out.WriteLine("skipped: " + r.Reason); return; }

        var fit = Read(Path.Combine(Repo.Root, "docs", "bnp1-max-load-ba-fit.csv"));
        var jobs = Read(Path.Combine(Repo.Root, "docs", "bnp1-max-load-ba-fit-jobs.csv"));
        Assert.Equal(68, fit.Count);
        Assert.Equal(fit.Count, jobs.Count);

        double worst = 0;
        for (int i = 0; i < fit.Count; i++)
        {
            var (f, j) = (fit[i], jobs[i]);
            Assert.Equal((f["maker"], f["charge_gr"]), (j["book_maker"], j["charge_gr"]));

            var doc = LoadDocument.CreateNew();
            r.Apply("caliber", long.Parse(j["cal_id"], CultureInfo.InvariantCulture), doc);
            r.Apply("projectile", long.Parse(j["bul_id"], CultureInfo.InvariantCulture), doc);
            r.Apply("propellant", long.Parse(j["pow_id"], CultureInfo.InvariantCulture), doc);
            doc.SetNumber("gun", "xe", N(j["barrel_mm"]), "mm");
            double col = N(j["col_mm"]);
            doc.SetNumber("caliber", "oal", col, "mm");
            doc.SetNumber("projectile", "gdepth", doc.GetNumber("caliber", "caselen") + doc.GetNumber("projectile", "glen") - col, "mm");
            doc.SetNumber("propellant", "mc", N(j["charge_gr"]) * Units.Grain * 1000, "g");

            var powder = new Bnp1Powder(Enum.Parse<Bnp1Base>(f["base"]), N(f["B_fit_ba"]));
            var res = Interior.Run(doc.Snapshot(), new Settings { Model = InteriorModel.Bnp1, Bnp1Powder = _ => powder });
            Assert.False(res.invalidData || res.invalidPressure, $"row {i + 2}: no result");
            double miss = Math.Abs(res.MuzzleVelocity / Units.Foot - N(f["B_model_fps_fit"]));
            worst = Math.Max(worst, miss);
            Assert.True(miss < 1, $"row {i + 2}: {miss:F2} fps from the 3 Dec fit");
        }
        _out.WriteLine($"{fit.Count} loads, worst {worst:F2} fps from the 3 Dec fit");
    }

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
