// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's "Via powder data" search (viadata_Find): DB powders whose Bp, Br or
/// Brp is within a ‰ tolerance of the load's powder.</summary>
public class PowderSearchTests
{
    static PowderRow Row(string name, double br, double bp, double brp, bool user = false) =>
        new(new BurnRatePropellant("Maker", name, "", br, bp, brp), user, _ => "");

    static readonly PowderRow[] Rows =
    [
        Row("A", 1.00, 2.00, 1.50), Row("B", 1.10, 2.20, 1.65), Row("C", 0.90, 1.80, 1.35),
        Row("U", 1.05, 2.10, 1.58, user: true),
    ];

    static string[] Names(IEnumerable<PowderRow> rows) => rows.Select(r => r.Info.Name).ToArray();

    [Theory]
    [InlineData(PowderRange.Both, 0.9, 1.1)]
    [InlineData(PowderRange.Above, 1.0, 1.1)]
    [InlineData(PowderRange.Below, 0.9, 1.0)]
    public void Range_IsGrtsThreeModes(PowderRange range, double lo, double hi)
    {
        var (l, h) = PowderSearch.Range(1.0, 100, range);
        Assert.Equal(lo, l, 12);
        Assert.Equal(hi, h, 12);
    }

    [Fact]
    public void Find_ByFactor_BoundsInclusive_InRowOrder()
    {
        Assert.Equal(["A", "B", "U"], Names(PowderSearch.Find(Rows, PowderFactor.Brisance, 1.0, 100, PowderRange.Above, PowderSource.All)));
        Assert.Equal(["A", "C"], Names(PowderSearch.Find(Rows, PowderFactor.Progressivity, 2.0, 100, PowderRange.Below, PowderSource.All)));
        Assert.Equal(["A"], Names(PowderSearch.Find(Rows, PowderFactor.Combined, 1.5, 10, PowderRange.Both, PowderSource.All)));
    }

    [Fact]
    public void Find_Source_DbOrUserOnly()
    {
        Assert.Equal(["A", "B", "C"], Names(PowderSearch.Find(Rows, PowderFactor.Brisance, 1.0, 200, PowderRange.Both, PowderSource.Db)));
        Assert.Equal(["U"], Names(PowderSearch.Find(Rows, PowderFactor.Brisance, 1.0, 200, PowderRange.Both, PowderSource.User)));
    }

    [SampleFact]
    public void OfLoad_Load006_FactorsFromThePowdersConstants()
    {
        var doc = new LoadDocument(XDocument.Load(Repo.Load("006 ")));
        var p = PowderSearch.OfLoad(doc);
        var cols = DbEntry.FromLoad("propellant", doc).ToDictionary(c => c.Column, c => c.Value);
        double N(string c) => double.Parse(cols[c], System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(BurnRateChart.Brisance(N("k"), N("Qex"), N("Ba")), p.Br);
        Assert.Equal(BurnRateChart.Progressivity(N("k"), N("Qex"), N("Ba"), N("a0"), N("z1")), p.Bp);
        Assert.Equal(BurnRateChart.Combined(p.Br, p.Bp), p.Brp);
        Assert.True(p.Br > 0);
    }

    [Fact]
    public void FromUser_HiddenLeftOut_ColumnsKept()
    {
        var shown = UserEntry.FromValues([("mname", "M"), ("pname", "P"), ("Br", "1.2"), ("Bp", "1.4"), ("Brp", "1.3"), ("pcd", "900")]);
        var hidden = UserEntry.FromValues([("pname", "H"), ("mode", "hidden")]);
        var rows = PowderSearch.Rows([], [shown, hidden]);
        var r = Assert.Single(rows);
        Assert.True(r.User);
        Assert.Equal(1.4, r.Info.Bp);
        Assert.Equal("900", r.Get("pcd"));
    }
}
