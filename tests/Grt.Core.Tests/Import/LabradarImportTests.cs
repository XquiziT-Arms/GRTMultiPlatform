// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Core;
using Grt.Core.Import;
using TestSupport;
using Xunit;
using static Grt.Core.Tests.Import.ImportXml;

namespace Grt.Core.Tests.Import;

public sealed class LabradarImportTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-import-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    static IReadOnlyList<XElement> Read(string text, params string[] tracks) => LabradarImport.Read(text, "SR0001 Report.csv", tracks).Charges;

    static (double, double, double)[] Points(XElement shot) =>
        shot.Elements("track").Select(t => (Num(t, "time"), Num(t, "velo"), Num(t, "dist"))).ToArray();

    [Fact]
    public void Fixture_OneSeries_WithTrack()
    {
        var charge = Assert.Single(Read(ImportFixtures.LabradarReport, ImportFixtures.LabradarTrack));
        Assert.Equal(("Series 1", "Labradar \"SR0001 Report.csv\"", "Labradar", "0"),
            (Attr(charge, "name"), Attr(charge, "note"), Attr(charge, "source"), Attr(charge, "value")));
        Assert.Equal(("V0;V10", "V0", "yard"), (Attr(charge, "menu"), Attr(charge, "menuvalue"), Attr(charge, "menuunit")));
        Assert.Equal(["Shot1", "Shot2"], Shots(charge).Select(s => Attr(s, "name")));   // shot 3 has too few fields
        Near([838.29144, 841.248], Velocities(charge));
        Assert.Equal(["10-15-2026 10:01:02", "10-15-2026 10:01:40"], Shots(charge).Select(s => Attr(s, "note")));
        var points = Points(Shots(charge)[0]);
        Assert.Equal(2, points.Length);
        Near([0, 838.29144, 0, 1, 837.5904, 0.841248],
            [points[0].Item1, points[0].Item2, points[0].Item3, points[1].Item1, points[1].Item2, points[1].Item3]);
        Assert.Empty(Points(Shots(charge)[1]));
        Assert.Equal(["true", ""], Shots(charge).Select(s => Attr(s, "showtrackdiagraminreport")));   // only a shot with tracks
    }

    [Fact]
    public void EveryVColumn_IsStoredInMs()
    {
        var shots = Shots(Assert.Single(Read(ImportFixtures.LabradarReport)));
        Near([838.29144, 835.18248, 841.248, 838.0476],
            [Num(shots[0], "V0"), Num(shots[0], "V10"), Num(shots[1], "V0"), Num(shots[1], "V10")]);
    }

    [Fact]
    public void VColumnNotANumber_IsLeftOut()
    {
        var shot = Shots(Assert.Single(Read(ImportFixtures.LabradarReport.Replace("2740.1", "--")))).First();
        Assert.Null(shot.Attribute("V10"));
        Assert.NotNull(shot.Attribute("V0"));
    }

    [Fact]
    public void VColumnBeyondIntRange_IsNotAColumn_NoCrash()
    {
        var charge = Assert.Single(Read(ImportFixtures.LabradarReport.Replace("Shot ID;V0;V10;", "Shot ID;V0;V99999999999;")));
        Assert.Equal("V0", Attr(charge, "menu"));
        var shot = Shots(charge).First();
        Assert.NotNull(shot.Attribute("V0"));
        Assert.Single(shot.Attributes(), a => a.Name.LocalName.StartsWith('V'));
    }

    [Theory]
    [InlineData("Infinity")]
    [InlineData("NaN")]
    [InlineData("1e400")]
    public void VColumnNotFinite_IsLeftOut(string cell)
    {
        var shot = Shots(Assert.Single(Read(ImportFixtures.LabradarReport.Replace("2740.1", cell)))).First();
        Assert.Null(shot.Attribute("V10"));
        Assert.NotNull(shot.Attribute("V0"));
    }

    [Fact]
    public void MetricUnits()
    {
        var charge = Assert.Single(Read(ImportFixtures.LabradarReport.Replace("Units velocity;fps", "Units velocity;m/s").Replace("Units distances;yd", "Units distances;m")));
        Near([2750.3, 2760.0], Velocities(charge));
        Assert.Equal("m", Attr(charge, "menuunit"));
    }

    [Fact]
    public void TwoSeries_BothKept()
    {
        var text = ImportFixtures.LabradarReport + "\nSeries No;0002;;\nShot ID;V0;V10;Date;Time\n0001;2800;2790;10-15-2026;10:05:00";
        var charges = Read(text);
        Assert.Equal(["Series 1", "Series 2"], charges.Select(c => Attr(c, "name")));
        Assert.Equal([2, 1], charges.Select(c => Shots(c).Count));
    }

    [Fact]
    public void Track_MatchedByShotNo_NotByFileName()
    {
        var charge = Assert.Single(Read(ImportFixtures.LabradarReport, ImportFixtures.LabradarTrack.Replace("Shot No;0001", "Shot No;0002")));
        Assert.Empty(Points(Shots(charge)[0]));
        Assert.Equal(2, Points(Shots(charge)[1]).Length);
    }

    [Fact]
    public void Track_UnknownUnit_NoPoints()
    {
        var charge = Assert.Single(Read(ImportFixtures.LabradarReport, ImportFixtures.LabradarTrack.Replace("(yd)", "(furlong)")));
        Assert.Empty(Points(Shots(charge)[0]));
    }

    [Fact]
    public void SepLine_PicksTheSeparator()
    {
        var charge = Assert.Single(Read(ImportFixtures.LabradarReport.Replace(';', ',')));
        Near([838.29144, 841.248], Velocities(charge));
    }

    [Fact]
    public void NoSeriesNumber_Empty()
    {
        Assert.Empty(Read(ImportFixtures.LabradarReport.Replace("Series No;0001;;\n", "")));
    }

    [Fact]
    public void FindReports_TheFolderAndItsDirectSubfolders()
    {
        void Touch(params string[] parts)
        {
            var path = Path.Combine([_dir, .. parts]);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }
        Touch("A Report.csv");
        Touch("Report.csv");            // one word
        Touch("x report.txt");          // not .csv
        Touch("sub", "SR0001 Report.CSV");
        Touch("sub", "SR0001 Shot0001 Track.csv");
        Touch("sub", "deep", "X Report.csv");   // two levels down
        Assert.Equal([Path.Combine(_dir, "A Report.csv"), Path.Combine(_dir, "sub", "SR0001 Report.CSV")], LabradarImport.FindReports(_dir));
    }

    // a LabRadar LX series file, as the LX writes it (comma-separated, distances in metres)
    const string Lx = """
        Device ID,LLXA0000000

        Series Number,9
        Shot Count,3

        Mode,Rifle

        Caliber,0.308,in
        Projectile Weight,155.000,gr

        Temperature,15.0,°C
        Baro. Pressure,1013.3,mbar

        Stats - Average,2823.42,ft/s
        Stats - Max,2832.04,ft/s
        Stats - Min,2812.94,ft/s

        Shot Number,V0.00m,V9.14m,KE9.14m,PF9.14m,BC G1,BC G7,Date,Time
        ,ft/s,ft/s,J,,,,
        1,2825.28,2807.79,3678.14,435.21,0.545,0.272,2026-11-18,10:01:25
        2,2832.04,2811.05,3686.68,435.71,0.455,0.227,2026-11-18,10:01:56
        3,2812.94,2798.04,3652.65,433.70,0.638,0.318,2026-11-18,10:02:22
        """;

    [Fact]
    public void Lx_SeriesFile_IsRead()
    {
        var charge = Assert.Single(LabradarImport.Read(Lx, "Series9.csv", []).Charges);
        Assert.Equal(("Series 9", "Labradar \"Series9.csv\"", "Labradar"), (Attr(charge, "name"), Attr(charge, "note"), Attr(charge, "source")));
        // an LX file writes its distances in metres, so the series is in metres too, even at 9.14 m (10 yd)
        Assert.Equal(("V0;V9.14", "V0", "m"), (Attr(charge, "menu"), Attr(charge, "menuvalue"), Attr(charge, "menuunit")));
        Assert.Equal(["Shot1", "Shot2", "Shot3"], Shots(charge).Select(s => Attr(s, "name")));
        Near([2825.28 * 0.3048, 2832.04 * 0.3048, 2812.94 * 0.3048], Velocities(charge));
        Near([2807.79 * 0.3048], [Num(Shots(charge)[0], "V9.14")]);
        Assert.Equal("2026-11-18 10:01:25", Attr(Shots(charge)[0], "note"));
    }

    // a newer LX firmware's series file: ';', "Shot ID", V-columns with decimals and no unit, spare columns holding -1.00,
    // no units row: the velocity unit is on the Stats lines above the table
    const string LxNoUnitsRow = """
        sep=;
        Device ID;LX;;

        Series No;003;;
        Total number of shots;0002;;

        Stats - Average;959.01;m/s;
        Stats - Max;960.20;m/s;

        Shot ID;V0;V10.00;V-1.00;V-1.00;Ke0;Ke10.00;Ke-1.00;Ke-1.00;PF10.00;Proj. Weight;Date;Time
        0001;960.20;949.03;-1.00;-1.00;1642.94;1604.96;0.00;0.00;171.25;55.00;2026-12-27;10:44;
        0002;957.82;945.65;-1.00;-1.00;1634.83;1593.54;0.00;0.00;170.64;55.00;2026-12-27;10:45;
        """;

    [Fact]
    public void Lx_WithoutUnitsRow_TakesTheUnitFromTheStats()
    {
        var charge = Assert.Single(LabradarImport.Read(LxNoUnitsRow, "series3.csv", []).Charges);
        Assert.Equal("Series 3", Attr(charge, "name"));
        Assert.Equal(("V0;V10", "V0", "m"), (Attr(charge, "menu"), Attr(charge, "menuvalue"), Attr(charge, "menuunit")));
        Assert.Equal(["Shot1", "Shot2"], Shots(charge).Select(s => Attr(s, "name")));
        Near([960.20, 957.82], Velocities(charge));
        Near([949.03], [Num(Shots(charge)[0], "V10")]);
        Assert.Equal("2026-12-27 10:44", Attr(Shots(charge)[0], "note"));
    }

    // the downrange column has to survive being read back as a tab, not only be written
    [Fact]
    public void Lx_ReadBackAsATab_KeepsTheDownrangeColumn()
    {
        var element = Assert.Single(LabradarImport.Read(Lx, "Series9.csv", []).Charges);
        var charge = Assert.Single(Assert.IsType<MeasurementTab>(LoadAppendix.Parse(new XElement("measurement", element))).Charges);
        Assert.Equal(["V0", "V9.14"], charge.Menu);
        Near([2807.79 * 0.3048], [charge.Shots[0].Values["V9.14"]]);

        element.SetAttributeValue("menuvalue", "V9.14");
        var downrange = Assert.Single(Assert.IsType<MeasurementTab>(LoadAppendix.Parse(new XElement("measurement", element))).Charges);
        Assert.Equal("V9.14", downrange.MenuValue);
        Near([2807.79 * 0.3048, 2811.05 * 0.3048, 2798.04 * 0.3048], downrange.Shots.Select(s => downrange.Velocity(s)!.Value).ToArray());
    }

    [Fact]
    public void Lx_TabFile_IsRead()
    {
        var charge = Assert.Single(LabradarImport.Read(Lx.Replace(",", "\t"), "Series9.csv", []).Charges);
        Assert.Equal(("V0;V9.14", "m"), (Attr(charge, "menu"), Attr(charge, "menuunit")));
        Near([2825.28 * 0.3048, 2832.04 * 0.3048, 2812.94 * 0.3048], Velocities(charge));
    }

    [Fact]
    public void Lx_MetricVelocities_AndWholeMetreDistances()
    {
        var charge = Assert.Single(LabradarImport.Read(Lx.Replace(",ft/s,ft/s,", ",m/s,m/s,").Replace("V9.14m", "V25.00m").Replace("KE9.14m", "KE25.00m"), "Series9.csv", []).Charges);
        Assert.Equal(("V0;V25", "m"), (Attr(charge, "menu"), Attr(charge, "menuunit")));
        Near([2825.28, 2832.04, 2812.94], Velocities(charge));
    }

    [Fact]
    public void Lx_SemicolonFile_TakesCommaDecimals()
    {
        var text = Lx.Replace(",", ";").Replace("2825.28", "2825,28").Replace("V9.14m", "V9,14m").Replace("KE9.14m", "KE9,14m");
        var charge = Assert.Single(LabradarImport.Read(text, "Series9.csv", []).Charges);
        Near([2825.28 * 0.3048], [Velocities(charge)[0]]);
        Assert.Equal(("V0;V9.14", "m"), (Attr(charge, "menu"), Attr(charge, "menuunit")));
    }

    [Fact]
    public void Lx_ThroughTheFileImport()
    {
        var path = Path.Combine(_dir, "Series9.csv");
        File.WriteAllText(path, Lx);
        Assert.Equal(3, Shots(Assert.Single(MeasurementImport.ReadFile(ImportDevice.LabradarFile, path).Charges)).Count);
    }

    // an LX series file in its "sep=;" form: semicolons with point decimals, "Series No" and "Shot ID", velocity
    // units on their own line, trailing semicolons, the side "seriesNShots.csv" next to it
    const string LxSep = """
        sep=;
        Device ID;LLXA0000000;;

        Series No;002;;
        Total number of shots;0003;;

        Projectile Weight;150.00;grain;
        Notes;test load;

        Stats - Average;2700.10;fps;

        Shot ID;V0;V9.15m;Ke0;Ke9.15m;PF9.15m;BC G1;BC G7;Date;Time
        ;fps;fps;j;j;
        0001;2701.50;2690.25;3300.00;3270.00;405.00;0.500;0.250;2026-04-22;09:29;
        0002;2698.75;2688.00;3290.00;3260.00;404.00;0.510;0.255;2026-04-22;09:29;
        0003;2700.05;2689.10;3295.00;3265.00;404.50;0.505;0.252;2026-04-22;09:30;

        """;

    [Fact]
    public void Lx_SepSemicolonFile_PointDecimals_IsRead()
    {
        var charge = Assert.Single(LabradarImport.Read(LxSep, "series2.csv", []).Charges);
        Assert.Equal(("V0;V9.15", "V0", "m"), (Attr(charge, "menu"), Attr(charge, "menuvalue"), Attr(charge, "menuunit")));
        Assert.Equal(3, Shots(charge).Count);
        Near([2701.50 * 0.3048, 2698.75 * 0.3048, 2700.05 * 0.3048], Velocities(charge));
        Near([2690.25 * 0.3048], [Num(Shots(charge)[0], "V9.15")]);
    }

    [Fact]
    public void FindReports_SkipsTheLxShotsSideFile()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "LX"));
        foreach (var name in new[] { "series2.csv", "series2Shots.csv" })
            File.WriteAllText(Path.Combine(_dir, "LX", name), "");
        Assert.Equal([Path.Combine(_dir, "LX", "series2.csv")], LabradarImport.FindReports(_dir));
    }

    [Fact]
    public void FindReports_AlsoFindsLxSeriesFiles()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "LX"));
        foreach (var name in new[] { "Series9.csv", "Series 10.csv", "SeriesX.csv", "Series9.txt" })
            File.WriteAllText(Path.Combine(_dir, "LX", name), "");
        Assert.Equal([Path.Combine(_dir, "LX", "Series 10.csv"), Path.Combine(_dir, "LX", "Series9.csv")], LabradarImport.FindReports(_dir));
    }

    const string LxShot1 = """
        Device ID,LLXA0000000
        Series Number,9
        Shot Number,1
        Date,2026-11-18
        Time,10:01:25.838

        Time (s),Velocity (ft/s),Distance (m),SNR (dB)
        0.000000,2825.28,0.00,0.00
        0.001396,2823.34,1.20,25.92
        """;

    [Fact]
    public void Lx_ShotFilesBesideTheSeriesFile_AreItsTracks()
    {
        File.WriteAllText(Path.Combine(_dir, "Series9.csv"), Lx);
        File.WriteAllText(Path.Combine(_dir, "Shot1.csv"), LxShot1);
        File.WriteAllText(Path.Combine(_dir, "Shot2.csv"), LxShot1.Replace("Series Number,9", "Series Number,8").Replace("Shot Number,1", "Shot Number,2"));   // another series
        var shots = Shots(Assert.Single(MeasurementImport.ReadFile(ImportDevice.LabradarFile, Path.Combine(_dir, "Series9.csv")).Charges));
        var points = Points(shots[0]);
        Assert.Equal(2, points.Length);
        Near([0, 2825.28 * 0.3048, 0, 1.396, 2823.34 * 0.3048, 1.20],
            [points[0].Item1, points[0].Item2, points[0].Item3, points[1].Item1, points[1].Item2, points[1].Item3]);
        Assert.Equal("true", Attr(shots[0], "showtrackdiagraminreport"));
        Assert.Empty(Points(shots[1]));
    }

    [Fact]
    public void Lx_ShotsSummaryFile_NamesTheSeriesPerRow()
    {
        const string summary = """
            Shot Number,Series Number,Dx1,V0,Vx1,KEx1,PFx1,Projectile Weight,Date,Time
            ,,m,ft/s,ft/s,J,,gr
            1,9,9.14,2825.28,2807.79,3678.14,435.21,155.00,2026-11-18,10:01:25
            2,9,9.14,2832.04,2811.05,3686.68,435.71,155.00,2026-11-18,10:01:56
            """;
        var charge = Assert.Single(LabradarImport.Read(summary, "Series9Shots.csv", []).Charges);
        Assert.Equal(("Series 9", "V0"), (Attr(charge, "name"), Attr(charge, "menu")));
        Near([2825.28 * 0.3048, 2832.04 * 0.3048], Velocities(charge));
    }

    // a LabRadar LX set to French writes its headings in French; made-up values
    const string LxFrench = """
        Identifiant d'appareil,LLXA0000000

        Numéro de la série,4
        Nombre de coups,2

        Mode,Carabine

        Stats - Moyenne,900.50,m/s

        Numéro du coup,V0.00m,V25.00m,EC25.00m,FP25.00m,BC G1,BC G7,Date,Heure
        ,m/s,m/s,J,,,,
        1,901.00,884.00,3550.00,406.00,0.450,0.220,2026-12-15,14:55:51
        2,900.00,883.00,3540.00,405.00,0.500,0.250,2026-12-15,14:56:18
        """;

    const string LxFrenchShot1 = """
        Identifiant d'appareil,LLXA0000000
        Numéro de la série,4
        Numéro du coup,1
        Date,2026-12-15
        Heure,14:55:51.574

        Temps (s),Vélocité (m/s),Distance (m),RSB (dB)
        0.000000,901.00,0.00,0.00
        0.001928,900.10,1.74,25.62
        """;

    [Fact]
    public void Lx_FrenchHeadings_AreRead()
    {
        File.WriteAllText(Path.Combine(_dir, "Series4.csv"), LxFrench);
        File.WriteAllText(Path.Combine(_dir, "Shot1.csv"), LxFrenchShot1);
        File.WriteAllText(Path.Combine(_dir, "Shot2.csv"), LxFrenchShot1.Replace("Numéro de la série,4", "Numéro de la série,3").Replace("Numéro du coup,1", "Numéro du coup,2"));   // another series
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.LabradarFile, Path.Combine(_dir, "Series4.csv")).Charges);
        Assert.Equal(("Series 4", "V0;V25", "m"), (Attr(charge, "name"), Attr(charge, "menu"), Attr(charge, "menuunit")));
        Assert.Equal(["Shot1", "Shot2"], Shots(charge).Select(s => Attr(s, "name")));
        Near([901.00, 900.00], Velocities(charge));
        Assert.Equal(["2026-12-15 14:55:51", "2026-12-15 14:56:18"], Shots(charge).Select(s => Attr(s, "note")));
        var points = Points(Shots(charge)[0]);
        Assert.Equal(2, points.Length);
        Near([0, 901.00, 0, 1.928, 900.10, 1.74],
            [points[0].Item1, points[0].Item2, points[0].Item3, points[1].Item1, points[1].Item2, points[1].Item3]);
        Assert.Empty(Points(Shots(charge)[1]));
    }

    [Fact]
    public void Lx_FrenchSemicolonFile_TakesCommaDecimals()
    {
        var text = LxFrench.Replace(",", ";").Replace(".", ",");
        var charge = Assert.Single(LabradarImport.Read(text, "Series4.csv", []).Charges);
        Assert.Equal(("Series 4", "V0;V25"), (Attr(charge, "name"), Attr(charge, "menu")));
        Near([901.00, 900.00], Velocities(charge));
    }

    [Fact]
    public void OriginalReport_IsNotTakenForAnLxFile()
    {
        var charge = Assert.Single(Read(ImportFixtures.LabradarReport, ImportFixtures.LabradarTrack));
        Assert.Equal(("V0;V10", "yard"), (Attr(charge, "menu"), Attr(charge, "menuunit")));
    }
}
