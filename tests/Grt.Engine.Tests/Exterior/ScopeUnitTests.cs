// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

using Xunit;

namespace Grt.Engine.Tests.Exterior;

using Grt.Engine.Exterior;

/// <summary>strelok ScopeUnitTest.</summary>
public sealed class ScopeUnitTests
{
    [Fact]
    public void MradContinuous()
    {
        var f = ScopeUnit.Mrad.Format(1.234, 4.24, 457.2);
        Near.Equal(1.234, f.Value, 1e-9);
        Assert.Equal("MIL", f.Label);
    }

    [Fact]
    public void MradTenthRounds()
    {
        Near.Equal(0.1, ScopeUnit.Mrad1_10.Format(0.13, 0.0, 100.0).Value, 1e-9);
        Near.Equal(0.2, ScopeUnit.Mrad1_10.Format(0.16, 0.0, 100.0).Value, 1e-9);
        Assert.Equal("0.1 MIL", ScopeUnit.Mrad1_10.Format(0.13, 0.0, 100.0).Label);
    }

    [Fact]
    public void MradTwentiethRounds() => Near.Equal(0.15, ScopeUnit.Mrad1_20.Format(0.13, 0.0, 100.0).Value, 1e-9);

    [Fact]
    public void MoaQuarterRounds()
    {
        Near.Equal(4.25, ScopeUnit.Moa1_4.Format(0.0, 4.3, 100.0).Value, 1e-9);
        Assert.Equal("1/4 MOA", ScopeUnit.Moa1_4.Format(0.0, 4.3, 100.0).Label);
    }

    [Fact]
    public void MoaThirdRounds() => Near.Equal(4.0 + 1.0 / 3.0, ScopeUnit.Moa1_3.Format(0.0, 4.3, 100.0).Value, 1e-9);

    [Fact]
    public void InchesFromAngleAndRange()
    {
        var f = ScopeUnit.Inches.Format(1.0, 0.0, 100.0);
        Near.Equal(0.1 / 0.0254, f.Value, 0.01);
        Assert.Equal("IN", f.Label);
    }

    [Fact]
    public void CmFromAngleAndRange()
    {
        var f = ScopeUnit.Cm.Format(1.0, 0.0, 100.0);
        Near.Equal(10.0, f.Value, 0.01);
        Assert.Equal("CM", f.Label);
    }

    [Fact]
    public void LinearSignFollowsAngle() => Assert.True(ScopeUnit.Inches.Format(-1.0, 0.0, 100.0).Value < 0.0);

    [Fact]
    public void SmoaIsIphy()
    {
        var f = ScopeUnit.Smoa.Format(1.0, 0.0, 91.44);
        Assert.True(f.Value > 3.5 && f.Value < 3.7);
        Assert.Equal("IPHY", f.Label);
    }

    [Fact]
    public void AngularBaseHelpers()
    {
        Assert.True(ScopeUnit.Moa1_8.IsMoa());
        Assert.True(ScopeUnit.Mrad1_10.IsMil());
        Assert.True(ScopeUnit.Smoa.IsMoa());
        Assert.True(ScopeUnit.Inches.IsMil());
    }
}
