// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>A load whose powder has the user's own Kolbe Ba gave other results on another
/// computer, as that Ba lived only in the user's bnp1-powders.json. The .grtload now keeps its own Ba (Bnp1LoadBa).</summary>
public sealed class LoadOwnBaTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "grt-test-" + Guid.NewGuid().ToString("N"));

    public LoadOwnBaTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    string In(string name) => Path.Combine(dir, name);

    /// <summary>A store in a user folder of its own; a seed is refused unless <paramref name="seed"/> is given.</summary>
    Bnp1PowderStore Store(Func<XDocument, Bnp1Powder?>? seed = null)
    {
        var s = Bnp1PowderStore.Load(In(Guid.NewGuid().ToString("N") + "/bnp1-powders.json"));
        s.SeedFunc = seed ?? (_ => throw new InvalidOperationException("must not seed"));
        return s;
    }

    /// <summary>A sample load saved and opened again; its powder has a starting value in Kolbe's book list, unless
    /// <paramref name="notInBook"/>.</summary>
    LoadDocument Open(bool notInBook = false, string name = "load.grtload")
    {
        var x = XDocument.Load(Repo.Load("006 "));
        if (notInBook) x = Repo.NotInBook(x);
        var path = In(name);
        GrtLoadFile.Write(x, path);
        return GrtLoadFile.Open(path);
    }

    static PowderName Key(LoadDocument d) => PowderModel.From(d.Snapshot()).Key;
    static Settings Kolbe(Bnp1PowderStore s) => new() { Model = InteriorModel.Bnp1, Bnp1Powder = s.Resolve };
    static long Bits(double v) => BitConverter.DoubleToInt64Bits(v);

    /// <summary>The default is what a load starts on; a User line is used by the loads it was
    /// picked for.</summary>
    [SampleFact]
    public void Precedence_LoadsOwn_ThenDefault_NotTheNewestUserLine()
    {
        var doc = Open();
        var s = Store();
        var starting = s.Get(Key(doc));
        Assert.NotNull(starting);
        Assert.False(Bnp1LoadBa.Keeps(starting!.Source));   // a starting value, not saved
        Assert.Equal(starting.Ba, s.Resolve(doc.Snapshot())!.Ba);
        Assert.False(s.KeepBaIn(doc));   // a starting value is not kept in the load

        var line = s.SetLine(Key(doc), new Bnp1Entry(Bnp1Base.Double, 8e-9, "fitted", "test", DateTime.UtcNow) { Name = "Krieger-1" });
        Assert.Equal(starting.Ba, s.Resolve(doc.Snapshot())!.Ba);   // until it is picked
        Assert.False(s.KeepBaIn(doc));

        Bnp1LoadBa.Set(doc, line);
        Assert.Equal(new Bnp1Entry(Bnp1Base.Double, 8e-9, "fitted", null, DateTime.MinValue) { Name = "Krieger-1" }, Bnp1LoadBa.Read(doc.Snapshot()));
        Assert.Equal(new Bnp1Powder(Bnp1Base.Double, 8e-9), s.Resolve(doc.Snapshot()));

        // the line changes: the load keeps its own
        s.SetLine(Key(doc), line with { Ba = 9e-9 });
        Assert.Equal(new Bnp1Powder(Bnp1Base.Double, 8e-9), s.Resolve(doc.Snapshot()));
        Assert.Equal(new Bnp1Powder(Bnp1Base.Double, 8e-9), s.Resolve(doc.Snapshot(), persist: false, TestContext.Current.CancellationToken));
        Assert.False(s.KeepBaIn(doc));
        Bnp1LoadBa.Remove(doc);   // the default picked
        Assert.Equal(starting.Ba, s.Resolve(doc.Snapshot())!.Ba);
    }

    /// <summary>A powder without a default: its newest User line, which the load then keeps (a measured Ba beats a seed).</summary>
    [SampleFact]
    public void Precedence_NoDefault_TheNewestUserLine_KeptInTheLoad()
    {
        var doc = Open(notInBook: true);
        var s = Store();
        s.SetLine(Key(doc), new Bnp1Entry(Bnp1Base.Single, 7e-9, "user", null, DateTime.UtcNow.AddDays(-1)) { Name = "Old" });
        s.SetLine(Key(doc), new Bnp1Entry(Bnp1Base.Double, 8e-9, "fitted", "test", DateTime.UtcNow) { Name = "New" });
        Assert.Equal(8e-9, s.Resolve(doc.Snapshot())!.Ba);
        Assert.True(s.KeepBaIn(doc));
        Assert.False(doc.Changed);   // like a seed: no "save changes?", no undo step
        Assert.False(doc.CanUndo);
        Assert.Equal(new Bnp1Entry(Bnp1Base.Double, 8e-9, "fitted", null, DateTime.MinValue) { Name = "New" }, Bnp1LoadBa.Read(doc.Snapshot()));

        s.SetLine(Key(doc), new Bnp1Entry(Bnp1Base.Single, 9e-9, "user", null, DateTime.UtcNow.AddDays(1)) { Name = "Newer" });
        Assert.Equal(new Bnp1Powder(Bnp1Base.Double, 8e-9), s.Resolve(doc.Snapshot()));
        Assert.False(s.KeepBaIn(doc));
    }

    [SampleFact]
    public void Precedence_LoadsOwn_BeforeASeed()
    {
        var doc = Open(notInBook: true);
        int seeds = 0;
        var s = Store(_ => { seeds++; return new Bnp1Powder(Bnp1Base.Single, 5e-9, true); });
        Assert.Equal(5e-9, s.Resolve(doc.Snapshot())!.Ba);
        Assert.Equal(1, seeds);
        Bnp1LoadBa.Set(doc, new Bnp1Entry(Bnp1Base.Double, 6e-9, "user", null, DateTime.UtcNow));
        Assert.Equal(new Bnp1Powder(Bnp1Base.Double, 6e-9), s.Resolve(doc.Snapshot()));
        Assert.Null(s.SeededFor(doc.Snapshot()));
        Assert.False(s.KeepSeedIn(doc));   // no seed beside the load's own Ba
        Assert.Null(doc.Get(Bnp1LoadSeed.Section, Bnp1LoadSeed.BaName));
        Assert.Equal(1, seeds);
    }

    [SampleFact]
    public void SaveAndOpen_OnAnotherComputer_GivesTheSameResults()
    {
        var doc = Open(notInBook: true);
        var mine = Store();
        mine.Set(Key(doc), new Bnp1Entry(Bnp1Base.Single, 0.42, "user", null, DateTime.UtcNow));
        var r0 = Interior.Run(doc.Snapshot(), Kolbe(mine));
        Assert.True(r0.MuzzleVelocity > 0);
        Assert.True(mine.KeepBaIn(doc));
        var path = In("saved.grtload");
        GrtLoadFile.Save(doc, path);

        var other = Store(_ => new Bnp1Powder(Bnp1Base.Single, 0.55, true));   // another user folder: no line for this powder
        var opened = GrtLoadFile.Open(path);
        Assert.Equal(new Bnp1Entry(Bnp1Base.Single, 0.42, "user", null, DateTime.MinValue), Bnp1LoadBa.Read(opened.Snapshot()));
        Assert.False(opened.Changed);
        var r1 = Interior.Run(opened.Snapshot(), Kolbe(other));
        Assert.Equal(Bits(r0.MuzzleVelocity), Bits(r1.MuzzleVelocity));
        Assert.Equal(Bits(r0.MaxPressure), Bits(r1.MaxPressure));
        Assert.Null(other.Saved(Bnp1PowderStore.KeyOf(Key(opened))));   // the other user's powders are not touched

        // without the load's own Ba the other computer gave other results (the bug)
        var bare = Interior.Run(Repo.NotInBook(XDocument.Load(Repo.Load("006 "))), Kolbe(other));
        Assert.NotEqual(Bits(r0.MuzzleVelocity), Bits(bare.MuzzleVelocity));
    }

    /// <summary>Gordon's Reloading Tool drops inputs it doesn't know but keeps notes: the GMP fields note brings the
    /// load's own Ba back.</summary>
    [SampleFact]
    public void SavedByGordonsReloadingTool_TheNoteBringsTheLoadsBaBack()
    {
        var doc = Open(notInBook: true);
        var s = Store();
        s.Set(Key(doc), new Bnp1Entry(Bnp1Base.Double, 7e-9, "fitted", "x", DateTime.UtcNow));
        Assert.True(s.KeepBaIn(doc));
        var path = In("grt.grtload");
        GrtLoadFile.Save(doc, path);
        var x = XDocument.Load(path);
        var note = x.Descendants("note").Single(n => Uri.UnescapeDataString((string?)n.Attribute("title") ?? "") == GmpFields.NoteTitle);
        var text = Uri.UnescapeDataString((string?)note.Attribute("text") ?? "");
        Assert.Contains("Load's Kolbe Ba: 7E-09", text);
        Assert.Contains("Load's Kolbe Ba source: fitted", text);
        x.Descendants("input").Where(i => ((string?)i.Attribute("name"))?.StartsWith("bnp1load", StringComparison.Ordinal) == true).Remove();
        x.Save(path);

        var opened = GrtLoadFile.Open(path);
        Assert.Equal(["Load's Kolbe base", "Load's Kolbe Ba", "Load's Kolbe Ba source", "Load's Kolbe Ba powder"], opened.TakeRestoredFields());
        Assert.Equal(new Bnp1Powder(Bnp1Base.Double, 7e-9), Store().Resolve(opened.Snapshot()));
    }

    [SampleFact]
    public void Typing_MarksChanged_AndIsOneUndoStep_EmptyingGoesBackToStarting()
    {
        var doc = Open();
        var s = Store();
        var starting = s.Get(Key(doc))!.Ba;
        Bnp1LoadBa.Set(doc, new Bnp1Entry(Bnp1Base.Single, 3e-9, "user", null, DateTime.UtcNow));
        Assert.True(doc.Changed);
        Assert.Equal(3e-9, s.Resolve(doc.Snapshot())!.Ba);
        doc.Undo();
        Assert.Null(Bnp1LoadBa.Read(doc.Snapshot()));   // the whole edit in one step
        Assert.Equal(starting, s.Resolve(doc.Snapshot())!.Ba);
        doc.Redo();
        Assert.Equal(3e-9, s.Resolve(doc.Snapshot())!.Ba);

        Bnp1LoadBa.Remove(doc);
        Assert.Null(Bnp1LoadBa.Read(doc.Snapshot()));
        Assert.Equal(starting, s.Resolve(doc.Snapshot())!.Ba);
        doc.Undo();
        Assert.Equal(3e-9, s.Resolve(doc.Snapshot())!.Ba);
    }

    [SampleFact]
    public void AnotherPowder_DoesNotUseTheOldPowdersBa()
    {
        var doc = Open();
        Bnp1LoadBa.Set(doc, new Bnp1Entry(Bnp1Base.Single, 3e-9, "user", null, DateTime.UtcNow));
        doc.Set("propellant", "pname", Key(doc).Name + " (other)");
        Assert.Null(Bnp1LoadBa.Read(doc.Snapshot()));
        var s = Store(_ => new Bnp1Powder(Bnp1Base.Single, 5e-9, true));
        Assert.Equal(5e-9, s.Resolve(doc.Snapshot())!.Ba);
    }

    [SampleFact]
    public void LockedDocument_IsNotTouched()
    {
        var doc = Open(notInBook: true);
        var s = Store();
        s.Set(Key(doc), new Bnp1Entry(Bnp1Base.Single, 4e-9, "user", null, DateTime.UtcNow));
        doc.Locked = true;
        Assert.False(s.KeepBaIn(doc));
        Bnp1LoadBa.Set(doc, new Bnp1Entry(Bnp1Base.Single, 3e-9, "user", null, DateTime.UtcNow));
        Assert.Null(Bnp1LoadBa.Read(doc.Snapshot()));
        doc.Locked = false;
        Assert.True(s.KeepBaIn(doc));
        doc.Locked = true;
        Bnp1LoadBa.Remove(doc);
        Assert.NotNull(Bnp1LoadBa.Read(doc.Snapshot()));
    }

    [SampleFact]
    public void OwnBaInputs_AreNotEngineInputs_GordonsModeIsBitForBit()
    {
        var doc = Open(notInBook: true);
        var before = doc.Snapshot();
        var s = Store();
        s.Set(Key(doc), new Bnp1Entry(Bnp1Base.Single, 4e-9, "user", null, DateTime.UtcNow));
        Assert.True(s.KeepBaIn(doc));
        var after = doc.Snapshot();
        Assert.Equal(LoadInputs.Fingerprint(before), LoadInputs.Fingerprint(after));
        var r0 = Interior.Run(before, new Settings());
        var r1 = Interior.Run(after, new Settings());
        Assert.Equal(Bits(r0.MuzzleVelocity), Bits(r1.MuzzleVelocity));
        Assert.Equal(Bits(r0.MaxPressure), Bits(r1.MaxPressure));
    }
}
