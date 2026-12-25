// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public sealed class UserDbTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtuser-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    string Folder => Path.Combine(_tmp, "GordonsReloadingTool");
    UserDb Db() => new(Folder, () => new DateTime(2026, 10, 9, 14, 0, 0));

    static UserEntry Bullet(string name, string maker = "Test Maker", string lot = "") =>
        DbEntry.Blank("projectile").With("mname", maker).With("pname", name).With("lotid", lot);

    [Fact]
    public void MissingFolder_EmptyNoError_NothingCreated()
    {
        var db = Db();
        Assert.Empty(db.Entries("projectile"));
        Assert.Null(db.Error("projectile"));
        Assert.Empty(db.Search("projectile", ""));
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public void Add_CreatesFolderAndFile_InGrtShape_Stamped()
    {
        var db = Db();
        var added = db.Add("projectile", Bullet("A").With("mode", "").With("cdate", "2001-01-01"));
        var text = File.ReadAllText(db.PathOf("projectile"));
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>\r\n<GordonsReloadingTool>\r\n  <projectilefile>\r\n", text);
        Assert.EndsWith("</GordonsReloadingTool>", text);
        Assert.Equal("2026-10-09", added.Get("cdate"));
        Assert.Equal("grtuser", added.Get("cby"));
        Assert.Equal("userfile", added.Get("mode"));
        Assert.Equal("", added.Get("mdate"));
        Assert.True(Assert.Single(db.Entries("projectile")).SameAs(added));
        Assert.False(File.Exists(db.PathOf("projectile") + ".bak"));
        Assert.False(File.Exists(db.PathOf("projectile") + ".tmp"));
    }

    [Fact]
    public void Add_SameKey_AppendsCopyN()
    {
        var db = Db();
        db.Add("projectile", Bullet("X"));
        Assert.Equal("x Copy1", db.Add("projectile", Bullet("x")).Get("pname"));
        Assert.Equal("X Copy2", db.Add("projectile", Bullet("X")).Get("pname"));
        Assert.Equal("X", db.Add("projectile", Bullet("X", lot: "L2")).Get("pname"));   // another lot is another entry
    }

    [Fact]
    public void Add_TakenKeys_CountAsClashes()
    {
        var db = Db();
        var added = db.Add("projectile", Bullet("X"), [DbEntry.Key("projectile", "Test Maker", "X", "")]);
        Assert.Equal("X Copy1", added.Get("pname"));
    }

    [Fact]
    public void Add_RereadsFileBeforeWriting()
    {
        var db = Db();
        db.Add("projectile", Bullet("A"));
        // GRT saves its own version in between.
        File.WriteAllBytes(db.PathOf("projectile"), UserDbFile.Encode(UserDbFile.Write(
            [("projectile", Bullet("A")), ("projectile", Bullet("FromGrt"))])));
        db.Add("projectile", Bullet("B"));
        Assert.Equal(new[] { "A", "FromGrt", "B" }, db.Entries("projectile").Select(e => e.Get("pname")));
    }

    [Fact]
    public void Add_KeepsEntriesOfOtherTablesInTheFile()
    {
        var db = Db();
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(db.PathOf("projectile"), UserDbFile.Encode(UserDbFile.Write(
            [("gun", DbEntry.Blank("gun").With("name", "Odd")), ("projectile", Bullet("A"))])));
        db.Add("projectile", Bullet("B"));
        var all = UserDbFile.Read(db.PathOf("projectile"));
        Assert.Equal(new[] { "gun", "projectile", "projectile" }, all.Select(e => e.Table));
        Assert.Equal(2, db.Entries("projectile").Count);
    }

    [Fact]
    public void SecondWrite_KeepsPreviousFileAsBak()
    {
        var db = Db();
        db.Add("projectile", Bullet("A"));
        var first = File.ReadAllBytes(db.PathOf("projectile"));
        db.Add("projectile", Bullet("B"));
        Assert.Equal(first, File.ReadAllBytes(db.PathOf("projectile") + ".bak"));
    }

    [Fact]
    public void Update_ReplacesInPlace_StampsModified()
    {
        var db = Db();
        var a = db.Add("projectile", Bullet("A"));
        db.Add("projectile", Bullet("B"));
        var updated = db.Update("projectile", a, a.With("pname", "A2"));
        Assert.Equal(new[] { "A2", "B" }, db.Entries("projectile").Select(e => e.Get("pname")));
        Assert.Equal("2026-10-09", updated.Get("mdate"));
        Assert.Equal("grtuser", updated.Get("mby"));
        Assert.Equal("2026-10-09", updated.Get("cdate"));
    }

    [Fact]
    public void Update_Gone_Throws_FileUnchanged()
    {
        var db = Db();
        var a = db.Add("projectile", Bullet("A"));
        var before = File.ReadAllBytes(db.PathOf("projectile"));
        Assert.Throws<UserEntryGoneException>(() => db.Update("projectile", a.With("pname", "Elsewhere"), a.With("pname", "A2")));
        Assert.Equal(before, File.ReadAllBytes(db.PathOf("projectile")));
    }

    // Review: a group delete wrote the file once per entry, so the backup held only the last step.
    [Fact]
    public void DeleteMany_IsOneWrite_TheBackupHoldsThemAll()
    {
        var db = Db();
        var a = db.Add("projectile", Bullet("A"));
        var b = db.Add("projectile", Bullet("B"));
        db.Add("projectile", Bullet("C"));
        int writes = 0;
        db.Changed += _ => writes++;
        Assert.Equal(2, db.DeleteMany("projectile", [a, b, a.With("pname", "Z")]));
        Assert.Equal(1, writes);
        Assert.Equal(["C"], db.Entries("projectile").Select(e => e.Get("pname")));
        Assert.Equal(3, UserDbFile.Read(db.PathOf("projectile") + ".bak").Count);
        Assert.Equal(0, db.DeleteMany("projectile", [a]));
        Assert.Equal(1, writes);
    }

    [Fact]
    public void Delete_Removes_MissingDoesNotWrite()
    {
        var db = Db();
        var a = db.Add("projectile", Bullet("A"));
        Assert.False(db.Delete("projectile", a.With("pname", "Z")));
        Assert.False(File.Exists(db.PathOf("projectile") + ".bak"));
        Assert.True(db.Delete("projectile", a));
        Assert.Empty(db.Entries("projectile"));
    }

    [Fact]
    public void Unreadable_ErrorReported_NeverOverwritten()
    {
        var db = Db();
        Directory.CreateDirectory(Folder);
        File.WriteAllText(db.PathOf("projectile"), "<html>not GRT</html>");
        Assert.NotNull(db.Error("projectile"));
        Assert.Empty(db.Search("projectile", ""));
        Assert.Throws<FormatException>(() => db.Add("projectile", Bullet("A")));
        Assert.Equal("<html>not GRT</html>", File.ReadAllText(db.PathOf("projectile")));
        Assert.Null(db.Error("propellant"));
    }

    [Fact]
    public void ReadOnlyFolder_WriteFails_FileAndBakUnchanged()
    {
        if (OperatingSystem.IsWindows()) return;   // Unix file modes only
        var db = Db();
        db.Add("projectile", Bullet("A"));
        db.Add("projectile", Bullet("B"));
        var file = File.ReadAllBytes(db.PathOf("projectile"));
        var bak = File.ReadAllBytes(db.PathOf("projectile") + ".bak");
        File.SetUnixFileMode(Folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.ThrowsAny<Exception>(() => db.Add("projectile", Bullet("C")));
        }
        finally
        {
            File.SetUnixFileMode(Folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        Assert.Equal(file, File.ReadAllBytes(db.PathOf("projectile")));
        Assert.Equal(bak, File.ReadAllBytes(db.PathOf("projectile") + ".bak"));
        Assert.False(File.Exists(db.PathOf("projectile") + ".tmp"));
    }

    [Fact]
    public void Search_MatchesEveryToken_SortedByMakerNameLot_CarriesEntry()
    {
        var db = Db();
        db.Add("projectile", Bullet("Hybrid 7", "berger").With("caliber", ".284"));
        db.Add("projectile", Bullet("ELD-X", "Hornady").With("caliber", ".308"));
        db.Add("projectile", Bullet("Hybrid 6", "Berger").With("caliber", ".243"));
        var hits = db.Search("projectile", "hybrid");
        Assert.Equal(new[] { "Hybrid 6", "Hybrid 7" }, hits.Select(h => h.Name));
        Assert.All(hits, h => Assert.True(h.IsUser));
        Assert.Equal(".243", hits[0].Caliber);
        Assert.Single(db.Search("projectile", "berger .284"));
    }

    [Fact]
    public void Search_Caliber_ShowsStandardAsMaker()
    {
        var db = Db();
        db.Add("caliber", DbEntry.Blank("caliber").With("cipname", "6.5 Test").With("standard", "CIP").With("altname", "alt"));
        var hit = Assert.Single(db.Search("caliber", "6.5"));
        Assert.Equal(("CIP", "6.5 Test", "alt", "6.5 Test"), (hit.Maker, hit.Name, hit.LotId, hit.Caliber));
    }

    string WriteFile(string name, params (string Table, UserEntry Entry)[] entries)
    {
        var path = Path.Combine(_tmp, name);
        File.WriteAllBytes(path, UserDbFile.Encode(UserDbFile.Write(entries)));
        return path;
    }

    [Fact]
    public void Import_SkipsIdentical_RenamesClashes_AddsNew_KeepsDates()
    {
        var db = Db();
        var mine = db.Add("projectile", Bullet("Same"));
        var clash = Bullet("Clash").With("cdate", "2020-01-01").With("mode", "userfile");
        db.Add("projectile", Bullet("Clash"));
        var path = WriteFile("in.projectile",
            ("projectile", mine),
            ("projectile", clash.With("g1bc", "0.5")),
            ("projectile", Bullet("Fresh").With("cdate", "2019-05-05")),
            ("propellant", DbEntry.Blank("propellant").With("pname", "Powder")),
            ("bogus", DbEntry.Blank("gun")));
        var s = db.Import(path);
        Assert.Equal(new ImportSummary(3, 1, 1), s);
        Assert.Equal(new[] { "Same", "Clash", "Clash Copy1", "Fresh" }, db.Entries("projectile").Select(e => e.Get("pname")));
        var fresh = db.Entries("projectile")[3];
        Assert.Equal("2019-05-05", fresh.Get("cdate"));
        Assert.Equal("userfile", fresh.Get("mode"));
        Assert.Equal("Powder", Assert.Single(db.Entries("propellant")).Get("pname"));
    }

    /// <summary>A plain file of Gordon's side (entries with Gordon's row id) is turned away before
    /// anything is written; a user file in the same import is not taken either.</summary>
    [Fact]
    public void Import_GordonsSidePlainFile_IsRefused_NothingWritten()
    {
        var db = Db();
        db.Add("projectile", Bullet("Mine"));
        var path = WriteFile("projectile.xml",
            ("projectile", Bullet("Gordons").With("id", "17")),
            ("projectile", Bullet("Other")));
        var e = Assert.Throws<GordonsSideFileException>(() => db.Import(path));
        Assert.Equal(path, e.File);
        Assert.IsAssignableFrom<FormatException>(e);
        Assert.Equal(new[] { "Mine" }, db.Entries("projectile").Select(x => x.Get("pname")));
    }

    /// <summary>Import and BringIn without a scan per entry: an entry repeated in the file is
    /// skipped once it is in, clashes get Copy1, Copy2 in file order, and a name taken in GRT's database counts too.</summary>
    [Fact]
    public void Import_RepeatedEntriesAndClashes_InFileOrder()
    {
        var db = Db();
        db.Add("projectile", Bullet("Clash"));
        var fresh = Bullet("Fresh").With("mode", "userfile");
        var path = WriteFile("in.projectile",
            ("projectile", Bullet("Clash").With("g1bc", "0.4")),
            ("projectile", fresh),
            ("projectile", Bullet("Clash").With("g1bc", "0.5")),
            ("projectile", fresh),
            ("projectile", Bullet("Taken")));
        var s = db.Import(path, takenKeys: (t, name) => name == "Taken" ? [DbEntry.Key(t, "Test Maker", "Taken", "")] : []);
        Assert.Equal(new ImportSummary(4, 1, 3), s);
        Assert.Equal(new[] { "Clash", "Clash Copy1", "Fresh", "Clash Copy2", "Taken Copy1" },
            db.Entries("projectile").Select(e => e.Get("pname")));
        Assert.Equal(new[] { "", "0.4", "", "0.5", "" }, db.Entries("projectile").Select(e => e.Get("g1bc")));
    }

    /// <summary>BringIn: each entry replaces the first one under its key, or is added; a key twice in what comes in ends
    /// with the later one.</summary>
    [Fact]
    public void BringIn_ReplacesTheFirstUnderItsKey_AddsTheRest()
    {
        var db = Db();
        db.Add("projectile", Bullet("A"));
        db.Add("projectile", Bullet("B"));
        Assert.Equal(4, db.BringIn("projectile", [Bullet("B").With("g1bc", "0.3"), Bullet("C"), Bullet("C").With("g1bc", "0.6"),
            Bullet("A", lot: "L1")]));
        Assert.Equal(new[] { ("A", ""), ("B", "0.3"), ("C", "0.6"), ("A", "") },
            db.Entries("projectile").Select(e => (e.Get("pname"), e.Get("g1bc"))));
        Assert.Equal("L1", db.Entries("projectile")[3].Get("lotid"));
    }

    /// <summary>An imported entry with the maker + name + lot of one of GRT's own entries is renamed "… CopyN",
    /// as Add renames it, never stored under GRT's key.</summary>
    [Fact]
    public void Import_AGrtKey_IsRenamed()
    {
        var db = Db();
        var path = WriteFile("in.projectile", ("projectile", Bullet("Grts")), ("projectile", Bullet("Free")));
        var asked = new List<(string, string)>();
        var s = db.Import(path, takenKeys: (t, name) =>
        {
            asked.Add((t, name));
            return name == "Grts" ? [DbEntry.Key(t, Bullet("Grts"))] : [];
        });
        Assert.Equal(new ImportSummary(2, 0, 1), s);
        Assert.Equal(new[] { "Grts Copy1", "Free" }, db.Entries("projectile").Select(e => e.Get("pname")));
        Assert.Equal([("projectile", "Grts"), ("projectile", "Free")], asked);
    }

    /// <summary>Entries handed in (a QuickLOAD bullet list's ticked bullets): one write, the same rules as a file.</summary>
    [Fact]
    public void Import_Entries_StampedOnce_DuplicatesSkipped_TakenRenamed()
    {
        var db = Db();
        var have = db.Add("projectile", Bullet("Have"));
        var s = db.Import([("projectile", have), ("projectile", db.Created(Bullet("New"))), ("projectile", db.Created(Bullet("Grts")))],
            "projectile", takenKeys: (t, name) => name == "Grts" ? [DbEntry.Key(t, Bullet("Grts"))] : []);
        Assert.Equal(new ImportSummary(2, 1, 1), s);
        Assert.Equal(new[] { "Have", "New", "Grts Copy1" }, db.Entries("projectile").Select(e => e.Get("pname")));
        Assert.Equal("2026-10-09", db.Entries("projectile")[1].Get("cdate"));
        Assert.Equal("userfile", db.Entries("projectile")[1].Get("mode"));
    }

    [Fact]
    public void Import_NotAGrtFile_Throws_NothingWritten()
    {
        var db = Db();
        var path = Path.Combine(_tmp, "bad.xml");
        File.WriteAllText(path, "<x/>");
        Assert.Throws<FormatException>(() => db.Import(path));
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public void Export_WritesGrtShape_ImportReproducesEntries()
    {
        var db = Db();
        db.Add("projectile", Bullet("A"));
        db.Add("projectile", Bullet("B"));
        var path = Path.Combine(_tmp, "out.projectile");
        db.Export("projectile", db.Entries("projectile"), path);
        Assert.Equal(File.ReadAllBytes(db.PathOf("projectile")), File.ReadAllBytes(path));
        var other = new UserDb(Path.Combine(_tmp, "other"));
        Assert.Equal(new ImportSummary(2, 0, 0), other.Import(path));
        Assert.True(other.Entries("projectile")[1].SameAs(db.Entries("projectile")[1]));
    }

    [Fact]
    public void Export_RefusesEveryLiveTableFile_InAnySpelling_NothingWritten()
    {
        var db = Db();
        foreach (var t in UserDb.Tables) db.Add(t, DbEntry.Blank(t).With(DbEntry.NameColumn(t), "Live " + t));
        var before = UserDb.Tables.ToDictionary(t => t, t => File.ReadAllBytes(db.PathOf(t)));
        var one = Bullet("Only");
        foreach (var t in UserDb.Tables)
        {
            var live = db.PathOf(t);
            foreach (var path in new[] { live, live.ToUpperInvariant(), Path.Combine(Folder, "x", "..", t + ".xml") })
            {
                Assert.True(db.IsLiveFile(path), path);
                Assert.Throws<UserDbLiveFileException>(() => db.Export("projectile", [one], path));   // e.g. bullets over propellant.xml
            }
        }
        foreach (var t in UserDb.Tables) Assert.Equal(before[t], File.ReadAllBytes(db.PathOf(t)));
        Assert.False(db.IsLiveFile(db.PathOf("projectile") + ".bak"));
        Assert.False(db.IsLiveFile(Path.Combine(_tmp, "projectile.xml")));   // the same name in another folder is fine
        db.Export("projectile", [one], Path.Combine(_tmp, "projectile.xml"));
    }

    /// <summary>GRT's own user folder is never written: its table files are refused like ours (only checked, nothing
    /// is written there).</summary>
    [Fact]
    public void IsLiveFile_AlsoRefusesGrtsOwnTableFiles()
    {
        var grt = UserDb.DefaultFolder("GordonsReloadingTool");
        foreach (var t in UserDb.Tables) Assert.True(Db().IsLiveFile(Path.Combine(grt, t + ".xml")), t);
        Assert.False(Db().IsLiveFile(Path.Combine(grt, "export.xml")));
    }

    [Fact]
    public void Export_ReplacesTheFile_NeverRewritesItInPlace()
    {
        var db = Db();
        db.Add("projectile", Bullet("A"));
        var path = Path.Combine(_tmp, "out.projectile");
        db.Export("projectile", db.Entries("projectile"), path);
        db.Add("projectile", Bullet("B"));
        Atomic.AssertReplaced(path, () => db.Export("projectile", db.Entries("projectile"), path));
        Assert.Equal(File.ReadAllBytes(db.PathOf("projectile")), File.ReadAllBytes(path));
    }

    [Fact]
    public void FolderFor_EachOs()
    {
        Assert.Equal(Path.Combine("/appdata", "GordonsReloadingTool"), UserDb.FolderFor("windows", "/home/u", "/appdata", null));
        Assert.Equal(Path.Combine("/home/u", "Library", "Application Support", "GordonsReloadingTool"),
            UserDb.FolderFor("macos", "/home/u", "", null));
        Assert.Equal(Path.Combine("/home/u", ".config", "GordonsReloadingTool"), UserDb.FolderFor("linux", "/home/u", "", null));
        Assert.Equal(Path.Combine("/xdg", "GordonsReloadingTool"), UserDb.FolderFor("linux", "/home/u", "", "/xdg"));
    }

    [Fact]
    public void SeedFrom_EmptyFolder_CopiesGrtsTableFiles_AndGrtsFilesStayUntouched()
    {
        var grt = Db();
        grt.Add("projectile", Bullet("A"));
        grt.Add("caliber", DbEntry.Blank("caliber").With(DbEntry.NameColumn("caliber"), "Test Cal"));
        var grtBytes = File.ReadAllBytes(grt.PathOf("projectile"));
        var own = new UserDb(Path.Combine(_tmp, "GRTMultiPlatform"));

        Assert.Equal(2, own.SeedFrom(Folder));

        Assert.Equal(grtBytes, File.ReadAllBytes(own.PathOf("projectile")));
        Assert.Equal(["Test Cal"], own.Entries("caliber").Select(e => e.Get(DbEntry.NameColumn("caliber"))));
        own.Add("projectile", Bullet("B"));
        Assert.Equal(grtBytes, File.ReadAllBytes(grt.PathOf("projectile")));
        Assert.False(File.Exists(grt.PathOf("projectile") + ".bak"));
    }

    [Fact]
    public void SeedFrom_FolderWithAnyTableFile_CopiesNothing()
    {
        var grt = Db();
        grt.Add("projectile", Bullet("A"));
        grt.Add("gun", DbEntry.Blank("gun").With("name", "Test Gun"));
        var own = new UserDb(Path.Combine(_tmp, "GRTMultiPlatform"));
        own.Add("gun", DbEntry.Blank("gun").With("name", "Own Gun"));
        own.Delete("gun", own.Entries("gun")[0]);

        Assert.Equal(0, own.SeedFrom(Folder));

        Assert.False(File.Exists(own.PathOf("projectile")));
        Assert.Empty(own.Entries("gun"));
    }

    [Fact]
    public void MoveOldFolder_OnlyOldFolder_MovesEverything()
    {
        var old = Path.Combine(_tmp, UserDb.OldAppName);
        Directory.CreateDirectory(Path.Combine(old, "doku"));
        File.WriteAllText(Path.Combine(old, "session.json"), "{}");
        File.WriteAllText(Path.Combine(old, "doku", "page.txt"), "x");
        var now = Path.Combine(_tmp, UserDb.AppName);

        Assert.True(UserDb.MoveOldFolder(old, now));

        Assert.False(Directory.Exists(old));
        Assert.Equal("{}", File.ReadAllText(Path.Combine(now, "session.json")));
        Assert.Equal("x", File.ReadAllText(Path.Combine(now, "doku", "page.txt")));
    }

    [Fact]
    public void MoveOldFolder_NewFolderThere_LeavesBothAlone()
    {
        var old = Path.Combine(_tmp, UserDb.OldAppName);
        var now = Path.Combine(_tmp, UserDb.AppName);
        Directory.CreateDirectory(old);
        Directory.CreateDirectory(now);
        File.WriteAllText(Path.Combine(old, "session.json"), "old");
        File.WriteAllText(Path.Combine(now, "session.json"), "new");

        Assert.False(UserDb.MoveOldFolder(old, now));

        Assert.Equal("old", File.ReadAllText(Path.Combine(old, "session.json")));
        Assert.Equal("new", File.ReadAllText(Path.Combine(now, "session.json")));
    }

    [Fact]
    public void MoveOldFolder_NoOldFolder_CreatesNothing()
    {
        var now = Path.Combine(_tmp, UserDb.AppName);
        Assert.False(UserDb.MoveOldFolder(Path.Combine(_tmp, UserDb.OldAppName), now));
        Assert.False(Directory.Exists(now));
    }

    [Fact]
    public void DefaultFolder_IsGrtMultiPlatform() =>
        Assert.Equal("GRTMultiPlatform", Path.GetFileName(UserDb.DefaultFolder()));

    [Fact]
    public void SeedFrom_NoGrtFolder_CopiesNothing_CreatesNothing()
    {
        var own = new UserDb(Path.Combine(_tmp, "GRTMultiPlatform"));
        Assert.Equal(0, own.SeedFrom(Path.Combine(_tmp, "missing")));
        Assert.False(Directory.Exists(own.Folder));
    }

    [Fact]
    public void Import_WithTable_TakesOnlyThatTable()
    {
        var dir = Directory.CreateTempSubdirectory("grt-userdb-").FullName;
        try
        {
            var db = new UserDb(dir, () => new DateTime(2026, 10, 10));
            var src = Path.Combine(dir, "both.xml");
            File.WriteAllBytes(src, UserDbFile.Encode(UserDbFile.Write(
            [
                ("caliber", DbEntry.Blank("caliber").With(DbEntry.NameColumn("caliber"), "Test Cal")),
                ("gun", DbEntry.Blank("gun").With("name", "Test Gun")),
            ])));

            var s = db.Import(src, "gun");

            Assert.Equal(1, s.Added);
            Assert.Equal(["Test Gun"], db.Entries("gun").Select(e => e.Get("name")));
            Assert.False(File.Exists(db.PathOf("caliber")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Changed_IsRaisedAfterEachWrite_WithTheTable_NotWhenNothingChanged()
    {
        var db = Db();
        var seen = new List<string>();
        db.Changed += t => seen.Add($"{t}:{db.Entries(t).Count}");
        var a = db.Add("projectile", Bullet("A"));
        var b = db.Update("projectile", a, a.With("pname", "B"));
        Assert.False(db.Delete("propellant", DbEntry.Blank("propellant")));
        db.Delete("projectile", b);
        Assert.Equal(["projectile:1", "projectile:1", "projectile:0"], seen);
    }

    /// <summary>Another program (a second GRTMultiPlatform, GRT) saves the table between our read and our write: our
    /// save is refused rather than silently dropping its entry (review3 M2).</summary>
    [Fact]
    public void ChangedByAnotherProgramWhileSaving_Throws_TheirFileKept()
    {
        var db = Db();
        db.Add("projectile", Bullet("A"));
        var theirs = UserDbFile.Encode(UserDbFile.Write([("projectile", Bullet("A")), ("projectile", Bullet("Theirs"))]));
        var path = WriteFile("in.projectile", ("projectile", Bullet("Mine")));
        var e = Assert.ThrowsAny<IOException>(() => db.Import(path, adding: x =>
        {
            File.WriteAllBytes(db.PathOf("projectile"), theirs);
            return x;
        }));
        Assert.Contains("another program", e.Message);
        Assert.Equal(theirs, File.ReadAllBytes(db.PathOf("projectile")));
    }

    /// <summary>Every table is read before any is written: an unreadable one stops the import with nothing written
    /// (review3 M3/M7).</summary>
    [Fact]
    public void Import_AnyTableUnreadable_Throws_NothingWritten()
    {
        var db = Db();
        Directory.CreateDirectory(Folder);
        File.WriteAllText(db.PathOf("propellant"), "<html>not GRT</html>");
        var path = WriteFile("in.xml", ("projectile", Bullet("A")), ("propellant", DbEntry.Blank("propellant").With("pname", "P")));
        Assert.Throws<FormatException>(() => db.Import(path));
        Assert.False(File.Exists(db.PathOf("projectile")));
        Assert.Equal("<html>not GRT</html>", File.ReadAllText(db.PathOf("propellant")));
    }

    /// <summary>A write failing after an earlier table was saved reports what was imported (review3 M3).</summary>
    [Fact]
    public void Import_LaterTableWriteFails_ReportsThePartialSummary()
    {
        var db = Db();
        Directory.CreateDirectory(db.PathOf("propellant"));   // a folder where the file should be: the write fails
        var path = WriteFile("in.xml", ("projectile", Bullet("A")), ("projectile", Bullet("B")),
            ("propellant", DbEntry.Blank("propellant").With("pname", "P")));
        var e = Assert.Throws<UserDbImportException>(() => db.Import(path));
        Assert.Equal(new ImportSummary(2, 0, 0), e.Summary);
        Assert.Equal(["projectile"], e.Imported);
        Assert.Equal("propellant", e.FailedTable);
        Assert.Contains("projectile", e.Message);
        Assert.Equal(["A", "B"], db.Entries("projectile").Select(x => x.Get("pname")));
    }

    /// <summary>The documented contract of every write: a table file that can't be read is never overwritten.</summary>
    [Fact]
    public void Unreadable_UpdateDeleteImport_Throw_FileUntouched()
    {
        var db = Db();
        Directory.CreateDirectory(Folder);
        File.WriteAllText(db.PathOf("projectile"), "<html>not GRT</html>");
        var path = WriteFile("in.projectile", ("projectile", Bullet("A")));
        Assert.Throws<FormatException>(() => db.Update("projectile", Bullet("A"), Bullet("B")));
        Assert.Throws<FormatException>(() => db.Delete("projectile", Bullet("A")));
        Assert.Throws<FormatException>(() => db.Import(path));
        Assert.Equal("<html>not GRT</html>", File.ReadAllText(db.PathOf("projectile")));
        Assert.False(File.Exists(db.PathOf("projectile") + ".bak"));
    }

    /// <summary>Another program's edit of the same size with the same write time (FAT keeps 2 s) is still seen,
    /// because a read that close to the write compares the bytes; unchanged bytes are not parsed again.</summary>
    [Fact]
    public void Search_SeesASameSizeEditWithTheSameWriteTime()
    {
        var db = Db();
        var path = db.PathOf("projectile");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        UserDb.WriteFile("projectile", [Bullet("A")], path);
        var written = File.GetLastWriteTimeUtc(path);
        Assert.Equal(["A"], db.Search("projectile", "").Select(i => i.Name));
        int reads = db.FileReads;
        Assert.Single(db.Search("projectile", ""));
        Assert.Equal(reads, db.FileReads);   // same bytes: not parsed again

        long length = new FileInfo(path).Length;
        UserDb.WriteFile("projectile", [Bullet("B")], path);
        Assert.Equal(length, new FileInfo(path).Length);
        File.SetLastWriteTimeUtc(path, written);
        Assert.Equal(["B"], db.Search("projectile", "").Select(i => i.Name));
    }

    [Fact]
    public void Search_ReadsTheFileOnce_UntilItIsWritten_HereOrByAnotherProgram()
    {
        var db = Db();
        for (int i = 0; i < 10; i++) Assert.Empty(db.Search("projectile", ""));   // no file yet
        Assert.Equal(1, db.FileReads);

        db.Add("projectile", Bullet("A"));
        for (int i = 0; i < 10; i++) Assert.Single(db.Search("projectile", ""));
        Assert.Equal(2, db.FileReads);
        Assert.Equal(["A"], db.Entries("projectile").Select(e => e.Get("pname")));
        Assert.Equal(2, db.FileReads);

        db.Add("projectile", Bullet("B"));
        Assert.Equal(2, db.Search("projectile", "").Count);
        Assert.Equal(3, db.FileReads);

        // another program (GRT, a second GRTMultiPlatform) saved the file: the next search sees its entries
        UserDb.WriteFile("projectile", [.. db.Entries("projectile"), Bullet("C")], db.PathOf("projectile"));
        Assert.Equal(["A", "B", "C"], db.Search("projectile", "").Select(i => i.Name));
        Assert.Equal(4, db.FileReads);
        Assert.Equal(3, db.Search("projectile", "").Count);
        Assert.Equal(4, db.FileReads);
    }

    [Fact]
    public void Write_LeavesNoTmpFile()
    {
        var db = Db();
        db.Add("projectile", Bullet("A"));
        db.Add("projectile", Bullet("B"));
        Assert.Empty(Directory.GetFiles(Folder, "*.tmp", SearchOption.AllDirectories));
    }
}
