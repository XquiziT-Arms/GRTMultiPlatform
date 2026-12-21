// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

public sealed class LeakageGroupTests
{
    [Theory]
    [InlineData(Leak.Gap, 0.040, 0.00015, 0)]
    [InlineData(Leak.HoleRound, 0.3, 0.002, 0)]
    [InlineData(Leak.HoleSquare, 0.3, 0.002, 0.003)]
    [InlineData(Leak.Slot, 0.3, 0.005, 0.001)]
    public void WriteThenRead_SameLeak(int type, double pos, double width, double height)
    {
        var l = new Leak { Type = type, Name = "A", Descr = "port", Position = pos, Width = width, Height = height };
        var back = Assert.Single(LeakageGroup.Read(LeakageGroup.Write([l])));
        Assert.Equal((type, "A", "port"), (back.Type, back.Name, back.Descr));
        Assert.Equal(pos, back.Position, 12);
        Assert.Equal(width, back.Width, 12);
        Assert.Equal(height, back.Height, 12);
    }

    [Fact]
    public void Write_GrtsLayout()
    {
        var x = LeakageGroup.Write([new Leak { Type = Leak.Gap, Name = "A", Position = 0.040, Width = 0.00015 }]);
        Assert.Equal("leakagegroup", x.Name.LocalName);
        var vars = x.Element("leakage")!.Elements("var").ToList();
        Assert.Equal(["type", "name", "descr", "position", "width", "height"], vars.Select(v => (string?)v.Attribute("name")));
        Assert.Equal(["0", "A", "", "40", "0.15", "0"], vars.Select(v => (string?)v.Attribute("value")));
        Assert.Equal(["", "", "", "mm", "mm", "mm"], vars.Select(v => (string?)v.Attribute("unit")));
        Assert.Equal(["number", "string", "string", "decimal", "decimal", "decimal"], vars.Select(v => (string?)v.Attribute("type")));
        Assert.All(vars, v => Assert.Equal("", (string?)v.Attribute("descr")));
    }

    [Fact]
    public void Read_JunkIsZero()
    {
        var g = XElement.Parse("""<leakagegroup><leakage><var name="width" value="x1" /></leakage></leakagegroup>""");
        Assert.Equal(0, Assert.Single(LeakageGroup.Read(g)).Width);
    }
}
