// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>A load's BNP1 seed is saved with its
/// .grtload, not in the powder store, so each load keeps its own tuning and never takes another rifle's.</summary>
public sealed class Bnp1LoadSeedTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "bnp1seed-" + Guid.NewGuid().ToString("N"));

    public Bnp1LoadSeedTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    string In(string name) => Path.Combine(dir, name);

    /// <summary>A store of its own (a fresh GMP start) whose seeding is counted; <paramref name="seed"/> null = real.</summary>
    (Bnp1PowderStore Store, Func<int> Seeds) Store(Func<XDocument, Bnp1Powder?>? seed = null, string file = "bnp1-powders.json")
    {
        var s = Bnp1PowderStore.Load(In(Guid.NewGuid().ToString("N") + "-" + file));
        int n = 0;
        if (seed != null) s.SeedFunc = l => { n++; return seed(l); };
        return (s, () => n);
    }

    /// <summary>An old file: written as GMP wrote loads before (no seed), powder not in the book.</summary>
    string OldFile(string name = "old.grtload", string? xe = null)
    {
        var x = Repo.NotInBook(XDocument.Load(Repo.Load("006 ")));
        if (xe != null) x.Descendants("input").First(i => (string?)i.Attribute("name") == "xe").SetAttributeValue("value", xe);
        var path = In(name);
        GrtLoadFile.Write(x, path);
        return path;
    }

    /// <summary>A seed that tells barrels apart: Ba from the barrel length.</summary>
    static Bnp1Powder ByBarrel(XDocument l) => new(Bnp1Base.Single, GrtLoad.Parse(l).W.xe * 1e-8, true);

    static string? SeedBa(LoadDocument d) => d.Get(Bnp1LoadSeed.Section, Bnp1LoadSeed.BaName);

    /// <summary>The base a seed of this load takes (the base table's, a copy its parent's, Qex's guess last); a kept
    /// seed with another base is seeded again.</summary>
    static Bnp1Base BaseOf(XDocument l) => Bnp1BaseTable.Current.Resolve(PowderModel.From(l).Key, GrtLoad.Parse(l).P.Qex).Base;

    [SampleFact]
    public void RoundTrip_TheSavedSeedIsUsedOnOpen_WithoutSeedingAgain()
    {
        var doc = GrtLoadFile.Open(OldFile());
        var b = BaseOf(doc.Snapshot());
        var (s1, seeds1) = Store(_ => new Bnp1Powder(b, 4e-9, true));
        Assert.Equal(4e-9, s1.Resolve(doc.Snapshot())!.Ba);
        Assert.True(s1.KeepSeedIn(doc));
        Assert.False(doc.Changed);   // not an edit: no "save changes?" for it
        Assert.False(doc.CanUndo);
        Assert.False(s1.KeepSeedIn(doc));   // already there
        Assert.Equal(b.ToString(), doc.Get(Bnp1LoadSeed.Section, Bnp1LoadSeed.BaseName));
        var path = In("saved.grtload");
        GrtLoadFile.Save(doc, path);
        Assert.Contains("bnp1ba", File.ReadAllText(path));
        Assert.Null(s1.Get(PowderModel.From(doc.Snapshot()).Key));   // not in the powder store

        var (s2, seeds2) = Store(_ => throw new InvalidOperationException("must not seed"));
        var opened = GrtLoadFile.Open(path);
        Assert.Equal(new Bnp1Powder(b, 4e-9, true), s2.Resolve(opened.Snapshot()));
        Assert.Equal(new Bnp1Powder(b, 4e-9, true), s2.SeededFor(opened.Snapshot()));
        Assert.Equal(new Bnp1Powder(b, 4e-9, true), s2.Resolve(opened.Snapshot(), persist: false, TestContext.Current.CancellationToken));   // bulk tools too
        Assert.Equal(0, seeds2());
        Assert.Equal(1, seeds1());
        Assert.False(opened.Changed);
    }

    /// <summary>A seed an older version kept with Qex's guessed base, or one made before the base table
    /// changed, is not used: the load is seeded again with the base the powder takes now.</summary>
    [SampleFact]
    public void ASavedSeedWithAnotherBase_IsSeededAgain()
    {
        var doc = GrtLoadFile.Open(OldFile());
        var b = BaseOf(doc.Snapshot());
        var other = b == Bnp1Base.Single ? Bnp1Base.Double : Bnp1Base.Single;
        var (s1, _) = Store(_ => new Bnp1Powder(other, 4e-9, true));
        s1.Resolve(doc.Snapshot());
        Assert.True(s1.KeepSeedIn(doc));
        var path = In("old-base.grtload");
        GrtLoadFile.Save(doc, path);

        var (s2, seeds2) = Store(_ => new Bnp1Powder(b, 5e-9, true));
        var opened = GrtLoadFile.Open(path);
        Assert.Null(s2.SeededFor(opened.Snapshot()));
        Assert.Equal(new Bnp1Powder(b, 5e-9, true), s2.Resolve(opened.Snapshot()));
        Assert.Equal(1, seeds2());
        Assert.True(s2.KeepSeedIn(opened));
        Assert.Equal(b.ToString(), opened.Get(Bnp1LoadSeed.Section, Bnp1LoadSeed.BaseName));
    }

    [SampleFact]
    public void TwoLoads_SamePowder_OtherBarrels_EachKeepsItsOwnSeed()
    {
        var a = GrtLoadFile.Open(OldFile("a.grtload"));
        var b = GrtLoadFile.Open(OldFile("b.grtload", xe: "609.6"));
        Assert.Equal(PowderModel.From(a.Snapshot()).Key, PowderModel.From(b.Snapshot()).Key);
        var (s1, _) = Store(ByBarrel);
        double baA = s1.Resolve(a.Snapshot())!.Ba, baB = s1.Resolve(b.Snapshot())!.Ba;
        Assert.NotEqual(baA, baB);
        Assert.True(s1.KeepSeedIn(a));
        Assert.True(s1.KeepSeedIn(b));
        GrtLoadFile.Save(a, In("a.grtload"));
        GrtLoadFile.Save(b, In("b.grtload"));

        var (s2, seeds2) = Store(_ => throw new InvalidOperationException("must not seed"));
        var b2 = GrtLoadFile.Open(In("b.grtload"));   // the short barrel first: it must not take the long one's
        var a2 = GrtLoadFile.Open(In("a.grtload"));
        Assert.Equal(baB, s2.Resolve(b2.Snapshot())!.Ba);
        Assert.Equal(baA, s2.Resolve(a2.Snapshot())!.Ba);
        Assert.Equal(0, seeds2());
    }

    [SampleFact]
    public void OldFile_WithoutASeed_OpensAndSeedsFresh_ThenKeepsIt()
    {
        var path = OldFile();
        Assert.DoesNotContain("bnp1", File.ReadAllText(path));
        var doc = GrtLoadFile.Open(path);
        Assert.Null(SeedBa(doc));
        Assert.Empty(doc.TakeRestoredFields());
        Assert.False(doc.Changed);
        var (s, seeds) = Store(ByBarrel);
        Assert.Null(s.SeededFor(doc.Snapshot()));
        var seeded = s.Resolve(doc.Snapshot())!;
        Assert.Equal(1, seeds());
        Assert.True(s.KeepSeedIn(doc));
        Assert.Equal(seeded.Ba, double.Parse(SeedBa(doc)!, System.Globalization.CultureInfo.InvariantCulture));
    }

    [SampleFact]
    public void OtherBarrel_TheSavedSeedIsNotUsed_TheNewOneTakesItsPlace()
    {
        var doc = GrtLoadFile.Open(OldFile());
        var (s, seeds) = Store(ByBarrel);
        double first = s.Resolve(doc.Snapshot())!.Ba;
        s.KeepSeedIn(doc);
        GrtLoadFile.Save(doc, In("x.grtload"));

        var (s2, seeds2) = Store(ByBarrel);
        var opened = GrtLoadFile.Open(In("x.grtload"));
        opened.SetNumber("gun", "xe", opened.GetNumber("gun", "xe") * 0.75);
        double second = s2.Resolve(opened.Snapshot())!.Ba;
        Assert.NotEqual(first, second);
        Assert.Equal(1, seeds2());
        Assert.True(s2.KeepSeedIn(opened));
        Assert.Equal(second, double.Parse(SeedBa(opened)!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(1, seeds());
    }

    [SampleFact]
    public void OtherHeatLoss_TheSavedSeedIsNotUsed()
    {
        var doc = GrtLoadFile.Open(OldFile());
        var (s, _) = Store(_ => new Bnp1Powder(Bnp1Base.Single, 5e-9, true));
        s.Resolve(doc.Snapshot());
        s.KeepSeedIn(doc);
        var (s2, seeds2) = Store(_ => new Bnp1Powder(Bnp1Base.Single, 6e-9, true));
        s2.SeedSettings = new Settings { Model = InteriorModel.Bnp1, Bnp1HeatLoss = 0 };
        Assert.Null(s2.SeededFor(doc.Snapshot()));
        Assert.Equal(6e-9, s2.Resolve(doc.Snapshot())!.Ba);
        Assert.Equal(1, seeds2());
        var (s3, seeds3) = Store(_ => throw new InvalidOperationException("must not seed"));
        s3.SeedSettings = new Settings { Model = InteriorModel.Bnp1, CompareGrt = true };   // the model alone: still its seed
        Assert.Equal(5e-9, s3.Resolve(doc.Snapshot())!.Ba);
        Assert.Equal(0, seeds3());
    }

    /// <summary>Gordon's Reloading Tool skips inputs it doesn't know and leaves them out when it saves, but keeps
    /// notes: the "GMP fields" note brings the seed back, as it does GMP's other own inputs.</summary>
    [SampleFact]
    public void SavedByGordonsReloadingTool_TheNoteBringsTheSeedBack()
    {
        var doc = GrtLoadFile.Open(OldFile());
        var (s, _) = Store(_ => new Bnp1Powder(BaseOf(doc.Snapshot()), 7e-9, true));
        s.Resolve(doc.Snapshot());
        s.KeepSeedIn(doc);
        var path = In("grt.grtload");
        GrtLoadFile.Save(doc, path);
        var x = XDocument.Load(path);
        var note = x.Descendants("note").Single(n => Uri.UnescapeDataString((string?)n.Attribute("title") ?? "") == GmpFields.NoteTitle);
        Assert.Contains("BNP1 seed Ba: 7E-09", Uri.UnescapeDataString((string?)note.Attribute("text") ?? ""));
        x.Descendants("input").Where(i => ((string?)i.Attribute("name"))?.StartsWith("bnp1", StringComparison.Ordinal) == true).Remove();
        x.Save(path);

        var opened = GrtLoadFile.Open(path);
        Assert.Equal(["BNP1 seed base", "BNP1 seed Ba", "BNP1 seed made for", "BNP1 seed powder"], opened.TakeRestoredFields());
        var (s2, seeds2) = Store(_ => throw new InvalidOperationException("must not seed"));
        Assert.Equal(7e-9, s2.Resolve(opened.Snapshot())!.Ba);
        Assert.Equal(0, seeds2());
    }

    [SampleFact]
    public void UsersOwnEntry_IsForANewLoad_TheSeededOneKeepsItsSeed()
    {
        var doc = GrtLoadFile.Open(OldFile());
        var (s, _) = Store(_ => new Bnp1Powder(Bnp1Base.Single, 5e-9, true));
        Assert.Equal(5e-9, s.Resolve(doc.Snapshot())!.Ba);
        var user = new Bnp1Entry(Bnp1Base.Double, 8e-9, "user", null, DateTime.UtcNow);
        s.Set(PowderModel.From(doc.Snapshot()).Key, user);
        Assert.Equal(5e-9, s.Resolve(doc.Snapshot())!.Ba);   // not in the file yet, still its seed
        Assert.NotNull(s.SeededFor(doc.Snapshot()));
        var other = GrtLoadFile.Open(OldFile("other.grtload", xe: "609.6"));
        Assert.Equal(new Bnp1Powder(Bnp1Base.Double, 8e-9), s.Resolve(other.Snapshot()));
        Assert.False(s.KeepSeedIn(other));
        Assert.Null(SeedBa(other));
    }

    [SampleFact]
    public void OldSeededEntryInThePowderStore_IsNotTheLoadsSeed_AndStays()
    {
        var path = In("old-store.json");
        var doc = GrtLoadFile.Open(OldFile());
        var key = PowderModel.From(doc.Snapshot()).Key;
        Bnp1PowderStore.Load(path).Set(key, new Bnp1Entry(Bnp1Base.Double, 9e-9, Bnp1Entry.SeededSource, null, DateTime.UtcNow));
        var s = Bnp1PowderStore.Load(path);
        s.SeedFunc = _ => new Bnp1Powder(Bnp1Base.Single, 5e-9, true);
        Assert.Equal(5e-9, s.Resolve(doc.Snapshot())!.Ba);
        Assert.True(s.KeepSeedIn(doc));
        Assert.Equal(5e-9, double.Parse(SeedBa(doc)!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(9e-9, s.Saved(Bnp1PowderStore.KeyOf(key))!.Ba);   // the user's file keeps it
    }

    [SampleFact]
    public void SeedInputs_AreNotEngineInputs_GordonsModeIsBitForBit()
    {
        var doc = GrtLoadFile.Open(OldFile());
        var before = doc.Snapshot();
        var (s, _) = Store(_ => new Bnp1Powder(Bnp1Base.Single, 5e-9, true));
        s.Resolve(before);
        s.KeepSeedIn(doc);
        var after = doc.Snapshot();
        Assert.Equal(LoadInputs.Fingerprint(before), LoadInputs.Fingerprint(after));
        var r0 = Interior.Run(before, new Settings());
        var r1 = Interior.Run(after, new Settings());
        Assert.Equal(BitConverter.DoubleToInt64Bits(r0.MuzzleVelocity), BitConverter.DoubleToInt64Bits(r1.MuzzleVelocity));
        Assert.Equal(BitConverter.DoubleToInt64Bits(r0.MaxPressure), BitConverter.DoubleToInt64Bits(r1.MaxPressure));
    }

    [SampleFact]
    public void LockedDocument_IsLeftAlone()
    {
        var doc = GrtLoadFile.Open(OldFile());
        var (s, _) = Store(_ => new Bnp1Powder(Bnp1Base.Single, 5e-9, true));
        s.Resolve(doc.Snapshot());
        doc.Locked = true;
        Assert.False(s.KeepSeedIn(doc));
        Assert.Null(SeedBa(doc));
    }

    [SampleTheory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("0")]
    [InlineData("NaN")]
    public void UnreadableSavedSeed_IsSeededAgain(string ba)
    {
        var doc = GrtLoadFile.Open(OldFile());
        var (s, _) = Store(_ => new Bnp1Powder(Bnp1Base.Single, 5e-9, true));
        s.Resolve(doc.Snapshot());
        s.KeepSeedIn(doc);
        var x = doc.Snapshot();
        x.Descendants("input").Single(i => (string?)i.Attribute("name") == Bnp1LoadSeed.BaName).SetAttributeValue("value", ba);
        var (s2, seeds2) = Store(_ => new Bnp1Powder(Bnp1Base.Single, 6e-9, true));
        Assert.Equal(6e-9, s2.Resolve(x)!.Ba);
        Assert.Equal(1, seeds2());
    }

    /// <summary>The real seed (Gordon's Reloading Tool's speed) saved and opened again gives the same BNP1 run, bit for bit.</summary>
    [SampleFact]
    public void RealSeed_SavedAndOpenedAgain_GivesTheSameBnp1Run()
    {
        var doc = GrtLoadFile.Open(OldFile());
        var (s1, _) = Store();
        var settings1 = new Settings { Model = InteriorModel.Bnp1, Bnp1Powder = s1.Resolve };
        var r1 = Interior.Run(doc.Snapshot(), settings1);
        Assert.True(s1.KeepSeedIn(doc));
        GrtLoadFile.Save(doc, In("real.grtload"));
        var (s2, _) = Store(_ => throw new InvalidOperationException("must not seed"));
        var r2 = Interior.Run(GrtLoadFile.Open(In("real.grtload")).Snapshot(), new Settings { Model = InteriorModel.Bnp1, Bnp1Powder = s2.Resolve });
        Assert.Equal(BitConverter.DoubleToInt64Bits(r1.MuzzleVelocity), BitConverter.DoubleToInt64Bits(r2.MuzzleVelocity));
        Assert.Equal(BitConverter.DoubleToInt64Bits(r1.MaxPressure), BitConverter.DoubleToInt64Bits(r2.MaxPressure));
    }

    /// <summary>BNP1: the check includes the burn law (n, the pressure ratio and the reference pressure), so a
    /// seed found under P-Max's old law, checked without it, is never taken for one under the new law.</summary>
    [Fact]
    public void Check_IncludesTheBurnLaw_SoOldSeedsAreRedone()
    {
        Assert.Equal("n=0.9;ratio=british;pref=250000000", Bnp1LoadSeed.Model);
        var key = "hodgdon|h4350|some engine inputs";
        var oldCheck = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(key + "\n" + "heat=1;covolume=True")), 0, 16).ToLowerInvariant();
        Assert.NotEqual(oldCheck, Bnp1LoadSeed.Check(key, "heat=1;covolume=True"));
        Assert.Equal(Bnp1LoadSeed.Check(key, "heat=1;covolume=True"), Bnp1LoadSeed.Check(key, "heat=1;covolume=True"));
        Assert.NotEqual(Bnp1LoadSeed.Check(key, "heat=1;covolume=True"), Bnp1LoadSeed.Check(key, "heat=0;covolume=True"));
    }

    /// <summary>A User line added later (a calibration of another load) never changes a load that runs on its seed: it did
    /// not pick that line. A new load of the powder takes the newest line.</summary>
    [SampleFact]
    public void AUserLineAddedLater_LeavesALoadOnItsSeed_ANewLoadTakesTheLine()
    {
        var doc = GrtLoadFile.Open(OldFile("seeded.grtload"));
        var key = PowderModel.From(doc.Snapshot()).Key;
        var b = BaseOf(doc.Snapshot());
        int seeds = 0;
        var (s, _) = Store();
        s.SeedFunc = l => { seeds++; return ByBarrel(l) with { Base = b }; };
        double seed = s.Resolve(doc.Snapshot())!.Ba;
        Assert.True(s.KeepSeedIn(doc));
        Assert.Equal(Bnp1Entry.SeededSource, s.For(doc.Snapshot())!.Source);

        var line = s.SetLine(key, new Bnp1Entry(b, 8e-9, "fitted", null, DateTime.UtcNow) { Name = "Other rifle" });
        Assert.Equal(seed, s.Resolve(doc.Snapshot())!.Ba);
        Assert.Equal(seed, s.Resolve(doc.Snapshot(), persist: false, TestContext.Current.CancellationToken)!.Ba);
        Assert.Equal(seed, s.For(doc.Snapshot())!.Ba);
        Assert.False(s.KeepBaIn(doc));

        // another barrel: seeded again, still not the line
        doc.Set("gun", "xe", "609.6");
        Assert.Null(s.For(doc.Snapshot()));
        double again = s.Resolve(doc.Snapshot())!.Ba;
        Assert.NotEqual(seed, again);
        Assert.NotEqual(8e-9, again);
        Assert.Equal(2, seeds);
        Assert.True(s.KeepSeedIn(doc));

        // the same after a save and a new start
        GrtLoadFile.Save(doc, In("seeded.grtload"));
        var (s2, seeds2) = Store(_ => throw new InvalidOperationException("must not seed"));
        s2.SetLine(key, line);
        Assert.Equal(again, s2.Resolve(GrtLoadFile.Open(In("seeded.grtload")).Snapshot())!.Ba);

        var fresh = GrtLoadFile.Open(OldFile("fresh.grtload", xe: "500"));
        Assert.Equal(line.Id, s2.For(fresh.Snapshot())!.Id);
        Assert.Equal(8e-9, s2.Resolve(fresh.Snapshot())!.Ba);
        Assert.Equal(0, seeds2());
    }

    [SampleFact]
    public void ALoadWhoseSeedCantBeMadeAgain_TakesTheNewestUserLine()
    {
        var doc = GrtLoadFile.Open(OldFile());
        var b = BaseOf(doc.Snapshot());
        var (s, _) = Store();
        s.SeedFunc = _ => new Bnp1Powder(b, 4e-9, true);
        s.Resolve(doc.Snapshot());
        Assert.True(s.KeepSeedIn(doc));
        s.SetLine(PowderModel.From(doc.Snapshot()).Key, new Bnp1Entry(b, 8e-9, "user", null, DateTime.UtcNow) { Name = "Mine" });
        s.SeedFunc = _ => null;
        doc.Set("gun", "xe", "609.6");
        Assert.Equal(8e-9, s.Resolve(doc.Snapshot())!.Ba);
        Assert.Equal("Mine", s.For(doc.Snapshot())!.Name);
    }

    /// <summary>The seed's powder goes with it: another powder in the same load is not held to a seed it never had.</summary>
    [SampleFact]
    public void AnotherPowderInASeededLoad_TakesItsOwnNewestLine()
    {
        var doc = GrtLoadFile.Open(OldFile());
        var (s, _) = Store();
        s.SeedFunc = l => new Bnp1Powder(BaseOf(l), 4e-9, true);
        s.Resolve(doc.Snapshot());
        Assert.True(s.KeepSeedIn(doc));
        doc.Set("propellant", "pname", "Another Brew");
        var key = PowderModel.From(doc.Snapshot()).Key;
        s.SetLine(key, new Bnp1Entry(Bnp1Base.Single, 8e-9, "user", null, DateTime.UtcNow) { Name = "Mine" });
        Assert.Equal(8e-9, s.Resolve(doc.Snapshot())!.Ba);
    }
}
