// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Powder Calibration in BNP1 mode: Ba-only fit and BNP1's data-rule warnings.</summary>
public class PowderCalibrationBnp1Tests
{
    static readonly Settings S = new() { HalfNodes = true };

    static XDocument Load006() => XDocument.Load(Repo.Load("006 "));

    static Settings Bnp1(Bnp1Powder p) => S with { Model = InteriorModel.Bnp1, Bnp1Powder = _ => p };

    /// <summary>Load 006 with one Measurement tab whose charges were shot at the velocity BNP1 gives with <paramref name="truth"/>.</summary>
    static CalibrationFile Measured(XDocument load, Bnp1Powder truth)
    {
        var mc = GrtLoad.Parse(load).P.mc;
        var copy = new XDocument(load);
        var tab = new XElement("measurement", new XAttribute("index", 5), new XAttribute("title", "Measurement"));
        int i = 0;
        foreach (var kg in new[] { mc * 0.96, mc, mc * 1.03 })
        {
            var r = LadderDriver.RunAt(load, Bnp1(truth), kg);
            tab.Add(new XElement("charge", new XAttribute("name", $"C{++i}"),
                new XAttribute("value", kg.ToString("R", CultureInfo.InvariantCulture)),
                new XElement("shot", new XAttribute("name", "Shot #1"),
                    new XAttribute("velocity", r.MuzzleVelocity.ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("pressure", "0"))));
        }
        copy.Descendants("appendix").Single().Add(tab);
        return PowderCalibration.Of("test.grtload", copy);
    }

    static CalibrationRow Row(double? bar = 3500, double? burn = 100, double? lr = 1) =>
        new("f", "c", 0.003, 800, 800, 0, null, bar, null, null, burn, lr);

    [SampleFact]
    public void RunBnp1_RecoversKnownBa()
    {
        var load = Load006();
        var ba0 = GrtLoad.Parse(load).P.Ba;
        var f = Measured(load, new Bnp1Powder(Bnp1Base.Single, ba0));
        var fit = PowderCalibrationFit.RunBnp1(Bnp1Base.Single, 2 * ba0, [f], S, null, default);
        Assert.False(fit.Aborted);
        Assert.InRange(fit.Ba / ba0, 0.995, 1.005);
        Assert.InRange(fit.Runs, 1, 400);
        Assert.NotEmpty(fit.Offsets.Rows);
    }

    [SampleFact]
    public void RunBnp1_OnlyBaMoves()
    {
        var load = Load006();
        var ba0 = GrtLoad.Parse(load).P.Ba;
        var f = Measured(load, new Bnp1Powder(Bnp1Base.Double, ba0));
        var model = PowderModel.From(load);
        var before = model.Propellant.ToString();
        var fit = PowderCalibrationFit.RunBnp1(Bnp1Base.Double, 2 * ba0, [f], S, null, default);
        Assert.Equal(before, model.Propellant.ToString());
        Assert.Equal(before, PowderModel.From(f.Load).Propellant.ToString());
        // the offsets are those of the base the caller gave, at the Ba found
        var again = PowderCalibration.Compute(model, [f], S, new Bnp1Powder(Bnp1Base.Double, fit.Ba));
        Assert.Equal(again.Rows.Select(r => r.PredictedMs), fit.Offsets.Rows.Select(r => r.PredictedMs));
        Assert.Equal(PowderCalibrationFit.ScoreBnp1(again, fit.Ba, 2 * ba0, 0.5), fit.Score);
    }

    [SampleFact]
    public void RunBnp1_Cancel_Aborted()
    {
        var load = Load006();
        var ba0 = GrtLoad.Parse(load).P.Ba;
        var f = Measured(load, new Bnp1Powder(Bnp1Base.Single, ba0));
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress(p => { if (p.Runs >= 3) cts.Cancel(); });
        var fit = PowderCalibrationFit.RunBnp1(Bnp1Base.Single, 2 * ba0, [f], S, progress, cts.Token);
        Assert.True(fit.Aborted);
        Assert.InRange(fit.Runs, 3, 4);
        Assert.True(fit.Ba > 0);
    }

    /// <summary>A score with a narrow deep dip and a wide shallow one. Golden-section over the whole range
    /// (the search before the grid) settles in the wide dip; the grid finds the deep one and the narrowing search ends on
    /// its bottom, in 25 + 19 runs over Kolbe's 16× bracket.</summary>
    [Fact]
    public void GridThenGolden_TwoDips_FindsTheLowerOne()
    {
        static double F(double x) => Math.Min(0.5 * (x - 0.7) * (x - 0.7) + 0.05, 20 * (x - 0.1) * (x - 0.1));
        Assert.InRange(PowderCalibrationFit.GridThenGolden(F, 0, 1, 2), 0.69, 0.71);   // whole-range golden only: the wrong dip
        Assert.InRange(PowderCalibrationFit.GridThenGolden(F, 0, 1, PowderCalibrationFit.Bnp1GridPoints), 0.099, 0.101);

        int runs = 0;
        PowderCalibrationFit.GridThenGolden(x => { runs++; return F(x); }, Math.Log(0.25), Math.Log(4), PowderCalibrationFit.Bnp1GridPoints);
        Assert.Equal(44, runs);
    }

    /// <summary>The fit starting far below a Ba whose speeds were measured still finds it (the grid
    /// covers start × 0.25 to × 4).</summary>
    [SampleFact]
    public void RunBnp1_StartAtTheBracketsEdge_StillRecoversBa()
    {
        var load = Load006();
        var ba0 = GrtLoad.Parse(load).P.Ba;
        var f = Measured(load, new Bnp1Powder(Bnp1Base.Single, ba0));
        var fit = PowderCalibrationFit.RunBnp1(Bnp1Base.Single, ba0 / 3.5, [f], S, null, default);
        Assert.InRange(fit.Ba / ba0, 0.995, 1.005);
        Assert.Equal(44, fit.Runs);
    }

    /// <summary>Kolbe's fit takes chronograph speeds back to the muzzle exactly as OBT Auto Fit does,
    /// with the load's G1 BC, else its G7; as measured with no distance or no BC.</summary>
    [SampleFact]
    public void AtMuzzle_MatchesObtAutoFit()
    {
        var measured = Measured(Load006(), new Bnp1Powder(Bnp1Base.Single, GrtLoad.Parse(Load006()).P.Ba));
        foreach (var (g1, g7) in new[] { (0.5, 0.0), (0.0, 0.25) })
        {
            var doc = new LoadDocument(new XDocument(measured.Load));
            doc.SetNumber("projectile", "g1bc", g1);
            doc.SetNumber("projectile", "g7bc", g7);
            var f = PowderCalibration.Of("test.grtload", doc.Snapshot());
            var obt = ObtAutoFit.Strings(f.Load, 15, g1, g7);
            var moved = PowderCalibration.AtMuzzle(f, 15);
            Assert.Equal(obt.Select(s => s.MuzzleMs), moved.Charges.OrderBy(c => c.ChargeKg).Select(c => c.VelocityMs));
            Assert.All(moved.Charges.Zip(f.Charges), p => Assert.True(p.First.VelocityMs > p.Second.VelocityMs));
            Assert.Same(f, PowderCalibration.AtMuzzle(f, null));   // no chronograph distance: as today
            Assert.Same(f, PowderCalibration.AtMuzzle(f, 0));
            Assert.True(PowderCalibration.HasBc(f.Load));
        }
        var none = new LoadDocument(new XDocument(measured.Load));
        none.SetNumber("projectile", "g1bc", 0);
        none.SetNumber("projectile", "g7bc", 0);
        var noBc = PowderCalibration.Of("test.grtload", none.Snapshot());
        Assert.Same(noBc, PowderCalibration.AtMuzzle(noBc, 15));   // no BC: as measured
        Assert.False(PowderCalibration.HasBc(noBc.Load));
    }

    sealed class SyncProgress(Action<FitProgress> a) : IProgress<FitProgress>
    {
        public void Report(FitProgress value) => a(value);
    }

    [Fact]
    public void Warnings_CaseNotFull_Below09()
    {
        Assert.Contains("Warn_CaseNotFull", PowderCalibration.DataRuleWarnings(Row(), 0.89));
        Assert.DoesNotContain("Warn_CaseNotFull", PowderCalibration.DataRuleWarnings(Row(), 0.9));
        Assert.Empty(PowderCalibration.DataRuleWarnings(Row(), 1.0));
    }

    [Fact]
    public void Warnings_PressureOutside40To60kpsi()
    {
        Assert.Contains("Warn_PressureFar", PowderCalibration.DataRuleWarnings(Row(bar: 2700), 1));   // 39.2 kpsi
        Assert.Contains("Warn_PressureFar", PowderCalibration.DataRuleWarnings(Row(bar: 4200), 1));   // 60.9 kpsi
        Assert.DoesNotContain("Warn_PressureFar", PowderCalibration.DataRuleWarnings(Row(bar: 2800), 1));
        Assert.DoesNotContain("Warn_PressureFar", PowderCalibration.DataRuleWarnings(Row(bar: 4100), 1));
    }

    [Fact]
    public void Warnings_NotAllBurnt()
    {
        Assert.Contains("Warn_NotAllBurnt", PowderCalibration.DataRuleWarnings(Row(burn: 97), 1));
        Assert.Contains("Warn_NotAllBurnt", PowderCalibration.DataRuleWarnings(Row(burn: 99.5), 1));
        Assert.DoesNotContain("Warn_NotAllBurnt", PowderCalibration.DataRuleWarnings(Row(burn: 99.95), 1));
        Assert.DoesNotContain("Warn_NotAllBurnt", PowderCalibration.DataRuleWarnings(Row(burn: 100), 1));
    }

    [SampleFact]
    public void Warnings_DoNotDropTheLoad()
    {
        var load = Load006();
        var ba0 = GrtLoad.Parse(load).P.Ba;
        var f = Measured(load, new Bnp1Powder(Bnp1Base.Single, ba0));
        var r = PowderCalibration.Compute(PowderModel.From(load), [f], S, new Bnp1Powder(Bnp1Base.Single, ba0 * 3));
        Assert.Equal(3, r.Rows.Count);
        Assert.All(r.Rows, row => Assert.NotNull(row.LoadRatio));
        Assert.NotNull(r.Vmax);
        Assert.Equal(3, r.Vmax!.Count);   // a row with warnings still counts
        Assert.Contains(r.Rows, row => PowderCalibration.DataRuleWarnings(row, row.LoadRatio!.Value).Count > 0);
    }

    [SampleFact]
    public void GrtPath_Unchanged()
    {
        var load = Load006();
        var f = PowderCalibration.Of("t.grtload", AddMeasure(load));
        var m = PowderModel.From(load);
        var a = PowderCalibration.Compute(m, [f], S);
        var row = Assert.Single(a.Rows);
        // GRT's own number for load 006 at its charge, recorded before the BNP1 change
        Assert.Equal(889.928354402565, row.PredictedMs!.Value, 6);
        var expected = row.VmaxDev!.Value * row.VmaxDev.Value + (row.PmaxDev is { } p ? 0.5 * p * p : 0);
        Assert.Equal(expected, PowderCalibrationFit.Score(a, m, m, 0.5), 15);   // no prior at the start model
    }

    static XDocument AddMeasure(XDocument load)
    {
        var copy = new XDocument(load);
        copy.Descendants("appendix").Single().Add(new XElement("measurement", new XAttribute("index", 5),
            new XElement("charge", new XAttribute("name", "C1"),
                new XAttribute("value", GrtLoad.Parse(load).P.mc.ToString("R", CultureInfo.InvariantCulture)),
                new XElement("shot", new XAttribute("name", "S"), new XAttribute("velocity", "800"), new XAttribute("pressure", "0")))));
        return copy;
    }
}
