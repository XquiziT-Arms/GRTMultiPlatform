// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

using Xunit;

namespace Grt.Engine.Tests.Exterior;

using Grt.Engine.Exterior;

/// <summary>Drag model from a lambda, for the integrator and zeroing tests.</summary>
internal sealed class FuncDrag(Func<double, double> f) : IDragModel
{
    public static readonly FuncDrag None = new(_ => 0.0);
    public static FuncDrag Linear(double k) => new(speed => k * speed);
    public double Retardation(double speed, Atmosphere atmosphere) => f(speed);
}

internal static class Near
{
    /// <summary>kotlin.test assertEquals(expected, actual, absoluteTolerance).</summary>
    public static void Equal(double expected, double actual, double tol) =>
        Assert.True(System.Math.Abs(expected - actual) <= tol, $"expected {expected} ± {tol}, was {actual}");
}
