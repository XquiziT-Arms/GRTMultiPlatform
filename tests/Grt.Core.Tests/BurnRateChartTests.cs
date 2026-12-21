// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's Extras ▸ Propellant burn rate chart: the factors, the rows and columns
/// of the table, its sorts and its row colours.</summary>
public sealed class BurnRateChartTests
{
    readonly ITestOutputHelper _out;
    public BurnRateChartTests(ITestOutputHelper output) => _out = output;

    static BurnRatePropellant P(string maker, string name, double br, double bp, double brp, string lot = "L") =>
        new(maker, name, lot, br, bp, brp);

    static Func<string, string?> Cols(params (string Name, string Value)[] cols)
    {
        var d = cols.ToDictionary(c => c.Name, c => c.Value, StringComparer.OrdinalIgnoreCase);
        return n => d.TryGetValue(n, out var v) ? v : null;
    }

    // Hodgdon Clays, the worked example (a DB row): Br 1.8346, Bp 1.9485, Brp 1.8924.
    static readonly (string, string)[] Clays =
    [
        ("mname", "Hodgdon"), ("pname", "Clays"), ("lotid", "20240830"), ("Ba", "6.56"), ("Qex", "4250"), ("k", "1.2165"),
        ("a0", "1.67"), ("z1", "0.11"), ("mode", ""),
    ];

    // ---- factors ---------------------------------------------------------------------------------------------

    [Fact]
    public void Factors_Clays_AsGrtStoresThem()
    {
        Assert.Equal(1.8346, BurnRateChart.Brisance(1.2165, 4250, 6.56));
        Assert.Equal(1.9485, BurnRateChart.Progressivity(1.2165, 4250, 6.56, 1.67, 0.11));
        Assert.Equal(1.8924, BurnRateChart.Combined(1.8346, 1.9485));
    }

    [Fact]
    public void Phi_IsOneWithoutA0_ElseThePower()
    {
        Assert.Equal(1, BurnRateChart.Phi(0, 0.5));
        Assert.Equal(Math.Pow(1 + 1.67 * 0.11, 0.3571), BurnRateChart.Phi(1.67, 0.11), 12);
    }

    [Fact]
    public void Factors_RoundToFourDecimals_HalfAwayFromZero()
    {
        // sqrt(2 * 0.125 * (1 * 1)^2) / 10000 = 0.5 / 10000 = 0.00005 → 0.0001
        Assert.Equal(0.0001, BurnRateChart.Brisance(1.125, 1, 1));
        Assert.Equal(0.0001, BurnRateChart.Combined(0.00005, 0.00005));
    }

    // ---- propellants from columns ----------------------------------------------------------------------------

    [Fact]
    public void FromColumns_StoredFactorsWin()
    {
        var p = BurnRateChart.FromColumns(Cols([.. Clays, ("Br", "1"), ("Bp", "2"), ("Brp", "3")]))!;
        Assert.Equal(("Hodgdon", "Clays", "20240830"), (p.Maker, p.Name, p.LotId));
        Assert.Equal((1.0, 2.0, 3.0), (p.Br, p.Bp, p.Brp));
    }

    [Fact]
    public void FromColumns_MissingFactors_FromTheFormulas()
    {
        var p = BurnRateChart.FromColumns(Cols([.. Clays, ("Br", ""), ("Bp", " ")]))!;   // Brp missing altogether
        Assert.Equal((1.8346, 1.9485, 1.8924), (p.Br, p.Bp, p.Brp));
    }

    [Fact]
    public void FromColumns_Hidden_IsLeftOut()
    {
        Assert.Null(BurnRateChart.FromColumns(Cols([.. Clays.Where(c => c.Item1 != "mode"), ("mode", "hidden")])));
        Assert.NotNull(BurnRateChart.FromColumns(Cols([.. Clays.Where(c => c.Item1 != "mode"), ("mode", "userfile")])));
    }

    [Fact]
    public void FromColumns_NoParameters_ZeroNotNaN()
    {
        var p = BurnRateChart.FromColumns(Cols(("mname", "X"), ("pname", "Y")))!;
        Assert.Equal((0.0, 0.0, 0.0), (p.Br, p.Bp, p.Brp));
        var bad = BurnRateChart.FromColumns(Cols(("mname", "X"), ("k", "0.5"), ("Qex", "4000"), ("Ba", "1")))!;   // k < 1: sqrt(-)
        Assert.Equal((0.0, 0.0, 0.0), (bad.Br, bad.Bp, bad.Brp));
    }

    // ---- columns ---------------------------------------------------------------------------------------------

