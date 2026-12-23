// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>Latest finished compute of a document: an outcome or an error message.</summary>
public sealed record ComputeState(long Generation, ComputeOutcome? Outcome, string? Error);

/// <summary>The open documents and which one is on top. Each edit snapshots the document
/// and schedules a compute after the debounce; a newer edit cancels the pending one, and a
/// result whose generation is no longer current is dropped. Mutating calls come from one
/// (UI) thread; Computed is raised on a thread-pool thread.</summary>
public sealed class Workspace : IDisposable
{
    sealed class Slot
    {
        public long Generation;
        public CancellationTokenSource? Pending;
        public ComputeState? State;
        /// <summary>The load's own model (This tab only); null = the workspace's.</summary>
        public ModelChoice? Model;
    }

    volatile Settings _settings;
    readonly TimeSpan _debounce;
    readonly Func<XDocument, Settings, CancellationToken, ComputeOutcome> _compute;
    readonly object _gate = new();
    readonly List<LoadDocument> _docs = new();
    readonly Dictionary<LoadDocument, Slot> _slots = new();

    public Workspace(Settings settings, TimeSpan? debounce = null, Func<XDocument, Settings, ComputeOutcome>? compute = null)
        : this(settings, debounce, compute is null
            ? Default
            : (x, s, _) => compute(x, s))
    {
    }

    /// <summary>The app's compute: the load and its ladder, then the speed caution from its measured strings at the
    /// load's charge (a strings problem leaves the caution out, never the result).</summary>
    public static ComputeOutcome Default(XDocument load, Settings settings, CancellationToken ct)
    {
        var o = LadderDriver.Compute(load, settings, null, ct);
        try { return o with { Ahead = ChronoVsSim.Ahead(load, settings, o.MainChargeKg, ct) }; }
        catch (Exception e) when (e is not OperationCanceledException) { return o; }
    }

    /// <summary><paramref name="compute"/> gets a token that a newer edit, Close or Dispose cancels.</summary>
    public Workspace(Settings settings, TimeSpan? debounce, Func<XDocument, Settings, CancellationToken, ComputeOutcome> compute)
    {
        _settings = settings;
        _debounce = debounce ?? TimeSpan.FromMilliseconds(300);
        _compute = compute;
    }

    /// <summary>The engine settings this workspace computes with (assistants run the same engine).</summary>
    public Settings Settings => _settings;

    /// <summary>Replaces the engine settings (the model switch) and recomputes every open document at once, so no tab
    /// keeps a result of the old settings.</summary>
    public void UseSettings(Settings settings)
    {
        _settings = settings;
        foreach (var d in Documents) Schedule(d, TimeSpan.Zero);
    }

    /// <summary>The engine settings <paramref name="doc"/> computes with: the workspace's, with the load's
    /// own model and Kolbe options when it has one (<see cref="SetModel"/>). Everything that computes from a load reads this.</summary>
    public Settings SettingsOf(LoadDocument doc)
    {
        var s = _settings;
        lock (_gate) return _slots.TryGetValue(doc, out var slot) && slot.Model is { } m ? m.Apply(s) : s;
    }

    /// <summary>The load's own model, null when it computes with the workspace's.</summary>
    public ModelChoice? ModelOf(LoadDocument doc)
    {
        lock (_gate) return _slots.TryGetValue(doc, out var slot) ? slot.Model : null;
    }

    /// <summary>Gives <paramref name="doc"/> its own model (null: the workspace's again) and recomputes that load
    /// alone, at once, when that changes what it computes with. Other loads are not touched.</summary>
    public void SetModel(LoadDocument doc, ModelChoice? model)
    {
        lock (_gate)
        {
            if (!_slots.TryGetValue(doc, out var slot) || slot.Model == model) return;
            var s = _settings;
            var before = slot.Model is { } b ? b.Apply(s) : s;
            slot.Model = model;
            if ((model is { } m ? m.Apply(s) : s) == before) return;
        }
        Schedule(doc, TimeSpan.Zero);
    }

    /// <summary>An input changed; the string is the field name (IPC Event_TabDataChange varname).</summary>
    public event Action<LoadDocument, string>? DataChanged;
    public event Action<LoadDocument>? UnitChanged;
    public event Action<LoadDocument>? Computed;
    /// <summary>A compute begins (after the debounce), on a thread-pool thread; its Computed follows unless a newer
    /// edit makes it stale, and then that edit's compute raises both.</summary>
    public event Action<LoadDocument>? ComputeStarted;
    public event Action<LoadDocument>? Switched;
    public event Action<LoadDocument>? Closed;

    public IReadOnlyList<LoadDocument> Documents { get { lock (_gate) return _docs.ToList(); } }
    public LoadDocument? OnTop { get; private set; }

    public LoadDocument? Find(int handle) { lock (_gate) return _docs.FirstOrDefault(d => d.Handle == handle); }


    /// <summary>The open document saved at <paramref name="path"/>, if any.</summary>
    public LoadDocument? FindPath(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        return Documents.FirstOrDefault(d =>
            d.Path != null && string.Equals(System.IO.Path.GetFullPath(d.Path), full, RecentFiles.PathComparison));
    }

