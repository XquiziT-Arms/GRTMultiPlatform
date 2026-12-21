// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Import;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Results menu ▸ Overlay GRTrace/PressureTrace II file on a GRT-made load
/// whose two measurement groups (51.0 and 55.0 gr IMR4166) each carry a .ptc trace; the load's charge is 55.0 gr.</summary>
public sealed class TraceOverlayMenuTests : IDisposable
{
    const string WithTraces = "001 30-06_m2_ball_imr4166_3.330_oal_2x2_1";
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly string _dir = Directory.CreateTempSubdirectory("grt-overlay-").FullName;
    public void Dispose() { _ws.Dispose(); _noDb.Dispose(); Directory.Delete(_dir, true); }

    static void Inline(Action a) => a();

    // GRT saved load 001 with both groups overlaid; most tests start from a copy with none.
    string Cleared()
    {
        var path = Path.Combine(_dir, WithTraces + ".grtload");
        File.WriteAllText(path, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Samples.Load(WithTraces)),
            "overlayidx=\"[0-9]+\"", "overlayidx=\"-1\""));
        return path;
    }

    Task<DocumentViewModel> Open() => Open(_ws, Cleared());

    async Task<DocumentViewModel> Open(Workspace ws, string path)
    {
        var vm = new DocumentViewModel(ws, ws.Open(path), _noDb, TestUserDb.Unused(), _dialogs, Inline);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.Curves) && vm.Curves.Count > 0) done.TrySetResult(); };
        if (vm.Curves.Count > 0) done.TrySetResult();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        return vm;
    }

    // GRT saves the group overlays (overlayidx) and shows them again on open.
    [SampleFact]
    public async Task Open_ShowsTheOverlaysGrtSaved_OnTheirBoxes()
    {
        var vm = await Open(_ws, Samples.Load(WithTraces));   // 55.0 gr on the load's box (0), 51.0 gr on step 0 (1)
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == -1);
        Assert.Contains("55.0", vm.Trace?.Name ?? "");
        Assert.Contains(vm.OverlayMenu().Skip(2), i => i!.IsChecked && i.Header.Contains("55.0"));
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == 0);
        Assert.Contains("51.0", vm.Trace?.Name ?? "");
        Assert.Equal(0, vm.TraceFocus);
    }

    // A load opened with a GRTrace overlay shows Avg first, then All, and starts on Avg.
    [SampleFact]
    public async Task Open_WithAnOverlay_StripReadsAvgThenAll_AndShowsTheAverage()
    {
        var vm = await Open(_ws, Samples.Load(WithTraces));
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == -1);
        Assert.True(vm.HasTrace);
        Assert.Equal(["Avg", "All"], vm.TraceChoices.Take(2));
        Assert.Equal(0, vm.TraceFocus);
        Assert.True(vm.Trace!.Curves.Count > 1);
        vm.Axis = ChartAxis.Time;
        Assert.True(Assert.Single(vm.Traces).Focused);   // only the average
        vm.TraceFocus = 1;   // All: every curve thick
        Assert.Equal(vm.Trace.Curves.Count, vm.Traces.Count);
        Assert.All(vm.Traces, t => Assert.True(t.Focused));
    }

    static int SavedBox(DocumentViewModel vm, string name) =>
        LoadAppendix.OverlayIndexes(vm.Document)[LoadAppendix.Traces(vm.Document).ToList().FindIndex(g => g.Trace.Name.Contains(name))];

    [SampleFact]
    public async Task PickAndRemove_WriteTheOverlay()
    {
        var vm = await Open();
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == 0);
        await vm.OverlayMenu().Skip(2).First(i => i!.Header.Contains("55.0"))!.Pick();
        Assert.Equal(1, SavedBox(vm, "55.0"));
        Assert.Equal(-1, SavedBox(vm, "51.0"));
        vm.Trace = null;
        Assert.Equal(-1, SavedBox(vm, "55.0"));
        Assert.True(vm.OverlayAutomatically(LoadAppendix.Traces(vm.Document)));
        Assert.Equal((0, 1), (SavedBox(vm, "55.0"), SavedBox(vm, "51.0")));
        vm.RemoveAllTraces();
        Assert.Equal((-1, -1), (SavedBox(vm, "55.0"), SavedBox(vm, "51.0")));
    }

    [SampleFact]
    public async Task Save_ThenReopen_KeepsTheOverlay()
    {
        var vm = await Open();
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == 0);
        await vm.OverlayMenu().Skip(2).First(i => i!.Header.Contains("51.0"))!.Pick();
        var saved = Path.Combine(_dir, "saved.grtload");
        GrtLoadFile.Save(vm.Document, saved);
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        var again = await Open(ws, saved);
        again.SelectedLadderRow = again.LadderRows.Single(r => r.Run == -1);
        Assert.Null(again.Trace);
        again.SelectedLadderRow = again.LadderRows.Single(r => r.Run == 0);
        Assert.Contains("51.0", again.Trace?.Name ?? "");
    }

    // review6 T10: renaming the tab that holds the group does not drop its saved overlay on the next pick.
    [SampleFact]
    public async Task RenamingTheTab_KeepsTheSavedOverlay()
    {
        var vm = await Open();
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == -1);
        await vm.OverlayMenu().Skip(2).First(i => i!.Header.Contains("55.0"))!.Pick();
        for (var pos = 0; LoadAppendix.Element(vm.Document, pos) is { } tab; pos++)
            if (tab.Name.LocalName.Equals("measurement", StringComparison.OrdinalIgnoreCase))
                vm.Document.SetAppendixTab(pos, MeasurementEdit.SetTitle(tab, "Day " + pos));
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == 0);
        await vm.OverlayMenu().Skip(2).First(i => i!.Header.Contains("51.0"))!.Pick();
        Assert.Equal((0, 1), (SavedBox(vm, "55.0"), SavedBox(vm, "51.0")));
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == -1);
        Assert.Contains(vm.OverlayMenu().Skip(2), i => i!.IsChecked && i.Header.Contains("55.0"));
    }

    [SampleFact]
    public async Task Undo_KeepsTheOverlayShown_InTheLoad()
    {
        var vm = await Open();
        await Recomputed(vm, () => F(vm, "propellant", "laddermc").Text = "0.7");   // an edit, recorded before the pick
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == -1);
        await vm.OverlayMenu().Skip(2).First(i => i!.Header.Contains("55.0"))!.Pick();
        vm.Document.Undo();
        Assert.Equal(0, SavedBox(vm, "55.0"));
    }

    [SampleFact]
    public async Task TemporaryOverlay_IsNotSaved()
    {
        var vm = await Open();
        var good = Path.Combine(_dir, "good.ptc");
        File.WriteAllText(good, ImportFixtures.PressureTrace);
        _dialogs.ImportFiles.Enqueue([good]);
        await vm.TemporaryOverlayMenu()[0]!.Pick();
        Assert.True(vm.HasTrace);
        Assert.All(LoadAppendix.OverlayIndexes(vm.Document), i => Assert.Equal(-1, i));
    }

    [SampleFact]
    public async Task Menu_Automatically_ThenEachGroupWithATrace()
    {
        var vm = await Open();
        var items = vm.OverlayMenu();
        Assert.Equal(Strings.Get("Results_TraceAuto"), items[0]!.Header);
        Assert.True(items[0]!.IsEnabled);
        Assert.Null(items[1]);
        var groups = items.Skip(2).ToList();
        Assert.Equal(2, groups.Count);
        Assert.All(groups, g => Assert.EndsWith(".ptc", g!.Header));
        Assert.All(groups, g => Assert.False(g!.IsChecked));
    }

    [SampleFact]
    public async Task PickingAGroup_OverlaysIt_TicksIt_AndShowsCurvesOnlyInPt()
    {
        var vm = await Open();
        await vm.OverlayMenu()[2]!.Pick();
        Assert.True(vm.HasTrace);
        Assert.Equal(0, vm.TraceFocus);
        Assert.Equal(vm.Trace!.Curves.Count + 2, vm.TraceChoices.Count);
        Assert.True(vm.OverlayMenu()[2]!.IsChecked);
        Assert.False(vm.OverlayMenu()[3]!.IsChecked);
        Assert.Empty(vm.Traces);   // p/x
        vm.Axis = ChartAxis.Time;
        Assert.Single(vm.Traces);   // Avg
        vm.TraceFocus = 1;
        Assert.Equal(vm.Trace.Curves.Count, vm.Traces.Count);
    }

    [SampleFact]
    public async Task Automatically_InALadder_GivesEachBoxTheGroupWithItsCharge_TheLoadsBoxToo()
    {
        var vm = await Open();   // a ladder: the load's own box (55.0 gr) is matched as well as each step (seen in GRT)
        Assert.True(vm.OverlayAutomatically(LoadAppendix.Traces(vm.Document)));
        var hits = new List<string>();
        foreach (var row in vm.LadderRows.ToList())
        {
            vm.SelectedLadderRow = row;
            if (row.Run == -1) Assert.Contains("55.0", vm.Trace?.Name ?? "");
            else if (vm.Trace is { } t) hits.Add(t.Name);
        }
        Assert.Contains(hits, n => n.Contains("51.0"));
    }

    [SampleFact]
    public async Task Remove_ClearsTheOverlay()
    {
        var vm = await Open();
        await vm.OverlayMenu()[2]!.Pick();
        vm.Trace = null;
        Assert.False(vm.HasTrace);
        Assert.Empty(vm.TraceChoices);
        Assert.Empty(vm.Traces);
    }

    // Remove trace file clears the box shown; Remove all trace files clears every box's.
    [SampleFact]
    public async Task RemoveOne_KeepsTheOtherBoxes_RemoveAll_ClearsEveryBox()
    {
        var vm = await Open();
        Assert.False(vm.HasAnyTrace);
        Assert.True(vm.OverlayAutomatically(LoadAppendix.Traces(vm.Document)));
        Assert.True(vm.HasAnyTrace);
        var load = vm.LadderRows.Single(r => r.Run == -1);
        vm.SelectedLadderRow = load;
        vm.Trace = null;
        Assert.True(vm.HasAnyTrace);   // the steps keep theirs
        vm.SelectedLadderRow = vm.LadderRows.First(r => r.Run != -1);
        vm.RemoveAllTraces();
        Assert.False(vm.HasAnyTrace);
        Assert.False(vm.HasTrace);
        Assert.Empty(vm.Traces);
        foreach (var row in vm.LadderRows.ToList())
        {
            vm.SelectedLadderRow = row;
            Assert.Null(vm.Trace);
        }
    }

    [SampleFact]
    public async Task Overlay_MarksTheLoadModified_AsGrt_OpeningDoesNot()
    {
        var vm = await Open();
        Assert.False(vm.Document.Changed);
        await vm.OverlayMenu()[2]!.Pick();
        Assert.True(vm.Document.Changed);   // Closing asks to save, so the overlay is kept
        Assert.True(vm.Changed);
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        Assert.False((await Open(ws, Samples.Load(WithTraces))).Document.Changed);   // restored overlays are no edit
    }

    [SampleFact]
    public async Task Browse_BadFile_ShowsTheError_AndKeepsTheOverlay()
    {
        var vm = await Open();
        await vm.OverlayMenu()[2]!.Pick();
        var had = vm.Trace;
        var bad = Path.Combine(Path.GetTempPath(), $"bad-{Guid.NewGuid():N}.ptc");
        File.WriteAllText(bad, "not a trace");
        try
        {
            _dialogs.ImportFiles.Enqueue([bad]);
            var temp = vm.TemporaryOverlayMenu();
            Assert.Equal(Strings.Get("Results_TraceBrowse"), temp[0]!.Header);
            await temp[0]!.Pick();
            Assert.Equal(ImportFileKind.Trace, _dialogs.ImportKinds[^1]);
            Assert.Single(_dialogs.Errors);
            Assert.Same(had, vm.Trace);
        }
        finally { File.Delete(bad); }
    }

    [SampleFact]
    public async Task Browse_GoodFile_OverlaysIt_Unticked()
    {
        var vm = await Open();
        var good = Path.Combine(Path.GetTempPath(), $"good-{Guid.NewGuid():N}.ptc");
        File.WriteAllText(good, ImportFixtures.PressureTrace);
        try
        {
            _dialogs.ImportFiles.Enqueue([good]);
            await vm.TemporaryOverlayMenu()[0]!.Pick();
            Assert.True(vm.HasTrace);
            Assert.All(vm.OverlayMenu().Skip(2), i => Assert.False(i!.IsChecked));
        }
        finally { File.Delete(good); }
    }
    static FieldViewModel F(DocumentViewModel vm, string section, string name) =>
        vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == section && f.Def.Name == name);

    async Task Recomputed(DocumentViewModel vm, Action edit)
    {
        // the new ladder comes first and the curves last: waiting for both means the whole result is shown, so the test
        // doesn't race the rest of the update (which picks the box again) on the compute thread
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ladder = false;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.LadderRows)) ladder = true;
            else if (e.PropertyName == nameof(vm.Curves) && ladder) done.TrySetResult();
        };
        edit();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    // review5 T1: a step's overlay belongs to its charge; a new ladder drops the overlays of steps whose charge changed.
    [SampleFact]
    public async Task Automatically_ThenTheLadderChanges_StepsDoNotKeepAnotherChargesTrace()
    {
        var vm = await Open();
        Assert.True(vm.OverlayAutomatically(LoadAppendix.Traces(vm.Document)));
        var before = vm.LadderRows.Where(r => r.Run != -1).Select(r => { vm.SelectedLadderRow = r; return (r.Run, vm.Trace); })
            .Where(x => x.Trace != null).ToList();
        Assert.NotEmpty(before);
        vm.SelectedLadderRow = vm.LadderRows.First(r => r.Run == -1);
        var gap = F(vm, "propellant", "laddermc");
        await Recomputed(vm, () => gap.Text = "0.7");
        var groups = LoadAppendix.Traces(vm.Document);
        foreach (var (run, _) in before)
        {
            var row = vm.LadderRows.FirstOrDefault(r => r.Run == run);
            if (row == null) continue;
            vm.SelectedLadderRow = row;
            if (vm.Trace is { } t)
            {
                Assert.Contains(groups, g => g.Trace.Name == t.Name && ResultView.Charge(g.MassKg, _ws.Units) == row.Charge);
            }
        }
        vm.SelectedLadderRow = vm.LadderRows.First(r => r.Run == -1);
        Assert.True(vm.HasTrace);   // the load's own box keeps its overlay
    }

    // review5 T5: Automatically keeps a step's focus only when the new trace has that curve.
    [SampleFact]
    public async Task Automatically_ShorterTrace_FocusInRange()
    {
        var vm = await Open();
        var long_ = TraceFile.Read(string.Concat(Enumerable.Range(1, 12).Select(i => $"Shot Number = {i}\r\n0.1 100\r\n0.2 300\r\n")), "long.ptc");
        var groups = LoadAppendix.Traces(vm.Document);
        var row = vm.LadderRows.First(r => r.Run != -1 && groups.Any(g => ResultView.Charge(g.MassKg, _ws.Units) == r.Charge));
        vm.SelectedLadderRow = row;
        vm.Trace = long_;
        vm.TraceFocus = long_.Curves.Count + 1;
        vm.OverlayAutomatically(groups);
        vm.SelectedLadderRow = vm.LadderRows.First(r => r.Run == row.Run);
        Assert.NotSame(long_, vm.Trace);
        Assert.InRange(vm.TraceFocus, 0, vm.Trace!.Curves.Count + 1);
    }
}
