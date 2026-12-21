// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>800 px wide and a 0.6 m barrel: 760 px for 600 mm (1.2667 px/mm); the 8 mm bore is 40 px tall (5 px/mm),
/// its top at y 16, its middle at 36, its bottom at 56.</summary>
public class LeakageLayoutTests
{
    static readonly Size Size = new(800, 200);
    const double Px = 760 / 0.6;   // per m along the barrel

    static LeakShape L(int type, double pos, double w, double h = 0, string name = "A") => new(type, name, pos, w, h, false);

    static LeakageLayout Of(params LeakShape[] leaks) =>
        LeakageLayout.Of(new LeakagePicture(0.008, 0.6, 0.04, leaks, -1, UnitCatalog.Millimetre), Size);

    static void Near(Rect expected, Rect actual)
    {
        Assert.Equal(expected.X, actual.X, 6);
        Assert.Equal(expected.Y, actual.Y, 6);
        Assert.Equal(expected.Width, actual.Width, 6);
        Assert.Equal(expected.Height, actual.Height, 6);
    }

    [Fact]
    public void Barrel_AndChamber_AreToScale()
    {
        var lay = Of();
        Assert.False(lay.IsEmpty);
        Near(new Rect(20, 16, 760, 40), lay.Barrel);
        Near(new Rect(20, 16, 0.04 * Px, 40), lay.Chamber);
    }

    [Fact]
    public void Gap_SpansTheBore_AtItsPosition()
    {
        var o = Assert.Single(Of(L(Leak.Gap, 0.3, 0.006)).Openings);
        Near(new Rect(400, 16, 0.006 * Px, 40), o.Shape);
        Assert.Equal("A (300 mm)", o.Text);
    }

    [Fact]
    public void Label_InTheLengthUnit() =>
        Assert.Equal("A (11.811 in)", Assert.Single(LeakageLayout.Of(
            new LeakagePicture(0.008, 0.6, 0.04, [L(Leak.Gap, 0.3, 0.001)], -1, UnitCatalog.Inch), Size).Openings).Text);

    [Fact]
    public void Width_IsAtLeast3px() => Assert.Equal(3, Assert.Single(Of(L(Leak.Gap, 0.3, 0.0001)).Openings).Shape.Width);

    [Fact]
    public void Holes_AreCentred_SlotsCutFromTheTop()
    {
        double w = 0.004 * Px;
        Near(new Rect(400, 26, w, 20), Of(L(Leak.HoleRound, 0.3, 0.004)).Openings[0].Shape);          // h 0: ∅ w
        Near(new Rect(400, 31, w, 10), Of(L(Leak.HoleRound, 0.3, 0.004, 0.002)).Openings[0].Shape);
        Near(new Rect(400, 31, w, 10), Of(L(Leak.HoleSquare, 0.3, 0.004, 0.002)).Openings[0].Shape);
        Near(new Rect(400, 34.5, w, 3), Of(L(Leak.HoleSquare, 0.3, 0.004)).Openings[0].Shape);        // h 0: 3 px
        Near(new Rect(400, 16, w, 10), Of(L(Leak.Slot, 0.3, 0.004, 0.002)).Openings[0].Shape);
        Near(new Rect(400, 16, w, 40), Of(L(Leak.Slot, 0.3, 0.004, 0.02)).Openings[0].Shape);         // deeper than the bore: clipped
    }

    [Fact]
    public void Labels_StepDown_WhenTheyWouldOverlap()
    {
        // "A (300 mm)" is 70 px from x 400; B at 401.3 would overlap it, C at 653.3 does not
        var lay = Of(L(Leak.Gap, 0.3, 0.001, name: "A"), L(Leak.Gap, 0.301, 0.001, name: "B"), L(Leak.Gap, 0.5, 0.001, name: "C"));
        Assert.Equal([0, 1, 0], lay.Openings.Select(o => o.Row));
        Assert.Equal([66.0, 84.0, 66.0], lay.Openings.Select(o => o.Label.Y));
    }

