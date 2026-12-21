// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>OBT Auto Fit: start from the original powder, the user picks the charge range (the tool
/// suggests the straight part), Chrono vs Sim before and after, saved as "Name (fitted date)".</summary>
public class ObtAutoFitTests
{
    static readonly Settings S = new() { HalfNodes = true };
    static readonly IReadOnlySet<int> None = new HashSet<int>();

    [Theory]
    [InlineData("N550", "N550")]
    [InlineData("N550 (fitted 2026-12-02)", "N550")]
    [InlineData("N550 (calibrated 2026-11-01) Copy2", "N550")]
    [InlineData("N550 (calibrated 2026-11-01) (fitted 2026-12-02)", "N550")]
    [InlineData("Varget (fitted)", "Varget (fitted)")]
    public void BaseName_TakesOffDates(string name, string expected) => Assert.Equal(expected, ObtAutoFit.BaseName(name));

    [Fact]
    public void FittedName_ReplacesOldDate() =>
        Assert.Equal("N550 (fitted 2026-12-02)", ObtAutoFit.FittedName("N550 (fitted 2026-01-05) Copy1", new DateTime(2026, 12, 2)));

    static PowderRow Row(string maker, string name, bool user, string lot = "") =>
        new(null!, user, f => f switch { "mname" => maker, "pname" => name, "lotid" => lot, _ => "" });

    [Fact]
    public void FindOriginal_PrefersGordonsRow_ThenLot()
    {
        var rows = new[]
        {
            Row("Vihtavuori", "N550 (fitted 2026-11-01)", user: true),
            Row("Vihtavuori", "N550", user: true),
            Row("Vihtavuori", "N550", user: false, lot: "A"),
            Row("Vihtavuori", "N550", user: false, lot: "B"),
            Row("Vihtavuori", "N540", user: false),
        };
        var name = new PowderName("Vihtavuori", "N550 (fitted 2026-11-01)");
        Assert.Equal("A", ObtAutoFit.FindOriginal(name, rows)!.Get("lotid"));
        Assert.Equal("B", ObtAutoFit.FindOriginal(name, rows, "b")!.Get("lotid"));
        Assert.False(ObtAutoFit.FindOriginal(name, rows)!.User);
    }

    [Fact]
    public void FindOriginal_UserRow_WhenGordonsHasNone()
    {
        var rows = new[] { Row("Own", "Mix (fitted 2026-11-01)", true), Row("own", "MIX", true) };
        var hit = ObtAutoFit.FindOriginal(new PowderName("Own", "Mix (fitted 2026-11-01)"), rows);
        Assert.Equal("MIX", hit!.Get("pname"));
        Assert.Null(ObtAutoFit.FindOriginal(new PowderName("Own", "Other"), rows));
    }

    static AutoFitPoint P(double grains, double muzzle, double sim) =>
        new(new AutoFitString($"{grains}", grains * 6.479891e-5, muzzle, muzzle, null), sim);

    /// <summary>A tester's N550 shape: the sim is fast below a knee, then follows a straight line.</summary>
    static List<AutoFitPoint> Knee()
    {
        var p = new List<AutoFitPoint>();
        for (int i = 0; i < 10; i++)
        {
            double gr = 39.5 + i, v = 800 + 10 * i;
            double gap = i >= 3 ? 1.0 + 0.2 * (i - 3) : -15 + 4 * i;   // straight from the 4th string, fast before it
            p.Add(P(gr, v, v - gap));
        }
        return p;
    }

    [Fact]
    public void SuggestRange_SkipsTheBentLowEnd()
    {
        var r = ObtAutoFit.SuggestRange(Knee());
        Assert.Equal(Enumerable.Range(3, 7), r.OrderBy(i => i));
    }

    [Fact]
    public void SuggestRange_LeavesOutFailedRuns_AndTakesAllWhenFew()
    {
        var p = Knee();
        p[9] = p[9] with { SimMs = null };
        Assert.DoesNotContain(9, ObtAutoFit.SuggestRange(p));
        Assert.Equal([0, 1], ObtAutoFit.SuggestRange(p.Take(2).ToList()).OrderBy(i => i));
    }

    [Fact]
    public void Stats_CloseAndStraight()
    {
        var p = Knee();
        var straight = ObtAutoFit.Stats(p, Enumerable.Range(3, 7).ToHashSet());
        Assert.True(straight.Straight);
        Assert.True(straight.Close);              // largest gap 2.2 m/s, tolerance about 4.3
        Assert.Equal(7, straight.Used);
        var all = ObtAutoFit.Stats(p, Enumerable.Range(0, 10).ToHashSet());
        Assert.False(all.Straight);
        Assert.False(all.Close);
        Assert.Equal(-15, all.LargestGapMs!.Value, 6);
        var none = ObtAutoFit.Stats(p, None);
        Assert.Equal(0, none.Used);
        Assert.Null(none.AverageGapMs);
    }

    [Fact]
    public void LineMiss_ZeroOnALine() =>
        Assert.Equal(0, ObtAutoFit.LineMiss([(1, 2), (2, 4), (3, 6), (4, 8)]), 9);

