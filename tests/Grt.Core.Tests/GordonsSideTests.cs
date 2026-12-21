// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Edit database writes Gordon's side, the plain database files in the user folder, through
/// the user database's file code; the DB reloads in place.</summary>
public sealed class GordonsSideTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtgordons-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 7, 7, 0xFF, 0xD9];

    string UserFolder => Path.Combine(_tmp, "user");
    string Folder => ReloadingDb.PlainFolder(UserFolder);

    /// <summary>Gordon's side as ReloadingDb.SavePlainFiles writes it (Edit database's copy).</summary>
    ReloadingDb PlainDb()
    {
        var file = TestSupport.GrtTestDb.Create(_tmp,
            "INSERT INTO caliber(id,cipname,standard,mode) VALUES(3,'.308 Win','CIP',''),(9,'6.5 Creedmoor','SAAMI','');" +
            "INSERT INTO propellant(id,mname,pname,lotid,mode,Ba,imageUuid) VALUES(20,'Hodgdon','H4831','','',0.4369,'pic-1'),(25,'Alliant','RL16','','',0.61,'');" +
            $"INSERT INTO image(id,uuid,name,data,mode) VALUES(30,'pic-1','H4831 can','{Convert.ToBase64String(Jpeg)}','');");
        using (var db = ReloadingDb.Open(file)) db.SavePlainFiles(Folder);
        var plain = ReloadingDb.Open(Folder);
        Assert.True(plain.Available, plain.Reason);
        return plain;
    }

    static UserEntry UserPowder(string name) => DbEntry.Blank("propellant").With("mname", "Mine").With("pname", name)
        .With("Ba", "0.5").With("mode", "userfile").With("cby", "grtuser");

    [Fact]
    public void Password_RightAndWrong_AgainstATestSaltAndHash()
    {
        var salt = Convert.FromHexString("00112233445566778899aabbccddeeff");
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes("test secret"), salt, DbEditPassword.Rounds, HashAlgorithmName.SHA256, 32);

        Assert.True(DbEditPassword.Check("test secret", salt, hash));
        Assert.False(DbEditPassword.Check("test secreT", salt, hash));
        Assert.False(DbEditPassword.Check("", salt, hash));
        Assert.False(DbEditPassword.Check("test secret", salt, hash.Reverse().ToArray()));
    }

    /// <summary>BNP1's Kolbe-only password is its own hash: a wrong one passes neither check.</summary>
    [Fact]
    public void KolbePassword_IsASeparateCheck()
    {
        Assert.False(KolbeEditPassword.Check(""));
        Assert.False(KolbeEditPassword.Check("test secret"));
        Assert.False(DbEditPassword.Check("test secret"));
    }

    [Fact]
    public void Add_GivesNewIdsNoRowUses_WithoutTheUserFilesMode_AndTheReloadListsThem()
    {
        using var db = PlainDb();
        var side = new GordonsSide(Folder);

        var added = side.Add("propellant", [UserPowder("A"), UserPowder("B")]);

        Assert.Equal(["26", "27"], added.Select(r => r.Get("id")));   // above Gordon's 20 and 25
        Assert.All(added, r => Assert.Equal("id", r.Names.First()));
        Assert.All(added, r => Assert.Equal("", r.Get("mode")));
        Assert.True(File.Exists(Path.Combine(Folder, "propellant.xml.bak")));   // the backup before the write
        Assert.True(GordonsSide.WasEdited(Folder));

        Assert.DoesNotContain(db.SearchPropellants(""), i => i.Maker == "Mine");   // not yet: the reload shows it
        Assert.True(db.ReloadFolder());
        var mine = db.SearchPropellants("Mine");
        Assert.Equal([26L, 27L], mine.Select(i => i.Id).Order());
        Assert.Equal("0.5", db.Entry("propellant", 26).Get("Ba"));
        Assert.Equal(4, db.SearchPropellants("").Count);
        var ids = UserDbFile.Read(Path.Combine(Folder, "propellant.xml")).Select(e => e.Entry.Get("id")).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    /// <summary>His Kriek_2026.projectile lists mname twice per entry, the maker first and an empty one
    /// later. Moved to Gordon's side, the row keeps the first (the maker), as the user list shows it.</summary>
    [Fact]
    public void Add_AProjectileWithTheMakerListedTwice_KeepsTheFirst()
    {
        using var db = PlainDb();
        var side = new GordonsSide(Folder);
        var bullet = UserEntry.FromRaw([("mname", "Kriek%20Bullets"), ("pname", "K140"), ("mode", "userfile"), ("mname", "")]);
        Assert.Equal("Kriek Bullets", bullet.Get("mname"));

        var added = Assert.Single(side.Add("projectile", [bullet]));

        Assert.True(db.ReloadFolder());
        Assert.Equal("Kriek Bullets", db.Entry("projectile", long.Parse(added.Get("id"))).Get("mname"));
        var row = Assert.Single(UserDbFile.Read(Path.Combine(Folder, "projectile.xml")), e => e.Entry.Get("pname") == "K140").Entry;
        Assert.Single(row.Names, n => n.Equals("mname", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A plain file with a field listed twice (any case) loads its first value.</summary>
    [Fact]
    public void Load_AFieldListedTwice_TheFirstWins()
    {
        Directory.CreateDirectory(Folder);
        ReloadingDb.StartEmpty(Folder);
        var row = UserEntry.FromRaw([("id", "5"), ("mname", "Kriek"), ("pname", "K140"), ("MNAME", "")]);
        File.WriteAllBytes(Path.Combine(Folder, "projectile.xml"), UserDbFile.Encode(UserDbFile.Write([("projectile", row)])));

        using var db = ReloadingDb.Open(Folder);
        Assert.True(db.Available, db.Reason);
        Assert.Equal("Kriek", db.Entry("projectile", 5).Get("mname"));
    }

    [Fact]
    public void Update_ReplacesTheRowById_AndDelete_RemovesIt()
    {
        using var db = PlainDb();
        var side = new GordonsSide(Folder, () => new DateTime(2026, 11, 10));

        var edited = db.Entry("caliber", 3).With("altname", "7.62x51");
        side.Update("caliber", 3, edited);
        db.ReloadFolder();
        Assert.Equal("7.62x51", db.Entry("caliber", 3).Get("altname"));
        Assert.Equal("2026-11-10", db.Entry("caliber", 3).Get("mdate"));
        Assert.Equal(["3", "9"], side.Rows("caliber").Select(r => r.Get("id")));   // kept in place, id first

        Assert.Equal(1, side.Delete("caliber", [9]));
        db.ReloadFolder();
        Assert.Equal([".308 Win"], db.SearchCalibers("").Select(i => i.Name));
        Assert.Throws<UserEntryGoneException>(() => side.Update("caliber", 9, edited));
        Assert.Equal(0, side.Delete("caliber", [9]));
    }

    [Fact]
    public void AUserPowdersOwnPicture_MovesIntoTheImageFileAndPictures()
    {
        using var db = PlainDb();
        var powder = PropellantPhoto.Set(UserPowder("Pic"), PropellantPhoto.Picture, "mine.jpg", Jpeg, DateTime.Now, "grtuser");
        var uuid = powder.Get("imageUuid");

        var row = Assert.Single(new GordonsSide(Folder).Add("propellant", [powder]));

        Assert.Empty(row.Children);
        Assert.Equal(uuid, row.Get("imageUuid"));
        Assert.Equal(Jpeg, File.ReadAllBytes(Path.Combine(Folder, "pictures", uuid + ".jpg")));
        db.ReloadFolder();
        Assert.Equal(Jpeg, db.Image(uuid));
        Assert.Equal(Jpeg, db.Image("pic-1"));   // Gordon's own picture stays
        Assert.Contains(db.Images(), i => i.Uuid == uuid && i.Name == "mine.jpg");
    }

    [Fact]
    public void CanEdit_OnlyThePlainFilesInTheUserFolder_NeverAnEncryptedDb()
    {
        using var plain = PlainDb();
        Assert.True(GordonsSide.CanEdit(plain, UserFolder));
        Assert.False(GordonsSide.CanEdit(plain, Path.Combine(_tmp, "other user")));
        using var encrypted = ReloadingDb.Open(TestSupport.GrtTestDb.Create(Path.Combine(_tmp, "enc"), ""));
        Assert.True(encrypted.Available, encrypted.Reason);
        Assert.False(GordonsSide.CanEdit(encrypted, UserFolder));
        Assert.False(encrypted.ReloadFolder());
    }

    [Fact]
    public void KeepCopy_CopiesTheWholeFolderBesideIt()
    {
        using var db = PlainDb();
        var now = new DateTime(2026, 11, 10, 19, 5, 0);

        var copy = GordonsSide.KeepCopy(Folder, now)!;
        var second = GordonsSide.KeepCopy(Folder, now)!;

        Assert.Equal(Path.Combine(UserFolder, "Database before import 2026-11-10 190500"), copy);
        Assert.Equal(copy + " 2", second);
        Assert.True(ReloadingDb.HasPlainFiles(copy));
        Assert.True(File.Exists(Path.Combine(copy, "pictures", "pic-1.jpg")));
        Assert.Null(GordonsSide.KeepCopy(Path.Combine(_tmp, "none"), now));
    }
}
