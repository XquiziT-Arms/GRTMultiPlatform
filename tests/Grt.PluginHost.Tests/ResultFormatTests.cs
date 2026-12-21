// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;
using Xunit;

namespace Grt.PluginHost.Tests;

public class ResultFormatTests
{
    [SampleTheory]
    [MemberData(nameof(Refs.Names), MemberType = typeof(Refs))]
    public void EngineOutput_FormatsLikeGrt(string name)
    {
        var re = Refs.Load(name);
        var r = Solver.Run(Refs.LoadPath(name), new Settings { HalfNodes = true });

        var fails = Refs.CompareSummary(re["summary"]!.AsObject(), ResultFormat.Summary(r));
        fails.AddRange(Refs.ComparePoints(re["points"]!.AsArray(), r.Points.Select(ResultFormat.Point).ToList()));

        Assert.True(fails.Count == 0, string.Join("\n", fails));
    }

    [Fact]
    public void Summary_UsesGrtFormats()
    {
        var r = new Result
        {
            Ekin = 4089.6, RecoilForce = 9.96349, RecoilImpulse = 15.5449, MaxPressure = 3902.4568725313629,
            MuzzleTime = 1.5, Pmax10Time = 0.25, BurnoutPressure = 760, PointIdxPmax = 162,
            OptimalBarrelTimeNode = "#4 ½", BurnoutInBarrel = true, RecoilAcceleration = 998.364,
        };
        var s = ResultFormat.Summary(r);
        Assert.Equal("4090 J", (string?)s["Ekin"]);
        Assert.Equal("9.963 kN", (string?)s["RecoilForce"]);
        Assert.Equal("15.54 Ns", (string?)s["RecoilImpulse"]);
        Assert.Equal("998.36 m/s²", (string?)s["RecoilAcceleration"]);
        Assert.Equal("3902.4568725313629 bar", (string?)s["MaxPressure"]);
        Assert.Equal("1.25 ms", (string?)s["BulletLeadTime10Pmax"]);
        Assert.Equal("760 bar", (string?)s["BurnoutPressure"]);
        Assert.Equal("162", (string?)s["PointIdxPmax"]);
        Assert.Equal("#4 ½", (string?)s["OptimalBarrelTimeNode"]);
        Assert.Equal("true", (string?)s["BurnoutInBarrel"]);
        Assert.Equal("false", (string?)s["PropellantChargeOverFill"]);
        Assert.Equal(48, s.Count);
    }

    [Fact]
    public void Summary_Leakage_LastKey_AsGrtsJsonValue()
    {
        var r = new Result();
        r.Leakage.Add(new Leak { Type = Leak.Gap, Name = "A", Position = 0.050514, Width = 0.00015 });
        r.Leakage.Add(new Leak { Type = Leak.HoleSquare, Name = "B c", Descr = "d", Position = 0.3, Width = 0.002, Height = 0.003 });
        var s = ResultFormat.Summary(r);
        Assert.Equal("Leakage", s.Last().Key);
        Assert.Equal(
            """[{"type":"0%20Cylinder%20gap","name":"A","descr":"","position":"50.51 mm","width":"0.15 mm","height":"0.00 mm"},"""
            + """{"type":"2%20Square%20hole","name":"B%20c","descr":"d","position":"300.00 mm","width":"2.00 mm","height":"3.00 mm"}]""",
            s["Leakage"]!.ToJsonString());
    }

    [Fact]
    public void Summary_NoLeakage_NoKey() => Assert.False(ResultFormat.Summary(new Result()).ContainsKey("Leakage"));

    [Fact]
    public void Point_UsesGrtFormats()
    {
        var p = ResultFormat.Point(new ResultPoint { xp = 0.0625, z = 0.25, pressure = 274.75, velocity = 7.5, energy = 0.125, time = 0 });
        Assert.Equal(new[] { "x", "z", "p", "v", "e", "t" }, p.Select(kv => kv.Key));
        Assert.Equal("62.5", (string?)p["x"]);
        Assert.Equal("0.25", (string?)p["z"]);
        Assert.Equal("274.75", (string?)p["p"]);
        Assert.Equal("0", (string?)p["t"]);
    }
}
