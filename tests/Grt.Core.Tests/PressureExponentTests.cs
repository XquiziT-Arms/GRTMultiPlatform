// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>The pressure exponent pn: burn rate ∝ p^pn; 1 or none is
/// Gordon's Reloading Tool.</summary>
public class PressureExponentTests
{
    static readonly Settings S = new() { HalfNodes = true };

    static XDocument Load006() => XDocument.Load(Repo.Load("006 "));

    static double Mc(XDocument load) => GrtLoad.Parse(load).P.mc;

    [SampleFact]
    public void One_IsGordons_AndAboveOne_SlowsTheLowPressureStart()
    {
        var load = Load006();
        var m = PowderModel.From(load);
        var mc = Mc(load);
        var none = LadderDriver.RunAt(m.ApplyTo(load), S, mc);
        var one = LadderDriver.RunAt(m.With("pn", 1).ApplyTo(load), S, mc);
        Assert.Equal(none.MuzzleVelocity, one.MuzzleVelocity);
        Assert.Equal(none.MaxPressure, one.MaxPressure);
        var slow = LadderDriver.RunAt(m.With("pn", 1.2).ApplyTo(load), S, mc);
        Assert.NotEqual(none.MuzzleVelocity, slow.MuzzleVelocity);
    }

    /// <summary>Largest one-step fall of the burnt fraction z over a shot.</summary>
    static double MaxZDrop(Result r)
    {
        double prev = 0, drop = 0;
        foreach (var p in r.Points) { drop = Math.Max(drop, prev - p.z); prev = Math.Max(prev, p.z); }
        return drop;
    }

    [SampleFact]
    public void AnyExponent_NeverUnburnsMoreThanGordons()
    {
        // At pn 1.2 z fell 0.8636 → 0.8429 after peak pressure on 012
        foreach (var id in new[] { "012 ", "006 " })
        {
            var load = XDocument.Load(Repo.Load(id));
            var m = PowderModel.From(load);
            var mc = Mc(load);
            double gordons = MaxZDrop(LadderDriver.RunAt(m.ApplyTo(load), S, mc));
            foreach (var pn in new[] { 0.8, 0.9, 1.1, 1.2, 1.5 })
            {
                var drop = MaxZDrop(LadderDriver.RunAt(m.With("pn", pn).ApplyTo(load), S, mc));
                Assert.True(drop <= Math.Max(gordons, 1e-4) * 1.5, $"{id}pn {pn}: z falls {drop} in one step (Gordon's {gordons})");
            }
        }
    }

    [SampleFact]
    public void NearOne_IsNearGordons()
    {
        var load = Load006();
        var m = PowderModel.From(load);
        var mc = Mc(load);
        var one = LadderDriver.RunAt(m.ApplyTo(load), S, mc);
        foreach (var pn in new[] { 0.999, 1.001 })
        {
            var near = LadderDriver.RunAt(m.With("pn", pn).ApplyTo(load), S, mc);
            Assert.InRange(near.MuzzleVelocity, one.MuzzleVelocity - 0.5, one.MuzzleVelocity + 0.5);
            Assert.InRange(near.MaxPressure, one.MaxPressure * 0.998, one.MaxPressure * 1.002);
        }
    }

    [SampleFact]
    public void Fit_FindsAKnownExponent_WhenUnlocked()
    {
        var load = Load006();
        var truth = PowderModel.From(load).With("pn", 1.15);
        var mc = Mc(load);
        var copy = new XDocument(load);
        var tab = new XElement("measurement", new XAttribute("index", 5), new XAttribute("title", "Measurement"));
        int i = 0;
        foreach (var kg in new[] { mc * 0.85, mc * 0.92, mc, mc * 1.04 })
        {
            var r = LadderDriver.RunAt(truth.ApplyTo(load), S, kg);
            tab.Add(new XElement("charge", new XAttribute("name", $"C{++i}"),
                new XAttribute("value", kg.ToString("R", CultureInfo.InvariantCulture)),
                new XElement("shot", new XAttribute("name", "Shot #1"),
                    new XAttribute("velocity", r.MuzzleVelocity.ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("pressure", r.MaxPressure.ToString("R", CultureInfo.InvariantCulture)))));
        }
        copy.Descendants("appendix").Single().Add(tab);
        var f = PowderCalibration.Of("test.grtload", copy);
        var start = PowderModel.From(load);
        // locked (the window's start): pn stays 1
        var kept = PowderCalibrationFit.Run(start, [f], S, new FitOptions(MaxRuns: 60), null, default);
        Assert.Equal(1, kept.Model.Get("pn"));
        var fit = PowderCalibrationFit.Run(start, [f], S, new FitOptions(MaxRuns: 600, Also: new HashSet<string> { "pn" }), null, default);
        Assert.InRange(fit.Model.Get("pn"), 1.05, 1.25);
        Assert.True(fit.Score < kept.Score, $"fit {fit.Score} not under the locked {kept.Score}");
    }
}
