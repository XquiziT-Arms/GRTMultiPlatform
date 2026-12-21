// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

using Xunit;

namespace Grt.Engine.Tests.Exterior;

using Grt.Engine.Exterior;

/// <summary>strelok Vec3Test, StandardDragTest, CustomDragCurveTest.</summary>
public sealed class MathAndDragTests
{
    private static readonly DragTable Synthetic = DragTable.Parse("mach,cd\n0.0,0.200\n1.0,0.400\n3.0,0.300\n", "synthetic.csv");

    [Fact]
    public void VectorArithmeticAndMagnitude()
    {
        var a = new Vec3(1.0, 2.0, 2.0);
        Near.Equal(3.0, a.Magnitude, 1e-9);
        Assert.Equal(new Vec3(2.0, 4.0, 4.0), a + a);
        Assert.Equal(new Vec3(0.0, 0.0, 0.0), a - a);
        Assert.Equal(new Vec3(2.0, 4.0, 4.0), a * 2.0);
    }

    [Fact]
    public void CrossProduct()
    {
        var x = new Vec3(1.0, 0.0, 0.0);
        var y = new Vec3(0.0, 1.0, 0.0);
        Assert.Equal(new Vec3(0.0, 0.0, 1.0), x.Cross(y));
        Assert.Equal(new Vec3(0.0, 0.0, -1.0), y.Cross(x));
        Assert.Equal(Vec3.Zero, x.Cross(x));
    }

    [Fact]
    public void ParsesAndInterpolatesTable()
    {
        Near.Equal(0.200, Synthetic.Cd(0.0), 1e-12);
        Near.Equal(0.300, Synthetic.Cd(0.5), 1e-12);
        Near.Equal(0.350, Synthetic.Cd(2.0), 1e-12);
        Near.Equal(0.300, Synthetic.Cd(9.0), 1e-12);
    }

    [Fact]
    public void ParseRejectsMalformedAndEmpty()
    {
        Assert.Throws<ArgumentException>(() => DragTable.Parse("mach,cd\n1.0\n"));
        Assert.Throws<ArgumentException>(() => DragTable.Parse("mach,cd\n1.0,abc\n"));
        Assert.Throws<ArgumentException>(() => DragTable.Parse("mach,cd\n# none\n"));
    }

    [Fact]
    public void StandardDragRetardationMatchesBcForm()
    {
        var atm = Atmosphere.Standard;
        const double bc = 0.5;
        var model = new StandardDrag(Synthetic, bc);
        const double speed = 700.0;
        double cdRef = Synthetic.Cd(speed / atm.SpeedOfSound);
        double expected = System.Math.PI / 8.0 * atm.Density * speed * speed * cdRef / (bc * Units.LbIn2ToKgM2);
        Near.Equal(expected, model.Retardation(speed, atm), expected * 1e-9);
    }

    [Fact]
    public void FactoryMethodsProduceNonZeroRetardation()
    {
        Assert.True(StandardDrag.G1(0.5).Retardation(800.0, Atmosphere.Standard) > 0.0);
        Assert.True(StandardDrag.G7(0.3).Retardation(800.0, Atmosphere.Standard) > 0.0);
        Assert.Throws<ArgumentOutOfRangeException>(() => StandardDrag.G7(0.0));
    }

    [Fact]
    public void RealTablesLoadAndAreSane()
    {
        Assert.True(StandardDrag.G1Table.Cd(1.0) > 0.0);
        Assert.True(StandardDrag.G7Table.Cd(1.0) > 0.0);
        Assert.True(StandardDrag.G1Table.Cd(1.4) > 0.6, "G1 transonic peak");
        Assert.True(StandardDrag.G7Table.Cd(1.05) > 0.39, "G7 transonic peak");
    }

    [Fact]
    public void RealTablesMatchStrelokEndpoints()
    {
        Near.Equal(0.2629, StandardDrag.G1Table.Cd(0.0), 0.0);
        Near.Equal(0.4988, StandardDrag.G1Table.Cd(5.0), 0.0);
        Near.Equal(0.1198, StandardDrag.G7Table.Cd(0.0), 0.0);
        Near.Equal(0.1618, StandardDrag.G7Table.Cd(5.0), 0.0);
        Near.Equal(0.4043, StandardDrag.G7Table.Cd(1.05), 0.0);
    }

    private static readonly CustomDragCurve Curve = new([(0.0, 0.3), (5.0, 0.3)], 0.010, 0.00782);

    [Fact]
    public void CustomCurveInterpolatesAndClampsCd()
    {
        Near.Equal(0.3, Curve.Cd(0.5), 1e-12);
        Near.Equal(0.3, Curve.Cd(2.0), 1e-12);
        Near.Equal(0.3, Curve.Cd(99.0), 1e-12);
        Near.Equal(0.3, Curve.Cd(-1.0), 1e-12);
    }

    [Fact]
    public void CustomCurveRetardationMatchesClosedForm()
    {
        var atm = Atmosphere.Standard;
        const double speed = 800.0;
        double area = System.Math.PI * 0.00782 * 0.00782 / 4.0;
        double expected = 0.5 * atm.Density * speed * speed * 0.3 * area / 0.010;
        Near.Equal(expected, Curve.Retardation(speed, atm), expected * 1e-9);
    }

    [Fact]
    public void CustomCurveRejectsBadInputs()
    {
        Assert.Throws<ArgumentException>(() => new CustomDragCurve([], 0.01, 0.0078));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CustomDragCurve([(1.0, 0.3)], 0.0, 0.0078));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CustomDragCurve([(1.0, 0.3)], 0.01, 0.0));
    }
}