    /// <summary>GRT's screenshot (burnratiochart.png) has its nine makers Z → A, case-insensitive (RWS-Rottweil before
    /// ReloadSwiss); makers differing only in case are one column.</summary>
    [Fact]
    public void Makers_ZToA_IgnoringCase_OneColumnPerMaker()
    {
        var makers = BurnRateChart.Makers(
        [
            P("Accurate", "a", 1, 1, 1), P("ReloadSwiss", "b", 1, 1, 1), P("RWS-Rottweil", "c", 1, 1, 1),
            P("Vihtavuori", "d", 1, 1, 1), P("Hodgdon", "e", 1, 1, 1), P("hodgdon", "f", 1, 1, 1), P("SNPE-Vectan", "g", 1, 1, 1),
        ]);
        Assert.Equal(["Vihtavuori", "SNPE-Vectan", "RWS-Rottweil", "ReloadSwiss", "Hodgdon", "Accurate"], makers);
    }

    // ---- rows ------------------------------------------------------------------------------------------------

    static readonly BurnRatePropellant[] Three =
    [
        P("A", "a1", br: 0.5, bp: 1.2, brp: 0.9),
        P("B", "b1", br: 0.9, bp: 0.4, brp: 1.1),
        P("C", "c1", br: 0.7, bp: 0.8, brp: 1.0),
    ];

    [Theory]
    [InlineData(BurnRateSort.Combined, "Brp", "b1 c1 a1", "1.1000 1.0000 0.9000")]
    [InlineData(BurnRateSort.Progressivity, "Bp", "a1 c1 b1", "1.2000 0.8000 0.4000")]
    [InlineData(BurnRateSort.Brisance, "Br", "b1 c1 a1", "0.9000 0.7000 0.5000")]
    public void Build_SortsByTheChosenFactor_HighestFirst(BurnRateSort sort, string header, string names, string values)
    {
        var t = BurnRateChart.Build(Three, sort);
        Assert.Equal(header, t.Header);
        Assert.Equal(["C", "B", "A"], t.Makers);
        Assert.Equal(names, string.Join(" ", t.Rows.Select(r => r.Cells.OfType<BurnRateCell>().Single().Name)));
        Assert.Equal(values, string.Join(" ", t.Rows.Select(r => r.Value)));
    }

    [Fact]
    public void Build_CellInItsMakersColumn_LotInBrackets()
    {
        var t = BurnRateChart.Build([P("A", "N 110", 1, 1, 1, lot: "2019-08")], BurnRateSort.Combined);
        var cell = Assert.Single(Assert.Single(t.Rows).Cells);
        Assert.Equal(("N 110", "[2019-08]"), (cell!.Name, cell.Lot));
    }

    /// <summary>GRT's packing: the next propellant shares the row when its maker differs from the previous one's and
    /// its value is the same to three decimals; the row shows the first one's value to four.</summary>
    [Fact]
    public void Build_SameValueToThreeDecimals_OtherMaker_SharesTheRow()
    {
        var t = BurnRateChart.Build(
        [
            P("A", "a1", 0, 0, 1.50004), P("B", "b1", 0, 0, 1.4996), P("C", "c1", 0, 0, 1.4994),
        ], BurnRateSort.Combined);
        Assert.Equal(2, t.Rows.Count);
        Assert.Equal("1.5000", t.Rows[0].Value);
        Assert.Equal(["", "b1", "a1"], t.Rows[0].Cells.Select(c => c?.Name ?? ""));   // columns C, B, A
        Assert.Equal("1.4994", t.Rows[1].Value);
        Assert.Equal(["c1", "", ""], t.Rows[1].Cells.Select(c => c?.Name ?? ""));
    }

    [Fact]
    public void Build_SameValue_SameMaker_GetsItsOwnRow()
    {
        var t = BurnRateChart.Build([P("A", "a1", 0, 0, 1.2), P("A", "a2", 0, 0, 1.2)], BurnRateSort.Combined);
        Assert.Equal(["a1", "a2"], t.Rows.Select(r => r.Cells[0]!.Name));
    }

    /// <summary>A, B, A with one value: the second A differs from B but A's cell on the row is taken, so it opens a
    /// new row rather than overwrite (GRT's behaviour there is unknown).</summary>
    [Fact]
    public void Build_SameValue_TakenCell_OpensANewRow()
    {
        var t = BurnRateChart.Build([P("A", "a1", 0, 0, 1.2), P("B", "b1", 0, 0, 1.2), P("A", "a2", 0, 0, 1.2)],
            BurnRateSort.Combined);
        Assert.Equal(2, t.Rows.Count);
        Assert.Equal(["b1", "a1"], t.Rows[0].Cells.Select(c => c!.Name));
        Assert.Equal("a2", t.Rows[1].Cells[1]!.Name);
    }

