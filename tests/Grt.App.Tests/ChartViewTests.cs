// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class ChartViewTests
{
    /// <summary>The plot draws text with SkiaSharp, which has no font fallback: a label needs a font that has all
    /// its characters, or the round hole's "◉" shows as a box (seen on macOS).</summary>
    [Theory]
    [InlineData("◉")]
    [InlineData("▣")]
    [InlineData("Gap")]
    public void LabelFont_HasEveryCharacterOfTheLabel(string label)
    {
        using var face = SkiaSharp.SKTypeface.FromFamilyName(ChartView.LabelFont(label));
        Assert.True(face.ContainsGlyphs(label));
    }

    /// <summary>Marker labels that would overlap (Pmax a few mm from z1 in load 006: "z1 ax") go to the next
    /// row, as GRT staggers them; 1 px per unit here, labels ~8 px per character plus padding.</summary>
    [Fact]
    public void LabelRows_StaggerOnlyLabelsThatWouldOverlap()
    {
        var marks = new[] { (80.0, "Pmax"), (90.0, "z1"), (150.0, "z2"), (250.0, "95%"), (300.0, "Burnout") };
        Assert.Equal(new[] { 0, 1, 0, 0, 1 }, ChartView.LabelRows(marks, 0, 650, 650));
        Assert.Equal(new[] { 0, 0, 0, 0, 0 }, ChartView.LabelRows(marks, 0, 650, 6500));
    }

    [Fact]
    public void BandLabels_GoBelowTheirLine_OnlyWhenTheLineAboveIsTooClose()
    {
        var bands = new[] { 80000.0, 68000.0, 60000.0 };
        Assert.Equal(new[] { true, true, true }, ChartView.BandLabelsBelow(bands, 0, 83000, 190));   // 7 px over the top line: none fit above
        Assert.Equal(new[] { false, false, false }, ChartView.BandLabelsBelow(bands, 0, 83000, 1900));
    }

    /// <summary>Pmax just under the plot's top edge (Windows PC, 5516 bar on a 5600 axis): no room above, so its
    /// label goes below; the next band then needs two rows' room to keep its label above.</summary>
    [Fact]
    public void BandLabels_TopBandAtTheEdge_GoesBelow()
    {
        var bands = new[] { 5516.0, 4689.0, 4137.0 };
        Assert.Equal(new[] { true, false, false }, ChartView.BandLabelsBelow(bands, 0, 5600, 300));
        Assert.Equal(new[] { true, true, true }, ChartView.BandLabelsBelow(bands, 0, 5600, 40));   // cramped: all below
    }

    [AvaloniaFact]
    public void Chart_StaysGrtDark_InALightWindow()
    {
        var view = new ChartView();
        var w = new Window { Content = view, RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light };
        w.Show();
        Assert.Equal(ScottPlot.Color.FromHex("#1E2229"), view.Plot.Plot.FigureBackground.Color);
        Assert.Equal(ScottPlot.Color.FromHex("#262B33"), view.Plot.Plot.DataBackground.Color);
        w.Close();
    }

    /// <summary>A chart taken out of the tree (the report page re-renders) must stop listening to the view model,
    /// or every discarded chart keeps redrawing on each Curves change. Observed through the detached chart's plot:
    /// cleared after detaching, it must stay empty when the curves are recomputed.</summary>
    [SampleAvaloniaFact]
    public async Task DetachedChart_DoesNotRedrawOnCurvesChange()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var doc = ws.Open(Samples.First);
        var vm = new DocumentViewModel(ws, doc, noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var chart = new ChartView { DataContext = vm };
        var w = new Window { Content = chart };
        w.Show();
        await Task.Delay(500);
        Assert.NotEmpty(chart.Plot.Plot.GetPlottables());   // attached: draws

        w.Content = null;
        lock (chart.Plot.Plot.Sync) chart.Plot.Plot.Clear();   // a render may still be under way
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.Curves)) changed.TrySetResult(); };
        var mc = vm.Groups.Single(g => g.Def.Section == "propellant").Fields.Single(f => f.Def.Name == "mc");
        mc.Text = (double.Parse(mc.Text, System.Globalization.CultureInfo.InvariantCulture) * 1.05)
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Empty(chart.Plot.Plot.GetPlottables());
        w.Close();
    }

    /// <summary>The crosshair rides the curve nearer the pointer: velocity (right axis) or pressure (left).</summary>
    [SampleAvaloniaFact]
    public async Task Crosshair_FollowsTheCurveNearerThePointer()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var doc = ws.Open(Samples.First);
        var vm = new DocumentViewModel(ws, doc, noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var chart = new ChartView { DataContext = vm };
        var w = new Window { Content = chart, Width = 900, Height = 500 };
        w.Show();
        for (int i = 0; i < 500 && vm.Curves.Count == 0; i++) await Task.Delay(20);
        await Task.Delay(100);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var plot = chart.Plot.Plot;
        plot.RenderInMemory((int)chart.Plot.Bounds.Width, (int)chart.Plot.Bounds.Height);
        var main = vm.Curves.Last(c => c.IsMain);
        double x = main.X[^1] * 0.8;
        var r = ChartSeries.ReadoutAt(main, x, vm.Units, vm.Axis)!;
        var cross = plot.GetPlottables().OfType<ScottPlot.Plottables.Crosshair>().Single();

        foreach (var velocity in new[] { true, false })
        {
            var at = plot.GetPixel(new ScottPlot.Coordinates(r.X, velocity ? r.Velocity : r.Pressure),
                plot.Axes.Bottom, velocity ? plot.Axes.Right : plot.Axes.Left);
            chart.Plot.RaiseEvent(new Avalonia.Input.PointerEventArgs(Avalonia.Input.InputElement.PointerMovedEvent, chart.Plot,
                new Avalonia.Input.Pointer(Avalonia.Input.Pointer.GetNextFreeId(), Avalonia.Input.PointerType.Mouse, true),
                chart.Plot, new Avalonia.Point(at.X, at.Y), 0, new Avalonia.Input.PointerPointProperties(), Avalonia.Input.KeyModifiers.None));
            Assert.True(cross.IsVisible);
            var there = ChartSeries.ReadoutAt(main, cross.Position.X, vm.Units, vm.Axis)!;   // x is pixel-rounded
            Assert.Equal(velocity ? there.Velocity : there.Pressure, cross.Position.Y, 6);
            Assert.Same(velocity ? plot.Axes.Right : plot.Axes.Left, cross.Axes.YAxis);
            plot.RenderInMemory((int)chart.Plot.Bounds.Width, (int)chart.Plot.Bounds.Height);
            Assert.Same(velocity ? plot.Axes.Right : plot.Axes.Left, cross.HorizontalLine.Axes.YAxis);   // drawn on that scale
        }
        w.Close();
    }
}
