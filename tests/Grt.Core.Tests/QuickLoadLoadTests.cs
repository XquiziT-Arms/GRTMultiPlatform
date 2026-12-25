// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>QuickLOAD loads (.dat). The file here is made up for the test (made-up names and numbers); no QuickLOAD data.</summary>
public sealed class QuickLoadLoadTests : IDisposable
{
    readonly string _tmp = Path.Combine(Path.GetTempPath(), "gmp-qldat-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_tmp)) Directory.Delete(_tmp, true);
    }

    /// <summary>A made-up load in the file's layout: sections, "key= value" with leading-dot numbers.</summary>
    const string Sample = """
        [startup]
        commen=
        [metrics]
        pattyp=7 Testcal Magnum Long Brass
        laflen= 26
        patlan= 3
        sdepth= .5
        hullen= 2
        kalzug= .3
        sebert= .6
        volful= 61.6054189600
        wirkqu= 45
        brennr= 40
        gesweg= 600
        maxzul= 400
        pmetho=Piezo CIP
        bultyp=.300, 150, Testmaker Hunter 1234
        bulgew= 150
        bullen= 1.25
        conlen= 4
        condia= 5
        condid= 7.5
        ausinn= 2
        buldia= .3
        mulbc1= .45
        [chargedata]
        pulver=Testpowder TP42 *T
        abkof0= .5
        exwarm= 3700
        kappax= 1.24
        powden= 1.6
        prodeg= .25
        powwht= 50
        limiz1= .4
        anfdru= 25000000
        bulkdn= .9
        powtmp= 21
        """;

    static double Num(LoadDocument d, string s, string n) => d.GetNumber(s, n);

    [Fact]
    public void Values_SkipSectionsAndComments_TrimBothSides()
    {
        var v = QuickLoadLoads.Values("[a]\r\n; note\r\nkey = value = more \r\nempty=\r\nno equals\r\n");
        Assert.Equal("value = more", v["KEY"]);
        Assert.Equal("", v["empty"]);
        Assert.Equal(2, v.Count);
    }

    [Fact]
    public void OtherProgramsDat_IsRefused()
    {
        Assert.Throws<FormatException>(() => QuickLoadLoads.Convert("[game]\nlevel=3\npattyp=x\n", "/x/save.dat"));
        Assert.True(QuickLoadLoads.IsLoadFile("/x/Load.DAT"));
        Assert.False(QuickLoadLoads.IsLoadFile("/x/Load.grtload"));
    }

    [Fact]
    public void FileNumbers_BecomeGmpUnits_AndNoBurnValues()
    {
        var r = QuickLoadLoads.Convert(Sample, "/loads/My Load.dat");
        var d = r.Document;
        Assert.Equal("7 Testcal Magnum Long Brass", d.Get("caliber", "CaliberName"));
        Assert.Equal(76.2, Num(d, "caliber", "oal"), 6);          // 3 in
        Assert.Equal(50.8, Num(d, "caliber", "caselen"), 6);      // 2 in
        Assert.Equal(4, Num(d, "caliber", "casevol"), 4);         // 61.605 gr H2O
        Assert.Equal(7.62, Num(d, "caliber", "Dz"), 6);
        Assert.Equal(45, Num(d, "caliber", "Aeff"), 6);
        Assert.Equal(4000, Num(d, "caliber", "pMaxZul"), 6);      // 400 MPa
        Assert.Equal(0.6, Num(d, "caliber", "sebert"), 6);
        Assert.Equal(250, Num(d, "caliber", "ps"), 6);            // 25 000 000 Pa
        Assert.Equal("Piezo CIP", d.Get("caliber", "method"));
        Assert.Equal(660.4, Num(d, "gun", "xe"), 6);              // 26 in
        Assert.Equal("Testmaker", d.Get("projectile", "mname"));
        Assert.Equal("Hunter 1234", d.Get("projectile", "pname"));
        Assert.Equal(150 / 15.432358353, Num(d, "projectile", "mp"), 3);
        Assert.Equal(31.75, Num(d, "projectile", "glen"), 6);
        Assert.Equal(7.62, Num(d, "projectile", "Dbul"), 6);
        Assert.Equal(12.7, Num(d, "projectile", "gdepth"), 6);
        Assert.Equal(4, Num(d, "projectile", "gtailh"), 6);
        Assert.Equal(5, Num(d, "projectile", "gTailDiaA"), 6);
        Assert.Equal(7.5, Num(d, "projectile", "gTailDiaB"), 6);
        Assert.Equal(2, Num(d, "projectile", "gTailType"), 6);
        Assert.Equal(0, Num(d, "projectile", "g1bc"));            // a BC only from a match, as Gordon's
        Assert.Equal(50 / 15.432358353, Num(d, "propellant", "mc"), 4);
        Assert.Equal(21, Num(d, "propellant", "pt"), 6);
        // QuickLOAD's powder model doesn't fit: none of its burn values, and no powder named
        Assert.Null(d.Get("propellant", "Ba"));
        Assert.Null(d.Get("propellant", "Qex"));
        Assert.Null(d.Get("propellant", "pname"));
        Assert.Equal("Testpowder TP42 *T", r.Powder);
        Assert.Null(r.CaliberFound);
        Assert.Null(r.BulletFound);
        Assert.Null(r.PowderFound);
        // a new load named after the file, unsaved; its first save goes next to the file
        Assert.Null(d.Path);
        Assert.Equal("My Load", d.Caption);
        Assert.Equal(Path.Combine("/loads", "My Load.grtload"), d.CopyPath);
        Assert.True(d.Changed);
    }

