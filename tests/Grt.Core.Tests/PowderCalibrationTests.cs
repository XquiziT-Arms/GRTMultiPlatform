// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Powder calibration: measured charges against the model powder.</summary>
public class PowderCalibrationTests
{
    static readonly Settings S = new() { HalfNodes = true };

    static XDocument Load006() => XDocument.Load(Repo.Load("006 "));

    /// <summary>Test loads: sample load 006 with one Measurement tab of the given charges, each with one shot whose
    /// velocity and pressure come from <paramref name="measured"/>.</summary>
    static class TestLoads
    {
        public static XDocument WithMeasured(XDocument load, IEnumerable<double> chargesKg,
            Func<double, (double v, double? p)> measured)
        {
            var copy = new XDocument(load);
            var tab = new XElement("measurement", new XAttribute("index", 5), new XAttribute("title", "Measurement"));
            int i = 0;
            foreach (var kg in chargesKg)
            {
                var (v, p) = measured(kg);
                tab.Add(new XElement("charge", new XAttribute("name", $"C{++i}"),
                    new XAttribute("value", kg.ToString("R", CultureInfo.InvariantCulture)),
                    new XElement("shot", new XAttribute("name", "Shot #1"),
                        new XAttribute("velocity", v.ToString("R", CultureInfo.InvariantCulture)),
                        new XAttribute("pressure", (p ?? 0).ToString("R", CultureInfo.InvariantCulture)))));
            }
            copy.Descendants("appendix").Single().Add(tab);
            return copy;
        }
    }

    static double Mc(XDocument load) => GrtLoad.Parse(load).P.mc;

    static double[] Charges(XDocument load) { var mc = Mc(load); return [mc * 0.97, mc, mc * 1.02]; }

    static CalibrationFile File(XDocument load) => PowderCalibration.Of("test.grtload", load);

    [SampleFact]
    public void Offsets_AreZero_WhenMeasuredEqualsPredicted()
    {
        var load = Load006();
        var model = PowderModel.From(load);
        var f = File(TestLoads.WithMeasured(load, Charges(load), kg =>
        {
            var r = LadderDriver.RunAt(load, S, kg);
            return (r.MuzzleVelocity, r.MaxPressure);
        }));
        var res = PowderCalibration.Compute(model, [f], S);
        Assert.Equal(3, res.Rows.Count);
        Assert.All(res.Rows, r => Assert.Equal(0, r.VmaxDev!.Value, 9));
        Assert.All(res.Rows, r => Assert.Equal(0, r.PmaxDev!.Value, 9));
        Assert.Equal(0, res.Vmax!.Average, 9);
        Assert.Equal(3, res.Vmax.Count);
    }

    [SampleFact]
    public void VmaxDev_IsOneMinusMeasuredOverPredicted()
    {
        var load = Load006();
        var f = File(TestLoads.WithMeasured(load, Charges(load),
            kg => (0.96 * LadderDriver.RunAt(load, S, kg).MuzzleVelocity, null)));
        var res = PowderCalibration.Compute(PowderModel.From(load), [f], S);
        Assert.All(res.Rows, r => Assert.Equal(0.04, r.VmaxDev!.Value, 9));
        Assert.All(res.Rows, r => Assert.Equal(0.96 * r.PredictedMs!.Value, r.MeasuredMs, 9));
        Assert.Equal(0, res.Vmax!.Sd, 9);
        Assert.Null(res.Pmax);
    }

    [SampleFact]
    public void PmaxStats_CountOnlyChargesWithPressure()
    {
        var load = Load006();
        var ch = Charges(load);
        var f = File(TestLoads.WithMeasured(load, ch, kg =>
        {
            var r = LadderDriver.RunAt(load, S, kg);
            return (r.MuzzleVelocity, kg == ch[2] ? null : 1.05 * r.MaxPressure);
        }));
        var res = PowderCalibration.Compute(PowderModel.From(load), [f], S);
        Assert.Equal(2, res.Pmax!.Count);
        Assert.Equal(1 - 1.05, res.Pmax.Average, 9);
        Assert.Null(res.Rows[2].PmaxDev);
        Assert.Null(res.Rows[2].MeasuredBar);
        Assert.NotNull(res.Rows[2].PredictedBar);
        Assert.True(res.Rows[0].PercentOfMax > 0);
        Assert.True(res.Rows[0].BurnPercent is > 0 and <= 100);
    }

