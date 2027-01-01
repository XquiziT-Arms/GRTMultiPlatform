// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Engine.Tests.Exterior;

using Grt.Engine.Exterior;

/// <summary>BC truing: speeds or drops flown by the trajectory solver at a known BC come back to that BC; noisy points
/// give the least-squares BC; inputs that can't be trued say why.</summary>
public sealed class BcTruingTests
{
    static readonly double Yd = Units.YardToM;

    /// <summary>.308 175 gr class, 2600 fps, 100 yd zero, standard air, a light crosswind.</summary>
    static ShotInputs Shot(bool g7, double bc) => new()
    {
        DragModel = BcTruing.Drag(g7, bc),
        MuzzleVelocity = 2600.0 * Units.FpsToMps,
        SightHeight = 1.5 * Units.InchToM,
        ZeroRange = 100 * Yd,
        MassKg = 175.0 * Units.GrainToKg,
        Atmosphere = Atmosphere.Standard,
        Wind = new Vec3(0, 0, -2.0),
        Ranges = [0.0],
    };

    static IReadOnlyList<TrajectoryRow> Fly(bool g7, double bc, params double[] yards) =>
        new Solver().Solve(Shot(g7, bc) with { Ranges = yards.Select(y => y * Yd).ToArray() }).Rows;

    [Theory]
    [InlineData(false, 0.505)]
    [InlineData(true, 0.243)]
    [InlineData(true, 0.320)]
    public void Speeds_RoundTrip(bool g7, double bc)
    {
        var rows = Fly(g7, bc, 0, 300, 600, 900);
        var points = rows.Select(r => new TruingPoint(r.RangeM, r.Velocity)).ToList();
        var outcome = BcTruing.FromSpeeds(Shot(g7, 0.5), g7, points);
        Assert.True(outcome.Ok, outcome.Problem.ToString());
        // a level flight stands in for the trajectory's slight arc: a few tenths of a per cent at most
        Assert.Equal(bc, outcome.Result!.Bc, bc * 0.003);
        Assert.True(outcome.Result.Rms < 0.5, $"rms {outcome.Result.Rms}");
        Assert.Equal(points[0].Value, outcome.Result.Fitted[0]);
    }

    [Theory]
    [InlineData(false, 0.505)]
    [InlineData(true, 0.243)]
    public void Speeds_TwoDistances_NotFromTheMuzzle(bool g7, double bc)
    {
        var rows = Fly(g7, bc, 100, 700);
        var outcome = BcTruing.FromSpeeds(Shot(g7, 0.5), g7,
            [new TruingPoint(rows[1].RangeM, rows[1].Velocity), new TruingPoint(rows[0].RangeM, rows[0].Velocity)]);
        Assert.True(outcome.Ok);
        Assert.Equal(bc, outcome.Result!.Bc, bc * 0.003);
    }

    [Theory]
    [InlineData(false, 0.505, true)]
    [InlineData(false, 0.505, false)]
    [InlineData(true, 0.243, true)]
    [InlineData(true, 0.243, false)]
    public void Drops_RoundTrip(bool g7, double bc, bool angular)
    {
        var rows = Fly(g7, bc, 600, 800, 1000);
        var points = rows.Select(r => new TruingPoint(r.RangeM, angular ? r.ElevationMil * BcTruing.MilRad : -r.DropM)).ToList();
        var outcome = BcTruing.FromDrops(Shot(g7, 0.4), g7, points, angular);
        Assert.True(outcome.Ok, outcome.Problem.ToString());
        Assert.Equal(bc, outcome.Result!.Bc, bc * 1e-4);
        for (int i = 0; i < points.Count; i++) Assert.Equal(points[i].Value, outcome.Result.Fitted[i], 1e-5);
    }

    [Fact]
    public void Drops_OnePoint_InMoa()
    {
        var row = Fly(true, 0.271, 1000)[0];
        double moa = row.ElevationMoa;
        var outcome = BcTruing.FromDrops(Shot(true, 0.2), true,
            [new TruingPoint(row.RangeM, BcTruing.DropToBase(moa, TruingDropUnit.Moa))], angular: true);
        Assert.True(outcome.Ok);
        Assert.Equal(0.271, outcome.Result!.Bc, 0.271 * 1e-4);
        Assert.Equal(moa, BcTruing.DropFromBase(outcome.Result.Fitted[0], TruingDropUnit.Moa), 1e-6);
    }

    [Fact]
    public void Speeds_Noisy_LeastSquares()
    {
        const double bc = 0.243;
        var rows = Fly(true, bc, 0, 200, 400, 600, 800, 1000);
        double[] noise = [0, 3, -4, 2, -3, 4];   // m/s, as a radar's scatter
        var points = rows.Select((r, i) => new TruingPoint(r.RangeM, r.Velocity + noise[i])).ToList();
        var outcome = BcTruing.FromSpeeds(Shot(true, 0.5), true, points);
        Assert.True(outcome.Ok);
        Assert.Equal(bc, outcome.Result!.Bc, bc * 0.02);
        Assert.InRange(outcome.Result.Rms, 0.5, 5.0);
        // the least-squares BC lies between the BCs each far speed alone gives
        var singles = points.Skip(1).Select(p => BcTruing.FromSpeeds(Shot(true, 0.5), true, [points[0], p]).Result!.Bc).ToList();
        Assert.InRange(outcome.Result.Bc, singles.Min(), singles.Max());
        Assert.True(singles.Max() - singles.Min() > 1e-3, "the noise should move the single-point answers apart");
    }

