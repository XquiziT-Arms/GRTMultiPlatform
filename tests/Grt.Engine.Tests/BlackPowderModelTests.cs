// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Engine.Tests;

/// <summary>Kolbe's black powder model (book §10.7) against Don Miller's formula and an independent Python copy.</summary>
public sealed class BlackPowderModelTests
{
    const double Inch = 0.0254, Grain = 0.45359237 / 7000, Fps = 0.3048, Psi = 6894.757293168;

    /// <summary>A pure lead ball of that diameter, grains (0.4097 lb/in³).</summary>
    static double Ball(double diaIn) => 4.0 / 3 * Math.PI * Math.Pow(diaIn / 2, 3) * 0.4097 * 7000;

    static BlackPowderShot Shot(double chargeGr, double bulletGr, double boreIn, double barrelIn, double kernelIn, double step = 2e-7)
        => BlackPowderModel.Run(chargeGr * Grain, bulletGr * Grain, boreIn * Inch, barrelIn * Inch, kernelIn * Inch, step)
           ?? throw new Xunit.Sdk.XunitException("no shot");

    /// <summary>Book eq. 9.71: v = K·l^¼·√(C/(m + C/2)), ft/s, with K 1050 / 1150 / 1250 for Fg / FFg / FFFg.</summary>
    static double Miller(double chargeGr, double bulletGr, double barrelIn, double k)
        => k * Math.Pow(barrelIn, 0.25) * Math.Sqrt(chargeGr / (bulletGr + 0.5 * chargeGr));

    /// <summary>Since BNP1's final settings (force 1.1e6 in-lb/lb, friction pressure, 500 psi shot start,
    /// bulk density 0.033) the model runs 2-5% above Miller's formula on average (it was within 2%). Miller's formula
    /// itself runs about 2.4% under the 21 measured loads of BNP1's table, where the model is now 0.0% on average.</summary>
    [Theory]
    [InlineData(0.066, 1050)] // Fg
    [InlineData(0.047, 1150)] // FFg
    [InlineData(0.033, 1250)] // FFFg
    public void MatchesMillerOnRoundBalls(double kernelIn, double k)
    {
        (double bore, double ball, double charge)[] loads =
            [(0.451, 0.440, 40), (0.451, 0.440, 60), (0.500, 0.490, 50), (0.500, 0.490, 70), (0.500, 0.490, 100),
             (0.540, 0.530, 80), (0.540, 0.530, 120), (0.580, 0.570, 90)];
        var ratios = new List<double>();
        foreach (var (bore, ball, charge) in loads)
            foreach (double barrel in new[] { 24.0, 32.0 })
                ratios.Add(Shot(charge, Ball(ball), bore, barrel, kernelIn).MuzzleVelocity / Fps
                           / Miller(charge, Ball(ball), barrel, k));
        Assert.InRange(ratios.Average(), 1.00, 1.07);
        Assert.All(ratios, r => Assert.InRange(r, 0.96, 1.11));
    }

    /// <summary>.50 bore, .490 ball, 70 gr, 28 in barrel. The shipped settings matched an independent Python copy
    /// (session scratch bp.py) at 1373.0 / 1516.5 / 1659.8 ft/s; these are BNP1's final settings, whose
    /// 29 in 177 gr 70 gr FFg run matches BNP1's own printout (1590 ft/s, 13,019 psi; GMP 1590, 13,037).</summary>
    [Theory]
    [InlineData(0.066, 1425.6, 10034, 0.839)]
    [InlineData(0.047, 1583.1, 13027, 0.939)]
    [InlineData(0.033, 1739.0, 17000, 0.994)]
    public void MatchesIndependentCopy(double kernelIn, double fps, double psi, double z)
    {
        var s = Shot(70, Ball(0.490), 0.500, 28, kernelIn);
        Assert.Equal(fps, s.MuzzleVelocity / Fps, 0.002 * fps);
        Assert.Equal(psi, s.MaxPressure / Psi, 0.002 * psi);
        Assert.Equal(z, s.BurntAtMuzzle, 0.003);
    }

    [Fact]
    public void StepSizeConverged()
    {
        var coarse = Shot(70, Ball(0.490), 0.500, 28, 0.047, 1e-6);
        var fine = Shot(70, Ball(0.490), 0.500, 28, 0.047, 1e-7);
        Assert.Equal(fine.MuzzleVelocity, coarse.MuzzleVelocity, 0.001 * fine.MuzzleVelocity);
        Assert.Equal(fine.MaxPressure, coarse.MaxPressure, 0.002 * fine.MaxPressure);
    }

