// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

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
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The propellant chart control: renders at any size, redraws on propellant changes, sits beside the
/// result summary and follows View → Propellant graph.</summary>
public class PropellantChartViewTests
{
    static LoadDocument H4831SC()
    {
        var doc = LoadDocument.CreateEmpty();
        foreach (var (n, v) in new[]
                 {
                     ("mname", "Hodgdon"), ("pname", "H4831SC"), ("Ba", "0.4372495"), ("a0", "0.4014"), ("a1", "0"),
                     ("z1", "0.5063"), ("z2", "0.8091"), ("tcc", "0"), ("tch", "0"),
                 })
            doc.Set("propellant", n, v);
        return doc;
    }

    static (Window, PropellantChartView) Show(LoadDocument? doc, double w, double h)
    {
        var view = new PropellantChartView { Document = doc };
        var win = new Window { Width = w, Height = h, Content = view };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        return (win, view);
    }

    static void Redraw(Window win)
    {
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
    }

    [SampleAvaloniaTheory]
    [InlineData(10, 10)]
    [InlineData(200, 250)]
    [InlineData(4000, 4000)]
    public void Render_TinyAndHuge_DoesNotThrow(double w, double h)
    {
        var (win, view) = Show(H4831SC(), w, h);
        if (w < PropellantChart.MinSize) Assert.Null(view.Picture);
        else Assert.NotEmpty(view.Picture!.Curve);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void NoDocument_EmptyFrame()
    {
        var (win, view) = Show(null, 200, 250);
        Assert.True(view.Picture!.Empty);
        Assert.Null(view.Picture.Title);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void ReadsTheLoadsInputs_TitleFromMakerAndName()
    {
        var (win, view) = Show(H4831SC(), 400, 400);
        Assert.Equal("Hodgdon H4831SC", view.Picture!.Title!.Text);
        Assert.Equal(1.7506, view.Picture.Zb, 4);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Texts_FromStrings()
    {
        var (win, view) = Show(H4831SC(), 800, 800);
        Assert.Equal([Strings.Get("PropChart_Model"), Strings.Get("PropChart_TempDeviation")],
            view.Picture!.Labels.Where(l => l.Kind == LabelKind.Legend).Select(l => l.Text));
        Assert.Contains(view.Picture.Labels, l => l.Text == Strings.Get("PropChart_AxisZ"));
        win.Close();
    }

    [SampleAvaloniaFact]
    public void PropellantChange_AndUndo_Redraw()
    {
        var doc = H4831SC();
        var (win, view) = Show(doc, 200, 250);
        doc.Set("propellant", "pname", "H4350");
        Redraw(win);
        Assert.Equal("Hodgdon H4350", view.Picture!.Title!.Text);

        doc.Undo();
        Redraw(win);
        Assert.Equal("Hodgdon H4831SC", view.Picture!.Title!.Text);
        win.Close();
    }

    [AvaloniaFact]
    public void OtherSectionChange_NoRedraw()
    {
        var doc = H4831SC();
        var (win, view) = Show(doc, 200, 250);
        var before = view.Picture;
        doc.Set("cartridge", "oal", "80");
        Redraw(win);
        Assert.Same(before, view.Picture);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void ValueChanged_FromWorkerThread_RedrawsOnUiThread()
    {
        var doc = H4831SC();
        var (win, view) = Show(doc, 200, 250);
        Worker.Run(() => doc.Set("propellant", "mname", "Worker"));
        Redraw(win);
        Assert.Equal("Worker H4831SC", view.Picture!.Title!.Text);
        win.Close();
    }

    /// <summary>Whether a handler targeting the view is on the document's ValueChanged (the event's backing field).</summary>
    static bool Listens(LoadDocument doc, object target) =>
        (typeof(LoadDocument).GetField("ValueChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(doc) as Delegate)?.GetInvocationList().Any(d => ReferenceEquals(d.Target, target)) == true;

    [AvaloniaFact]
    public void Detached_StopsListening_DocumentSwap_Follows()
    {
        var doc1 = H4831SC();
        var doc2 = H4831SC();
        var (win, view) = Show(doc1, 200, 250);
        view.Document = doc2;
        Dispatcher.UIThread.RunJobs();
        Assert.False(Listens(doc1, view));
        Assert.True(Listens(doc2, view));
        win.Content = null;   // detached
        Dispatcher.UIThread.RunJobs();
        Assert.False(Listens(doc2, view));
        win.Close();
    }

    [Fact]
    public void ColourKeys_AllInDefaultDark()
    {
        var dark = ColorPresets.Default().All.First(p => p.Name == "DefaultDark").Values.Select(kv => kv.Key).ToHashSet();
        foreach (var c in Enum.GetValues<ChartColour>())
            Assert.True(dark.Contains(PropellantChartView.Key(c)), PropellantChartView.Key(c));
    }

    // ---- ChartBesidePanel ------------------------------------------------------------------------------------------

    static (Window, Border Summary, Border Chart) Beside(double width, bool chartVisible = true)
    {
        var summary = new Border { Height = 200 };
        var chart = new Border { IsVisible = chartVisible };
        var panel = new ChartBesidePanel { Children = { summary, chart }, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var win = new Window { Width = width, Height = 600, Content = panel };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        return (win, summary, chart);
    }

    [AvaloniaFact]
    public void Beside_ChartAsHighAsTheSummary_GrtRatio_TopRight()
    {
        var (win, summary, chart) = Beside(800);
        Assert.Equal(new Rect(800 - 190, 0, 190, 200), chart.Bounds);
        Assert.Equal(new Rect(0, 0, 800 - 190 - ChartBesidePanel.Gap, 200), summary.Bounds);
        win.Close();
    }

    [AvaloniaFact]
    public void Beside_NarrowPanel_ChartAtMostHalf()
    {
        var (win, _, chart) = Beside(300);
        Assert.Equal(150, chart.Bounds.Width);
        win.Close();
    }

    [AvaloniaFact]
    public void Beside_HiddenChart_SummaryTakesTheWidth()
    {
        var (win, summary, _) = Beside(800, chartVisible: false);
        Assert.Equal(800, summary.Bounds.Width);
        win.Close();
    }

    [Theory]
    [InlineData(200, 800, 190)]
    [InlineData(200, 300, 150)]
    [InlineData(200, double.PositiveInfinity, 190)]
    [InlineData(0, 800, 0)]
    [InlineData(103, 800, 97)] // 97.85 → whole px
    [InlineData(200, 301, 150)]
    public void ChartWidth_RatioCappedAtHalf(double h, double w, double want)
    {
        Assert.Equal(want, ChartBesidePanel.ChartWidth(h, w), 9);
    }

    // ---- in the Results tab --------------------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task ResultsView_ChartBesideTheSummary_FollowsTheToggle()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var win = new Window { Width = 1600, Height = 1000, DataContext = vm, Content = new DocumentView { DataContext = vm.Selected } };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        var chart = win.GetVisualDescendants().OfType<PropellantChartView>().Single();
        var panel = win.GetVisualDescendants().OfType<ChartBesidePanel>().Single();
        Assert.Same(vm.Selected!.Document, chart.Document);
        Assert.True(chart.IsVisible);
        Assert.Equal(panel.Bounds.Height, chart.Bounds.Height);
        Assert.Equal(panel.Bounds.Width, chart.Bounds.Right, 6);
        Assert.True(chart.Bounds.Width > 0 && chart.Bounds.Width <= panel.Bounds.Width / 2);

        vm.TogglePropellantGraphCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(chart.IsVisible);
        vm.TogglePropellantGraphCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(chart.IsVisible);
        win.Close();
    }

    [AvaloniaFact]
    public async Task ResultsView_Warning_KeepsTheChartSize()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var win = new Window { Width = 1600, Height = 1000, DataContext = vm, Content = new DocumentView { DataContext = vm.Selected } };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        var chart = win.GetVisualDescendants().OfType<PropellantChartView>().Single();
        vm.Selected!.Messages = []; // the empty load warns already
        Dispatcher.UIThread.RunJobs();
        var before = chart.Bounds.Size;

        // a ladder step over the limit shows the warning; the chart must not grow with it (GRT: fixed chart region)
        vm.Selected.Messages = ["Working pressure close to the maximum permissible gas pressure!", "second line"];
        Dispatcher.UIThread.RunJobs();
        Assert.True(win.GetVisualDescendants().OfType<Border>().Single(d => d.Name == "WarningBlock").IsVisible);
        Assert.Equal(before, chart.Bounds.Size);
        win.Close();
    }

    /// <summary>The caution's ×: gone in every tab and window, not from the warnings' place, and
    /// back at the next program start (the session never keeps it).</summary>
    [AvaloniaFact]
    public async Task ResultsView_Caution_ClosesUntilTheNextStart()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var group = new MainWindows();
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a(), group: group);
        using var other = vm.Sibling();
        await vm.NewCommand.ExecuteAsync(null);
        await vm.NewCommand.ExecuteAsync(null);
        var win = new Window { Width = 1600, Height = 1000, DataContext = vm, Content = new DocumentView { DataContext = vm.Tabs[0] } };
        win.Show();
        vm.Tabs[0].Messages = ["Working pressure close to the maximum permissible gas pressure!"];
        Dispatcher.UIThread.RunJobs();
        Border Banner(string name) => win.GetVisualDescendants().OfType<Border>().Single(b => b.Name == name);
        var close = win.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "CautionClose");
        var line = win.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "CautionLine");
        Assert.True(close.TranslatePoint(default, win)!.Value.X >= line.TranslatePoint(default, win)!.Value.X + line.Bounds.Width);
        Assert.False(string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetName(close)));

        win.MouseMove(close.TranslatePoint(new Point(close.Bounds.Width / 2, close.Bounds.Height / 2), win)!.Value);
        win.MouseDown(close.TranslatePoint(new Point(close.Bounds.Width / 2, close.Bounds.Height / 2), win)!.Value, MouseButton.Left);
        win.MouseUp(close.TranslatePoint(new Point(close.Bounds.Width / 2, close.Bounds.Height / 2), win)!.Value, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.False(Banner("CautionBanner").IsVisible);
        Assert.True(Banner("WarningBlock").IsVisible);   // the load's own warnings have no ×

        win.Content = new DocumentView { DataContext = vm.Tabs[1] };
        Dispatcher.UIThread.RunJobs();
        Assert.False(Banner("CautionBanner").IsVisible);
        Assert.False(other.CautionLine);
        using (var later = vm.Sibling()) Assert.False(later.CautionLine);   // a window opened later in this run
        win.Close();

        using var next = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        Assert.True(next.CautionLine);
    }

    /// <summary>The caution is on the Results for every load and model, above the diagram and not only in the help; it
    /// stays when a warning shows.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResultsView_Caution_IsThereAtTheStart(bool warning)
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var win = new Window { Width = 1600, Height = 1000, DataContext = vm, Content = new DocumentView { DataContext = vm.Selected } };
        win.Show();
        vm.Selected!.Messages = warning ? ["Working pressure close to the maximum permissible gas pressure!"] : [];
        Dispatcher.UIThread.RunJobs();
        var line = win.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "CautionLine");
        Assert.True(line.IsEffectivelyVisible && line.Bounds.Height > 0);
        Assert.Contains("start 10% low", line.Text);
        double Top(Visual v) => v.TranslatePoint(default, win)!.Value.Y;
        var header = win.GetVisualDescendants().OfType<DiagramHeaderView>().Single(h => h.Classes.Contains("screen"));
        Assert.True(Top(line) >= Top(header) + header.Bounds.Height);
        Assert.True(Top(win.GetVisualDescendants().OfType<ChartView>().First()) >= Top(line) + line.Bounds.Height);
        var block = win.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "WarningBlock");
        Assert.Equal(warning, block.IsVisible);
        if (warning) Assert.True(Top(block) >= Top(line) + line.Bounds.Height);
        win.Close();
    }

    /// <summary>A ladder step's warning can make the Results scroll; the summary must keep its width, or a big line that
    /// just fits wraps on some steps and not others (the muzzle velocity jumped a line).</summary>
    [AvaloniaFact]
    public async Task ResultsView_Warning_KeepsTheSummaryWidth()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        for (double height = 400; height <= 900; height += 25)
        {
            var win = new Window { Width = 1600, Height = height, DataContext = vm, Content = new DocumentView { DataContext = vm.Selected } };
            win.Show();
            var header = win.GetVisualDescendants().OfType<DiagramHeaderView>().Single();
            vm.Selected!.Messages = [];
            Dispatcher.UIThread.RunJobs();
            var without = header.Bounds.Width;
            vm.Selected.Messages = ["Working pressure close to the maximum permissible gas pressure!", "second line", "third line"];
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(without, header.Bounds.Width);
            win.Close();
        }
    }

    static readonly Lazy<bool> InterFont = new(() =>
    {
        Avalonia.Media.FontManager.Current.AddFontCollection(new Avalonia.Fonts.Inter.InterFontCollection());
        return true;
    });

    /// <summary>The big line's width must not follow the digits: with Inter's proportional figures each ladder step came
    /// out a few px wider or narrower, so near the edge the muzzle velocity jumped between beside the pressure and the
    /// next line.</summary>
    [SampleAvaloniaFact]
    public async Task ResultsView_Headline_WidthDoesNotFollowTheDigits()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.OpenPathAsync(Samples.First);
        InterFont.Value.ToString(); // the app's font; its figures are proportional unless asked otherwise
        var win = new Window
        {
            Width = 1600, Height = 1000, DataContext = vm, Content = new DocumentView { DataContext = vm.Selected },
            FontFamily = new Avalonia.Media.FontFamily("fonts:Inter#Inter"),
        };
        win.Show();
        var headline = win.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "Headline");
        for (int i = 0; i < 500 && !headline.GetVisualDescendants().OfType<TextBlock>().Any(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        var line = headline.GetVisualDescendants().OfType<TextBlock>().First();
        Assert.Contains("Inter", line.FontFamily.ToString());
        var value = line.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Last();
        double Width(string text)
        {
            value.Text = text;
            line.InvalidateMeasure();
            line.Measure(Size.Infinity);
            return line.DesiredSize.Width;
        }
        Assert.Equal(Width("1111.1 ft/s"), Width("8888.8 ft/s"));
        win.Close();
    }
}
