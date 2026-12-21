// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Core.Import;
using TestSupport;
using Xunit;
using static Grt.Core.Tests.Import.ImportXml;

namespace Grt.Core.Tests.Import;

public class GarminXeroImportTests
{
    const string Bom = "﻿";
    const string Header = "#,SPEED (FPS),Δ AVG (FPS),KE (FT-LB),POWER FACTOR (KGR⋅FT/S),TIME,CLEAN BORE,COLD BORE,SHOT NOTES";

    static XElement One(string text, string name = "x.csv") => Assert.Single(GarminXeroImport.Read(text, name).Charges);

    [Fact]
    public void Fixture_OneGroup_NamedFromTheFile_FeetConverted()
    {
        var charge = One(ImportFixtures.GarminXero, "Garmin_XERO 1.5 [a].csv");
        Assert.Equal(("Garmin_XERO 1.5 [a]", "Garmin Xero", "true"), (Attr(charge, "name"), Attr(charge, "source"), Attr(charge, "expanded")));
        Assert.Equal(["Shot #1", "Shot #2"], Shots(charge).Select(s => Attr(s, "name")));
        Near([2835.8 * 0.3048, 2830.1 * 0.3048], Velocities(charge));
    }

    [Fact]
    public void Notes_TimeColdCleanBoreAndShotNote_SessionNoteInTheGroup()
    {
        var charge = One(ImportFixtures.GarminXero);
        Assert.Equal(["6:01:01 PM", "6:01:15 PM cold bore clean bore a, \"b\""], Shots(charge).Select(s => Attr(s, "note")));
        Assert.Equal("Garmin Xero \"x.csv\" – windy", Attr(charge, "note"));
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void BomAtBothEnds_CrlfOrLf(string eol)
    {
        var text = Bom + ImportFixtures.GarminXero.ReplaceLineEndings(eol) + Bom;
        var charge = One(text);
        Assert.Equal(2, Shots(charge).Count);
        Assert.Equal("Garmin Xero \"x.csv\" – windy", Attr(charge, "note"));
    }

    [Fact]
    public void BomInsideTheText_Stripped()
    {
        var text = ImportFixtures.GarminXero.Replace("2835.8", Bom + "2835.8").Replace("windy", "wi" + Bom + "ndy");
        var charge = One(text);
        Near([2835.8 * 0.3048, 2830.1 * 0.3048], Velocities(charge));
        Assert.EndsWith("– windy", Attr(charge, "note"));
    }

    [Fact]
    public void MetresPerSecond_StoredAsIs()
    {
        var text = ImportFixtures.GarminXero.Replace("(FPS)", "(M/S)").Replace("(FT-LB)", "(J)")
            .Replace("2835.8", "864.4").Replace("2830.1", "862.6");
        Near([864.4, 862.6], Velocities(One(text)));
    }

    /// <summary>A session recorded with the Xero on m/s and the app on FPS says "FPS"; the user can say so.</summary>
    [Fact]
    public void SpeedsInMs_FpsLabelTakenAsMetres_MsFilesUnchanged()
    {
        var fps = GarminXeroImport.Read(ImportFixtures.GarminXero, "x.csv");
        Assert.True(fps.LabelledFps);
        var asMs = GarminXeroImport.Read(ImportFixtures.GarminXero, "x.csv", speedsInMs: true);
        Assert.True(asMs.LabelledFps);
        Near([2835.8, 2830.1], Velocities(Assert.Single(asMs.Charges)));

        foreach (var unit in new[] { "(M/S)", "(MPS)", "(mps)" })
        {
            var ms = ImportFixtures.GarminXero.Replace("(FPS)", unit);
            Assert.False(GarminXeroImport.Read(ms, "x.csv").LabelledFps);
            Near([2835.8, 2830.1], Velocities(Assert.Single(GarminXeroImport.Read(ms, "x.csv").Charges)));
            Near([2835.8, 2830.1], Velocities(Assert.Single(GarminXeroImport.Read(ms, "x.csv", speedsInMs: true).Charges)));
        }
        Assert.False(GarminXeroImport.Read(ImportFixtures.GarminXero.Replace("(FPS)", "(KM/H)"), "x.csv").LabelledFps);
        Assert.False(GarminXeroImport.Read("#,SPEED (FPS),Δ AVG (FPS),a,b,c,d,e,f\n-", "x.csv").LabelledFps);   // no shots
    }

    /// <summary>One .xls with an FPS sheet and an MPS sheet: labelled FPS; with speedsInMs only the FPS sheet changes.</summary>
    [Fact]
    public void Xls_FpsAndMpsSheets_OnlyTheFpsSheetFollowsSpeedsInMs()
    {
        static byte[] Sheet(string unit, string speed) => [.. new[]
        {
            $"#,Speed ({unit}),Δ Avg ({unit}),KE (J),Power Factor (N⋅s),Time,Clean Bore,Cold Bore,Shot Notes",
            $"1,{speed},0,0,0,12:06:13", "-", $"AVERAGE SPEED,{speed}",
        }.SelectMany((line, row) => line.Split(',').SelectMany((cell, col) => XlsSheetsTests.Label(row, col, cell, wide: true)))];
        var xls = XlsSheetsTests.Ole(XlsSheetsTests.Biff([], [("F", Sheet("FPS", "372.3")), ("M", Sheet("MPS", "819.5"))]));
        var asFile = GarminXeroImport.ReadXls(new MemoryStream(xls), "x.xls");
        Assert.True(asFile.LabelledFps);
        Assert.Equal([372.3 * 0.3048, 819.5], asFile.Charges.Select(c => Velocities(c)[0]));
        var ms = GarminXeroImport.ReadXls(new MemoryStream(xls), "x.xls", speedsInMs: true);
        Assert.Equal([372.3, 819.5], ms.Charges.Select(c => Velocities(c)[0]));
    }

    static Task Bounded(Action read, int maxMb) => Task.Run(() =>
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        read();
        var mb = (GC.GetAllocatedBytesForCurrentThread() - before) >> 20;
        Assert.True(mb < maxMb, $"{mb} MB allocated");
    });