    [Fact]
    public void FinerGrainIsFasterAndHigherPressure()
    {
        var fg = Shot(70, Ball(0.490), 0.500, 28, 0.066);
        var fffg = Shot(70, Ball(0.490), 0.500, 28, 0.033);
        Assert.True(fffg.MuzzleVelocity > fg.MuzzleVelocity);
        Assert.True(fffg.MaxPressure > fg.MaxPressure);
    }

    [Theory]
    [InlineData(0, 177, 0.5, 28, 0.047)]
    [InlineData(70, 0, 0.5, 28, 0.047)]
    [InlineData(70, 177, 0, 28, 0.047)]
    [InlineData(70, 177, 0.5, 0, 0.047)]
    [InlineData(70, 177, 0.5, 28, 0)]
    [InlineData(70, 177, 0.5, 1.4, 0.047)] // the charge column (1.46 in) fills the barrel
    [InlineData(double.NaN, 177, 0.5, 28, 0.047)]
    public void NoShot(double chargeGr, double bulletGr, double boreIn, double barrelIn, double kernelIn)
        => Assert.Null(BlackPowderModel.Run(chargeGr * Grain, bulletGr * Grain, boreIn * Inch, barrelIn * Inch, kernelIn * Inch));

    /// <summary>The 21 measured round-ball loads of BNP1's table (from the Blackpowder Reloading Manual; .36 39.5 in
    /// 65 gr, .50 29 in 177 gr, .45 24 in 133 gr, .50 28 in 177 gr; FFFg kernel 0.033 in, FFg 0.047 in): measured
    /// ft/s and the model's whole ft/s with BNP1's final settings. Friction as a constant 40 lb force (not
    /// a pressure) gives BNP1's own column on all 21 loads (two of them 1 ft/s apart): the .50 loads are
    /// the same either way. Before, as shipped: 1490 1633 1755 1954 / 1338 1465 1339 1438 1524 1600 1635 / 1450 1578
    /// 1685 1776 1655 / 1333 1458 1516 1591 1657 (mean −3.8%, mean |error| 4.1%, rms 4.5%, worst −8.5%).</summary>
    static readonly (double Bore, double Barrel, double Bullet, double Kernel, double Charge, int Measured, int Fps)[] Bnp1Loads =
    [
        (0.36, 39.5, 65, 0.033, 20, 1471, 1498), (0.36, 39.5, 65, 0.033, 25, 1653, 1666),
        (0.36, 39.5, 65, 0.033, 30, 1799, 1807), (0.36, 39.5, 65, 0.033, 40, 2023, 2033),
        (0.5, 29, 177, 0.033, 40, 1317, 1376), (0.5, 29, 177, 0.033, 50, 1482, 1520),
        (0.5, 29, 177, 0.047, 50, 1361, 1381), (0.5, 29, 177, 0.047, 60, 1491, 1493),
        (0.5, 29, 177, 0.047, 70, 1600, 1590), (0.5, 29, 177, 0.047, 80, 1721, 1674),
        (0.5, 29, 177, 0.047, 85, 1787, 1713),
        (0.45, 24, 133, 0.033, 40, 1488, 1510), (0.45, 24, 133, 0.033, 50, 1658, 1653),
        (0.45, 24, 133, 0.033, 60, 1776, 1771), (0.45, 24, 133, 0.033, 70, 1866, 1871),
        (0.45, 24, 133, 0.047, 75, 1768, 1740),
        (0.5, 28, 177, 0.033, 40, 1395, 1372), (0.5, 28, 177, 0.033, 50, 1545, 1514),
        (0.5, 28, 177, 0.047, 70, 1598, 1582), (0.5, 28, 177, 0.047, 80, 1680, 1666),
        (0.5, 28, 177, 0.047, 90, 1737, 1740),
    ];

    public static TheoryData<double, double, double, double, double, int, int> Bnp1Table()
    {
        var d = new TheoryData<double, double, double, double, double, int, int>();
        foreach (var r in Bnp1Loads) d.Add(r.Bore, r.Barrel, r.Bullet, r.Kernel, r.Charge, r.Measured, r.Fps);
        return d;
    }

    [Theory]
    [MemberData(nameof(Bnp1Table))]
    public void Bnp1Table_21Loads(double boreIn, double barrelIn, double bulletGr, double kernelIn, double chargeGr,
        int measured, int fps)
    {
        _ = measured;
        Assert.Equal(fps, Math.Round(Shot(chargeGr, bulletGr, boreIn, barrelIn, kernelIn).MuzzleVelocity / Fps));
    }

