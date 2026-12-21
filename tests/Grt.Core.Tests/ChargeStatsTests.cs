// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public class ChargeStatsTests
{
    const double Ft = 0.3048;

    static Charge C(params double[] fps) => new("c", 0.003, "", true, fps.Select(v => new Shot("", v * Ft, 0, "")).ToList());

    [Fact]
    public void Velocity_AvgSdEsMinMax_LikeGrt()
    {
        var s = ChargeStats.For(C(2650.3, 2647.3, 2655.2), null)!.Velocity;
        Assert.Equal(2650.9, s.Avg / Ft, 1);
        Assert.Equal(4.0, s.Sd!.Value / Ft, 1);
        Assert.Equal(7.9, s.Es / Ft, 1);
        Assert.Equal(2647.3, s.Min / Ft, 1);
        Assert.Equal(2655.2, s.Max / Ft, 1);
        Assert.Equal(0, s.Delta);
    }

    [Fact]
    public void Delta_IsThisAvgMinusPreviousAvg()
    {
        var s = ChargeStats.For(C(2749.6, 2769.6), C(2650.3, 2647.3, 2655.2))!.Velocity;
        Assert.Equal(108.7, s.Delta / Ft, 1);
    }

    /// <summary>GRT's ComputeShots: a shot with v ≤ 0 drops out of the statistics.</summary>
    [Fact]
    public void ZeroVelocity_IsLeftOut()
    {
        var s = ChargeStats.For(C(2650.3, 0, 2655.2), null)!.Velocity;
        Assert.Equal(2652.75, s.Avg / Ft, 2);
        Assert.Equal(2650.3, s.Min / Ft, 1);
    }

    [Fact]
    public void OneShot_SdIsNull()
    {
        Assert.Null(ChargeStats.For(C(2650.3), null)!.Velocity.Sd);
    }

    [Fact]
    public void NoShots_IsNull()
    {
        Assert.Null(ChargeStats.For(C(), null));
    }

    [Fact]
    public void PreviousWithoutShots_DeltaIsZero()
    {
        Assert.Equal(0, ChargeStats.For(C(2650.3), C())!.Velocity.Delta);
    }

    [Fact]
    public void Pressure_HasItsOwnStats()
    {
        var c = new Charge("c", 0.003, "", true, [new Shot("", 800, 3000, ""), new Shot("", 800, 3100, "")]);
        var p = ChargeStats.For(c, null)!.Pressure;
        Assert.Equal((3050.0, 100.0, 3000.0, 3100.0), (p.Avg, p.Es, p.Min, p.Max));
    }

    static Charge P(params double[] bar) => new("c", 0.003, "", true, bar.Select(b => new Shot("", 800, b, "")).ToList());

    /// <summary>A shot with no pressure reading (0 bar) is left out of the pressure stats, as a 0 speed is (3500, 3600
    /// and 0 bar showed avg 2367 and SD 2050).</summary>
    [Fact]
    public void ZeroPressure_IsLeftOut()
    {
        var p = ChargeStats.For(P(3500, 3600, 0), null)!.Pressure;
        Assert.Equal(3550, p.Avg, 9);
        Assert.Equal(Math.Sqrt(5000), p.Sd!.Value, 9);   // ~70.7
        Assert.Equal((100.0, 3500.0, 3600.0), (p.Es, p.Min, p.Max));
    }

    [Fact]
    public void ZeroPressure_IsLeftOutOfTheNextDelta()
    {
        Assert.Equal(100, ChargeStats.For(P(3650), P(3500, 0, 3600))!.Pressure.Delta, 9);
    }

    [Fact]
    public void NoPressures_NoPressureStats_AndTheNextDeltaIsZero()
    {
        var none = P(0, 0);
        var st = ChargeStats.For(none, P(3500))!;
        Assert.Equal(new Stat(0, null, 0, 0, 0, 0), st.Pressure);
        Assert.Equal(800, st.Velocity.Avg, 9);
        Assert.Equal(0, ChargeStats.For(P(3500), none)!.Pressure.Delta);
    }

    static Shot S(double ms, bool excluded = false) => new("", ms, 0, "", excluded);

    [Fact]
    public void ExcludedShots_AreLeftOutOfTheStats()
    {
        var st = ChargeStats.For(new Charge("c", 0, "", true, [S(800), S(810), S(900, excluded: true)]), null)!;
        Assert.Equal(805, st.Velocity.Avg, 9);
        Assert.Equal(10, st.Velocity.Es, 9);
        Assert.Equal(800, st.Velocity.Min, 9);
        Assert.Equal(810, st.Velocity.Max, 9);
        Assert.Equal(Math.Sqrt(50), st.Velocity.Sd!.Value, 9);
    }

    [Fact]
    public void ExcludedShots_AreLeftOutOfTheNextDelta()
    {
        var prev = new Charge("a", 0, "", true, [S(800), S(900, excluded: true)]);
        var st = ChargeStats.For(new Charge("b", 0, "", true, [S(820)]), prev)!;
        Assert.Equal(20, st.Velocity.Delta, 9);
    }

    [Fact]
    public void AllShotsExcluded_NoStats_NextDeltaIsZero()
    {
        var all = new Charge("a", 0, "", true, [S(800, excluded: true)]);
        Assert.Null(ChargeStats.For(all, null));
        Assert.Equal(0, ChargeStats.For(new Charge("b", 0, "", true, [S(820)]), all)!.Velocity.Delta);
    }
}
