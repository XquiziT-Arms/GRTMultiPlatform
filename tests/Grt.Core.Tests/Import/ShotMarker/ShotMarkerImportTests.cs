// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Core.Import;
using Grt.Core.Import.ShotMarker;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests.Import.ShotMarker;

/// <summary>The built-in ShotMarker import: its strings as a Measurement tab's charge and a Shot group sheet.</summary>
public class ShotMarkerImportTests
{
    static IReadOnlyList<SmString> Tar() => ShotMarkerImport.Read(ShotMarkerFixtures.Path(ShotMarkerFixtures.Tar), new List<string>());
    static IReadOnlyList<SmString> Csv() => ShotMarkerImport.Read(ShotMarkerFixtures.Path(ShotMarkerFixtures.Csv), new List<string>());

    // the picture as the app renders it, without drawing it: the layout is the renderer's
    static RenderedTarget Picture(SmString s, TargetFace face)
    {
        var p = TargetLayout.Projection(s, face, RenderOptions.ForGrt);
        return new RenderedTarget([1, 2, 3], p.PixelWidth, p.PixelHeight, p);
    }

    static ShotGroupSheet Sheet(SmString s, double loadBulletMm = 0)
    {
        var face = ShotMarkerImport.Face(s);
        return ShotMarkerImport.Sheet(s, face, Picture(s, face), loadBulletMm)!;
    }

    [Fact]
    public void BothExports_Read_FromAFile_AndFromItsBytes()
    {
        Assert.Equal(3, Tar().Count);
        Assert.NotEmpty(Csv());
        var log = new List<string>();
        var fromBytes = ShotMarkerImport.Read(ShotMarkerFixtures.Tar, File.ReadAllBytes(ShotMarkerFixtures.Path(ShotMarkerFixtures.Tar)), log);
        Assert.Equal(Tar().Select(s => s.Name), fromBytes.Select(s => s.Name));
        Assert.Equal(Csv().Select(s => s.Name),
            ShotMarkerImport.Read(ShotMarkerFixtures.Csv, File.ReadAllBytes(ShotMarkerFixtures.Path(ShotMarkerFixtures.Csv)), log).Select(s => s.Name));
    }

    [Fact]
    public void AFileOfNeitherKind_ReadsNothing_AndSaysWhy()
    {
        var log = new List<string>();
        Assert.Empty(ShotMarkerImport.Read("notes.txt", "hello"u8.ToArray(), log));
        Assert.NotEmpty(log);
    }

    [Fact]
    public void CsvVelocities_InFps_BecomeMetresPerSecond_WithTheShotsTimeAndTemperature()
    {
        var s = Csv().First(x => x.Shots.Any(sh => sh.Time == "1:55.37 pm"));
        var charge = ShotMarkerImport.Charge(s)!;
        Assert.Equal("ShotMarker", (string?)charge.Attribute("source"));
        Assert.Equal(s.Name, Uri.UnescapeDataString((string)charge.Attribute("name")!));
        var shot = Shots(charge).Single(x => x.Note == "1:55.37 pm, 28 °C");
        Assert.Equal(1891 * 0.3048, shot.V, 6);
        // numbered within the string, its sighter first, as ShotMarker's own list shows it
        Assert.Equal($"Shot #{s.Shots.Single(sh => sh.Time == "1:55.37 pm").Number}", shot.Name);
    }

    static List<(string Name, double V, string Note)> Shots(XElement charge) =>
        [.. charge.Elements("shot").Select(e => (Uri.UnescapeDataString((string)e.Attribute("name")!),
            double.Parse((string)e.Attribute("velocity")!, System.Globalization.CultureInfo.InvariantCulture), Uri.UnescapeDataString((string)e.Attribute("note")!)))];

    [Fact]
    public void TheMeasurementTab_HoldsTheShotsThatCount_NamedAsTheOtherImports()
    {
        foreach (var s in Tar())
        {
            var charge = ShotMarkerImport.Charge(s)!;
            var tab = ShotMarkerImport.MeasurementTab(s, charge);
            Assert.Equal(ShotMarkerImport.Title(s), Uri.UnescapeDataString((string)tab.Attribute("title")!));
            Assert.Single(tab.Elements("charge"));
            var counted = s.Shots.Where(sh => !sh.IsFlyer && sh.VelocityMps is > 0).ToList();
            Assert.NotEmpty(counted);
            var shots = Shots(tab.Element("charge")!);
            Assert.Equal(counted.Select(sh => $"Shot #{sh.Number}"), shots.Select(x => x.Name));
            Assert.All(counted.Zip(shots), p => Assert.Equal(p.First.VelocityMps!.Value, p.Second.V, 6));
            Assert.True(s.Shots.Count(sh => sh.IsSighter) > 0, "the fixture's strings start with sighters");
        }
    }

