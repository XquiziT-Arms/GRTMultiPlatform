// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Switching between the loads' tabs: every open tab keeps its own live DocumentView (MainWindow's
/// DocumentHost), so a switch only flips which one is shown instead of building a view's rows again.</summary>
public class TabSwitchTests(ITestOutputHelper output)
{
    sealed class Rig : IDisposable
    {
        public readonly Workspace Ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
        public readonly ReloadingDb Db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        public readonly string Dir = Directory.CreateTempSubdirectory("grttabs-").FullName;
        public readonly MainWindowViewModel Vm;
        public readonly MainWindow W;
        public readonly List<DocumentViewModel> Tabs = new();

        public Rig(int loads)
        {
            Vm = new MainWindowViewModel(Ws, Db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
            W = new MainWindow(Vm, host: null) { Width = 1600, Height = 1000 };
            W.Show();
            for (int i = 0; i < loads; i++)
            {
                var path = Path.Combine(Dir, $"load{i}.grtload");
                File.Copy(Samples.Load(Samples.Ladder), path);
                var doc = Ws.Open(path);
                var deadline = DateTime.UtcNow.AddSeconds(10);
                while ((Vm.Tabs.FirstOrDefault(t => t.Document == doc)?.Summary.Count ?? 0) == 0 && DateTime.UtcNow < deadline)
                    Dispatcher.UIThread.RunJobs();
                Tabs.Add(Vm.Tabs.Single(t => t.Document == doc));
            }
        }

        /// <summary>Selects <paramref name="tab"/> and runs the posted jobs; how long that took.</summary>
        public TimeSpan Switch(DocumentViewModel tab)
        {
            var sw = Stopwatch.StartNew();
            Vm.Selected = tab;
            Dispatcher.UIThread.RunJobs();
            return sw.Elapsed;
        }

        public int TextBoxes => W.GetVisualDescendants<TextBox>().Count();

        public void Dispose() { W.Close(); Vm.Dispose(); Ws.Dispose(); Db.Dispose(); Directory.Delete(Dir, true); }
    }

    /// <summary>Once every tab was seen, a switch makes no new rows (the window's text boxes stay as they were)
    /// and is quick: one shared view took 0.2-0.4 s here, a visibility flip takes a few ms.</summary>
    [SampleAvaloniaFact]
    public void Switch_BuildsNoRows_AndIsQuick()
    {
        using var r = new Rig(3);
        foreach (var t in r.Tabs) output.WriteLine($"first look at tab {r.Tabs.IndexOf(t)}: {r.Switch(t).TotalMilliseconds:0.0} ms");
        var warm = r.TextBoxes;
        foreach (var t in new[] { r.Tabs[0], r.Tabs[2], r.Tabs[1], r.Tabs[0], r.Tabs[1], r.Tabs[2] })
        {
            var took = r.Switch(t);
            output.WriteLine($"switch to tab {r.Tabs.IndexOf(t)}: {took.TotalMilliseconds:0.0} ms, {r.TextBoxes} text boxes");
            Assert.True(took < TimeSpan.FromMilliseconds(50), $"switch to tab {r.Tabs.IndexOf(t)} took {took.TotalMilliseconds:0} ms");
            Assert.Equal(warm, r.TextBoxes);
            var shown = r.W.Documents.SelectedView;
            Assert.NotNull(shown);
            Assert.Same(t, shown.DataContext);
            Assert.All(r.Tabs, other => Assert.Equal(other == t, r.W.Documents.ViewOf(other)!.IsVisible));
        }
    }

    /// <summary>Each tab's view keeps what the user left there: the result tab chosen in one load stays while
    /// another load is shown.</summary>
    [SampleAvaloniaFact]
    public void EachTab_KeepsItsOwnView()
    {
        using var r = new Rig(2);
        r.Switch(r.Tabs[0]);
        var first = r.W.Documents.SelectedView;
        r.Switch(r.Tabs[1]);
        Assert.NotSame(first, r.W.Documents.SelectedView);
        r.Switch(r.Tabs[0]);
        Assert.Same(first, r.W.Documents.SelectedView);
    }

    /// <summary>A closed tab's view leaves the window and is collectable.</summary>
    [SampleAvaloniaFact]
    public void ClosedTab_DropsItsView()
    {
        using var r = new Rig(2);
        var weak = ViewOfClosedTab(r);
        for (int i = 0; i < 3 && weak.IsAlive; i++)
        {
            // the compositor lets go of a removed visual with the next frame
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.Single(r.W.Documents.Children);
        Assert.False(weak.IsAlive, "the closed tab's DocumentView is still referenced");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference ViewOfClosedTab(Rig r)
    {
        r.Switch(r.Tabs[1]);
        r.Switch(r.Tabs[0]);
        var view = r.W.Documents.ViewOf(r.Tabs[1])!;
        Assert.Equal(2, r.W.Documents.Children.Count);
        r.Ws.Close(r.Tabs[1].Document);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(r.W.Documents.ViewOf(r.Tabs[1]));
        Assert.Null(view.DataContext);
        return new WeakReference(view);
    }

    /// <summary>Only the DocumentHost.LiveViews most recently shown tabs keep a view: the first tabs shown lose theirs
    /// once more are seen, a tab shown again gets a new one (and the least recently shown loses its own).</summary>
    [SampleAvaloniaFact]
    public void LiveViews_AreCapped()
    {
        using var r = new Rig(DocumentHost.LiveViews + 2);
        foreach (var t in r.Tabs) r.Switch(t);
        Assert.Equal(DocumentHost.LiveViews, r.W.Documents.Children.Count);
        Assert.Null(r.W.Documents.ViewOf(r.Tabs[0]));
        Assert.Null(r.W.Documents.ViewOf(r.Tabs[1]));
        Assert.All(r.Tabs.Skip(2), t => Assert.NotNull(r.W.Documents.ViewOf(t)));
        r.Switch(r.Tabs[0]);
        Assert.Equal(DocumentHost.LiveViews, r.W.Documents.Children.Count);
        Assert.Same(r.W.Documents.SelectedView, r.W.Documents.ViewOf(r.Tabs[0]));
        Assert.Null(r.W.Documents.ViewOf(r.Tabs[2]));   // the least recently shown
        Assert.NotNull(r.W.Documents.ViewOf(r.Tabs[3]));
    }

    /// <summary>What five open tabs' live views cost in managed memory (the report's number): the heap with the
    /// five views against the heap once the host has let them all go.</summary>
    [SampleAvaloniaFact]
    public void FiveTabs_Memory()
    {
        using var r = new Rig(5);
        foreach (var t in r.Tabs) r.Switch(t);
        Assert.Equal(5, r.W.Documents.Children.Count);
        var withViews = GC.GetTotalMemory(true);
        r.W.Documents.Tabs = null;   // every view is dropped
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(r.W.Documents.Children);
        var without = GC.GetTotalMemory(true);
        var views = (withViews - without) / 1048576.0;
        output.WriteLine($"five live views: {views:0.0} MB ({views / 5:0.00} MB each); heap {withViews / 1048576.0:0.0} MB with, {without / 1048576.0:0.0} MB without");
        // a headless view's rows weigh about 57 MB (0.5 MB per text box with its text layout); a jump past that means a view holds more
        Assert.True(views < 5 * 100, $"five live views took {views:0} MB");
    }
}