    /// <summary>Load 006 with one Measurement tab: each charge "shot" with the speed <paramref name="model"/> gives.</summary>
    static XDocument Measured(PowderModel model, double[] chargesKg, Settings? settings = null)
    {
        var load = XDocument.Load(Repo.Load("006 "));
        var sim = model.ApplyTo(load);
        var tab = new XElement("measurement", new XAttribute("index", 5), new XAttribute("title", "Measurement"));
        int i = 0;
        foreach (var kg in chargesKg)
        {
            var r = LadderDriver.RunAt(sim, settings ?? S, kg);
            tab.Add(new XElement("charge", new XAttribute("name", $"C{++i}"),
                new XAttribute("value", kg.ToString("R", CultureInfo.InvariantCulture)),
                new XElement("shot", new XAttribute("name", "Shot #1"),
                    new XAttribute("velocity", r.MuzzleVelocity.ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("pressure", "0"))));
        }
        load.Descendants("appendix").Single().Add(tab);
        return load;
    }

    [SampleFact]
    public void Strings_InChargeOrder_WorkedBackToTheMuzzle()
    {
        var load = XDocument.Load(Repo.Load("006 "));
        var mc = GrtLoad.Parse(load).P.mc;
        var m = Measured(PowderModel.From(load), [mc * 1.02, mc * 0.97]);
        var at0 = ObtAutoFit.Strings(m, 0, 0.5, 0);
        Assert.True(at0[0].ChargeKg < at0[1].ChargeKg);
        Assert.Equal(at0[0].ChronoMs, at0[0].MuzzleMs);
        var at10 = ObtAutoFit.Strings(m, 10, 0.5, 0);
        Assert.True(at10[0].MuzzleMs > at10[0].ChronoMs);
        Assert.Throws<InvalidDataException>(() => ObtAutoFit.Strings(m, 10, 0, 0));
        Assert.Throws<InvalidDataException>(() => ObtAutoFit.Strings(load, 0, 0.5, 0));
    }

    [SampleFact(Timeout = 120000)]
    public void Fit_BringsTheGapsIn_FromAnOffPowder()
    {
        var load = XDocument.Load(Repo.Load("006 "));
        var truth = PowderModel.From(load);
        var mc = GrtLoad.Parse(load).P.mc;
        var m = Measured(truth, [mc * 0.95, mc * 0.98, mc, mc * 1.02]);
        var off = truth.With("Ba", truth.Get("Ba") * 1.08);
        var strings = ObtAutoFit.Strings(m, 0, 0, 0);
        var all = Enumerable.Range(0, strings.Count).ToHashSet();
        var ct = TestContext.Current.CancellationToken;
        var before = ObtAutoFit.Check(off, m, strings, all, S, ct);
        Assert.False(before.Close);
        var fit = ObtAutoFit.Fit(off, m, strings, all, S, null, ct);
        var after = ObtAutoFit.Check(fit.Model, m, strings, all, S, ct);
        Assert.True(after.Close, $"{after.LargestGapMs}");
        Assert.True(Math.Abs(after.LargestGapMs!.Value) < Math.Abs(before.LargestGapMs!.Value));
        Assert.NotEmpty(ObtAutoFit.Changes(off, fit.Model));
    }

    [Fact]
    public void Gordons_IsGordonsModel_WhateverTheLoadRunsIn() =>
        Assert.Equal(InteriorModel.Grt, ObtAutoFit.Gordons(new Settings { Model = InteriorModel.Bnp1 }).Model);

    [Fact]
    public void KolbeLineName_IsAutoFitAndTheDay() =>
        Assert.Equal("Auto Fit 2026-12-16", ObtAutoFit.KolbeLineName(new DateTime(2026, 12, 16)));

    /// <summary>Auto Fit fits Kolbe's model too. Strings "shot" with a Kolbe Ba; from a Ba 30 % off
    /// the fit comes back close, its base kept.</summary>
    [SampleFact(Timeout = 180000)]
    public void FitKolbe_FromAnOffBa_GetsClose()
    {
        var load = XDocument.Load(Repo.Load("006 "));
        var truth = PowderModel.From(load);
        var (mc, ba) = (GrtLoad.Parse(load).P.mc, GrtLoad.Parse(load).P.Ba);
        var start = new Bnp1Powder(Bnp1Base.Single, ba);
        var shot = start with { Ba = start.Ba * 1.3 };
        var m = Measured(truth, [mc * 0.95, mc, mc * 1.03], S with { Model = InteriorModel.Bnp1, Bnp1Powder = _ => shot });
        var strings = ObtAutoFit.Strings(m, 0, 0, 0);
        var all = Enumerable.Range(0, strings.Count).ToHashSet();
        var ct = TestContext.Current.CancellationToken;
        var before = ObtAutoFit.CheckKolbe(start, m, strings, all, S, ct);
        Assert.False(before.Close);
        var fit = ObtAutoFit.FitKolbe(start, m, strings, all, S, null, ct);
        Assert.False(fit.Aborted);
        var after = ObtAutoFit.CheckKolbe(start with { Ba = fit.Ba }, m, strings, all, S, ct);
        Assert.True(after.Close, $"{after.LargestGapMs}");
        Assert.Equal(shot.Ba, fit.Ba, shot.Ba * 0.02);
    }
}