    [Fact]
    public void Build_EqualValues_KeepTheGivenOrder()
    {
        var t = BurnRateChart.Build([P("A", "x", 0, 0, 1), P("A", "y", 0, 0, 1), P("A", "z", 0, 0, 1)], BurnRateSort.Combined);
        Assert.Equal("x y z", string.Join(" ", t.Rows.Select(r => r.Cells[0]!.Name)));
    }

    [Fact]
    public void Build_Empty_NoRowsNoColumns()
    {
        var t = BurnRateChart.Build([], BurnRateSort.Brisance);
        Assert.Empty(t.Rows);
        Assert.Empty(t.Makers);
        Assert.Equal("Br", t.Header);
    }

    // ---- row colours -----------------------------------------------------------------------------------------

    /// <summary>Rows rounded up to even; the first half fast → mid, the second mid → slow.</summary>
    [Fact]
    public void Shades_FastMidSlow_OverTwoHalves()
    {
        var s = BurnRateChart.Shades(6, "#ff0000", "#ffff00", "#00ff00");
        Assert.Equal(["#ff0000", "#ff8000", "#ffff00", "#ffff00", "#80ff00", "#00ff00"], s);
    }

    [Fact]
    public void Shades_OddCount_RoundedUpToEven()
    {
        // 5 → 6 rows of colour; the sixth is not shown, so the last row is not quite "slow".
        var s = BurnRateChart.Shades(5, "#ff0000", "#ffff00", "#00ff00");
        Assert.Equal(["#ff0000", "#ff8000", "#ffff00", "#ffff00", "#80ff00"], s);
        Assert.Equal(["#683434"], BurnRateChart.Shades(1, "#683434", "#767636", "#387238"));
        Assert.Empty(BurnRateChart.Shades(0, "#683434", "#767636", "#387238"));
    }

    // ---- the real DB -----------------------------------------------------------------------------------------

    static string RealDbPath => Path.Combine(Repo.Root, "GordonsReloadingTool.db");

    [Fact]
    public void Real_EveryShownPropellant_StoredFactors_FastestOnTop()
    {
        if (!File.Exists(RealDbPath) || !Grt.DbCodec.GrtKey.HasGrtPassphrase) { _out.WriteLine($"skipped: {RealDbPath} not present"); return; }
        using var db = ReloadingDb.Open(RealDbPath);
        var tmp = Directory.CreateTempSubdirectory("grtuser-").FullName;
        try
        {
            var props = BurnRateChart.Load(db, new UserDb(tmp));
            Assert.Equal(231, props.Count);   // not hidden, not deleted, not GRT's cached user-file copies
            var t = BurnRateChart.Build(props, BurnRateSort.Combined);
            Assert.Equal(18, t.Makers.Count);
            Assert.Equal("Winchester", t.Makers[0]);
            // GRT's own query (mode <> 'hidden') also lists its 5 cached user-file copies, Clays (1.8924) among them;
            // ours leaves them out as every list does, the user's propellants coming from their own file.
            Assert.DoesNotContain(props, p => p.Name == "Clays");
            Assert.Equal("1.7268", t.Rows[0].Value);
            Assert.Equal(231, t.Rows.Sum(r => r.Cells.Count(c => c != null)));
            Assert.All(t.Rows, r => Assert.Equal(18, r.Cells.Count));
        }
        finally { Directory.Delete(tmp, recursive: true); }
    }

    [Fact]
    public void Load_AddsTheUsersOwnPropellants_ButNotHiddenOnes()
    {
        var tmp = Directory.CreateTempSubdirectory("grtuser-").FullName;
        try
        {
            var user = new UserDb(tmp);
            user.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "P1")
                .With("Ba", "6.56").With("Qex", "4250").With("k", "1.2165").With("a0", "1.67").With("z1", "0.11"));
            var hidden = user.Add("propellant", DbEntry.Blank("propellant").With("mname", "Mine").With("pname", "P2"));
            user.Update("propellant", hidden, hidden.With("mode", "hidden"));
            using var noDb = ReloadingDb.Open(Path.Combine(tmp, "none.db"));
            var p = Assert.Single(BurnRateChart.Load(noDb, user));
            Assert.Equal(("Mine", "P1", 1.8924), (p.Maker, p.Name, p.Brp));
        }
        finally { Directory.Delete(tmp, recursive: true); }
    }
}
