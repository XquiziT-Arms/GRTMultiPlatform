// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Powder Calibration..'s window: every button fits, narrow windows wrap them, chart drags move the model.</summary>
[Collection("IconSet")]   // one test sets ViewLook.Current.Sizes, app-wide
public sealed class PowderCalibrationWindowTests : IDisposable
{
    static readonly Settings S = new();
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("gmp-calwin-");

    public void Dispose() => _dir.Delete(true);

    /// <summary>The ladder sample with one measured charge, saved as a.grtload.</summary>
    string Saved()
    {
        var load = XDocument.Load(Samples.Load(Samples.Ladder));
        var mc = GrtLoad.Parse(load).P.mc;
        var tab = new XElement("measurement", new XAttribute("index", 5), new XAttribute("title", "Measurement"),
            new XElement("charge", new XAttribute("name", "C1"), new XAttribute("value", mc.ToString("R", Inv)),
                new XElement("shot", new XAttribute("name", "Shot #1"), new XAttribute("velocity", "800"),
                    new XAttribute("pressure", "0"))));
        load.Descendants("appendix").Single().Add(tab);
        var path = Path.Combine(_dir.FullName, "a.grtload");
        GrtLoadFile.Save(new LoadDocument(load), path);
        return path;
    }

    (PowderCalibrationWindow W, PowderCalibrationViewModel Vm) Open(double width, double height, string? file = null)
    {
        var user = new UserDb(Directory.CreateDirectory(Path.Combine(_dir.FullName, "user")).FullName);
        var vm = new PowderCalibrationViewModel(S, user, new FakeDialogs(), () => [], _ => { },
            new CalibrationPrefs { Files = file == null ? [] : [file] }, file);
        var w = new PowderCalibrationWindow { DataContext = vm, Width = width, Height = height };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return (w, vm);
    }

    static List<Button> Buttons(Window w) =>
        w.FindControl<WrapPanel>("ButtonPanel")!.Children.OfType<Button>().ToList();

    static Rect InWindow(Control c, Window w) =>
        new(c.TranslatePoint(new Point(0, 0), w)!.Value, c.Bounds.Size);

    [AvaloniaFact]
    public void Window_At1366x768_ShowsAllButtons()
    {
        var (w, _) = Open(1366, 768);
        var all = Buttons(w);
        Assert.True(all.Count >= 5);
        var window = new Rect(0, 0, w.Bounds.Width, w.Bounds.Height);
        foreach (var b in all)
        {
            Assert.True(b.IsVisible, $"{b.Name} hidden");
            Assert.True(window.Contains(InWindow(b, w)), $"{b.Name} at {InWindow(b, w)} outside {window}");
        }
        foreach (var name in new[] { "FileTree", "Chart", "Offsets", "LogList" })
            Assert.True(window.Contains(InWindow(w.FindControl<Control>(name)!, w)), $"{name} outside the window");
        w.Close();
    }

    // Add files.. offers the loads open in GMP or files picked from disk.
    [AvaloniaFact]
    public void AddButton_OffersOpenLoadsOrFiles()
    {
        var (w, vm) = Open(1366, 768);
        var add = w.FindControl<Button>("AddButton")!;
        var menu = Assert.IsType<MenuFlyout>(add.Flyout);
        menu.ShowAt(add);   // as a click does: the items bind to the window's view model once shown
        Dispatcher.UIThread.RunJobs();
        var items = menu.Items.OfType<MenuItem>().ToList();
        Assert.Equal([Strings.Get("Calibration_AddOpenLoads"), Strings.Get("Calibration_AddFromFiles")],
            items.Select(m => (string?)m.Header));
        Assert.Same(vm.AddOpenLoadsCommand, items[0].Command);
        Assert.Same(vm.AddFilesCommand, items[1].Command);
        menu.Hide();
        w.Close();
    }

    [AvaloniaFact]
    public void Window_Narrow_WrapsButtons()
    {
        var (w, _) = Open(700, 768);
        var all = Buttons(w);
        var window = new Rect(0, 0, w.Bounds.Width, w.Bounds.Height);
        Assert.True(all.Select(b => Math.Round(InWindow(b, w).Y)).Distinct().Count() >= 2, "buttons on one row");
        foreach (var b in all)
            Assert.True(window.Contains(InWindow(b, w)), $"{b.Name} at {InWindow(b, w)} outside {window}");
        // below 1100 px the offsets sit under the files, not beside the chart
        var files = InWindow(w.FindControl<Control>("FileTree")!, w);
        var chart = InWindow(w.FindControl<Control>("Chart")!, w);
        var offsets = InWindow(w.FindControl<Control>("Offsets")!, w);
        Assert.True(offsets.Y >= files.Bottom - 0.5, $"offsets {offsets} not under files {files}");
        Assert.True(offsets.Right <= chart.X + 0.5, $"offsets {offsets} not left of chart {chart}");
        w.Close();
    }

