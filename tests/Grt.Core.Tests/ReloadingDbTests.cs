// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>Real-DB tests need GRT's encrypted DB at the repo root (gitignored). Without
/// it they return early and say so; the no-DB tests always run.</summary>
public sealed class ReloadingDbTests : IDisposable
{
    readonly ITestOutputHelper _out;
    readonly string _tmp = Directory.CreateTempSubdirectory("grtdb-").FullName;
    public ReloadingDbTests(ITestOutputHelper output) => _out = output;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    static string RealDbPath => Path.Combine(Repo.Root, "GordonsReloadingTool.db");

    ReloadingDb? Real()
    {
        if (File.Exists(RealDbPath) && Grt.DbCodec.GrtKey.HasGrtPassphrase) return ReloadingDb.Open(RealDbPath);
        _out.WriteLine($"skipped: {RealDbPath} not present, or no GRT passphrase in this build");
        return null;
    }

    [Fact]
    public void OtherKey_Reason_SaysWhenTheBuildHasNoGrtPassphrase()
    {
        // re-encrypt a test DB with a key this build doesn't have, like GRT's DB in a build without grt-db.secret
        string path = TestSupport.GrtTestDb.Create(_tmp);
        byte[] plain = Grt.DbCodec.DatabaseCodec.Decrypt(
            Grt.DbCodec.GrtKey.Derive(Grt.DbCodec.GrtKey.DefaultPassphrase), File.ReadAllBytes(path));
        File.WriteAllBytes(path, Grt.DbCodec.DatabaseCodec.Encrypt(Grt.DbCodec.GrtKey.Derive("some other key"), plain));

        using var db = ReloadingDb.Open(path);
        Assert.False(db.Available);
        Assert.Contains(Grt.DbCodec.GrtKey.HasGrtPassphrase ? "wrong key or damaged" : "built without its passphrase",
            db.Reason);
    }