    [Fact]
    public void Labels_StayInsideTheRightEdge()
    {
        // "Muzzle (590 mm)" is 105 px; from x 767.3 it would end at 872, past the 780 margin
        var o = Assert.Single(Of(L(Leak.Gap, 0.59, 0.001, name: "Muzzle")).Openings);
        Assert.Equal(800 - LeakageLayout.Margin, o.Label.Right, 6);
    }

    [Fact]
    public void LabelsPulledInFromTheRightEdge_StepDown()
    {
        // both labels end at the margin, so B's would run into A's
        var lay = Of(L(Leak.Gap, 0.58, 0.001, name: "A"), L(Leak.Gap, 0.59, 0.001, name: "B"));
        Assert.Equal([0, 1], lay.Openings.Select(o => o.Row));
    }

    [Fact]
    public void Height_CoversEveryLabelRow()
    {
        Assert.Equal(84 + LeakageLayout.RowHeight + LeakageLayout.LabelGap,
            Of(L(Leak.Gap, 0.3, 0.001, name: "A"), L(Leak.Gap, 0.301, 0.001, name: "B")).Height, 6);
        Assert.Equal(56 + LeakageLayout.LabelGap, Of().Height, 6);
    }

    [Fact]
    public void OpeningsOffTheBarrel_GetNoShape()
    {
        var lay = Of(L(Leak.Gap, 0, 0.001), L(Leak.Gap, 0.3, 0), L(Leak.Gap, 0.6, 0.001), L(Leak.Gap, 0.2, 0.001));
        Assert.Equal(3, Assert.Single(lay.Openings).Index);
    }

    [Fact]
    public void HitTest_OpeningOrLabel_ElseNothing()
    {
        var lay = Of(L(Leak.HoleRound, 0.4, 0.004, name: "B"), L(Leak.Gap, 0.1, 0.001));
        Assert.Equal([1, 0], lay.Openings.Select(o => o.Index));   // by position, indices from the list
        Assert.Equal(0, lay.HitTest(lay.Openings[1].Shape.Center));
        Assert.Equal(1, lay.HitTest(lay.Openings[0].Label.Center));
        Assert.Equal(1, lay.HitTest(new Point(lay.Openings[0].Shape.X - 1, 36)));   // within the 2 px grace
        Assert.Null(lay.HitTest(new Point(300, 36)));
        Assert.Null(lay.HitTest(new Point(5, 5)));
    }

    [Fact]
    public void Overlapping_TheSelectedIsDrawnOnTop_AndAPressPicksTheTopOne()
    {
        LeakShape[] leaks = [L(Leak.HoleRound, 0.3, 0.004, name: "A"), L(Leak.HoleRound, 0.301, 0.004, name: "B")];
        LeakageLayout Sel(int selected) =>
            LeakageLayout.Of(new LeakagePicture(0.008, 0.6, 0.04, leaks, selected, UnitCatalog.Millimetre), Size);
        var overlap = new Point(400 + 0.002 * Px, 36);   // inside both holes
        Assert.Equal([0, 1], Sel(-1).DrawOrder.Select(o => o.Index));
        Assert.Equal(1, Sel(-1).HitTest(overlap));        // B lies over A
        Assert.Equal([1, 0], Sel(0).DrawOrder.Select(o => o.Index));
        Assert.Equal(0, Sel(0).HitTest(overlap));         // the selected A on top
        Assert.Equal(1, Sel(0).HitTest(Sel(0).Openings[1].Label.Center));   // B still by its label
    }

    [Fact]
    public void NoCaliberOrBarrel_IsEmpty()
    {
        foreach (var (dz, xe) in new[] { (0.0, 0.6), (0.008, 0.0) })
        {
            var lay = LeakageLayout.Of(new LeakagePicture(dz, xe, 0, [L(Leak.Gap, 0.3, 0.001)], 0, UnitCatalog.Millimetre), Size);
            Assert.True(lay.IsEmpty);
            Assert.Empty(lay.Openings);
            Assert.Null(lay.HitTest(new Point(400, 36)));
        }
    }
}