    // Files, graph and offsets a third of the width each; the graph over the parameters and sliders in
    // the middle, about 40 % of the window's height each; the log and buttons about a fifth; a splitter on every
    // border; the side panes' text smaller than the window's.
    [AvaloniaFact]
    public void Layout_ThreeEqualPanes_GraphOverParameters_SplittersOnEveryBorder()
    {
        var (w, _) = Open(1366, 768);
        Rect R(string name) => InWindow(w.FindControl<Control>(name)!, w);
        var files = R("FilesPane");
        var middle = R("Middle");
        var offsets = R("Offsets");
        foreach (var (pane, r) in new[] { ("files", files), ("middle", middle), ("offsets", offsets) })
            Assert.True(Math.Abs(r.Width - middle.Width) < 4, $"{pane} {r.Width:0} wide, middle {middle.Width:0}");
        Assert.True(files.Right <= middle.X && middle.Right <= offsets.X, "panes not side by side");

        var chart = R("Chart");
        var values = R("ParamsPane");
        Assert.True(values.Y >= chart.Bottom - 0.5, $"parameters {values} not under the chart {chart}");
        // at 768 high the parameters need more than half, so they get all they need and the chart the rest (see
        // ChartBorder_NeverHidesParameters); equal halves on a taller screen
        Assert.True(AllShown(w), $"parameters {values.Height:0} high, need {ParamsNeed(w):0}, chart {chart.Height:0}");
        var bottom = w.Bounds.Height - R("LogList").Y;
        Assert.True(Math.Abs(bottom / w.Bounds.Height - 0.2) < 0.06, $"log and buttons {bottom / w.Bounds.Height:P0} of the window");
        // the parameters and the model tick boxes moved out of the file pane
        Assert.True(R("FitKolbeBox").X >= middle.X, "model tick boxes not in the middle pane");
        Assert.True(R("ParamList").X >= middle.X, "parameters not in the middle pane");

        var splitters = w.GetVisualDescendants().OfType<GridSplitter>().Where(s => s.IsEffectivelyVisible).ToList();
        Assert.Equal(2, splitters.Count(s => s.ResizeDirection == GridResizeDirection.Columns));
        Assert.Equal(2, splitters.Count(s => s.ResizeDirection == GridResizeDirection.Rows));   // chart | values, body | log

        var heading = w.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == Strings.Get("Calibration_Files"));
        Assert.True(heading.FontSize < w.FontSize, $"files text {heading.FontSize} not under the window's {w.FontSize}");
        Assert.True(w.FindControl<TreeView>("FileTree")!.FontSize < w.FontSize);
        Assert.True(PowderCalibrationOffsetsView.Size < w.FontSize);
        w.Close();

