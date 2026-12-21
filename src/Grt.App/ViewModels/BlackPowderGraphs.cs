// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>Kolbe's black powder run as the graphs window draws it (BNP1: pressure over time, pressure over travel,
/// velocity over travel, as with a numerical model): time in ms, travel, pressure and velocity in the app's result
/// units.</summary>
public sealed class BlackPowderGraphs
{
    public double[] TimeMs { get; }
    public double[] Travel { get; }
    public double[] Pressure { get; }
    public double[] Velocity { get; }
    readonly UnitSet _units;

    public BlackPowderGraphs(IReadOnlyList<BlackPowderPoint> trace, UnitSet units)
    {
        _units = units;
        UnitDef x = units.Result(Quantity.Length), p = units.Result(Quantity.Pressure), v = units.Result(Quantity.Velocity);
        TimeMs = trace.Select(s => s.Time * 1000).ToArray();
        Travel = trace.Select(s => x.FromBase(s.Travel)).ToArray();
        Pressure = trace.Select(s => p.FromBase(s.Pressure / 1e5)).ToArray();   // Pa → bar, the base unit
        Velocity = trace.Select(s => v.FromBase(s.Velocity)).ToArray();
    }

    public string TimeLabel => ChartSeries.XLabel(_units, ChartAxis.Time);
    public string TravelLabel => ChartSeries.XLabel(_units, ChartAxis.Travel);
    public string PressureLabel => ChartSeries.PressureLabel(_units);
    public string VelocityLabel => ChartSeries.VelocityLabel(_units);

    /// <summary>The step nearest <paramref name="x"/> on a graph's own x axis (time ms, or travel); -1 off the run.</summary>
    public static int Nearest(double[] axis, double x)
    {
        if (axis.Length == 0 || x < axis[0] || x > axis[^1]) return -1;
        int i = Array.BinarySearch(axis, x);
        if (i >= 0) return i;
        int hi = ~i, lo = hi - 1;
        return hi >= axis.Length || x - axis[lo] <= axis[hi] - x ? lo : hi;
    }

    /// <summary>The readout under the graphs, as the results diagram's: "t = … ms   x = …   v = …   p = …".</summary>
    public string Readout(int i)
    {
        var inv = CultureInfo.InvariantCulture;
        string Part(string name, double value, string mask, Quantity q) =>
            $"{name} = {value.ToString(mask, inv)} {_units.Result(q).Symbol}";
        return string.Join("   ", $"t = {TimeMs[i].ToString("0.###", inv)} ms", Part("x", Travel[i], "0.##", Quantity.Length),
            Part("v", Velocity[i], "0.0", Quantity.Velocity), Part("p", Pressure[i], "0", Quantity.Pressure));
    }
}
