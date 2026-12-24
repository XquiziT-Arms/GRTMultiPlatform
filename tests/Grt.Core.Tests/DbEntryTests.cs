// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

public sealed class DbEntryTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtentry-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    const string Bullet =
        "INSERT INTO projectile(id,mname,pname,lotid,caliber,gdia,glen,gmass,gpressure,gfriction,gtaildiaA,gtaildiaB,gtailh," +
        "gtailtype,g1bc,g7bc,gUBCS,mode) VALUES(7,'Test Maker','Test Bullet','L1','.308',7.82,31.5,168,300,50,7.0,6.5,2.5,1,0.45,0.23,'','');";

    ReloadingDb Db(params string[] inserts) => ReloadingDb.Open(GrtTestDb.Create(_tmp, inserts));

    [Fact]
    public void Find_KnowsSymbols_CaseInsensitive_GrIsGrain()
    {
        Assert.Same(UnitCatalog.Millimetre, UnitCatalog.Find("MM"));
        Assert.Same(UnitCatalog.Grain, UnitCatalog.Find("gr"));
        Assert.Null(UnitCatalog.Find("kJ/kg"));
        Assert.Null(UnitCatalog.Find(""));
    }

    [Fact]
    public void Search_HidesHiddenAndUserfileRows()
    {
        using var db = Db(
            "INSERT INTO propellant(mname,pname,lotid,mode) VALUES('A','Shown','',''),('A','NullMode','',NULL)," +
            "('A','Hidden','','hidden'),('A','Cached','','userfile');");
        Assert.Equal(new[] { "NullMode", "Shown" }, db.Search("propellant", "").Select(i => i.Name));
    }

    [Fact]
    public void Entry_IsTheRowInDbOrder_WithoutIdAndGeloescht()
    {
        using var db = Db(Bullet);
        var e = db.Entry("projectile", 7);
        Assert.Equal(DbEntry.Columns["projectile"], e.Names);
        Assert.Equal("Test Bullet", e.Get("pname"));
        Assert.Equal("7.82", e.Get("gdia"));
        Assert.Equal("", e.Get("descr"));
    }

    [Fact]
    public void Apply_FromXmlEntry_EqualsApply_FromDbRow()
    {
        using var db = Db(Bullet);
        var fromDb = LoadDocument.CreateEmpty();
        db.Apply("projectile", 7, fromDb);
        // GRT writes doubles with 17 digits; the same number must fill the load the same way.
        var xml = db.Entry("projectile", 7).With("gdia", "7.8200000000000003");
        var fromXml = LoadDocument.CreateEmpty();
        DbEntry.Apply("projectile", xml.Get, fromXml);
        foreach (var f in DbEntry.LoadFields("projectile").Append("ProjectileName"))
            Assert.Equal(fromDb.Get("projectile", f), fromXml.Get("projectile", f));
        Assert.Equal("Test Maker, Test Bullet, 0.308, 168.00 grain", fromDb.Get("projectile", "ProjectileName"));
    }

    /// <summary>GRT's solver reads Dbul in mm whatever the attribute says, and mp in its own unit.</summary>
    [Fact]
    public void Apply_WritesGrtsFixedUnit_MpInItsOwnUnit()
    {
        var doc = new LoadDocument(XDocument.Parse(
            "<GordonsReloadingTool><InnerBallistikInput><projectile><input name=\"Dbul\" value=\"0.3\" unit=\"in\" type=\"decimal\" descr=\"\" />" +
            "<input name=\"mp\" value=\"1\" unit=\"grain\" type=\"decimal\" descr=\"\" />" +
            "</projectile></InnerBallistikInput></GordonsReloadingTool>"));
        var e = UserEntry.FromValues([("gdia", "7.82"), ("gmass", "168")]);
        DbEntry.Apply("projectile", e.Get, doc);
        Assert.Equal(7.82, doc.GetNumber("projectile", "Dbul"), 9);
        Assert.Equal(168, doc.GetNumber("projectile", "mp"), 9);
        var (w, _) = doc.ToEngineInputs();
        Assert.Equal(7.82 / 1000, w.Dbul, 12);
        Assert.Equal(168 * UnitCatalog.Grain.Factor, w.mp, 12);
    }

    [Fact]
    public void Apply_IntoANewMp_WritesGrams()
    {
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("projectile", UserEntry.FromValues([("gmass", "168")]).Get, doc);
        Assert.Equal("g", doc.UnitOf("projectile", "mp"));
        Assert.Equal(168 * UnitCatalog.Grain.Factor / UnitCatalog.Gram.Factor, doc.GetNumber("projectile", "mp"), 9);
    }

    [Fact]
    public void FromLoad_ConvertsBackToDbUnits()
    {
        var doc = new LoadDocument(XDocument.Parse(
            "<GordonsReloadingTool><InnerBallistikInput><projectile><input name=\"Dbul\" value=\"7.8232\" unit=\"in\" type=\"decimal\" descr=\"\" />" +
            "<input name=\"mp\" value=\"10.886\" unit=\"g\" type=\"decimal\" descr=\"\" />" +
            "<input name=\"pname\" value=\"B\" unit=\"\" type=\"string\" descr=\"\" /></projectile></InnerBallistikInput></GordonsReloadingTool>"));
        var cols = DbEntry.FromLoad("projectile", doc).ToDictionary(c => c.Column, c => c.Value);
        Assert.Equal(7.8232, double.Parse(cols["gdia"], CultureInfo.InvariantCulture), 9);   // mm whatever the attribute says
        Assert.Equal(10.886 / 1000 / UnitCatalog.Grain.Factor, double.Parse(cols["gmass"], CultureInfo.InvariantCulture), 9);
        Assert.Equal("B", cols["pname"]);
        Assert.Equal(".308", cols["caliber"]);
    }

    [Fact]
    public void Merge_WritesOnlyChangedColumns_KeepsRawText()
    {
        var entry = DbEntry.Blank("projectile").With("pname", "Old").With("gdia", "7.82")
            .With("futurefield", "keep");
        var raw = UserEntry.FromRaw(entry.Fields.Select(f => f.Name == "gdia" ? (f.Name, "7.8200000000000003") : f));
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("projectile", raw.Get, doc);
        var before = DbEntry.FromLoad("projectile", doc);
        doc.Set("projectile", "pname", "New");
        var merged = DbEntry.Merge(raw, before, DbEntry.FromLoad("projectile", doc));
        Assert.Equal("New", merged.Get("pname"));
        Assert.Equal("7.8200000000000003", merged.Fields.Single(f => f.Name == "gdia").Raw);
        Assert.Equal("keep", merged.Get("futurefield"));
    }

    [Fact]
    public void Key_MakerNameLot_IgnoringCase_CaliberAndGunByNameOnly()
    {
        Assert.Equal(DbEntry.Key("projectile", "Berger", "Hybrid", "L1"), DbEntry.Key("projectile", "BERGER", "hybrid", "l1"));
        Assert.NotEqual(DbEntry.Key("projectile", "Berger", "Hybrid", "L1"), DbEntry.Key("projectile", "Berger", "Hybrid", "L2"));
        Assert.Equal(DbEntry.Key("caliber", "CIP", ".308 Win", ""), DbEntry.Key("caliber", "SAAMI", ".308 WIN", "x"));
        Assert.Equal("cipname", DbEntry.NameColumn("caliber"));
        Assert.Equal("name", DbEntry.NameColumn("gun"));
        Assert.Equal("pname", DbEntry.NameColumn("propellant"));
    }

    /// <summary>In a list the CIP and the SAAMI cartridge of one name are two rows.</summary>
    [Fact]
    public void RowKey_ACalibersOrgCounts_TheRestAsKey()
    {
        Assert.NotEqual(DbEntry.RowKey("caliber", "CIP", ".308 Win", ""), DbEntry.RowKey("caliber", "SAAMI", ".308 Win", ""));
        Assert.Equal(DbEntry.RowKey("caliber", "saami", ".308 WIN ", "x"), DbEntry.RowKey("caliber",
            DbEntry.Blank("caliber").With("cipname", ".308 Win").With("standard", "SAAMI")));
        Assert.Equal(DbEntry.Key("propellant", "Hodgdon", "H4831", ""), DbEntry.RowKey("propellant", "Hodgdon", "H4831", ""));
    }

    [Theory]
    [InlineData("SAAMI", ".308 Win (SAAMI)", ".308 Win")]
    [InlineData("saami ", ".308 Win(Saami) ", ".308 Win")]
    [InlineData("CIP", ".308 Win (SAAMI)", null)]
    [InlineData("SAAMI", ".308 Win", null)]
    [InlineData("SAAMI", "(SAAMI)", null)]
    [InlineData("SAAMI", "(SAAMI) .308 Win", null)]
    public void WithoutSaami_OnlyTheEndOfASaamiName(string org, string name, string? bare) =>
        Assert.Equal(bare, DbEntry.WithoutSaami(org, name));

    [Fact]
    public void Blank_HasEveryColumn_Empty()
    {
        var b = DbEntry.Blank("gun");
        Assert.Equal(DbEntry.Columns["gun"], b.Names);
        Assert.All(b.Names, n => Assert.Equal("", b.Get(n)));
    }

    // .22 ARC from GRT's DB; a GRT load of it saved caselen 38.735 mm, Aeff 25.032 mm², casevol 2.266 cm³.
    static UserEntry Arc() => DbEntry.Blank("caliber").With("cipname", ".22 ARC AR-15").With("L3", "38.73")
        .With("L6", "57.4").With("V", "35.0").With("c_Q", "25.03").With("G1", "5.69").With("Pmax", "3585.27")
        .With("sebert", "0.6").With("R1", "11.2");

    [Fact]
    public void Apply_Caliber_FillsEveryCaliberInput()
    {
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Arc().Get, doc);
        Assert.Equal(".22 ARC AR-15", doc.Get("caliber", "CaliberName"));
        Assert.Equal(38.73, doc.GetNumber("caliber", "caselen"), 9);
        Assert.Equal(57.4, doc.GetNumber("caliber", "oal"), 9);
        Assert.Equal("cm3", doc.UnitOf("caliber", "casevol"));
        Assert.Equal(35.0 / 15.40135474, doc.GetNumber("caliber", "casevol"), 9);
        Assert.Equal("mm2", doc.UnitOf("caliber", "Aeff"));
        Assert.Equal(25.03, doc.GetNumber("caliber", "Aeff"), 9);
        Assert.Equal(5.69, doc.GetNumber("caliber", "Dz"), 9);
        Assert.Equal(3585.27, doc.GetNumber("caliber", "pMaxZul"), 9);
        Assert.Equal(0.6, doc.GetNumber("caliber", "sebert"), 9);
    }

    // .308 Win as GRT's DB holds it: G1 (bullet at the case mouth) 7.85 mm, Z (groove) 7.82, F (land) 7.62.
    static UserEntry Win308() => DbEntry.Blank("caliber").With("cipname", ".308 Win").With("G1", "7.85")
        .With("c_Z", "7.82").With("c_F", "7.62").With("Pmax", "4150");

    [Fact]   // .308 Win showed a groove diameter of .309"; Z is .308"
    public void Apply_Caliber_GrooveDiameterIsCipZ_NotTheMouthDiameterG1()
    {
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Win308().Get, doc);
        Assert.Equal(7.82, doc.GetNumber("caliber", "Dz"), 9);
        Assert.Equal(".308", (doc.GetNumber("caliber", "Dz") / 25.4).ToString(".000", CultureInfo.InvariantCulture));

        DbEntry.Apply("caliber", Win308().With("c_Z", "").Get, doc);   // no Z (an older user entry): G1 as before
        Assert.Equal(7.85, doc.GetNumber("caliber", "Dz"), 9);

        // saving the load's caliber puts a measured groove into Z and leaves the cartridge drawing's G1 alone
        DbEntry.Apply("caliber", Win308().Get, doc);
        doc.SetNumber("caliber", "Dz", 7.84, "mm");
        doc.Set("caliber", "CaliberName", ".308 Win my barrel");
        var e = DbEntry.EntryFromLoad("caliber", doc);
        Assert.Equal(7.84, double.Parse(e.Get("c_Z"), CultureInfo.InvariantCulture), 9);
        Assert.Equal("7.85", e.Get("G1"));
    }

    [Fact]   // The CIP rifling twist u fills the Twist Length; none keeps the load's
    public void Apply_Caliber_FillsTheTwistLengthFromU_WhenTheDbHasOne()
    {
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Arc().With("c_u_", "178").Get, doc);
        Assert.Equal(178, doc.GetNumber("gun", "twistlen"), 9);
        Assert.Equal("mm", doc.UnitOf("gun", "twistlen"));

        DbEntry.Apply("caliber", Arc().With("cipname", "No twist").Get, doc);
        Assert.Equal(178, doc.GetNumber("gun", "twistlen"), 9);

        DbEntry.Apply("caliber", Arc().With("c_u_", "305").Get, doc, c => c == "L3");   // the designer's edited columns only
        Assert.Equal(178, doc.GetNumber("gun", "twistlen"), 9);
    }

    [Fact]   // The whole caliberfile record goes to the user DB, not just the inputs
    public void EntryFromLoad_Caliber_TakesTheCaliberfileRecord_NotTheInputs()
    {
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Arc().With("ciptype", "1 rimless").With("c_Fe", "0.10").Get, doc);
        doc.Set("caliber", "CaliberName", ".22 ARC Transfer");     // renamed so it can be added
        var e = DbEntry.EntryFromLoad("caliber", doc);
        Assert.Equal(".22 ARC Transfer", e.Get("cipname"));
        Assert.Equal("11.2", e.Get("R1"));
        Assert.Equal("1 rimless", e.Get("ciptype"));
        Assert.Equal("0.10", e.Get("c_Fe"));
        Assert.Equal("57.4", e.Get("L6"));
        Assert.Equal("38.73", e.Get("L3"));
    }

    [Fact]   // the user's measured case capacity, trim length and cartridge length win over the CIP record
    public void EntryFromLoad_Caliber_EditedInputsWin_OverTheRecord()
    {
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Arc().Get, doc);
        doc.SetNumber("caliber", "casevol", 2.2, "cm3");
        doc.SetNumber("caliber", "caselen", 38.5, "mm");
        doc.SetNumber("caliber", "oal", 60, "mm");
        doc.Set("caliber", "CaliberName", ".22 ARC my brass");
        var e = DbEntry.EntryFromLoad("caliber", doc);
        Assert.Equal(2.2 * 15.40135474, double.Parse(e.Get("V"), CultureInfo.InvariantCulture), 6);
        Assert.Equal(38.5, double.Parse(e.Get("L3"), CultureInfo.InvariantCulture), 9);
        Assert.Equal(60, double.Parse(e.Get("L6"), CultureInfo.InvariantCulture), 9);
    }

    [Fact]   // nothing edited: GRT's raw text of every mapped column survives, even one converted to cm3 and back
    public void EntryFromLoad_Caliber_NoEdits_KeepsTheRecordsRawText()
    {
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Arc().With("V", "35.00").With("Pmax", "3585.270").Get, doc);
        doc.Set("caliber", "CaliberName", ".22 ARC Transfer");
        var e = DbEntry.EntryFromLoad("caliber", doc);
        Assert.Equal("35.00", e.Get("V"));
        Assert.Equal("3585.270", e.Get("Pmax"));
        Assert.Equal("25.03", e.Get("c_Q"));
        Assert.Equal("5.69", e.Get("G1"));
        Assert.Equal("0.6", e.Get("sebert"));
        Assert.Equal("38.73", e.Get("L3"));
    }

    [Fact]   // A tester's 26 gr bullet was saved as 25.999999999901327 gr
    public void FromLoad_RoundsAwayConversionNoise_KeepsUnconvertedNumbersAsTheyAre()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("projectile", "mp", 1.684771659993606, "g");
        doc.SetNumber("projectile", "g1bc", 0.123456789012345, "");
        var cols = DbEntry.FromLoad("projectile", doc).ToDictionary(c => c.Column, c => c.Value);
        Assert.Equal("26", cols["gmass"]);
        Assert.Equal("0.123456789012345", cols["g1bc"]);
    }

    [Fact]
    public void EntryFromLoad_Caliber_WithoutCaliberfile_TakesTheInputs()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.Set("caliber", "CaliberName", "Wildcat");
        doc.SetNumber("caliber", "oal", 60, "mm");
        var e = DbEntry.EntryFromLoad("caliber", doc);
        Assert.Equal("Wildcat", e.Get("cipname"));
        Assert.Equal(60, double.Parse(e.Get("L6"), CultureInfo.InvariantCulture), 9);
        Assert.Equal("", e.Get("R1"));
    }

    [Fact]
    public void EntryFromLoad_Caliber_FillsColumnsTheCaliberfileLeavesBlank_FromTheInputs()
    {
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Arc().With("L6", "").Get, doc);
        doc.SetNumber("caliber", "oal", 60, "mm");
        Assert.Equal(60, double.Parse(DbEntry.EntryFromLoad("caliber", doc).Get("L6"), CultureInfo.InvariantCulture), 9);
    }

    [Theory]   // A pistol caliber gets a 170 mm barrel; every other type 24"
    [InlineData("4 pistol/revolver", 170)]
    [InlineData("1 rifle", 609.6)]
    [InlineData("", 609.6)]
    public void Apply_Caliber_PresetsTheBarrelLengthFromTheType_WhenEmpty(string type, double mm)
    {
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Arc().With("ciptype", type).Get, doc);
        Assert.Equal(mm, doc.GetNumber("gun", "xe"), 9);
        Assert.Equal("mm", doc.UnitOf("gun", "xe"));
    }

    [Fact]
    public void Apply_Caliber_KeepsABarrelLengthAlreadySet()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("gun", "xe", 510, "mm");
        DbEntry.Apply("caliber", Arc().With("ciptype", "4 pistol/revolver").Get, doc);
        Assert.Equal(510, doc.GetNumber("gun", "xe"), 9);
    }

    [Theory]   // A pistol's preset left in the tab, or an older version's 600 mm, follows the new caliber
    [InlineData(170, "mm", "1 rifle", 609.6)]
    [InlineData(600, "mm", "4 pistol/revolver", 170)]
    [InlineData(609.6, "mm", "4 pistol/revolver", 170)]
    [InlineData(170, "in", "1 rifle", 609.6)]   // mm whatever the attribute says, as GRT reads it
    public void Apply_Caliber_ReplacesABarrelLengthThatIsStillAPreset(double xe, string unit, string type, double want)
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("gun", "xe", xe, unit);
        DbEntry.Apply("caliber", Arc().With("ciptype", type).Get, doc);
        Assert.Equal(want, doc.GetNumber("gun", "xe"), 9);
        Assert.Equal(unit, doc.UnitOf("gun", "xe"));
    }

    [Fact]
    public void Apply_Caliber_KeepsAPresetBarrelLengthConfirmedAsMeasured()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("gun", "xe", 170, "mm");
        Measured.Confirm(doc, "gun", "xe");
        DbEntry.Apply("caliber", Arc().With("ciptype", "1 rifle").Get, doc);
        Assert.Equal(170, doc.GetNumber("gun", "xe"), 9);
    }

    [Fact]
    public void Apply_Caliber_PresetsTheBarrelLength_InMm_WhateverTheUnitAttribute()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("gun", "xe", 0, "in");
        DbEntry.Apply("caliber", Arc().With("ciptype", "4 pistol/revolver").Get, doc);
        Assert.Equal(170, doc.GetNumber("gun", "xe"), 9);
    }

    [Fact]
    public void Apply_Caliber_WritesMm_WhateverTheUnitAttribute()
    {
        var doc = new LoadDocument(XDocument.Parse(
            "<GordonsReloadingTool><InnerBallistikInput><caliber><input name=\"caselen\" value=\"1\" unit=\"in\" type=\"decimal\" descr=\"\" />" +
            "</caliber></InnerBallistikInput></GordonsReloadingTool>"));
        DbEntry.Apply("caliber", Arc().Get, doc);
        Assert.Equal(38.73, doc.GetNumber("caliber", "caselen"), 9);
    }

    [Fact]
    public void Apply_Caliber_WritesTheCaliberfile_InTheSameUndoStep()   // the cartridge drawing reads it
    {
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Arc().Get, doc);
        Assert.Equal("38.73", doc.GetVar("caliberfile", "L3"));
        Assert.Equal("11.2", doc.GetVar("caliberfile", "R1"));
        Assert.Equal(".22 ARC AR-15", doc.GetVar("caliberfile", "cipname"));
        doc.Undo();
        Assert.Null(doc.GetVar("caliberfile", "L3"));
        Assert.Equal(0, doc.GetNumber("caliber", "caselen"));
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void FromLoad_Caliber_ReturnsVolumeInGrainsH2O()
    {
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Arc().Get, doc);
        var cols = DbEntry.FromLoad("caliber", doc).ToDictionary(c => c.Column, c => c.Value);
        Assert.Equal(35.0, double.Parse(cols["V"], CultureInfo.InvariantCulture), 9);
        Assert.Equal(38.73, double.Parse(cols["L3"], CultureInfo.InvariantCulture), 9);
        Assert.Equal(57.4, double.Parse(cols["L6"], CultureInfo.InvariantCulture), 9);
        Assert.Equal(25.03, double.Parse(cols["c_Q"], CultureInfo.InvariantCulture), 9);
    }

    [Fact]
    public void Apply_UnknownTable_Throws()
    {
        Assert.Throws<ArgumentException>(() => DbEntry.Apply("gun", _ => "", LoadDocument.CreateEmpty()));
    }

    [Fact]
    public void Apply_IsOneUndoStep()
    {
        var doc = new LoadDocument(XDocument.Parse(
            "<GordonsReloadingTool><InnerBallistikInput><projectile><input name=\"Dbul\" value=\"0.3\" unit=\"in\" type=\"decimal\" descr=\"\" />" +
            "</projectile></InnerBallistikInput></GordonsReloadingTool>"));
        DbEntry.Apply("projectile", UserEntry.FromValues([("gdia", "7.82"), ("gmass", "168")]).Get, doc);
        doc.Undo();
        Assert.False(doc.CanUndo);
        Assert.Equal(0.3, doc.GetNumber("projectile", "Dbul"));
        Assert.Null(doc.Get("projectile", "mp"));
        Assert.Null(doc.Get("projectile", "ProjectileName"));
    }

    [Fact]
    public void Apply_Projectile_SetsTheSolversInitialPressure()   // A new load picked its bullet but ran at ps 0
    {
        var doc = LoadDocument.CreateNew();
        DbEntry.Apply("projectile", UserEntry.FromValues([("mname", "A"), ("pname", "B"), ("gpressure", "250")]).Get, doc);
        Assert.Equal(250, doc.GetNumber("caliber", "ps"));
    }

    /// <summary>Gordon's Reloading Tool's pick (SetValuesFromProjectile): a bullet without an initial pressure sets
    /// ps to 80 bar for CIP caliber types 4 and 7, else 250; the bullet's own gpressure stays 0.</summary>
    [Theory]
    [InlineData(null, 250)]
    [InlineData("1", 250)]
    [InlineData("4", 80)]
    [InlineData("7", 80)]
    public void Apply_Projectile_WithoutInitialPressure_SetsGordonsDefault(string? ciptype, double want)
    {
        var doc = LoadDocument.CreateNew();
        doc.SetNumber("caliber", "ps", 150, "bar");
        if (ciptype != null) doc.SetVar("caliberfile", "ciptype", ciptype);
        DbEntry.Apply("projectile", UserEntry.FromValues([("mname", "A"), ("pname", "B")]).Get, doc);
        Assert.Equal(want, doc.GetNumber("caliber", "ps"));
        Assert.Equal(0, doc.GetNumber("projectile", "gpressure"));
    }

    /// <summary>A bullet added to the database from a load takes the load's ps, the Initial pressure row's value
    /// (Gordon's keeps the bullet's gpressure equal to it).</summary>
    [Fact]
    public void FromLoad_Projectile_InitialPressureIsTheLoadsPs()
    {
        var doc = LoadDocument.CreateNew();
        doc.SetNumber("caliber", "ps", 300, "bar");
        doc.SetNumber("projectile", "gpressure", 172, "bar");
        Assert.Contains(("gpressure", "300"), DbEntry.FromLoad("projectile", doc));
    }

    static LoadDocument WithBbto(string mname, string pname, string bbto, string unit = "mm") => new(XDocument.Parse(
        "<GordonsReloadingTool><InnerBallistikInput><projectile>" +
        $"<input name=\"mname\" value=\"{mname}\" unit=\"\" type=\"string\" descr=\"\" />" +
        $"<input name=\"pname\" value=\"{pname}\" unit=\"\" type=\"string\" descr=\"\" />" +
        $"<input name=\"bbto\" value=\"{bbto}\" unit=\"{unit}\" type=\"decimal\" descr=\"\" />" +
        "</projectile></InnerBallistikInput></GordonsReloadingTool>"));

    [Fact]
    public void Apply_Projectile_FillsBbto_FromTheUserEntry_InMm()   // BBTO is the user DB's
    {
        var doc = WithBbto("A", "Old", "2", "in");
        DbEntry.Apply("projectile", UserEntry.FromValues([("mname", "B"), ("pname", "New"), ("bbto", "25.4")]).Get, doc);
        Assert.Equal(25.4, doc.GetNumber("projectile", "bbto"), 9);
    }

    [Fact]
    public void Apply_Projectile_WithoutBbto_ClearsIt_ForAnotherBullet()   // a stale BBTO gives a wrong seating depth
    {
        var doc = WithBbto("A", "Old", "20");
        DbEntry.Apply("projectile", UserEntry.FromValues([("mname", "A"), ("pname", "New")]).Get, doc);
        Assert.Null(doc.Get("projectile", "bbto"));
    }

    [Fact]
    public void Apply_Projectile_WithoutBbto_KeepsIt_ForTheSameBullet()   // entered on the fly, then re-picked
    {
        var doc = WithBbto("A", "Old", "20");
        DbEntry.Apply("projectile", UserEntry.FromValues([("mname", "a"), ("pname", "old")]).Get, doc);
        Assert.Equal(20, doc.GetNumber("projectile", "bbto"));
    }

    [Fact]
    public void Apply_FromAGrtDbRow_LeavesNoBbto()
    {
        using var db = Db(Bullet);
        var doc = LoadDocument.CreateEmpty();
        db.Apply("projectile", 7, doc);
        Assert.Null(doc.Get("projectile", "bbto"));
    }

    [Fact]
    public void FromLoad_Projectile_HasBbtoInMm_BlankWhenNotEntered()
    {
        var cols = DbEntry.FromLoad("projectile", WithBbto("A", "B", "25.4", "in")).ToDictionary(c => c.Column, c => c.Value);
        Assert.Equal(25.4, double.Parse(cols["bbto"], CultureInfo.InvariantCulture), 9);   // mm whatever the attribute says
        Assert.Equal("", DbEntry.FromLoad("projectile", LoadDocument.CreateEmpty()).Single(c => c.Column == "bbto").Value);
    }

    [Fact]
    public void Merge_ClearedBbto_IsBlankedInTheEntry()
    {
        var entry = UserEntry.FromValues([("mname", "A"), ("pname", "B"), ("bbto", "20")]);
        var doc = LoadDocument.CreateEmpty();
        DbEntry.Apply("projectile", entry.Get, doc);
        var before = DbEntry.FromLoad("projectile", doc);
        doc.RemoveInput("projectile", "bbto");
        Assert.Equal("", DbEntry.Merge(entry, before, DbEntry.FromLoad("projectile", doc)).Get("bbto"));
    }

    [Fact]
    public void Columns_LeaveOutBbto_GrtsDbHasNoSuchColumn()
    {
        Assert.DoesNotContain("bbto", DbEntry.Columns["projectile"]);
        Assert.Contains("bbto", DbEntry.LoadFields("projectile"));   // the Add to DB editor shows it
    }

    static LoadDocument WithPn(string mname, string pname, string? pn) => new(XDocument.Parse(
        "<GordonsReloadingTool><InnerBallistikInput><propellant>" +
        $"<input name=\"mname\" value=\"{mname}\" unit=\"\" type=\"string\" descr=\"\" />" +
        $"<input name=\"pname\" value=\"{pname}\" unit=\"\" type=\"string\" descr=\"\" />" +
        (pn == null ? "" : $"<input name=\"pn\" value=\"{pn}\" unit=\"\" type=\"decimal\" descr=\"\" />") +
        "</propellant></InnerBallistikInput></GordonsReloadingTool>"));

    /// <summary>A fitted pn is saved with the powder, so it no longer goes into a note. pn 1 (the
    /// standard) is saved blank, so Gordon's powders and all older entries read as 1 without a 1 in every row.</summary>
    [Theory]
    [InlineData("1.12", "1.12")]
    [InlineData("1", "")]
    [InlineData(null, "")]
    [InlineData("0", "")]
    public void FromLoad_Propellant_HasPn_BlankWhenStandard(string? pn, string expected) =>
        Assert.Equal(expected, DbEntry.FromLoad("propellant", WithPn("A", "B", pn)).Single(c => c.Column == "pn").Value);

    [Fact]
    public void Apply_Propellant_FillsPn_FromTheUserEntry()
    {
        var doc = WithPn("A", "Old", null);
        DbEntry.Apply("propellant", UserEntry.FromValues([("mname", "B"), ("pname", "New"), ("pn", "0.95")]).Get, doc);
        Assert.Equal(0.95, doc.GetNumber("propellant", "pn"), 9);
    }

    /// <summary>pn belongs to the powder, like Qex: a powder without one sets pn back to 1, even the same powder
    /// (unlike BBTO, the user's own measurement).</summary>
    [Theory]
    [InlineData("A", "Old")]
    [InlineData("B", "New")]
    public void Apply_Propellant_WithoutPn_SetsItBackToTheStandard(string mname, string pname)
    {
        var doc = WithPn("A", "Old", "1.2");
        DbEntry.Apply("propellant", UserEntry.FromValues([("mname", mname), ("pname", pname)]).Get, doc);
        Assert.Null(doc.Get("propellant", "pn"));
    }

    [Fact]
    public void SameValues_Propellant_CountsPn_BlankIsOne()
    {
        var entry = UserEntry.FromValues([("mname", "A"), ("pname", "B")]);
        Assert.True(DbEntry.SameValues("propellant", WithPn("A", "B", null), entry));
        Assert.True(DbEntry.SameValues("propellant", WithPn("A", "B", "1"), entry));
        Assert.False(DbEntry.SameValues("propellant", WithPn("A", "B", "1.1"), entry));
        Assert.True(DbEntry.SameValues("propellant", WithPn("A", "B", "1.1"), entry.With("pn", "1.1")));
    }

    [Fact]
    public void Columns_LeaveOutPn_GrtsDbHasNoSuchColumn()
    {
        Assert.DoesNotContain("pn", DbEntry.Columns["propellant"]);
        Assert.Contains("pn", DbEntry.LoadFields("propellant"));   // the powder editor shows it
    }
}
