// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.Concurrent;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>While a slow compute runs, the shown results are out of date. They dim once the
/// compute has taken longer than <see cref="DocumentViewModel.StaleDelay"/> and come back with its result; the
/// heading changes together with the numbers it describes.</summary>
public sealed class DocumentViewModelStaleResultsTests : IDisposable
{
    readonly ManualResetEventSlim _gate = new(true);      // closed: the compute waits
    readonly ManualResetEventSlim _entered = new(false);  // set when a compute starts
    volatile bool _fail;
    readonly Workspace _ws;
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public DocumentViewModelStaleResultsTests() =>
        _ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20), (x, s) =>
        {
            _entered.Set();
            _gate.Wait(TimeSpan.FromSeconds(10));
            if (_fail) throw new InvalidOperationException("boom");
            return LadderDriver.Compute(x, s);
        });

    public void Dispose() { _gate.Set(); _ws.Dispose(); _noDb.Dispose(); }

    static void Inline(Action a) => a();

    DocumentViewModel Vm(LoadDocument doc, TimeSpan delay) =>
        new(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline) { StaleDelay = delay };

    /// <summary>The next compute of <paramref name="doc"/>; the VM subscribed first, so it has shown it by then.</summary>
    Task Computed(LoadDocument doc)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void On(LoadDocument d) { if (d == doc) { _ws.Computed -= On; done.TrySetResult(); } }
        _ws.Computed += On;
        return done.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    static async Task Applied(DocumentViewModel vm)
    {
        for (int i = 0; i < 500 && vm.Curves.Count == 0; i++) await Task.Delay(20);
        Assert.NotEmpty(vm.Curves);
    }

    static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 500 && !done(); i++) await Task.Delay(20);
        Assert.True(done());
    }

    static void EditCharge(LoadDocument doc) =>
        doc.SetNumber("propellant", "mc", doc.GetNumber("propellant", "mc") * 1.05, doc.UnitOf("propellant", "mc") ?? "");

    [SampleFact]
    public async Task SlowCompute_DimsTheResults_AfterTheDelay_AndItsResultRestoresThem()
    {
        var doc = _ws.Open(Samples.First);
        var vm = Vm(doc, TimeSpan.FromMilliseconds(20));
        await Applied(vm);
        Assert.False(vm.ResultsStale);

        _gate.Reset();
        var computed = Computed(doc);
        EditCharge(doc);
        await Until(() => vm.ResultsStale);

        _gate.Set();
        await computed;
        Assert.False(vm.ResultsStale);   // at once, with the new numbers
    }

    [SampleFact]
    public async Task FastCompute_NeverDims()
    {
        var doc = _ws.Open(Samples.First);
        var vm = Vm(doc, TimeSpan.FromSeconds(1));
        await Applied(vm);
        var changes = 0;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.ResultsStale)) Interlocked.Increment(ref changes); };

        var computed = Computed(doc);
        EditCharge(doc);
        await computed;
        await Task.Delay(1300);   // past the delay: the finished compute's wait must not dim them late

        Assert.Equal(0, changes);
        Assert.False(vm.ResultsStale);
    }

    [SampleFact]
    public async Task FailedCompute_ClearsTheDim()
    {
        var doc = _ws.Open(Samples.First);
        var vm = Vm(doc, TimeSpan.FromMilliseconds(20));
        await Applied(vm);

        _fail = true;
        _gate.Reset();
        var computed = Computed(doc);
        EditCharge(doc);
        await Until(() => vm.ResultsStale);

        _gate.Set();
        await computed;
        Assert.False(vm.ResultsStale);
        Assert.NotNull(vm.Error);
    }

    [SampleFact]
    public async Task Edit_HeadingWaitsForTheResultsItDescribes()   // "the heading updates immediately and can disagree with the numbers"
    {
        var doc = _ws.Open(Samples.First);
        var vm = Vm(doc, TimeSpan.FromMilliseconds(150));
        await Applied(vm);
        var raised = new ConcurrentQueue<string>();
        vm.PropertyChanged += (_, e) => raised.Enqueue(e.PropertyName!);
        string[] heading = [nameof(vm.ResultTitle), nameof(vm.ResultLine1), nameof(vm.ResultLine2), nameof(vm.SummaryHeading)];

        _gate.Reset();
        _entered.Reset();
        var computed = Computed(doc);
        EditCharge(doc);
        Assert.True(_entered.Wait(TimeSpan.FromSeconds(10)));   // past the debounce, the compute is running
        Assert.DoesNotContain(raised, heading.Contains);        // the old numbers keep their heading

        _gate.Set();
        await computed;
        var after = raised.ToList();
        Assert.All(heading, h => Assert.Contains(h, after));
        Assert.Contains(nameof(vm.Summary), after);
    }

    [AvaloniaFact]
    public async Task ResultsView_StaleResults_AreDimmed_AndComeBackAtOnce()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var win = new Window { Width = 1600, Height = 1000, DataContext = vm, Content = new DocumentView { DataContext = vm.Selected } };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        var results = win.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "ResultsGrid");
        Assert.Equal(1, results.Opacity);

        vm.Selected!.ResultsStale = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0.5, results.Opacity);
        Assert.Contains(results.GetVisualDescendants().OfType<DiagramHeaderView>(), _ => true);   // the heading dims with the numbers

        vm.Selected.ResultsStale = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, results.Opacity);   // no fade back
        win.Close();
    }
}
