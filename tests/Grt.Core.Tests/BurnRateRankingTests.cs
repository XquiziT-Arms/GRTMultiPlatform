// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>The burn rate chart's ranked list: places, positions, the search, a load's powder and the differences.</summary>
public sealed class BurnRateRankingTests
{
    static PowderRow P(string maker, string name, double v, string lot = "L") => new(new(maker, name, lot, v, v, v), false, _ => "");

    [Fact]
    public void Rank_FastestFirst_EqualValuesShareThePlace()
    {
        var r = BurnRateRanking.Rank([P("A", "slow", 0.1), P("A", "x", 1), P("B", "y", 1), P("A", "fast", 10)], BurnRateSort.Combined);
        Assert.Equal(["1 fast", "2 x", "2 y", "4 slow"], r.Select(l => $"{l.Place} {l.Powder.Info.Name}"));
    }

    /// <summary>Logarithmic: 1 is halfway between 0.1 and 10.</summary>
    [Fact]
    public void Rank_PositionsOnALogarithmicScale()
    {
        var r = BurnRateRanking.Rank([P("A", "a", 10), P("A", "b", 1), P("A", "c", 0.1), P("A", "none", 0)], BurnRateSort.Combined);
        Assert.Equal([1, 0.5, 0, 0], r.Select(l => Math.Round(l.Position, 9)));
        Assert.Equal(1, Assert.Single(BurnRateRanking.Rank([P("A", "a", 2)], BurnRateSort.Combined)).Position);
        Assert.Equal(0, Assert.Single(BurnRateRanking.Rank([P("A", "a", 0)], BurnRateSort.Combined)).Position);
        Assert.Empty(BurnRateRanking.Rank([], BurnRateSort.Combined));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("  ", true)]
    [InlineData("hodg", true)]
    [InlineData("4350 HODGDON", true)]
    [InlineData("2020-08", true)]
    [InlineData("hodgdon varget", false)]
    public void Matches_EveryWord_InMakerNameOrLot(string search, bool found) =>
        Assert.Equal(found, BurnRateRanking.Matches(new("Hodgdon", "H4350", "2020-08", 1, 1, 1), search));

    [Fact]
    public void Find_SameLotFirst_ElseTheName()
    {
        PowderRow[] all = [P("A", "x", 1, "1"), P("A", "x", 2, "2"), P("B", "x", 3, "3")];
        Assert.Same(all[1], BurnRateRanking.Find(all, new PowderName("a", "X"), " 2 "));
        Assert.Same(all[0], BurnRateRanking.Find(all, new PowderName("A", "x"), "9"));
        Assert.Null(BurnRateRanking.Find(all, new PowderName("C", "x"), "1"));
        Assert.Null(BurnRateRanking.Find(all, new PowderName("A", ""), "1"));
    }

    [Fact]
    public void Difference_InPercentOfTheReference()
    {
        Assert.Equal(10, BurnRateRanking.Difference(1.1, 1)!.Value, 9);
        Assert.Equal(-50, BurnRateRanking.Difference(1, 2)!.Value, 9);
        Assert.Null(BurnRateRanking.Difference(1, 0));
    }

    /// <summary>The list has the table's powders, in the table's order.</summary>
    [Fact]
    public void Real_SamePowdersAndOrderAsTheTable()
    {
        var path = Path.Combine(Repo.Root, "GordonsReloadingTool.db");
        if (!File.Exists(path) || !Grt.DbCodec.GrtKey.HasGrtPassphrase) return;
        using var db = ReloadingDb.Open(path);
        var props = BurnRateChart.Load(db, null);
        foreach (var sort in Enum.GetValues<BurnRateSort>())
            Assert.Equal(props.OrderByDescending(p => p.Value(sort)), BurnRateRanking.Rank(PowderSearch.Load(db, null), sort).Select(l => l.Powder.Info));
    }
}