    [SampleFact]
    public void FailedRun_IsListedAndLeftOutOfStats()
    {
        var load = Load006();
        var mc = Mc(load);
        var f = File(TestLoads.WithMeasured(load, [mc, 0.5], _ => (800, null)));
        var res = PowderCalibration.Compute(PowderModel.From(load), [f], S);
        Assert.Equal(2, res.Rows.Count);
        Assert.False(res.Rows[0].Failed);
        Assert.True(res.Rows[1].Failed);
        Assert.Null(res.Rows[1].VmaxDev);
        Assert.Equal(1, res.Vmax!.Count);
    }

    [SampleFact]
    public void ApplyTo_KeepsTheLoadsChargeAndLadder()
    {
        var target = Load006();
        var model = PowderModel.From(target).With("Ba", 0.5).With("a0", 1.25).With("z1", 0.4).With("z2", 0.8)
            .With("mc", 9).With("laddercnt", 2).With("laddermc", 1);
        var applied = model.ApplyTo(target);
        var before = GrtLoad.Parse(target).P;
        var after = GrtLoad.Parse(applied).P;
        Assert.Equal(before.mc, after.mc);
        Assert.Equal(before.laddercnt, after.laddercnt);
        Assert.Equal(before.laddermc, after.laddermc);
        Assert.Equal(0.5, after.Ba);
        Assert.Equal(1.25, after.a0);
        Assert.Equal(0.4, after.z1);
        Assert.Equal(0.8, after.z2);
        Assert.Equal(0.5, model.Get("Ba"));
        Assert.Equal(PowderModel.From(target).Get("Ba"), PowderModel.From(target).Get("Ba"));
        Assert.NotEqual(0.5, PowderModel.From(target).Get("Ba"));   // the target itself is unchanged
    }

    /// <summary>Apply to load files put the model load's custom ladder steps (the &lt;laddersteps&gt;
    /// element inside &lt;propellant&gt) into the target, or zeros when the model load had fewer.</summary>
    [SampleFact]
    public void ApplyTo_KeepsTheLoadsCustomLadderSteps()
    {
        static XElement Steps(params double[] grams) => new("laddersteps", grams.Select(g => new XElement("var",
            new XAttribute("name", "mcstep"), new XAttribute("value", g.ToString("R", CultureInfo.InvariantCulture)),
            new XAttribute("unit", "g"), new XAttribute("type", "decimal"), new XAttribute("descr", ""))));
        static XDocument Plain() { var d = Load006(); d.Descendants("laddersteps").Remove(); return d; }
        var target = Plain();
        var own = Enumerable.Repeat(0.0194, 9).ToArray();   // 0.30 grain each
        target.Descendants("propellant").Single().Add(Steps(own));
        var source = Plain();
        source.Descendants("propellant").Single().Add(Steps(0.0648, 0.0583, 0.1296, 0.1296, 0.0324));
        var model = PowderModel.From(source).With("Ba", 0.5);

        var applied = model.ApplyTo(target);
        Assert.Equal(GrtLoad.LadderSteps(target), GrtLoad.LadderSteps(applied));
        Assert.Single(applied.Descendants("laddersteps"));
        Assert.Equal(0.5, GrtLoad.Parse(applied).P.Ba);

        // a target on "Automatically" (no saved steps) stays on it
        var plain = model.ApplyTo(Plain());
        Assert.Empty(plain.Descendants("laddersteps"));
        Assert.Empty(GrtLoad.LadderSteps(plain)!);
    }

