// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Import;
using TestSupport;
using Xunit;
using static Grt.Core.Tests.Import.ImportXml;

namespace Grt.Core.Tests.Import;

/// <summary>PressureTrace II .ptc: one group per file, as GRT imports it.</summary>
public class PressureTraceImportTests
{
    const double Fps = 0.3048;
    const double BarPerPsi = 0.06894757293168361;

    const string Ptc = ImportFixtures.PressureTrace;

    static System.Xml.Linq.XElement Read(string text, string name = "30-06 HXP77 M2 Ball.ptc") =>
        Assert.Single(PressureTraceImport.Read(text, name).Charges);

    [Fact]
    public void OneGroup_NamedAfterTheBulletWeight_NoteWithFileAndBarrel()
    {
        var charge = Read(Ptc);
        Assert.Equal(("150.00 grain", "PressureTrace", "PressureTrace II \"30-06 HXP77 M2 Ball.ptc\" Rem 03A4 30-06 24 inch"),
            (Attr(charge, "name"), Attr(charge, "source"), Attr(charge, "note")));
    }

    [Fact]
    public void Shots_VelocityFromFps_PressureFromPsi_NotesIgnored()
    {
        var charge = Read(Ptc);
        Near([2733 * Fps, 2719 * Fps], Velocities(charge));
        Near([46929.25 * BarPerPsi, 46319.86 * BarPerPsi], Shots(charge).Select(s => Num(s, "pressure")).ToArray());
    }

    [Fact]
    public void NoBarrel_NoteEndsAtTheFileName()
    {
        var charge = Read(Ptc.Replace("Barrel = Rem 03A4 30-06 24 inch\r\n", ""));
        Assert.Equal("PressureTrace II \"30-06 HXP77 M2 Ball.ptc\"", Attr(charge, "note"));
    }

    [Fact]
    public void NoBulletWeight_NamedAfterTheFile()
    {
        var charge = Read(Ptc.Replace("Bullet Weight = 150\r\n", ""));
        Assert.Equal("30-06 HXP77 M2 Ball", Attr(charge, "name"));
    }

    [Fact]
    public void MissingOrBadNumbers_ShotKeptAsZero()
    {
        var charge = Read(Ptc.Replace("Muzzle Velocity = 2733", "Muzzle Velocity = ?").Replace("Peak Pressure = 46319.86\r\n", ""));
        Near([0, 2719 * Fps], Velocities(charge));
        Assert.Equal(0, Num(Shots(charge)[1], "pressure"));
    }

    [Fact]
    public void NoShots_NothingImported()
    {
        Assert.Empty(PressureTraceImport.Read("5.0\r\nBarrel = x\r\n", "a.ptc").Charges);
        Assert.Empty(PressureTraceImport.Read("", "a.ptc").Charges);
    }
    [Fact]
    public void KeysWithoutSpacesAroundTheEquals_AreRead()
    {
        var charge = Read("Shot Number=1\nMuzzle Velocity=2733\nPeak Pressure=46929", "a.ptc");
        Near([2733 * Fps], Velocities(charge));
        Assert.Equal(833.0, Velocities(charge)[0], 1);
    }
}