    [Fact]
    public void Matches_TakeTheDatabaseEntries_FileNumbersKept()
    {
        var path = TestSupport.GrtTestDb.Create(_tmp,
            "INSERT INTO caliber(id,cipname,altname,standard,ciptype,L3,L6,V,c_Z,c_Q,Pmax,sebert,c_u_) VALUES"
            + "(1,'7 Testcal Magnum','','CIP','1','51','77','60','7.6','44','4300','0.5','254'),"
            + "(2,'7 Testcal Magnum (SAAMI)','','SAAMI','1','51','77','60','7.6','44','4300','0.5','254');",
            "INSERT INTO projectile(id,mname,pname,lotid,caliber,gdia,gmass,glen,g1bc,g7bc,gpressure) VALUES"
            + "(1,'Testmaker','Hunter #1234','','.300','7.62','150','31.7','0.45','0.23','300');",
            "INSERT INTO propellant(id,mname,pname,lotid,Ba,Qex,k,a0,z1,z2,pc,pcd,pt) VALUES"
            + "(1,'Testpowder','TP42','','0.6','3800','1.23','0.8','0.3','0.7','1600','950','21');");
        using var db = ReloadingDb.Open(path);
        var r = QuickLoadLoads.Convert(Sample, "/loads/My Load.dat", QuickLoadLookup.From(db, null));
        var d = r.Document;
        // "7 Testcal Magnum Long Brass" → "7 Testcal Magnum": its drawing and twist; the file's numbers stay
        Assert.Equal("7 Testcal Magnum", r.CaliberFound);
        Assert.Equal("7 Testcal Magnum", d.Get("caliber", "CaliberName"));
        Assert.Equal("1", d.GetVar("caliberfile", "ciptype"));
        Assert.Equal(254, Num(d, "gun", "twistlen"), 6);
        Assert.Equal(76.2, Num(d, "caliber", "oal"), 6);
        Assert.Equal(4000, Num(d, "caliber", "pMaxZul"), 6);
        Assert.Equal(660.4, Num(d, "gun", "xe"), 6);
        // the bullet: its name and BCs from the database, the file's sizes and shot-start pressure
        Assert.Equal("Testmaker Hunter #1234", r.BulletFound);
        Assert.Equal("Hunter #1234", d.Get("projectile", "pname"));
        Assert.Equal(0.45, Num(d, "projectile", "g1bc"), 6);
        Assert.Equal(0.23, Num(d, "projectile", "g7bc"), 6);
        Assert.Equal(31.75, Num(d, "projectile", "glen"), 6);
        Assert.Equal(250, Num(d, "caliber", "ps"), 6);
        // the powder: the database's burn values, never QuickLOAD's; the file's charge and temperature
        Assert.Equal("Testpowder TP42", r.PowderFound);
        Assert.Equal(0.6, Num(d, "propellant", "Ba"), 6);
        Assert.Equal(3800, Num(d, "propellant", "Qex"), 6);
        Assert.Equal(50 / 15.432358353, Num(d, "propellant", "mc"), 4);
    }

    [Fact]
    public void SaamiFile_TakesTheSaamiCaliber_WhenOneNameHasBoth()
    {
        var path = TestSupport.GrtTestDb.Create(_tmp,
            "INSERT INTO caliber(id,cipname,altname,standard) VALUES(1,'7 Testcal','','CIP'),(2,'7 Testcal','','SAAMI');");
        using var db = ReloadingDb.Open(path);
        var lookup = QuickLoadLookup.From(db, null);
        Assert.Equal(2, lookup.Caliber("7 testcal", "SAAMI") is { } s ? int.Parse(s.Get("id") is { Length: > 0 } id ? id : "2") : 0);
        Assert.NotNull(lookup.Caliber("7 Testcal", "CIP"));
        Assert.Null(lookup.Caliber("7 Testcal", "Wildcat"));   // two left: Gordon's takes none
    }

    [Fact]
    public void BulletName_LosesCaliberAndWeight_MakerFromTheKnownOnes()
    {
        Assert.Equal(("Testmaker", "Hunter 1234"), QuickLoadBullets.NameOf(".300, 150, Testmaker Hunter 1234"));
        Assert.Equal(("Two Word", "Bullet X"), QuickLoadBullets.NameOf(".300, 150, Two Word Bullet X", ["Two Word"]));
        Assert.Equal(("Solo", "Solo"), QuickLoadBullets.NameOf("Solo"));
        Assert.Equal("Testpowder TP42", QuickLoadLoads.PowderOf("Testpowder TP42 *T"));
    }
}
