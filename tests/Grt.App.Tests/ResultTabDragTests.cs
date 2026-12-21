// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A load's note / measurement / picture tabs drag along their row as the load tabs do, as GRT. Results stays
/// first.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class ResultTabDragTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _dir = Directory.CreateTempSubdirectory("grt-resdrag-").FullName;
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public ResultTabDragTests()
    {
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        _w = new MainWindow(_vm, host: null) { Width = 1600, Height = 800 };
        _w.Show();
    }

    public void Dispose() { _w.Close(); _vm.Dispose(); _ws.Dispose(); _db.Dispose(); Directory.Delete(_dir, true); }

    DocumentViewModel Open()
    {
        _ws.Open(AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(_dir, "a.grtload")));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (_vm.Tabs.Count < 1 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        for (int i = 0; i < 5; i++) { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }
        return _vm.Tabs[0];
    }

    TabControl ResultTabs => _w.GetVisualDescendants<TabControl>().Single(t => t.Name == "ResultTabs");

    /// <summary>Results, the appendix tabs and the "+", left to right.</summary>
    List<TabItem> Items() => ResultTabs.Items.OfType<TabItem>().ToList();

    IEnumerable<string> Titles(DocumentViewModel d) => d.AppendixTabs.Select(t => t.Title);

    Rect Bounds(Visual v) => new(v.TranslatePoint(new Point(0, 0), _w)!.Value, v.Bounds.Size);

    static double Shift(Visual v) => (v.RenderTransform as Avalonia.Media.TranslateTransform)?.X ?? 0;

    void Drag(Point from, Point to, bool release = true)
    {
        _w.MouseDown(from, MouseButton.Left);
        for (int i = 1; i <= 10; i++) _w.MouseMove(from + (to - from) * (i / 10.0), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!release) return;
        _w.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    // a point on a header's title, left of its ✕
    Point Grip(TabItem t) => Bounds(t).TopLeft + new Vector(Bounds(t).Width / 3, Bounds(t).Height / 2);

    [SampleAvaloniaFact]
    public void Dragging_ANoteTabPastTheMiddleOfTheNextButOne_PutsItThere_AndSaysSoInTheFile()
    {
        var d = Open();
        Assert.Equal(["My Note", "Imported Measurement", "Pictures", "Group 1", "Old Report"], Titles(d));
        var items = Items();
        var target = items[3];   // Pictures
        Drag(Grip(items[1]), Bounds(target).Center + new Vector(Bounds(target).Width / 4, 0));
        Assert.Equal(["Imported Measurement", "Pictures", "My Note", "Group 1", "Old Report"], Titles(d));
        Assert.Equal(Titles(d), LoadAppendix.Read(d.Document).Select(t => t.Title));
        Assert.Equal(3, d.SelectedTab);   // the press chose it; it stays chosen in its new place
        Assert.Equal("My Note", ((AppendixTabViewModel)((TabItem)ResultTabs.SelectedItem!).Content!).Title);
        Assert.All(Items(), t => Assert.Equal(0, Shift(t), 1));
    }

    [SampleAvaloniaFact]
    public void WhileDragging_TheTabFollowsThePointer_ThePassedTabSlidesAside_ResultsAndPlusStay()
    {
        var d = Open();
        var items = Items();
        double width = Bounds(items[1]).Width;
        Point from = Grip(items[1]), to = Bounds(items[2]).Center + new Vector(Bounds(items[2]).Width / 4, 0);
        Drag(from, to, release: false);
        Assert.Equal(to.X - from.X, Shift(items[1]), 1);
        Assert.True(Shift(items[2]) < -width / 2, $"passed tab shift {Shift(items[2])}");
        Assert.Equal(0, Shift(items[0]), 1);         // Results
        Assert.Equal(0, Shift(items[^1]), 1);        // the "+"
        Assert.Equal("My Note", Titles(d).First());  // the order is set on release
        _w.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Imported Measurement", "My Note"], Titles(d).Take(2));
    }

    [SampleAvaloniaFact]
    public void LosingThePointerCaptureMidDrag_PutsTheTabsBack_AndMovesNothing()
    {
        var d = Open();
        var items = Items();
        IPointer? pointer = null;
        _w.AddHandler(InputElement.PointerMovedEvent, (_, e) => pointer = e.Pointer, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        Point from = Grip(items[1]), to = Bounds(items[2]).Center + new Vector(Bounds(items[2]).Width / 4, 0);
        Drag(from, to, release: false);
        Assert.NotEqual(0, Shift(items[1]), 1);
        pointer!.Capture(null);   // e.g. a modal popup or Alt-Tab takes the pointer away
        Dispatcher.UIThread.RunJobs();
        Assert.All(Items(), t => Assert.Equal(0, Shift(t), 1));
        Assert.All(Items(), t => Assert.Equal(0, t.ZIndex));
        _w.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("My Note", Titles(d).First());
    }

    [SampleAvaloniaFact]
    public void DraggingLeftOverResults_StopsAtTheFirstPlace_ResultsStaysFirst()
    {
        var d = Open();
        var items = Items();
        Drag(Grip(items[2]), Bounds(items[0]).TopLeft + new Vector(2, Bounds(items[0]).Height / 2));
        Assert.Equal(["Imported Measurement", "My Note"], Titles(d).Take(2));
        Assert.Equal(0, ResultTabs.Items.IndexOf(Items().Single(t => t.Content is not AppendixTabViewModel && t.Name != "AddTab")));
    }

    [SampleAvaloniaFact]
    public void DraggingTheResultsTab_MovesNothing()
    {
        var d = Open();
        var items = Items();
        Drag(Grip(items[0]), Bounds(items[3]).Center);
        Assert.Equal(["My Note", "Imported Measurement", "Pictures", "Group 1", "Old Report"], Titles(d));
        Assert.All(Items(), t => Assert.Equal(0, Shift(t), 1));
    }

    [SampleAvaloniaFact]
    public void ALockedLoad_DoesNotMove()
    {
        var d = Open();
        d.Document.Locked = true;
        var items = Items();
        Drag(Grip(items[1]), Bounds(items[3]).Center + new Vector(Bounds(items[3]).Width / 4, 0));
        Assert.Equal("My Note", Titles(d).First());
        Assert.All(Items(), t => Assert.Equal(0, Shift(t), 1));
    }
}
