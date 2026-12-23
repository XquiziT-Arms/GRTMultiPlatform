// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Measurement ▸ Chrono vs Sim..: the rows, the summary and the chart points in the
/// display units.</summary>
public class ChronoVsSimViewModelTests
{
    static readonly Settings S = new();

    static string N(double v) => Math.Round(v, 1).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    static XDocument Load() => XDocument.Load(Samples.Load(Samples.Ladder));

    static Charge C(string name, double kg, params double[] v) =>
        new(name, kg, "", true, v.Select((x, i) => new Shot($"Shot #{i + 1}", x, 0, "")).ToList());

    static async Task<(ChronoVsSimViewModel Vm, ChronoVsSimResult R)> Open(UnitSet units, params Charge[] charges)
    {
        var (vm, r) = await Open(() => units, charges);
        return (vm, r);
    }

    static async Task<(ChronoVsSimViewModel Vm, ChronoVsSimResult R)> Open(Func<UnitSet> units, params Charge[] charges)
    {
        var load = Load();
        var vm = new ChronoVsSimViewModel(load, S, charges, units, "m.grtload");
        await vm.Ready;
        return (vm, ChronoVsSim.Compute(Load(), S, charges, TestContext.Current.CancellationToken));
    }

    /// <summary>Everything the window shows in units, as one text.</summary>
    static string Shown(ChronoVsSimViewModel vm) => string.Join("\n", vm.Rows.Concat<object>(vm.Points)
        .Append(vm.Summary).Append(vm.VelocityUnit).Append(vm.ChargeUnit).Append(vm.ChargeHeader).Append(vm.MeasuredHeader).Append(vm.SimHeader));

    [SampleFact]
    public async Task Rows_InDisplayUnits_BestMarked()
    {
        var mc = LadderDriver.Compute(Load(), S).MainChargeKg;
        var (vm, r) = await Open(UnitSet.Imperial, C("A", mc, 800, 820), C("B", mc - 1e-4, 790, 792), C("One", mc - 2e-4, 780));
        Assert.False(vm.Busy);
        Assert.Equal(["A", "B", "One"], vm.Rows.Select(x => x.Name));
        var a = vm.Rows[0];
        Assert.Equal(N(810 / 0.3048), a.Measured);
        Assert.Equal(N(r.Rows[0].SimMs!.Value / 0.3048), a.Sim);
        Assert.Equal(N(10 * Math.Sqrt(2) / 0.3048), a.Sd);
        Assert.Equal(N(20 / 0.3048), a.Es);
        Assert.Equal("2", a.Shots);
        Assert.Equal("", vm.Rows[2].Sd);
        Assert.Equal([false, true, false], vm.Rows.Select(x => x.IsBest));
        Assert.Equal("ft/s", vm.VelocityUnit);
        Assert.Equal("gr", vm.ChargeUnit);
    }

    [SampleFact]
    public async Task Summary_MeanOffsetAndBest()
    {
        var mc = LadderDriver.Compute(Load(), S).MainChargeKg;
        var (vm, r) = await Open(UnitSet.Metric, C("A", mc, 800, 820), C("B", mc - 1e-4, 790, 792));
        var offset = r.MeanOffsetMs!.Value;
        Assert.Contains((offset > 0 ? "+" : "") + N(offset), vm.Summary);
        Assert.Contains("2", vm.Summary);
        Assert.Contains("B", vm.Summary);
    }

    [SampleFact]
    public async Task Points_SortedByCharge_InDisplayUnits()
    {
        var mc = LadderDriver.Compute(Load(), S).MainChargeKg;
        var (vm, r) = await Open(UnitSet.Metric, C("Hi", mc, 800), C("Lo", mc - 1e-4, 790));
        Assert.Equal(["Lo", "Hi"], vm.Points.Select(p => p.Name));
        Assert.Equal(790, vm.Points[0].Measured, 9);
        Assert.Equal(r.Rows[1].SimMs!.Value, vm.Points[0].Sim!.Value, 9);
        Assert.Equal(UnitSet.Metric["charge", Quantity.Mass].FromBase(mc - 1e-4), vm.Points[0].Charge, 9);
    }

    /// <summary>A unit change in the main window re-shows the computed numbers in the new units, as a window
    /// opened in them would; back again gives the first texts exactly (nothing is converted twice).</summary>
    [SampleFact]
    public async Task RefreshUnits_ShowsTheSameNumbersAsAWindowOpenedInThoseUnits()
    {
        var mc = LadderDriver.Compute(Load(), S).MainChargeKg;
        Charge[] charges = [C("A", mc, 800, 820), C("B", mc - 1e-4, 790, 792), C("One", mc - 2e-4, 780)];
        var units = UnitSet.Metric;
        var (vm, _) = await Open(() => units, charges);
        var (metric, _) = await Open(UnitSet.Metric, charges);
        var (imperial, _) = await Open(UnitSet.Imperial, charges);
        var first = Shown(vm);
        Assert.Equal(Shown(metric), first);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        units = UnitSet.Imperial;
        vm.RefreshUnits();
        Assert.Equal(Shown(imperial), Shown(vm));
        Assert.Equal("ft/s", vm.VelocityUnit);
        Assert.Contains("ft/s", vm.Summary);
        foreach (var name in new[] { nameof(vm.VelocityUnit), nameof(vm.ChargeUnit), nameof(vm.ChargeHeader),
                     nameof(vm.MeasuredHeader), nameof(vm.SimHeader), nameof(vm.Rows), nameof(vm.Points), nameof(vm.Summary) })
            Assert.Contains(name, changed);

        units = UnitSet.Metric;
        vm.RefreshUnits();
        Assert.Equal(first, Shown(vm));
    }

    /// <summary>A refresh before the run is done only changes the labels; the rows come in the new units when it ends.</summary>
    [Fact]
    public async Task RefreshUnits_WhileComputing_RowsArriveInTheNewUnits()
    {
        var gate = new TaskCompletionSource();
        var units = UnitSet.Metric;
        var row = new ChronoVsSimRow("A", 2e-3, 2, 810, 5, 20, 800);   // measured 810, simulated 800
        var vm = new ChronoVsSimViewModel(() => { gate.Task.Wait(); return new ChronoVsSimResult([row], 10, 1, row); },
            () => units, "m.grtload");
        units = UnitSet.Imperial;
        vm.RefreshUnits();
        Assert.Empty(vm.Rows);
        Assert.Equal("ft/s", vm.VelocityUnit);
        gate.SetResult();
        await vm.Ready;
        Assert.Equal(N(810 / 0.3048), vm.Rows[0].Measured);
        Assert.Equal("+" + N(10 / 0.3048), vm.Rows[0].Diff);
    }

    /// <summary>An engine error ends the busy line and says so, rather than "Working out.." for ever.</summary>
    [Fact]
    public async Task ComputeThrows_NotBusy_SummarySaysWhy()
    {
        var vm = new ChronoVsSimViewModel(() => throw new FormatException("no InnerBallistikInput"), () => UnitSet.Metric, "m.grtload");
        await vm.Ready;
        Assert.False(vm.Busy);
        Assert.Equal(Strings.Format("ChronoVsSim_Failed", "no InnerBallistikInput"), vm.Summary);
        Assert.Empty(vm.Rows);
        Assert.Empty(vm.Points);
    }
}
