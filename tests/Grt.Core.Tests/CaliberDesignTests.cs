// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public sealed class CaliberDesignTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtcal-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    static UserEntry Caliber(string name = "8 x 57 IS") =>
        DbEntry.Blank("caliber").With("cipname", name).With("L3", "57.00").With("P1", "11.94").With("H2", "9.08")
            .With("c_H2", "9.12").With("Pmax", "3900");

    [Fact]
    public void Fields_CoverEveryEditableColumn_InGrtTabsAndGroups()
    {
        var hidden = new[] { "FG", "L3G", "cdate", "mdate", "type", "mode", "origin" };
        Assert.Equal(DbEntry.Columns["caliber"].Except(hidden).OrderBy(c => c),
            CaliberFields.All.Select(f => f.Column).OrderBy(c => c));
        // GRT's CaliberLoadValues group strings, added in that order by ListRefresh
        Assert.Equal(["Definition", "Info", "Coefficients", "Pressures"],
            CaliberFields.Of(CaliberTab.General).Select(f => f.Group).Distinct());
        Assert.Equal(["Lengths", "Neck", "Shoulder", "CaseHead", "CasePowderChamber", "Bullet"],
            CaliberFields.Of(CaliberTab.Cartridge).Select(f => f.Group).Distinct());
        Assert.Equal(["L0", "L1", "L2", "L3", "L4", "L5", "L6", "H1", "H2", "alpha", "S", "r1min", "r2",
                "R", "R1", "R3", "E", "E1", "Emin", "delta", "f", "beta", "P0", "P1", "P2", "V", "G1", "G2"],
            CaliberFields.Of(CaliberTab.Cartridge).Select(f => f.Column));
        Assert.Equal(["Lengths", "Breech", "PowderChamber", "JunctionCone", "Collar", "Rifling", "Headspace", "Barrel", "Grooves"],
            CaliberFields.Of(CaliberTab.Chamber).Select(f => f.Group).Distinct());
        Assert.Equal(["Pmax", "PK", "PE", "M", "EE"],
            CaliberFields.Of(CaliberTab.General).Where(f => f.Group == "Pressures").Select(f => f.Column));
    }

    [Theory]
    // GRT's mUpdateRow: the column name, for c_ columns its second "_" field; no Greek letters
    [InlineData("delta", "delta", CaliberValueKind.Angle)]
    [InlineData("c_alpha1", "alpha1", CaliberValueKind.Angle)]
    [InlineData("c_r1max", "r1max", CaliberValueKind.Length)]
    [InlineData("c_Fe_proof", "Fe_proof", CaliberValueKind.Length)]
    [InlineData("c_r2_", "r2", CaliberValueKind.Length)]
    [InlineData("Pmax", "Pmax", CaliberValueKind.Pressure)]
    [InlineData("EE", "EE", CaliberValueKind.Energy)]
    [InlineData("c_Q", "Q", CaliberValueKind.Area)]
    [InlineData("V", "V", CaliberValueKind.Volume)]
    [InlineData("M", "M", CaliberValueKind.Length)]
    [InlineData("c_N", "N", CaliberValueKind.Number)]
    [InlineData("sebert", "sebert", CaliberValueKind.Number)]
    [InlineData("cipdate", "cipdate", CaliberValueKind.Date)]
    [InlineData("descr", "descr", CaliberValueKind.Text)]
    public void Field_SymbolAndKind(string column, string symbol, CaliberValueKind kind)
    {
        var f = CaliberFields.Find(column)!;
        Assert.Equal(symbol, f.Symbol);
        Assert.Equal(kind, f.Kind);
    }

    [Theory]
    [InlineData("c_F", "B")]
    [InlineData("P1", "d")]
    [InlineData("c_P1", "D")]
    [InlineData("R1", "g")]
    [InlineData("c_R1", "G")]
    [InlineData("H2", "h")]
    [InlineData("c_H2", "H")]
    [InlineData("L3", "l")]
    [InlineData("c_L3", "L")]
    [InlineData("R", "t")]
    [InlineData("c_R", "T")]
    [InlineData("L2", null)]
    public void CipLetter_AsGrtsShotShellInfo(string column, string? letter) =>
        Assert.Equal(letter, CaliberFields.Find(column)!.CipLetter);

    /// <summary>GRT's importantValue: one list for shot shells (Caliber.isShotShell, ciptype 7), another
    /// for the rest; names we have no row for (Q, c_L6) are left out.</summary>
    [Theory]
    [InlineData(false, new[] { "cipname", "ciptype", "standard", "L3", "L6", "R1", "P1", "H2", "G1", "R", "V",
        "c_L3", "c_R1", "c_P1", "c_H2", "c_R", "c_Q", "c_F", "c_Z", "sebert", "Pmax" })]
    [InlineData(true, new[] { "cipname", "ciptype", "standard", "L2", "L3", "H2", "R", "R1", "P1", "V", "G1",
        "c_L3", "c_r_", "c_delta", "c_alpha1", "c_G", "c_R", "c_R1", "c_P1", "c_H2", "c_Q", "c_F", "c_Z", "sebert", "Pmax" })]
    public void Important_AsGrtEmphasises(bool shotShell, string[] important) =>
        Assert.Equal(important.OrderBy(c => c),
            CaliberFields.All.Where(f => f.IsImportant(shotShell)).Select(f => f.Column).OrderBy(c => c));

    [Fact]
    public void Edit_MarksChanged_AndBackToTheOriginalIsUnchanged()
    {
        var d = new CaliberDesign(Caliber());
        Assert.False(d.Changed);
        Assert.Equal("57.00", d.Get("L3"));
        d.Set("L3", "57.5");
        Assert.True(d.Changed);
        Assert.Equal("57.5", d.Entry.Get("L3"));
        d.Set("L3", "57.00");
        Assert.False(d.Changed);
    }

    [Fact]
    public void Entry_KeepsUnknownFieldsRawAndAddsNoMissingColumns()
    {
        var original = UserEntry.FromRaw([("cipname", ".45%20Auto"), ("Delta", "26.00"), ("extra", "a%20b")]);
        var d = new CaliberDesign(original);
        Assert.Equal("26.00", d.Get("delta"));
        Assert.True(d.Entry.SameAs(original));
        d.Set("delta", "27");
        Assert.Equal([("cipname", ".45%20Auto"), ("Delta", "27"), ("extra", "a%20b")], d.Entry.Fields);
        d.Set("L1", "3");
        Assert.Equal("3", d.Entry.Get("L1"));
    }

    [Fact]
    public void Number_StoredInvariantRounded()
    {
        var d = new CaliberDesign(Caliber());
        d.SetNumber("H2", 0.3079 * 25.4);
        Assert.Equal("7.82066", d.Get("H2"));
        Assert.Equal(7.82066, d.Number("H2"));
        Assert.Equal(0, d.Number("L0"));
        d.SetNumber("H2", 1.0 / 3);
        Assert.Equal("0.333333333333", d.Get("H2"));
    }

    [Fact]
    public void Undo_TakesBackAnEdit()
    {
        var d = new CaliberDesign(Caliber());
        d.Set("L3", "58");
        Assert.True(d.Document.CanUndo);
        d.Document.Undo();
        Assert.Equal("57.00", d.Get("L3"));
        Assert.False(d.Changed);
    }

    [Fact]
    public void Rebase_MakesTheSavedEntryTheOriginal()
    {
        var d = new CaliberDesign(Caliber());
        d.Set("L3", "58");
        var saved = d.Entry.With("mdate", "2026-10-16").With("mby", "grtuser");
        d.Rebase(saved);
        Assert.False(d.Changed);
        Assert.Equal("grtuser", d.Get("mby"));
        Assert.Same(saved, d.Original);
    }

    [Fact]
    public void New_IsNoname()
    {
        var d = CaliberDesign.New();
        Assert.Equal("Noname", d.Get("cipname"));
        Assert.False(d.Changed);
        Assert.Equal(DbEntry.Columns["caliber"], d.Entry.Names);
    }

    [Fact]
    public void FromLoad_ReadsTheCaliberfile_OrNullWhenTheLoadHasNone()
    {
        var load = LoadDocument.CreateEmpty();
        Assert.Null(CaliberDesign.FromLoad(load));
        DbEntry.Apply("caliber", Caliber().Get, load);
        var d = CaliberDesign.FromLoad(load)!;
        Assert.Equal("9.08", d.Get("H2"));
        Assert.Equal(DbEntry.Columns["caliber"], d.Entry.Names);
    }

    [Fact]
    public void CaliberFile_RoundTrip_ByteForByte()
    {
        var path = Path.Combine(_tmp, "a.caliber");
        var d = new CaliberDesign(Caliber());
        d.Set("descr", "a & b <c> ü");
        CaliberDesign.WriteFile(d.Entry, path);
        var back = CaliberDesign.ReadFile(path)!;
        Assert.True(back.SameAs(d.Entry));
        var text = File.ReadAllText(path);
        CaliberDesign.WriteFile(back, path);
        Assert.Equal(text, File.ReadAllText(path));
        Assert.Contains("<caliberfile>", text);
    }

    [Fact]
    public void ReadFile_TakesTheFirstCaliber_NullWhenThereIsNone()
    {
        var path = Path.Combine(_tmp, "b.caliber");
        File.WriteAllBytes(path, UserDbFile.Encode(UserDbFile.Write([
            ("projectile", DbEntry.Blank("projectile")), ("caliber", Caliber("A")), ("caliber", Caliber("B"))])));
        Assert.Equal("A", CaliberDesign.ReadFile(path)!.Get("cipname"));
        File.WriteAllBytes(path, UserDbFile.Encode(UserDbFile.Write([("projectile", DbEntry.Blank("projectile"))])));
        Assert.Null(CaliberDesign.ReadFile(path));
    }

    [Fact]
    public void ApplyTo_WritesTheCaliberIntoTheLoad_OneUndoStep_OnlyChangedInputs()
    {
        var load = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Caliber().Get, load);
        load.SetNumber("caliber", "oal", 3.2, "in");   // the user's own OAL, not from the caliber
        var d = CaliberDesign.FromLoad(load)!;
        d.Set("cipname", "8 x 57 IS mod");
        d.Set("L3", "56.5");
        d.Set("c_Z", "8.2");
        d.ApplyTo(load);
        Assert.Equal("8 x 57 IS mod", load.Get("caliber", "CaliberName"));
        Assert.Equal("56.5", load.Get("caliber", "caselen"));
        Assert.Equal(3.2, load.GetNumber("caliber", "oal"));
        Assert.Equal("8.2", load.GetVar("caliberfile", "c_Z"));
        Assert.Equal("8 x 57 IS mod", load.GetVar("caliberfile", "cipname"));
        Assert.False(d.Changed);
        load.Undo();
        Assert.Equal("57", load.Get("caliber", "caselen"));
        Assert.Equal("8 x 57 IS", load.GetVar("caliberfile", "cipname"));
    }
}
