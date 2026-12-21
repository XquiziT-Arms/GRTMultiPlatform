// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The bore outline for a bore of radius 1: groove 0 is centred at angle 0, lands between grooves.</summary>
public class BoreShapeViewTests
{
    static BorePicture P(BoreShape s, int n) => new(s, 0.00721, 0.00703, 0.00279, n);
    const double QuarterTurnHalf = Math.PI / 4;   // between grooves 0 and 1 when N = 4

    [Fact]
    public void Standard_GroovesAtFullRadius_LandsCutIn()
    {
        Assert.Equal(1, BoreShapeView.Radius(P(BoreShape.Standard, 4), 0));
        Assert.Equal(1 - BoreShapeView.Depth, BoreShapeView.Radius(P(BoreShape.Standard, 4), QuarterTurnHalf));
        Assert.Equal(1, BoreShapeView.Radius(P(BoreShape.Standard, 4), Math.PI / 2));   // groove 1
    }

    [Fact]
    public void Rounded_LandsAreHalfEllipses()
    {
        Assert.Equal(1, BoreShapeView.Radius(P(BoreShape.PolygonalRound, 4), 0));
        Assert.Equal(1 - BoreShapeView.Depth, BoreShapeView.Radius(P(BoreShape.PolygonalRound, 4), QuarterTurnHalf), 9);
        double halfway = BoreShapeView.Radius(P(BoreShape.PolygonalRound, 4), QuarterTurnHalf - 0.2);
        Assert.InRange(halfway, 1 - BoreShapeView.Depth, 1);
    }

    [Fact]
    public void ManySided_IsARegularPolygonInZ()
    {
        Assert.Equal(1, BoreShapeView.Radius(P(BoreShape.PolygonalSided, 4), 0), 9);
        Assert.Equal(Math.Cos(Math.PI / 4), BoreShapeView.Radius(P(BoreShape.PolygonalSided, 4), QuarterTurnHalf), 9);
        Assert.Equal(1, BoreShapeView.Radius(P(BoreShape.PolygonalSided, 2), QuarterTurnHalf));   // under 3 sides: a circle
    }

    [Fact]
    public void NoGrooves_IsTheZCircle()
    {
        foreach (var s in Enum.GetValues<BoreShape>())
            Assert.Equal(1, BoreShapeView.Radius(P(s, 0), 1.0));
    }
}
