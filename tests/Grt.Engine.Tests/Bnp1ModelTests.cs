// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Engine.Tests;

/// <summary>BNP1 mode: the pure formulas and constants.</summary>
public sealed class Bnp1ModelTests
{
    [Fact]
    public void Constants_ByBase()
    {
        Assert.Equal(1.24, Bnp1Model.K(Bnp1Base.Single));
        Assert.Equal(1.22, Bnp1Model.K(Bnp1Base.Double));
        Assert.Equal(909e3, Bnp1Model.Force(Bnp1Base.Single));
        Assert.Equal(984e3, Bnp1Model.Force(Bnp1Base.Double));
    }

    [Fact]
    public void T0_MatchesBnp1()
    {
        Assert.Equal(2515, Bnp1Model.T0(Bnp1Base.Single), 0);
        Assert.Equal(2722, Bnp1Model.T0(Bnp1Base.Double), 0);
    }

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(0.5, 1.0795)]
    [InlineData(0.6, 1.0681)]
    [InlineData(0.999999, 0.046)]
    public void FormFunction_Values(double z, double f) => Assert.Equal(f, Bnp1Model.FormFunction(z), 3);

    [Fact]
    public void FormFunction_ZeroAtAndAfterAllBurnt() => Assert.Equal(0, Bnp1Model.FormFunction(1.0));

    [Fact]
    public void PressureRatio_OneAtShotStart()
        => Assert.Equal(1, Bnp1Model.PressureRatio(0.0029, 0.01134, 4.8e-5, 0, 0, 0), 12);

    [Fact]
    public void PressureRatio_LagrangeAfterAllBurnt()
        => Assert.Equal(1 / (1 + 0.0029 / (2 * 0.01134)), Bnp1Model.PressureRatio(0.0029, 0.01134, 4.8e-5, 800, 0, 1), 12);

    [Fact]
    public void HeatLoss_ZeroAtZeroTravel() => Assert.Equal(0, Bnp1Model.HeatLoss(2515, 0, 0.00782, 0.0029));

    [Fact]
    public void HeatLoss_308_SiValue()   // documents the open units question (spec "Open")
        => Assert.InRange(Bnp1Model.HeatLoss(2515, 0.6, 0.00782, 0.0029), 1700, 1900);

    /// <summary>The book's eq 7.32 scales with (T0 − 1.8·wall): a warmer barrel loses less heat; 0 °C is the default.</summary>
    [Fact]
    public void HeatLoss_FollowsWallTemperature()
    {
        double cold = Bnp1Model.HeatLoss(2515, 0.6, 0.00782, 0.0029);
        Assert.Equal(cold, Bnp1Model.HeatLoss(2515, 0.6, 0.00782, 0.0029, 273), 12);
        double warm = Bnp1Model.HeatLoss(2515, 0.6, 0.00782, 0.0029, 294.15);
        Assert.Equal((2515 - 1.8 * 294.15) / (2515 - 1.8 * 273), warm / cold, 12);
    }

    /// <summary>Kolbe's bore friction (from the book): F = 2.5·m·s/(D·ρ) in lb, with m in lb,
    /// D in inches, ρ in lb/in³ and s = 100 psi for a thin copper jacket over lead. The SI function must agree.</summary>
    [Fact]
    public void FrictionForce_MatchesBookFormulaInPounds()
    {
        double mLb = 155 / 7000.0, dIn = 0.308;
        double rhoLbIn3 = 0.376;   // BNP1: copper jacketed lead
        Assert.Equal(Bnp1Model.JacketedLeadDensity, rhoLbIn3 * 27679.9047, 3);   // lb/in³ → kg/m³
        double lbf = 2.5 * mLb * 100 / (dIn * rhoLbIn3);
        double newtons = Bnp1Model.FrictionForce(155 * 6.479891e-5, dIn * 0.0254);
        Assert.Equal(lbf * 4.4482216152605, newtons, 6);
        Assert.InRange(newtons, 190, 215);   // about 45 lbf, ~42 bar on a .308 bore
    }

    /// <summary>Kolbe's shot start (from the book), psi: 4·e·N·L·(tan t + u)·[b/(a + b)]/D. The book's
    /// .308 Win example (D .308, L .300, e 10,000, N 1.12, u 0.2, t 1.75°, 4 grooves a .176, b .065 in) states 2790 psi;
    /// the formula itself gives 2713 (asked BNP1). Our default uses that example's proportions for every calibre.</summary>
    [Fact]
    public void ShotStart_IsPmaxsJacketedLeadValue()   // BNP1: P-Max online, jacketed lead 3500 psi
        => Assert.Equal(3500 * 6894.757293168, Bnp1Model.ShotStartPressure, 3);

    [Fact]
    public void FrictionForce_ScalesWithBulletVolumeOverBore()
        => Assert.Equal(2 * Bnp1Model.FrictionForce(0.01, 0.00782), Bnp1Model.FrictionForce(0.02, 0.00782), 9);

    [Theory]
    [InlineData(3787.5, Bnp1Base.Single)]
    [InlineData(4099.9, Bnp1Base.Single)]
    [InlineData(4100, Bnp1Base.Double)]
    public void DefaultBase_ByQex(double qex, Bnp1Base b) => Assert.Equal(b, Bnp1Model.DefaultBase(qex));
}
