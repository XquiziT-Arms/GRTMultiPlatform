// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public sealed class PaneSplitsTests
{
    [Fact]   // a stacked panel dragged to 0 high must not make Checked reset every split
    public void Rescale_PanelDraggedToZero_KeepsAPositiveWeight()
    {
        var w = PaneSplits.Rescale([1, 1], [300, 0]);
        Assert.All(w, v => Assert.True(v > 0));
        var s = PaneSplits.Default with { Results = 90, LeftTop = w[0], LeftBottom = w[1] };
        Assert.Equal(s, PaneSplits.Checked(s));
        Assert.True(w[0] > 100 * w[1]);
    }

    [Fact]
    public void Rescale_KeepsTheOldTotal()
    {
        var w = PaneSplits.Rescale([20, 60], [300, 100]);
        Assert.Equal(60, w[0], 9);
        Assert.Equal(20, w[1], 9);
    }
}
