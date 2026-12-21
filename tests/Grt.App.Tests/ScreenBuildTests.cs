// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The perf review's fixes (Nov 12): the same screen, built or updated with less work.</summary>
public class ScreenBuildTests
{
    static DocumentViewModel Vm(Workspace ws, ReloadingDb db, string load = Samples.Ladder) =>
        new(ws, ws.Open(Samples.Load(load)), db, TestUserDb.Unused(), new FakeDialogs(), a => a());

    static ReloadingDb NoDb() => ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    static IEnumerable<FieldViewModel> Fields(PropertyGrid grid) =>
        ((IEnumerable<object>)grid.Rows!).OfType<FieldViewModel>();

    /// <summary>A row builds only the editors and buttons it uses: a choice box for a choice, a check box for a
    /// flag, and so on, not every kind hidden. Each built one shows as before.</summary>
    [SampleAvaloniaFact]
    public void FieldRows_BuildOnlyTheEditorsTheyUse()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = NoDb();
        var vm = Vm(ws, db);
        var grid = new PropertyGrid { Rows = vm.ProjectileRows, Width = 400 };
        var w = new Window { Content = grid, Height = 1200 };
        w.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var fields = Fields(grid).ToList();
            var buttons = grid.GetVisualDescendants<Button>().Where(b => b.DataContext is FieldViewModel).ToList();
            Assert.Equal(fields.Count(f => f.IsChoice), grid.GetVisualDescendants<ComboBox>().Count(c => c.Classes.Contains("choice")));
            Assert.Equal(fields.Count(f => f.IsFlag), grid.GetVisualDescendants<CheckBox>().Count());
            Assert.Equal(fields.Count(f => f.HasRuler), buttons.Count(b => b.Classes.Contains("ruler")));
            Assert.Equal(fields.Count(f => f.HasAssist) + fields.Count(f => f.HasInfoWindow), buttons.Count(b => b.Classes.Contains("star")));
            Assert.Equal(fields.Count(f => f.IsLocked), buttons.Count(b => b.Classes.Contains("unlock")));
            Assert.Equal(fields.Count(f => f.HasEdit), buttons.Count(b => b.Classes.Contains("edit")));
            Assert.All(grid.GetVisualDescendants<ComboBox>().Where(c => c.Classes.Contains("choice")), c => Assert.True(c.IsVisible));
            Assert.Equal(fields.Count(f => f.IsTextBox), grid.GetVisualDescendants<TextBox>().Count(t => t.IsVisible));
        }
        finally { w.Close(); }
    }

    /// <summary>A button a row gets later (the jump's padlock, an Edit.. pencil) is built then, shows, and hides
    /// again when the row no longer has it.</summary>
    [SampleAvaloniaFact]
    public void FieldRow_BuildsAButtonWhenItIsFirstNeeded()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = NoDb();
        var vm = Vm(ws, db);
        var grid = new PropertyGrid { Rows = vm.ProjectileRows, Width = 400 };
        var w = new Window { Content = grid, Height = 1200 };
        w.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var f = Fields(grid).First(x => x.IsTextBox && !x.HasEdit && !x.IsLocked);
            Button? Find(string cls) => grid.GetVisualDescendants<Button>().SingleOrDefault(b => b.Classes.Contains(cls) && b.DataContext == f);
            Assert.Null(Find("unlock"));
            Assert.Null(Find("edit"));

            f.IsLocked = true;
            f.Edit = new RelayCommand(() => { });
            Dispatcher.UIThread.RunJobs();
            Assert.True(Find("unlock")!.IsEffectivelyVisible);
            Assert.True(Find("edit")!.IsEffectivelyVisible);

            f.IsLocked = false;
            f.Edit = null;
            Dispatcher.UIThread.RunJobs();
            Assert.False(Find("unlock")!.IsVisible);
            Assert.False(Find("edit")!.IsVisible);
            Assert.True(grid.GetVisualDescendants<TextBox>().Single(t => t.DataContext == f).IsEffectivelyVisible);
        }
        finally { w.Close(); }
    }

    /// <summary>A chart is drawn once, not again when it is shown: its DataContext draws it even before it is in
    /// a window (a saved picture's chart never is), and the attach
    /// keeps that drawing.</summary>
    [SampleAvaloniaFact]
    public async Task Chart_DrawsOnce_BeforeAndWhenAttached()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = NoDb();
        var vm = Vm(ws, db);
        for (int i = 0; i < 500 && vm.Curves.Count == 0; i++) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); }
        Assert.NotEmpty(vm.Curves);
        var chart = new ChartView { DataContext = vm };
        var drawn = chart.Plot.Plot.GetPlottables().OfType<ScottPlot.Plottables.Scatter>().ToList();
        Assert.NotEmpty(drawn);
        var w = new Window { Content = chart, Width = 600, Height = 400 };
        w.Show();
        try { Assert.Equal(drawn, chart.Plot.Plot.GetPlottables().OfType<ScottPlot.Plottables.Scatter>()); }
        finally { w.Close(); }
    }

    /// <summary>Curves computed while the chart is out of a window (it does not listen there) are drawn when it is
    /// shown: the attach skips its redraw only when the plot already has those curves.</summary>
    [SampleAvaloniaFact]
    public async Task Chart_CurvesComputedWhileDetached_DrawnWhenShown()
    {
        // the compute waits until the chart is made, so "not computed yet" holds however fast the machine is
        // (Open computes at once; with no gate a quick compute beat the assert below, run)
        using var gate = new ManualResetEventSlim();
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20),
            (x, s, ct) => { gate.Wait(TimeSpan.FromSeconds(10), ct); return LadderDriver.Compute(x, s, null, ct); });
        using var db = NoDb();
        var vm = Vm(ws, db);
        var chart = new ChartView { DataContext = vm };
        Assert.Empty(vm.Curves);
        gate.Set();
        for (int i = 0; i < 500 && vm.Curves.Count == 0; i++) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); }
        Assert.NotEmpty(vm.Curves);
        Assert.DoesNotContain(chart.Plot.Plot.GetPlottables(), p => p is ScottPlot.Plottables.Scatter);
        var w = new Window { Content = chart, Width = 600, Height = 400 };
        w.Show();
        try { Assert.Contains(chart.Plot.Plot.GetPlottables(), p => p is ScottPlot.Plottables.Scatter); }
        finally { w.Close(); }
    }

    static DocumentViewModel UiVm(Workspace ws, ReloadingDb db, string? path = null) =>
        new(ws, ws.Open(path ?? Samples.Load(Samples.Ladder)), db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));

    internal static void Until(Func<bool> done)
    {
        var end = DateTime.UtcNow.AddSeconds(20);
        while (!done() && DateTime.UtcNow < end) { Thread.Sleep(5); Dispatcher.UIThread.RunJobs(); }
        Dispatcher.UIThread.RunJobs();
        Assert.True(done());
    }

    /// <summary>The results pane after a new compute: the view model's summary, then its rows on screen.</summary>
    static void Recompute(DocumentViewModel vm, Action edit)
    {
        var old = vm.Summary;
        edit();
        Until(() => !ReferenceEquals(vm.Summary, old) && !vm.IsComputing);
    }

    /// <summary>A new compute keeps the value lists and their cells and changes only their text; lists that
    /// shrink, grow, gain or lose a column show exactly the view model's rows, nothing left over.</summary>
    [SampleAvaloniaFact]
    public void SummaryLists_UpdateInPlace_WithNoStaleRows()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = NoDb();
        var vm = UiVm(ws, db);
        Until(() => vm.Curves.Count > 0);
        var view = new DiagramHeaderView { DataContext = vm };
        var w = new Window { Content = view, Width = 1200, Height = 800 };
        w.Show();
        try
        {
            List<SummaryList> Lists() => view.GetVisualDescendants<SummaryList>().ToList();
            void Matches()
            {
                Dispatcher.UIThread.RunJobs();
                var lists = Lists();
                Assert.Equal(vm.SummaryColumns.Count, lists.Count);
                for (int i = 0; i < lists.Count; i++)
                {
                    var rows = vm.SummaryColumns[i].Rows;
                    var cells = lists[i].Children;
                    Assert.Equal(rows.Count * 3, cells.Count);
                    Assert.Equal(rows.SelectMany(r => new[] { r.Label + ":", r.Value }), cells.OfType<TextBlock>().Select(t => t.Text));
                    Assert.Equal(rows.Select(r => r.HasRuler), cells.Where((_, k) => k % 3 == 2).Select(c => c is Button));
                    Assert.Equal(rows.Select(r => r.IsPressure), cells.Where((_, k) => k % 3 == 1).Select(c => c.Classes.Contains("pressure")));
                }
            }
            Matches();
            var before = Lists();
            var cell = before[0].Children[1];

            var doc = vm.Document;
            var shown = vm.Summary;
            Recompute(vm, () => doc.SetNumber("propellant", "mc", doc.GetNumber("propellant", "mc") * 1.05, doc.UnitOf("propellant", "mc") ?? ""));
            Assert.False(shown.SequenceEqual(vm.Summary));   // new numbers
            Matches();
            Assert.Equal(before, Lists());   // the same lists
            Assert.Same(cell, Lists()[0].Children[1]);   // and the same cells

            vm.ResultsLists = "MaxPressure\nBurnt";   // one column, two rows: one with a ruler, one without
            Matches();
            Assert.Single(Lists());
            vm.ResultsLists = "Burnt\nMaxPressure";   // the ruler moves to the other row
            Matches();
            vm.ResultsLists = "MaxPressure\n\nMuzzleVelocity\nImpulse\n\nRecoilForce";
            Matches();
            Assert.Equal(3, Lists().Count);
            vm.ResultsLists = null;
            Matches();
        }
        finally { w.Close(); }
    }

    /// <summary>A warning the new results no longer have leaves the banner; one they still have stays.</summary>
    [SampleAvaloniaFact]
    public void Messages_FollowTheResults()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = NoDb();
        var vm = UiVm(ws, db, Samples.First);
        Until(() => vm.Curves.Count > 0);
        var view = new ResultsView { DataContext = vm };
        var w = new Window { Content = view, Width = 1200, Height = 900 };
        w.Show();
        try
        {
            var block = view.GetVisualDescendants<Border>().Single(b => b.Name == "WarningBlock");
            IEnumerable<string?> Shown() => block.GetVisualDescendants<ItemsControl>().Single().GetVisualDescendants<TextBlock>().Select(t => t.Text);
            var doc = vm.Document;
            var max = doc.GetNumber("caliber", "pMaxZul");
            var unit = doc.UnitOf("caliber", "pMaxZul") ?? "";
            Recompute(vm, () => doc.SetNumber("caliber", "pMaxZul", 100, "bar"));
            Assert.Contains(Strings.Get("Flag_PressureOverMax"), vm.Messages);
            Assert.True(block.IsVisible);
            Assert.Equal(vm.Messages, Shown());

            Recompute(vm, () => doc.SetNumber("caliber", "pMaxZul", 101, "bar"));   // other numbers, the same warning
            Assert.Equal(vm.Messages, Shown());

            Recompute(vm, () => doc.SetNumber("caliber", "pMaxZul", max, unit));
            Assert.DoesNotContain(Strings.Get("Flag_PressureOverMax"), vm.Messages);
            Assert.Equal(vm.HasMessages, block.IsVisible);
            if (vm.HasMessages) Assert.Equal(vm.Messages, Shown());
        }
        finally { w.Close(); }
    }

    /// <summary>Every text a report page shows, in order.</summary>
    static IEnumerable<string> Texts(object? o) => o switch
    {
        null or string => [],
        DokuText t => [t.Text],
        DokuLink l => [l.Text],
        System.Collections.IEnumerable e => e.Cast<object>().SelectMany(Texts),
        DokuBlock or DokuInline or DokuListItem or DokuTableCell => o.GetType().GetProperties().SelectMany(p => Texts(p.GetValue(o))),
        _ => [],
    };

    /// <summary>An edit renders the open report twice: at once for the new input, then once after its compute
    /// (not for each of the compute's changes); the page then shows the new results, the same as a report opened
    /// afresh. The edit's compute waits until its first render is done (on a busy machine both
    /// posts could be queued before the first RunJobs, and coalesce into one render).</summary>
    [SampleAvaloniaFact]
    public void Report_RendersOnceAfterACompute_WithTheNewResults()
    {
        using var gate = new ManualResetEventSlim(true);
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20),
            (xml, settings) => { gate.Wait(TimeSpan.FromSeconds(30)); return LadderDriver.Compute(xml, settings); });
        using var db = NoDb();
        var vm = UiVm(ws, db);
        Until(() => vm.Curves.Count > 0);
        var pages = new ReportPages(Path.Combine(AppContext.BaseDirectory, "doku"), "en");
        ReportViewModel Open()
        {
            var r = new ReportViewModel(vm, pages);
            r.Navigate("report:default-full");
            return r;
        }
        var report = Open();
        var shown = Texts(report.Blocks).ToList();
        int renders = 0;
        report.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ReportViewModel.Blocks)) renders++; };

        var doc = vm.Document;
        gate.Reset();
        Recompute(vm, () =>
        {
            doc.SetNumber("propellant", "mc", doc.GetNumber("propellant", "mc") * 1.05, doc.UnitOf("propellant", "mc") ?? "");
            Until(() => renders == 1);   // the new input, at once, while the compute waits
            gate.Set();
        });
        Assert.Equal(2, renders);
        var now = Texts(report.Blocks).ToList();
        Assert.NotEqual(shown, now);
        Assert.Equal(Texts(Open().Blocks), now);

        renders = 0;
        vm.ChangeResultUnitCommand.Execute(Quantity.Pressure);   // a unit change: the page in the new unit, once
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, renders);
        Assert.NotEqual(now, Texts(report.Blocks));
        Assert.Equal(Texts(Open().Blocks), Texts(report.Blocks));

        renders = 0;
        vm.RefreshHeader();   // a Changed with no compute behind it (a save, a rename) still renders
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, renders);
        report.Detach();
    }

    /// <summary>The drawing keeps its layout and 3D marks between hovers; after a value edit, a zoom, a scroll,
    /// an option, the paper colours, the CAD sheet or a new size it shows and hovers exactly as a fresh one.</summary>
    [SampleAvaloniaFact]
    public void KeptDrawingLayout_FollowsValuesZoomScrollAndOptions()
    {
        var doc = CartridgeDrawingViewTests.Mauser();
        var view = new CartridgeDrawingView { Document = doc, ShowZoomIcon = true, Effect3D = true, Glow = true };
        var w = new Window { Width = 500, Height = 700, Content = view };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        static string Marks(CartridgeDrawingView v) => string.Join("\n", v.Effects.Select(m =>
            $"{m.Kind} {m.Colour} {m.Bounds} {m.Clip} {string.Join(" ", m.Points)}"));
        static byte[] Pixels(Window w)
        {
            using var frame = w.CaptureRenderedFrame()!;
            using var stream = new MemoryStream();
            frame.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            return stream.ToArray();
        }
        void Same()
        {
            Dispatcher.UIThread.RunJobs();
            var fresh = new CartridgeDrawingView
            {
                Document = doc, ShowZoomIcon = true, Effect3D = view.Effect3D, Glow = view.Glow, Zoom = view.Zoom,
                Scroll = view.Scroll, Print = view.Print, Sheet = view.Sheet,
            };
            var fw = new Window { Width = w.Width, Height = w.Height, Content = fresh };
            fw.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                Pixels(w);
                Pixels(fw);
                foreach (var label in fresh.Labels.Take(3))
                {
                    var at = label.Box.Center;
                    w.MouseMove(at);
                    fw.MouseMove(at);
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal(Pixels(fw), Pixels(w));
                    Assert.Equal(fresh.HoverColumn, view.HoverColumn);
                    Assert.Equal(fresh.Labels, view.Labels);
                    Assert.Equal(Marks(fresh), Marks(view));
                }
            }
            finally { fw.Close(); }
        }

        try
        {
            Same();
            Assert.NotEmpty(view.Effects);
            doc.SetVar("caliberfile", "L3", "60");
            Same();
            view.Zoom = 2;
            view.Scroll = new Point(40, 60);
            Same();
            view.Glow = false;
            Same();
            view.Print = true;
            Same();
            w.Width = 600;
            Same();
            view.Sheet = true;
            Same();
            doc.SetVar("caliberfile", "L6", "85");
            Same();
        }
        finally { w.Close(); }
    }

    /// <summary>A pointer move that leaves the crosshair where it is (up or down the same pixel column, nearer
    /// the same curve) renders nothing; a move that shifts it, flips it to the other curve or leaves the curve still
    /// renders, and the crosshair and readout show the new place.</summary>
    [SampleAvaloniaFact]
    public async Task ChartPointer_RendersOnlyWhenTheCrosshairMoves()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = NoDb();
        var vm = new DocumentViewModel(ws, ws.Open(Samples.First), db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var chart = new ChartView { DataContext = vm };
        var w = new Window { Content = chart, Width = 900, Height = 500 };
        w.Show();
        try
        {
            for (int i = 0; i < 500 && vm.Curves.Count == 0; i++) await Task.Delay(20);
            await Task.Delay(100);
            static void Pump()
            {
                for (int i = 0; i < 3; i++)
                {
                    Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                }
                Dispatcher.UIThread.RunJobs();
            }
            Pump();
            var plot = chart.Plot.Plot;
            var cross = plot.GetPlottables().OfType<ScottPlot.Plottables.Crosshair>().Single();
            var main = vm.Curves.Last(c => c.IsMain);
            var readout = chart.FindControl<TextBlock>("Readout")!;
            void Raise(double x, double y) =>
                chart.Plot.RaiseEvent(new Avalonia.Input.PointerEventArgs(Avalonia.Input.InputElement.PointerMovedEvent, chart.Plot,
                    new Avalonia.Input.Pointer(Avalonia.Input.Pointer.GetNextFreeId(), Avalonia.Input.PointerType.Mouse, true),
                    chart.Plot, new Point(x, y), 0, new Avalonia.Input.PointerPointProperties(), Avalonia.Input.KeyModifiers.None));
            int Move(double x, double y)
            {
                int before = plot.RenderManager.RenderCount;
                Raise(x, y);
                Pump();
                return plot.RenderManager.RenderCount - before;
            }
            ScottPlot.Pixel On(double x, bool velocity)
            {
                var r = ChartSeries.ReadoutAt(main, x, vm.Units, vm.Axis)!;
                return plot.GetPixel(new ScottPlot.Coordinates(r.X, velocity ? r.Velocity : r.Pressure),
                    plot.Axes.Bottom, velocity ? plot.Axes.Right : plot.Axes.Left);
            }
            void Shows(double px)
            {
                var x = plot.GetCoordinates(new ScottPlot.Pixel((float)px, 0)).X;
                var r = ChartSeries.ReadoutAt(main, x, vm.Units, vm.Axis)!;
                Assert.True(cross.IsVisible);
                Assert.Equal(r.X, cross.Position.X);
                Assert.Equal(r.Text, readout.Text);
            }

            var v = On(main.X[^1] * 0.6, true);
            Assert.Equal(1, Move(v.X, v.Y));
            Shows(v.X);
            var shown = cross.Position;
            Assert.Equal(0, Move(v.X, v.Y + 1));   // same column, same curve: nothing to draw
            Assert.Equal(0, Move(v.X, v.Y - 1));
            Assert.Equal(shown, cross.Position);

            var p = On(main.X[^1] * 0.6, false);   // same column, nearer the pressure curve
            Assert.Equal(1, Move(p.X, p.Y));
            Assert.Same(plot.Axes.Left, cross.Axes.YAxis);

            var next = On(main.X[^1] * 0.7, false);
            Assert.Equal(1, Move(next.X, next.Y));
            Shows(next.X);

            // moves within one frame share one render (Refresh only queues an InvalidateVisual)
            int frame = plot.RenderManager.RenderCount;
            foreach (var f in new[] { 0.62, 0.64, 0.66 })
            {
                var at = On(main.X[^1] * f, false);
                Raise(at.X, at.Y);
            }
            Pump();
            Assert.Equal(frame + 1, plot.RenderManager.RenderCount);
            Shows(On(main.X[^1] * 0.66, false).X);

            var off = plot.GetPixel(new ScottPlot.Coordinates(main.X[^1] * 1.5, 0), plot.Axes.Bottom, plot.Axes.Left);
            if (off.X < chart.Plot.Bounds.Width)
            {
                Assert.Equal(1, Move(off.X, 50));   // past the curve: the crosshair goes
                Assert.False(cross.IsVisible);
                Assert.Equal("", readout.Text);
            }
        }
        finally { w.Close(); }
    }
}
