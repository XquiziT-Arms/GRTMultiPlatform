// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core.Import;

/// <summary>The trace overlay's place on the p/t diagram, as GRT RenderDiagram_diagram_curves_ptc.</summary>
public static class TraceOverlay
{
    /// <summary>The curve's samples as (ms, bar). The step is 2.5 ms over the sample count; with rise-time calibration,
    /// and the simulated peak time 1 to 5 times PeakIdx/100, it is (tPeak / (PeakIdx/100))·3 over the count. The trace
    /// shifts so its peak sample sits on <paramref name="tPeakMs"/>; samples before 0 or past
    /// <paramref name="xMaxMs"/> are left out.</summary>
    public static (double[] Ms, double[] Bar) Points(TraceCurve c, double tPeakMs, double xMaxMs, bool calibrate)
    {
        var n = c.Bar.Count;
        var ms = new List<double>(n);
        var bar = new List<double>(n);
        if (n == 0) return ([], []);
        var dt = 2.5 / n;
        var pk = c.PeakIdx / 100.0;
        if (calibrate && pk > 0 && tPeakMs / pk is > 1 and < 5) dt = tPeakMs / pk * 3 / n;
        var off = dt * c.PeakIdx - tPeakMs;
        for (var i = 0; i < n; i++)
        {
            var t = dt * i - off;
            if (t < -1e-12) continue;
            if (t > xMaxMs) break;
            ms.Add(t);
            bar.Add(c.Bar[i]);
        }
        return ([.. ms], [.. bar]);
    }

    /// <summary>The "Hermite filter" thinning: the indices kept, each at least 800 px² (about 28 px) from the last kept
    /// one, plus the first and last.</summary>
    public static List<int> Thin(IReadOnlyList<double> x, IReadOnlyList<double> y, double pxPerX, double pxPerY)
    {
        var keep = new List<int>();
        if (x.Count == 0) return keep;
        keep.Add(0);
        for (var i = 1; i < x.Count - 1; i++)
        {
            var dx = (x[i] - x[keep[^1]]) * pxPerX;
            var dy = (y[i] - y[keep[^1]]) * pxPerY;
            if (dx * dx + dy * dy >= 800) keep.Add(i);
        }
        if (x.Count > 1) keep.Add(x.Count - 1);
        return keep;
    }
}
