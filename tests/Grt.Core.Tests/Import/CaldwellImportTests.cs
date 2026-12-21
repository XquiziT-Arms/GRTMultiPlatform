// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Import;
using TestSupport;
using Xunit;
using static Grt.Core.Tests.Import.ImportXml;

namespace Grt.Core.Tests.Import;

public class CaldwellImportTests
{
    static IReadOnlyList<System.Xml.Linq.XElement> Read(string text) => CaldwellImport.Read(text, "caldwell.csv").Charges;

    [Fact]
    public void Fixture_TwoSeries_InMs()
    {
        var charges = Read(ImportFixtures.Caldwell);
        Assert.Equal(["Caldwell 1", "Caldwell 2"], charges.Select(c => Attr(c, "name")));
        Assert.All(charges, c =>
        {
            Assert.Equal("Caldwell \"caldwell.csv\"", Attr(c, "note"));
            Assert.Equal("Caldwell", Attr(c, "source"));
            Assert.Equal("true", Attr(c, "expanded"));   // Imports show shots and summary
            Assert.Equal("0", Attr(c, "value"));
        });
        Near([838.29144, 841.5528], Velocities(charges[0]));   // 95 ft/s and the row after AVG skipped
        Near([840.2], Velocities(charges[1]));
        Assert.All(Shots(charges[0]), s => Assert.Equal(("", "0"), (Attr(s, "name"), Attr(s, "pressure"))));
    }

    [Theory]
    [InlineData("FPS", 838.29144)]
    [InlineData("ft/s", 838.29144)]
    [InlineData("mps", 2750.3)]
    [InlineData("M/S", 2750.3)]
    public void Units(string unit, double ms)
    {
        var charges = Read($"\"#\",\"{unit}\",\"Time\"\n\"1\",\"2750.3\",\"\"");
        Near([ms], Velocities(Assert.Single(charges)));
    }

    [Fact]
    public void UnknownUnit_NoSeries()
    {
        Assert.Empty(Read("\"#\",\"km/h\",\"Time\"\n\"1\",\"2750.3\",\"\""));
    }

    [Fact]
    public void BadRowsAndShortRows_Skipped()
    {
        var charges = Read("\"#\",\"FPS\",\"Time\"\n\"x\",\"2750.3\",\"\"\n\"2\",\"abc\",\"\"\n\"3\",\"2700\"\n\"4\",\"2700\",\"\"");
        Near([822.96], Velocities(Assert.Single(charges)));
    }

    [Fact]
    public void Bom_BeforeTheFirstHeader_StillImports()
    {
        var charges = Read("﻿\"#\",\"FPS\",\"Time\"\n\"1\",\"2750.3\",\"\"");
        Near([838.29144], Velocities(Assert.Single(charges)));
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void AnyLineEnd(string end)
    {
        var charges = Read(ImportFixtures.Caldwell.ReplaceLineEndings(end));
        Assert.Equal([2, 1], charges.Select(c => Shots(c).Count));
    }

    [Fact]
    public void NothingImportable_Empty()
    {
        Assert.Empty(Read("a,b,c\n1,2,3\n"));
    }
}
