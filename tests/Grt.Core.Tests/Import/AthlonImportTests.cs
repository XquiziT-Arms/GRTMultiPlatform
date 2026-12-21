// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Import;
using Xunit;
using static Grt.Core.Tests.Import.ImportXml;

namespace Grt.Core.Tests.Import;

/// <summary>Athlon Rangecraft .xlsx: a profile block, the session title, label|value rows, then the
/// shot table.</summary>
public class AthlonImportTests
{
    const double Fps = 0.3048;

    static List<string> R(params string[] cells) => [.. cells];

    static List<List<string>> English(string notes = "") =>
    [
        R("Cartridge: N/A"), R("Zero distance, yards:"), R("Rifle: N/A"), R("Weather"), R("Temperature, °F: "),
        R("Rifle"),
        R("Date", "September 25, 2026"), R("Time", "11:07 AM"), R("Projectile weight", "77.0 gr"),
        R("Average velocity", "2565.8 FPS"), R("Standard deviation", "10.3"), R("Average kinetic energy", "1125.4 FT-LB"),
        notes.Length > 0 ? R("Session notes", notes) : R("Session notes"),
        R("SHOT #", "SPEED (FPS)", "DEV/AVG (FPS)", "KE (FT-LB)", "POWER FACTOR", "TIME", "CLEAN BORE", "COLD BORE", "SHOT NOTES"),
        R("1.0", "2547.6", "-18.3", "1109.5", "196.2", "11:10:40 AM", "", "", ""),
        R("2.0", "2571.5", "5.7", "1130.4", "198.0", "11:10:46 AM", "x", "x", "flyer"),
    ];

    static List<List<string>> Italian(string title = "1\n\n\n1") =>
    [
        R("Cartuccia: N/A"), R("Fucile: N/A"), R("Tempo atmosferico"), R("Altitudine, piedi: "),
        R(title),
        R("Peso del proiettile", "139.0 gr"), R("Velocità media", "806.6 MPS"), R("Deviazione standard", "2.8999999999999999"),
        R("Energia cinetica media", "2930.3 J"), R("Appunti della sessione", "carica 39.2"),
        R("SPARO #", "VELOCITÀ (MPS)", "DEV/MEDIA (MPS)", "KE (J)", "FATTORE DI POTENZA", "TEMPO", "FORO PULITO", "FORO FREDDO", "NOTE DI SCATTO"),
        R("1", "810.3", "3.7", "2950.1", "1.0", "10:01:02", "", "", ""),
        R("2", "803.5", "-3.1", "2900.0", "1.0", "10:01:30", "", "", ""),
        R("3", "805.8", "-0.8", "2917.3", "1.0", "10:02:00", "", "", ""),
    ];

    static ImportResult Read(string file, params List<List<string>>[] sheets) =>
        AthlonImport.ReadSheets(sheets.Select((rows, i) => new XlsxSheet($"S{i}", rows)).ToList(), file);

    [Fact]
    public void English_FpsConverted_NamedAfterTheTitle()
    {
        var charge = Assert.Single(Read("Rifle_92705 (1).xlsx", English()).Charges);
        Assert.Equal(("Rifle", "Athlon Rangecraft"), (Attr(charge, "name"), Attr(charge, "source")));
        Near([2547.6 * Fps, 2571.5 * Fps], Velocities(charge));
        Assert.Equal(["Shot #1", "Shot #2"], Shots(charge).Select(s => Attr(s, "name")));
    }

    [Fact]
    public void ShotNotes_TimeBoresAndNote()
    {
        var shots = Shots(Read("a.xlsx", English()).Charges[0]);
        Assert.Equal(["11:10:40 AM", "11:10:46 AM cold bore clean bore flyer"], shots.Select(s => Attr(s, "note")));
    }

    [Fact]
    public void GroupNote_FileDateTimeWeightAndSessionNotes()
    {
        Assert.Equal("Athlon Rangecraft \"Rifle_92705 (1).xlsx\" – September 25, 2026 – 11:07 AM – 77.0 gr",
            Attr(Read("Rifle_92705 (1).xlsx", English()).Charges[0], "note"));
        Assert.Equal("Athlon Rangecraft \"a.xlsx\" – September 25, 2026 – 11:07 AM – 77.0 gr – load 2",
            Attr(Read("a.xlsx", English("load 2")).Charges[0], "note"));
    }

    [Fact]
    public void Italian_MpsStoredAsIs_TitleFirstLine_NoteWeightAndSessionNotes()
    {
        var charge = Assert.Single(Read("1_38863.xlsx", Italian()).Charges);
        Assert.Equal("1", Attr(charge, "name"));
        Near([810.3, 803.5, 805.8], Velocities(charge));
        Assert.Equal("Athlon Rangecraft \"1_38863.xlsx\" – 139.0 gr – carica 39.2", Attr(charge, "note"));
    }

    [Fact]
    public void NoTitle_NamedAfterTheFile_NotAfterTheWeatherRow()
    {
        var rows = Italian();
        rows.RemoveAt(4);
        var charge = Read("1_38863.xlsx", rows).Charges[0];
        Assert.Equal(("1_38863", "Athlon Rangecraft \"1_38863.xlsx\" – 139.0 gr – carica 39.2"), (Attr(charge, "name"), Attr(charge, "note")));
    }

    [Fact]
    public void OneGroupPerSheetWithShots()
    {
        var empty = Italian("9");
        empty.RemoveRange(11, 3);
        var charges = Read("a.xlsx", Italian("2"), empty, English()).Charges;
        Assert.Equal(["2", "Rifle"], charges.Select(c => Attr(c, "name")));
    }

    [Fact]
    public void ShotsStopAtTheFirstOtherRow()
    {
        var rows = Italian();
        rows.Insert(13, R("Totale"));
        Assert.Equal(2, Shots(Read("a.xlsx", rows).Charges[0]).Count);
    }

    [Fact]
    public void OtherUnit_RefusesTheFile()
    {
        var rows = Italian();
        rows[10][1] = "VELOCITÀ (KM/H)";
        var result = Read("a.xlsx", rows);
        Assert.Empty(result.Charges);
        Assert.Equal("KM/H", result.UnknownUnit);
    }

    [Fact]
    public void GarminXeroSheet_IsNotAthlon()
    {
        List<List<string>> garmin =
        [
            R("Rifle 4"),
            R("#", "SPEED (FPS)", "Δ AVG (FPS)", "KE (FT-LB)", "POWER FACTOR (KGR⋅FT/S)", "TIME", "CLEAN BORE", "COLD BORE", "SHOT NOTES"),
            R("1", "2600.0", "1", "1", "1", "3:21 PM", "", "", ""),
        ];
        var result = Read("g.xlsx", garmin);
        Assert.Empty(result.Charges);
        Assert.Null(result.UnknownUnit);
    }
}
