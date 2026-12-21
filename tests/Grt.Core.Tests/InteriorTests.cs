// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Reflection;
using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

public class InteriorTests
{
    static readonly Bnp1Powder Powder = new(Bnp1Base.Single, 1.0e-8);
    static XDocument Load(string prefix = "006 ") => XDocument.Load(Repo.Load(prefix));
    static Settings Bnp1(Func<XDocument, Bnp1Powder?>? resolver) => new() { Model = InteriorModel.Bnp1, Bnp1Powder = resolver };

    static void AssertSame(Result a, Result b)
    {
        Assert.Equal(a.Points.Count, b.Points.Count);
        foreach (var f in typeof(Result).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (f.Name == nameof(Result.Points)) continue;
            if (f.Name == nameof(Result.Leakage)) { Assert.Equal(a.Leakage.Count, b.Leakage.Count); continue; }
            Assert.True(Equals(f.GetValue(a), f.GetValue(b)), f.Name);
        }
    }

    [SampleTheory]
    [InlineData("000 30-06")]
    [InlineData("001 ")]
    [InlineData("006 ")]
    public void GrtModel_SameAsSolverRun(string prefix)
    {
        var settings = new Settings { HalfNodes = true };
        var (w, p) = GrtLoad.Parse(Load(prefix));
        var s = new Solver(w, p, settings);
        s.ComputeMain();
        AssertSame(s.R, Interior.Run(Load(prefix), settings));
    }

    /// <summary>A cancelled powder lookup stops the run; any other failing lookup is still an unknown powder.</summary>
    [SampleFact]
    public void Bnp1Model_ACancelledLookupStops_AFailedOneIsAnUnknownPowder()
    {
        Assert.Throws<OperationCanceledException>(() => Interior.Run(Load(), Bnp1(_ => throw new OperationCanceledException())));
        Assert.True(Interior.Run(Load(), Bnp1(_ => throw new IOException("disk"))).invalidPropellant);
    }

    [SampleFact]
    public void GrtModel_AdjustApplied()
    {
        var settings = new Settings();
        var (w, p) = GrtLoad.Parse(Load());
        p.mc *= 0.9;
        var s = new Solver(w, p, settings);
        s.ComputeMain();
        AssertSame(s.R, Interior.Run(Load(), settings, q => q.mc *= 0.9));
    }

    [SampleFact]
    public void Bnp1Model_UsesResolver()
    {
        var doc = Load();
        int calls = 0;
        XDocument? seen = null;
        var settings = Bnp1(d => { calls++; seen = d; return Powder; });
        var r = Interior.Run(doc, settings);
        Assert.Equal(1, calls);
        Assert.Same(doc, seen);
        Assert.False(r.invalidPropellant);
        Assert.NotEqual(Interior.Run(doc, new Settings()).MaxPressure, r.MaxPressure);
    }

    /// <summary>BNP1 options 2: Settings.Bnp1HeatLoss reaches the BNP1 solver (1, the default, is P-Max's model).</summary>
    [SampleFact]
    public void Bnp1Model_PassesTheHeatLossFactor()
    {
        var (w, p) = GrtLoad.Parse(Load());
        var powder = new Bnp1Powder(Bnp1Model.DefaultBase(p.Qex), p.Ba);
        var settings = Bnp1(_ => powder);
        var full = Interior.Run(Load(), settings);
        var none = Interior.Run(Load(), settings with { Bnp1HeatLoss = 0 });
        var direct = new Bnp1Solver(w, p, powder, new Bnp1Options(HeatLoss: 0));
        direct.ComputeMain();
        Assert.Equal(direct.R.MaxPressure, none.MaxPressure);
        Assert.Equal(direct.R.MuzzleVelocity, none.MuzzleVelocity);
        Assert.True(none.MuzzleVelocity > full.MuzzleVelocity);
        Assert.Equal(full.MaxPressure, Interior.Run(Load(), settings with { Bnp1HeatLoss = 1 }).MaxPressure);
    }

    /// <summary>Settings.Bnp1Covolume reaches the BNP1 solver (true, the default, is P-Max's Noble-Abel covolume; false is
    /// the ideal-gas baseline η = 1/ρ); Gordon's model ignores it.</summary>
    [SampleFact]
    public void Bnp1Model_PassesTheCovolume_GrtModelIgnoresIt()
    {
        var (w, p) = GrtLoad.Parse(Load());
        var powder = new Bnp1Powder(Bnp1Model.DefaultBase(p.Qex), p.Ba);
        var settings = Bnp1(_ => powder);
        var on = Interior.Run(Load(), settings);
        var off = Interior.Run(Load(), settings with { Bnp1Covolume = false });
        var direct = new Bnp1Solver(w, p, powder, new Bnp1Options(Covolume: false));
        direct.ComputeMain();
        Assert.Equal(direct.R.MaxPressure, off.MaxPressure);
        Assert.Equal(direct.R.MuzzleVelocity, off.MuzzleVelocity);
        Assert.NotEqual(on.MaxPressure, off.MaxPressure);
        Assert.True(off.MaxPressure < on.MaxPressure);   // more free volume for the gas: lower pressure
        var onDirect = new Bnp1Solver(w, p, powder, new Bnp1Options());
        onDirect.ComputeMain();
        Assert.Equal(onDirect.R.MaxPressure, on.MaxPressure);
        Assert.Equal(onDirect.R.MuzzleVelocity, on.MuzzleVelocity);
        var grt = Interior.Run(Load(), new Settings());
        var grtOff = Interior.Run(Load(), new Settings { Bnp1Covolume = false });
        Assert.Equal(grt.MaxPressure, grtOff.MaxPressure);
        Assert.Equal(grt.MuzzleVelocity, grtOff.MuzzleVelocity);
    }

