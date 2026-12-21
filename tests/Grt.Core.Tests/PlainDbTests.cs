// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Diagnostics;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>ReloadingDb.SavePlainFiles writes the plain database files; ReloadingDb.Open(folder) reads them.</summary>
public sealed class PlainDbTests : IDisposable
{
    readonly ITestOutputHelper _out;
    readonly string _tmp = Directory.CreateTempSubdirectory("grtplain-").FullName;
    public PlainDbTests(ITestOutputHelper output) => _out = output;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 0xFF, 0xD9];

    string TestDb() => TestSupport.GrtTestDb.Create(_tmp,
        "INSERT INTO caliber(id,cipname,altname,standard,ciptype,mode) VALUES" +
        "(3,'.308 Win','','CIP','1 rimless',''),(5,'Gone','','CIP','',''),(7,'6.5 Creedmoor','','SAAMI','',NULL);" +
        "UPDATE caliber SET geloescht = 1 WHERE id = 5;" +
        "INSERT INTO projectile(id,mname,pname,lotid,caliber,gdia,gmass,mode) VALUES" +
        "(10,'Sierra','MatchKing','','.308',7.82,175.0,''),(11,'Berger','Hybrid','','.308',7.82,185.5,'hidden');" +
        "INSERT INTO propellant(id,mname,pname,lotid,mode,Ba,imageUuid) VALUES" +
        "(20,'Hodgdon','H4831','2020-04-14','',0.4369,'pic-1'),(21,'Hodgdon','Old','','hidden',0.5,'')," +
        "(22,'Mine','Copy','','userfile',0.5,''),(23,'Alliant','RL16','','',0.61,'missing-pic');" +
        "INSERT INTO image(id,uuid,name,data,mode) VALUES" +
        $"(30,'pic-1','H4831 can','{Convert.ToBase64String(Jpeg)}',''),(31,'bad-data','Broken','not base64!',''),"
        + $"(32,'../escape','Unsafe','{Convert.ToBase64String(Jpeg)}',''),(33,'pic-gone','Deleted','{Convert.ToBase64String(Jpeg)}','');"
        + "UPDATE image SET geloescht = 1 WHERE id = 33;");

    string Folder => Path.Combine(_tmp, "user", ReloadingDb.PlainFolderName);

    /// <summary>No database anywhere, only calibers of their own.</summary>
    [Fact]
    public void StartEmpty_MakesADatabaseWithoutEntries_AndKeepsAFileAlreadyThere()
    {
        Directory.CreateDirectory(Folder);
        var caliber = Path.Combine(Folder, "caliber.xml");
        using (var db = ReloadingDb.Open(TestDb())) db.SavePlainFiles(Folder, cancel: TestContext.Current.CancellationToken);
        foreach (var f in new[] { "propellant", "projectile", "image" }) File.Delete(Path.Combine(Folder, f + ".xml"));
        var before = File.ReadAllBytes(caliber);
        Assert.False(ReloadingDb.HasPlainFiles(Folder));

        ReloadingDb.StartEmpty(Folder);
        Assert.True(ReloadingDb.HasPlainFiles(Folder));
        Assert.Equal(before, File.ReadAllBytes(caliber));

        File.Delete(caliber);
        ReloadingDb.StartEmpty(Folder);
        using var empty = ReloadingDb.Open(Folder);
        Assert.True(empty.Available, empty.Reason);
        Assert.Empty(empty.SearchCalibers(""));
        Assert.Empty(empty.SearchProjectiles(""));
        Assert.Empty(empty.SearchPropellants(""));
    }

    [Fact]
    public void SavePlainFiles_WritesListedRows_WithIdFirst_AndThePictures()
    {
        using var db = ReloadingDb.Open(TestDb());
        Assert.True(db.Available, db.Reason);

        var counts = db.SavePlainFiles(Folder, cancel: TestContext.Current.CancellationToken);

        Assert.Equal(new PlainDbCounts(2, 1, 2, 1), counts);
        var cal = UserDbFile.Read(Path.Combine(Folder, "caliber.xml"));
        Assert.All(cal, e => Assert.Equal("caliber", e.Table));
        Assert.Equal(["3", "7"], cal.Select(e => e.Entry.Get("id")));
        Assert.Equal(["id", .. DbEntry.Columns["caliber"]], cal[0].Entry.Names);
        Assert.Equal("1 rimless", cal[0].Entry.Get("ciptype"));
        Assert.Equal(["10"], UserDbFile.Read(Path.Combine(Folder, "projectile.xml")).Select(e => e.Entry.Get("id")));
        var prop = UserDbFile.Read(Path.Combine(Folder, "propellant.xml"));
        Assert.Equal(["20", "23"], prop.Select(e => e.Entry.Get("id")));
        Assert.Equal("0.4369", prop[0].Entry.Get("Ba"));

        var images = UserDbFile.Read(Path.Combine(Folder, "image.xml"));
        Assert.Equal(["30", "31", "32"], images.Select(e => e.Entry.Get("id")));
        Assert.All(images, e => Assert.Equal("image", e.Table));
        Assert.DoesNotContain("data", images[0].Entry.Names);
        Assert.DoesNotContain("geloescht", images[0].Entry.Names);
        Assert.Equal("id", images[0].Entry.Names.First());
        Assert.Equal(["pic-1.jpg"], Directory.GetFiles(Path.Combine(Folder, "pictures")).Select(Path.GetFileName));
        Assert.Equal(Jpeg, File.ReadAllBytes(Path.Combine(Folder, "pictures", "pic-1.jpg")));
        Assert.False(File.Exists(Path.Combine(_tmp, "user", "escape.jpg")));
        Assert.Equal([ReloadingDb.PlainFolderName], Directory.GetFileSystemEntries(Path.Combine(_tmp, "user")).Select(Path.GetFileName));
        Assert.True(ReloadingDb.HasPlainFiles(Folder));
    }

    [Fact]
    public void Folder_GivesTheSameResultsAsTheDb()
    {
        using var db = ReloadingDb.Open(TestDb());
        db.SavePlainFiles(Folder, cancel: TestContext.Current.CancellationToken);
        using var plain = ReloadingDb.Open(Folder);
        Assert.True(plain.Available, plain.Reason);
        Assert.Equal(Folder, plain.Source);

        foreach (var table in new[] { "caliber", "projectile", "propellant" })
        {
            var a = db.Search(table, "");
            Assert.NotEmpty(a);
            Assert.Equal(a, plain.Search(table, ""));
            foreach (var item in a) Assert.True(db.Entry(table, item.Id).SameAs(plain.Entry(table, item.Id)), $"{table} {item.Id}");
        }
        Assert.Equal(db.SearchProjectiles("sierra", ".308"), plain.SearchProjectiles("sierra", ".308"));
        Assert.Equal(db.SearchPropellants("4831"), plain.SearchPropellants("4831"));
        Assert.Equal(Rows(db), Rows(plain));
        Assert.Equal(db.Images(), plain.Images());
        Assert.Equal(Jpeg, plain.Image("pic-1"));
        Assert.Null(plain.Image("PIC-1"));
        Assert.Null(plain.Image("bad-data"));
        Assert.Null(plain.Image("../escape"));
        Assert.Null(plain.Image("missing-pic"));
        Assert.Null(plain.Image("pic-gone"));

        var doc = LoadDocument.CreateEmpty();
        plain.Apply("propellant", 20, doc);
        Assert.Equal(0.4369, doc.GetNumber("propellant", "Ba"));
    }

    static string[] Rows(ReloadingDb db) =>
        db.PropellantRows("mname", "pname", "Ba").Select(r => string.Join("|", r.Select(kv => $"{kv.Key}={kv.Value}"))).ToArray();

    [Fact]
    public void Picture_IsReadOnlyForAUuidInTheImageTable()
    {
        using (var db = ReloadingDb.Open(TestDb())) db.SavePlainFiles(Folder, cancel: TestContext.Current.CancellationToken);
        File.WriteAllBytes(Path.Combine(Folder, "pictures", "stray.jpg"), Jpeg);
        using var plain = ReloadingDb.Open(Folder);
        Assert.Null(plain.Image("stray"));
    }

    [Fact]
    public void MissingTableFile_IsAnEmptyTable()
    {
        Directory.CreateDirectory(Folder);
        UserDb.WriteFile("propellant", [UserEntry.FromValues([("id", "4"), ("mname", "A"), ("pname", "B"), ("lotid", ""), ("extra", "x")])],
            Path.Combine(Folder, "propellant.xml"));
        using var plain = ReloadingDb.Open(Folder);
        Assert.True(plain.Available, plain.Reason);
        Assert.Empty(plain.SearchCalibers(""));
        Assert.Empty(plain.SearchProjectiles(""));
        Assert.Empty(plain.Images());
        Assert.Null(plain.Image("x"));
        var item = Assert.Single(plain.SearchPropellants(""));
        Assert.Equal(4, item.Id);
        Assert.Equal("x", plain.Entry("propellant", 4).Get("extra"));
    }

    [Fact]
    public void DamagedFile_NotAvailable_ReasonNamesTheFile()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "propellant.xml"), "<GordonsReloadingTool><propellantfile>");
        using var plain = ReloadingDb.Open(Folder);
        Assert.False(plain.Available);
        Assert.Contains(Path.Combine(Folder, "propellant.xml"), plain.Reason);
        Assert.Empty(plain.SearchPropellants(""));
    }

    [Fact]
    public void FileOfTheWrongTable_IsDamaged()
    {
        Directory.CreateDirectory(Folder);
        UserDb.WriteFile("caliber", [UserEntry.FromValues([("id", "1")])], Path.Combine(Folder, "propellant.xml"));
        using var plain = ReloadingDb.Open(Folder);
        Assert.False(plain.Available);
        Assert.Contains("propellant.xml", plain.Reason);
    }

    [Fact]
    public void DuplicateOrBadId_KeepsEveryRow_TheClashGetsAFreshId()
    {
        // a hand-edited file: a copied entry keeps its id, another has none that parses
        Directory.CreateDirectory(Folder);
        static UserEntry Powder(string id, string name) =>
            UserEntry.FromValues([("id", id), ("mname", "Hodgdon"), ("pname", name), ("lotid", "")]);
        UserDb.WriteFile("propellant", [Powder("5", "H4831"), Powder("5", "H4831 copy"), Powder("x", "Varget")],
            Path.Combine(Folder, "propellant.xml"));
        using var plain = ReloadingDb.Open(Folder);
        Assert.True(plain.Available, plain.Reason);
        var items = plain.SearchPropellants("");
        Assert.Equal(["H4831", "H4831 copy", "Varget"], items.Select(i => i.Name).Order().ToArray());
        Assert.Equal(5, items.Single(i => i.Name == "H4831").Id);
        Assert.Equal(3, items.Select(i => i.Id).Distinct().Count());
        Assert.Equal("H4831 copy", plain.Entry("propellant", items.Single(i => i.Name == "H4831 copy").Id).Get("pname"));
    }

    [Fact]
    public void Reimport_ReplacesTheFiles()
    {
        using var db = ReloadingDb.Open(TestDb());
        db.SavePlainFiles(Folder, cancel: TestContext.Current.CancellationToken);
        File.WriteAllText(Path.Combine(Folder, "leftover.txt"), "x");
        db.SavePlainFiles(Folder, cancel: TestContext.Current.CancellationToken);
        Assert.False(File.Exists(Path.Combine(Folder, "leftover.txt")));
        Assert.True(File.Exists(Path.Combine(Folder, "propellant.xml")));
        Assert.Equal([ReloadingDb.PlainFolderName], Directory.GetFileSystemEntries(Path.Combine(_tmp, "user")).Select(Path.GetFileName));
    }

    [Fact]
    public void FailedOrCancelledImport_KeepsThePreviousFiles()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "propellant.xml"), "old");
        using var db = ReloadingDb.Open(TestDb());

        Assert.Throws<IOException>(() => db.SavePlainFiles(Folder, new Throwing(0.5), TestContext.Current.CancellationToken));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => db.SavePlainFiles(Folder, null, cts.Token));

        Assert.Equal("old", File.ReadAllText(Path.Combine(Folder, "propellant.xml")));
        Assert.Equal([ReloadingDb.PlainFolderName], Directory.GetFileSystemEntries(Path.Combine(_tmp, "user")).Select(Path.GetFileName));
    }

    sealed class Throwing(double at) : IProgress<double>
    {
        public void Report(double value) { if (value >= at) throw new IOException("disk full"); }
    }

    [Fact]
    public void NoDb_SavePlainFiles_Throws()
    {
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "none.db"));
        Assert.Throws<InvalidOperationException>(() => db.SavePlainFiles(Folder, cancel: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(Folder));
    }

    /// <summary>GRT's own DB: from the repo root, or from the main checkout when the tests run in a worktree
    /// (a git worktree), or GRT_DB. Read only.</summary>
    static string? RealDbPath() =>
        new[] { Environment.GetEnvironmentVariable("GRT_DB"), Path.Combine(Repo.Root, "GordonsReloadingTool.db"),
                Path.Combine(Repo.Root, "..", "..", "GordonsReloadingTool.db") }
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p));

    [Fact]
    public void Real_FolderGivesTheSameStringsAsTheDb()
    {
        var path = RealDbPath();
        if (path == null || !Grt.DbCodec.GrtKey.HasGrtPassphrase)
        {
            _out.WriteLine("skipped: GordonsReloadingTool.db not present, or no GRT passphrase in this build");
            return;
        }
        using var db = ReloadingDb.Open(path);
        Assert.True(db.Available, db.Reason);
        var watch = Stopwatch.StartNew();
        var counts = db.SavePlainFiles(Folder, cancel: TestContext.Current.CancellationToken);
        _out.WriteLine($"import: {counts} in {watch.ElapsedMilliseconds} ms");

        watch.Restart();
        using var plain = ReloadingDb.Open(Folder);
        _out.WriteLine($"open: {watch.ElapsedMilliseconds} ms");
        Assert.True(plain.Available, plain.Reason);
        watch.Restart();
        using (var again = ReloadingDb.Open(Folder)) Assert.True(again.Available);
        _out.WriteLine($"open again: {watch.ElapsedMilliseconds} ms");
        watch.Restart();
        using (var again = ReloadingDb.Open(path)) Assert.True(again.Available);
        _out.WriteLine($"open .db: {watch.ElapsedMilliseconds} ms");

        foreach (var table in new[] { "caliber", "projectile", "propellant" })
        {
            var a = db.Search(table, "", int.MaxValue);
            var b = plain.Search(table, "", int.MaxValue);
            Assert.Equal(a.Select(Text), b.Select(Text));
            foreach (var item in a)
                Assert.Equal(Text(db.Entry(table, item.Id)), Text(plain.Entry(table, item.Id)));
        }
        Assert.Equal((counts.Calibers, counts.Bullets, counts.Powders),
            (db.SearchCalibers("", int.MaxValue).Count, db.SearchProjectiles("", null, int.MaxValue).Count, db.SearchPropellants("", int.MaxValue).Count));
        var columns = DbEntry.Columns["propellant"].ToArray();
        Assert.Equal(db.PropellantRows(columns).Select(Text), plain.PropellantRows(columns).Select(Text));
        Assert.Equal(db.Images(), plain.Images());
        foreach (var (uuid, _) in db.Images().Take(20)) Assert.Equal(db.Image(uuid), plain.Image(uuid));
    }

    static string Text(DbItem i) =>
        $"{i.Id}|{i.Maker}|{i.Name}|{i.LotId}|{i.Caliber}|{i.Image}|{i.Info}|{i.Bullet}";

    static string Text(UserEntry e) => string.Join("|", e.Names.Select(n => $"{n}={e.Get(n)}"));

    static string Text(IReadOnlyDictionary<string, string> row) => string.Join("|", row.Select(kv => $"{kv.Key}={kv.Value}"));
}