    // One shared string of 8000 characters that trimming changes, in 100 000 cells (400 rows × 250 columns).
    static readonly string Long = " " + new string('x', 8000) + " ";

    /// <summary>One shared string in many cells is cleaned once, not once per cell (32 MB here). 2000 cells keep it
    /// just under the readers' 16M-character budget.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Xls_OneLongSharedStringInManyCells_CleanedOnce()
    {
        var cells = Enumerable.Range(0, 8).SelectMany(r => Enumerable.Range(0, 250).Select(c => XlsSheetsTests.LabelSst(r, c, 0)));
        var xls = XlsSheetsTests.Ole(XlsSheetsTests.Biff(XlsSheetsTests.Sst(Long), [("S", [.. cells.SelectMany(b => b)])]));
        await Bounded(() => Assert.Empty(GarminXeroImport.ReadXls(new MemoryStream(xls), "x.xls").Charges), 16);
    }

    [Fact(Timeout = 30_000)]
    public async Task Xlsx_OneLongSharedStringInManyCells_CleanedOnce()
    {
        var row = "<row>" + string.Concat(Enumerable.Repeat("<c t=\"s\"><v>0</v></c>", 250)) + "</row>";
        using var book = XlsxSheetsTests.Book($"<si><t xml:space=\"preserve\">{Long}</t></si>",
            ("S", "worksheets/sheet1.xml", string.Concat(Enumerable.Repeat(row, 8))));
        await Bounded(() => Assert.Empty(GarminXeroImport.ReadXlsx(book, "x.xlsx").Charges), 16);
    }

    [Fact]
    public void LowerCaseUnit_Accepted()
    {
        Near([1140.5 * 0.3048], Velocities(One(Header.Replace("FPS", "fps") + "\n1, 1140.5, 0, 0, 0, 2:51:13 PM, , , \"\"")));
    }

    [Fact]
    public void UnknownUnit_Refused_NoGroups()
    {
        var result = GarminXeroImport.Read(ImportFixtures.GarminXero.Replace("(FPS)", "(KM/H)"), "x.csv");
        Assert.Empty(result.Charges);
        Assert.Equal("KM/H", result.UnknownUnit);
    }

    [Fact]
    public void KnownUnit_NoRefusal()
    {
        Assert.Null(GarminXeroImport.Read(ImportFixtures.GarminXero, "x.csv").UnknownUnit);
    }

