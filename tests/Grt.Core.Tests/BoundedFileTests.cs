// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Import;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>A user-picked file larger than BoundedFile.MaxBytes is refused with an IOException (every caller already
/// shows those) before it is read whole: a multi-GB hostile file never runs the app out of memory (review3 M4).</summary>
public sealed class BoundedFileTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-bounded-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    /// <summary>A sparse file one byte over the limit: no disk space or memory is used for its content.</summary>
    string Huge(string name)
    {
        var path = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var fs = new FileStream(path, FileMode.CreateNew);
        fs.SetLength(BoundedFile.MaxBytes + 1);
        return path;
    }

    string Small(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void ReadAllBytes_UpToTheLimit_Reads_OverItThrows()
    {
        Assert.Equal("abc"u8.ToArray(), BoundedFile.ReadAllBytes(Small("a.txt", "abc")));
        var e = Assert.Throws<FileTooLargeException>(() => BoundedFile.ReadAllBytes(Huge("big.txt")));
        Assert.IsAssignableFrom<IOException>(e);
        Assert.Contains("big.txt", e.Message);
    }

    [Fact]
    public void ReadAllText_HonoursABom()
    {
        var path = Path.Combine(_dir, "bom.txt");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, (byte)'h', (byte)'i']);
        Assert.Equal("hi", BoundedFile.ReadAllText(path));
    }

    [Fact]
    public void UserDbFile_Read_Refuses() =>
        Assert.Throws<FileTooLargeException>(() => UserDbFile.Read(Huge("in.projectile")));

    [Fact]
    public void ProjectFile_Read_Refuses() =>
        Assert.Throws<FileTooLargeException>(() => ProjectFile.Read(Huge("p.grtproject")));

    [Fact]
    public void LocaleFile_Load_Refuses() =>
        Assert.Throws<FileTooLargeException>(() => LocaleFile.Load(Huge("de.locale")));

    [Fact]
    public void ShotGroupFile_Load_ReportsIt()
    {
        var r = ShotGroupFile.Load(Huge("g.shotgroup"));
        Assert.Empty(r.Sheets);
        Assert.Contains("g.shotgroup", r.Error);
    }

    [Fact]
    public void MeasurementImport_Refuses_TheReport()
    {
        Assert.Throws<FileTooLargeException>(() => MeasurementImport.ReadFile(ImportDevice.Caldwell, Huge("c.csv")));
    }

    [Fact]
    public void MeasurementImport_Refuses_AHugeTrackFile()
    {
        var report = Small("SR0001 Report.csv", TestSupport.ImportFixtures.LabradarReport);
        Huge(Path.Combine("TRK", "SR0001 Shot0001 Track.csv"));
        Assert.Throws<FileTooLargeException>(() => MeasurementImport.ReadFile(ImportDevice.LabradarFile, report));
    }

    /// <summary>Thousands of track files: their total counts against the same limit.</summary>
    [Fact]
    public void MeasurementImport_Refuses_TracksOverTheLimitInTotal()
    {
        var report = Small("SR0001 Report.csv", TestSupport.ImportFixtures.LabradarReport);
        for (var i = 0; i < 3; i++)
        {
            using var fs = new FileStream(Small(Path.Combine("TRK", $"t{i}.csv"), ""), FileMode.Open);
            fs.SetLength(BoundedFile.MaxBytes / 2);
        }
        Assert.Throws<FileTooLargeException>(() => MeasurementImport.ReadFile(ImportDevice.LabradarFile, report));
    }
}
