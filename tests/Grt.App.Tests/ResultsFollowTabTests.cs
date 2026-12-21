// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Results panel shows the load whose tab is selected, however the tabs were switched.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class ResultsFollowTabTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _dir = Directory.CreateTempSubdirectory("grtfollow-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public ResultsFollowTabTests()
    {
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), _dialogs, a => Dispatcher.UIThread.Post(a));
        _w = new MainWindow(_vm, host: null);
        _w.Show();
    }

    public void Dispose() { _w.Close(); _vm.Dispose(); _ws.Dispose(); _db.Dispose(); Directory.Delete(_dir, true); }

    void Open(params string[] paths)
    {
        foreach (var p in paths) _ws.Open(p);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (_vm.Tabs.Count < paths.Length && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Pump();
    }

    static void Pump()
    {
        for (var i = 0; i < 20; i++) Dispatcher.UIThread.RunJobs();
    }

    string Copy(string name, bool appendix)
    {
        var p = Path.Combine(_dir, name + ".grtload");
        if (appendix) AppendixFixture.Write(Samples.Load(Samples.Ladder), p);
        else File.Copy(Samples.Load(Samples.Ladder), p);
        return p;
    }

    TabControl ResultTabs => _w.Documents.SelectedView!.GetVisualDescendants<TabControl>().Single(t => t.Name == "ResultTabs");

    void Select(int tab)
    {
        _vm.Selected = _vm.Tabs[tab];
        Pump();
    }

    void ShowResultTab(int i)
    {
        ResultTabs.SelectedIndex = i;
        Pump();
    }

    void AssertShowsSelected(string step)
    {
        var shown = _w.GetVisualDescendants<Control>()
            .Where(c => c is DiagramHeaderView or ChartView && c.IsEffectivelyVisible).ToList();
        Assert.NotEmpty(shown);
        Assert.All(shown, c => Assert.True(ReferenceEquals(c.DataContext, _vm.Selected),
            $"{step}: {c.GetType().Name} shows {(c.DataContext as DocumentViewModel)?.Header ?? "?"}, tab is {_vm.Selected!.Header}"));
    }

    [SampleAvaloniaFact]
    public void Results_FollowTheSelectedLoad_PlainLoads()
    {
        Open(Copy("a", false), Copy("b", false), Copy("c", false));
        foreach (var t in new[] { 0, 2, 1, 0, 2, 0, 1 })
        {
            Select(t);
            AssertShowsSelected($"tab {t}");
        }
    }

    [SampleAvaloniaFact]
    public void Results_FollowTheSelectedLoad_AfterAnAppendixTab()
    {
        Open(Copy("a", true), Copy("b", false), Copy("c", true));
        Select(2);
        ShowResultTab(1);   // c on its note
        Select(0);
        AssertShowsSelected("a after c's note");
        Select(2);
        ShowResultTab(0);
        AssertShowsSelected("c back on Results");
        Select(0);
        ShowResultTab(1);   // a on its note
        Select(1);
        AssertShowsSelected("b after a's note");
        Select(2);
        AssertShowsSelected("c");
        Select(0);
        ShowResultTab(0);
        AssertShowsSelected("a back on Results");
        Select(2);
        AssertShowsSelected("c again");
        Select(1);
        AssertShowsSelected("b again");
    }
    // Avalonia 12's TabControl hands its content the tab's data context as a local value and keeps it in step
    // through a subscription; on a tester's machine that subscription got lost and every load showed the one before.
    // Here the content host is left on another load the same way; the Results must still follow the tab.
    [SampleAvaloniaFact]
    public void Results_FollowTheSelectedLoad_WhenTheTabHostIsStale()
    {
        Open(Copy("a", false), Copy("b", false), Copy("c", false));
        Select(0);
        var host = ResultTabs.GetVisualDescendants<ContentPresenter>().First(p => p.Name == "PART_SelectedContentHost");
        host.DataContext = _vm.Tabs[2];
        Pump();
        AssertShowsSelected("a with the host on c");
        host.DataContext = _vm.Tabs[2];
        Select(1);
        AssertShowsSelected("b with the host on c");
    }
}