    [Fact]
    public void FooterNotAllIncluded_AllShotsImported_FooterInTheNote()
    {
        var text = ImportFixtures.GarminXero.Replace("All shots included in the calculations", "1 shot excluded");
        var charge = One(text);
        Assert.Equal(2, Shots(charge).Count);
        Assert.All(Shots(charge), s => Assert.Null(s.Attribute("excludefromsummary")));
        Assert.Equal("Garmin Xero \"x.csv\" – windy – 1 shot excluded", Attr(charge, "note"));
    }

    [Fact]
    public void EmptySessionNote_NoteNamesOnlyTheFile()
    {
        var charge = One(ImportFixtures.GarminXero.Replace("\"windy\"", "\"\""));
        Assert.Equal("Garmin Xero \"x.csv\"", Attr(charge, "note"));
    }

    [Fact]
    public void ShotsStopAtTheSeparator()
    {
        var text = ImportFixtures.GarminXero.Replace("AVERAGE,2833.0,,,,,,,", "3, 2900.0, 0, 0, 0, 7:00:00 PM, , , \"\"");
        Assert.Equal(2, Shots(One(text)).Count);
    }

    [Fact]
    public void RowsWithoutShotNumberOrSpeed_Skipped()
    {
        var text = $"{Header}\n0, 2800, 0, 0, 0, t, , , \"\"\nx, 2800, 0, 0, 0, t, , , \"\"\n3, 0, 0, 0, 0, t, , , \"\"\n4, 2801\n-,,,,,,";
        var charge = One(text);
        Assert.Equal(["Shot #4"], Shots(charge).Select(s => Attr(s, "name")));
        Assert.Equal("", Attr(Shots(charge)[0], "note"));
    }

    [Fact]
    public void NoShots_NoGroup()
    {
        Assert.Empty(GarminXeroImport.Read(Header + "\n-,,,,,,\nAVERAGE,0,,,,,,,", "x.csv").Charges);
    }

    [Fact]
    public void SemicolonFile_CommaDecimals()
    {
        var text = $"{Header.Replace(',', ';')}\n1; 2835,8; 0; 0; 0; 6:01:01 PM; ; ; \"\"";
        Near([864.35184], Velocities(One(text)));
    }

    [Fact]
    public void QuotedCommaDecimal_InACommaFile()
    {
        Near([864.35184], Velocities(One($"{Header}\n1, \"2835,8\", 0, 0, 0, 6:01:01 PM, , , \"\"")));
    }

    [Theory]
    [InlineData(ImportFixtures.Caldwell)]
    [InlineData(ImportFixtures.MagnetoSpeed)]
    [InlineData(ImportFixtures.ProChrono)]
    [InlineData(ImportFixtures.LabradarReport)]
    [InlineData(ImportFixtures.LabradarTrack)]
    public void OtherFormats_NotXero(string text)
    {
        Assert.False(GarminXeroImport.Detect(text));
        var result = GarminXeroImport.Read(text, "x.csv");
        Assert.Empty(result.Charges);
        Assert.Null(result.UnknownUnit);
    }

    [Fact]
    public void Detect_TheHeaderRule()
    {
        Assert.True(GarminXeroImport.Detect(Bom + ImportFixtures.GarminXero));
        Assert.True(GarminXeroImport.Detect("\n" + Header.Replace("(FPS)", "(M/S)")));
        Assert.True(GarminXeroImport.Detect(Header.Replace("(FPS)", "(MPS)")));
        Assert.True(GarminXeroImport.Detect(Header.Replace("(FPS)", "(mps)")));
        Assert.False(GarminXeroImport.Detect(Header.Replace("(FPS)", "(KM/H)")));         // not readable: refused by Read
        Assert.False(GarminXeroImport.Detect(Header.Replace("Δ AVG", "DELTA")));
        Assert.False(GarminXeroImport.Detect(Header + ",EXTRA"));
        Assert.False(GarminXeroImport.Detect(Header.Replace("#,", "No,")));
        Assert.False(GarminXeroImport.Detect(""));
    }

    [Fact]
    public void XeroFixture_GivesNothingInTheOtherReaders()
    {
        var text = Bom + ImportFixtures.GarminXero + Bom;
        Assert.Empty(CaldwellImport.Read(text, "x.csv").Charges);
        Assert.Empty(MagnetoSpeedImport.Read(text, "x.csv").Charges);
        Assert.Empty(ProChronoImport.Read(text, "x.csv", metric: false).Charges);
        Assert.Empty(LabradarImport.Read(text, "x.csv", []).Charges);
    }
}
