// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>The Kolbe powders list's data: every powder with the Ba it starts from, your own
/// entries beside the starting value, several dropped in one save, and the old "seeded from GRT" lines hidden and
/// removable.</summary>
public sealed class KolbePowderListTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "grt-test-" + Guid.NewGuid().ToString("N"));

    public KolbePowderListTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    string File(string json)
    {
        var path = Path.Combine(dir, Guid.NewGuid().ToString("N"), "bnp1-powders.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, json);
        return path;
    }

    static readonly PowderName N170 = new("Vihtavuori", "N170");
    static readonly PowderName N140 = new("Vihtavuori", "N140");
    static readonly PowderName NoBook = new("Nobody", "Powder X");

    /// <summary>Your N170 (0.458 per bar typed, 0.44914457 per at kept), a fitted N140 and an old seeded entry.</summary>
    const string Mixed = """
        { "Version": 1, "Powders": {
          "vihtavuori|n170": { "Base": "Single", "Ba": 0.44914457, "Source": "user", "FittedFrom": null, "Date": "2026-12-09T10:00:00Z" },
          "vihtavuori|n140": { "Base": "Single", "Ba": 0.5, "Source": "fitted", "FittedFrom": "load.grtload", "Date": "2026-12-08T10:00:00Z" },
          "nobody|old seed": { "Base": "Double", "Ba": 0.3, "Source": "seeded from GRT", "FittedFrom": null, "Date": "2026-11-01T10:00:00Z" }
        } }
        """;

    [Fact]
    public void Rows_ShowEachPowdersBa_WithYoursBesideTheStartingValue()
    {
        var store = Bnp1PowderStore.Load(File(Mixed));
        var rows = Bnp1PowderList.Rows([(N170, 3800), (N140, 3800), (NoBook, 4200), (new("vihtavuori", "n170"), 3800)], store);
        Assert.Equal(5, rows.Count);   // each powder once, any case: two defaults, your two lines, one without a default
        var both = rows.Where(r => r.Powder.Equals(N170)).ToList();
        Assert.True(both.Count == 2 && both[0] is { Own: null, IsDefault: true } && both[0].Shown == both[0].Starting);   // the default first
        var n170 = both[1];
        Assert.False(n170.IsDefault);
        Assert.Equal(both[0].Key, n170.Key);
        Assert.Equal(rows.Count, rows.Select(r => r.RowKey).Distinct().Count());
        Assert.Equal("user", n170.Own!.Source);
        Assert.Equal(0.44914457, n170.Shown!.Ba, 12);
        Assert.Equal(Bnp1Entry.VihtavuoriSource, n170.Starting!.Source);   // the default stays visible
        Assert.Equal("fitted", rows.Single(r => r.Powder.Equals(N140) && r.Own is not null).Own!.Source);
        var none = rows.Single(r => r.Powder.Equals(NoBook));
        Assert.Null(none.Shown);   // seeded per load
        Assert.Equal(Bnp1Base.Double, none.Base);   // the Qex rule's base
        Assert.DoesNotContain(rows, r => r.Powder.Name.Contains("seed", StringComparison.OrdinalIgnoreCase));   // old seeded: not listed
    }

    [Fact]
    public void Rows_ListYourEntryForAPowderNoListHas()
    {
        var store = Bnp1PowderStore.Load(File(Mixed));
        var rows = Bnp1PowderList.Rows([], store);
        Assert.Equal(["n140", "n140", "n170", "n170"], rows.Select(r => r.Powder.Name));   // the default and your line
        Assert.Equal([false, true, false, true], rows.Select(r => r.Own is not null));
        Assert.All(rows, r => Assert.Equal("vihtavuori", r.Powder.Maker));
    }

    [Fact]
    public void Rows_EveryBookPowderHasAStartingValueWithASource()
    {
        var store = Bnp1PowderStore.Load(File("""{ "Version": 1, "Powders": {} }"""));
        var book = Bnp1Book.All.Keys.Select(k => new PowderName(k[..k.IndexOf('|')], k[(k.IndexOf('|') + 1)..])).ToList();
        var rows = Bnp1PowderList.Rows(book.Select(p => (p, 3800.0)), store);
        Assert.Equal(book.Count, rows.Count);
        Assert.All(rows, r => Assert.True(Bnp1Book.IsStarting(r.Starting) && r.Own is null && r.Shown == r.Starting, r.Powder.ToString()));
        Assert.Contains(rows, r => r.Starting!.Source == Bnp1Entry.BookLessSource);
        Assert.Contains(rows, r => r.Starting!.Source == Bnp1Entry.HodgdonSource);
    }

    [Fact]
    public void RemoveSeveral_DropsThemInOneSave_AndTellsOnce()
    {
        var path = File(Mixed);
        var store = Bnp1PowderStore.Load(path);
        int changed = 0;
        store.Changed += () => changed++;
        Assert.Equal(2, store.Remove([N170, N140, NoBook]));
        Assert.Equal(1, changed);
        Assert.Empty(store.OwnEntries());
        var reread = Bnp1PowderStore.Load(path);
        Assert.Null(reread.Saved("vihtavuori|n170"));
        Assert.Null(reread.Saved("vihtavuori|n140"));
        Assert.Equal(1, reread.OldSeededCount());   // Back to starting value leaves the old seeded line alone
        Assert.Equal(Bnp1Entry.VihtavuoriSource, reread.Get(N170)!.Source);   // the starting value again
    }

    [Fact]
    public void OldSeededEntries_AreCounted_AndRemovedAlone()
    {
        var path = File(Mixed);
        var store = Bnp1PowderStore.Load(path);
        Assert.Equal(1, store.OldSeededCount());
        Assert.Equal(2, store.OwnEntries().Count);
        Assert.Equal(1, store.RemoveOldSeeded());
        Assert.Equal(0, store.OldSeededCount());
        Assert.Equal(0, store.RemoveOldSeeded());
        var text = System.IO.File.ReadAllText(path);
        Assert.DoesNotContain("seeded from GRT", text);
        Assert.Contains("vihtavuori|n170", text);
        Assert.Contains("vihtavuori|n140", text);
        Assert.Equal(2, Bnp1PowderStore.Load(path).OwnEntries().Count);
    }

    [Fact]
    public void Rows_LeaveOutTheUsersOwnPropellants_UntilTheyHaveAKolbeLine()
    {
        var store = Bnp1PowderStore.Load(Path.Combine(dir, "own", "bnp1-powders.json"));
        var own = new PowderName("Nobody", "Powder X (fitted 2026-12-16)");
        var user = new HashSet<PowderName> { own };
        Assert.DoesNotContain(Bnp1PowderList.Rows([], store, null, user), r => r.Powder.Equals(own));
        store.SetLine(own, new Bnp1Entry(Bnp1Base.Single, 0.6, "fitted", null, DateTime.UtcNow));
        var row = Assert.Single(Bnp1PowderList.Rows([], store, null, user), r => r.Powder.Equals(own));
        Assert.Equal("Powder X (fitted 2026-12-16)", row.Powder.Name);
        Assert.True(row.IsUserPropellant);
        Assert.NotNull(row.Own);
    }

    [Fact]
    public void Powders_WithoutADatabase_AreNone()
    {
        using var db = ReloadingDb.Open(Path.Combine(dir, "no-such.db"));
        Assert.Empty(Bnp1PowderList.Powders(db));
    }
}
