// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

public class WorkspaceTests
{
    static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(30);
    static readonly Settings S = new() { HalfNodes = true };

    /// <summary>Fake compute: MaxPressure = the snapshot's mc in grams.</summary>
    static ComputeOutcome Echo(XDocument x, Settings _) =>
        new(new Result { MaxPressure = GrtLoad.Parse(x).P.mc * 1000 }, []);

    static async Task Within(Task t)
    {
        var done = await Task.WhenAny(t, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.True(done == t, "timed out waiting for the workspace");
        await t;
    }

    static Task NextComputed(Workspace ws)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(LoadDocument _) { ws.Computed -= Handler; tcs.TrySetResult(); }
        ws.Computed += Handler;
        return tcs.Task;
    }

    [Fact]
    public void New_StartsWithOneLadderStep_AndAStepOf0Point3Grain()
    {
        using var ws = new Workspace(S, Debounce, Echo);
        var doc = ws.New();
        var p = GrtLoad.Parse(doc.Snapshot()).P;   // A tester's new-load defaults
        Assert.Equal(1, p.laddercnt);
        Assert.Equal(0.3 * Units.Grain, p.laddermc, 12);
        Assert.Equal("g", doc.UnitOf("propellant", "laddermc"));
        Assert.False(doc.Changed);
    }

    [Fact]
    public void New_PropellantTemperatureIs70F_Not0C()
    {
        using var ws = new Workspace(S, Debounce, Echo);
        var doc = ws.New();
        var p = GrtLoad.Parse(doc.Snapshot()).P;   // 70 °F / 21 °C, the world-wide standard
        Assert.Equal((70 - 32) / 1.8, p.pt, 9);
        Assert.Equal("Cel", doc.UnitOf("propellant", "pt"));
        Assert.False(doc.Changed);
    }

