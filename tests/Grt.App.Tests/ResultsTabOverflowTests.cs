// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A ShotMarker import of many strings adds two tabs a string, past what the Results tab row can show: the
/// row scrolls with a solid scroll bar below it, as the file tabs do.</summary>
public sealed class ResultsTabOverflowTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtresulttabs-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db;
    readonly FakeDialogs _dialogs = new();
    readonly MainWindowViewModel _vm;

    public ResultsTabOverflowTests()
    {
        _db = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), _dialogs, a => Dispatcher.UIThread.Post(a));
    }

    public void Dispose()
    {
        _vm.Dispose();
        _db.Dispose();
        _ws.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    static void Settle()
    {
        for (var i = 0; i < 20; i++) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
    }

    static void Pump(Func<bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!until() && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
    }

    [SampleAvaloniaFact]
    public async Task NineStrings_EighteenTabs_ScrollWithASolidBar()
    {
        var path = Path.Combine(_dir, "ladder.grtload");
        File.Copy(Samples.Load(Samples.Ladder), path);
        var w = new MainWindow(_vm, host: null) { Width = 1280, Height = 680 };
        w.Show();
        _ws.Open(path);
        Pump(() => (_vm.Selected?.Summary.Count ?? 0) > 0);
        var tar = ShotMarkerFixtures.Path(ShotMarkerFixtures.Tar);
        for (var i = 0; i < 3; i++)
        {
            _dialogs.ImportFiles.Enqueue([tar]);
            await _vm.Selected!.AddShotMarkerTabCommand.ExecuteAsync(null);
        }
        Settle();

        var tabs = w.GetVisualDescendants().OfType<TabControl>().Single(t => t.Name == "ResultTabs");
        var row = (ShrinkTabPanel)tabs.ItemsPanelRoot!;
        var bar = tabs.GetVisualDescendants().OfType<ScrollBar>().Single(b => b.Name == "PART_TabsScroll");
        var items = row.Children.OfType<TabItem>().ToList();
        Assert.True(items.Count >= 19, $"{items.Count} tabs");
        Assert.True(bar.IsVisible, "scroll bar");
        Assert.False(bar.AllowAutoHide);
        Assert.True(bar.Maximum > 0);
        Assert.True(bar.TranslatePoint(default, w)!.Value.Y >= row.TranslatePoint(new Point(0, row.Bounds.Height), w)!.Value.Y - 0.5,
            "below the tab names");

        var last = items.Last(t => t.Header is AppendixHeader);

        bar.Value = 0; Settle();
        Assert.Equal(0, row.Offset);
        Assert.True(items[0].Bounds.X >= -0.5, "first tab shows");

        bar.Value = bar.Maximum; Settle();
        Assert.Equal(bar.Maximum, row.Offset, 3);
        Assert.True(items[^1].Bounds.Right <= row.Bounds.Width + 0.5, "last tab shows");

        // choosing a tab scrolls it into view and the bar follows
        bar.Value = 0; Settle();
        _vm.Selected!.SelectedTab = items.IndexOf(last); Settle();
        Assert.True(last.IsSelected);
        Assert.True(last.Bounds.Right <= row.Bounds.Width + 0.5, "selected tab scrolled into view");
        Assert.Equal(row.Offset, bar.Value, 3);
        w.Close();
    }
}
