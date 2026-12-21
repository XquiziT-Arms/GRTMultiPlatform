// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Import;
using Xunit;

namespace Grt.Core.Tests.Import;

/// <summary>Where GRT draws a trace on the p/t diagram: 2.5 ms across the
/// samples, shifted so the trace peak sits on the simulated peak; rise-time calibration stretches it instead.</summary>
public sealed class TraceOverlayTests
{
    static TraceCurve Curve(int n, int peak)
    {
        var bar = Enumerable.Range(0, n).Select(i => i == peak ? 100.0 : 1.0).ToArray();
        return new("1", bar, peak, 100, double.NaN);
    }

    [Fact]
    public void PeakLandsOnSimulatedPeak()
    {
        var (ms, bar) = TraceOverlay.Points(Curve(300, 50), tPeakMs: 0.6, xMaxMs: 10, calibrate: false);
        var dt = 2.5 / 300;
        Assert.Equal(0.6, ms[50], 9);
        Assert.Equal(0.6 - 50 * dt, ms[0], 9);
        Assert.Equal(dt, ms[1] - ms[0], 9);
        Assert.Equal(300, ms.Length);
        Assert.Equal(100, bar[50]);
    }

    [Fact]
    public void SamplesBeforeTimeZero_AreDropped()
    {
        // Peak at 0.2 ms, 50 samples of 2.5/300 ms before it = 0.4167 ms: the first 26 fall before 0.
        var (ms, _) = TraceOverlay.Points(Curve(300, 50), 0.2, 10, false);
        Assert.Equal(300 - 26, ms.Length);
        Assert.True(ms[0] >= 0);
        Assert.Equal(0.2, ms[50 - 26], 9);
    }

    [Fact]
    public void StopsPastTheDiagramEnd()
    {
        var (ms, _) = TraceOverlay.Points(Curve(300, 50), 0.6, 1.0, false);
        Assert.True(ms[^1] <= 1.0);
        Assert.True(ms[^1] + 2.5 / 300 > 1.0);
    }

    [Fact]
    public void Calibration_StretchesTraceSoItsPeakTimeMatches()
    {
        // tP / (PeakIdx/100) = 0.6 / 0.5 = 1.2, inside 1..5: dt = 1.2 · 3 / 300.
        var (ms, _) = TraceOverlay.Points(Curve(300, 50), 0.6, 10, calibrate: true);
        Assert.Equal(1.2 * 3 / 300, ms[1] - ms[0], 9);
        Assert.Equal(0.6, ms[50], 9);
    }

    [Theory]
    [InlineData(0.4)]   // ratio 0.8
    [InlineData(3.0)]   // ratio 6
    public void Calibration_OutsideRange_KeepsDefaultStep(double tPeak)
    {
        var (ms, _) = TraceOverlay.Points(Curve(300, 50), tPeak, 10, calibrate: true);
        Assert.Equal(2.5 / 300, ms[1] - ms[0], 9);
    }

    [Fact]
    public void Thin_KeepsPointsAtLeast800SquarePixelsApart_PlusEnds()
    {
        double[] x = [0, 10, 20, 30, 40, 41];
        double[] y = [0, 0, 0, 0, 0, 0];
        // 1 px per unit: 10 px steps (100 px²) are dropped until the distance reaches √800 ≈ 28.3 px.
        Assert.Equal([0, 3, 5], TraceOverlay.Thin(x, y, 1, 1));
        Assert.Equal([0, 1, 2, 3, 4, 5], TraceOverlay.Thin(x, y, 3, 1));
    }
}
