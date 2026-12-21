// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Engine.Tests;

public sealed class PropellantTests
{
    // GRT's loop as it was before the cap, to prove normal powders get the very same zb.
    static double OldZb(double a0, double a1, double z1)
    {
        var p = new Propellant { a0 = a0, a1 = a1, z1 = Math.Min(0.99, z1) };
        if (p.z1 > 0)
        {
            double prog = p.PhiProg(p.z1);
            if (prog > 0)
                while (p.PhiDeg(p.z1) < prog) p.zb += 0.0001;
        }
        return p.zb;
    }

    [Fact]
    public void NormalPowders_GetBitIdenticalZb()
    {
        // a0/a1/z1 spanning and beyond the shipping DB (its largest zb is about 7.9)
        int same = 0;
        foreach (double a0 in new[] { 0, 0.05, 0.3, 1, 2.5, 6, -0.2 })
        foreach (double a1 in new[] { 0, 0.1, 0.3051, 0.5, 0.9, 1.2 })
        foreach (double z1 in new[] { 0, 0.2, 0.5, 0.8, 0.95, 1 })
        {
            var p = new Propellant { a0 = a0, a1 = a1, z1 = z1 };
            p.AutoCompute_zb();
            double old = OldZb(a0, a1, z1);
            if (old > Propellant.MaxZb + 0.001) { Assert.Equal(0, p.zb); continue; } // e.g. a0 0.05, z1 0.99: 223
            Assert.Equal(BitConverter.DoubleToInt64Bits(old), BitConverter.DoubleToInt64Bits(p.zb));
            same++;
        }
        Assert.True(same > 200, $"only {same} cases compared");
    }

    [Theory]
    [InlineData(1e-30)]
    [InlineData(1e-9)]
    public async Task TinyA0_StopsAtOnceAndMarksThePowderInvalid(double a0)
    {
        var p = new Propellant { a0 = a0, a1 = 0.3, z1 = 0.99 };
        var run = Task.Run(p.AutoCompute_zb, TestContext.Current.CancellationToken);
        Assert.True(await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)) == run, "AutoCompute_zb did not return");
        await run;
        Assert.Equal(0, p.zb); // zb <= 0 is how the solver flags an unusable powder
    }

    /// <summary>A 0 is GRT's standard value, each coefficient on its own (GRT took the standard
    /// pair only when both were 0), so a powder with only a tested tcc keeps it and gets the standard tch.</summary>
    [Theory]
    [InlineData(0, 0, -0.0214, 0.0381)]
    [InlineData(-0.01, 0, -0.01, 0.0381)]
    [InlineData(0, 0.05, -0.0214, 0.05)]
    [InlineData(-0.01, 0.05, -0.01, 0.05)]
    public void TempCoefficients_ZeroIsTheStandardValueEachOnItsOwn(double tcc, double tch, double useTcc, double useTch) =>
        Assert.Equal((useTcc, useTch), Solver.Coefficients(tcc, tch));
}