        (w, _) = Open(1920, 1200);
        chart = R("Chart");
        values = R("ParamsPane");
        // equal halves, unless the parameters need more (the pressure exponent row): then they get it
        Assert.True(Math.Abs(chart.Height - values.Height) < 4 || AllShown(w) && values.Height > chart.Height,
            $"chart {chart.Height:0} high, parameters {values.Height:0}");
        Assert.True(Math.Abs(chart.Height / w.Bounds.Height - 0.4) < 0.06, $"chart {chart.Height / w.Bounds.Height:P0} of the window");
        w.Close();
    }

    /// <summary>Height all the parameter rows (or the BNP1 panel) need.</summary>
    static double ParamsNeed(Window w) => ((Control)w.FindControl<ScrollViewer>("ParamsPane")!.Content!).DesiredSize.Height;

    /// <summary>Every parameter shows, or the window is too short for that and the chart is down to its MinHeight.</summary>
    static bool AllShown(Window w)
    {
        var chart = w.FindControl<Control>("Chart")!;
        return w.FindControl<ScrollViewer>("ParamsPane")!.Bounds.Height >= ParamsNeed(w) - 1
               || chart.Bounds.Height <= chart.MinHeight + 1;
    }

    /// <summary>Every parameter shows, or the parameters have half the middle pane, or the chart is down to its
    /// MinHeight.</summary>
    static bool ShownOrHalf(Window w)
    {
        var middle = w.FindControl<Grid>("Middle")!;
        var half = (middle.Bounds.Height - w.FindControl<GridSplitter>("ChartSplitter")!.Bounds.Height) / 2;
        return AllShown(w) || w.FindControl<ScrollViewer>("ParamsPane")!.Bounds.Height >= half - 1;
    }

    // The chart/parameters border shoved the bottom parameters out of view. Dragged down as far as it goes it
    // now stops where every parameter still shows, or at equal halves when they need more; the chart gives way.
    [AvaloniaFact]
    public void ChartBorder_NeverHidesParameters()
    {
        foreach (var bnp1 in new[] { false, true })
        foreach (var (wd, ht) in new[] { (1366.0, 768.0), (1920.0, 1040.0) })
        {
            var (w, vm) = Open(wd, ht);
            vm.ShowKolbe = bnp1;
            Dispatcher.UIThread.RunJobs();
            var middle = w.FindControl<Grid>("Middle")!;
            // what the splitter does at the end of a long drag down: the chart row takes all but the splitter
            middle.RowDefinitions[0].Height = new GridLength(middle.Bounds.Height, GridUnitType.Star);
            middle.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
            Dispatcher.UIThread.RunJobs();
            var pane = w.FindControl<ScrollViewer>("ParamsPane")!;
            var chart = w.FindControl<Control>("Chart")!;
            var where = $"{wd}x{ht} BNP1 {bnp1}";
            Assert.True(ShownOrHalf(w), $"{where}: parameters {pane.Bounds.Height:0} high, need {ParamsNeed(w):0}, chart {chart.Bounds.Height:0}");
            Assert.True(chart.Bounds.Height >= chart.MinHeight - 1, $"{where}: chart {chart.Bounds.Height:0} high");
            Assert.True(InWindow(pane, w).Bottom <= w.Bounds.Height, $"{where}: parameters run off the window");
            w.Close();
        }
    }

    /// <summary>Nothing is drawn over the splitter: its full height can still be hit, so it can be grabbed again.</summary>
    static void AssertGrabbable(Window w, GridSplitter s, string where)
    {
        // hit-testing reads the last rendered frame; a render can lay out again (KeepParamsInView), so twice
        for (int i = 0; i < 2; i++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
        var r = InWindow(s, w);
        Assert.True(r.Height >= 4, $"{where}: {s.Name} {r.Height:0} high");
        Assert.True(r.Y >= 0 && r.Bottom <= w.Bounds.Height, $"{where}: {s.Name} at {r} outside the window");
        foreach (var y in new[] { r.Y + 2, r.Center.Y, r.Bottom - 2 })   // inside the layout rounding
        {
            var hit = w.InputHitTest(new Point(r.Center.X, y)) as Visual;
            Assert.True(hit == s || hit?.FindAncestorOfType<GridSplitter>() == s,
                $"{where}: {(hit as Control)?.Name ?? hit?.GetType().Name} over {s.Name} at y {y:0}");
        }
    }

    // The log's border dragged down as far as it goes vanished (the log list, kept at its MinHeight in a
    // row the splitter took to nothing, was drawn over it) and could not be raised again. Up as far as it goes, the same
    // must not happen with the panes above.
    [AvaloniaFact]
    public void LogBorder_DraggedToEitherEnd_StaysVisibleAndGrabbable()
    {
        foreach (var down in new[] { true, false })
        {
            var (w, _) = Open(1366, 768);
            var root = w.FindControl<Grid>("Root")!;
            // what the splitter does at the end of a long drag: one row takes all but the splitter
            root.RowDefinitions[0].Height = new GridLength(down ? root.Bounds.Height : 0, GridUnitType.Star);
            root.RowDefinitions[2].Height = new GridLength(down ? 0 : root.Bounds.Height, GridUnitType.Star);
            Dispatcher.UIThread.RunJobs();
            var where = down ? "down" : "up";
            AssertGrabbable(w, w.FindControl<GridSplitter>("LogSplitter")!, where);
            var log = InWindow(w.FindControl<Control>("LogList")!, w);
            // within the layout rounding (a pixel)
            Assert.True(log.Y >= InWindow(w.FindControl<Control>("LogSplitter")!, w).Bottom - 1.5, $"{where}: log {log} over its border");
            Assert.True(log.Bottom <= InWindow(w.FindControl<Control>("ButtonPanel")!, w).Y + 1.5, $"{where}: log {log} over the buttons");
            AssertGrabbable(w, w.FindControl<GridSplitter>("ChartSplitter")!, where);
            w.Close();
        }
    }

    // The chart/parameters border must reach equal heights for the two panes (it stopped where every
    // parameter showed, two thirds down at 768 high); their text is smaller so more of them show. Up as far as it goes
    // the chart keeps its MinHeight and the border stays grabbable.
    [SampleAvaloniaFact]
    public void ChartBorder_ReachesEqualHalves_SmallerParameterText()
    {
        var (w, vm) = OpenReady();
        foreach (var bnp1 in new[] { false, true })
        {
            vm.ShowKolbe = bnp1;
            Dispatcher.UIThread.RunJobs();
            var middle = w.FindControl<Grid>("Middle")!;
            middle.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
            middle.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
            Dispatcher.UIThread.RunJobs();
            var chart = w.FindControl<Control>("Chart")!;
            var pane = w.FindControl<ScrollViewer>("ParamsPane")!;
            var where = $"BNP1 {bnp1}";
            Assert.True(Math.Abs(chart.Bounds.Height - pane.Bounds.Height) < 2,
                $"{where}: chart {chart.Bounds.Height:0} high, parameters {pane.Bounds.Height:0} (need {ParamsNeed(w):0})");
            Assert.True(w.FindControl<ItemsControl>("ParamList")!.FontSize < w.FontSize, "parameter text not smaller");
            var box = pane.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);
            Assert.True(box.FontSize < w.FontSize, $"{where}: value box text {box.FontSize} not under the window's {w.FontSize}");

            // down as far as it goes: parameters that need more than half stop at equal halves
            middle.RowDefinitions[0].Height = new GridLength(middle.Bounds.Height, GridUnitType.Star);
            middle.RowDefinitions[2].Height = new GridLength(0, GridUnitType.Star);
            Dispatcher.UIThread.RunJobs();
            var need = ParamsNeed(w);
            if (need > pane.Bounds.Height + 1)
                Assert.True(Math.Abs(chart.Bounds.Height - pane.Bounds.Height) < 2,
                    $"{where}: dragged down, chart {chart.Bounds.Height:0} high, parameters {pane.Bounds.Height:0} (need {need:0})");
            else Assert.True(pane.Bounds.Height >= need - 1, $"{where}: dragged down, parameters {pane.Bounds.Height:0} high, need {need:0}");
            AssertGrabbable(w, w.FindControl<GridSplitter>("ChartSplitter")!, $"{where} down");

            middle.RowDefinitions[0].Height = new GridLength(0, GridUnitType.Star);
            middle.RowDefinitions[2].Height = new GridLength(middle.Bounds.Height, GridUnitType.Star);
            Dispatcher.UIThread.RunJobs();
            Assert.True(chart.Bounds.Height >= chart.MinHeight - 1, $"{where}: chart {chart.Bounds.Height:0} high, dragged up");
            AssertGrabbable(w, w.FindControl<GridSplitter>("ChartSplitter")!, $"{where} up");
        }
        w.Close();
    }

    // In a restored-down window the parameters scroll, and the scroll bar was drawn over the pane's
    // right edge, cutting off the last character of the values. The bar now has its own strip.
    [SampleAvaloniaFact]
    public void ParamsScrollBar_DoesNotCoverTheValues()
    {
        var (w, _) = OpenReady();
        var middle = w.FindControl<Grid>("Middle")!;
        middle.RowDefinitions[0].Height = new GridLength(middle.Bounds.Height, GridUnitType.Star);
        middle.RowDefinitions[2].Height = new GridLength(0, GridUnitType.Star);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        var pane = w.FindControl<ScrollViewer>("ParamsPane")!;
        Assert.True(ParamsNeed(w) > pane.Bounds.Height + 1, "parameters fit, no scroll bar to test");
        var bar = pane.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>()
            .Single(b => b.TemplatedParent == pane && b.Orientation == Avalonia.Layout.Orientation.Vertical);
        Assert.True(bar.IsEffectivelyVisible, "no vertical scroll bar");
        // the bar's widest (hovered) look: an auto-hiding bar grows over the content when the mouse is near it
        var barLeft = InWindow(bar, w).X;
        var paneRight = InWindow(pane, w).Right;
        Assert.True(barLeft < paneRight - 1, "scroll bar has no width");
        var cut = pane.GetVisualDescendants().OfType<Control>()
            .Where(c => c is TextBox or CheckBox or TextBlock && c.IsEffectivelyVisible)
            .Select(c => (c, r: InWindow(c, w)))
            .Where(x => x.r.Bottom > InWindow(pane, w).Y && x.r.Y < InWindow(pane, w).Bottom && x.r.Right > barLeft + 0.5)
            .Select(x => $"{x.c.GetType().Name} '{(x.c as TextBox)?.Text ?? (x.c as TextBlock)?.Text}' right {x.r.Right:0} > bar {barLeft:0}")
            .ToList();
        Assert.True(cut.Count == 0, string.Join("; ", cut));
        w.Close();
    }

    // With no load files listed every pane was blank; the chart now says how to start, and the
    // message goes once a file is added.
    [SampleAvaloniaFact]
    public void EmptyList_ShowsHowToStart_UntilAFileIsAdded()
    {
        var (w, vm) = Open(1366, 768);
        bool HintShown() => w.GetVisualDescendants().OfType<TextBlock>()
            .Any(t => t.IsEffectivelyVisible && t.Text == Strings.Get("Calibration_Empty"));
        Assert.False(vm.HasFiles);
        Assert.True(HintShown(), "empty window shows no hint");
        var hint = InWindow(w.FindControl<Control>("EmptyHint")!, w);
        Assert.True(InWindow(w.FindControl<Control>("Chart")!, w).Contains(hint.Center), "hint not on the chart");
        var deadline = DateTime.UtcNow.AddSeconds(10);
        var adding = vm.AddFilesAsync([Saved()]);
        while (!adding.IsCompleted && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.HasFiles);
        Assert.False(HintShown(), "hint still shown with a file listed");
        w.Close();
    }

    [SampleAvaloniaFact]
    public void ChartDrag_Ba_UpdatesModel()
    {
        var (w, vm) = Open(1366, 768, Saved());
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!vm.Ready.IsCompleted && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(vm.Model);
        Assert.DoesNotContain(w.GetVisualDescendants().OfType<TextBlock>(),   // the manual-loads hint is BNP1 only
            t => t.IsEffectivelyVisible && t.Text == Strings.Get("Calibration_Bnp1Manual"));
        var chart = w.FindControl<PropellantChartView>("Chart")!;
        chart.RaiseHandleDragged(new ChartHandleDrag("Ba", 0, 0.75, false));
        Assert.Equal(0.75, vm.Model!.Get("Ba"), 9);
        chart.RaiseHandleDragged(new ChartHandleDrag("Ba", 0, 50, false));
        Assert.Equal(20, vm.Model!.Get("Ba"), 9);   // clamped to 0.1..20
        Assert.True(vm.HasUnsavedFit);   // a drag is unsaved work
        vm.ResetCommand.Execute(null);
        w.Close();
    }

    // BNP1 mode fits Ba only: the chart shows Ba·f(z) with BNP1's fixed form function and no handles, and the
    // hint no longer talks about dragging (the chart was hidden and the GRT hint stayed).
    [SampleAvaloniaFact]
    public void Bnp1Mode_ChartShowsBaTimesForm_NoHandles()
    {
        var path = Saved();
        var store = Bnp1PowderStore.Load(Path.Combine(_dir.FullName, "bnp1-powders.json"));
        var s = new Settings { Model = InteriorModel.Bnp1, Bnp1Powder = store.Resolve };
        store.SeedSettings = s;
        store.SetDefault(PowderModel.From(GrtLoadFile.Open(path).Xml).Key, Bnp1Base.Single, 0.6);
        var user = new UserDb(Directory.CreateDirectory(Path.Combine(_dir.FullName, "user")).FullName);
        var vm = new PowderCalibrationViewModel(s, user, new FakeDialogs(), () => [], _ => { }, new CalibrationPrefs { Files = [path] },
            path, null, () => store);
        var w = new PowderCalibrationWindow { DataContext = vm, Width = 1366, Height = 768 };
        w.Show();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!vm.Ready.IsCompleted && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.ShowKolbe);
        var chart = w.FindControl<PropellantChartView>("Chart")!;
        Assert.True(chart.IsVisible);
        w.CaptureRenderedFrame();
        var p = chart.Picture!;
        Assert.False(p.Empty);
        var line = Assert.Single(p.Curve);
        Assert.Empty(p.Markers);
        // Ba·f(0) = the BNP1 Ba, drawn per bar like its box shows it
        Assert.Equal(p.Plot.Y + p.Plot.H - Bnp1Book.ToBookBa(0.6) * p.YPerBa, line.Points[0].Y, 6);
        Assert.Contains(w.GetVisualDescendants().OfType<TextBlock>(),
            t => t.IsEffectivelyVisible && t.Text == Strings.Get("Calibration_Bnp1Hint"));
        Assert.Contains(w.GetVisualDescendants().OfType<TextBlock>(),   // BNP1: Ba from manual loads
            t => t.IsEffectivelyVisible && t.Text == Strings.Get("Calibration_Bnp1Manual"));
        Assert.DoesNotContain(w.GetVisualDescendants().OfType<TextBlock>(),
            t => t.IsEffectivelyVisible && t.Text == Strings.Get("Calibration_Hint"));
        w.Close();
    }

    // Clicking a file's name picks the row (Remove turns on) and leaves its tick alone; the tick box
    // was the whole row, so a click only toggled the tick and nothing was ever picked.
    [SampleAvaloniaFact]
    public void TreeClick_OnName_PicksTheRow()
    {
        var (w, vm) = Open(1366, 768, Saved());
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!vm.Ready.IsCompleted && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        var tree = w.FindControl<TreeView>("FileTree")!;
        ((TreeViewItem)tree.TreeContainerFromItem(vm.Powders[0])!).IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame();
        var file = vm.Powders[0].Files[0];
        var row = (TreeViewItem)tree.TreeContainerFromItem(file)!;
        var name = row.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == file.Name);
        var at = name.TranslatePoint(new Point(name.Bounds.Width / 2, name.Bounds.Height / 2), w)!.Value;
        w.MouseDown(at, Avalonia.Input.MouseButton.Left);
        w.MouseUp(at, Avalonia.Input.MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(file, vm.SelectedNode);
        Assert.True(w.FindControl<Button>("RemoveButton")!.IsEffectivelyEnabled);
        Assert.True(file.IsChecked);
        w.Close();
    }

    // A click on a charge's small check box in the offsets list ticks it off, and on again.
    [SampleAvaloniaFact]
    public void OffsetsCheckBox_Click_TicksTheChargeOffAndOn()
    {
        var (w, vm) = Open(1366, 768, Saved());
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((!vm.Ready.IsCompleted || !vm.Computing.IsCompleted || vm.Offsets == null) && DateTime.UtcNow < deadline)
            Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        var view = w.FindControl<PowderCalibrationOffsetsView>("OffsetsView")!;
        Assert.Same(vm.Offsets, view.Result);
        var box = PowderCalibrationOffsetsView.BoxRect(0);
        Assert.True(box.Width < 16);   // smaller than the file list's boxes, as asked
        var at = view.TranslatePoint(box.Center, w)!.Value;
        void Click() { w.MouseDown(at, Avalonia.Input.MouseButton.Left); w.MouseUp(at, Avalonia.Input.MouseButton.Left); Dispatcher.UIThread.RunJobs(); }
        Click();
        Assert.True(vm.Offsets!.Rows[0].Off);
        Assert.Null(vm.Offsets.Vmax);
        Assert.Same(vm.Offsets, view.Result);
        int n = 0;
        view.ChargeToggled += (_, _) => n++;
        Assert.Equal(0, view.RowAt(view.TranslatePoint(box.Center, view)!.Value));
        Click();
        Assert.Equal(1, n);
        Assert.False(vm.Offsets!.Rows[0].Off);
        Assert.Equal(1, vm.Offsets.Vmax!.Count);
        Assert.Equal(-1, view.RowAt(view.TranslatePoint(new Point(view.Bounds.Width / 2, box.Center.Y), view)!.Value));   // the text is not the box
        w.Close();
    }

    // A charge row longer than the offsets pane (a long file name) scrolls sideways instead of being cut
    // at the pane's edge, so its deviations can be read.
    [SampleAvaloniaFact]
    public void OffsetsRows_WiderThanThePane_ScrollSideways()
    {
        var path = Saved();
        var longName = Path.Combine(_dir.FullName, "24in Savage 200sst N140 ladder test with a rather long file name.grtload");
        File.Move(path, longName);
        var (w, vm) = Open(1000, 700, longName);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((!vm.Ready.IsCompleted || !vm.Computing.IsCompleted || vm.Offsets == null) && DateTime.UtcNow < deadline)
            Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        var view = w.FindControl<PowderCalibrationOffsetsView>("OffsetsView")!;
        var scroll = w.FindControl<ScrollViewer>("Offsets")!;
        Assert.NotNull(view.Result);
        Assert.True(view.NaturalWidth() > scroll.Viewport.Width, $"{view.NaturalWidth()} vs {scroll.Viewport.Width}");
        Assert.True(view.Bounds.Width >= view.NaturalWidth() - 0.5, $"{view.Bounds.Width} vs {view.NaturalWidth()}");
        Assert.True(scroll.Extent.Width > scroll.Viewport.Width + 1, $"{scroll.Extent.Width} vs {scroll.Viewport.Width}");
        w.Close();
    }

    // The tree marks the powder Fit and Save work on: the open load's, then the one of files just added.
    [SampleAvaloniaFact]
    public void Tree_MarksTheShownPowder_TheOpenLoadsThenTheAddedFiles()
    {
        LoadDocument Named(string powder) { var d = new LoadDocument(GrtLoadFile.Open(Saved()).Xml); d.Set("propellant", "pname", powder); return d; }
        var older = Path.Combine(_dir.FullName, "older.grtload");
        GrtLoadFile.Save(Named("Older powder"), older);
        var added = Path.Combine(_dir.FullName, "added.grtload");
        GrtLoadFile.Save(Named("Added powder"), added);
        var mine = Saved();
        var user = new UserDb(Directory.CreateDirectory(Path.Combine(_dir.FullName, "user")).FullName);
        var vm = new PowderCalibrationViewModel(S, user, new FakeDialogs(), () => [], _ => { }, new CalibrationPrefs { Files = [older, mine] }, mine);
        var w = new PowderCalibrationWindow { DataContext = vm, Width = 1366, Height = 768 };
        w.Show();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!vm.Ready.IsCompleted && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        var tree = w.FindControl<TreeView>("FileTree")!;
        var shown = Assert.IsType<CalibrationPowderNode>(tree.SelectedItem);
        Assert.Same(vm.SelectedPowder, shown);
        Assert.Equal(PowderModel.From(GrtLoadFile.Open(mine).Xml).Key, shown.Key);
        var adding = vm.AddFilesAsync([added]);
        while (!adding.IsCompleted && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Added powder", Assert.IsType<CalibrationPowderNode>(tree.SelectedItem).Key.Name);
        w.Close();
    }

    // Picking a file in the tree enables Remove, and Delete takes it off the list.
    [SampleAvaloniaFact]
    public void TreeSelection_Delete_RemovesTheFile()
    {
        var (w, vm) = Open(1366, 768, Saved());
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!vm.Ready.IsCompleted && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        var remove = w.FindControl<Button>("RemoveButton")!;
        var tree = w.FindControl<TreeView>("FileTree")!;
        Assert.Same(vm.Powders[0], tree.SelectedItem);   // The shown powder is marked, so it is what Remove takes
        Assert.True(w.FindControl<Button>("ClearButton")!.IsEffectivelyEnabled);
        ((TreeViewItem)tree.TreeContainerFromItem(vm.Powders[0])!).IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        tree.SelectedItem = vm.Powders[0].Files[0];
        Dispatcher.UIThread.RunJobs();
        Assert.True(remove.IsEffectivelyEnabled);
        Assert.True(tree.TreeContainerFromItem(vm.Powders[0].Files[0])!.Focus());   // the picked row, as a click leaves it
        w.KeyPress(Avalonia.Input.Key.Delete, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Delete, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(vm.Powders);
        w.Close();
    }

    [Fact]
    public void OffsetsRow_ShowsPredictedPressureAndBurn()
    {
        var row = new CalibrationRow("a.grtload", "C1", 0.003, 816.3, 798.2, -0.0227, 3539, 3171, -0.116, 87.4, 99.2);
        var s = PowderCalibrationOffsetsView.Detail(row, Inv);
        Assert.Contains("816 → 798 m/s", s);
        Assert.Contains("3539 → 3171 bar", s);
        Assert.Contains("87% of max", s);
        Assert.Contains("99% burnt", s);
        var noP = PowderCalibrationOffsetsView.Detail(row with { MeasuredBar = null, PmaxDev = null }, Inv);
        Assert.Contains("— → 3171 bar", noP);
    }

    // The offsets follow the velocity and pressure units.
    [Fact]
    public void OffsetsRow_InImperialUnits()
    {
        var row = new CalibrationRow("a.grtload", "C1", 0.003, 816.3, 798.2, -0.0227, 3539, 3171, -0.116, 87.4, 99.2);
        var s = PowderCalibrationOffsetsView.Detail(row, Inv, UnitSet.Imperial);
        Assert.Contains("2678 → 2619 ft/s", s);
        Assert.Contains("51329 → 45991 psi", s);
        Assert.Contains("87% of max", s);
    }

    // Each row's title carries the measured charge mass, as the Measurements table shows it.
    [Fact]
    public void OffsetsRow_TitleShowsMeasuredCharge()
    {
        var row = new CalibrationRow("Payson ladder.grtload", "Charge 1", 47.5 * 0.00006479891, 816.3, 798.2, -0.0227, 3539, 3171, -0.116, 87.4, 99.2);
        Assert.Equal("Payson ladder · Charge 1 · 47.50 gr", PowderCalibrationOffsetsView.Head(row, UnitSet.Imperial));
        Assert.Equal("Payson ladder · Charge 1 · 3.078 g", PowderCalibrationOffsetsView.Head(row, UnitSet.Metric));
    }

    (PowderCalibrationWindow W, PowderCalibrationViewModel Vm) OpenReady()
    {
        var (w, vm) = Open(1366, 768, Saved());
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!vm.Ready.IsCompleted && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        return (w, vm);
    }

    static TextBox ParamBox(Window w, string name) =>
        w.GetVisualDescendants<TextBox>().First(t => t.DataContext is CalibrationParam p && p.Name == name && t.IsVisible);

    static void Enter(Window w)
    {
        w.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
    }

    // A value typed and ended with Enter runs at once, as in the main window; it did nothing until focus left
    // the box (a lock tick did that).
    [SampleAvaloniaFact]
    public void Param_Enter_CommitsTheValue()
    {
        var (w, vm) = OpenReady();
        var box = ParamBox(w, "Qex");
        var qex = Math.Round(vm.Model!.Get("Qex") * 1.1);
        box.Focus();
        box.Text = qex.ToString(CultureInfo.CurrentCulture);
        Enter(w);
        Assert.Equal(qex, vm.Model!.Get("Qex"), 9);
        Assert.False(box.IsFocused);
        w.Close();
    }

    // Enter again opens the same value, selected, without a click or backspacing.
    [SampleAvaloniaFact]
    public void Param_EnterAgain_ReopensTheValueSelected()
    {
        var (w, _) = OpenReady();
        var box = ParamBox(w, "Ba");
        box.Focus();
        Enter(w);
        Assert.False(box.IsFocused);
        Enter(w);
        Assert.True(box.IsFocused);
        Assert.True(box.Text is { Length: > 0 } t && Math.Min(box.SelectionStart, box.SelectionEnd) == 0
            && Math.Max(box.SelectionStart, box.SelectionEnd) == t.Length);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void Param_LimitedValue_HasASlider()
    {
        var (w, _) = OpenReady();
        var sliders = w.GetVisualDescendants<Slider>().Where(s => s.DataContext is CalibrationParam && s.IsVisible)
            .Select(s => ((CalibrationParam)s.DataContext!).Name).ToList();
        // Qex, pc and pcd too
        Assert.Equal(PowderCalibrationFit.Fitted.Concat(PowderCalibrationFit.OptIn).OrderBy(n => n), sliders.OrderBy(n => n));
        w.Close();
    }

    // Pc and pcd pick their unit beside the value; Qex, pc and pcd have lock boxes, ticked at first
    [SampleAvaloniaFact]
    public void Param_PcPcd_UnitPicker_QexPcPcd_LockBoxes()
    {
        var (w, vm) = OpenReady();
        var pickers = w.GetVisualDescendants<ComboBox>().Where(c => c.DataContext is CalibrationParam && c.IsVisible).ToList();
        Assert.Equal(["pc", "pcd"], pickers.Select(c => ((CalibrationParam)c.DataContext!).Name).Order());
        var locks = w.GetVisualDescendants<CheckBox>().Where(c => c.DataContext is CalibrationParam && c.IsVisible)
            .ToDictionary(c => ((CalibrationParam)c.DataContext!).Name);
        Assert.All(new[] { "Qex", "pc", "pcd" }, n => Assert.True(locks[n].IsChecked, n));
        var pc = pickers.Single(c => ((CalibrationParam)c.DataContext!).Name == "pc");
        pc.SelectedIndex = 1;
        Assert.Equal(UnitCatalog.PoundPerCubicFoot, vm.Units["pc", Quantity.Density]);
        var row = (CalibrationParam)pc.DataContext!;
        Assert.Equal(UnitCatalog.PoundPerCubicFoot.FromBase(vm.Model!.Get("pc")).ToString("G6", System.Globalization.CultureInfo.CurrentCulture), row.Text);
        w.Close();
    }

    // Arrow keys move each slider by its value's step, Page Up/Down by ten steps
    [SampleAvaloniaFact]
    public void Param_Slider_ArrowStepFitsItsValue()
    {
        var (w, _) = OpenReady();
        foreach (var s in w.GetVisualDescendants<Slider>().Where(s => s.DataContext is CalibrationParam && s.IsVisible))
        {
            var step = PowderCalibrationFit.Step(((CalibrationParam)s.DataContext!).Name)!.Value;
            Assert.Equal(step, s.SmallChange, 12);
            Assert.Equal(10 * step, s.LargeChange, 12);
        }
        w.Close();
    }

    /// <summary>The offsets panel's rows and text follow View ▸ Text size like the window around it.</summary>
    [AvaloniaFact]
    public void OffsetsView_GrowsWithTheGuiText()
    {
        try
        {
            var v = new PowderCalibrationOffsetsView();
            v.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var one = v.DesiredSize;
            ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 1);
            v.InvalidateMeasure();
            v.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.Equal(one.Width * 1.5, v.DesiredSize.Width, 3);
            Assert.Equal(one.Height * 1.5, v.DesiredSize.Height, 3);
        }
        finally { ViewLook.Current.Sizes = ViewSizes.Standard; }
    }

    // Fit, Abort, Reset, Save, Apply and Clear have keyboard shortcuts (Ctrl, Cmd on a Mac), only in
    // this window; a text box keeps its own Ctrl+C (copy).
    [SampleAvaloniaFact]
    public void Shortcuts_RunTheButtons_OnlyInThisWindow()
    {
        var file = Saved();
        var user = new UserDb(Directory.CreateDirectory(Path.Combine(_dir.FullName, "user")).FullName);
        var dialogs = new FakeDialogs();
        var vm = new PowderCalibrationViewModel(S, user, dialogs, () => [], _ => { }, new CalibrationPrefs { Files = [file] }, file);
        var w = new PowderCalibrationWindow { DataContext = vm, Width = 1366, Height = 768 };
        var other = new Window { Width = 300, Height = 200 };
        w.Show();
        other.Show();
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!vm.Ready.IsCompleted && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();
            var cmd = OperatingSystem.IsMacOS() ? Avalonia.Input.KeyModifiers.Meta : Avalonia.Input.KeyModifiers.Control;
            var bound = w.KeyBindings.ToDictionary(b => b.Gesture!, b => b.Command);
            Avalonia.Input.KeyGesture G(Avalonia.Input.Key k) => new(k, cmd);
            Assert.Same(vm.FitCommand, bound[G(Avalonia.Input.Key.F)]);
            Assert.Same(vm.AbortCommand, bound[G(Avalonia.Input.Key.B)]);
            Assert.Same(vm.ResetCommand, bound[G(Avalonia.Input.Key.R)]);
            Assert.Same(vm.SaveToUserDbCommand, bound[G(Avalonia.Input.Key.S)]);
            Assert.Equal(4, bound.Count);   // Apply and Clear: OnKeyDown

            void Press(Window on, Avalonia.Input.Key key, Avalonia.Input.PhysicalKey physical)
            {
                on.KeyPress(key, (Avalonia.Input.RawInputModifiers)cmd, physical, null);
                Dispatcher.UIThread.RunJobs();
            }
            var applyAsked = Strings.Format("Calibration_ApplyConfirm", Path.GetFileName(file));
            Assert.NotEmpty(vm.Powders);
            Assert.True(vm.ApplyToFilesCommand.CanExecute(null));
            // in a text box Ctrl+A selects all and Ctrl+C copies: no Apply, no Clear
            var qex = ParamBox(w, "Qex");
            w.Activate();
            qex.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.True(qex.IsFocused);
            Press(w, Avalonia.Input.Key.A, Avalonia.Input.PhysicalKey.A);   // (headless text boxes take Ctrl on every OS)
            Press(w, Avalonia.Input.Key.C, Avalonia.Input.PhysicalKey.C);
            Assert.Empty(dialogs.Asked);
            Assert.NotEmpty(vm.Powders);
            // another window: not this window's shortcut
            other.Activate();
            Press(other, Avalonia.Input.Key.A, Avalonia.Input.PhysicalKey.A);
            Press(other, Avalonia.Input.Key.C, Avalonia.Input.PhysicalKey.C);
            Assert.Empty(dialogs.Asked);
            Assert.NotEmpty(vm.Powders);
            // the tree focused: Ctrl+A is Apply (asked, no), Ctrl+C is Clear (asked, yes)
            w.Activate();
            var tree = w.FindControl<TreeView>("FileTree")!;
            Assert.True(((TreeViewItem)tree.TreeContainerFromItem(vm.Powders[0])!).Focus());
            Dispatcher.UIThread.RunJobs();
            Assert.IsNotType<TextBox>(w.FocusManager!.GetFocusedElement());
            Press(w, Avalonia.Input.Key.A, Avalonia.Input.PhysicalKey.A);
            Assert.Equal([applyAsked], dialogs.Asked);
            dialogs.Confirms.Enqueue(true);
            Press(w, Avalonia.Input.Key.C, Avalonia.Input.PhysicalKey.C);
            Assert.Equal([applyAsked, Strings.Get("Calibration_ClearConfirm")], dialogs.Asked);
            Assert.Empty(vm.Powders);
        }
        finally { other.Close(); w.Close(); }
    }
}
