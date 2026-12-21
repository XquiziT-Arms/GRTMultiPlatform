// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public sealed class CaliberCheckTests
{
    static IReadOnlyList<CaliberIssue> Check(params (string Column, string Value)[] values)
    {
        var map = values.ToDictionary(v => v.Column, v => v.Value);
        return CaliberCheck.Check(c => map.GetValueOrDefault(c, ""));
    }

    static string[] Rows(IEnumerable<CaliberIssue> issues) => issues.Select(i => i.Column).Order().ToArray();

    // 8 x 70 Gordon from GRT's help screenshot: a sane caliber has no issue.
    static readonly (string, string)[] Gordon =
    [
        ("L1", "58.40"), ("L2", "60.89"), ("L3", "69.20"), ("L6", "93.50"), ("R", "1.52"), ("R1", "14.93"),
        ("E", "3.12"), ("E1", "13.24"), ("Emin", "0.90"), ("f", "0.50"), ("delta", "50.08"), ("beta", "45"),
        ("P1", "14.91"), ("P2", "14.41"), ("alpha", "90"), ("S", "73.89"), ("r2", "2.50"), ("H1", "9.08"), ("H2", "9.08"),
        ("G1", "8.22"), ("Pmax", "4200"), ("c_L1", "58.31"), ("c_L2", "60.77"), ("c_L3", "69.45"),
        ("c_R1", "15.03"), ("c_E", "3.12"), ("c_P1", "14.96"), ("c_P2", "14.46"), ("c_alpha", "90"), ("c_S", "73.83"),
        ("c_r1max", "3"), ("c_r2_", "3"), ("c_H1", "9.11"), ("c_H2", "9.10"), ("c_G", "6.08"), ("c_G1", "8.24"),
        ("c_alpha1", "90"), ("c_i_", "3"), ("c_h_", "0.41"), ("c_s_", "3.70"), ("c_F", "7.89"), ("c_Z", "8.20"),
        ("c_Q", "51.78"), ("c_b_", "3.5"), ("c_N", "5"), ("c_u_", "240"), ("c_Fe", "0.1"), ("sebert", "0.5"),
    ];

    static IReadOnlyList<CaliberIssue> GordonWith(params (string Column, string Value)[] changes) =>
        Check(Gordon.Where(g => changes.All(c => c.Column != g.Item1)).Concat(changes).ToArray());

    [Fact]
    public void SaneCaliber_NoIssues() => Assert.Empty(Check(Gordon));

    [Fact]
    public void Empty_NoIssues() => Assert.Empty(Check());

    [Theory]
    [InlineData("Pmax")]
    [InlineData("c_N")]
    [InlineData("V")]
    public void Negative_Invalid(string column)
    {
        var i = Assert.Single(GordonWith((column, "-1")));
        Assert.Equal((column, CaliberProblem.Invalid), (i.Column, i.Problem));
    }

    [Fact]
    public void NotANumber_Invalid()
    {
        var i = Assert.Single(GordonWith(("sebert", "abc")));
        Assert.Equal(("sebert", CaliberProblem.Invalid), (i.Column, i.Problem));
        Assert.Empty(GordonWith(("descr", "-1"), ("cipdate", "x")));   // text is not checked
    }

    [Fact]
    public void Lengths_MustIncrease_BothRowsMarked()
    {
        var issues = GordonWith(("L2", "70")).Where(i => i.Problem == CaliberProblem.Invalid).ToList();
        Assert.Equal(["L2", "L3"], Rows(issues));   // L2 > L3; L1 < L2 and L2 < L6 still hold
        Assert.All(issues, i => Assert.Equal("(L2 > L3)", i.Detail));
        Assert.DoesNotContain(GordonWith(("L2", "69.20")), i => i.Problem == CaliberProblem.Invalid);   // equal is allowed
        Assert.Empty(GordonWith(("L2", "0"), ("c_L2", "0")));   // a zero length is not ordered
    }

    [Fact]
    public void ChamberLengths_MustIncrease_SymbolWithoutPrefix()
    {
        var issues = GordonWith(("c_L1", "61"));
        Assert.Equal(["c_L1", "c_L2"], Rows(issues.Where(i => i.Problem == CaliberProblem.Invalid)));
        Assert.Contains(issues, i => i.Detail == "(L1 > L2)");
    }

    // GRT checks each row on its own (mCheckValue): only the row named in the case is marked, and the cartridge
    // messages carry no bracketed operands.
    [Theory]
    [InlineData("P1", "14.0", "P1 P2")]   // P1 < P2 is checked on both rows
    [InlineData("P2", "15", "P1 P2")]
    [InlineData("P2", "9.0", "P2")]       // P2 < H1 only on the P2 row
    public void CartridgeDiameters_Impossible_OnlyTheCheckedRows(string column, string value, string rows)
    {
        var issues = CartridgeImpossible(GordonWith((column, value))).ToList();
        Assert.Equal(rows.Split(' '), Rows(issues));
        Assert.All(issues, i => Assert.Equal("", i.Detail));
    }

    static IEnumerable<CaliberIssue> CartridgeImpossible(IEnumerable<CaliberIssue> issues) =>
        issues.Where(i => i.Problem == CaliberProblem.Impossible && !i.Column.StartsWith("c_"));

    [Fact]
    public void CartridgeNeckAboveBody_OnlyTheP2Row()
    {
        // H1 has no check of its own; P2 < H1 marks P2. GRT has no H1 / P1 rule.
        Assert.Equal("P2", Assert.Single(CartridgeImpossible(GordonWith(("H1", "14.5")))).Column);
    }

    [Fact]
    public void P2WithoutP1_Impossible()
    {
        // GRT does not check that P1 is given before P1 < P2 on the P2 row, so an empty P1 marks P2.
        Assert.Equal("P2", Assert.Single(CartridgeImpossible(GordonWith(("P1", ""), ("c_P1", "")))).Column);
        Assert.Contains(GordonWith(("c_P1", "")), x => x.Column == "c_P2" && x.Problem == CaliberProblem.Impossible);
    }

    [Theory]
    [InlineData("c_P1", "14.0", "c_P1", "")]
    [InlineData("c_P2", "9.0", "c_P2", "(P2 < H1)")]
    [InlineData("c_H1", "9.0", "c_H1", "(H1 < H2)")]
    [InlineData("c_H1", "9.0", "c_H2", "(H2 > H1)")]
    [InlineData("c_H2", "14.7", "c_H2", "(H2 > H1)")]   // a row stops at its first failed check
    [InlineData("c_P2", "9.105", "c_H1", "(H2 > P2)")]   // H1 > P2 carries GRT's "H2" operands
    [InlineData("c_P1", "9.105", "c_H1", "(H2 > P1)")]
    [InlineData("c_R1", "9.105", "c_H1", "(H2 > R1)")]
    [InlineData("c_R1", "9.0", "c_H2", "(H2 > R1)")]
    public void Chamber_Impossible(string column, string value, string row, string detail)
    {
        Assert.Contains(GordonWith((column, value)),
            i => (i.Column, i.Problem, i.Detail) == (row, CaliberProblem.Impossible, detail));
    }

    [Theory]
    [InlineData("c_alpha")]
    [InlineData("c_alpha1")]
    public void ChamberAngle_Above180_Invalid(string column)
    {
        var i = Assert.Single(GordonWith((column, "180.5")), i => i.Column == column && i.Problem == CaliberProblem.Invalid);
        Assert.Equal("", i.Detail);
        Assert.DoesNotContain(GordonWith((column, "180")), i => i.Column == column && i.Problem == CaliberProblem.Invalid);
    }

    [Theory]
    [InlineData("alpha")]
    [InlineData("beta")]
    [InlineData("delta")]
    [InlineData("c_i_")]
    public void OtherAngles_NotRangeChecked(string column) =>
        Assert.DoesNotContain(GordonWith((column, "120"), ("c_" + column, "120")), i => i.Problem == CaliberProblem.Invalid);

    [Fact]
    public void RiflingG1_NotCheckedAgainstH2() =>
        Assert.DoesNotContain(GordonWith(("c_G1", "9.2"), ("G1", "9.2")), i => i.Column == "c_G1");

    [Fact]
    public void Pair_NegativeCounterpart_MarksBothRows()
    {
        Assert.Equal(new[] { "H2", "c_H2" }.Order(), Rows(GordonWith(("c_H2", "-1")).Where(i => i.Problem == CaliberProblem.Invalid)));
    }

    [Fact]
    public void Pair_OneMissing_MarksTheEmptyRow()
    {
        var issues = GordonWith(("c_R1", ""));
        var i = Assert.Single(issues);
        Assert.Equal(("c_R1", CaliberProblem.Missing), (i.Column, i.Problem));
        i = Assert.Single(GordonWith(("H2", "0")));
        Assert.Equal(("H2", CaliberProblem.Missing), (i.Column, i.Problem));
    }

    [Theory]
    [InlineData("H2", "9.08", "c_H2", "9.48", false)]   // 0.40: limit 0.4 (3 % of 9.08 = 0.27)
    [InlineData("H2", "9.08", "c_H2", "9.49", true)]
    [InlineData("L3", "69.20", "c_L3", "70.20", false)]  // 1.00: limit 1.0 (3 % of 69.2 = 2.08)
    [InlineData("L3", "69.20", "c_L3", "70.21", true)]
    [InlineData("P1", "20", "c_P1", "20.6", false)]     // 0.60: limit 3 % = 0.6
    [InlineData("P1", "20", "c_P1", "20.61", true)]
    public void Pair_Deviation_ClampedThreePercent(string a, string av, string b, string bv, bool flagged)
    {
        var issues = GordonWith((a, av), (b, bv), ("P2", "14"), ("c_P2", "14"), ("c_R1", "21"), ("R1", "21"));
        var dev = issues.Where(i => i.Problem == CaliberProblem.Deviation).ToList();
        if (flagged) Assert.Equal(new[] { a, b }.Order(), Rows(dev));
        else Assert.Empty(dev);
    }

    [Fact]
    public void Issues_ByColumn() =>
        Assert.Equal(CaliberProblem.Missing, CaliberCheck.ByColumn(GordonWith(("c_R1", "")))["c_R1"].Problem);
}
