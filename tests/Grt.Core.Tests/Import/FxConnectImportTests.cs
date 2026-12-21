// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Import;
using TestSupport;
using Xunit;
using static Grt.Core.Tests.Import.ImportXml;

namespace Grt.Core.Tests.Import;

public class FxConnectImportTests
{
    const string Header = "date,time,string_id,string,gun,ammo,shot,fps,mps,joules,ftlbs,weight_gr,excluded,exclude_reason,tag,simulated,manual,notes";

    static IReadOnlyList<System.Xml.Linq.XElement> Read(string text, string name = "x.csv") => FxConnectImport.Read(text, name).Charges;

    [Fact]
    public void OneGroupPerString_InFileOrder_NamedAfterTheAmmo()
    {
        var charges = Read(ImportFixtures.FxConnect);
        Assert.Equal(["Federal 22LR 510", "Sellier & Bellot Subsonic HP"], charges.Select(c => Attr(c, "name")));
        Assert.All(charges, c => Assert.Equal(("FX Chronograph", "true"), (Attr(c, "source"), Attr(c, "expanded"))));
        Assert.Equal([3, 1], charges.Select(c => Shots(c).Count));
    }

    [Fact]
    public void Velocity_FromTheMpsColumn_ShotNamesFromTheShotColumn()
    {
        var charge = Read(ImportFixtures.FxConnect)[0];
        Near([383.16, 386.94, 379.48], Velocities(charge));
        Assert.Equal(["Shot #1", "Shot #2", "Shot #3"], Shots(charge).Select(s => Attr(s, "name")));
    }

    [Fact]
    public void ExcludedShot_KeptButLeftOutOfTheSummary()
    {
        var shots = Shots(Read(ImportFixtures.FxConnect)[0]);
        Assert.Equal([null, "true", null], shots.Select(s => (string?)s.Attribute("excludefromsummary")));
    }

    [Fact]
    public void ShotNotes_TimeTagReasonSimulatedManualAndNote()
    {
        var shots = Shots(Read(ImportFixtures.FxConnect)[0]);
        Assert.Equal(["18:14:49, cold, a, \"b\"", "18:15:06, excluded: flyer", "18:15:28, simulated, manual"],
            shots.Select(s => Attr(s, "note")));
    }

    [Fact]
    public void GroupNote_FileGunStringAndWeight()
    {
        var charges = Read(ImportFixtures.FxConnect, "fx 1.5 [a].csv");
        Assert.Equal("FX Chronograph \"fx 1.5 [a].csv\" – Bergara B14R – 2026-10-15 18:12 – 40.00 gr", Attr(charges[0], "note"));
    }

    [Fact]
    public void SameAmmoInTwoStrings_NamesCarryTheString()
    {
        var text = ImportFixtures.FxConnect.Replace("Sellier & Bellot Subsonic HP", "Federal 22LR 510");
        Assert.Equal(["Federal 22LR 510 2026-10-15 18:12", "Federal 22LR 510 2026-10-08 18:21"], Read(text).Select(c => Attr(c, "name")));
    }

    [Fact]
    public void NoAmmo_NamedAfterTheString_ThenTheFile()
    {
        Assert.Equal("2026-10-15 18:12", Attr(Assert.Single(Read(Header + "\n2026-10-15,18:14:49,1,2026-10-15 18:12,g,,1,1257.1,383.16,,,,no,,,no,no,")), "name"));
        Assert.Equal("fx", Attr(Assert.Single(Read(Header + "\n2026-10-15,18:14:49,1,,g,,1,1257.1,383.16,,,,no,,,no,no,", "fx.csv")), "name"));
    }

    [Fact]
    public void ColumnsFoundByName_FpsOnlyIsConverted()
    {
        const string text = "shot,ammo,string_id,fps\r\n1,A,s1,1000\r\n2,A,s1,1100\r\n";
        Near([1000 * 0.3048, 1100 * 0.3048], Velocities(Assert.Single(Read(text))));
    }

    [Fact]
    public void SemicolonFile_TakesCommaDecimals()
    {
        var text = "﻿string_id;shot;fps;mps;ammo\n1;1;1257,1;383,16;A\n";
        Near([383.16], Velocities(Assert.Single(Read(text))));
    }

    [Fact]
    public void RowsWithoutAVelocity_Skipped_NoShotsNoGroup()
    {
        Assert.Empty(Read(Header + "\n2026-10-15,18:14:49,1,s,g,A,1,,,,,,no,,,no,no,"));
        Assert.Empty(Read(Header));
        Assert.Empty(Read(""));
    }

    [Fact]
    public void Detect_TheHeaderOnly()
    {
        Assert.True(FxConnectImport.Detect(ImportFixtures.FxConnect));
        Assert.False(FxConnectImport.Detect(ImportFixtures.GarminXero));
        Assert.False(FxConnectImport.Detect(ImportFixtures.ProChrono));
        Assert.False(FxConnectImport.Detect("shot,ammo\n1,A"));
    }

    [Fact]
    public void OtherDevicesFiles_GiveNothing()
    {
        foreach (var text in new[] { ImportFixtures.GarminXero, ImportFixtures.ProChrono, ImportFixtures.Caldwell, ImportFixtures.MagnetoSpeed })
            Assert.Empty(Read(text));
    }
}
