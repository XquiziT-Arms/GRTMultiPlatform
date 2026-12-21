// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;
using static Grt.Core.UnitCatalog;

namespace Grt.App.Tests;

/// <summary>The results panel's right-click menu.</summary>
public sealed class ResultsMenuTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _dir = Directory.CreateTempSubdirectory("grtresultsmenu-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public ResultsMenuTests()
    {
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), _dialogs, a => Dispatcher.UIThread.Post(a));
        _w = new MainWindow(_vm, host: null);
        _w.Show();
        var p = Path.Combine(_dir, "p.grtload");
        File.Copy(Samples.Load(Samples.Ladder), p);
        _ws.Open(p);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (_vm.Tabs.Count < 1 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Pump();
    }

    public void Dispose() { _w.Report?.Close(); _w.Close(); _vm.Dispose(); _ws.Dispose(); _db.Dispose(); Directory.Delete(_dir, true); }

    static void Pump()
    {
        for (var i = 0; i < 20; i++) Dispatcher.UIThread.RunJobs();
    }

    // opened like a right-click: the items take the panel's DataContext then
    List<MenuItem> Items()
    {
        var menu = _w.GetVisualDescendants<ResultsView>().Single().FindControl<ContextMenu>("ResultsMenu")!;
        menu.Open();
        Pump();
        return menu.Items.OfType<MenuItem>().ToList();
    }

    MenuItem Item(string header) => Items().Single(i => AltText.Plain(i.Header) == header);

    static void Press(MenuItem i)
    {
        i.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Pump();
    }

    [SampleAvaloniaFact]
    public void ChangeUnits_CyclesEachResultUnit()
    {
        var items = Items();
        Assert.Equal(["Choose which results are shown…", "Change units", "Overlay GRTrace/PressureTrace II file",
            "Overlay GRTrace/PressureTrace II file (temporary)", "Remove trace file", "Remove all Trace files", "Hermite filter",
            "Calibrate PressureTrace rise time", "Show simulation report", "Export results as…",
            "Save the results chart as an image…"], items.Select(i => AltText.Plain(i.Header)));
        var units = items[1].Items.OfType<MenuItem>().ToList();
        Assert.Equal(["Pressure", "Velocity", "Energy", "Length", "Impulse", "Force"], units.Select(i => AltText.Plain(i.Header)));

        foreach (var i in units) Press(i);
        Assert.Equal([Psi, FootPerSecond, FootPound, Inch, PoundForceSecond, Kilonewton],
            new[] { Quantity.Pressure, Quantity.Velocity, Quantity.Energy, Quantity.Length, Quantity.Impulse, Quantity.Force }
                .Select(_ws.Units.Result));
        Assert.Contains("psi", _vm.Selected!.PressureLabel);
    }

    // Clicking Hermite filter (or Calibrate rise time) ticked the item but never switched the
    // filter on, so the trace overlay stayed jagged.
    [SampleAvaloniaFact]
    public void HermiteAndCalibrate_Clicked_SwitchTheTraceFilterOnAndOff()
    {
        Assert.False(_vm.TraceHermite);
        Press(Item("Hermite filter"));
        Assert.True(_vm.TraceHermite);
        Assert.True(_vm.Selected!.TraceHermite);
        Assert.True(Item("Hermite filter").IsChecked);
        Press(Item("Hermite filter"));
        Assert.False(_vm.Selected!.TraceHermite);

        Press(Item("Calibrate PressureTrace rise time"));
        Assert.True(_vm.Selected!.TraceCalibrate);
        Press(Item("Calibrate PressureTrace rise time"));
        Assert.False(_vm.TraceCalibrate);
    }

    [SampleAvaloniaFact]
    public void ShowSimulationReport_OpensTheReport()
    {
        Assert.Null(_w.Report);
        Press(Item("Show simulation report"));
        Assert.NotNull(_w.Report);
    }

    [SampleAvaloniaFact]
    public void ConfigureResultValues_OpensTheWindow()
    {
        Press(Items()[0]);
        Assert.Single(_dialogs.ResultValues);
    }

    /// <summary>GRT's last two results-diagram items run File ▸ Export results as… and Export results-diagram as picture...</summary>
    [SampleAvaloniaFact]
    public void ExportItems_RunTheFileMenuExports()
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (_ws.StateOf(_vm.Selected!.Document)?.Outcome == null && DateTime.UtcNow < deadline) { Pump(); Thread.Sleep(10); }
        _dialogs.ExportResults.Enqueue((ExportResultsConfig.Default with { Format = "json" }, false));
        Press(Item("Export results as…"));
        Assert.Equal([("p.json", "json")], _dialogs.ExportNames);

        _dialogs.ExportDiagrams.Enqueue(new ExportDiagramChoice(default, 800, 600, false, false));
        Press(Item("Save the results chart as an image…"));
        Assert.Equal(["p.png"], _dialogs.PictureNames);
    }
}