    [SampleFact]
    public void Compute_RunsEachFileAtItsOwnTemperature()
    {
        var load = Load006();
        var hot = PowderModel.From(load).With("pt", PowderModel.From(load).Get("pt") + 30);
        var file = File(TestLoads.WithMeasured(load, Charges(load), _ => (800, null)));
        var asIs = PowderCalibration.Compute(PowderModel.From(load), [file], new Settings());
        var r = PowderCalibration.Compute(hot, [file], new Settings());
        Assert.Equal(asIs.Rows.Select(x => x.PredictedMs), r.Rows.Select(x => x.PredictedMs));
    }

    static XDocument WithPrimer(XDocument load, string? primer)
    {
        var copy = new XDocument(load);
        var prop = copy.Descendants("propellant").First();
        prop.Elements("input").Where(e => (string?)e.Attribute("name") is "primer" or "brass").Remove();
        if (primer != null)
            foreach (var n in new[] { "primer", "brass" })
                prop.Add(new XElement("input", new XAttribute("name", n), new XAttribute("value", Uri.EscapeDataString(primer + " " + n)),
                    new XAttribute("unit", ""), new XAttribute("type", "text"), new XAttribute("descr", "")));
        return copy;
    }

    [SampleFact]
    public void ApplyTo_KeepsTheLoadsPrimerAndBrass()
    {
        var model = PowderModel.From(WithPrimer(Load006(), "Fed 210M"));
        var applied = model.ApplyTo(WithPrimer(Load006(), "CCI BR2"));
        Assert.Equal("CCI BR2 primer", PowderModel.From(applied).Text("primer"));
        Assert.Equal("CCI BR2 brass", PowderModel.From(applied).Text("brass"));
        var none = model.ApplyTo(WithPrimer(Load006(), null));
        Assert.Equal("", PowderModel.From(none).Text("primer"));
        Assert.Equal("", PowderModel.From(none).Text("brass"));
    }

    [Fact]
    public void Read_GroupsByPowderKey_CaseInsensitive()
    {
        Assert.Equal(new PowderName("Hodgdon", "h4350"), new PowderName(" hodgdon", "H4350 "));
        Assert.Equal(new PowderName("Hodgdon", "h4350").GetHashCode(), new PowderName("hodgdon", "H4350").GetHashCode());
        Assert.NotEqual(new PowderName("Hodgdon", "H4350"), new PowderName("Hodgdon", "H4831"));
        Assert.Equal("Hodgdon H4350", new PowderName("Hodgdon", "H4350").ToString());
    }

    [SampleFact]
    public void Read_FileWithoutUsableCharge_Throws()
    {
        var dir = Directory.CreateTempSubdirectory("gmp-cal-");
        try
        {
            var path = Path.Combine(dir.FullName, "none.grtload");
            Load006().Save(path);
            Assert.Throws<InvalidDataException>(() => PowderCalibration.Read(path));
            var bad = Path.Combine(dir.FullName, "bad.grtload");
            System.IO.File.WriteAllText(bad, "not xml");
            Assert.Throws<InvalidDataException>(() => PowderCalibration.Read(bad));
            var good = Path.Combine(dir.FullName, "good.grtload");
            var load = Load006();
            TestLoads.WithMeasured(load, [Mc(load)], _ => (800, 3000)).Save(good);
            var f = PowderCalibration.Read(good);
            Assert.Equal(new PowderName("Hodgdon", "H4831"), f.Powder);
            var c = Assert.Single(f.Charges);
            Assert.Equal(800, c.VelocityMs);
            Assert.Equal(3000, c.PressureBar);
        }
        finally { dir.Delete(true); }
    }

    [SampleFact]
    public void Compute_Cancelled_Throws()
    {
        var load = Load006();
        var f = File(TestLoads.WithMeasured(load, Charges(load), _ => (800, null)));
        Assert.ThrowsAny<OperationCanceledException>(() =>
            PowderCalibration.Compute(PowderModel.From(load), [f], S, new CancellationToken(true)));
    }

