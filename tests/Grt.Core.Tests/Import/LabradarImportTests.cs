// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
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
}
