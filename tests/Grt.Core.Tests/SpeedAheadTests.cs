// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>The main window's speed caution (outside review): measured strings well ahead of the model mean
/// the real pressure is higher than the figure shown.</summary>
public class SpeedAheadTests
{
    static readonly Settings S = new() { HalfNodes = true };
    const string Base = "000 6.5 CM 144 H4350";

    static ChronoVsSimResult R(params (double Kg, double Measured, double? Sim)[] rows) =>
        new(rows.Select(r => new ChronoVsSimRow("s", r.Kg, 3, r.Measured, 3, 8, r.Sim)).ToList(), null, rows.Length, null);

    const double Gr = SevenCreedmoorFixture.Grain;

    [Fact]
    public void Ahead_FiresPastTwoPercent_Only()
    {
        // the review's 25 Sherman MEGA: 188–203 ft/s (5.6–6.1 %) over the model, at 68.0–69.0 gr; the load at 68.5 gr
        var sherman = R((68.0 * Gr, 1025, 970), (68.5 * Gr, 1030, 972), (69.0 * Gr, 1036, 976));
        var fast = ChronoVsSim.Ahead(sherman, 68.5 * Gr);
        Assert.NotNull(fast);
        Assert.Equal(3, fast.Strings);
        Assert.InRange(fast.MeanPercent, 5.3, 5.8);   // of the measured speed
        Assert.Equal(68.0 * Gr, fast.MinChargeKg);
        Assert.Equal(69.0 * Gr, fast.MaxChargeKg);
        Assert.Equal(57.67, fast.MeanGapMs, 0.01);

        Assert.Null(ChronoVsSim.Ahead(R((0.0029, 960, 950), (0.003, 985, 970)), 0.003));   // ~1.3 %: noise of a good match
        Assert.Null(ChronoVsSim.Ahead(R((0.0029, 900, 950), (0.003, 920, 970)), 0.003));   // slower than the model
        Assert.Null(ChronoVsSim.Ahead(R((0.0029, 1000, null)), 0.0029));                   // no sim result
        Assert.Null(ChronoVsSim.Ahead(sherman, 0));                                        // no charge
        Assert.Equal(1, ChronoVsSim.Ahead(R((0.0029, 1000, 950), (0.003, 1010, null)), 0.0029)?.Strings);   // the rows that ran
    }

    /// <summary>The rule: the strings within 5 % of the load's charge, else the nearest one. Strings
    /// 44.0–45.8 gr with gaps rising 0.8 → 2.6 % (the review's 7 Creedmoor figures): at 44.0 gr all ten are comparable
    /// (mean 1.7 %, quiet); at 48.0 gr only 45.6 and 45.8 are (2.5 %, caution, that range in the text); far above, the
    /// nearest string alone.</summary>
    [Fact]
    public void Ahead_AveragesTheStringsNearTheLoadsCharge()
    {
        var rows = SevenCreedmoorFixture.Grains.Select((g, i) =>
        {
            double pct = 0.8 + 1.8 * i / 9, measured = 950;
            return (g * Gr, measured, (double?)(measured * (1 - pct / 100)));
        }).ToArray();
        var r = R(rows);
        Assert.Equal(10, ChronoVsSim.Comparable(r, 44.0 * Gr).Count);
        Assert.Null(ChronoVsSim.Ahead(r, 44.0 * Gr));
        Assert.Null(ChronoVsSim.Ahead(r, 45.8 * Gr));

        var top = ChronoVsSim.Ahead(r, 48.0 * Gr);
        Assert.NotNull(top);
        Assert.Equal(2, top.Strings);
        Assert.Equal(45.6 * Gr, top.MinChargeKg, 1e-12);
        Assert.Equal(45.8 * Gr, top.MaxChargeKg, 1e-12);
        Assert.Equal(2.5, top.MeanPercent, 0.01);

        var far = ChronoVsSim.Ahead(r, 60.0 * Gr);   // none within 5 %: the nearest string
        Assert.NotNull(far);
        Assert.Equal(1, far.Strings);
        Assert.Equal(45.8 * Gr, far.MinChargeKg, 1e-12);
        Assert.Equal(2.6, far.MeanPercent, 0.01);
    }

    /// <summary>The review's 7 Creedmoor on Gordon's model: no caution at any of its charges, since all ten strings are
    /// comparable to each and average under 2 %.</summary>
    [SampleFact]
    public void SevenCreedmoor_StaysQuiet()
    {
        var load = SevenCreedmoorFixture.Load(Repo.Load(Base));
        var r = ChronoVsSim.Compute(load, S, ChronoVsSim.Charges(load), TestContext.Current.CancellationToken);
        Assert.Equal(10, r.Matched);
        foreach (var g in SevenCreedmoorFixture.Grains)
        {
            Assert.Equal(10, ChronoVsSim.Comparable(r, g * Gr).Count);
            Assert.Null(ChronoVsSim.Ahead(r, g * Gr));
        }
        Assert.Null(ChronoVsSim.Ahead(load, S, 45.0 * Gr, TestContext.Current.CancellationToken));
    }

    /// <summary>The same strings 6 % faster (like the 25 Sherman's): the caution at the load's charge, and the workspace's
    /// outcome carries it without changing the result.</summary>
    [SampleFact]
    public void FastRifle_Cautions_AndTheResultIsTheSame()
    {
        var load = SevenCreedmoorFixture.Load(Repo.Load(Base), SevenCreedmoorFixture.MeanFps.Select(v => v * 1.06).ToList());
        double mc = LadderDriver.Compute(load, S).MainChargeKg;
        Assert.True(mc > 0);
        var a = ChronoVsSim.Ahead(load, S, mc, TestContext.Current.CancellationToken);
        Assert.NotNull(a);
        Assert.InRange(a.MeanPercent, 5, 8);

        var o = Workspace.Default(load, S, TestContext.Current.CancellationToken);
        Assert.Equal(a, o.Ahead);
        Assert.Equal(LadderDriver.Compute(load, S).Main.MaxPressure, o.Main.MaxPressure);
        Assert.Null(Workspace.Default(XDocLoad(), S, TestContext.Current.CancellationToken).Ahead);   // no strings, no caution
    }

    static System.Xml.Linq.XDocument XDocLoad() => SevenCreedmoorFixture.Bare(Repo.Load(Base));
}
