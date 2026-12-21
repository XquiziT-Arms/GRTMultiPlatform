// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Engine.Tests;

/// <summary>BNP1: the n = 0.9 burn law dZ/dt = Ba·f(z)·Pb·(max(Pb, 50 bar)/Pref)^(n−1), the British pressure
/// ratio Φ = 1/(1 + c·z/(2w)), one reference pressure, and P-Max's own form (n = 1, full ratio) kept for the reference tests.</summary>
public sealed class Bnp1BurnLawTests
{
    readonly ITestOutputHelper _out;
    public Bnp1BurnLawTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void Defaults_AreBnp1sNewLaw_AndPMaxKeepsTheOld()
    {
        Assert.Equal(0.9, Bnp1Model.DefaultPressureExponent);
        Assert.Equal(2500e5, Bnp1Model.ReferencePressure);
        var o = new Bnp1Options();
        Assert.Equal(Bnp1Model.DefaultPressureExponent, o.PressureExponent);
        Assert.True(o.BritishRatio);
        Assert.Equal(1, Bnp1Options.PMax.PressureExponent);
        Assert.False(Bnp1Options.PMax.BritishRatio);
        Assert.Equal(o with { PressureExponent = 1, BritishRatio = false }, Bnp1Options.PMax);
    }

    [Theory]
    [InlineData(0.49)]
    [InlineData(1.51)]
    [InlineData(double.NaN)]
    public void PressureExponent_OutsideHalfToOneAndAHalf_Throws(double bad)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options(PressureExponent: bad));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options() with { PressureExponent = bad });
    }

    [Fact]
    public void BritishRatio_IsTheFullRatioWithoutTheSpeedTerm()
    {
        Assert.Equal(1, Bnp1Model.BritishPressureRatio(0.003, 0.01, 0));
        foreach (double z in new[] { 0.1, 0.5, 1.0 })
            Assert.Equal(Bnp1Model.PressureRatio(0.003, 0.01, 4.8e-5, 0, 123, z), Bnp1Model.BritishPressureRatio(0.003, 0.01, z), 15);
        Assert.Equal(1 / (1 + 0.003 * 0.5 / (2 * 0.01)), Bnp1Model.BritishPressureRatio(0.003, 0.01, 0.5), 15);
        Assert.True(Bnp1Model.BritishPressureRatio(0.003, 0.01, 0.5) > Bnp1Model.PressureRatio(0.003, 0.01, 4.8e-5, 800, 1e-6, 0.5));
    }

    [Fact]
    public void PressureFactor_IsOneAtTheReference_AndFloorsAt50Bar()
    {
        Assert.Equal(1, Bnp1Model.PressureFactor(1234e5, 1));
        Assert.Equal(1, Bnp1Model.PressureFactor(Bnp1Model.ReferencePressure, 0.9), 15);
        Assert.Equal(Math.Pow(2, -0.1), Bnp1Model.PressureFactor(2 * Bnp1Model.ReferencePressure, 0.9), 15);
        Assert.Equal(Bnp1Model.PressureFactor(50e5, 0.9), Bnp1Model.PressureFactor(1e5, 0.9));
        Assert.Equal(Bnp1Model.PressureFactor(50e5, 0.9), Bnp1Model.PressureFactor(0, 0.9));
        Assert.True(Bnp1Model.PressureFactor(1000e5, 0.9) > 1);   // n < 1: faster than linear below the reference
    }

    /// <summary>The rescale to the reference is exact: Ba·f·Pb·(Pb/Pref)^(n−1) is Ba·Pref^(1−n)·f·Pb^n, so a Ba fitted at
    /// another reference, rescaled, gives the same burn rate at every pressure (the 50 bar floor is absolute).</summary>
    [Theory]
    [InlineData(1000e5)]
    [InlineData(3500e5)]
    [InlineData(4000e5)]
    public void BaAtReference_GivesTheSameBurnRate(double fittedAt)
    {
        const double ba = 0.5, n = 0.9;
        double rescaled = Bnp1Model.BaAtReference(ba, fittedAt, n);
        foreach (double pb in new[] { 1e5, 50e5, 300e5, 2500e5, 4200e5 })
        {
            double there = ba * pb * Math.Pow(Math.Max(pb, Bnp1Model.ExponentFloorPressure) / fittedAt, n - 1);
            double here = rescaled * pb * Bnp1Model.PressureFactor(pb, n);
            Assert.Equal(1, here / there, 12);
        }
        Assert.Equal(ba, Bnp1Model.BaAtReference(ba, Bnp1Model.ReferencePressure, n));
        Assert.Equal(ba, Bnp1Model.BaAtReference(ba, fittedAt, 1));
    }

    /// <summary>Each part changes the result on a .30-06 load, and both forms give a sane result.</summary>
    [SampleFact]
    public void NewLaw_AndBritishRatio_EachChangeTheSpeed()
    {
        var (w, p) = GrtLoad.Read(Path.Combine(Reference.RepoRoot, "validation", "loads", "000 30-06_168_hhpbt_imr4166_3.330_oal_2x2_1.grtload"));
        Result Run(Bnp1Options o)
        {
            var s = new Bnp1Solver(w, p, new Bnp1Powder(Bnp1Base.Single, p.Ba), o);
            s.ComputeMain();
            Assert.False(s.R.invalidData || s.R.invalidPressure);
            Assert.InRange(s.R.MuzzleVelocity, 500, 1200);
            return s.R;
        }
        var bnp1 = Run(new Bnp1Options());
        var pmax = Run(Bnp1Options.PMax);
        var n1 = Run(new Bnp1Options(PressureExponent: 1));
        var full = Run(new Bnp1Options(BritishRatio: false));
        _out.WriteLine($"defaults {bnp1.MuzzleVelocity:F1}, P-Max {pmax.MuzzleVelocity:F1}, n = 1 {n1.MuzzleVelocity:F1}, full ratio {full.MuzzleVelocity:F1} m/s");
        Assert.NotEqual(bnp1.MuzzleVelocity, n1.MuzzleVelocity);
        Assert.NotEqual(bnp1.MuzzleVelocity, full.MuzzleVelocity);
        Assert.True(bnp1.MuzzleVelocity > full.MuzzleVelocity);   // the British ratio puts more of the pressure on the base
    }
}
