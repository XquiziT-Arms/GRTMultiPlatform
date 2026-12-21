// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A BNP1 run that hit its time limit says so, instead of GRT's "pressure out of range".</summary>
public class Bnp1TimedOutMessageTests
{
    [Fact]
    public void TimedOut_SaysTheBulletDidNotLeave()
    {
        var m = ResultView.Messages(new Result { invalidPressure = true, Bnp1TimedOut = true });
        Assert.Equal(new[] { "Bullet did not leave the barrel (time limit of Kolbe's model)" }, m);
    }

    [Fact]
    public void FastPowder_WarnsBnp1IsNotForFastPowders()
    {
        var m = ResultView.Messages(new Result { Bnp1FastPowder = true, BurnoutInBarrel = true });
        Assert.Equal(new[] { "Kolbe's model: this powder is faster than vivacity 125. Kolbe's model is not considered "
            + "suitable for fast rifle or pistol powders, so use these results with care." }, m);
    }

    [Fact]
    public void PlainInvalidPropellant_IsUnchanged()
    {
        var m = ResultView.Messages(new Result { invalidPropellant = true });
        Assert.Equal(new[] { "The propellant data is invalid; no result." }, m);
    }

    [Fact]
    public void PlainInvalidPressure_IsUnchanged()
    {
        var m = ResultView.Messages(new Result { invalidPressure = true });
        Assert.Equal(new[] { "The pressure is out of range; no result." }, m);
    }
}