    [Fact]
    public void SetUnits_RaisesUnitChanged_OncePerOpenDocument()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        var a = ws.New();
        var b = ws.New();
        var seen = new List<LoadDocument>();
        ws.UnitChanged += seen.Add;
        ws.SetUnits(UnitSet.Imperial);
        Assert.Equal([a, b], seen);
        Assert.Same(UnitSet.Imperial, ws.Units);
    }

    /// <summary>The app saves its session on a unit change, also with no load open.</summary>
    [Fact]
    public void SetUnits_RaisesUnitsChanged_Once_EvenWithNoDocument()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        var raised = 0;
        ws.UnitsChanged += () => raised++;
        ws.SetUnits(UnitSet.Imperial);
        ws.SetUnits(UnitSet.Imperial);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void SetUnits_SameTable_RaisesNothing()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        ws.New();
        ws.SetUnits(UnitSet.Metric.With("mc", UnitCatalog.Grain));
        var raised = 0;
        ws.UnitChanged += _ => raised++;
        ws.SetUnits(UnitSet.Parse(ws.Units.ToCfg()));   // equal table, different instance
        Assert.Equal(0, raised);
    }

    [Fact]
    public void Units_StartMetric_AndApplyToLoadsOpenedLater()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        Assert.Same(UnitSet.Metric, ws.Units);
        ws.SetUnits(UnitSet.Imperial);   // no document open: nothing raised, the table is kept
        ws.New();
        Assert.Same(UnitSet.Imperial, ws.Units);
    }

    [SampleFact]
    public async Task Open_ComputesWithRealEngine()
    {
        using var ws = new Workspace(S, Debounce);
        var computed = NextComputed(ws);
        var doc = ws.Open(Repo.Load("006 "));
        await Within(computed);
        var st = ws.StateOf(doc)!;
        Assert.Null(st.Error);
        Assert.Equal(Solver.Run(Repo.Load("006 "), S).MaxPressure, st.Outcome!.Main.MaxPressure);
        Assert.Equal(4, st.Outcome.Steps.Count);   // laddercnt 5 → 4 steps
        Assert.Same(doc, ws.OnTop);
        Assert.Same(doc, ws.Find(doc.Handle));
    }

    [Fact]
    public async Task CurrentStateOf_IsNullWhileAnEditComputes()
    {
        using var ws = new Workspace(S, TimeSpan.FromSeconds(30), Echo);
        var first = NextComputed(ws);
        var doc = LoadDocument.CreateEmpty();
        ws.Add(doc);
        await Within(first);
        Assert.Same(ws.StateOf(doc), ws.CurrentStateOf(doc));
        doc.SetNumber("propellant", "mc", 2);
        Assert.NotNull(ws.StateOf(doc));   // the old result is kept for display
        Assert.Null(ws.CurrentStateOf(doc));
    }

    /// <summary>An edit while a compute runs cancels that compute's token; only the newer one reports.</summary>
    [Fact]
    public async Task AnEditDuringACompute_CancelsIt()
    {
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        using var ws = new Workspace(S, Debounce, (x, s, ct) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                running.TrySetResult();
                // polled: the workspace disposes the source after cancelling it, so its WaitHandle may be gone
                if (!SpinWait.SpinUntil(() => ct.IsCancellationRequested, TimeSpan.FromSeconds(10))) throw new TimeoutException("never cancelled");
                stopped.TrySetResult();
                ct.ThrowIfCancellationRequested();
            }
            return Echo(x, s);
        });
        var doc = LoadDocument.CreateEmpty();
        var computed = NextComputed(ws);
        ws.Add(doc);
        await Within(running.Task);
        doc.SetNumber("propellant", "mc", 7);
        await Within(stopped.Task);
        await Within(computed);
        Assert.Equal(7, ws.CurrentStateOf(doc)!.Outcome!.Main.MaxPressure, 9);
        Assert.Equal(2, calls);
    }

    /// <summary>A handler that throws does not stop the workspace computing.</summary>
    [Fact]
    public async Task AThrowingHandler_DoesNotStopLaterComputes()
    {
        using var ws = new Workspace(S, Debounce, Echo);
        ws.ComputeStarted += _ => throw new InvalidOperationException("started handler");
        ws.Computed += _ => throw new InvalidOperationException("computed handler");
        var doc = LoadDocument.CreateEmpty();
        var first = NextComputed(ws);
        ws.Add(doc);
        await Within(first);
        var second = NextComputed(ws);
        doc.SetNumber("propellant", "mc", 3);
        await Within(second);
        Assert.Equal(3, ws.CurrentStateOf(doc)!.Outcome!.Main.MaxPressure, 9);
    }

    [Fact]
    public async Task BurstOfEdits_ComputesOnce_WithLastValue()
    {
        int calls = 0;
        using var ws = new Workspace(S, Debounce, (x, s) => { Interlocked.Increment(ref calls); return Echo(x, s); });
        var first = NextComputed(ws);
        var doc = LoadDocument.CreateEmpty();
        ws.Add(doc);
        await Within(first);
        int dataChanged = 0;
        ws.DataChanged += (_, _) => dataChanged++;
        Interlocked.Exchange(ref calls, 0);

        var after = NextComputed(ws);
        for (int i = 1; i <= 5; i++) doc.SetNumber("propellant", "mc", i);
        await Within(after);
        await Task.Delay(Debounce * 5, TestContext.Current.CancellationToken);

        Assert.Equal(1, calls);
        Assert.Equal(5, dataChanged);
        Assert.Equal(5, ws.StateOf(doc)!.Outcome!.Main.MaxPressure);
    }

    [Fact]
    public async Task StaleResult_NeverReplacesNewer()
    {
        using var release = new ManualResetEventSlim();
        using var slowStarted = new ManualResetEventSlim();
        using var ws = new Workspace(S, Debounce, (x, s) =>
        {
            var o = Echo(x, s);
            if (o.Main.MaxPressure == 1) { slowStarted.Set(); release.Wait(TimeSpan.FromSeconds(10)); }
            return o;
        });
        var first = NextComputed(ws);
        var doc = LoadDocument.CreateEmpty();
        ws.Add(doc);
        await Within(first);

        doc.SetNumber("propellant", "mc", 1);                       // slow compute
        Assert.True(slowStarted.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        var fast = NextComputed(ws);
        doc.SetNumber("propellant", "mc", 2);                       // newer, fast
        await Within(fast);
        int late = 0;
        ws.Computed += _ => late++;
        release.Set();                                              // the old one finishes now
        await Task.Delay(Debounce * 5, TestContext.Current.CancellationToken);

        Assert.Equal(2, ws.StateOf(doc)!.Outcome!.Main.MaxPressure);
        Assert.Equal(0, late);
    }

    [Fact]
    public async Task ComputeStarted_OncePerCompute_AfterTheDebounce_NotForACancelledOne()   // The Results dim
    {
        using var ws = new Workspace(S, TimeSpan.FromMilliseconds(100), Echo);
        int started = 0;
        ws.ComputeStarted += _ => Interlocked.Increment(ref started);
        var first = NextComputed(ws);
        var doc = LoadDocument.CreateEmpty();
        ws.Add(doc);
        await Within(first);
        Assert.Equal(1, started);

        var after = NextComputed(ws);
        doc.SetNumber("propellant", "mc", 1);
        Assert.Equal(1, started);                    // still in the debounce
        doc.SetNumber("propellant", "mc", 2);        // cancels the pending one
        await Within(after);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        Assert.Equal(2, started);
    }

    [Fact]
    public async Task ComputeException_BecomesErrorState()
    {
        using var ws = new Workspace(S, Debounce, (_, _) => throw new InvalidOperationException("boom"));
        var computed = NextComputed(ws);
        var doc = LoadDocument.CreateEmpty();
        ws.Add(doc);
        await Within(computed);
        var st = ws.StateOf(doc)!;
        Assert.Equal("boom", st.Error);
        Assert.Null(st.Outcome);
    }

    [Fact]
    public void SetOnTop_ClosedDocument_IsIgnored()
    {
        using var ws = new Workspace(S, Debounce, Echo);
        var a = LoadDocument.CreateEmpty();
        var b = LoadDocument.CreateEmpty();
        ws.Add(a);
        ws.Add(b);
        ws.Close(a);
        var switched = 0;
        ws.Switched += _ => switched++;
        ws.SetOnTop(a);
        Assert.Same(b, ws.OnTop);
        Assert.Equal(0, switched);
    }

    [Fact]
    public void Switch_Close_Units_Events()
    {
        using var ws = new Workspace(S, Debounce, Echo);
        var log = new List<string>();
        ws.Switched += d => log.Add($"switch {d.Handle}");
        ws.Closed += d => log.Add($"close {d.Handle}");
        ws.UnitChanged += d => log.Add($"units {d.Handle}");
        var a = LoadDocument.CreateEmpty();
        var b = LoadDocument.CreateEmpty();
        ws.Add(a);
        ws.Add(b);
        ws.SetOnTop(a);
        ws.SetOnTop(a);                                  // no event: already on top
        ws.SetUnits(UnitSet.Imperial);                   // one event per open document
        ws.SetUnits(UnitSet.Imperial);                   // no event: unchanged
        ws.Close(a);
        Assert.Equal(new[]
        {
            $"switch {a.Handle}", $"switch {b.Handle}", $"switch {a.Handle}",
            $"units {a.Handle}", $"units {b.Handle}", $"switch {b.Handle}", $"close {a.Handle}",
        }, log);
        Assert.Same(UnitSet.Imperial, ws.Units);
        Assert.Same(b, ws.OnTop);
        Assert.Null(ws.Find(a.Handle));
        Assert.Null(ws.StateOf(a));
        Assert.Equal(new[] { b }, ws.Documents);
    }

    [Fact]
    public async Task Close_DuringDebounce_NeverComputes()
    {
        int calls = 0;
        using var ws = new Workspace(S, TimeSpan.FromMilliseconds(200), (x, s) => { Interlocked.Increment(ref calls); return Echo(x, s); });
        var doc = LoadDocument.CreateEmpty();
        ws.Add(doc);                                     // initial compute runs at once
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Interlocked.Exchange(ref calls, 0);
        doc.SetNumber("propellant", "mc", 1);
        ws.Close(doc);
        doc.SetNumber("propellant", "mc", 2);            // closed: no longer watched
        await Task.Delay(400, TestContext.Current.CancellationToken);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task DataChanged_NamesTheField()
    {
        using var ws = new Workspace(S, Debounce, Echo);
        var first = NextComputed(ws);
        var doc = LoadDocument.CreateEmpty();
        ws.Add(doc);
        await Within(first);
        var names = new List<string>();
        ws.DataChanged += (d, name) => { Assert.Same(doc, d); names.Add(name); };

        doc.SetNumber("propellant", "mc", 2);

        Assert.Equal(new[] { "mc" }, names);
    }

    [SampleFact]
    public async Task Open_SameFileTwice_PutsTheOpenTabOnTop()
    {
        using var ws = new Workspace(S, Debounce, Echo);
        var computed = NextComputed(ws);
        var first = ws.Open(Repo.Load("006 "));
        await Within(computed);
        ws.New();

        var again = ws.Open(Repo.Load("006 ").Replace('\\', '/'));

        Assert.Same(first, again);
        Assert.Same(first, ws.OnTop);
        Assert.Equal(2, ws.Documents.Count);
    }

    [Fact]
    public async Task UseSettings_RecomputesEveryOpenDocument()
    {
        using var ws = new Workspace(new Settings(), Debounce);
        var a = ws.New();
        var b = ws.New();
        var seen = new List<LoadDocument>();
        var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ws.Computed += d => { lock (seen) { seen.Add(d); if (seen.Contains(a) && seen.Contains(b)) both.TrySetResult(); } };
        ws.UseSettings(new Settings { Model = InteriorModel.Bnp1, Bnp1Powder = _ => new Bnp1Powder(Bnp1Base.Single, 1.0e-8) });
        await Within(both.Task);
        Assert.Equal(InteriorModel.Bnp1, ws.Settings.Model);
        foreach (var d in new[] { a, b })
        {
            Assert.Equal("BNP1 model", ws.StateOf(d)!.Outcome!.Main.ModelLabel);
            Assert.NotNull(ws.CurrentStateOf(d));   // no tab keeps a stale result
        }
    }
}
