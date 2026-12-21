// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's database windows' full text search: every word must
/// match, '*' and '?' are wildcards, and each table searches GRT's own column set, in the main DB and the user's file
/// alike.</summary>
public sealed class DbSearchTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtsearch-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    const string Bullets =
        "INSERT INTO projectile(id,mname,pname,lotid,caliber,gdia,glen,gmass,gpressure,gfriction,gtaildiaA,gtaildiaB,gtailh," +
        "gtailtype,g1bc,g7bc,gUBCS,cdate,mdate,mode) VALUES" +
        "(7,'Sierra','MatchKing','L1','.308',7.82,31.5,168,300,50,7.0,6.5,2.5,1,0.462,0.218,'MSB1','2015-01-02','0000-00-00','')," +
        "(8,'Hornady','ELD-X','','.264',6.71,35.1,143,300,50,6.0,5.5,2.5,1,0.625,0.315,'HCT2','','',''); " +
        "INSERT INTO propellant(id,mname,pname,lotid,mode) VALUES(1,'Hodgdon','H4831','2020-04-14',''),(2,'Hodgdon','H4350','','');" +
        "INSERT INTO caliber(id,cipname,altname,standard,ciporigin,ciptype,mode) VALUES" +
        "(1,'308 Win','7.62x51','SAAMI','USA','2 Rifle',''),(2,'6.5 Creedmoor','','CIP','USA','2 Rifle','');";

    ReloadingDb Db() => ReloadingDb.Open(GrtTestDb.Create(_tmp, Bullets));

    [Theory]
    [InlineData("h48*1", "H4831")]
    [InlineData("H48?1", "H4831")]
    [InlineData("h4?1", "")]
    [InlineData("hod*350", "H4350")]
    [InlineData("50%", "")]
    [InlineData("h_831", "")]
    public void Wildcards_StarAndQuestionMark_OtherCharactersLiteral(string text, string hits)
    {
        using var db = Db();
        Assert.Equal(hits, string.Join(",", db.Search("propellant", text).Select(i => i.Name)));
        var user = new UserDb(Path.Combine(_tmp, "u"));
        user.Add("propellant", DbEntry.Blank("propellant").With("mname", "Hodgdon").With("pname", "H4831").With("lotid", "2020-04-14"));
        user.Add("propellant", DbEntry.Blank("propellant").With("mname", "Hodgdon").With("pname", "H4350"));
        Assert.Equal(hits, string.Join(",", user.Search("propellant", text).Select(i => i.Name).Order()));
    }

    [Theory]
    [InlineData("saami", "308 Win")]
    [InlineData("cip usa", "6.5 Creedmoor")]
    [InlineData("rifle", "308 Win,6.5 Creedmoor")]
    [InlineData("7.62x51", "308 Win")]
    public void Caliber_SearchesNameAltNameStandardOriginType(string text, string hits)
    {
        using var db = Db();
        Assert.Equal(hits, string.Join(",", db.Search("caliber", text).Select(i => i.Name).Order()));
        var user = new UserDb(Path.Combine(_tmp, "u"));
        foreach (var id in new long[] { 1, 2 }) user.Add("caliber", db.Entry("caliber", id));
        Assert.Equal(hits, string.Join(",", user.Search("caliber", text).Select(i => i.Name).Order()));
    }

    [Theory]
    [InlineData("168", "MatchKing")]
    [InlineData("msb1", "MatchKing")]
    [InlineData("6.71", "ELD-X")]
    [InlineData(".308 sierra", "MatchKing")]
    [InlineData("2015-01", "MatchKing")]
    public void Projectile_SearchesMassDiameterUbcsAndDates(string text, string hits)
    {
        using var db = Db();
        Assert.Equal(hits, string.Join(",", db.Search("projectile", text).Select(i => i.Name)));
        var user = new UserDb(Path.Combine(_tmp, "u"));
        foreach (var id in new long[] { 7, 8 }) user.Add("projectile", db.Entry("projectile", id).With("cdate", ""));
        if (text != "2015-01")   // the user file stamps its own creation date
            Assert.Equal(hits, string.Join(",", user.Search("projectile", text).Select(i => i.Name)));
    }

    [Fact]
    public void Projectiles_CarryGrtsListColumns()
    {
        using var db = Db();
        var mk = db.Search("projectile", "matchking").Single().Bullet!;
        Assert.Equal(7.82, mk.Diameter);
        Assert.Equal(("7.82", "168.0", "0.462", "0.218", "MSB1"), (mk.DiameterText, mk.GrainText, mk.G1Text, mk.G7Text, mk.Ubcs));
        Assert.Equal(("2015-01-02", ""), (mk.Created, mk.Changed));
        var user = new UserDb(Path.Combine(_tmp, "u"));
        user.Add("projectile", db.Entry("projectile", 8));
        Assert.Equal("0.625", user.Search("projectile", "").Single().Bullet!.G1Text);
        Assert.Null(db.Search("propellant", "").First().Bullet);
    }

    [Fact]
    public void Apply_WithOnly_FillsOnlyThoseColumns()
    {
        using var db = Db();
        var doc = LoadDocument.CreateEmpty();
        db.Apply("projectile", 7, doc, c => c != "glen");
        Assert.Equal(7.82, doc.GetNumber("projectile", "Dbul"), 6);
        Assert.Null(doc.Get("projectile", "glen"));
    }
}
