// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>A tester checked all 229 rows of the Kolbe base table; every base and grain
/// type is his, 26 bases changed, and where he and Kolbe's Table A4.1 disagree the note says "book: …".</summary>
public sealed class CheckedBaseTableTests
{
    static Bnp1BaseTable Shipped => Bnp1BaseTable.Shipped();

    static PowderName P(string maker, string name) => new(maker, name);

    [Fact]
    public void EveryTableRow_IsChecked_WithAGrainType()
    {
        var rows = Shipped.Rows;
        Assert.Equal(238, rows.Count);   // 229 + H4227, H4831SC, Hybrid 100V, Lil Gun, HS-6, Universal, Silhouette and True Blue + High Country Preliminary
        Assert.All(rows, r =>
        {
            Assert.True(r.Source == Bnp1BaseTable.CharlieSource, $"{r.Powder}: {r.Source}");
            Assert.False(string.IsNullOrWhiteSpace(r.Note), r.Powder.ToString());
            Assert.NotEqual(Bnp1BaseTable.UnverifiedNote, r.Note);
            Assert.Matches("^(Ball type|Extruded type|Flake type|Extruded Double base)", r.Note);
        });
    }

    [Theory]
    [InlineData("Accurate", "3100", Bnp1Base.Single)]
    [InlineData("Accurate", "Solo 1000 (approx.)", Bnp1Base.Single)]
    [InlineData("Alliant", "2400", Bnp1Base.Double)]
    [InlineData("Alliant", "Blue Dot", Bnp1Base.Double)]
    [InlineData("Baschieri & Pellagri", "BP 107 Medium Rifle", Bnp1Base.Double)]
    [InlineData("IMR", "4166", Bnp1Base.Double)]
    [InlineData("IMR", "8133", Bnp1Base.Double)]
    [InlineData("Maxam", "CSB 5", Bnp1Base.Single)]
    [InlineData("Norma", "R123", Bnp1Base.Double)]
    [InlineData("ReloadSwiss", "RS 20", Bnp1Base.Single)]
    [InlineData("ReloadSwiss", "RS 50", Bnp1Base.Single)]
    [InlineData("ReloadSwiss", "RS 62", Bnp1Base.Single)]
    [InlineData("RWS-Rottweil", "P803", Bnp1Base.Double)]
    [InlineData("Vectan", "AS", Bnp1Base.Single)]
    [InlineData("Vectan", "BA 10", Bnp1Base.Single)]
    public void ChangedBases_Win(string maker, string name, Bnp1Base expected)
    {
        var row = Shipped.Find(P(maker, name));
        Assert.NotNull(row);
        Assert.Equal(expected, row.Base);
        foreach (var qex in new[] { 3000.0, 5000.0 })
            Assert.Equal(expected, Shipped.Resolve(P(maker, name), qex, inDb: true).Base);
    }

    [Fact]
    public void RwsFlakePowders_AreDoubleBaseFlake() =>
        Assert.All(new[] { "P801", "P803", "P805" }, n =>
        {
            var row = Shipped.Find(P("RWS-Rottweil", n))!;
            Assert.Equal(Bnp1Base.Double, row.Base);
            Assert.Equal("Flake type", row.Note);
        });

    /// <summary>Reload Swiss RS 50 and RS 62: a tester says single, the book double; the book's base column follows a tester
    /// and the book's own base stays in the note.</summary>
    [Theory]
    [InlineData("RS 50")]
    [InlineData("RS 62")]
    public void ReloadSwissRs50AndRs62_AreSingle_InTheTableAndTheBook(string name)
    {
        var row = Shipped.Find(P("ReloadSwiss", name))!;
        Assert.Equal(Bnp1Base.Single, row.Base);
        Assert.Equal("Extruded type; book: double", row.Note);
        var book = Bnp1Book.Rows("bnp1-book-powders.csv").Single(f => f.Length == 7 && f[1] == name);
        Assert.Equal("Single", book[2]);
        Assert.Equal(Bnp1Base.Single, Bnp1Book.Get(P("ReloadSwiss", name))!.Base);
    }

    /// <summary>Only the six rows where a tester and the book disagree carry a "book:" note.</summary>
    [Fact]
    public void BookNotes_OnlyWhereTheTableAndTheBookDisagree()
    {
        var noted = Shipped.Rows.Where(r => r.Note.Contains("book:", StringComparison.Ordinal))
            .Select(r => r.Powder.Maker + " " + r.Powder.Name).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["Hodgdon CFE-223", "Hodgdon CFE-223 (approx.)", "ReloadSwiss RS 50", "ReloadSwiss RS 62", "Somchem S321",
            "Somchem S341"], noted);
    }
}
