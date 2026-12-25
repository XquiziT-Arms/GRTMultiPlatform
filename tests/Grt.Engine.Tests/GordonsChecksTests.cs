// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Xunit;

namespace Grt.Engine.Tests;

/// <summary>GRT's result checks: a charge too small or too high gives no result (invalidData, no peak marked), and
/// its notes for the user on a valid result (steps 12 and 14).</summary>
public sealed class GordonsChecksTests
{
    static XDocument Load(string prefix = "000 6.5 CM") =>
        XDocument.Load(Directory.GetFiles(Path.Combine(Reference.RepoRoot, "validation", "loads"), prefix + "*.grtload").Single());

    static Result Run(XDocument doc)
    {
        var (w, p) = GrtLoad.Parse(doc);
        var s = new Solver(w, p, new Settings { HalfNodes = true });
        s.ComputeMain();
        return s.R;
    }

    /// <summary>The 6.5 CM load with its charge scaled to the given load ratio.</summary>
    static Result AtLoadRatio(double lv) => Scaled(lv / Run(Load()).LoadRatio);

    /// <summary>The 6.5 CM load with its charge times the given factor.</summary>
    static Result Scaled(double factor)
    {
        var doc = Load();
        var mc = doc.Descendants("propellant").Elements("input").Single(e => (string?)e.Attribute("name") == "mc");
        mc.SetAttributeValue("value", (double.Parse((string)mc.Attribute("value")!, System.Globalization.CultureInfo.InvariantCulture) * factor)
            .ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        return Run(doc);
    }

    [SampleFact]
    public void TheLoadAsShipped_IsValid_WithoutNotes()
    {
        var r = Run(Load());
        Assert.False(r.invalidData);
        Assert.True(r.PointIdxPmax >= 0);
        Assert.False(r.PropellantChargeTooSmall || r.FrictionTooLow || r.ShotShell || r.CompressedCharge || r.ImpossibleFill || r.PoorBurn);
    }

    /// <summary>GRT: PropellantChargeTooSmall makes the result invalid data and PointIdxPmax -1. Half the charge flags it
    /// (GMP 1.1.33 showed 1,499 fps here); far less gives no run at all, which was already blank.</summary>
    [SampleFact]
    public void ChargeTooSmall_GivesNoResult()
    {
        var r = Scaled(0.5);
        Assert.True(r.PropellantChargeTooSmall);
        Assert.True(r.invalidData);
        Assert.Equal(-1, r.PointIdxPmax);
        Assert.False(r.PoorBurn);   // the notes are for a valid result only
    }

    [SampleFact]
    public void ChargeTooHigh_GivesNoResult()
    {
        var r = AtLoadRatio(1.25);
        Assert.True(r.PropellantChargeTooHigh);
        Assert.True(r.invalidData);
        Assert.Equal(-1, r.PointIdxPmax);
        Assert.False(r.ImpossibleFill);
    }

    [SampleTheory]
    [InlineData(1.02, false, false)]
    [InlineData(1.05, true, false)]
    [InlineData(1.16, true, true)]
    public void LoadRatioNotes_AsGrt(double lv, bool compressed, bool impossible)
    {
        var r = AtLoadRatio(lv);
        Assert.False(r.invalidData);
        Assert.Equal(compressed, r.CompressedCharge);
        Assert.Equal(impossible, r.ImpossibleFill);
    }

    [SampleFact]
    public void ShotShell_IsMarkedExperimental_WithoutTheBurnNote()
    {
        var r = Run(Load("100 shotshell"));
        Assert.True(r.ShotShell);
        Assert.False(r.PoorBurn);
    }

    /// <summary>GRT's friction note is the solver's own sum: the friction energy at the muzzle below zero.</summary>
    [SampleFact]
    public void FrictionNote_FollowsMuzzleFrictionEnergy()
    {
        var r = Run(Load());
        Assert.Equal(r.MuzzleEfriction < 0, r.FrictionTooLow);
    }

    /// <summary>GRT's AutoCompute_zb starts from 0, so a propellant that already has a larger zb gets the same one as a fresh one.</summary>
    [Fact]
    public void AutoComputeZb_StartsFromZero()
    {
        var fresh = new Propellant { a0 = 0.5, a1 = 0.3, z1 = 0.5 };
        fresh.AutoCompute_zb();
        Assert.True(fresh.zb > 0);
        var reused = new Propellant { a0 = 0.5, a1 = 0.3, z1 = 0.5, zb = fresh.zb + 3 };
        reused.AutoCompute_zb();
        Assert.Equal(fresh.zb, reused.zb);
        var none = new Propellant { a0 = 0.5, a1 = 0.3, z1 = 0, zb = 2 };
        none.AutoCompute_zb();
        Assert.Equal(0, none.zb);
    }
}
