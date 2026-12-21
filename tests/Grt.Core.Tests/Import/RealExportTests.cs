// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Core.Import;
using Xunit;
using static Grt.Core.Tests.Import.ImportXml;

namespace Grt.Core.Tests.Import;

/// <summary>Real chronograph exports from a tester.</summary>
public sealed class RealExportTests
{
    static string Chrono(params string[] parts) => Path.Combine([Repo.Root, "validation", "chrono", .. parts]);
    const double Fps = 0.3048;

    [SampleFact]
    public void MagnetoSpeed_ThreeSeries()
    {
        var charges = MeasurementImport.ReadFile(ImportDevice.MagnetoSpeed, Chrono("09-28-2023.CSV")).Charges;
        Assert.Equal(["Series 1", "Series 2", "Series 3"], charges.Select(c => Attr(c, "name")));
        Assert.Equal([25, 20, 30], charges.Select(c => Shots(c).Count));
        Near([2686 * Fps, 2701 * Fps], Velocities(charges[0])[..2]);
    }

    [TraceFact]
    public void PressureTrace_FiveShots_PeakPressures()
    {
        const string file = "30-06 HXP77 M2 Ball.ptc";
        var path = Path.Combine(Repo.Root, "validation", "traces", file);
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.PressureTrace, path).Charges);
        Assert.Equal(("150.00 grain", $"PressureTrace II \"{file}\" Rem 03A4 30-06 24 inch"), (Attr(charge, "name"), Attr(charge, "note")));
        Assert.Equal(5, Shots(charge).Count);
        Near([2733 * Fps], Velocities(charge)[..1]);
        Near([46929.25 * 0.06894757293168361], [Num(Shots(charge)[0], "pressure")]);
    }

    [TraceFact]
    public void GRTrace_FiveTraces_OneGroupOf49Grain()
    {
        const string file = "DEVA_14981_Clone_x5_Avg_Vel_2590_E__212.grtrace";
        var path = Path.Combine(Repo.Root, "validation", "traces", file);
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.GRTrace, path).Charges);
        Assert.Equal(("", $"GRTrace \"{file}\" DEVA Clone"), (Attr(charge, "name"), Attr(charge, "note")));
        Assert.Equal(5, TraceFile.FromXml(charge.Element("PressureTraceFile")!)!.Curves.Count);
        Near([49 * 0.00006479891], [Num(charge, "value")]);
        Near([784.2504, 793.3944, 791.2608, 787.6032, 790.956], Velocities(charge));
        Near([3720.268221753498, 3720.268221753498, 3690.719826340232, 3720.268221753498, 3749.8169784266765],
            Shots(charge).Select(s => Num(s, "pressure")).ToArray());
    }

    [SampleFact]
    public void ProChrono_NameRow_FiveShots()
    {
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.ProChrono, Chrono("ProChrono_.308_Win.csv")).Charges);
        Assert.Equal("308", Attr(charge, "name"));
        Near([2535 * Fps, 2519 * Fps, 2521 * Fps, 2511 * Fps, 2533 * Fps], Velocities(charge));
        Assert.Equal("Shot #1", Attr(Shots(charge)[0], "name"));
    }

    /// <summary>CRLF, a BOM at both ends.</summary>
    [SampleFact]
    public void GarminXero_Sample_TenShots()
    {
        var path = Chrono("Garmin_XERO_Radar_Export_Sample.csv");
        Assert.True(GarminXeroImport.Detect(File.ReadAllText(path)));
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.GarminXero, path).Charges);
        Assert.Equal(("Garmin_XERO_Radar_Export_Sample", "Garmin Xero", "Garmin Xero \"Garmin_XERO_Radar_Export_Sample.csv\""),
            (Attr(charge, "name"), Attr(charge, "source"), Attr(charge, "note")));
        double[] fps = [2835.8, 2830.1, 2836.8, 2835.8, 2830.1, 2833.4, 2824.9, 2830.5, 2825.2, 2822.7];
        Near(fps.Select(v => v * Fps).ToArray(), Velocities(charge));
        Near([864.35184, 862.61448, 864.65664, 864.35184, 862.61448, 863.62032, 861.02952, 862.7364, 861.12096, 860.35896], Velocities(charge));
        Assert.Equal(862.7455, Velocities(charge).Average(), 4);
        Assert.Equal(4.2977, Velocities(charge).Max() - Velocities(charge).Min(), 4);
        Assert.Equal(("6:01:01 PM", "6:03:01 PM"), (Attr(Shots(charge)[0], "note"), Attr(Shots(charge)[^1], "note")));
        Assert.Equal("Shot #10", Attr(Shots(charge)[^1], "name"));
    }

    /// <summary>LF, subsonic, so a unit guess from the speeds would take it as m/s.</summary>
    [SampleFact]
    public void GarminXero_Session_Subsonic_StillFeet()
    {
        var path = Chrono("session_1698441790.csv");
        Assert.True(GarminXeroImport.Detect(File.ReadAllText(path)));
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.GarminXero, path).Charges);
        Assert.Equal("session_1698441790", Attr(charge, "name"));
        Near([347.6244, 341.77224, 344.02776, 345.4908, 342.93048, 343.87536, 350.85528, 350.0628, 345.06408, 344.8812], Velocities(charge));
        Assert.Equal(345.6584, Velocities(charge).Average(), 4);
        Assert.Equal(29.8 * Fps, Velocities(charge).Max() - Velocities(charge).Min(), 9);
        Assert.Equal(("2:51:13 PM", "2:52:49 PM"), (Attr(Shots(charge)[0], "note"), Attr(Shots(charge)[^1], "note")));
    }

    /// <summary>A C2 export opens with the session name above the header and ends with a
    /// DATE row.</summary>
    [SampleFact]
    public void GarminXero_C2_SessionNameLine()
    {
        var path = Chrono("Garmin C2", "Garmin-C2-Single-Rifle_4_2026-07-11_15-21-13.csv");
        Assert.True(GarminXeroImport.Detect(File.ReadAllText(path)));
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.GarminXero, path).Charges);
        Assert.Equal(("Rifle 4", "Garmin Xero \"Garmin-C2-Single-Rifle_4_2026-07-11_15-21-13.csv\" – July 11, 2026 at 3:21 PM"),
            (Attr(charge, "name"), Attr(charge, "note")));
        Assert.Equal(20, Shots(charge).Count);
        Near([2620.5 * Fps, 2623.8 * Fps], Velocities(charge)[..2]);
        Assert.Equal(2614.5 * Fps, Velocities(charge)[^1], 9);
        Assert.Equal(2614.0, Velocities(charge).Average() / Fps, 1);
        Assert.Equal(("2:39:04 PM", "3:21:13 PM"), (Attr(Shots(charge)[0], "note"), Attr(Shots(charge)[^1], "note")));
    }

    /// <summary>A C1 export has the session name line, mixed-case headers, 24-hour times
    /// and speeds with a thousands comma ("1,118.0").</summary>
    [SampleFact]
    public void GarminXero_C1_ThousandsComma()
    {
        var path = Chrono("Garmin C1", "Garmin-C1-Single-Rifle_Bullet_2026-09-07_10-49-41.csv");
        Assert.True(GarminXeroImport.Detect(File.ReadAllText(path)));
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.GarminXero, path).Charges);
        Assert.Equal(("Rifle Bullet 40.0 gr", "Garmin Xero \"Garmin-C1-Single-Rifle_Bullet_2026-09-07_10-49-41.csv\" – SEPTEMBER 07, 2026 10:49"),
            (Attr(charge, "name"), Attr(charge, "note")));
        Assert.Equal(35, Shots(charge).Count);
        Near([1118.0 * Fps, 1126.0 * Fps, 1089.1 * Fps], Velocities(charge)[..3]);
        Assert.Equal(1104.2, Velocities(charge).Average() / Fps, 1);
        Assert.Equal(51.1 * Fps, Velocities(charge).Max() - Velocities(charge).Min(), 9);
        Assert.Equal(("10:58:37", "11:41:50"), (Attr(Shots(charge)[0], "note"), Attr(Shots(charge)[^1], "note")));
    }

    /// <summary>The C2 .xlsx holds the CSV's cells, without the "-" line before the averages.</summary>
    [SampleFact]
    public void GarminXero_C2_Xlsx_MatchesTheCsv()
    {
        const string stem = "Garmin-C2-Single-Rifle_4_2026-07-11_15-21-13";
        var csv = Assert.Single(MeasurementImport.ReadFile(ImportDevice.GarminXero, Chrono("Garmin C2", stem + ".csv")).Charges);
        var xlsx = Assert.Single(MeasurementImport.ReadFile(ImportDevice.GarminXero, Chrono("Garmin C2", stem + ".xlsx")).Charges);
        Assert.Equal(("Rifle 4", $"Garmin Xero \"{stem}.xlsx\" – July 11, 2026 at 3:21 PM"), (Attr(xlsx, "name"), Attr(xlsx, "note")));
        Assert.Equal(Shots(csv).Select(s => (Attr(s, "name"), Attr(s, "velocity"), Attr(s, "note"))),
            Shots(xlsx).Select(s => (Attr(s, "name"), Attr(s, "velocity"), Attr(s, "note"))));
        Assert.Equal(20, Shots(xlsx).Count);
    }

    /// <summary>The English export is in FPS, named after its title.</summary>
    [SampleFact]
    public void Athlon_English_FifteenShots()
    {
        const string file = "Rifle_92705 (1).xlsx";
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.Athlon, Chrono("Athlon", file)).Charges);
        Assert.Equal(("Rifle", "Athlon Rangecraft", $"Athlon Rangecraft \"{file}\" – September 25, 2026 – 11:07 AM – 77.0 gr"),
            (Attr(charge, "name"), Attr(charge, "source"), Attr(charge, "note")));
        Assert.Equal(15, Shots(charge).Count);
        Near([2547.6 * Fps, 2571.5 * Fps], Velocities(charge)[..2]);
        Assert.Equal(2565.8, Math.Round(Velocities(charge).Average() / Fps, 1));
        Assert.Equal(("Shot #15", "11:24:06 AM"), (Attr(Shots(charge)[^1], "name"), Attr(Shots(charge)[^1], "note")));
    }

    /// <summary>The Italian ladder exports are in MPS, the charge in the session notes.</summary>
    [SampleFact]
    public void Athlon_Italian_Ladder()
    {
        var files = Directory.GetFiles(Chrono("Athlon"), "*.xlsx").Where(f => char.IsDigit(Path.GetFileName(f)[0]))
            .Order(StringComparer.Ordinal).ToList();
        var charges = files.Select(f => Assert.Single(MeasurementImport.ReadFile(ImportDevice.Athlon, f).Charges)).ToList();
        Assert.Equal(["1", "2", "3", "4", "3", "5", "6", "6", "7"], charges.Select(c => Attr(c, "name")));
        Assert.Equal([4, 4, 4, 4, 4, 4, 5, 5, 3], charges.Select(c => Shots(c).Count));
        Assert.Equal([810.3, 816.4, 819.5, 828.4, 819.5, 833, 831.4, 831.4, 835.3], charges.Select(c => Velocities(c)[0]));
        Assert.Equal("Athlon Rangecraft \"1_38863.xlsx\" – 139.0 gr – carica 39.2", Attr(charges[0], "note"));
    }

    /// <summary>A workbook kept in a load's gallery reads from its bytes as from the file.</summary>
    [SampleFact]
    public void ReadData_Workbooks_AsReadFile()
    {
        static string Xml(ImportResult r) => string.Join("\n", r.Charges.Select(c => c.ToString()));
        foreach (var (device, path) in new[]
                 {
                     (ImportDevice.Athlon, Chrono("Athlon", "Rifle_92705 (1).xlsx")),
                     (ImportDevice.GarminXero, Chrono("Garmin C2", "Garmin-C2-Single-Rifle_4_2026-07-11_15-21-13.xlsx")),
                     (ImportDevice.GarminXero, Chrono("Garmin C2", "Garmin-C2-Single-Rifle_4_2026-07-11_15-21-13.csv")),
                 })
        {
            var file = MeasurementImport.ReadFile(device, path);
            Assert.NotEmpty(file.Charges);
            Assert.Equal(Xml(file), Xml(MeasurementImport.ReadData(device, Path.GetFileName(path), File.ReadAllBytes(path))));
        }
    }

    /// <summary>The Athlon and Garmin Xero .xlsx readers each refuse the other's files.</summary>
    [SampleFact]
    public void Athlon_AndGarminXlsx_DoNotReadEachOther()
    {
        Assert.Empty(MeasurementImport.ReadFile(ImportDevice.Athlon, Chrono("Garmin C2", "Garmin-C2-Multi-Sessions_Jul_2026-Jul_2026.xlsx")).Charges);
        Assert.Empty(MeasurementImport.ReadFile(ImportDevice.GarminXero, Chrono("Athlon", "Rifle_92705 (1).xlsx")).Charges);
        Assert.Empty(MeasurementImport.ReadFile(ImportDevice.GarminXero, Chrono("Athlon", "1_38863.xlsx")).Charges);
    }

    /// <summary>A C2 multi-session workbook gives one group per sheet, in sheet order.</summary>
    [SampleFact]
    public void GarminXero_C2_MultiSessions_OneGroupPerSheet()
    {
        const string file = "Garmin-C2-Multi-Sessions_Jul_2026-Jul_2026.xlsx";
        var charges = MeasurementImport.ReadFile(ImportDevice.GarminXero, Chrono("Garmin C2", file)).Charges;
        Assert.Equal(["Rifle 4", "Rifle 3", "Rifle 2", "Rifle 1"], charges.Select(c => Attr(c, "name")));
        Assert.All(charges, c => Assert.Equal(20, Shots(c).Count));
        Assert.Equal([2614.0, 2614.6, 2605.8, 2603.1], charges.Select(c => Math.Round(Velocities(c).Average() / Fps, 1)));
        Assert.Equal($"Garmin Xero \"{file}\" – July 11, 2026 at 1:18 PM", Attr(charges[3], "note"));
        Assert.Equal(("12:46:19 PM", "1:18:45 PM"), (Attr(Shots(charges[3])[0], "note"), Attr(Shots(charges[3])[^1], "note")));
    }

    /// <summary>The C1 .xls holds the CSV's cells, "-" rows included.</summary>
    [SampleFact]
    public void GarminXero_C1_Xls_MatchesTheCsv()
    {
        const string stem = "Garmin-C1-Single-Rifle_Bullet_2026-09-07_10-49-41";
        var csv = Assert.Single(MeasurementImport.ReadFile(ImportDevice.GarminXero, Chrono("Garmin C1", stem + ".csv")).Charges);
        var xls = Assert.Single(MeasurementImport.ReadFile(ImportDevice.GarminXero, Chrono("Garmin C1", stem + ".xls")).Charges);
        Assert.Equal(("Rifle Bullet 40.0 gr", $"Garmin Xero \"{stem}.xls\" – SEPTEMBER 07, 2026 10:49"), (Attr(xls, "name"), Attr(xls, "note")));
        Assert.Equal(Shots(csv).Select(s => (Attr(s, "name"), Attr(s, "velocity"), Attr(s, "note"))),
            Shots(xls).Select(s => (Attr(s, "name"), Attr(s, "velocity"), Attr(s, "note"))));
        Assert.Equal(35, Shots(xls).Count);
        Assert.Equal(1104.2, Velocities(xls).Average() / Fps, 1);
    }

    /// <summary>A C1 multi-session workbook gives one group per sheet, in sheet order.</summary>
    [SampleFact]
    public void GarminXero_C1_XlsMultiSessions_OneGroupPerSheet()
    {
        const string file = "Garmin-C1-Multi-Sessions_SEP_2026-SEP_2026.xls";
        var charges = MeasurementImport.ReadFile(ImportDevice.GarminXero, Chrono("Garmin C1", file)).Charges;
        Assert.Equal(["Rifle Bullet 40.0 gr", "Rifle Bullet 143.0 gr"], charges.Select(c => Attr(c, "name")));
        Assert.Equal([35, 13], charges.Select(c => Shots(c).Count));
        Assert.Equal([1104.2, 2556.0], charges.Select(c => Math.Round(Velocities(c).Average() / Fps, 1)));
        Assert.Equal($"Garmin Xero \"{file}\" – SEPTEMBER 07, 2026 11:45", Attr(charges[1], "note"));
        Assert.Equal(("11:45:40", "12:03:27"), (Attr(Shots(charges[1])[0], "note"), Attr(Shots(charges[1])[^1], "note")));
    }

    /// <summary>A session recorded with the C1 on m/s and ShotView on FPS is labelled FPS.</summary>
    [SampleFact]
    public void GarminXero_C1_XlsInMs_LabelledFps_TakenAsFeetUnlessAsked()
    {
        const string file = "GRTMultiPlatform Garmin Xero C1 Rifle in ms.xls";
        var path = Chrono("Garmin C1", file);
        var feet = MeasurementImport.ReadFile(ImportDevice.GarminXero, path);
        var charge = Assert.Single(feet.Charges);
        Assert.True(feet.LabelledFps);
        Assert.Equal(("GRTMultiPlatform_Garmin_Xero_C1_Rifle_in_ms", $"Garmin Xero \"{file}\" – OCTOBER 17, 2026 19:10"),
            (Attr(charge, "name"), Attr(charge, "note")));
        double[] speeds = [375.8, 373.7, 376.7, 369.9, 371.9, 376.5, 363.2, 365.9, 377.0, 372.9];
        Near(speeds.Select(v => v * Fps).ToArray(), Velocities(charge));
        Assert.Equal(372.3, Velocities(charge).Average() / Fps, 0.051);   // 372.35: the file's 372.3 comes from unrounded speeds
        Assert.Equal("19:12:08", Attr(Shots(charge)[0], "note"));

        var ms = Assert.Single(MeasurementImport.ReadFile(ImportDevice.GarminXero, path, garminSpeedsInMs: true).Charges);
        Near(speeds, Velocities(ms));
    }

    /// <summary>With ShotView set to metric the unit is "MPS", and the speeds are m/s.</summary>
    [SampleFact]
    public void GarminXero_C1_XlsMps_StoredAsIs()
    {
        const string file = "6_5_CM_VV_N555_420_2026-10-02_13-54-37.xls";
        var result = MeasurementImport.ReadFile(ImportDevice.GarminXero, Chrono("Garmin C1", file));
        Assert.False(result.LabelledFps);
        var charge = Assert.Single(result.Charges);
        Assert.Equal(("6_5_CM_VV_N555_420_145_Barnes_MB_Fed_205_2940_COAL_CBTO_2221", $"Garmin Xero \"{file}\" – OCTOBER 02, 2026 13:54"),
            (Attr(charge, "name"), Attr(charge, "note")));
        Assert.Equal(10, Shots(charge).Count);
        Assert.Equal(783.0, Velocities(charge)[0], 9);
        Assert.Equal(783.5, Velocities(charge).Average(), 0.051);   // 783.47
        Assert.Equal(3.9, Velocities(charge).Max() - Velocities(charge).Min(), 9);
    }

    /// <summary>A pasted MPS CSV (name, BOM and device unknown); KE has thousands commas.</summary>
    [SampleFact]
    public void GarminXero_MpsCsv_StoredAsIs()
    {
        const string file = "Garmin-MPS-65_CM_140_ELDM_415_H4350_FC_Cases_2880_COAL.csv";
        var path = Chrono("Garmin C1", file);
        Assert.True(GarminXeroImport.Detect(File.ReadAllText(path)));
        var result = MeasurementImport.ReadFile(ImportDevice.GarminXero, path);
        Assert.False(result.LabelledFps);
        var charge = Assert.Single(result.Charges);
        Assert.Equal(("65_CM_140_ELDM_415_H4350_FC_Cases_2880_COAL", $"Garmin Xero \"{file}\" – SEPTEMBER 08, 2026 23:15"),
            (Attr(charge, "name"), Attr(charge, "note")));
        Assert.Equal(20, Shots(charge).Count);
        Near([827.0, 820.8, 823.6], Velocities(charge)[..3]);
        Assert.Equal(819.5, Velocities(charge).Average(), 0.051);
        Assert.Equal(18.6, Velocities(charge).Max() - Velocities(charge).Min(), 9);
    }

    [SampleFact]
    public void FxConnect_Federal_ThirtyShots()
    {
        var path = Chrono("FX Connect Federal 510 - Supersonic 22LR.csv");
        Assert.True(FxConnectImport.Detect(File.ReadAllText(path)));
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.FxConnect, path).Charges);
        Assert.Equal(("Federal 22LR 510", "FX Chronograph \"FX Connect Federal 510 - Supersonic 22LR.csv\" – Bergara B14R – 2026-10-15 18:12 – 40.00 gr"),
            (Attr(charge, "name"), Attr(charge, "note")));
        var v = Velocities(charge);
        Assert.Equal(30, v.Length);
        Near([383.16, 386.94], v[..2]);
        Assert.Equal(378.56, v[^1], 9);
        Assert.Equal(("Shot #30", "18:26:33"), (Attr(Shots(charge)[^1], "name"), Attr(Shots(charge)[^1], "note")));
        Assert.DoesNotContain(Shots(charge), s => s.Attribute("excludefromsummary") != null);
    }

    [SampleFact]
    public void FxConnect_SAndB_TwelveShots()
    {
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.FxConnect, Chrono("FX Connect S&B 22LR Subsonic.csv")).Charges);
        Assert.Equal("Sellier & Bellot Subsonic HP", Attr(charge, "name"));
        Assert.Equal(12, Shots(charge).Count);
        Near([331.23, 328.94], Velocities(charge)[..2]);
    }

    /// <summary>No other device's export is taken for an FX Connect file, and no FX file is read by the other readers.</summary>
    [SampleFact]
    public void FxConnect_DetectionDoesNotMisfire()
    {
        string[] others = [Chrono("09-28-2023.CSV"), Chrono("ProChrono_.308_Win.csv"), Chrono("SR0005", "SR0005 Report.csv"),
            Chrono("Garmin_XERO_Radar_Export_Sample.csv"), Chrono("Garmin C1", "Garmin-C1-Single-Rifle_Bullet_2026-09-07_10-49-41.csv")];
        Assert.All(others, p => Assert.False(FxConnectImport.Detect(File.ReadAllText(p))));
        Assert.All(others, p => Assert.Empty(MeasurementImport.ReadFile(ImportDevice.FxConnect, p).Charges));
        var fx = Chrono("FX Connect Federal 510 - Supersonic 22LR.csv");
        foreach (var device in new[] { ImportDevice.Caldwell, ImportDevice.MagnetoSpeed, ImportDevice.ProChrono, ImportDevice.LabradarFile, ImportDevice.GarminXero })
            Assert.Empty(MeasurementImport.ReadFile(device, fx).Charges);
    }

    /// <summary>No real export is taken for a Garmin Xero file, and no Xero file is read by the other readers.</summary>
    [SampleFact]
    public void GarminXero_DetectionDoesNotMisfire()
    {
        string[] others = [Chrono("09-28-2023.CSV"), Chrono("ProChrono_.308_Win.csv"), Chrono("SR0005", "SR0005 Report.csv")];
        Assert.All(others, p => Assert.False(GarminXeroImport.Detect(File.ReadAllText(p))));
        Assert.All(others, p => Assert.Empty(MeasurementImport.ReadFile(ImportDevice.GarminXero, p).Charges));
        foreach (var xero in new[] { Chrono("Garmin_XERO_Radar_Export_Sample.csv"), Chrono("session_1698441790.csv"),
                     Chrono("Garmin C1", "Garmin-C1-Single-Rifle_Bullet_2026-09-07_10-49-41.csv"),
                     Chrono("Garmin C2", "Garmin-C2-Single-Rifle_4_2026-07-11_15-21-13.csv") })
            foreach (var device in new[] { ImportDevice.Caldwell, ImportDevice.MagnetoSpeed, ImportDevice.ProChrono, ImportDevice.LabradarFile })
                Assert.Empty(MeasurementImport.ReadFile(device, xero).Charges);
    }

    [SampleFact]
    public void Labradar_Folder_FindsTheReport_WithTracks()
    {
        var report = Assert.Single(LabradarImport.FindReports(Chrono()));
        Assert.Equal(Chrono("SR0005", "SR0005 Report.csv"), report);
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.LabradarFolder, report).Charges);
        Assert.Equal("Series 5", Attr(charge, "name"));
        Assert.Equal("V0;V20;V40;V60;V80;V90", Attr(charge, "menu"));
        Assert.Equal("yard", Attr(charge, "menuunit"));
        Near([2588 * Fps, 2590 * Fps, 2578 * Fps, 2589 * Fps], Velocities(charge));
        Assert.Equal("08-02-2019 16:42:18", Attr(Shots(charge)[0], "note"));
        Assert.All(Shots(charge), s => Assert.True(s.Elements("track").Count() > 80));
        var first = Shots(charge)[0].Elements("track").First();
        Near([0, 2587.90 * Fps, 0], [Num(first, "time"), Num(first, "velo"), Num(first, "dist")]);
    }

    /// <summary>A tester's "Labradar Sample.grtload": GRT 2021.2030 saved the same SR0005 folder import. Its expanded
    /// flags are the rows that were open in GRT, so they are left out; ours show shots and summary.</summary>
    [SampleFact]
    public void Labradar_Folder_MatchesGrtsSave()
    {
        var grt = XDocument.Load(Chrono("Labradar Sample.grtload")).Descendants("Measurement").Last().Element("charge")!;
        var ours = Assert.Single(MeasurementImport.ReadFile(ImportDevice.LabradarFolder, Chrono("SR0005", "SR0005 Report.csv")).Charges);
        SameAttributes(grt, ours, "expanded", "expandedstats");
        Assert.Equal(("true", "true"), (Attr(ours, "expanded"), Attr(ours, "expandedstats")));
        Assert.Equal(Shots(grt).Count, Shots(ours).Count);
        foreach (var (g, o) in Shots(grt).Zip(Shots(ours)))
        {
            SameAttributes(g, o);
            Assert.Equal(g.Elements("track").Count(), o.Elements("track").Count());
            foreach (var (gt, ot) in g.Elements("track").Zip(o.Elements("track"))) SameAttributes(gt, ot);
        }
    }

    static void SameAttributes(XElement grt, XElement ours, params string[] skip)
    {
        var names = grt.Attributes().Concat(ours.Attributes()).Select(a => a.Name.LocalName).Except(skip).Distinct().Order();
        foreach (var name in names)
        {
            string g = Attr(grt, name), o = Attr(ours, name);
            if (double.TryParse(g, NumberStyles.Float, CultureInfo.InvariantCulture, out var gv) &&
                double.TryParse(o, NumberStyles.Float, CultureInfo.InvariantCulture, out var ov))
                Assert.True(Math.Abs(gv - ov) < 1e-9, $"{grt.Name} {name}: GRT {g}, ours {o}");
            else
                Assert.True(g == o, $"{grt.Name} {name}: GRT \"{g}\", ours \"{o}\"");
        }
    }
}