    [Fact]
    public void Drops_Noisy_LeastSquares_BetweenTheSinglePointAnswers()
    {
        const double bc = 0.505;
        var rows = Fly(false, bc, 500, 700, 900, 1100);
        double[] noise = [0.0002, -0.0003, 0.0002, -0.0001];   // rad, a click or so
        var points = rows.Select((r, i) => new TruingPoint(r.RangeM, r.ElevationMil * BcTruing.MilRad + noise[i])).ToList();
        var all = BcTruing.FromDrops(Shot(false, 0.4), false, points, angular: true);
        Assert.True(all.Ok);
        var singles = points.Select(p => BcTruing.FromDrops(Shot(false, 0.4), false, [p], angular: true).Result!.Bc).ToList();
        Assert.InRange(all.Result!.Bc, singles.Min(), singles.Max());
        Assert.Equal(bc, all.Result.Bc, bc * 0.03);
        Assert.True(all.Result.Rms > 0);
    }

    [Fact]
    public void Speeds_BadInputs()
    {
        var shot = Shot(true, 0.3);
        Assert.Equal(TruingProblem.TooFew, BcTruing.FromSpeeds(shot, true, [new(0, 800)]).Problem);
        Assert.Equal(TruingProblem.TooFew, BcTruing.FromSpeeds(shot, true, []).Problem);
        var notSlower = BcTruing.FromSpeeds(shot, true, [new(0, 800), new(500, 820)]);
        Assert.Equal(TruingProblem.NotSlower, notSlower.Problem);
        Assert.Equal(1, notSlower.Point);
        Assert.Equal(TruingProblem.NotSlower, BcTruing.FromSpeeds(shot, true, [new(0, 800), new(500, 800)]).Problem);
        var same = BcTruing.FromSpeeds(shot, true, [new(0, 800), new(300, 700), new(300, 690)]);
        Assert.Equal(TruingProblem.SameRange, same.Problem);
        Assert.Equal(TruingProblem.BadPoint, BcTruing.FromSpeeds(shot, true, [new(0, 800), new(-5, 700)]).Problem);
        Assert.Equal(TruingProblem.BadPoint, BcTruing.FromSpeeds(shot, true, [new(0, 800), new(300, double.NaN)]).Problem);
        Assert.Equal(TruingProblem.BadPoint, BcTruing.FromSpeeds(shot, true, [new(0, 800), new(300, 0)]).Problem);
        // barely slower over a long way (no BC up to the top is that slippery), and far too slow (none that draggy)
        Assert.Equal(TruingProblem.NoSolution, BcTruing.FromSpeeds(shot, true, [new(0, 800), new(1000, 799)]).Problem);
        Assert.Equal(TruingProblem.NoSolution, BcTruing.FromSpeeds(shot, true, [new(0, 800), new(10, 100)]).Problem);
    }

    [Fact]
    public void Drops_BadInputs()
    {
        var shot = Shot(false, 0.5);
        Assert.Equal(TruingProblem.TooFew, BcTruing.FromDrops(shot, false, [], angular: true).Problem);
        var inside = BcTruing.FromDrops(shot, false, [new(500, 0.003), new(80, 0.0001)], angular: true);
        Assert.Equal(TruingProblem.InsideZero, inside.Problem);
        Assert.Equal(1, inside.Point);
        Assert.Equal(TruingProblem.InsideZero, BcTruing.FromDrops(shot, false, [new(100 * Yd, 0.001)], angular: true).Problem);
        Assert.Equal(TruingProblem.NotBelow, BcTruing.FromDrops(shot, false, [new(500, -0.003)], angular: true).Problem);
        Assert.Equal(TruingProblem.NotBelow, BcTruing.FromDrops(shot, false, [new(500, 0)], angular: false).Problem);
        Assert.Equal(TruingProblem.SameRange, BcTruing.FromDrops(shot, false, [new(500, 0.003), new(500, 0.004)], angular: true).Problem);
        Assert.Equal(TruingProblem.BadPoint, BcTruing.FromDrops(shot, false, [new(500, 0.9)], angular: true).Problem);
        Assert.Equal(TruingProblem.BadPoint, BcTruing.FromDrops(shot, false, [new(6000, 0.003)], angular: true).Problem);
        // a drop smaller than any BC gives (a vacuum would nearly do it), and one larger than the draggiest bullet's
        Assert.Equal(TruingProblem.NoSolution, BcTruing.FromDrops(shot, false, [new(1000, 0.0005)], angular: true).Problem);
        Assert.Equal(TruingProblem.NoSolution, BcTruing.FromDrops(shot, false, [new(300, 0.45)], angular: true).Problem);
    }

    [Fact]
    public void Units_RoundTrip()
    {
        foreach (var u in Enum.GetValues<TruingDropUnit>())
            Assert.Equal(12.5, BcTruing.DropFromBase(BcTruing.DropToBase(12.5, u), u), 1e-12);
        Assert.Equal(0.001, BcTruing.DropToBase(1, TruingDropUnit.Mil), 1e-15);
        Assert.Equal(Math.PI / 10800, BcTruing.DropToBase(1, TruingDropUnit.Moa), 1e-15);
        Assert.Equal(0.0254, BcTruing.DropToBase(1, TruingDropUnit.Inch), 1e-15);
        Assert.Equal(0.01, BcTruing.DropToBase(1, TruingDropUnit.Cm), 1e-15);
        Assert.True(BcTruing.Angular(TruingDropUnit.Moa) && BcTruing.Angular(TruingDropUnit.Mil));
        Assert.False(BcTruing.Angular(TruingDropUnit.Inch) || BcTruing.Angular(TruingDropUnit.Cm));
    }
}