    [Fact]
    public void MissingFile_NotAvailable_WithReason_NoThrow()
    {
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "none.db"));
        Assert.False(db.Available);
        Assert.Contains("not found", db.Reason);
        Assert.Empty(db.SearchPropellants("h4831"));
        Assert.Throws<InvalidOperationException>(() => db.Apply("propellant", 1, LoadDocument.CreateEmpty()));
    }

    [Fact]
    public void Real_EntryColumns_MatchDbEntryColumns()
    {
        using var db = Real();
        if (db == null) return;
        foreach (var t in new[] { "caliber", "projectile", "propellant" })
            Assert.Equal(DbEntry.Columns[t], db.Entry(t, db.Search(t, "", 1)[0].Id).Names);
    }

    /// <summary>A disposed database says so and answers every query with nothing, instead of throwing.</summary>
    [Fact]
    public void Dispose_MakesItUnavailable_AndQueriesReturnNothing()
    {
        string path = TestSupport.GrtTestDb.Create(_tmp, "INSERT INTO image(id, uuid, data) VALUES (1, 'u', 'x');");
        var db = ReloadingDb.Open(path);
        Assert.True(db.Available, db.Reason);
        db.Dispose();
        Assert.False(db.Available);
        Assert.Empty(db.SearchPropellants(""));
        Assert.Empty(db.SearchProjectiles(""));
        Assert.Empty(db.Images());
        Assert.Null(db.Image("u"));
        db.Dispose();   // twice is fine
    }

    /// <summary>The database is decrypted straight into the image SQLite reads: opening a file allocates a slice's
    /// worth of managed memory, not the file's size (let alone twice).</summary>
    [Fact]
    public void Open_KeepsTheFileOutOfManagedMemory()
    {
        string path = TestSupport.GrtTestDb.Create(_tmp, "INSERT INTO image(id, uuid, data) VALUES (1, 'big', zeroblob(4000000));");
        long size = new FileInfo(path).Length;
        Assert.True(size > 4_000_000);
        ReloadingDb.Open(path).Dispose();   // the first open in a process also loads SQLite
        long before = GC.GetAllocatedBytesForCurrentThread();
        using var db = ReloadingDb.Open(path);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(db.Available, db.Reason);
        _out.WriteLine($"file {size / 1024} KB, managed allocation while opening {allocated / 1024} KB");
        Assert.True(allocated < size / 2, $"opening a {size / 1024} KB file allocated {allocated / 1024} KB of managed memory");
    }

    [Fact]
    public void MissingTableOrColumn_NotAvailable_ReasonNamesIt()
    {
        // a trimmed or hand-built database: it decrypts, but the lists' tables (or their mode column) are not there
        var noCaliber = TestSupport.GrtTestDb.Encrypted(Path.Combine(_tmp, "a"),
            "CREATE TABLE propellant(id INTEGER PRIMARY KEY, mname, pname, lotid, mode, geloescht INTEGER NOT NULL DEFAULT 0);");
        using var db = ReloadingDb.Open(noCaliber);
        Assert.False(db.Available);
        Assert.Contains("caliber", db.Reason);
        Assert.Throws<InvalidOperationException>(() => db.SavePlainFiles(Path.Combine(_tmp, "a", "Database"), cancel: TestContext.Current.CancellationToken));

        var noMode = TestSupport.GrtTestDb.Encrypted(Path.Combine(_tmp, "b"),
            "CREATE TABLE caliber(id INTEGER PRIMARY KEY, cipname, geloescht INTEGER NOT NULL DEFAULT 0);" +
            "CREATE TABLE projectile(id INTEGER PRIMARY KEY, mname, pname, mode, geloescht INTEGER NOT NULL DEFAULT 0);" +
            "CREATE TABLE propellant(id INTEGER PRIMARY KEY, mname, pname, mode, geloescht INTEGER NOT NULL DEFAULT 0);");
        using var db2 = ReloadingDb.Open(noMode);
        Assert.False(db2.Available);
        Assert.Contains("mode", db2.Reason);
    }

    [Fact]
    public void GarbageFile_NotAvailable_NoThrow()
    {
        var path = Path.Combine(_tmp, "garbage.db");
        File.WriteAllBytes(path, Enumerable.Range(0, 8192).Select(i => (byte)(i * 7)).ToArray());
        using var db = ReloadingDb.Open(path);
        Assert.False(db.Available);
        Assert.False(string.IsNullOrEmpty(db.Reason));
    }

    [Fact]
    public void Propellant_SearchAndApply()
    {
        using var db = Real();
        if (db == null) return;
        Assert.True(db.Available, db.Reason);
        var hits = db.SearchPropellants("hodgdon h4831 2020-04-14");
        Assert.Equal(new[] { "H4831", "H4831SC" }, hits.Select(h => h.Name));   // tokens are substrings
        var hit = hits[0];
        Assert.Equal(161, hit.Id);
        var doc = LoadDocument.CreateEmpty();
        db.Apply("propellant", hit.Id, doc);
        Assert.Equal("Hodgdon", doc.Get("propellant", "mname"));
        Assert.Equal("H4831", doc.Get("propellant", "pname"));
        Assert.Equal("2020-04-14", doc.Get("propellant", "lotid"));
        Assert.Equal(0.4369, doc.GetNumber("propellant", "Ba"));
        Assert.Equal(3850, doc.GetNumber("propellant", "Qex"));
        Assert.Equal(0.5063, doc.GetNumber("propellant", "z1"));
        Assert.Equal(930, doc.GetNumber("propellant", "pcd"));
        Assert.Equal("97357a89f141ff32b44fb6ec73a0f89c", doc.Get("propellant", "imageUuid"));
    }

    [Fact]
    public void Projectile_SearchByCaliber_AndApply()
    {
        using var db = Real();
        if (db == null) return;
        var hit = Assert.Single(db.SearchProjectiles("berger 28404", ".284"));
        Assert.Equal(712, hit.Id);
        Assert.Empty(db.SearchProjectiles("berger 28404", ".308"));
        var doc = LoadDocument.CreateEmpty();
        db.Apply("projectile", hit.Id, doc);
        Assert.Equal("Berger, BTHP 28404, 0.284, 180.00 grain", doc.Get("projectile", "ProjectileName"));
        Assert.True(Math.Abs(doc.GetNumber("projectile", "mp") - 180 * 0.06479891) < 1e-12);
        Assert.Equal(7.21, doc.GetNumber("projectile", "Dbul"));
        Assert.Equal(36.9, doc.GetNumber("projectile", "glen"));
        Assert.Equal(2, doc.GetNumber("projectile", "gTailType"));
        Assert.Equal(0.314, doc.GetNumber("projectile", "g7bc"));
    }

    [Fact]
    public void Caliber_SearchAndApply()
    {
        using var db = Real();
        if (db == null) return;
        var hit = db.SearchCalibers(".284 Shehane").First(i => i.Name == ".284 Shehane");
        var doc = LoadDocument.CreateEmpty();
        db.Apply("caliber", hit.Id, doc);
        Assert.Equal(".284 Shehane", doc.Get("caliber", "CaliberName"));
        Assert.Equal(4400, doc.GetNumber("caliber", "pMaxZul"));
        Assert.Equal(7.21, doc.GetNumber("caliber", "Dz"));
        Assert.Equal(0.5, doc.GetNumber("caliber", "sebert"));
    }

    [Fact]
    public void Calibers_CarryThePickerColumns_OtherTablesDoNot()
    {
        using var db = Real();
        if (db == null) return;
        var info = db.SearchCalibers("Creedmoor").First(i => i.Name == "6.5 Creedmoor").Info!;
        Assert.Equal(("6.5 Creedmoor", "CIP", "rimless", "US", "unknown"), (info.Label, info.Org, info.Type, info.Origin, info.Date));
        Assert.Equal("https://bobp.cip-bobp.org/uploads/tdcc/tab-i/6-5-creedmoor-200418-en.pdf", info.Pdf);
        Assert.Equal("6 mm Musgrave (243-303)", db.SearchCalibers("Musgrave").Single().Info!.Label);
        Assert.Null(db.SearchProjectiles("Sierra", limit: 1)[0].Info);
    }

    [Fact]
    public void Search_TreatsWildcardsAndQuotesLiterally()
    {
        using var db = Real();
        if (db == null) return;
        Assert.Empty(db.SearchPropellants("100%_' x"));
        Assert.NotEmpty(db.SearchPropellants("  H4831  "));
        Assert.True(db.SearchPropellants("", limit: 5).Count == 5);
    }
}
