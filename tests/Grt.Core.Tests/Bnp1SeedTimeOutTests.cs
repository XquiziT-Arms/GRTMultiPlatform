// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>A BNP1 run that hits the time limit (the bullet never leaves the barrel) is its own outcome, and the seed
/// counts it as "too slow" rather than giving up.</summary>
public sealed class Bnp1SeedTimeOutTests
{
    static Result Bnp1(double timeLimit)
    {
        var (w, p) = GrtLoad.Parse(XDocument.Load(Repo.Load("006 ")));
        var s = new Bnp1Solver(w, p, new Bnp1Powder(Bnp1Model.DefaultBase(p.Qex), p.Ba, true), new Bnp1Options(TimeLimit: timeLimit));
        s.ComputeMain();
        return s.R;
    }

    [SampleFact]
    public void TimeLimit_SetsTimedOut_AndInvalidPressure()
    {
        var r = Bnp1(1e-5);   // far shorter than the barrel time
        Assert.True(r.Bnp1TimedOut);
        Assert.True(r.invalidPressure);
    }

    [SampleFact]
    public void NormalRun_IsNotTimedOut()
    {
        var r = Bnp1(0.02);
        Assert.False(r.Bnp1TimedOut);
        Assert.True(r.MuzzleVelocity > 0);
    }

    [Fact]
    public void Seed_CountsTimeOutAsTooSlow()
    {
        Assert.Equal(-1, Bnp1PowderStore.Outcome(new Result { invalidPressure = true, Bnp1TimedOut = true }, 900));
        Assert.Null(Bnp1PowderStore.Outcome(new Result { invalidPressure = true }, 900));   // other pressure failures still fail
        Assert.Null(Bnp1PowderStore.Outcome(new Result { invalidPropellant = true }, 900));
        Assert.Equal(-1, Bnp1PowderStore.Outcome(new Result { invalidData = true }, 900));
        Assert.Equal(0.1, Bnp1PowderStore.Outcome(new Result { MuzzleVelocity = 990 }, 900)!.Value, 9);
    }
}
