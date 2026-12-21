// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Xunit;

namespace Grt.Core.Tests;

public class BoreAreaTests
{
    // GRT's screenshot: Z .2839 F .2768 b .1098 in, N 4, Standard
    // → angle 45.46°, land width 0.1076, land height 0.0035, Aeff 0.0618 in².
    [Fact]
    public void Standard_MatchesGrtsScreenshot()
    {
        var r = BoreArea.Compute(BoreShape.Standard, 0.2839, 0.2768, 0.1098, 4);
        Assert.Equal(0.0618, r.Aeff, 4);
        Assert.Equal(45.46, r.GrooveAngleDeg, 2);
        Assert.Equal(0.1076, r.LandWidth, 4);
        Assert.Equal(0.00355, r.LandHeight, 10);
        Assert.Equal(0.061754981431057, r.Aeff, 12);
    }

    // Rounded: AZ − N·(π·(lw/2)·(h/2))/2 with h = (Z − F)/1.5.
    // AZ = π/4·0.2839² = 0.063303244; lw = 0.107598212; h = 0.004733333;
    // N·π·0.053799106·0.002366667/2 = 0.000800776 → 0.062502468.
    [Fact]
    public void PolygonalRound_IsTheZCircleMinusHalfEllipseLands() =>
        Assert.Equal(0.062502467761, BoreArea.Compute(BoreShape.PolygonalRound, 0.2839, 0.2768, 0.1098, 4).Aeff, 9);

    // Many-sided, N 4: a square inscribed in Z, area Z²/2 = 0.2839²/2.
    [Fact]
    public void PolygonalSided_IsTheRegularNGonInZ() =>
        Assert.Equal(0.2839 * 0.2839 / 2, BoreArea.Compute(BoreShape.PolygonalSided, 0.2839, 0.2768, 0.1098, 4).Aeff, 12);

    [Fact]
    public void PolygonalSided_WithNoGrooves_IsZero() =>
        Assert.Equal(0, BoreArea.Compute(BoreShape.PolygonalSided, 7.21, 7.03, 2.79, 0).Aeff);

    // The CIP bore values in a load give its CIP cross section c_Q to within 0.1 mm².
    [SampleTheory]
    [InlineData("000 6.5 CM")]   // Z 6.71 F 6.50 b 2.29 N 6, c_Q 34.66 → 34.649
    [InlineData("006")]          // Z 7.21 F 7.03 b 2.79 N 4, c_Q 39.87 → 39.832
    public void Standard_FromASamplesBoreValues_IsNearItsCQ(string prefix)
    {
        var d = new LoadDocument(XDocument.Load(Repo.Load(prefix)), Repo.Load(prefix));
        double V(string n) => double.Parse(d.GetVar("caliberfile", n)!, System.Globalization.CultureInfo.InvariantCulture);
        var r = BoreArea.Compute(BoreShape.Standard, V("c_Z"), V("c_F"), V("c_b_"), V("c_N"));
        Assert.InRange(r.Aeff, V("c_Q") - 0.1, V("c_Q") + 0.1);
    }

    [Fact]
    public void Standard_WithNoGrooves_HasNoNaN()
    {
        var r = BoreArea.Compute(BoreShape.PolygonalRound, 7.21, 7.03, 2.79, 0);
        Assert.True(double.IsFinite(r.LandWidth) && double.IsFinite(r.Aeff));
    }
}
