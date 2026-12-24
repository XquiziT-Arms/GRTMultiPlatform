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

    /// <summary>A property list's value column, in its header and in its first field row.</summary>
    (double Header, double Row) ValueColumn(string list)
    {
        var grid = (PropertyGrid)Named(list);
        var header = grid.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "HeaderGrid");
        var row = grid.GetVisualDescendants().OfType<Grid>()
            .First(g => g.ColumnDefinitions.Count == 3 && g.DataContext is FieldViewModel && g.Bounds.Width > 0);
        return (header.ColumnDefinitions[1].ActualWidth, row.ColumnDefinitions[1].ActualWidth);
    }

    void DragValueLine(string list, double by)
    {
        var line = ((PropertyGrid)Named(list)).GetVisualDescendants().OfType<Control>().Single(c => c.Name == "ValueSplit");
        Assert.True(line.IsEffectivelyVisible);
        var w = _w!;
        var p = line.TranslatePoint(new Point(line.Bounds.Width / 2, line.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseMove(p + new Vector(by / 2, 0));
        w.MouseMove(p + new Vector(by, 0));
        w.MouseUp(p + new Vector(by, 0), MouseButton.Left);
        Pump();
    }

    [SampleAvaloniaFact]
    public void ValueLine_Drags_TheListsNameValueSplit_AndIsKeptInTheSession()
    {
        Open();
        var (was, row) = ValueColumn("ProjectileGrid");
        Assert.Equal(was, row, 1);
        var other = ValueColumn("PropellantGrid").Header;
        DragValueLine("ProjectileGrid", -30);   // left: the values get wider
        Assert.Equal(was + 30, ValueColumn("ProjectileGrid").Header, 1);
        Assert.Equal(was + 30, ValueColumn("ProjectileGrid").Row, 1);
        Assert.Equal(other, ValueColumn("PropellantGrid").Header, 1);   // each list its own
        Assert.Equal((was + 30) / ViewLook.Current.Sizes.Gui, _vm!.ExpertSplits.ProjectileValue, 1);

        Toggle(Panels.Propellant);   // laid out again: the width stays
        Toggle(Panels.Propellant);
        Assert.Equal(was + 30, ValueColumn("ProjectileGrid").Header, 1);

        var session = _vm.LastOpen();
        _w!.Close();
        _vm.Dispose();
        _w = null;
        Open(session);
        Assert.Equal(was + 30, ValueColumn("ProjectileGrid").Header, 1);
    }

    [SampleAvaloniaFact]
    public void ValueLine_KeepsTheNamesAndValuesVisible()
    {
        Open();
        var gui = ViewLook.Current.Sizes.Gui;
        DragValueLine("LeftGrid", 2000);   // right as far as it goes: the values keep their smallest width
        Assert.Equal(PropertyGrid.MinValueWidth * gui, ValueColumn("LeftGrid").Header, 1);
        DragValueLine("LeftGrid", -2000);   // left as far as it goes: the names keep theirs
        var grid = (PropertyGrid)Named("LeftGrid");
        var header = grid.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "HeaderGrid");
        Assert.True(header.ColumnDefinitions[0].ActualWidth >= PropertyGrid.MinNameWidth * gui - 1);
        Assert.True(ValueColumn("LeftGrid").Row > PropertyGrid.MinValueWidth * gui);
    }

    [SampleAvaloniaFact]
    public void ValueLine_ResetWindowPositions_AndTheOtherMode()
    {
        Open();
        var was = ValueColumn("LeftGrid").Header;
        DragValueLine("LeftGrid", 25);
        Assert.Equal(was - 25, ValueColumn("LeftGrid").Header, 1);
        _vm!.ExpertMode = false;   // compact keeps its own
        Pump();
        Assert.Equal(0, _vm.CompactSplits.CaliberValue);
        _vm.ExpertMode = true;
        Pump();
        Assert.Equal(was - 25, ValueColumn("LeftGrid").Header, 1);
        var reset = _w!.GetLogicalDescendants().OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_ResetWindows"));
        reset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Pump();
        Assert.Equal(PaneSplits.Default, _vm.ExpertSplits);
        Assert.Equal(was, ValueColumn("LeftGrid").Header, 1);
    }

    double X(string name) => Named(name).TranslatePoint(new Point(0, 0), _w!)!.Value.X;

    [SampleAvaloniaFact]
    public void ResultsInTheMiddle_SitsBetweenCaliberAndProjectile_AndKeepsTheWidths()
    {
        Open();
        var results = Width("ResultsColumn");
        _vm!.PlaceResultsCommand.Execute(PaneSplits.ResultsMiddle);
        Pump();
        Assert.True(_vm.IsResultsMiddle);
        Assert.True(X("LeftColumn") < X("ResultsColumn") && X("ResultsColumn") < X("MiddleColumn"));
        Assert.InRange(Width("ResultsColumn"), results - 2, results + 2);

        _vm.PlaceResultsCommand.Execute(PaneSplits.ResultsLeft);
        Pump();
        Assert.True(X("ResultsColumn") < X("LeftColumn") && X("LeftColumn") < X("MiddleColumn"));
    }

    [SampleAvaloniaFact]
    public void MovedResults_CanStillBeResized_AndTheOrderStays()
    {
        Open();
        _vm!.PlaceResultsCommand.Execute(PaneSplits.ResultsMiddle);
        Pump();
        var results = Width("ResultsColumn");
        Drag("Split2", new Vector(-100, 0));   // between the results and the projectile column: results narrower
        Assert.InRange(Width("ResultsColumn"), results - 110, results - 90);
        Assert.Equal(PaneSplits.ResultsMiddle, _vm.ExpertSplits.ResultsAt);
    }

    [SampleAvaloniaFact]
    public void ResultsPlace_IsKeptInTheSession_PerMode_AndResetPutsItBack()
    {
        Open();
        _vm!.PlaceResultsCommand.Execute(PaneSplits.ResultsMiddle);
        Pump();
        _vm.ExpertMode = false;
        Pump();
        Assert.True(_vm.IsResultsRight);   // compact keeps its own place
        _vm.ExpertMode = true;
        Pump();
        var session = _vm.LastOpen();
        _w!.Close();
        _vm.Dispose();
        _w = null;

        Open(session);
        Assert.True(_vm!.IsResultsMiddle);
        Assert.True(X("ResultsColumn") < X("MiddleColumn"));
        var reset = _w!.GetLogicalDescendants().OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_ResetWindows"));
        reset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Pump();
        Assert.True(_vm.IsResultsRight);
        Assert.True(X("MiddleColumn") < X("ResultsColumn"));
    }

    [Fact]
    public void Order_PutsTheResultsColumnInItsPlace_AndCheckedRefusesABadPlace()
    {
        Assert.Equal([0, 1, 2, 3], PaneSplits.Default.Order());
        Assert.Equal([0, 1, 3, 2], (PaneSplits.Default with { ResultsAt = PaneSplits.ResultsMiddle }).Order());
        Assert.Equal([3, 0, 1, 2], (PaneSplits.Default with { ResultsAt = PaneSplits.ResultsLeft }).Order());
        Assert.Equal(PaneSplits.Default, PaneSplits.Checked(PaneSplits.Default with { ResultsAt = 7 }));
        var json = System.Text.Json.JsonSerializer.Serialize(PaneSplits.Default with { ResultsAt = 1 });
        Assert.Equal(1, System.Text.Json.JsonSerializer.Deserialize<PaneSplits>(json)!.ResultsAt);
        var old = json.Replace(",\"ResultsAt\":1", "");   // a session from before keeps results on the right
        Assert.Equal(PaneSplits.ResultsRight, System.Text.Json.JsonSerializer.Deserialize<PaneSplits>(old)!.ResultsAt);
    }

    [Fact]
    public void Checked_TakesTheDefault_ForAMissingOrBadValue()
    {
        Assert.Equal(PaneSplits.Default, PaneSplits.Checked(null));
        Assert.Equal(PaneSplits.Default, PaneSplits.Checked(PaneSplits.Default with { Left = 0 }));
        Assert.Equal(PaneSplits.Default, PaneSplits.Checked(PaneSplits.Default with { MiddleTop = double.NaN }));
        var ok = PaneSplits.Default with { Left = 33.5, CaliberValue = 120 };
        Assert.Equal(ok, PaneSplits.Checked(ok));
        // a bad value column width goes back to the theme's, the panes' splits stay
        Assert.Equal(ok with { CaliberValue = 0 }, PaneSplits.Checked(ok with { CaliberValue = double.NaN }));
        Assert.Equal(ok with { CaliberValue = 0 }, PaneSplits.Checked(ok with { CaliberValue = -5 }));
        var json = System.Text.Json.JsonSerializer.Serialize(PaneSplits.Default);
        var old = json.Replace(",\"CompactValue\":0,\"CaliberValue\":0,\"ProjectileValue\":0,\"PropellantValue\":0", "");
        Assert.NotEqual(json, old);
        Assert.Equal(PaneSplits.Default, System.Text.Json.JsonSerializer.Deserialize<PaneSplits>(old));   // older sessions
    }
}
