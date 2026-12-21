// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Many file tabs in a narrow window: the tabs shrink to fit, never
/// narrower than an Untitled tab; past that the row scrolls with a solid scroll bar below the tab names.</summary>
public sealed class TabBarOverflowTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grttabbar-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db;
    readonly MainWindowViewModel _vm;

    public TabBarOverflowTests()
    {
        _db = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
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

    void Pump(Func<bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!until() && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
    }

    MainWindow OpenTabs(int count, double width)
    {
        for (var i = 0; i < count; i++)
        {
            var path = Path.Combine(_dir, $"Krieger-{i} 284 Shehane 180 H4831sc Lapua 8.5T (1).grtload");
            File.Copy(Samples.Load(Samples.Ladder), path);
            var doc = _ws.Open(path);
            Pump(() => _vm.Selected?.Document == doc);
        }
        var w = new MainWindow(_vm, host: null) { Width = width, Height = 700 };
        w.Show();
        Pump(() => false);
        return w;
    }

    (TabControl Tabs, ShrinkTabPanel Row, ScrollBar Bar) Parts(MainWindow w)
    {
        var tabs = w.FindControl<TabControl>("Tabs")!;
        var bar = tabs.GetVisualDescendants().OfType<ScrollBar>().Single(b => b.Name == "PART_TabsScroll");
        return (tabs, (ShrinkTabPanel)tabs.ItemsPanelRoot!, bar);
    }

    static List<TabItem> Items(TabControl tabs) => tabs.ItemsPanelRoot!.Children.OfType<TabItem>().ToList();

    [SampleAvaloniaFact]
    public void SixLongTabs_ShrinkToFit_WithoutAScrollBar()
    {
        var w = OpenTabs(6, 900);
        var (tabs, row, bar) = Parts(w);
        var items = Items(tabs);
        Assert.Equal(6, items.Count);
        Assert.True(items[^1].Bounds.Right <= row.Bounds.Width + 0.5, $"last tab ends at {items[^1].Bounds.Right} of {row.Bounds.Width}");
        Assert.Equal(0, row.Offset);
        Assert.False(bar.IsVisible);
        var title = items[0].GetVisualDescendants().OfType<TextBlock>().First(t => t.TextTrimming != TextTrimming.None);
        Assert.True(title.TextLayout.TextLines[0].HasCollapsed, "the long titles are trimmed");
        w.Close();
    }

    [SampleAvaloniaFact]
    public void ManyTabs_StopAtTheUntitledWidth_AndASolidScrollBarShows()
    {
        var w = OpenTabs(14, 900);
        _vm.NewCommand.Execute(null);
        Pump(() => _vm.Selected?.Document.Path == null);
        Pump(() => false);
        var (tabs, row, bar) = Parts(w);
        var items = Items(tabs);
        var untitled = items[^1];
        Assert.All(items, t => Assert.True(t.Bounds.Width >= untitled.Bounds.Width - 0.5,
            $"tab is {t.Bounds.Width} wide, an Untitled tab {untitled.Bounds.Width}"));
        Assert.True(items[0].Bounds.Width < 280, "file tabs still shrink");

        // The bar stays a solid bar, it doesn't thin out or hide
        Assert.True(bar.IsVisible, "scroll bar");
        Assert.False(bar.AllowAutoHide);
        Assert.True(bar.TranslatePoint(default, w)!.Value.Y >= row.TranslatePoint(new Point(0, row.Bounds.Height), w)!.Value.Y - 0.5,
            "below the tab names");

        // the new tab is selected, at the right end
        Assert.True(row.Offset > 0);
        Assert.Equal(row.Offset, bar.Value, 3);
        Assert.Equal(bar.Maximum, row.Offset, 3);

        bar.Value = 0; Settle();
        Assert.Equal(0, row.Offset);
        Assert.True(items[0].Bounds.X >= -0.5, "first tab shows");

        bar.Value = bar.Maximum / 2; Settle();
        Assert.Equal(bar.Maximum / 2, row.Offset, 3);

        w.Width = 6000;
        Pump(() => !bar.IsVisible);
        Assert.False(bar.IsVisible);
        Assert.Equal(0, row.Offset);
        w.Close();
    }
}