    // Pc outside smokeless powders' 1500-1700 kg/m³ is a warning; black powder (a guess from its
    // Qex or name) is left alone, as the fit's 500-2500 bound is wide for it.
    [SampleFact]
    public void PcOutsideSmokeless_WarnsSmokelessOnly()
    {
        var m = PowderModel.From(Load006());
        Assert.False(PowderCalibration.LooksLikeBlackPowder(m));
        Assert.False(PowderCalibration.PcOutsideSmokeless(m.With("pc", 1600)));
        Assert.False(PowderCalibration.PcOutsideSmokeless(m.With("pc", 1500)));
        Assert.False(PowderCalibration.PcOutsideSmokeless(m.With("pc", 1700)));
        Assert.True(PowderCalibration.PcOutsideSmokeless(m.With("pc", 1450)));
        Assert.True(PowderCalibration.PcOutsideSmokeless(m.With("pc", 1983)));
        Assert.False(PowderCalibration.PcOutsideSmokeless(m.With("pc", 1983).With("Qex", 2900)));   // black powder's heat
        var load = Load006();
        load.Descendants("propellant").Single().Elements("input").Single(e => (string?)e.Attribute("name") == "pname")
            .SetAttributeValue("value", "Swiss Black Powder No. 4");
        Assert.True(PowderCalibration.LooksLikeBlackPowder(PowderModel.From(load)));
        Assert.False(PowderCalibration.PcOutsideSmokeless(PowderModel.From(load).With("pc", 1900)));
    }

    [SampleFact]
    public void HasPressure_OnlyAMeasuredPressureOnATickedRow()
    {
        var load = Load006();
        var speeds = PowderCalibration.Compute(PowderModel.From(load), [File(TestLoads.WithMeasured(load, Charges(load), _ => (800, null)))], S);
        Assert.False(PowderCalibration.HasPressure(speeds));
        var one = PowderCalibration.Compute(PowderModel.From(load),
            [File(TestLoads.WithMeasured(load, Charges(load), kg => (800, kg == Charges(load)[0] ? 3000 : null)))], S);
        Assert.True(PowderCalibration.HasPressure(one));
        Assert.False(PowderCalibration.HasPressure(one with { Rows = [.. one.Rows.Select((r, i) => i == 0 ? r with { Off = true } : r)] }));
    }

    [SampleFact]
    public void ChargeInTwoTabs_CountsOnce()
    {
        // Trace charges copied into a chronograph tab with the trace tab kept were counted twice.
        var load = TestLoads.WithMeasured(Load006(), [0.0025, 0.0026, 0.0027], kg => (800 + kg * 1e4, 3000));
        var first = load.Descendants("measurement").Single();
        var copy = new XElement(first);   // the same charges under other names, shown expanded: still the same charges
        copy.SetAttributeValue("index", 6);
        foreach (var c in copy.Elements("charge"))
        {
            c.SetAttributeValue("name", "copy of " + (string?)c.Attribute("name"));
            c.SetAttributeValue("expanded", "true");
        }
        var other = new XElement(first);   // one velocity 0.01 m/s off: another measurement
        other.SetAttributeValue("index", 7);
        other.Elements("charge").Skip(1).Remove();
        var shot = other.Descendants("shot").Single();
        shot.SetAttributeValue("velocity", ((double)shot.Attribute("velocity")! + 0.01).ToString("R", CultureInfo.InvariantCulture));
        first.Parent!.Add(copy, other);

        var f = File(load);
        Assert.Equal(3, f.Duplicates);
        Assert.Equal(["C1", "C2", "C3", "C1"], f.Charges.Select(c => c.Name));
        Assert.Equal(0, File(TestLoads.WithMeasured(Load006(), [0.0025, 0.0026], kg => (800, null))).Duplicates);
    }
}
