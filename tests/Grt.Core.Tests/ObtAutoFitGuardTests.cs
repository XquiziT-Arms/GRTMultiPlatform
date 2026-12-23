// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Auto Fit's safety guard (outside review): a fit that matches the speeds by moving Ba, a0 or k a
/// long way, or that lowers the predicted pressure while it raises the speed, must not be called a good fit.</summary>
public class ObtAutoFitGuardTests
{
    static readonly Settings S = new() { HalfNodes = true };
    const string Base = "000 6.5 CM 144 H4350";

    [Theory]
    // 25 Sherman MEGA (the review's sensible fit): Ba +2.2 %, a0 +2.6 %, k +1.4 %
    [InlineData("Ba", 0.60, 0.6132, false)]
    [InlineData("a0", 1.50, 1.539, false)]
    [InlineData("k", 1.23, 1.2472, false)]
    // 7 Creedmoor (the review's runaway fit): Ba −39.9 %, a0 +367.9 %, k +5.5 %
    [InlineData("Ba", 0.5221, 0.3138, true)]
    [InlineData("a0", 2.0027, 9.371, true)]
    [InlineData("k", 1.2409, 1.3092, true)]
    // a0 is measured on 1 + a0: near 0 (or below) a small step isn't a huge percent
    [InlineData("a0", 0.02, 0.30, false)]
    [InlineData("a0", -0.36, 0.05, true)]
    // z1, z2 are anchored by measured pressures: not limited
    [InlineData("z1", 0.4, 0.8, false)]
    public void FarMove_Limits(string name, double before, double after, bool far) =>
        Assert.Equal(far, ObtAutoFit.FarMove(name, before, after));

    static AutoFitPoint P(double kg, double ms, double bar) =>
        new(new AutoFitString("s", kg, 0, ms, null), ms, bar);

    static AutoFitCheck C(params AutoFitPoint[] p) => new(p, p.Length, 0, 0, 1, true, true);

    [Fact]
    public void Caution_PressureFellAsSpeedRose_AtTheTopTickedCharge()
    {
        var before = C(P(0.0028, 930, 4000), P(0.0029, 950, 4400), P(0.0030, 970, 4800));
        var fell = C(P(0.0028, 935, 3800), P(0.0029, 960, 4100), P(0.0030, 990, 4300));
        var c = ObtAutoFit.Caution(before, fell, new HashSet<int> { 0, 1 }, []);
        Assert.Same(before.Points[1], c.TopBefore);   // the top *ticked* charge, not the top charge
        Assert.True(c.PressureFellAsSpeedRose);
        Assert.True(c.Any);
        Assert.False(c.MovedFar);

        var rose = C(P(0.0028, 935, 4050), P(0.0029, 960, 4500), P(0.0030, 990, 4950));
        Assert.False(ObtAutoFit.Caution(before, rose, new HashSet<int> { 0, 1, 2 }, []).Any);
        var slower = C(P(0.0028, 925, 3900), P(0.0029, 940, 4200), P(0.0030, 960, 4600));
        Assert.False(ObtAutoFit.Caution(before, slower, new HashSet<int> { 0, 1, 2 }, []).Any);   // slower and lower agree
    }

    /// <summary>The review's case: the suggested strings fit to within the goal, but by Ba −38 %, a0 +299 % and k +5 %,
    /// and the predicted peak pressure falls as the speed rises. The guard fires on both counts.</summary>
    [SampleFact(Timeout = 300000)]
    public void SevenCreedmoor_RunawayFit_TripsTheGuard()
    {
        var ct = TestContext.Current.CancellationToken;
        var load = SevenCreedmoorFixture.Load(Repo.Load(Base));
        var original = PowderModel.From(load);
        var strings = ObtAutoFit.Strings(load, 0, 0, 0);
        var all = Enumerable.Range(0, strings.Count).ToHashSet();
        var before = ObtAutoFit.Check(original, load, strings, all, S, ct);
        Assert.All(before.Points, p => Assert.NotNull(p.SimBar));
        var ticked = ObtAutoFit.SuggestRange(before.Points);

        var fit = ObtAutoFit.Fit(original, load, strings, ticked, S, null, ct);
        var after = ObtAutoFit.Check(fit.Model, load, strings, ticked, S, ct);
        Assert.True(after.Close);   // without the guard: "Good fit"

        var c = ObtAutoFit.Caution(original, fit.Model, before, after, ticked);
        Assert.True(c.Any);
        Assert.True(c.MovedFar);
        Assert.Contains(c.FarMoves, m => m.Name == "a0");
        Assert.Contains(c.FarMoves, m => m.Name == "Ba");
        Assert.True(c.PressureFellAsSpeedRose);
        Assert.True(c.TopAfter!.SimBar < c.TopBefore!.SimBar * 0.95);
    }

    /// <summary>Strings shot with the same powder 4 % quicker (Ba): the fit has a short way to go, every value stays
    /// inside its limit, the pressure goes up with the speed, and it is still a good fit.</summary>
    [SampleFact(Timeout = 300000)]
    public void SmallFit_PassesTheGuard()
    {
        var ct = TestContext.Current.CancellationToken;
        var original = PowderModel.From(SevenCreedmoorFixture.Bare(Repo.Load(Base)));
        var load = SevenCreedmoorFixture.ShotWith(Repo.Load(Base), original.With("Ba", original.Get("Ba") * 1.04), S);
        var strings = ObtAutoFit.Strings(load, 0, 0, 0);
        var ticked = Enumerable.Range(0, strings.Count).ToHashSet();
        var before = ObtAutoFit.Check(original, load, strings, ticked, S, ct);

        var fit = ObtAutoFit.Fit(original, load, strings, ticked, S, null, ct);
        var after = ObtAutoFit.Check(fit.Model, load, strings, ticked, S, ct);
        Assert.True(after.Close);
        var c = ObtAutoFit.Caution(original, fit.Model, before, after, ticked);
        Assert.False(c.Any, string.Join(", ", ObtAutoFit.Changes(original, fit.Model).Select(m => $"{m.Name} {m.Before}→{m.After}")));
        Assert.True(c.TopAfter!.SimMs > c.TopBefore!.SimMs);
        Assert.True(c.TopAfter.SimBar > c.TopBefore.SimBar);
    }
}
