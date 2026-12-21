// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

public sealed class Bnp1PowderStoreTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "bnp1store-" + Guid.NewGuid().ToString("N"));
    string File_ => Path.Combine(dir, "bnp1-powders.json");

    public Bnp1PowderStoreTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    static XDocument Load(string prefix = "006 ") => Repo.NotInBook(XDocument.Load(Repo.Load(prefix)));   // seeded, not a book powder
    static PowderName Name(XDocument d) => PowderModel.From(d).Key;
    static Bnp1Entry Entry(string source, double ba = 3e-9, Bnp1Base b = Bnp1Base.Double) =>
        new(b, ba, source, "x.grtload", new DateTime(2026, 10, 24, 12, 0, 0, DateTimeKind.Utc));

    static double Speed(XDocument d, Bnp1Powder p) =>
        Interior.Run(d, new Settings { Model = InteriorModel.Bnp1, Bnp1Powder = _ => p }).MuzzleVelocity;

    /// <summary>Writes go to disk outside the readers' lock, one at a time and in order, so the file ends with
    /// what memory has, however Sets, Removes and Gets interleave.</summary>
    [Fact]
    public void ConcurrentWrites_EndWithTheFileMatchingMemory()
    {
        var s = Bnp1PowderStore.Load(File_);
        var names = Enumerable.Range(0, 8).Select(i => new PowderName("Maker", "P" + i)).ToArray();
        Parallel.For(0, 200, i =>
        {
            var n = names[i % names.Length];
            if (i % 5 == 4) s.Remove(n); else s.Set(n, Entry("user", (i + 1) * 1e-9));
            _ = s.Get(names[(i * 3) % names.Length]);
        });
        var reread = Bnp1PowderStore.Load(File_);
        foreach (var n in names) Assert.Equal(s.Get(n), reread.Get(n));
    }

    [SampleFact]
    public void Remove_ForgetsTheEntry_SoTheNextResolveSeedsAgain()
    {
        var d = Load();
        var p = Name(d);
        var s = Bnp1PowderStore.Load(File_);
        s.Set(p, Entry("user", 2e-9));
        int changed = 0;
        s.Changed += () => changed++;
        Assert.True(s.Remove(p));
        Assert.Equal(1, changed);
        Assert.Null(s.Get(p));
        Assert.Null(Bnp1PowderStore.Load(File_).Get(p));   // saved
        Assert.False(s.Remove(p));                          // nothing left to remove: no save, no event
        Assert.Equal(1, changed);
        Assert.NotNull(s.Resolve(d));
        Assert.Null(s.Get(p));   // the seed goes with the load, not into the store
        Assert.NotNull(s.SeededFor(d));
    }

    [Fact]
    public void Load_MissingFile_Empty()
    {
        var s = Bnp1PowderStore.Load(File_);
        Assert.Null(s.Get(new PowderName("A", "B")));
    }

    [Fact]
    public void UnreadableFile_IsNotOverwritten_AndIsMergedOnceReadable()
    {
        if (OperatingSystem.IsWindows()) return;   // chmod 000 stands in for a locked file
        var a = new PowderName("A", "One");
        Bnp1PowderStore.Load(File_).Set(a, Entry("user", 2e-9));
        string before = File.ReadAllText(File_);
        File.SetUnixFileMode(File_, UnixFileMode.None);
        Bnp1PowderStore s;
        try
        {
            s = Bnp1PowderStore.Load(File_);
            Assert.Throws<IOException>(() => s.Set(new PowderName("B", "Two"), Entry("user")));
        }
        finally { File.SetUnixFileMode(File_, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
        Assert.Equal(before, File.ReadAllText(File_));

        s.Set(new PowderName("B", "Two"), Entry("user", 4e-9));
        var again = Bnp1PowderStore.Load(File_);
        Assert.Equal(2e-9, again.Get(a)!.Ba);
        Assert.Equal(4e-9, again.Get(new PowderName("B", "Two"))!.Ba);
    }

    [SampleFact]
    public void SeedWhileUnreadable_DoesNotBeatTheFittedEntryOnDisk()
    {
        if (OperatingSystem.IsWindows()) return;   // chmod 000 stands in for a locked file
        var d = Load();
        var p = Name(d);
        Bnp1PowderStore.Load(File_).Set(p, Entry("fitted", 2e-9));
        File.SetUnixFileMode(File_, UnixFileMode.None);
        Bnp1PowderStore s;
        try
        {
            s = Bnp1PowderStore.Load(File_);
            s.SeedFunc = _ => new Bnp1Powder(Bnp1Base.Double, 9e-9, true);
            Assert.Equal(9e-9, s.Resolve(d)!.Ba);   // can't see the file: the seed stands in for now
        }
        finally { File.SetUnixFileMode(File_, UnixFileMode.UserRead | UnixFileMode.UserWrite); }

        Assert.Equal(2e-9, s.Resolve(d)!.Ba);   // readable again: the fitted entry wins over the session seed
        s.Set(new PowderName("B", "Two"), Entry("user", 4e-9));
        var again = Bnp1PowderStore.Load(File_);
        Assert.Equal("fitted", again.Get(p)!.Source);
        Assert.Equal(2e-9, again.Get(p)!.Ba);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1e-9)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Set_RejectsBadBa(double ba)
    {
        var s = Bnp1PowderStore.Load(File_);
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Set(new PowderName("A", "B"), Entry("user", ba)));
        Assert.False(File.Exists(File_));
    }

    [Fact]
    public void Load_CorruptFile_KeepsBadCopyAndStartsEmpty()
    {
        File.WriteAllText(File_, "{ not json");
        var s = Bnp1PowderStore.Load(File_);
        Assert.Null(s.Get(new PowderName("A", "B")));
        Assert.True(File.Exists(File_ + ".bad"));
        Assert.Equal("{ not json", File.ReadAllText(File_ + ".bad"));
    }

    [Fact]
    public void SetThenLoad_RoundTrips()
    {
        var s = Bnp1PowderStore.Load(File_);
        int changed = 0;
        s.Changed += () => changed++;
        var e = Entry("fitted");
        s.Set(new PowderName("Hodgdon", "H4350"), e);
        Assert.Equal(1, changed);
        var again = Bnp1PowderStore.Load(File_);
        var saved = Assert.Single(again.Lines(new PowderName(" hodgdon", "h4350 ")));
        Assert.NotNull(saved.Id);
        Assert.Equal(e, saved with { Id = null });
    }

    [SampleFact]
    public void Resolve_NoEntry_SeedsToGrtSpeed()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        var p = s.Resolve(doc);
        Assert.NotNull(p);
        Assert.True(p!.Seeded);
        double grt = Interior.Run(doc, new Settings()).MuzzleVelocity;
        Assert.InRange(Speed(doc, p) / grt, 0.999, 1.001);
        Assert.Null(s.Get(Name(doc)));   // kept in memory with the load, never saved
        Assert.False(File.Exists(File_));
        Assert.Equal(p, s.SeededFor(doc));
    }

    [SampleFact]
    public void Resolve_SameLoadAgain_ReusesItsSeed()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        int seeds = 0;
        s.SeedFunc = _ => { seeds++; return new Bnp1Powder(Bnp1Base.Single, 2, true); };
        var first = s.Resolve(doc)!;
        var second = s.Resolve(new XDocument(doc))!;   // a copy: the same engine inputs
        Assert.Equal(first, second);
        Assert.Equal(1, seeds);
        Assert.False(File.Exists(File_));
    }

    /// <summary>Powder Calibration's fit starts from the powder as shipped: the book's entry for a book
    /// powder, the seed from Gordon's model for any other, whatever Ba is saved.</summary>
    [SampleFact]
    public void Original_IsTheShippedBa_NotTheSavedOne()
    {
        var book = XDocument.Load(Repo.Load("006 "));
        var shipped = Bnp1Book.Get(Name(book));
        Assert.NotNull(shipped);
        var s = Bnp1PowderStore.Load(File_);
        s.Set(Name(book), Entry("fitted", shipped!.Ba * 2));
        Assert.Equal(shipped.Ba, s.Resolve(book)!.Ba);   // a User line is used by the loads it is picked for
        Assert.Equal(shipped.Ba, s.Original(book)!.Ba);

        var seeded = Load();
        s.SeedFunc = _ => new Bnp1Powder(Bnp1Base.Double, 7e-9, true);
        s.Set(Name(seeded), Entry("user", 2e-9));
        Assert.Equal(2e-9, s.Resolve(seeded)!.Ba);
        Assert.Equal(7e-9, s.Original(seeded)!.Ba);
    }

    static XDocument With(XDocument d, string name, string value)
    {
        var x = new XDocument(d);
        x.Descendants("input").First(i => (string?)i.Attribute("name") == name).SetAttributeValue("value", value);
        return x;
    }

    /// <summary>A seed belongs to the load. A new barrel or charge seeds again; going back finds the
    /// first seed without running it again.</summary>
    [SampleTheory]
    [InlineData("xe", "609.6")]   // barrel 24 in
    [InlineData("mc", "2.9")]     // charge
    public void Resolve_OtherBarrelOrCharge_SeedsAgain_BackReusesTheFirst(string name, string value)
    {
        var doc = Load();
        var other = With(doc, name, value);
        var s = Bnp1PowderStore.Load(File_);
        int seeds = 0;
        s.SeedFunc = d => { seeds++; return new Bnp1Powder(Bnp1Base.Single, ReferenceEquals(d, other) ? 3 : 2, true); };
        Assert.Equal(2, s.Resolve(doc)!.Ba);
        Assert.Equal(3, s.Resolve(other)!.Ba);
        Assert.Equal(2, s.Resolve(doc)!.Ba);
        Assert.Equal(2, seeds);
        Assert.Equal(3, s.SeededFor(other)!.Ba);
    }

    [SampleFact]
    public void Resolve_Real_24InchSeed_DiffersFromTheFullBarrels_AndMatchesGrtThere()
    {
        var doc = Load();
        var at24 = With(doc, "xe", "609.6");
        var s = Bnp1PowderStore.Load(File_);
        var full = s.Resolve(doc)!;
        var short_ = s.Resolve(at24)!;
        Assert.NotEqual(full.Ba, short_.Ba);
        double grt = Interior.Run(at24, new Settings()).MuzzleVelocity;
        Assert.InRange(Speed(at24, short_) / grt, 0.999, 1.001);
    }

    [SampleFact]
    public void SeedSettings_HeatLossChange_SeedsAgain_ModelOrCompareAlone_KeepsTheSeed()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        int seeds = 0;
        s.SeedFunc = _ => { seeds++; return new Bnp1Powder(Bnp1Base.Single, 2, true); };
        s.Resolve(doc);
        s.SeedSettings = new Settings { Model = InteriorModel.Bnp1, CompareGrt = true, Bnp1Powder = s.Resolve };
        s.Resolve(doc);
        Assert.Equal(1, seeds);
        s.SeedSettings = new Settings { Model = InteriorModel.Bnp1, Bnp1HeatLoss = 0.5 };
        Assert.Null(s.SeededFor(doc));
        s.Resolve(doc);
        Assert.Equal(2, seeds);
    }

    [SampleFact]
    public void SeedSettings_CovolumeChange_SeedsAgain()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        int seeds = 0;
        s.SeedFunc = _ => { seeds++; return new Bnp1Powder(Bnp1Base.Single, 2, true); };
        s.Resolve(doc);
        s.SeedSettings = new Settings { Model = InteriorModel.Bnp1, Bnp1Covolume = true };
        s.Resolve(doc);
        Assert.Equal(1, seeds);
        s.SeedSettings = new Settings { Model = InteriorModel.Bnp1, Bnp1Covolume = false };
        Assert.Null(s.SeededFor(doc));
        s.Resolve(doc);
        Assert.Equal(2, seeds);
    }

    [SampleFact]
    public void Resolve_Real_CovolumeOff_SeedsABa_ThatMatchesGrt()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        s.SeedSettings = new Settings { Bnp1Covolume = false };
        var off = s.Resolve(doc)!;
        double grt = Interior.Run(doc, new Settings()).MuzzleVelocity;
        double bnp1 = Interior.Run(doc, new Settings { Model = InteriorModel.Bnp1, Bnp1Covolume = false, Bnp1Powder = _ => off }).MuzzleVelocity;
        Assert.InRange(bnp1 / grt, 0.999, 1.001);
    }

    [SampleFact]
    public void Resolve_Real_HeatLossZero_SeedsALowerBa_ThatMatchesGrtAtZero()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        var one = s.Resolve(doc)!;
        s.SeedSettings = new Settings { Bnp1HeatLoss = 0 };
        var zero = s.Resolve(doc)!;
        Assert.True(zero.Ba < one.Ba, $"{zero.Ba} vs {one.Ba}");   // less heat lost: a slower powder gives GRT's speed
        double grt = Interior.Run(doc, new Settings()).MuzzleVelocity;
        double bnp1 = Interior.Run(doc, new Settings { Model = InteriorModel.Bnp1, Bnp1HeatLoss = 0, Bnp1Powder = _ => zero }).MuzzleVelocity;
        Assert.InRange(bnp1 / grt, 0.999, 1.001);
    }

    [SampleFact]
    public void Seeds_AreBounded_TheOldestGoesFirst()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        s.SeedFunc = _ => new Bnp1Powder(Bnp1Base.Single, 2, true);
        var first = With(doc, "mc", "0.9999");
        s.Resolve(first);
        for (int i = 1; i <= Bnp1PowderStore.MaxSeeds; i++) s.Resolve(With(doc, "mc", (1 + i * 0.0001).ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Null(s.SeededFor(first));
        Assert.NotNull(s.SeededFor(With(doc, "mc", (1 + Bnp1PowderStore.MaxSeeds * 0.0001).ToString("R", System.Globalization.CultureInfo.InvariantCulture))));
    }

    /// <summary>A "seeded from GRT" entry in a file from before pinned Ba for every load of that powder.
    /// It is no longer used, and it stays in the file (user data is never deleted); fitted and user entries are as before.</summary>
    [SampleFact]
    public void OldSeededEntry_IsNotUsed_ButStaysInTheFile()
    {
        var doc = Load();
        var key = Bnp1PowderStore.KeyOf(Name(doc));
        var other = new PowderName("Other", "Powder");
        var old = Bnp1PowderStore.Load(File_);   // the file as a copy from before wrote it
        old.Set(other, Entry("user", 5e-9));
        old.Set(Name(doc), Entry(Bnp1Entry.SeededSource, 9e-9));
        Assert.Contains("seeded from GRT", File.ReadAllText(File_));

        var s = Bnp1PowderStore.Load(File_);
        Assert.Equal(Bnp1Entry.SeededSource, s.Saved(key)!.Source);   // still read and kept
        Assert.Null(s.Get(Name(doc)));                                // but not the powder's entry
        Assert.False(s.Remove(Name(doc)));                            // and not removed
        s.SeedFunc = _ => new Bnp1Powder(Bnp1Base.Single, 2, true);
        Assert.Equal(2, s.Resolve(doc)!.Ba);                          // the load is seeded, not pinned to 9e-9
        Assert.Equal(2, s.Resolve(doc, persist: false, TestContext.Current.CancellationToken)!.Ba);
        s.Set(new PowderName("Third", "One"), Entry("fitted", 6e-9));  // a later save keeps it
        var again = Bnp1PowderStore.Load(File_);
        Assert.Equal(9e-9, again.Saved(key)!.Ba);
        Assert.Equal("user", again.Get(other)!.Source);
        Assert.Equal(5e-9, again.Get(other)!.Ba);
    }

    [SampleFact]
    public void OldSeededEntry_AUserEntryReplacesIt()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        s.Set(Name(doc), Entry(Bnp1Entry.SeededSource, 9e-9));   // as an old copy saved it
        Assert.Null(s.Get(Name(doc)));
        s.Set(Name(doc), Entry("user", 4e-9));
        Assert.Equal(new Bnp1Powder(Bnp1Base.Double, 4e-9, false), s.Resolve(doc));
        Assert.Equal("user", Bnp1PowderStore.Load(File_).Get(Name(doc))!.Source);
    }

    [SampleFact]
    public void SeededFor_NothingBeforeTheSeed_NothingWithADefault_ALineLeavesIt()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        s.SeedFunc = _ => new Bnp1Powder(Bnp1Base.Single, 2, true);
        Assert.Null(s.SeededFor(doc));
        s.Resolve(doc);
        Assert.NotNull(s.SeededFor(doc));
        s.Set(Name(doc), Entry("user", 4e-9));   // a User line the load never picked
        Assert.NotNull(s.SeededFor(doc));
        s.SetDefault(Name(doc), Bnp1Base.Single, 5e-9);
        Assert.Null(s.SeededFor(doc));
    }

    [SampleFact]
    public void Resolve_FittedEntry_NeverReseeded()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        s.Set(Name(doc), Entry("fitted", 4.2e-9, Bnp1Base.Single));
        var p = s.Resolve(doc)!;
        Assert.Equal(new Bnp1Powder(Bnp1Base.Single, 4.2e-9, false), p);
        Assert.Equal("fitted", s.Get(Name(doc))!.Source);
    }

    [SampleFact]
    public void Seed_GrtRunFails_ReturnsInvalidAndSavesNothing()
    {
        var doc = Load();
        foreach (var e in doc.Descendants("propellant").First().Elements("input")
                     .Where(e => (string?)e.Attribute("name") == "mc")) e.SetAttributeValue("value", "0");
        var s = Bnp1PowderStore.Load(File_);
        Assert.Null(s.Resolve(doc));
        Assert.Null(s.Get(Name(doc)));
        Assert.False(File.Exists(File_));
    }

    [SampleFact]
    public void DefaultBase_FromLoadQex()
    {
        var doc = Load();
        var (_, prop) = GrtLoad.Parse(doc);
        var s = Bnp1PowderStore.Load(File_);
        var p = s.Resolve(doc)!;
        Assert.Equal(Bnp1Model.DefaultBase(prop.Qex), p.Base);
    }

    [SampleFact]
    public async Task Resolve_Seeding_DoesNotBlockGetOrSet()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        using var started = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        s.SeedFunc = _ => { started.Set(); gate.Wait(); return new Bnp1Powder(Bnp1Base.Single, 2, true); };
        var resolving = Task.Run(() => s.Resolve(doc));
        Assert.True(started.Wait(5000, TestContext.Current.CancellationToken));
        var other = new PowderName("X", "Y");
        var quick = Task.Run(() => { s.Set(other, Entry("user")); return s.Get(other); });
        var done = await Task.WhenAny(quick, Task.Delay(2000, TestContext.Current.CancellationToken)) == quick;
        gate.Set();
        Assert.True(done, "Get/Set blocked while a seed was running");
        Assert.Equal("user", (await quick)!.Source);
        Assert.Equal(2, (await resolving)!.Ba);
    }

    [SampleFact]
    public async Task Resolve_ConcurrentSamePowder_SeedsOnce()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        int seeds = 0, changed = 0;
        s.Changed += () => Interlocked.Increment(ref changed);
        using var started = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        s.SeedFunc = _ => { Interlocked.Increment(ref seeds); started.Set(); gate.Wait(); return new Bnp1Powder(Bnp1Base.Single, 2, true); };
        var a = Task.Run(() => s.Resolve(doc));
        Assert.True(started.Wait(5000, TestContext.Current.CancellationToken));
        var b = Task.Run(() => s.Resolve(doc));
        Thread.Sleep(200);
        gate.Set();
        Assert.Equal(2, (await a)!.Ba);
        Assert.Equal(2, (await b)!.Ba);
        Assert.Equal(1, seeds);
        Assert.Equal(1, changed);
    }

    [SampleFact]
    public async Task Resolve_EntryLandingDuringSeed_IsNeverOverwritten()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        int changed = 0;
        s.Changed += () => Interlocked.Increment(ref changed);
        using var started = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        s.SeedFunc = _ => { started.Set(); gate.Wait(); return new Bnp1Powder(Bnp1Base.Single, 2, true); };
        var resolving = Task.Run(() => s.Resolve(doc));
        Assert.True(started.Wait(5000, TestContext.Current.CancellationToken));
        var set = Task.Run(() => s.Set(Name(doc), Entry("fitted", 7)), TestContext.Current.CancellationToken);
        Assert.True(await Task.WhenAny(set, Task.Delay(2000, TestContext.Current.CancellationToken)) == set, "Set blocked while a seed was running");
        await set;
        gate.Set();
        var p = (await resolving)!;
        Assert.Equal(7, p.Ba);
        Assert.False(p.Seeded);
        Assert.Equal("fitted", s.Get(Name(doc))!.Source);
        Assert.Equal(1, changed);   // only the Set
    }

    [SampleFact]
    public void Resolve_SeedThrowsCancel_Propagates_AndLaterResolveSeedsAgain()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        s.SeedFunc = _ => throw new OperationCanceledException();
        Assert.Throws<OperationCanceledException>(() => s.Resolve(doc));
        s.SeedFunc = _ => new Bnp1Powder(Bnp1Base.Single, 2, true);
        Assert.Equal(2, s.Resolve(doc)!.Ba);
    }

    [SampleFact]
    public async Task Resolve_UnwritableFolder_WaiterStillReturns_AndTheSeedStaysInMemory()
    {
        var doc = Load();
        var blocker = Path.Combine(dir, "blocker");
        File.WriteAllText(blocker, "x");   // a file where the store's folder should be: Save throws
        var s = Bnp1PowderStore.Load(Path.Combine(blocker, "bnp1-powders.json"));
        using var started = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        s.SeedFunc = _ => { started.Set(); gate.Wait(); return new Bnp1Powder(Bnp1Base.Single, 2, true); };
        var owner = Task.Run(() => s.Resolve(doc));
        Assert.True(started.Wait(5000, TestContext.Current.CancellationToken));
        var waiter = Task.Run(() => s.Resolve(doc));
        Thread.Sleep(200);
        gate.Set();
        var both = Task.WhenAll(owner.ContinueWith(_ => { }, TestContext.Current.CancellationToken), waiter.ContinueWith(_ => { }, TestContext.Current.CancellationToken));
        Assert.True(await Task.WhenAny(both, Task.Delay(3000, TestContext.Current.CancellationToken)) == both, "a waiter hung after the save failed");
        Assert.Equal(2, (await owner)!.Ba);
        Assert.Equal(2, (await waiter)!.Ba);
        Assert.Equal(2, s.SeededFor(doc)!.Ba);   // a seed is never written, so a folder that can't be written doesn't matter
    }
}
