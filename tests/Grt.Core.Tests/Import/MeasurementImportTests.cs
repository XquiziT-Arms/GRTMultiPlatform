// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using Grt.Core.Import;
using TestSupport;
using Xunit;
using static Grt.Core.Tests.Import.ImportXml;

namespace Grt.Core.Tests.Import;

public sealed class MeasurementImportTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-import-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    string Write(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void ReadFile_EachDevice_NoteNamesTheFile()
    {
        Assert.Equal("Caldwell \"c.csv\"", Attr(MeasurementImport.ReadFile(ImportDevice.Caldwell, Write("c.csv", ImportFixtures.Caldwell)).Charges[0], "note"));
        Assert.Equal(3, MeasurementImport.ReadFile(ImportDevice.MagnetoSpeed, Write("m.csv", ImportFixtures.MagnetoSpeed)).Charges.Count);
        Near([2750.3, 2755.0], Velocities(MeasurementImport.ReadFile(ImportDevice.ProChrono, Write("p.csv", ImportFixtures.ProChrono), proChronoMetric: true).Charges[0]));
        Assert.Equal("Garmin Xero \"g.csv\" – windy", Attr(MeasurementImport.ReadFile(ImportDevice.GarminXero, Write("g.csv", ImportFixtures.GarminXero)).Charges[0], "note"));
        Assert.StartsWith("FX Chronograph \"f.csv\"", Attr(MeasurementImport.ReadFile(ImportDevice.FxConnect, Write("f.csv", ImportFixtures.FxConnect)).Charges[0], "note"));
    }

    [Theory]
    [InlineData(ImportDevice.LabradarFile)]
    [InlineData(ImportDevice.LabradarFolder)]
    public void ReadFile_Labradar_ReadsTheTrkFolderBesideIt(ImportDevice device)
    {
        var report = Path.Combine(ImportFixtures.WriteLabradar(_dir), "SR0001", "SR0001 Report.csv");
        var charge = Assert.Single(MeasurementImport.ReadFile(device, report).Charges);
        Assert.Equal(2, Shots(charge)[0].Elements("track").Count());
    }

    [Fact]
    public void ReadFile_Labradar_NoTrkFolder_NoTracks()
    {
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.LabradarFile, Write("SR0001 Report.csv", ImportFixtures.LabradarReport)).Charges);
        Assert.Empty(Shots(charge)[0].Elements("track"));
    }

    [Fact]
    public void Windows1252_Degree_StillImports()
    {
        var path = Path.Combine(_dir, "p.csv");
        File.WriteAllBytes(path, Encoding.Latin1.GetBytes(ImportFixtures.ProChrono.Replace("68F", "68°F")));
        Near([838.29144, 839.724], Velocities(Assert.Single(MeasurementImport.ReadFile(ImportDevice.ProChrono, path).Charges)));
    }

    [Theory]
    [InlineData("latin1")]
    [InlineData("utf8")]
    [InlineData("utf8bom")]
    public void ReadFile_AnsiOrUtf8Text_KeepsTheNonAsciiName(string encoding)
    {
        var path = Path.Combine(_dir, "p.csv");
        var text = ImportFixtures.ProChrono.Replace("Load A", "Prüfung Ñ 68°");
        File.WriteAllBytes(path, encoding switch
        {
            "latin1" => Encoding.Latin1.GetBytes(text),
            "utf8" => new UTF8Encoding(false).GetBytes(text),
            _ => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)],
        });
        var charge = Assert.Single(MeasurementImport.ReadFile(ImportDevice.ProChrono, path).Charges);
        Assert.Equal("Prüfung Ñ 68°", Attr(charge, "name"));
    }

    // A file kept in a load's gallery, read from its name and bytes as ReadFile reads it from disk
    [Fact]
    public void ReadData_TextExports_AsReadFile_AnsiToo()
    {
        Assert.Equal("Caldwell \"c.csv\"", Attr(MeasurementImport.ReadData(ImportDevice.Caldwell, "c.csv", Encoding.UTF8.GetBytes(ImportFixtures.Caldwell)).Charges[0], "note"));
        Near([2750.3, 2755.0], Velocities(MeasurementImport.ReadData(ImportDevice.ProChrono, "p.csv", Encoding.UTF8.GetBytes(ImportFixtures.ProChrono), proChronoMetric: true).Charges[0]));
        var ansi = Encoding.Latin1.GetBytes(ImportFixtures.ProChrono.Replace("Load A", "Prüfung Ñ 68°"));
        Assert.Equal("Prüfung Ñ 68°", Attr(Assert.Single(MeasurementImport.ReadData(ImportDevice.ProChrono, "p.csv", ansi).Charges), "name"));
        // a LabRadar report from the gallery has no TRK folder beside it
        var charge = Assert.Single(MeasurementImport.ReadData(ImportDevice.LabradarFile, "SR0001 Report.csv", Encoding.UTF8.GetBytes(ImportFixtures.LabradarReport)).Charges);
        Assert.Empty(Shots(charge)[0].Elements("track"));
    }

    [Fact]
    public void ReadFile_Missing_ThrowsIOException()
    {
        Assert.ThrowsAny<IOException>(() => MeasurementImport.ReadFile(ImportDevice.Caldwell, Path.Combine(_dir, "gone.csv")));
    }
}
