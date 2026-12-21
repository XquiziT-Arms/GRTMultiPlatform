// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Sample load 006. The "measured" velocities are made by the engine itself with known coefficients.</summary>
public class TempCoeffSearchTests
{
    static readonly Settings S = new();
    static XDocument Xml() => XDocument.Load(Repo.Load("006 "));
    static double V(double t, double tcc, double tch) => TempCoeffSearch.Trial(Xml(), S, t, tcc, tch).MuzzleVelocity;

    [SampleFact]
    public void Trial_UsesTheTemperatureAndCoefficients()
    {
        Assert.True(V(-20, -0.03, 0.05) < V(21, -0.03, 0.05));
        Assert.True(V(60, -0.03, 0.05) > V(21, -0.03, 0.05));
        Assert.Equal(V(21, -0.03, 0.05), V(21, -0.1, 0.2), 9);   // 21 °C is the reference: no correction
    }

    [SampleFact]
    public void Fit_RoundTrip()
    {
        var r = TempCoeffSearch.Fit(Xml(), S, -20, V(-20, -0.03, 0.05), V(21, -0.03, 0.05), 60, V(60, -0.03, 0.05));
        Assert.False(r.Failed);
        Assert.Equal(-0.03, r.Tcc, 4);
        Assert.Equal(0.05, r.Tch, 4);
    }

    [SampleFact]
    public void Fit_OtherTemperatures()
    {
        var r = TempCoeffSearch.Fit(Xml(), S, -5, V(-5, -0.08, 0.02), V(21, -0.08, 0.02), 45, V(45, -0.08, 0.02));
        Assert.False(r.Failed);
        Assert.Equal(-0.08, r.Tcc, 4);
        Assert.Equal(0.02, r.Tch, 4);
    }

    /// <summary>GRT's gap: a chronograph that reads 30 m/s high on every shot gives the same coefficients.</summary>
    [SampleFact]
    public void Fit_ConstantOffset_SameCoefficients()
    {
        var r = TempCoeffSearch.Fit(Xml(), S, -20, V(-20, -0.03, 0.05) + 30, V(21, -0.03, 0.05) + 30, 60, V(60, -0.03, 0.05) + 30);
        Assert.False(r.Failed);
        Assert.Equal(-0.03, r.Tcc, 4);
        Assert.Equal(0.05, r.Tch, 4);
    }

    /// <summary>A true tcc of 0: the bisection's first midpoint is exactly 0, which must not switch the engine to its
    /// default pair (tch is held at 0.0381 during the cold fit).</summary>
    [SampleFact]
    public void Fit_ZeroTcc()
    {
        var r = TempCoeffSearch.Fit(Xml(), S, -20, V(-20, 0, 0.05), V(21, 0, 0.05), 60, V(60, 0, 0.05));
        Assert.False(r.Failed);
        // The first midpoint is 0 and hits the target exactly, so the search closes in from below. Had that run used
        // the engine's defaults (tcc −0.0214), it would have fallen short and the result would lie above 0.
        Assert.InRange(r.Tcc, -1e-6, 0);
        Assert.Equal(0.05, r.Tch, 4);
    }

    [SampleFact]
    public void Fit_ColdOutOfReach()
    {
        double n = V(21, -0.03, 0.05);
        var r = TempCoeffSearch.Fit(Xml(), S, -20, 10, n, 60, V(60, -0.03, 0.05));
        Assert.Equal(TempCoeffFailure.NoCold, r.Failure);
    }

    [SampleFact]
    public void Fit_HotOutOfReach()
    {
        double n = V(21, -0.03, 0.05);
        var r = TempCoeffSearch.Fit(Xml(), S, -20, V(-20, -0.03, 0.05), n, 60, n * 3);
        Assert.Equal(TempCoeffFailure.NoHot, r.Failure);
    }

    /// <summary>Around −45 °C the engine gives no velocity for the lowest tcc, then jumps to about 390 m/s. A target
    /// inside the jump has no match; the search must not report the edge of the jump.</summary>
    [SampleFact]
    public void Fit_TargetInsideTheVelocityJump_ColdError()
    {
        double n = V(21, -0.03, 0.05);
        var r = TempCoeffSearch.Fit(Xml(), S, -45, 200, n, 60, V(60, -0.03, 0.05));
        Assert.Equal(TempCoeffFailure.NoCold, r.Failure);
    }

    /// <summary>At −120 °C a tcc of −0.5 makes Ba negative and the engine reports a large velocity again; the search
    /// keeps tcc where Ba stays positive, so the real match is found.</summary>
    [SampleFact]
    public void Fit_VeryCold_FindsTheMatch()
    {
        var r = TempCoeffSearch.Fit(Xml(), S, -120, V(-120, -0.13, 0.05), V(21, -0.13, 0.05), 60, V(60, -0.13, 0.05));
        Assert.False(r.Failed);
        Assert.Equal(-0.13, r.Tcc, 4);
        Assert.Equal(0.05, r.Tch, 4);
    }

    [SampleFact]
    public void Fit_NoValidResult()
    {
        var xml = Xml();
        foreach (var e in xml.Descendants().Where(e => e.Attribute("name")?.Value == "mc")) e.SetAttributeValue("value", "0");
        var r = TempCoeffSearch.Fit(xml, S, -20, 800, 850, 60, 900);
        Assert.Equal(TempCoeffFailure.NoValidResult, r.Failure);
    }
}