    [Fact]
    public void AStringWithNoVelocityThatCounts_HasNoCharge()
    {
        var s = new SmString("s", "empty", DateTimeOffset.UnixEpoch, "GENERIC", 100, "m", 1000, 1000, null, null,
            [new SmShot(1, 0, 0, 800, "10", null, IsSighter: true, IsInvalid: false, InSelectedGroup: null)], null);
        Assert.Null(ShotMarkerImport.Charge(s));
    }

    [Fact]
    public void TheSheet_HasTheImpacts_WithoutSighters_DeviceExclusionsAsFlyers_AndScores()
    {
        foreach (var s in Tar())
        {
            var sheet = Sheet(s);
            var g = Assert.Single(sheet.Groups);
            var imported = s.Shots.Where(sh => sh.IsImported).ToList();
            Assert.Equal(imported.Count, g.Points.Count);
            Assert.DoesNotContain(s.Shots, sh => sh.IsSighter && sh.IsImported);
            Assert.Equal(imported.Select(sh => sh.IsFlyer), g.Points.Select(p => p.Flyer));
            Assert.All(g.Points, p => Assert.InRange(p.X, 0, 1));
            Assert.All(g.Points, p => Assert.InRange(p.Y, 0, 1));
            Assert.All(g.Points, p => Assert.Contains(p.Score, new[] { "", "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "10X" }));
            Assert.False(sheet.ShowQuickHelp);
            Assert.Equal("png", sheet.Picture!.Type);
        }
    }

    [Fact]
    public void TheSheetsScale_GivesTheGroupInMillimetres_AsShotMarkerMeasuredIt()
    {
        foreach (var s in Tar())
        {
            var sheet = Sheet(s);
            var st = ShotGroupStats.Of(sheet, sheet.Groups[0]);
            var hits = s.Shots.Where(sh => sh.IsImported && !sh.IsFlyer).ToList();
            if (hits.Count < 2) continue;
            var es = hits.SelectMany(a => hits, (a, b) => Math.Sqrt((a.XMm - b.XMm) * (a.XMm - b.XMm) + (a.YMm - b.YMm) * (a.YMm - b.YMm))).Max();
            Assert.NotNull(st);
            Assert.Equal(es, st!.EsMm, 0.05 * es / 100 + 0.5);
        }
    }

    [Fact]
    public void DistanceInYards_AndTheBulletInMm()
    {
        var s = Tar()[0];
        var sheet = Sheet(s, loadBulletMm: 6.7);
        Assert.Equal(s.DistanceMetres, sheet.ShootDistanceM, 9);
        Assert.Equal(1000 * 0.9144, s.DistanceMetres, 6);
        Assert.Equal(s.BulletDiameterMm is > 0 and var b ? b : 6.7, sheet.PointSize, 9);
        var noBullet = s with { BulletDiameterMm = null };
        Assert.Equal(6.7, Sheet(noBullet, 6.7).PointSize, 9);
        Assert.Equal(ShotMarkerImport.DefaultBulletMm, Sheet(noBullet).PointSize, 9);
    }

    [Fact]
    public void TheNote_HasShotMarkersOwnFigures()
    {
        var s = new SmString("s", "M1", new DateTimeOffset(2026, 9, 21, 13, 5, 0, TimeSpan.Zero), "GENERIC", 600, "yd", 1000, 1000, 7.8, "98-3X",
            [new SmShot(1, 0, 0, 800, "X", null, true, false, null), new SmShot(2, 10, 10, 801, "10", null, false, false, null),
             new SmShot(3, double.NaN, double.NaN, 802, null, null, false, true, null)],
            new SmGroupStats(12.34, 45.6, 40.1, 801.25, 1.44, 3.0));
        var note = ShotMarkerImport.NoteText(s);
        Assert.Equal("""
            ShotMarker M1
            2026-09-21 13:05, 600 yd, GENERIC
            Score 98-3X
            Sighters (left out): 1
            No position (left out): 3
            Mean radius 12.3 mm
            Group size 45.6 mm
            CTC 40.1 mm
            Velocity avg 801.3, SD 1.4, ES 3.0 m/s
            """.ReplaceLineEndings("\n"), note);
        Assert.Equal(note, Sheet(s).Groups[0].Notes.Single().Text);
    }

    [Fact]
    public void NaNCoordinates_AreNotPlotted_ButTheirVelocityCounts()
    {
        var s = new SmString("s", "nan", DateTimeOffset.UnixEpoch, "GENERIC", 100, "m", 1000, 1000, null, null,
            [new SmShot(1, double.NaN, 5, 800, "9", null, false, false, null), new SmShot(2, 3, 4, 801, "10", null, false, false, null)], null);
        Assert.Single(Sheet(s).Groups[0].Points);
        Assert.Equal(2, ShotMarkerImport.VelocityShots(s).Count);
    }

    [Fact]
    public void OnlySighters_NoSheet()
    {
        var s = new SmString("s", "sighters", DateTimeOffset.UnixEpoch, "GENERIC", 100, "m", 1000, 1000, null, null,
            [new SmShot(1, 1, 1, 800, "9", null, true, false, null)], null);
        var face = ShotMarkerImport.Face(s);
        Assert.Null(ShotMarkerImport.Sheet(s, face, Picture(s, face)));
    }

    [Theory]
    [InlineData("X", 10, "10X")]
    [InlineData("x", 10, "10X")]
    [InlineData("X", 5, "5")]
    [InlineData("10", 10, "10")]
    [InlineData("5V", 5, "5")]
    [InlineData("V", 5, "5")]
    [InlineData("M", 10, "0")]
    [InlineData("miss", 10, "0")]
    [InlineData("", 10, "")]
    [InlineData(null, 10, "")]
    [InlineData("11", 10, "")]
    [InlineData("?", 10, "")]
    public void Scores_AsTheShotGroupHasThem(string? score, int top, string expected) =>
        Assert.Equal(expected, ShotMarkerImport.Score(score, top));

    [Fact]
    public void TheTab_RoundTrips_ThroughTheShotGroupFile()
    {
        var s = Tar()[0];
        var face = ShotMarkerImport.Face(s);
        var tab = ShotMarkerImport.ShotGroupTab(s, face, Picture(s, face))!;
        var back = ShotGroupFile.Sheet(XElement.Parse(tab.ToString()));
        var sheet = Sheet(s);
        Assert.Equal(sheet.Groups[0].Points.Select(p => (p.Flyer, p.Score)), back.Groups[0].Points.Select(p => (p.Flyer, p.Score)));
        Assert.All(sheet.Groups[0].Points.Zip(back.Groups[0].Points), p =>
        {
            Assert.Equal(p.First.X, p.Second.X, 12);
            Assert.Equal(p.First.Y, p.Second.Y, 12);
        });
        Assert.Equal(sheet.Groups[0].Notes.Single().Text, back.Groups[0].Notes.Single().Text);
        Assert.Equal(sheet.RefDistanceMm, back.RefDistanceMm, 6);
        Assert.Equal(sheet.PointSize, back.PointSize, 6);
        Assert.Equal(sheet.ShootDistanceM, back.ShootDistanceM, 6);
    }

    [Fact]
    public void TheMeasurementImportDevice_ReadsTheStringsAsCharges()
    {
        var charges = MeasurementImport.ReadFile(ImportDevice.ShotMarker, ShotMarkerFixtures.Path(ShotMarkerFixtures.Tar)).Charges;
        Assert.Equal(Tar().Count(s => ShotMarkerImport.Charge(s) != null), charges.Count);
    }

    [Fact]
    public void FiringPoints_TheDevicesSelection_ElseTheFirst_TicksItsStringsAndThoseOfNoPoint()
    {
        SmString S(string name, string? point, bool selected = false) =>
            new("id" + name, name, DateTimeOffset.UnixEpoch, "GENERIC", 100, "m", 1000, 1000, null, null, [], null, point, selected);
        var strings = new[] { S("a", "L"), S("b", "R"), S("c", null), S("d", "M", selected: true) };
        Assert.Equal(["R", "M", "L"], ShotMarkerImport.FiringPoints(strings));
        Assert.Equal("M", ShotMarkerImport.DefaultFiringPoint(strings));
        Assert.Equal("R", ShotMarkerImport.DefaultFiringPoint(strings[..3]));
        Assert.Null(ShotMarkerImport.DefaultFiringPoint([S("x", null)]));
        Assert.Equal([false, false, true, true], strings.Select(s => ShotMarkerImport.Ticked(s, "M")));
    }
}