    /// <summary>Over all 21 measured loads: mean 0.0%, mean |error| 1.4%, rms 1.8%, worst +4.5% (.50 29 in, 40 gr
    /// FFFg), the numbers BNP1's settings give (out10).</summary>
    [Fact]
    public void Bnp1Table_21Loads_ErrorAgainstMeasured()
    {
        var e = Bnp1Loads.Select(r => 100 * (Shot(r.Charge, r.Bullet, r.Bore, r.Barrel, r.Kernel).MuzzleVelocity / Fps
            / r.Measured - 1)).ToList();
        Assert.Equal(21, e.Count);
        Assert.InRange(e.Average(), -0.05, 0.05);
        Assert.InRange(e.Average(Math.Abs), 1.35, 1.45);
        Assert.InRange(Math.Sqrt(e.Average(d => d * d)), 1.75, 1.85);
        Assert.InRange(e.MaxBy(Math.Abs), 4.45, 4.55);
    }

    /// <summary>The friction is a pressure: 40 lb on the .50 ball, about 204 psi, so a smaller bore sees less force.</summary>
    [Fact]
    public void Friction_IsFortyPoundsOnTheFiftyBall()
    {
        Assert.Equal(40 * 4.4482216152605, BlackPowderModel.FrictionPressure * Math.PI / 4 * Math.Pow(0.5 * Inch, 2), 1e-9);
        Assert.Equal(203.7, BlackPowderModel.FrictionPressure / Psi, 0.05);
    }

    /// <summary>A tiny charge in a long .36 barrel (60 in): the heat loss (eq. 7.32, uncapped, grows with travel) takes
    /// the gas energy before the muzzle. The gas stops pushing and the friction alone slows the ball to the muzzle
    /// (before BNP1's final settings, with no friction, the 39.5 in barrel did this at 2-3 gr). A larger charge is still
    /// faster, and the trace ends at the muzzle with no pressure left.</summary>
    [Theory]
    [InlineData(5, 302)]
    [InlineData(6, 493)]
    public void TinyCharge_GasSpentBeforeTheMuzzle_StillAShot(double chargeGr, int fps)
    {
        var trace = new List<BlackPowderPoint>();
        var s = BlackPowderModel.Run(chargeGr * Grain, 65 * Grain, 0.36 * Inch, 60 * Inch, 0.033 * Inch, trace: trace);
        Assert.NotNull(s);
        Assert.Equal(fps, Math.Round(s.MuzzleVelocity / Fps));
        Assert.True(s.MuzzleVelocity < Shot(7, 65, 0.36, 60, 0.033).MuzzleVelocity);
        Assert.Equal(s.MaxPressure, trace.Max(p => p.Pressure));
        Assert.Equal((s.MuzzleVelocity, 0.0), (trace[^1].Velocity, trace[^1].Pressure));
        Assert.True(trace[^1].Velocity < trace[^2].Velocity);   // the friction slows the ball after the gas is spent
        Assert.Equal(60 * Inch - chargeGr * Grain / BlackPowderModel.BulkDensity / (Math.PI / 4 * Math.Pow(0.36 * Inch, 2)),
            trace[^1].Travel, 1e-9);
        for (int i = 1; i < trace.Count; i++) Assert.True(trace[i].Time > trace[i - 1].Time);
    }

    /// <summary>Smaller still, the friction stops the ball in the barrel (the 39.5 in .36 at 1-2 gr, which gave 515 ft/s
    /// at 2 gr with no friction): no shot.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TinyCharge_FrictionStopsTheBall_NoShot(double chargeGr)
        => Assert.Null(BlackPowderModel.Run(chargeGr * Grain, 65 * Grain, 0.36 * Inch, 39.5 * Inch, 0.033 * Inch));

    /// <summary>BNP1's graphs: the run from ignition to the muzzle, time and travel rising, its peak and its end the
    /// shot's; asking for it does not change the shot.</summary>
    [Fact]
    public void Trace_RunsFromIgnitionToTheMuzzle_AndLeavesTheShotAlone()
    {
        var trace = new List<BlackPowderPoint>();
        var with = BlackPowderModel.Run(70 * Grain, Ball(0.490) * Grain, 0.5 * Inch, 28 * Inch, 0.047 * Inch, trace: trace)!;
        Assert.Equal(Shot(70, Ball(0.490), 0.5, 28, 0.047), with);
        Assert.True(trace.Count > 100);
        Assert.Equal((0.0, 0.0, 0.0), (trace[0].Time, trace[0].Travel, trace[0].Velocity));
        Assert.Equal(with.MuzzleVelocity, trace[^1].Velocity, 1e-9);
        Assert.Equal(with.MaxPressure, trace.Max(s => s.Pressure), with.MaxPressure * 1e-9);
        Assert.Equal(28 * Inch - 70 * Grain / BlackPowderModel.BulkDensity / (Math.PI / 4 * Math.Pow(0.5 * Inch, 2)), trace[^1].Travel, 1e-4);
        for (int i = 1; i < trace.Count; i++)
        {
            Assert.True(trace[i].Time > trace[i - 1].Time);
            Assert.True(trace[i].Travel >= trace[i - 1].Travel);
        }
    }
}
