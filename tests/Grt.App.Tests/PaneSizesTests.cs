// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The main window's pane splits are kept per mode, for every tab and window and in the session, as GRT's
/// ViewFieldArrangement / ViewFieldArrangementCompact keep its column widths and panel heights; View ▸ Reset Window
/// Positions puts them back.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class PaneSizesTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _dir = Directory.CreateTempSubdirectory("grtpanes-").FullName;
    MainWindowViewModel? _vm;
    MainWindow? _w;

    public void Dispose()
    {
        _w?.Close();
        _vm?.Dispose();
        _ws.Dispose();
        _db.Dispose();
        Directory.Delete(_dir, true);
    }

    MainWindow Open(LastOpen? session = null)
    {
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        if (session is not null) _vm.LoadDrawingFlags(session);
        _w = new MainWindow(_vm, host: null) { Width = 1600, Height = 900 };
        _w.Show();
        var path = Path.Combine(_dir, "x.grtload");
        File.Copy(Samples.Load(Samples.Ladder), path, true);
        _ws.Open(path);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((_vm.Selected?.Summary.Count ?? 0) == 0 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Pump();
        return _w;
    }

    static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    Control Named(string name) => _w!.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
    double Width(string name) => Named(name).Bounds.Width;
    double Height(string name) => Named(name).Bounds.Height;

    void Drag(string splitter, Vector by)
    {
        var c = Named(splitter);
        var w = _w!;
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseMove(p + by / 2);
        w.MouseMove(p + by);
        w.MouseUp(p + by, MouseButton.Left);
        Pump();
    }

    void Toggle(Panels panel)
    {
        _vm!.TogglePanelCommand.Execute(panel);
        Pump();
    }

    [SampleAvaloniaFact]
    public void DraggedSplits_StayWhenThePanelsAreLaidOutAgain()
    {
        Open();
        var left = Width("MiddleColumn");
        var top = Height("LeftGrid");
        Drag("Split2", new Vector(120, 0));
        Drag("LeftSplit", new Vector(0, -80));
        Assert.InRange(Width("MiddleColumn"), left + 110, left + 130);
        Assert.InRange(Height("LeftGrid"), top - 90, top - 70);

        Toggle(Panels.Projectile);   // the columns are laid out again: the dragged sizes stay
        Toggle(Panels.Propellant);
        Toggle(Panels.Projectile);
        Toggle(Panels.Propellant);
        Assert.InRange(Width("MiddleColumn"), left + 110, left + 130);
        Assert.InRange(Height("LeftGrid"), top - 90, top - 70);
    }

    [SampleAvaloniaFact]
    public void Splits_AreKeptInTheSession_AndRestored()
    {
        Open();
        var left = Width("MiddleColumn");
        Drag("Split2", new Vector(120, 0));
        var session = _vm!.LastOpen();
        Assert.NotNull(session.ExpertSplits);
        _w!.Close();
        _vm.Dispose();
        _w = null;

        Open(session);
        Assert.InRange(Width("MiddleColumn"), left + 110, left + 130);
    }

    [SampleAvaloniaFact]
    public void EachMode_KeepsItsOwnSplits()
    {
        Open();
        var left = Width("MiddleColumn");
        Drag("Split2", new Vector(120, 0));
        _vm!.ExpertMode = false;
        Pump();
        Assert.Equal(PaneSplits.Default, _vm.CompactSplits);
        _vm.ExpertMode = true;
        Pump();
        Assert.InRange(Width("MiddleColumn"), left + 110, left + 130);
    }

    [SampleAvaloniaFact]
    public void ResetWindowPositions_PutsTheSplitsBack()
    {
        Open();
        var left = Width("MiddleColumn");
        Drag("Split2", new Vector(120, 0));
        var reset = _w!.GetLogicalDescendants().OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_ResetWindows"));
        reset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Pump();
        Assert.Equal(PaneSplits.Default, _vm!.ExpertSplits);
        Assert.InRange(Width("MiddleColumn"), left - 2, left + 2);
    }

    [Fact]
    public void Checked_TakesTheDefault_ForAMissingOrBadValue()
    {
        Assert.Equal(PaneSplits.Default, PaneSplits.Checked(null));
        Assert.Equal(PaneSplits.Default, PaneSplits.Checked(PaneSplits.Default with { Left = 0 }));
        Assert.Equal(PaneSplits.Default, PaneSplits.Checked(PaneSplits.Default with { MiddleTop = double.NaN }));
        var ok = PaneSplits.Default with { Left = 33.5 };
        Assert.Equal(ok, PaneSplits.Checked(ok));
    }
}
