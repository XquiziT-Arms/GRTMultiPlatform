// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>BNP1 mode's two powder values (base and Ba) in the propellant panel: shown only in BNP1 mode, edits kept
/// in the load (one undo step) and recomputed; Kolbe's defaults and the User lines stay as they are. GRT's propellant fields stay as they are.</summary>
public sealed class Bnp1PowderPanelTests : IDisposable
{
    static readonly PowderName Key = new("Maker", "Powder");
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    int _computes;

    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); }

    sealed record Rig(MainWindowViewModel Main, DocumentViewModel Tab, Bnp1PowderStore Store, LoadDocument Doc, Workspace Ws);

    Rig MakeRig(double qex = 3500)
    {
        var dir = Directory.CreateTempSubdirectory("grt-bnp1-panel-").FullName;
        var store = Bnp1PowderStore.Load(Path.Combine(dir, "bnp1-powders.json"));
        var ws = new Workspace(new Settings { Bnp1Powder = store.Resolve }, TimeSpan.FromMilliseconds(20), (x, s) => { Interlocked.Increment(ref _computes); return LadderDriver.Compute(x, s); });
        _own.Add(ws);
        var doc = ws.New();
        doc.Set("propellant", "mname", Key.Maker);
        doc.Set("propellant", "pname", Key.Name);
        doc.SetNumber("propellant", "Qex", qex, "kJ/kg");
        var main = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a()) { Bnp1Store = store };
        _own.Add(main);
        return new(main, main.Tabs.Single(t => t.Document == doc), store, doc, ws);
    }

    /// <summary>Seeds the rig's load as a BNP1 compute would (kept in memory with the load, not saved).</summary>
    static void Seed(Rig r, Bnp1Base b, double ba)
    {
        r.Store.SeedFunc = _ => new Bnp1Powder(b, ba, true);
        Assert.Equal(ba, r.Store.Resolve(r.Doc.Snapshot())!.Ba);
    }

    /// <summary>A stored Ba (1/(s·at)) as the box shows it: the book's 1/(s·bar).</summary>
    static string Ba(double v) => Grt.App.Fields.FieldCatalog.ShowConstant(Bnp1Book.ToBookBa(v), CultureInfo.InvariantCulture);   // 5 decimals

    /// <summary>The load's own Ba; null when it runs with the powder's default, User line or seed.</summary>
    static Bnp1Entry? Own(Rig r) => Bnp1LoadBa.Read(r.Doc.Snapshot());

    static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 500 && !done(); i++) await Task.Delay(20);
        Assert.True(done());
    }

    [Fact]
    public void Panel_HidesBnp1Fields_InGrtMode()
    {
        var r = MakeRig();
        Assert.False(r.Tab.Bnp1Panel.IsVisible);
        r.Main.Bnp1Model = true;
        Assert.True(r.Tab.Bnp1Panel.IsVisible);
        r.Main.Bnp1Model = false;
        Assert.False(r.Tab.Bnp1Panel.IsVisible);
        Assert.Contains(r.Tab.Bnp1Panel, r.Tab.PropellantShownRows);
        Assert.Contains(r.Tab.Bnp1Panel, r.Tab.CompactShownRows);
        Assert.DoesNotContain(r.Tab.Bnp1Panel, r.Tab.PropellantRows);   // GRT's lists are GRT's
        Assert.DoesNotContain(r.Tab.Bnp1Panel, r.Tab.CompactRows);
    }

    [Fact]
    public void Panel_ShowsDefaultBaseAndBlankBa_WithoutAnEntry()
    {
        var single = MakeRig(3500);
        Assert.Equal(0, single.Tab.Bnp1Panel.BaseIndex);
        Assert.Equal("", single.Tab.Bnp1Panel.BaText);
        Assert.Equal("", single.Tab.Bnp1Panel.SourceNote);
        var dbl = MakeRig(4500);
        Assert.Equal(1, dbl.Tab.Bnp1Panel.BaseIndex);
    }

    [Fact]
    public void Panel_ShowsSeededEntry()
    {
        var r = MakeRig();
        Seed(r, Bnp1Base.Double, 2.5e-8);
        r.Tab.Bnp1Panel.Refresh();
        Assert.Equal(1, r.Tab.Bnp1Panel.BaseIndex);
        Assert.Equal(Ba(2.5e-8), r.Tab.Bnp1Panel.BaText);
        Assert.Equal("(seeded from Gordon's Reloading Tool for this load)", r.Tab.Bnp1Panel.SourceNote);
        r.Store.Set(Key, new Bnp1Entry(Bnp1Base.Single, 3e-8, "fitted", null, DateTime.UtcNow));
        r.Tab.Bnp1Panel.Refresh();
        Assert.Equal(Ba(2.5e-8), r.Tab.Bnp1Panel.BaText);   // a line added later leaves the load on its seed
        Assert.Equal("(seeded from Gordon's Reloading Tool for this load)", r.Tab.Bnp1Panel.SourceNote);
    }

    [Fact]
    public void Panel_WithoutADefaultOrASeed_ShowsTheNewestUserLine()
    {
        var r = MakeRig();
        r.Store.Set(Key, new Bnp1Entry(Bnp1Base.Single, 3e-8, "fitted", null, DateTime.UtcNow));
        r.Tab.Bnp1Panel.Refresh();
        Assert.Equal("(fitted)", r.Tab.Bnp1Panel.SourceNote);
        r.Store.Set(Key, new Bnp1Entry(Bnp1Base.Single, 3e-8, "user", null, DateTime.UtcNow));
        r.Tab.Bnp1Panel.Refresh();
        Assert.Equal("", r.Tab.Bnp1Panel.SourceNote);
    }

    /// <summary>The note and tooltip say where a starting Ba comes from: a maker's or Lyman's load data or Kolbe's book
    /// less 3%. With an own Ba, the tooltip says which one clearing the box goes back to.</summary>
    [Theory]
    [InlineData("Hodgdon", "Varget", "Label_Bnp1SourceHodgdon", "Bnp1_HodgdonTip", "Bnp1_BaClearHodgdonTip")]
    [InlineData("Vihtavuori", "20N29", "Label_Bnp1SourceVihtavuori", "Bnp1_VihtavuoriTip", "Bnp1_BaClearVihtavuoriTip")]
    [InlineData("Vihtavuori", "N150", "Label_Bnp1SourceVihtavuori", "Bnp1_VihtavuoriTip", "Bnp1_BaClearVihtavuoriTip")]
    [InlineData("IMR", "4064", "Label_Bnp1SourceHodgdon", "Bnp1_HodgdonTip", "Bnp1_BaClearHodgdonTip")]
    [InlineData("Alliant", "Reloder 7", "Label_Bnp1SourceLyman", "Bnp1_LymanTip", "Bnp1_BaClearLymanTip")]
    [InlineData("Alliant", "Reloder 15", "Label_Bnp1SourceAlliant", "Bnp1_AlliantTip", "Bnp1_BaClearAlliantTip")]
    [InlineData("Ramshot", "Hunter", "Label_Bnp1SourceWestern", "Bnp1_WesternTip", "Bnp1_BaClearWesternTip")]
    [InlineData("Lovex", "S065-01", "Label_Bnp1SourceExplosia", "Bnp1_ExplosiaTip", "Bnp1_BaClearExplosiaTip")]
    [InlineData("ADI", "AR 2206H", "Label_Bnp1SourceAdi", "Bnp1_AdiTip", "Bnp1_BaClearAdiTip")]
    [InlineData("ReloadSwiss", "RS 60", "Label_Bnp1SourceReloadSwiss", "Bnp1_ReloadSwissTip", "Bnp1_BaClearReloadSwissTip")]
    [InlineData("Vectan", "Tubal 7000", "Label_Bnp1SourceVectan", "Bnp1_VectanTip", "Bnp1_BaClearVectanTip")]
    [InlineData("Somchem", "S321", "Label_Bnp1SourceSomchem", "Bnp1_SomchemTip", "Bnp1_BaClearSomchemTip")]
    [InlineData("Norma", "203B", "Label_Bnp1SourceBookLess", "Bnp1_BookLessTip", "Bnp1_BaClearBookLessTip")]
    public void Panel_SaysWhereAStartingBaComesFrom(string maker, string name, string note, string tip, string clearTip)
    {
        var r = MakeRig();
        r.Doc.Set("propellant", "mname", maker);
        r.Doc.Set("propellant", "pname", name);
        var key = new PowderName(maker, name);
        var start = Bnp1Book.Get(key)!;
        r.Tab.Bnp1Panel.Refresh();
        Assert.Equal(Ba(start.Ba), r.Tab.Bnp1Panel.BaText);
        Assert.Equal(Strings.Get(note), r.Tab.Bnp1Panel.SourceNote);
        Assert.Equal(Strings.Format(tip, start.FittedFrom!), r.Tab.Bnp1Panel.Tip);
        Assert.Equal(Strings.Get("Bnp1_UsedDefault"), r.Tab.Bnp1Panel.UsedText);
        r.Tab.Bnp1Panel.BaText = "0.5";
        Assert.Equal("(this load's)", r.Tab.Bnp1Panel.SourceNote);
        Assert.Equal(Strings.Get("Bnp1_LoadBaTip") + "\n" + Strings.Get(clearTip), r.Tab.Bnp1Panel.Tip);
        Assert.Empty(r.Store.Lines(key));
    }

    /// <summary>A powder Kolbe's book does not list says so under its load data note; with an own Ba the
    /// remark goes.</summary>
    [Theory]
    [InlineData("Accurate", "4350", "Label_Bnp1SourceWestern", "Bnp1_WesternTip")]
    [InlineData("RWS-Rottweil", "R903", "Label_Bnp1SourceRws", "Bnp1_RwsTip")]
    [InlineData("Shooters World", "Precision (S062-02)", "Label_Bnp1SourceShootersWorld", "Bnp1_ShootersWorldTip")]
    [InlineData("Somchem", "S355", "Label_Bnp1SourceSomchem", "Bnp1_SomchemTip")]
    [InlineData("Hodgdon", "H110", "Label_Bnp1SourceHodgdon", "Bnp1_HodgdonTip")]
    public void Panel_SaysWhenAPowderIsNotInTheBook(string maker, string name, string note, string tip)
    {
        var r = MakeRig();
        r.Doc.Set("propellant", "mname", maker);
        r.Doc.Set("propellant", "pname", name);
        var start = Bnp1Book.Get(new PowderName(maker, name))!;
        r.Tab.Bnp1Panel.Refresh();
        Assert.Equal(Ba(start.Ba), r.Tab.Bnp1Panel.BaText);
        Assert.Equal(Strings.Get(note), r.Tab.Bnp1Panel.SourceNote);
        Assert.Equal(Strings.Format(tip, start.FittedFrom!) + "\n" + Strings.Get("Bnp1_NotInBookTip"), r.Tab.Bnp1Panel.Tip);
        r.Tab.Bnp1Panel.BaText = "0.5";
        Assert.DoesNotContain(Strings.Get("Bnp1_NotInBookTip"), r.Tab.Bnp1Panel.Tip);
    }

    /// <summary>The seed goes with the load. Another barrel is another load: the panel drops the seed
    /// at once (the next compute seeds that load), and going back shows the first seed again.</summary>
    [Fact]
    public void Panel_SeedFollowsTheLoad_NotThePowder()
    {
        var r = MakeRig();
        r.Main.Bnp1Model = true;
        r.Doc.SetNumber("gun", "xe", 800, "mm");
        Seed(r, Bnp1Base.Double, 2.5e-8);
        // Only the 800 mm load has a seed: the fake gives every load the same Ba, so the 610 mm load's background
        // compute (20 ms after the edit) would otherwise seed it too and race the checks below on a busy machine.
        r.Store.SeedFunc = _ => null;
        Assert.Equal(Ba(2.5e-8), r.Tab.Bnp1Panel.BaText);
        r.Doc.SetNumber("gun", "xe", 610, "mm");
        Assert.Equal("", r.Tab.Bnp1Panel.BaText);   // not this load's seed
        Assert.Equal("", r.Tab.Bnp1Panel.SourceNote);
        r.Doc.SetNumber("gun", "xe", 800, "mm");
        Assert.Equal(Ba(2.5e-8), r.Tab.Bnp1Panel.BaText);
        Assert.Null(r.Store.Get(Key));
    }

    /// <summary>A "seeded from GRT" entry saved by an earlier version is not shown or used: it pinned one load's Ba.</summary>
    [Fact]
    public void Panel_IgnoresAnOldSavedSeed()
    {
        var r = MakeRig();
        r.Store.Set(Key, new Bnp1Entry(Bnp1Base.Double, 2.5e-8, Bnp1Entry.SeededSource, "a.grtload", DateTime.UtcNow));
        r.Tab.Bnp1Panel.Refresh();
        Assert.Equal("", r.Tab.Bnp1Panel.BaText);
        Assert.Equal("", r.Tab.Bnp1Panel.SourceNote);
    }

    [Fact]
    public async Task EditBa_GoesIntoTheLoad_AndRecomputes()
    {
        var r = MakeRig();
        Seed(r, Bnp1Base.Double, 2.5e-8);
        r.Main.Bnp1Model = true;
        await Task.Delay(300, TestContext.Current.CancellationToken);
        int before = _computes;
        r.Tab.Bnp1Panel.BaText = "4.5e-8";
        var e = Own(r)!;
        Assert.Null(r.Store.Get(Key));   // The list is changed in the list only
        Assert.Equal(Bnp1Book.FromBookBa(4.5e-8), e.Ba, 15);   // typed per bar, stored per at
        Assert.Equal("user", e.Source);
        Assert.Equal(Bnp1Base.Double, e.Base);
        Assert.False(r.Tab.Bnp1Panel.IsInvalid);
        Assert.Equal(Strings.Get("Label_Bnp1SourceLoad"), r.Tab.Bnp1Panel.SourceNote);   // The load keeps it
        await Until(() => _computes > before);
    }

    [Fact]
    public async Task ClearingBa_DropsTheEdit_SoGrtSeedsItAgain()   // Beside Ctrl+Z, this is the way back
    {
        var r = MakeRig();
        Bnp1LoadBa.Set(r.Doc, new Bnp1Entry(Bnp1Base.Double, 2.5e-8, "user", null, DateTime.UtcNow));
        r.Main.Bnp1Model = true;
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Contains("Clear", r.Tab.Bnp1Panel.Tip);
        int before = _computes;
        r.Tab.Bnp1Panel.BaText = " ";
        Assert.Null(Own(r));
        Assert.False(r.Tab.Bnp1Panel.IsInvalid);
        await Until(() => _computes > before);
    }

    [Fact]
    public void ClearingBa_WithoutAnEntry_IsNoError()
    {
        var r = MakeRig();
        r.Tab.Bnp1Panel.BaText = "";
        Assert.False(r.Tab.Bnp1Panel.IsInvalid);
        Assert.Null(r.Store.Get(Key));
    }

    [Fact]
    public void EditBa_AcceptsGermanComma_LikeGrtsBa()
    {
        var r = MakeRig();
        r.Tab.Bnp1Panel.BaText = "2,5e-8";
        Assert.Equal(Bnp1Book.FromBookBa(2.5e-8), Own(r)!.Ba, 15);
    }

    [Fact]
    public void EditBase_GoesIntoTheLoad()
    {
        var r = MakeRig();
        Seed(r, Bnp1Base.Single, 2.5e-8);
        r.Tab.Bnp1Panel.Refresh();
        r.Tab.Bnp1Panel.BaseIndex = 1;   // keeps the seeded Ba with the user's base
        var e = Own(r)!;
        Assert.Null(r.Store.Get(Key));
        Assert.Equal(Bnp1Base.Double, e.Base);
        Assert.Equal(2.5e-8, e.Ba);
        Assert.Equal("user", e.Source);
        Assert.Equal(1, r.Tab.Bnp1Panel.BaseIndex);
    }

    // The Ba box shows at most 5 decimals; a Ba typed with more is saved in full, typing back what is
    // shown keeps the saved value.
    [Fact]
    public void BaShowsFiveDecimals_TypedDecimalsKept()
    {
        var r = MakeRig();
        r.Tab.Bnp1Panel.Refresh();
        r.Tab.Bnp1Panel.BaText = "0.3781234";
        Assert.Equal(Bnp1Book.FromBookBa(0.3781234), Own(r)!.Ba, 12);
        r.Tab.Bnp1Panel.Refresh();
        Assert.Equal("0.37812", r.Tab.Bnp1Panel.BaText);
        r.Tab.Bnp1Panel.BaText = "0.3781";
        r.Tab.Bnp1Panel.BaText = "0.37812";
        Assert.Equal(Bnp1Book.FromBookBa(0.37812), Own(r)!.Ba, 12);
        r.Tab.Bnp1Panel.Refresh();
        r.Tab.Bnp1Panel.BaText = "0.37812";   // already shown: nothing changes
        Assert.Equal(Bnp1Book.FromBookBa(0.37812), Own(r)!.Ba, 12);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1e-8")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public void EditBa_RejectsBadInput_KeepsTheOldEntry(string text)
    {
        var r = MakeRig();
        Seed(r, Bnp1Base.Double, 0.37);   // a real Ba: 2.5e-8 shows as "0" at 5 decimals, so typing "0" changed nothing
        r.Tab.Bnp1Panel.Refresh();
        r.Tab.Bnp1Panel.BaText = text;
        Assert.Null(r.Store.Get(Key));
        Assert.Equal(0.37, r.Store.SeededFor(r.Doc.Snapshot())!.Ba);
        Assert.True(r.Tab.Bnp1Panel.IsInvalid);
    }

    [Fact]
    public void GrtGrid_Unchanged_InBnp1Mode()
    {
        var r = MakeRig();
        r.Doc.SetNumber("propellant", "Ba", 0.0123, "");
        string[] names = ["Qex", "k", "Ba", "a0", "z1", "z2", "pc", "pcd", "pt", "mc"];
        List<(string, string, bool)> Snap() => r.Tab.PropellantRows.OfType<FieldViewModel>()
            .Where(f => names.Contains(f.Def.Name)).Select(f => (f.Def.Name, f.Text, f.IsShown)).ToList();
        var grt = Snap();
        Assert.Equal(names.Length, grt.Count);
        r.Main.Bnp1Model = true;
        r.Tab.Bnp1Panel.BaText = "3e-8";
        Assert.Equal(grt, Snap());
        Assert.Equal(0.0123, r.Doc.GetNumber("propellant", "Ba"));
    }

    /// <summary>A rig on a real load, so the first BNP1 compute can seed. Counts the store's Changed events.</summary>
    (Rig Rig, Func<int> Changes) SampleRig()
    {
        var dir = Directory.CreateTempSubdirectory("grt-bnp1-seed-").FullName;
        var store = Bnp1PowderStore.Load(Path.Combine(dir, "bnp1-powders.json"));
        int changes = 0;
        store.Changed += () => Interlocked.Increment(ref changes);
        var ws = new Workspace(new Settings { Bnp1Powder = store.Resolve }, TimeSpan.FromMilliseconds(20), (x, s) => { Interlocked.Increment(ref _computes); return LadderDriver.Compute(x, s); });
        _own.Add(ws);
        var doc = ws.Open(Samples.NotInBook(Samples.First, dir));   // seeded, not a book powder
        var main = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a()) { Bnp1Store = store };
        _own.Add(main);
        return (new(main, main.Tabs.Single(t => t.Document == doc), store, doc, ws), () => Volatile.Read(ref changes));
    }

    [SampleFact]
    public async Task FirstBnp1Compute_Seeds_AndThePanelFillsIn_AndRecomputesSettle()
    {
        var (r, changes) = SampleRig();
        r.Main.Bnp1Model = true;
        await Until(() => r.Tab.Bnp1Panel.BaText.Length > 0);   // fails without the Changed -> panel refresh in MainWindowViewModel
        Assert.Equal("(seeded from Gordon's Reloading Tool for this load)", r.Tab.Bnp1Panel.SourceNote);
        double first = double.Parse(r.Tab.Bnp1Panel.BaText, CultureInfo.InvariantCulture);
        Assert.True(first > 0);
        await Task.Delay(800);
        int settled = _computes;
        await Task.Delay(800);
        Assert.Equal(settled, _computes);   // the seed's recompute finds the seed: no more seeds, no more Changed
        Assert.Equal(1, changes());
        Assert.Null(r.Store.Get(PowderModel.From(r.Doc.Snapshot()).Key));   // never saved

        // A shorter barrel is seeded again, to GRT's speed for that barrel
        r.Doc.SetNumber("gun", "xe", r.Doc.GetNumber("gun", "xe") * 0.75, r.Doc.UnitOf("gun", "xe") ?? "");
        await Until(() => r.Tab.Bnp1Panel.BaText.Length > 0 && changes() == 2);
        Assert.NotEqual(first, double.Parse(r.Tab.Bnp1Panel.BaText, CultureInfo.InvariantCulture));
        Assert.Equal("(seeded from Gordon's Reloading Tool for this load)", r.Tab.Bnp1Panel.SourceNote);
    }

    /// <summary>A BNP1 compute puts the load's seed in the load, so its next save keeps
    /// it in the .grtload; not an edit (nothing to save or undo for it alone). GRT mode leaves the load alone.</summary>
    [Fact]
    public async Task Bnp1Compute_PutsTheSeedInTheLoad_NotAnEdit()
    {
        var r = MakeRig();
        r.Store.SeedFunc = _ => new Bnp1Powder(Bnp1Base.Single, 3e-8, true);
        var path = Path.Combine(Directory.CreateTempSubdirectory("grt-bnp1-seedfile-").FullName, "x.grtload");
        GrtLoadFile.Save(r.Doc, path);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Null(r.Doc.Get("propellant", "bnp1ba"));   // GRT mode
        r.Main.Bnp1Model = true;
        await Until(() => r.Doc.Get("propellant", "bnp1ba") != null);
        Assert.Equal(3e-8, double.Parse(r.Doc.Get("propellant", "bnp1ba")!, CultureInfo.InvariantCulture));
        Assert.Equal("Single", r.Doc.Get("propellant", "bnp1base"));
        Assert.False(r.Doc.Changed);
        GrtLoadFile.Save(r.Doc, path);
        Assert.Contains("bnp1ba", File.ReadAllText(path));
        Assert.Null(r.Store.Get(Key));
    }

    [Fact]
    public async Task FailedSeed_FiresNoChanged_AndNoExtraRecompute()
    {
        var r = MakeRig();   // an empty load: GRT can't run it, so the seed fails
        int changes = 0;
        r.Store.Changed += () => Interlocked.Increment(ref changes);
        r.Main.Bnp1Model = true;
        await Task.Delay(800, TestContext.Current.CancellationToken);
        int settled = _computes;
        Assert.True(settled > 0);
        await Task.Delay(800, TestContext.Current.CancellationToken);
        Assert.Equal(settled, _computes);
        Assert.Equal(0, changes);
        Assert.Null(r.Store.Get(Key));
    }

    [Fact]
    public void EditBase_WithoutEntry_ExplainsOnTheBaseBox()
    {
        var r = MakeRig();
        r.Tab.Bnp1Panel.BaseIndex = 1;
        Assert.Equal(Strings.Get("Bnp1_NoEntryYet"), r.Tab.Bnp1Panel.BaseProblem);
        Assert.False(r.Tab.Bnp1Panel.IsInvalid);
        Assert.Null(r.Store.Get(Key));
    }
}
