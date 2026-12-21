// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A .308 Win load shows Bullet resistance 0. That is GRT's default (its help: "Set this value
/// to ZERO to use the default value", the friction the core always includes), not friction switched off, as our
/// info text wrongly said.</summary>
public sealed class BulletResistanceDefaultTests
{
    [SampleFact]
    public void BulletResistanceZero_IsTheDefault_AndTheValueIsRelativeToIt()
    {
        var (w, _) = GrtLoad.Parse(XDocument.Load(Samples.Load("103 pmax 308 win N150")));
        Assert.Equal(0, w.gfriction);
        double V(double gfriction)
        {
            var (w2, p2) = GrtLoad.Parse(XDocument.Load(Samples.Load("103 pmax 308 win N150")));
            w2.gfriction = gfriction;
            var s = new Solver(w2, p2);
            s.ComputeMain();
            Assert.Equal(gfriction == 0, s.R.EfrictionU == 0);   // 0 adds nothing to the built-in losses
            return s.R.MuzzleVelocity;
        }
        double v0 = V(0), vMore = V(100), vLess = V(-20);
        Assert.True(v0 > 0);
        Assert.True(vMore < v0, $"+100 bar: {vMore} vs {v0}");
        Assert.True(vLess > v0, $"-20 bar: {vLess} vs {v0}");
    }

    [Fact]
    public void InfoText_SaysZeroUsesTheDefaultFriction_NotOff()
    {
        var text = Strings.English()["InfoFriction_Descr"];
        Assert.Contains("Set it to ZERO to use the default friction only.", text);
        Assert.DoesNotContain("switch it off", text);
    }
}
