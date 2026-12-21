// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Diagnostics;
using System.Xml.Linq;
using Xunit;

namespace Grt.Engine.Tests;

/// <summary>Hand-edited loads with values the UI would never allow: the solver must flag them as invalid
/// data, not run out of memory or show NaN as a valid result.</summary>
public sealed class BadInputTests
{
    static XDocument Load() =>
        XDocument.Load(Directory.GetFiles(Path.Combine(Reference.RepoRoot, "validation", "loads"), "000 6.5 CM*.grtload").Single());

    static Result Run(string section, string name, string value)
    {
        var doc = Load();
        var input = doc.Descendants(section).Elements("input")
            .Single(e => string.Equals((string?)e.Attribute("name"), name, StringComparison.OrdinalIgnoreCase));
        input.SetAttributeValue("value", value);
        return Run(doc);
    }

    static Result Run(XDocument doc)
    {
        var (w, p) = GrtLoad.Parse(doc);
        var s = new Solver(w, p, new Settings { HalfNodes = true });
        s.ComputeMain();
        return s.R;
    }

    /// <summary>GRT's inspector warning: guided seating depth under Dbul/3. The 6.5 CM load seats deep enough;
    /// seated 1 mm (a 6.7 mm bullet needs 2.24 mm) it warns.</summary>
    [SampleFact]
    public void ShallowSeating_WarnsGuidedSeatingDepthTooSmall()
    {
        Assert.False(Run(Load()).GuidedSeatingDepthTooSmall);
        Assert.True(Run("projectile", "gdepth", "1").GuidedSeatingDepthTooSmall);
    }

    [SampleFact]
    public void HugePowderTemperature_FinishesFlaggedInvalid()
    {
        var sw = Stopwatch.StartNew();
        var r = Run("propellant", "pt", "1000000");
        Assert.True(sw.Elapsed.TotalSeconds < 5, $"took {sw.Elapsed}");
        Assert.True(r.invalidData);
    }

    [SampleFact]
    public void NegativeShotStartPressure_IsInvalidNotNaN()
    {
        var r = Run("caliber", "ps", "-100");
        Assert.True(r.invalidData, $"v0 {r.MuzzleVelocity} flagged valid");
    }

    /// <summary>A powder without a density (pcd 0, a hand-edited row or file) has no load ratio. GRT shows an infinite
    /// one and "charge too high"; the reason is the powder, so that is the flag.</summary>
    [SampleTheory]
    [InlineData("0")]
    [InlineData("-1")]
    public void MissingPowderDensity_FlagsThePropellant_NotTheCharge(string pcd)
    {
        var r = Run("propellant", "pcd", pcd);
        Assert.True(r.invalidPropellant);
        Assert.True(r.invalidData);
        Assert.False(r.PropellantChargeTooHigh);
        Assert.True(double.IsFinite(r.LoadRatio));
    }

    /// <summary>No charge (mc 0, or below 0 as a ladder step could give) is invalid data. GRT computes it and shows
    /// numbers that look real; the load ratio is not negative.</summary>
    [SampleTheory]
    [InlineData("0")]
    [InlineData("-1")]
    public void NoCharge_IsInvalidData(string mc)
    {
        var r = Run("propellant", "mc", mc);
        Assert.True(r.invalidData);
        Assert.Empty(r.Points);
        Assert.False(r.LoadRatio < 0);
    }

    /// <summary>xe so the path past the case mouth is ~1e-8 m: one point, MuzzleTime 0.</summary>
    [SampleFact]
    public void OnePointRun_RecoilIsFinite()
    {
        var r = Run("gun", "xe", "40.50941");
        Assert.Single(r.Points);
        if (r.invalidData) return;
        Assert.True(double.IsFinite(r.RecoilAcceleration), $"RecoilAcceleration {r.RecoilAcceleration}");
        Assert.True(double.IsFinite(r.RecoilForce), $"RecoilForce {r.RecoilForce}");
    }

    static readonly string[] Sections = ["caliber", "gun", "projectile", "propellant"];
    static readonly string[] Garbage = ["0", "-1", "1e300", "-1e300", "1e-300", "abc", ""];

    /// <summary>Every load input set to each garbage value: the solver never throws, and a result it does not
    /// flag invalidData is finite.</summary>
    [SampleFact]
    public void GarbageInputs_NeverThrowNorNaN()
    {
        var failures = new List<string>();
        var inputs = Sections.Select(s => Load().Descendants(s).First())
            .SelectMany(s => s.Elements("input").Select(e => (Section: s.Name.LocalName, Name: (string?)e.Attribute("name") ?? "")))
            .Distinct().ToList();
        Assert.NotEmpty(inputs);
        foreach (var (section, name) in inputs)
            foreach (var value in Garbage)
            {
                var doc = Load();
                doc.Descendants(section).First().Elements("input")
                    .First(e => (string?)e.Attribute("name") == name).SetAttributeValue("value", value);
                Result r;
                try { r = Run(doc); }
                catch (Exception ex) { failures.Add($"{section}.{name}={value}: {ex.GetType().Name} {ex.Message}"); continue; }
                if (r.invalidData) continue;
                foreach (var (key, v) in new[] {
                    ("MaxPressure", r.MaxPressure), ("MuzzleVelocity", r.MuzzleVelocity), ("MuzzlePressure", r.MuzzlePressure),
                    ("MuzzleEnergy", r.MuzzleEnergy), ("MuzzleTime", r.MuzzleTime), ("Efficiency", r.Efficiency),
                    ("Ekin", r.Ekin), ("Eprop", r.Eprop), ("Pmax10Time", r.Pmax10Time), ("RecoilImpulse", r.RecoilImpulse),
                    ("RecoilEnergy", r.RecoilEnergy), ("RecoilAcceleration", r.RecoilAcceleration), ("RecoilForce", r.RecoilForce),
                    ("OptimalBarrelTime", r.OptimalBarrelTime), ("z", r.z) })
                    if (!double.IsFinite(v)) failures.Add($"{section}.{name}={value}: {key} {v}");
            }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }
}
