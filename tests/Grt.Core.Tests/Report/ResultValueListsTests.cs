// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

public class ResultValueListsTests
{
    [Fact]
    public void Default_IsGrtsTwoColumns()
    {
        var cols = ResultValueLists.Columns(null);
        Assert.Equal(["MaxPressure", "MuzzlePressure", "MuzzleEnergy", "MuzzleVelocity", "MuzzleTime", "BulletLeadTime",
            "OptimalBarrelTime"], cols[0]);
        Assert.Equal(["OutflowVelocity", "MuzzleRPM", "RecoilEnergy", "Factors", "LoadRatio", "BurnRatio", "Efficiency"], cols[1]);
        Assert.Equal(2, cols.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \r\n \n")]
    public void Blank_IsDefault(string text) => Assert.Equal(ResultValueLists.Columns(null), ResultValueLists.Columns(text));

    [Fact]
    public void BlankLines_SplitColumns_NamesTrimmed_AnyLineEnd()
    {
        var cols = ResultValueLists.Columns("\n MaxPressure \r\nImpulse\r\r\n\n\nRecoilForce\rEfficiency\n\n");
        Assert.Equal(2, cols.Count);
        Assert.Equal(["MaxPressure", "Impulse"], cols[0]);
        Assert.Equal(["RecoilForce", "Efficiency"], cols[1]);
    }

    [Fact]
    public void Names_AreGrtsAddMenu()
    {
        Assert.Equal(21, ResultValueLists.Names.Count);
        Assert.Equal("BulletLeadTime", ResultValueLists.Names[0]);
        Assert.Equal("RecoilVelocity", ResultValueLists.Names[^1]);
    }

    [Fact]
    public void Uses_IsCaseInsensitive_WholeLine()
    {
        Assert.True(ResultValueLists.Uses("maxpressure\nImpulse", "MaxPressure"));
        Assert.False(ResultValueLists.Uses("ImpulseProjectile", "Impulse"));
        Assert.True(ResultValueLists.Uses("", "MaxPressure"));   // blank = the default lists
    }

    [Fact]
    public void Insert_AddsTheNameAsItsOwnLine()
    {
        Assert.Equal("MaxPressure\nImpulse", ResultValueLists.Insert("MaxPressure", 11, "Impulse"));
        Assert.Equal("Impulse\nMaxPressure", ResultValueLists.Insert("MaxPressure", 0, "Impulse"));
        Assert.Equal("A\nImpulse\nB", ResultValueLists.Insert("A\nB", 2, "Impulse"));
        Assert.Equal("Impulse", ResultValueLists.Insert("", 0, "Impulse"));
    }
}
