// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Bulk tools (Powder synthesis) resolve BNP1 powders without Changed: a seed lives in memory with its load (the
/// same memory as the documents'), a failed seed is not retried, and a cancel stops a seed.</summary>
public sealed class Bnp1InMemorySeedTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "bnp1mem-" + Guid.NewGuid().ToString("N"));
    string File_ => Path.Combine(dir, "bnp1-powders.json");

    public Bnp1InMemorySeedTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    static XDocument Load(string prefix = "006 ") => Repo.NotInBook(XDocument.Load(Repo.Load(prefix)));   // seeded, not a book powder
    static PowderName Name(XDocument d) => PowderModel.From(d).Key;

    Bnp1PowderStore StoreWithOtherEntry()
    {
        var s = Bnp1PowderStore.Load(File_);
        s.Set(new PowderName("Other", "Powder"), new Bnp1Entry(Bnp1Base.Single, 3e-9, "fitted", null, new DateTime(2026, 10, 24, 0, 0, 0, DateTimeKind.Utc)));
        return s;
    }

    [SampleFact]
    public void InMemory_Seed_IsNotSaved_AndFiresNoChanged()
    {
        var doc = Load();
        var s = StoreWithOtherEntry();
        var before = File.ReadAllText(File_);
        int changed = 0, seeds = 0;
        s.Changed += () => changed++;
        s.SeedFunc = _ => { seeds++; return new Bnp1Powder(Bnp1Base.Single, 2, true); };
        Assert.Equal(new Bnp1Powder(Bnp1Base.Single, 2, true), s.Resolve(doc, persist: false, TestContext.Current.CancellationToken));
        Assert.Equal(2, s.Resolve(doc, persist: false, TestContext.Current.CancellationToken)!.Ba);   // kept for the session
        Assert.Equal(1, seeds);
        Assert.Equal(0, changed);
        Assert.Null(s.Get(Name(doc)));
        Assert.Equal(before, File.ReadAllText(File_));
    }

    [SampleFact]
    public void InMemory_Seed_OfAnotherLoad_DoesNotStandForTheUsersOwn_TheSameLoadShares()
    {
        var doc = Load();
        var bulk = new XDocument(doc);
        bulk.Descendants("input").First(i => (string?)i.Attribute("name") == "mc").SetAttributeValue("value", "2.9");
        var s = Bnp1PowderStore.Load(File_);
        s.SeedFunc = _ => new Bnp1Powder(Bnp1Base.Single, 2, true);
        s.Resolve(bulk, persist: false, TestContext.Current.CancellationToken);
        s.SeedFunc = _ => new Bnp1Powder(Bnp1Base.Single, 5, true);
        Assert.Equal(5, s.Resolve(doc)!.Ba);   // the document's own load seeds from itself
        Assert.Equal(5, s.Resolve(new XDocument(doc), persist: false, TestContext.Current.CancellationToken)!.Ba);   // the same inputs: the same seed
        Assert.Equal(2, s.Resolve(bulk)!.Ba);
        Assert.False(File.Exists(File_));
    }

    [SampleFact]
    public void InMemory_SavedEntry_Wins()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        s.Set(Name(doc), new Bnp1Entry(Bnp1Base.Double, 4e-9, "fitted", null, DateTime.UtcNow));
        s.SeedFunc = _ => throw new InvalidOperationException("must not seed");
        Assert.Equal(new Bnp1Powder(Bnp1Base.Double, 4e-9, false), s.Resolve(doc, persist: false, TestContext.Current.CancellationToken));
    }

    [SampleFact]
    public void InMemory_FailedSeed_RunsOnce_UntilSeedSettingsChange()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        int seeds = 0;
        s.SeedFunc = _ => { seeds++; return null; };
        for (int i = 0; i < 5; i++) Assert.Null(s.Resolve(doc, persist: false, TestContext.Current.CancellationToken));
        Assert.Equal(1, seeds);
        s.SeedSettings = new Settings { Model = InteriorModel.Bnp1 };   // the model alone: a seed uses its own
        Assert.Null(s.Resolve(doc, persist: false, TestContext.Current.CancellationToken));
        Assert.Equal(1, seeds);
        s.SeedSettings = new Settings { Model = InteriorModel.Bnp1, Bnp1HeatLoss = 0.5 };
        Assert.Null(s.Resolve(doc, persist: false, TestContext.Current.CancellationToken));
        Assert.Equal(2, seeds);
        Assert.False(File.Exists(File_));
    }

    [SampleFact]
    public void InMemory_FailedSeed_RealGrtFailure_RunsOnce()
    {
        var doc = Load();
        foreach (var e in doc.Descendants("propellant").First().Elements("input")
                     .Where(e => (string?)e.Attribute("name") == "mc")) e.SetAttributeValue("value", "0");
        var s = Bnp1PowderStore.Load(File_);
        var settings = Bnp1PowderStore.InMemory(new Settings { Model = InteriorModel.Bnp1, Bnp1Powder = s.Resolve }, TestContext.Current.CancellationToken);
        for (int i = 0; i < 3; i++) Assert.True(Interior.Run(doc, settings).invalidPropellant);
        int seeds = 0;
        s.SeedFunc = _ => { seeds++; return null; };
        Interior.Run(doc, settings);
        Assert.Equal(0, seeds);   // the failure is remembered
        Assert.False(File.Exists(File_));
    }

    [SampleFact]
    public void InMemory_Cancelled_ReturnsPromptly_AndIsNotCachedAsAFailure()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.ThrowsAny<OperationCanceledException>(() => s.Resolve(doc, persist: false, cts.Token));
        Assert.True(watch.ElapsedMilliseconds < 1000, $"took {watch.ElapsedMilliseconds} ms");
        Assert.NotNull(s.Resolve(doc, persist: false, TestContext.Current.CancellationToken));   // a later run seeds
        Assert.Null(s.Get(Name(doc)));
    }

    [SampleFact]
    public async Task InMemory_CancelDuringSeed_StopsIt()
    {
        var doc = Load();
        var s = Bnp1PowderStore.Load(File_);
        using var cts = new CancellationTokenSource();
        // cancel once the seed is under way
        var t = Task.Run(() => s.Resolve(doc, persist: false, cts.Token));
        Thread.Sleep(30);
        cts.Cancel();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await Task.WhenAny(t, Task.Delay(5000, TestContext.Current.CancellationToken));
        Assert.True(t.IsCompleted, "the seed did not stop");
        Assert.True(watch.ElapsedMilliseconds < 3000, $"took {watch.ElapsedMilliseconds} ms after cancel");
        Assert.True(t.IsFaulted, "the seed ran to the end");   // a seed of this load takes far longer than 30 ms
        Assert.IsAssignableFrom<OperationCanceledException>(t.Exception!.InnerException);
        Assert.NotNull(s.Resolve(doc, persist: false, TestContext.Current.CancellationToken));   // a cancel is not a failure
    }

    [Fact]
    public void InMemory_OfSettingsWithoutAStore_IsUnchanged()
    {
        var s = new Settings { Model = InteriorModel.Bnp1, Bnp1Powder = _ => null };
        Assert.Same(s, Bnp1PowderStore.InMemory(s, TestContext.Current.CancellationToken));
    }
}
