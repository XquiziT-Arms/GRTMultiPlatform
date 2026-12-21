// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>File ▸ Recently used projects opened a window with the tabs at the top but nothing else.</summary>
public sealed class Issue287Tests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly string _tmp = Directory.CreateTempSubdirectory("grt287-").FullName;
    readonly MainWindows _group = new();
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;
    readonly Dictionary<MainWindowViewModel, MainWindow> _windows = new();
    bool _tabsFirst;

    public Issue287Tests()
    {
        _group.Show = (vm, _) =>
        {
            if (_tabsFirst) Pump();   // the loads' posts ran during the opening's awaits, before the window is made
            var w = new MainWindow(vm, host: null);
            _windows[vm] = w;
            w.Show();
        };
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), _dialogs, a => Dispatcher.UIThread.Post(a), group: _group);
        _w = new MainWindow(_vm, host: null);
        _w.Show();
    }

    public void Dispose()
    {
        foreach (var w in _windows.Values) w.Close();
        foreach (var vm in _group.All.ToList()) vm.Dispose();
        _w.Close();
        _ws.Dispose();
        _db.Dispose();
        Directory.Delete(_tmp, recursive: true);
    }

    static void Pump()
    {
        for (var i = 0; i < 50; i++) Dispatcher.UIThread.RunJobs();
    }

    string Load(string name)
    {
        var path = Path.Combine(_tmp, name + ".grtload");
        File.Copy(Samples.First, path);
        return path;
    }

    string Project(string name, int active, params string[] files)
    {
        var path = Path.Combine(_tmp, name + ".grtproject");
        new ProjectFile(files, active, null).Write(path);
        return path;
    }

    void AssertShowsTheActiveLoad(string caption)
    {
        var (vm, w) = Assert.Single(_windows);
        var tabs = w.FindControl<TabControl>("Tabs")!;
        Assert.Equal(["a", "b"], vm.Tabs.Select(t => t.Document.Caption));
        Assert.NotNull(vm.Selected);
        Assert.Equal(caption, vm.Selected!.Document.Caption);
        Assert.Same(vm.Selected, tabs.SelectedItem);
        var host = w.FindControl<DocumentHost>("Documents")!;
        Assert.Same(vm.Selected, host.Selected);
        var view = host.SelectedView;
        Assert.NotNull(view);
        Assert.True(view!.IsVisible);
        Assert.Same(vm.Selected, view.DataContext);
        Assert.Single(host.Children, c => c.IsVisible);
    }

    [SampleAvaloniaFact]
    public async Task OpenRecentProject_ShowsItsActiveLoad()
    {
        var p = Project("p", 0, Load("a"), Load("b"));
        _vm.LoadRecent([], [p]);
        await _vm.StartAsync(null, []);
        Pump();
        await _vm.OpenRecentProjectCommand.ExecuteAsync(_vm.RecentProjects[0]);
        Pump();
        AssertShowsTheActiveLoad("a");
    }

    [SampleAvaloniaFact]
    public async Task OpenRecentProject_LastActive_ShowsItsActiveLoad()
    {
        var p = Project("p", 1, Load("a"), Load("b"));
        _vm.LoadRecent([], [p]);
        await _vm.StartAsync(null, []);
        Pump();
        await _vm.OpenRecentProjectCommand.ExecuteAsync(_vm.RecentProjects[0]);
        Pump();
        AssertShowsTheActiveLoad("b");
    }

    [SampleAvaloniaFact]
    public async Task OpenRecentProject_ItsLoadsOpenInTheFirstWindow_ShowsItsActiveLoad()
    {
        var a = Load("a");
        var b = Load("b");
        var p = Project("p", 1, a, b);
        _vm.LoadRecent([], [p]);
        await _vm.StartAsync(null, [a, b]);
        Pump();
        await _vm.OpenRecentProjectCommand.ExecuteAsync(_vm.RecentProjects[0]);
        Pump();
        AssertShowsTheActiveLoad("b");
    }

    [SampleAvaloniaFact]
    public async Task OpenRecentProject_TabsMadeBeforeTheWindow_ShowsItsActiveLoad()
    {
        _tabsFirst = true;
        var p = Project("p", 0, Load("a"), Load("b"));
        _vm.LoadRecent([], [p]);
        await _vm.StartAsync(null, []);
        Pump();
        await _vm.OpenRecentProjectCommand.ExecuteAsync(_vm.RecentProjects[0]);
        Pump();
        AssertShowsTheActiveLoad("a");
    }

    [SampleAvaloniaFact]
    public async Task RestoredSecondWindow_ShowsItsOnTopLoad()
    {
        var a = Load("a");
        var b = Load("b");
        var first = new WindowSession([Load("c")], 0, null, null);
        var second = new WindowSession([a, b], 1, null, null);
        await _vm.StartAsync([first, second], []);
        Pump();
        AssertShowsTheActiveLoad("b");
    }

    [SampleAvaloniaFact]
    public async Task OpenProject_ShowsItsActiveLoad()
    {
        var p = Project("p", 0, Load("a"), Load("b"));
        await _vm.StartAsync(null, []);
        Pump();
        _dialogs.OpenAnswers.Enqueue(p);
        await _vm.OpenProjectCommand.ExecuteAsync(null);
        Pump();
        AssertShowsTheActiveLoad("a");
    }
}
