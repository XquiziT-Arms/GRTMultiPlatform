// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>The calibration chart's drag handles.</summary>
public class PowderCalibrationHandlesTests
{
    static PowderModel M(double ba = 0.5, double a0 = 0.3, double z1 = 0.4, double z2 = 0.8) =>
        new PowderModel(new XElement("propellant",
            new XElement("input", new XAttribute("name", "mname"), new XAttribute("value", "Hodgdon")),
            new XElement("input", new XAttribute("name", "pname"), new XAttribute("value", "H4350"))))
        .With("Ba", ba).With("a0", a0).With("a1", 0.3051).With("z1", z1).With("z2", z2);

    static double Prog(PowderModel m) => m.Get("Ba") * new Propellant { a0 = m.Get("a0") }.PhiProg(m.Get("z1"));

    [Theory, InlineData(0.01, 0.1), InlineData(25, 20), InlineData(3.3, 3.3)]
    public void DragBa_Clamps(double input, double expected) =>
        Assert.Equal(expected, PowderCalibrationHandles.DragBa(M(), input).Get("Ba"), 12);

    [Fact]
    public void DragZ1_KeepsGapBelowZ2() =>
        Assert.Equal(0.55, PowderCalibrationHandles.DragZ1(M(z2: 0.6), 0.9, null).Get("z1"), 12);

    [Fact]
    public void DragZ1_NeverAbove094() =>
        Assert.Equal(0.94, PowderCalibrationHandles.DragZ1(M(z2: 0.999), 0.99, null).Get("z1"), 12);

    [Fact]
    public void DragZ1_MoveOnly_KeepsA0() =>
        Assert.Equal(0.3, PowderCalibrationHandles.DragZ1(M(), 0.5, null).Get("a0"), 12);

    [Theory, InlineData(0.62), InlineData(0.45), InlineData(0.9)]
    public void DragZ1_StepsA0ToMeetTarget(double target)
    {
        var m = PowderCalibrationHandles.DragZ1(M(), 0.5, target);
        Assert.Equal(0.5, m.Get("z1"), 12);
        var a0 = m.Get("a0");
        Assert.InRange(a0, -0.9, 99);
        var oneStep = Math.Abs(Prog(m.With("a0", a0 + 0.0005)) - Prog(m));
        Assert.True(Math.Abs(Prog(m) - target) <= oneStep, $"{Prog(m)} vs {target}, step {oneStep}");
    }

    [Fact]
    public void DragZ1_TargetOutOfReach_StopsAtTheLimit() =>
        Assert.Equal(-0.9, PowderCalibrationHandles.DragZ1(M(), 0.5, 0.0001).Get("a0"), 9);

    [Fact]
    public void DragZ2_KeepsGapAboveZ1()
    {
        Assert.Equal(0.55, PowderCalibrationHandles.DragZ2(M(z1: 0.5), 0.52).Get("z2"), 12);
        Assert.Equal(0.999, PowderCalibrationHandles.DragZ2(M(z1: 0.5), 1.2).Get("z2"), 12);
    }

    [Fact]
    public void Points_AreTheChartsHandles()
    {
        var m = M();
        var pts = PowderCalibrationHandles.Points(m);
        Assert.Equal(["Ba", "z1", "z2"], pts.Select(p => p.Name));
        Assert.Equal((0, 0.5), (pts[0].X, pts[0].Y));
        Assert.Equal(0.4, pts[1].X);
        Assert.Equal(Prog(m), pts[1].Y, 12);
        Assert.Equal(0.8, pts[2].X);
        var p = new Propellant { Ba = 0.5, a0 = 0.3, a1 = 0.3051, z1 = 0.4, z2 = 0.8 };
        p.AutoCompute_zb();
        Assert.Equal(0.5 * p.PhiDeg(0.8), pts[2].Y, 12);
    }
}
