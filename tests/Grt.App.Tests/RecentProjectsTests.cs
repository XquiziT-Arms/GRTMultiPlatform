// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>File ▸ Recently used projects, a list of the projects opened or saved, as Last opened lists
/// the files, so a GMP started empty can bring back a project closed earlier.</summary>
public sealed class RecentProjectsTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly string _tmp = Directory.CreateTempSubdirectory("grt255-").FullName;
    readonly MainWindows _group = new();
    readonly MainWindowViewModel _vm;
    readonly List<MainWindowViewModel> _shown = new();

    public RecentProjectsTests()
    {
        _group.Show = (vm, _) => _shown.Add(vm);
        _group.Close = vm =>
        {
            _group.Release(vm);
            return true;
        };
        _vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a(), group: _group);
    }

    public void Dispose()
    {
        foreach (var vm in _group.All.ToList()) vm.Dispose();
        _vm.Dispose();
        _ws.Dispose();
        _noDb.Dispose();
        Directory.Delete(_tmp, recursive: true);
    }

    string Load(string name)
    {
        var path = Path.Combine(_tmp, name + ".grtload");
        File.Copy(Samples.First, path);
        return path;
    }

    string Project(string name, params string[] files)
    {
        var path = Path.Combine(_tmp, name + ".grtproject");
        new ProjectFile(files, 0, null).Write(path);
        return path;
    }

    [SampleFact]
    public async Task OpenedProject_GoesToRecentProjects_NotToLastOpened()
    {
        var a = Load("a");
        var p = Project("p", a);
        await _vm.OpenPathAsync(p);
        Assert.Equal([p], _vm.RecentProjects.Select(r => r.Path));
        Assert.True(_vm.HasRecentProjects);
        Assert.DoesNotContain(_vm.Recent, r => r.Path == p);
    }

    [SampleFact]
    public async Task SavedProject_GoesOnTopOfRecentProjects()
    {
        var old = Project("old", Load("b"));
        _vm.LoadRecent([], [old]);
        await _vm.OpenPathAsync(Load("a"));
        var saved = Path.Combine(_tmp, "new.grtproject");
        _dialogs.SaveAnswers.Enqueue(saved);
        await _vm.SaveAsProjectCommand.ExecuteAsync(null);
        Assert.Equal([saved, old], _vm.RecentProjects.Select(r => r.Path));
    }

    [SampleFact]
    public async Task OpenRecentProject_FromAnEmptyStart_OpensItsWindow_AndMovesUp()
    {
        var a = Load("a");
        var b = Load("b");
        var p1 = Project("p1", a);
        var p2 = Project("p2", b);
        _vm.LoadRecent([], [p1, p2]);
        await _vm.StartAsync(null, []);   // a blank start: one new load, no project

        await _vm.OpenRecentProjectCommand.ExecuteAsync(_vm.RecentProjects[1]);

        var win = Assert.Single(_shown);
        Assert.Equal(p2, win.Project!.Path);
        Assert.Equal(["b"], win.Tabs.Select(t => t.Document.Caption));
        Assert.Equal([p2, p1], _vm.RecentProjects.Select(r => r.Path));
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task OpenRecentProject_Gone_ShowsTheErrorAndDropsIt()
    {
        var gone = Path.Combine(_tmp, "gone.grtproject");
        var kept = Project("kept");
        _vm.LoadRecent([], [gone, kept]);
        await _vm.OpenRecentProjectCommand.ExecuteAsync(_vm.RecentProjects[0]);
        Assert.Single(_dialogs.Errors);
        Assert.Empty(_shown);
        Assert.Equal([kept], _vm.RecentProjects.Select(r => r.Path));
    }

    [Fact]
    public void OldSession_ProjectsInLastOpened_MoveToRecentProjects()
    {
        var a = Path.Combine(_tmp, "a.grtload");
        var p = Path.Combine(_tmp, "p.grtproject");
        var q = Path.Combine(_tmp, "q.grtproject");
        _vm.LoadRecent([p, a], [q]);
        Assert.Equal([a], _vm.Recent.Select(r => r.Path));
        Assert.Equal([q, p], _vm.RecentProjects.Select(r => r.Path));
    }

    [Fact]
    public void RecentProjects_SharedByAllWindows_AndKeptInTheSession()
    {
        var p = Path.Combine(_tmp, "p.grtproject");
        _vm.LoadRecent([], [p]);
        _vm.NewWindowCommand.Execute(null);
        var other = Assert.Single(_shown);
        Assert.Same(_vm.RecentProjects, other.RecentProjects);
        Assert.True(other.HasRecentProjects);

        var file = Path.Combine(_tmp, "session.json");
        LastOpen.Write(file, _group.Session());
        Assert.Equal([p], LastOpen.Read(file).RecentProjects!);
    }

    [Fact]
    public void Session_WithoutRecentProjects_ReadsAsNone()
    {
        var file = Path.Combine(_tmp, "session.json");
        File.WriteAllText(file, """{"Paths":[],"OnTop":0,"Recent":["/c.grtload"]}""");
        Assert.Null(LastOpen.Read(file).RecentProjects);
        File.WriteAllText(file, """{"Paths":[],"OnTop":0,"RecentProjects":["/p.grtproject",""," "]}""");
        Assert.Equal(["/p.grtproject"], LastOpen.Read(file).RecentProjects!);
    }
}

/// <summary>On a real window: the menu item sits below Open Project…, is off while the list is empty and lists the
/// projects.</summary>
public sealed class RecentProjectsViewTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly MainWindows _group = new();
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public RecentProjectsViewTests()
    {
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), _dialogs, a => Dispatcher.UIThread.Post(a), group: _group);
        _w = new MainWindow(_vm, host: null);
        _w.Show();
    }

    public void Dispose()
    {
        foreach (var vm in _group.All.ToList()) vm.Dispose();
        _w.Close();
        _ws.Dispose();
        _db.Dispose();
    }

    [AvaloniaFact]
    public void FileMenu_RecentlyUsedProjects_BelowOpenProject_OffWhenEmpty_ListsTheProjects()
    {
        var file = (MenuItem)_w.FindControl<Menu>("MainMenu")!.Items[0]!;
        var items = file.Items.OfType<MenuItem>().ToList();
        var open = items.FindIndex(i => (string?)i.Header == Strings.Get("Cmd_OpenProject"));
        var recent = items[open + 1];
        Assert.Equal("RecentProjectsMenu", recent.Name);
        Assert.Equal(Strings.Get("Menu_RecentProjects"), recent.Header);
        Assert.False(recent.IsEnabled);

        var dir = Path.Combine(Path.GetTempPath(), "grt255");
        _vm.LoadRecent([], [Path.Combine(dir, "a.grtproject"), Path.Combine(dir, "my_b.grtproject")]);
        Dispatcher.UIThread.RunJobs();
        Assert.True(recent.IsEnabled);
        Assert.Equal(["a.grtproject", "my__b.grtproject"], recent.Items.OfType<RecentFile>().Select(r => r.Label));
    }
}
