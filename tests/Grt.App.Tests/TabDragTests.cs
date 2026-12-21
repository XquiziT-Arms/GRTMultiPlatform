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
using Xunit;

namespace Grt.App.Tests;

/// <summary>Dragging a load tab left or right reorders the tabs.</summary>
public sealed class TabDragTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public TabDragTests()
    {
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        _w = new MainWindow(_vm, host: null) { Width = 1200, Height = 700 };
        _w.Show();
        for (int i = 0; i < 3; i++) _ws.New();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (_vm.Tabs.Count < 3 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        // hit-testing reads the last rendered frame: without these the new tabs may not be in it yet (the old
        // AClickWithATinyWobble flake, steady once the UI review's taller rows slowed the first layout)
        for (int i = 0; i < 3; i++) { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }
    }

    public void Dispose()
    {
        _w.Close();
        _vm.Dispose();
        _db.Dispose();
        _ws.Dispose();
    }

    [AvaloniaFact]
    public void MoveTab_ReordersTheTabsAndKeepsTheSelectedOne()
    {
        var (a, b, c) = (_vm.Tabs[0], _vm.Tabs[1], _vm.Tabs[2]);
        _vm.Selected = c;
        _vm.MoveTab(c, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([c, a, b], _vm.Tabs);
        Assert.Same(c, _vm.Selected);
    }

    [AvaloniaFact]
    public void Dragging_TheFirstTabPastTheMiddleOfTheThird_MovesItLast()
    {
        var (a, b, c) = (_vm.Tabs[0], _vm.Tabs[1], _vm.Tabs[2]);
        var items = Items();
        Point from = Centre(items[0]), to = Centre(items[2]) + new Vector(Bounds(items[2]).Width / 4, 0);
        _w.MouseDown(from, MouseButton.Left);
        for (int i = 1; i <= 10; i++) _w.MouseMove(from + (to - from) * (i / 10.0), RawInputModifiers.LeftMouseButton);
        _w.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([b, c, a], _vm.Tabs);
        Assert.Same(a, _vm.Selected);
    }

    [AvaloniaFact]
    public void WhileDragging_TheTabFollowsThePointer_AndThePassedTabSlidesAside()   // as GRT; the order is set on release
    {
        var order = _vm.Tabs.ToList();
        var items = Items();
        double width = Bounds(items[0]).Width;
        Point from = Centre(items[0]), to = Centre(items[1]) + new Vector(Bounds(items[1]).Width / 4, 0);
        _w.MouseDown(from, MouseButton.Left);
        for (int i = 1; i <= 10; i++) _w.MouseMove(from + (to - from) * (i / 10.0), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(order, _vm.Tabs);                               // nothing moves in the list yet
        Assert.Equal(to.X - from.X, Shift(items[0]), 1);             // the grabbed tab is under the pointer
        Assert.True(Shift(items[1]) < -width / 2, $"passed tab shift {Shift(items[1])}");   // opened the gap
        Assert.Equal(0, Shift(items[2]), 1);                         // not passed, stays put

        _w.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([order[1], order[0], order[2]], _vm.Tabs);
        Assert.All(Items(), t => Assert.Equal(0, Shift(t), 1));     // all back in place after the drop
    }

    [AvaloniaFact]
    public void DraggingBackToTheStart_LeavesTheOrder()
    {
        var order = _vm.Tabs.ToList();
        var items = Items();
        Point from = Centre(items[0]), far = Centre(items[2]);
        _w.MouseDown(from, MouseButton.Left);
        for (int i = 1; i <= 10; i++) _w.MouseMove(from + (far - from) * (i / 10.0), RawInputModifiers.LeftMouseButton);
        for (int i = 9; i >= 0; i--) _w.MouseMove(from + (far - from) * (i / 10.0), RawInputModifiers.LeftMouseButton);
        _w.MouseUp(from, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(order, _vm.Tabs);
        Assert.All(Items(), t => Assert.Equal(0, Shift(t), 1));
    }

    static double Shift(Visual v) => (v.RenderTransform as Avalonia.Media.TranslateTransform)?.X ?? 0;

    [AvaloniaFact]
    public void AClickWithATinyWobble_DoesNotReorder()
    {
        var order = _vm.Tabs.ToList();
        var from = Centre(Items()[1]);
        _w.MouseDown(from, MouseButton.Left);
        _w.MouseMove(from + new Vector(2, 1), RawInputModifiers.LeftMouseButton);
        _w.MouseUp(from + new Vector(2, 1), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(order, _vm.Tabs);
        Assert.Same(order[1], _vm.Selected);
    }

    List<TabItem> Items() =>
        _w.FindControl<TabControl>("Tabs")!.GetVisualDescendants().OfType<TabItem>().OrderBy(t => Bounds(t).X).ToList();

    Rect Bounds(Visual v) => new(v.TranslatePoint(new Point(0, 0), _w)!.Value, v.Bounds.Size);

    Point Centre(Visual v) => Bounds(v).Center;
}