    /// <summary>Opens a .grtload, or puts it on top when that file is already open
    /// (GRT's Load_File: "if the file is already loaded, only the tab is activated").</summary>
    public LoadDocument Open(string path)
    {
        if (FindPath(path) is { } open)
        {
            SetOnTop(open);
            return open;
        }
        var doc = GrtLoadFile.Open(path);
        Add(doc);
        return doc;
    }

    public LoadDocument New()
    {
        var doc = LoadDocument.CreateNew();
        Add(doc);
        return doc;
    }

    /// <summary>Adds the document, puts it on top and computes it straight away.</summary>
    public void Add(LoadDocument doc)
    {
        lock (_gate)
        {
            if (_slots.ContainsKey(doc)) return;
            _docs.Add(doc);
            _slots[doc] = new Slot();
        }
        doc.ValueChanged += OnValueChanged;
        SetOnTop(doc);
        Schedule(doc, TimeSpan.Zero);
    }

    /// <summary>A closed document is ignored (a window's late selection change after its tabs were closed).</summary>
    public void SetOnTop(LoadDocument doc)
    {
        if (OnTop == doc) return;
        lock (_gate)
            if (!_slots.ContainsKey(doc)) return;
        OnTop = doc;
        Switched?.Invoke(doc);
    }

    public void Close(LoadDocument doc)
    {
        lock (_gate)
        {
            if (!_slots.Remove(doc, out var slot)) return;
            CancelPending(slot);
            _docs.Remove(doc);
        }
        doc.ValueChanged -= OnValueChanged;
        if (OnTop == doc)
        {
            OnTop = null;
            var next = Documents.LastOrDefault();
            if (next != null) SetOnTop(next);
        }
        Closed?.Invoke(doc);
    }

    /// <summary>The display units of every tab (GRT keeps one ValueUnits table for all of them).</summary>
    public UnitSet Units { get; private set; } = UnitSet.Metric;

    /// <summary>Changes the units; each open document gets UnitChanged (plugins see TabUnitChange per tab).</summary>
    public void SetUnits(UnitSet units)
    {
        if (units.ToCfg() == Units.ToCfg()) return;
        Units = units;
        foreach (var d in Documents) UnitChanged?.Invoke(d);
        UnitsChanged?.Invoke();
    }

    /// <summary>Once per change of the units, also with no document open (the app saves its session).</summary>
    public event Action? UnitsChanged;

    public ComputeState? StateOf(LoadDocument doc)
    {
        lock (_gate) return _slots.TryGetValue(doc, out var slot) ? slot.State : null;
    }

    /// <summary>The latest compute only when it is of the document's current input; null while an edit's compute
    /// is still pending.</summary>
    public ComputeState? CurrentStateOf(LoadDocument doc)
    {
        lock (_gate)
            return _slots.TryGetValue(doc, out var slot) && slot.State?.Generation == slot.Generation ? slot.State : null;
    }

    void OnValueChanged(LoadDocument doc, string section, string name)
    {
        DataChanged?.Invoke(doc, name);
        Schedule(doc, _debounce);
    }

    void Schedule(LoadDocument doc, TimeSpan delay)
    {
        CancellationToken token;
        long gen;
        lock (_gate)
        {
            if (!_slots.TryGetValue(doc, out var slot)) return;
            CancelPending(slot);
            var cts = new CancellationTokenSource();
            slot.Pending = cts;
            // Take the token under the lock: a Schedule on another thread (a BNP1 seed's store change) can cancel and
            // dispose this source the moment the lock is released, and Token throws on a disposed source.
            token = cts.Token;
            gen = ++slot.Generation;
        }
        var snapshot = doc.Snapshot();
        _ = Task.Run(async () =>
        {
            try { await Task.Delay(delay, token); }
            catch (OperationCanceledException) { return; }
            Raise(ComputeStarted, doc);
            ComputeState state;
            try { state = new(gen, _compute(snapshot, SettingsOf(doc), token), null); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }   // stale, closed or disposed
            catch (Exception e) { state = new(gen, null, e.Message); }
            lock (_gate)
            {
                if (!_slots.TryGetValue(doc, out var slot) || slot.Generation != gen) return;   // closed or stale
                slot.State = state;
            }
            Raise(Computed, doc);
        });
    }

    public void Dispose()
    {
        lock (_gate)
            foreach (var slot in _slots.Values) CancelPending(slot);
    }

    /// <summary>Each handler runs; one that throws is traced, not lost in the fire-and-forget compute task, and does
    /// not keep the others from running.</summary>
    static void Raise(Action<LoadDocument>? handlers, LoadDocument doc)
    {
        if (handlers == null) return;
        foreach (var h in handlers.GetInvocationList())
        {
            try { ((Action<LoadDocument>)h)(doc); }
            catch (Exception e) { System.Diagnostics.Trace.TraceError($"GMP compute event handler failed: {e}"); }
        }
    }

    /// <summary>Cancels and disposes the slot's pending debounce (its task holds the token, not the source).</summary>
    static void CancelPending(Slot slot)
    {
        var p = slot.Pending;
        slot.Pending = null;
        if (p == null) return;
        p.Cancel();
        p.Dispose();
    }
}