    [SampleFact]
    public void Bnp1Model_NoResolver_Invalid()
    {
        var r = Interior.Run(Load(), Bnp1(null));
        Assert.True(r.invalidPropellant);
    }

    [SampleFact]
    public void Bnp1Model_ResolverReturnsNull_Invalid()
    {
        var r = Interior.Run(Load(), Bnp1(_ => null));
        Assert.True(r.invalidPropellant);
    }

    [SampleFact]
    public void Bnp1Model_ResolverThrows_Invalid()
    {
        var r = Interior.Run(Load(), Bnp1(_ => throw new InvalidOperationException("boom")));
        Assert.True(r.invalidPropellant);
    }

    [SampleFact]
    public void LadderRunAt_FollowsModel()
    {
        var doc = Load();
        var settings = Bnp1(_ => Powder);
        double charge = GrtLoad.Parse(doc).P.mc * 0.9;
        var got = LadderDriver.RunAt(doc, settings, charge);
        var want = Interior.Run(doc, settings, p => { p.mc = charge; p.laddercnt = 1; p.laddermc = 0; });
        AssertSame(want, got);
        Assert.NotEqual(LadderDriver.RunAt(doc, new Settings(), charge).MaxPressure, got.MaxPressure);
    }

    [SampleFact]
    public void ModelLabel_EmptyForGrt_NamedForBnp1_NamesSeededBa()
    {
        Assert.Equal("", Interior.Run(Load(), new Settings()).ModelLabel);
        Assert.Equal("BNP1 model", Interior.Run(Load(), Bnp1(_ => Powder)).ModelLabel);
        Assert.Equal("BNP1 model, Ba seeded from GRT", Interior.Run(Load(), Bnp1(_ => Powder with { Seeded = true })).ModelLabel);
        Assert.Equal("BNP1 model", Interior.Run(Load(), Bnp1(null)).ModelLabel);   // unknown powder is still a BNP1 result
    }

    /// <summary>Load 006 (Hodgdon H4831, book vivacity 45.5) with its propellant's <paramref name="name"/> set.</summary>
    static XDocument WithPropellant(string name, string value)
    {
        var doc = Load();
        doc.Descendants("propellant").Elements("input").Single(e => (string?)e.Attribute("name") == name)
            .SetAttributeValue("value", value);
        return doc;
    }

    static XDocument NotInBook(string ba)
    {
        var doc = WithPropellant("pname", "Not In The Book");
        doc.Descendants("propellant").Elements("input").Single(e => (string?)e.Attribute("name") == "Ba")
            .SetAttributeValue("value", ba);
        return doc;
    }

    static Bnp1Powder Vivacity(double v) => new(Bnp1Base.Single, v * Bnp1Book.BaPerVivacity);

    [SampleFact]
    public void Bnp1Model_FasterThan125_RunsWithTheWarning()
    {
        var r = Interior.Run(NotInBook("1.3"), Bnp1(_ => Vivacity(130)));
        Assert.True(r.Bnp1FastPowder);
        Assert.False(r.invalidPropellant);
        Assert.True(r.MuzzleVelocity > 0);
        Assert.Equal("BNP1 model", r.ModelLabel);
    }

    [SampleFact]
    public void Bnp1Model_At125OrSlower_NoWarning()
    {
        Assert.False(Interior.Run(NotInBook("1.3"), Bnp1(_ => Vivacity(125))).Bnp1FastPowder);
        Assert.False(Interior.Run(NotInBook("1.3"), Bnp1(_ => Vivacity(45.5))).Bnp1FastPowder);
    }

    [SampleFact]
    public void Bnp1Model_GoesByTheBaItRanWith_NotTheLoadsGrtBa()
    {
        // A calibrated or book Ba over 125 warns on a load whose GRT Ba is slow, and the other way round.
        Assert.True(Interior.Run(WithPropellant("Ba", "0.4"), Bnp1(_ => Vivacity(126))).Bnp1FastPowder);
        Assert.False(Interior.Run(WithPropellant("Ba", "1.5"), Bnp1(_ => Vivacity(45.5))).Bnp1FastPowder);
    }

    [SampleFact]
    public void GrtModel_FastPowder_NoWarning()
    {
        var r = Interior.Run(NotInBook("1.3"), new Settings());
        Assert.False(r.Bnp1FastPowder);
        Assert.False(r.invalidPropellant);
    }

    [SampleFact]
    public void RunBoth_FastPowder_GrtSideStillRuns()
    {
        var (bnp1, grt) = Interior.RunBoth(NotInBook("1.3"), Bnp1(_ => Vivacity(130)));
        Assert.True(bnp1.Bnp1FastPowder);
        Assert.False(grt.Bnp1FastPowder);
        Assert.True(grt.MuzzleVelocity > 0);
    }

    [SampleFact]
    public void RunBoth_GrtPartEqualsGrtRun()
    {
        var doc = Load();
        var settings = Bnp1(_ => Powder);
        var (bnp1, grt) = Interior.RunBoth(doc, settings);
        AssertSame(Interior.Run(doc, new Settings()), grt);
        AssertSame(Interior.Run(doc, settings), bnp1);
        Assert.Equal("", grt.ModelLabel);
        Assert.Equal("BNP1 model", bnp1.ModelLabel);
    }
}
