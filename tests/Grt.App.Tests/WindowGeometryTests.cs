// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

public class WindowGeometryTests
{
    [Fact]
    public void Retina_ScalesSizeNotPosition() =>
        Assert.Equal((100, 50, 1600, 1200), WindowGeometry.ToPhysical(100, 50, 800, 600, 2.0));

    [Fact]
    public void UnscaledIsUnchanged() =>
        Assert.Equal((0, 0, 800, 600), WindowGeometry.ToPhysical(0, 0, 800, 600, 1.0));

    [Fact]
    public void FractionalScale_Rounds() =>
        Assert.Equal((0, 0, 1000, 750), WindowGeometry.ToPhysical(0, 0, 800, 600, 1.25));
}
