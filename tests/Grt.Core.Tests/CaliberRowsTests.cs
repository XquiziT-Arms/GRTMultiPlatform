// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>One change for many calibers, in the user's file and on Gordon's side, and a CIP and a
/// SAAMI cartridge of the same name side by side.</summary>
public sealed class CaliberRowsTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtcalrows-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    static UserEntry Caliber(string name, string org, string link = "") =>
        DbEntry.Blank("caliber").With("cipname", name).With("standard", org).With("cippdf", link);

    [Fact]
    public void User_TheSameNameUnderAnotherOrg_IsNoDuplicate()
    {
        var db = new UserDb(Path.Combine(_tmp, "user"));
        Assert.Equal(".308 Win", db.Add("caliber", Caliber(".308 Win", "CIP")).Get("cipname"));
        Assert.Equal(".308 Win", db.Add("caliber", Caliber(".308 Win", "SAAMI")).Get("cipname"));
        Assert.Equal(".308 Win Copy1", db.Add("caliber", Caliber(".308 Win", "saami")).Get("cipname"));
        // a name alone among the taken keys (a load's question) is taken whatever the Org.
        Assert.Equal(".30-06 Copy1", db.Add("caliber", Caliber(".30-06", "CIP"),
            new HashSet<string> { DbEntry.Key("caliber", "", ".30-06", "") }).Get("cipname"));
    }

    [Fact]
    public void User_BringIn_ReplacesTheOneOfTheSameOrg()
    {
        var db = new UserDb(Path.Combine(_tmp, "user"));
        db.Add("caliber", Caliber(".308 Win", "CIP"));
        db.Add("caliber", Caliber(".308 Win", "SAAMI"));
        db.BringIn("caliber", [Caliber(".308 Win", "SAAMI", "https://example.org/a.pdf")]);
        Assert.Equal([("CIP", ""), ("SAAMI", "https://example.org/a.pdf")],
            db.Entries("caliber").Select(e => (e.Get("standard"), e.Get("cippdf"))));
    }

    [Fact]
    public void User_UpdateMany_ChangesTheGivenOnes_AndWritesNothingForNone()
    {
        var db = new UserDb(Path.Combine(_tmp, "user"));
        var a = db.Add("caliber", Caliber("A", "SAAMI"));
        var b = db.Add("caliber", Caliber("B", "SAAMI", "x.pdf"));
        db.Add("caliber", Caliber("C", "CIP"));
        Assert.Equal(1, db.UpdateMany("caliber", [a, b, Caliber("gone", "SAAMI")], e => e.With("cippdf", "x.pdf")));
        Assert.Equal(["x.pdf", "x.pdf", ""], db.Entries("caliber").Select(e => e.Get("cippdf")));
        var bytes = File.ReadAllBytes(db.PathOf("caliber"));
        Assert.Equal(0, db.UpdateMany("caliber", db.Entries("caliber").Take(2).ToList(), e => e.With("cippdf", "x.pdf")));
        Assert.Equal(bytes, File.ReadAllBytes(db.PathOf("caliber")));
    }

    [Fact]
    public void Gordons_Change_OnlyTheseIds_InOneWrite_IdsKept()
    {
        var user = Path.Combine(_tmp, "user");
        var folder = ReloadingDb.PlainFolder(user);
        using (var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(_tmp,
            "INSERT INTO caliber(id,cipname,standard,mode) VALUES(3,'A','CIP',''),(9,'B','SAAMI',''),(12,'C','SAAMI','');")))
            db.SavePlainFiles(folder, cancel: TestContext.Current.CancellationToken);
        var side = new GordonsSide(folder);
        Assert.Equal(0, side.Change("caliber", [3, 9], e => e));
        Assert.False(GordonsSide.WasEdited(folder));
        Assert.Equal(2, side.Change("caliber", [9, 12, 99], e => e.With("cippdf", "x.pdf")));
        Assert.True(GordonsSide.WasEdited(folder));
        using var after = ReloadingDb.Open(folder);
        Assert.Equal([(3L, ""), (9L, "x.pdf"), (12L, "x.pdf")],
            after.Search("caliber", "").OrderBy(i => i.Id).Select(i => (i.Id, i.Info!.Pdf)));
    }
}
