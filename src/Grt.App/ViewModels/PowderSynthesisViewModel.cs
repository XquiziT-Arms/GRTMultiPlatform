// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Xml.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>A powder on one of the window's lists.</summary>
public sealed record PowderItem(PowderRow Row)
{
    public string Text => string.Join(" ", new[] { Row.Info.Maker, Row.Info.Name, Row.Info.LotId }.Where(s => s.Length > 0));
}

/// <summary>The results list's sort (GRT's p_up … blt_down); None keeps the order the powders were run in.</summary>
public enum SynthSort { None, PUp, PDown, VUp, VDown, BtUp, BtDown, BltUp, BltDown }

/// <summary>One target row of "Via shot development": check box, target, min and max in the display unit. Each box
/// keeps its engine value and the text it was typed in, with that text's unit: a unit change formats the box
/// from the engine value, and the unit it was typed in brings the typed text back as it was.</summary>
public sealed partial class SynthRowViewModel : ObservableObject
{
    /// <summary>A box: its engine value (0 when empty or not a number) and the text as typed, with the unit then.</summary>
    sealed class Box { public double Value; public string Unit = ""; public string Text = ""; }

    readonly Box _target = new(), _min = new(), _max = new();
    UnitDef? _def;   // null: milliseconds, the engine unit, shown as typed
    bool _showing;

    /// <param name="unit">The display unit; null for a millisecond row.</param>
    public SynthRowViewModel(string label, UnitDef? unit)
    {
        Label = label;
        (_def, _unit) = (unit, unit?.Label ?? "ms");
    }

    public string Label { get; }
    [ObservableProperty] string _unit;

    [ObservableProperty] bool _enabled;
    [ObservableProperty] string _targetText = "";
    [ObservableProperty] string _minText = "";
    [ObservableProperty] string _maxText = "";

    partial void OnTargetTextChanged(string value) => Typed(_target, value);
    partial void OnMinTextChanged(string value) => Typed(_min, value);
    partial void OnMaxTextChanged(string value) => Typed(_max, value);

    void Typed(Box box, string text)
    {
        if (_showing) return;
        (box.Value, box.Unit, box.Text) = (Base(text), Unit, text);
    }

    /// <summary>The row in engine units; a disabled row is not set.</summary>
    public SynthBand Band() => Enabled ? new(_target.Value, _min.Value, _max.Value) : default;

    /// <summary>The row as the configuration file keeps it (engine units, whether enabled or not).</summary>
    public SynthConfigRow Config() => new(Enabled, _target.Value, _min.Value, _max.Value);

    public void Apply(SynthConfigRow row)
    {
        Enabled = row.Enabled;
        (TargetText, MinText, MaxText) = (Text(row.Target), Text(row.Min), Text(row.Max));
    }

    /// <summary>Shows the row in <paramref name="unit"/>: a box typed in that unit gets its typed text back, one with
    /// a value is formatted from it, one without (empty, or text that is no number) keeps its text.</summary>
    public void Show(UnitDef? unit)
    {
        (_def, Unit) = (unit, unit?.Label ?? "ms");
        _showing = true;
        try
        {
            TargetText = Shown(_target, TargetText);
            MinText = Shown(_min, MinText);
            MaxText = Shown(_max, MaxText);
        }
        finally { _showing = false; }
    }

    string Shown(Box box, string current) => box.Unit == Unit ? box.Text : box.Value > 0 ? Text(box.Value) : current;

    double Base(string text) => PowderSynthesisViewModel.Number(text) is { } v and > 0 ? _def?.ToBase(v) ?? v : 0;
    string Text(double value) => PowderSynthesisViewModel.Text(value > 0 ? _def?.FromBase(value) ?? value : 0);
}

/// <summary>One value on a result's second line (rlist_CellTextPaint): its text with GRT's ✔/✘ prefix and the ", "
/// separator, bold for the charge, and its color: <see cref="PlainTone"/>, <see cref="OutTone"/> or a deviation
/// step 0-5 (<see cref="PowderSynthesis.DeviationBand"/>).</summary>
public sealed record SynthCell(string Text, bool Bold, int Tone)
{
    public const int PlainTone = -1, OutTone = -2;
}

/// <summary>One accepted powder on the results tab: its name, its line of values and the right-hand icon (hazard at
/// or over the caliber's max pressure, warn near it or with a value out of tolerance).</summary>
public sealed record SynthResultItem(string Name, double ChargeKg, Result Result, SynthMarks Marks,
    IReadOnlyList<SynthCell> Cells, bool Hazard, bool Warn)
{
    public double Pressure => Result.MaxPressure;
    public double Velocity => Result.MuzzleVelocity;
    public double Bt => Result.MuzzleTime;
    public double Blt => Result.BulletLeadTime10Pmax;
    public bool WarnOnly => Warn && !Hazard;
}

/// <summary>A "Discard results with …" row: its two boxes, enabled while the target row is set. Burnt powder has
/// only a min box.</summary>
public sealed partial class SynthFilterRow(string label, bool hasMax) : ObservableObject
{
    public string Label { get; } = label;
    public bool HasMax { get; } = hasMax;
    [ObservableProperty] bool _enabled;
    [ObservableProperty] bool _min;
    [ObservableProperty] bool _max;
}

/// <summary>Powder search's settings, shared by its windows and kept in the session file (GRT keeps them as prefs):
/// the window's values without the shot list (null → GRT's defaults) and Live diagram.</summary>
public sealed class PowderSynthesisPrefs
{
    public PowderSearchConfig? Config { get; set; }
    public bool LiveDiagram { get; set; }
}

/// <summary>GRT's PropellantSynthesisWin: find powders near the load's by a Vieille
/// factor, then search each one's charge to the targets. Works on a copy of the load taken when it opens; the load
/// itself is never changed.</summary>
public sealed partial class PowderSynthesisViewModel : ObservableObject
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly System.Text.UTF8Encoding Utf8 = new(false);

    readonly XDocument _load;
    readonly Settings _settings;
    /// <summary>Set by <see cref="DocumentViewModel"/>: the workspace's current settings, read when a search starts.</summary>
    public Func<Settings>? SettingsSource { get; init; }
    /// <summary>Which model made the results: "" for GRT, "BNP1 model" for BNP1 mode.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasModelLabel))] string _modelLabel = "";
    public bool HasModelLabel => ModelLabel.Length > 0;
    readonly Func<UnitSet> _unitsSource;
    /// <summary>The app's units when the window opened or <see cref="RefreshUnits"/> last ran.</summary>
    UnitSet _units;
    readonly LoadDocument _copy;
    readonly IReadOnlyList<PowderRow> _rows;
    readonly IDialogs _dialogs;
    readonly BurnRatePropellant _own;
    readonly bool _shotshell;
    readonly double _ps;
    readonly double _pMax;
    readonly PowderSynthesisPrefs _prefs;
    SynthReportHeader _header;
    SynthTargets _runTargets = new();
    CancellationTokenSource? _cts;

    /// <param name="units">The app's current units, read when the window opens and at <see cref="RefreshUnits"/>.</param>
    public PowderSynthesisViewModel(LoadDocument doc, Func<UnitSet> units, Settings settings, IReadOnlyList<PowderRow> rows,
        IDialogs dialogs, PowderSynthesisPrefs? prefs = null)
    {
        (_unitsSource, _settings, _rows, _dialogs, _prefs) = (units, settings, rows, dialogs, prefs ?? new());
        _units = units();
        ModelLabel = ResultView.ModelText(settings);
        _load = doc.Snapshot();
        _copy = new(doc.Snapshot(), doc.Path);   // the report header's values, in whatever units it is shown in
        _own = PowderSearch.OfLoad(doc);
        var (w, _) = GrtLoad.Parse(_load);
        (_shotshell, _ps, _pMax) = (w.isShotShell, w.ps, w.pMaxZul);
        Chart = new(_units, _pMax);
        FileName = doc.Path is { } path ? Path.GetFileName(path) : doc.Caption + ".grtload";
        _header = Header(_units);

        // The result units (per-key pressure/velocity), as GRT converts the targets with.
        P = new(Strings.Get("Synth_Pressure"), _units.Result(Quantity.Pressure));
        V = new(Strings.Get("Synth_Velocity"), _units.Result(Quantity.Velocity));
        Bt = new(Strings.Get("Synth_Bt"), null);
        Blt = new(Strings.Get("Synth_Blt"), null);

        FindCommand = new RelayCommand(Find, () => Number(ToleranceText) is >= 0);
        AddCommand = new RelayCommand(Add, () => SelectedFound != null);
        DeleteCommand = new RelayCommand(() => Powders.Remove(SelectedPowder!), () => SelectedPowder != null && !Busy);
        StartCommand = new AsyncRelayCommand(StartAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);

        Filters = [Filter("Synth_FilterP", P), Filter("Synth_FilterV", V), Filter("Synth_FilterBT", Bt), Filter("Synth_FilterBLT", Blt),
            Filter("Synth_FilterLV", null), Filter("Synth_FilterZ", null, hasMax: false)];
        if (_prefs.Config is { } kept) Apply(kept);
        PropertyChanged += (_, _) => Remember();
        foreach (var row in new[] { P, V, Bt, Blt }) row.PropertyChanged += (_, _) => Remember();
        foreach (var row in Filters) row.PropertyChanged += (_, _) => Remember();
    }

    /// <summary>Keeps the values for the next window and the next start, as GRT's prefs do (no shot list).</summary>
    void Remember() => _prefs.Config = ToConfig() with { Powders = [] };

    SynthReportHeader Header(UnitSet units)
    {
        var values = new ReportValues(_copy, null, units);
        string Work(string key) => values.Get("work", key, null) ?? "";
        return new(FileName, Work("CaliberName"), Work("projectilename"), Work("gdepth"), Work("casevol"),
            Work("caselen"), Work("oal"), Work("ps"));
    }

    /// <summary>The main window changed its units: the target rows, the results, the diagram and the report
    /// show the new ones, each from its engine value. A running search goes on; its next results come in the new
    /// units.</summary>
    public void RefreshUnits()
    {
        _units = _unitsSource();
        _header = Header(_units);
        P.Show(_units.Result(Quantity.Pressure));
        V.Show(_units.Result(Quantity.Velocity));
        Chart.SetUnits(_units);
        int selected = SelectedResult is { } sel ? Results.IndexOf(sel) : -1;
        for (int i = 0; i < Results.Count; i++)
        {
            var r = Results[i];
            Results[i] = Item(r.Name, r.ChargeKg, r.Result, r.Marks);
        }
        if (selected >= 0) SelectedResult = Results[selected];
    }

    SynthFilterRow Filter(string caption, SynthRowViewModel? target, bool hasMax = true)
    {
        var row = new SynthFilterRow(Strings.Get(caption), hasMax);
        if (target != null)
        {
            row.Enabled = target.Enabled;
            target.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(target.Enabled)) row.Enabled = target.Enabled; };
        }
        return row;
    }

    /// <summary>The "Discard results with …" rows: pressure, velocity, BT, BLT, load ratio, burnt powder.</summary>
    public IReadOnlyList<SynthFilterRow> Filters { get; }

    public SynthFilters CurrentFilters() => new(Filters[0].Min, Filters[0].Max, Filters[1].Min, Filters[1].Max,
        Filters[2].Min, Filters[2].Max, Filters[3].Min, Filters[3].Max, Filters[4].Min, Filters[4].Max, Filters[5].Min);

    partial void OnLvEnabledChanged(bool value) => Filters[4].Enabled = value;
    partial void OnZEnabledChanged(bool value) => Filters[5].Enabled = value;

    public string FileName { get; }

    // ---- via powder data ----

    [ObservableProperty, NotifyPropertyChangedFor(nameof(LoadFactorText), nameof(FactorIndex))] PowderFactor _factor;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(RangeIndex))] PowderRange _range = PowderRange.Both;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SourceIndex))] PowderSource _source = PowderSource.All;
    [ObservableProperty] string _toleranceText = "50";
    [ObservableProperty] string _findStatus = "";
    [ObservableProperty] PowderItem? _selectedFound;

    /// <summary>The combo boxes' indexes: factor Brp/Bp/Br, range both/above/below, source all/DB/user.</summary>
    public int FactorIndex { get => (int)Factor; set => Factor = (PowderFactor)value; }
    public int RangeIndex { get => (int)Range - 1; set => Range = (PowderRange)(value + 1); }
    public int SourceIndex { get => (int)Source; set => Source = (PowderSource)value; }

    /// <summary>The load powder's value of the chosen factor.</summary>
    public string LoadFactorText => Value(_own, Factor).ToString("0.0000", Inv);

    public ObservableCollection<PowderItem> Found { get; } = new();
    public IRelayCommand FindCommand { get; }
    public IRelayCommand AddCommand { get; }

    partial void OnToleranceTextChanged(string value) => FindCommand.NotifyCanExecuteChanged();
    partial void OnSelectedFoundChanged(PowderItem? value) => AddCommand.NotifyCanExecuteChanged();

    static double Value(BurnRatePropellant p, PowderFactor f) => new PowderRow(p, false, _ => "").Factor(f);

    void Find()
    {
        if (Number(ToleranceText) is not { } t) return;
        Found.Clear();
        foreach (var r in PowderSearch.Find(Searched(), Factor, Value(_own, Factor), t, Range, Source)) Found.Add(new(r));
        FindStatus = Strings.Format("Synth_FindStatus", Found.Count);
    }

    // The search goes over the manufacturers the user has; which those are is set in one place,
    // the Propellant Database's Manufacturer filter.

    /// <summary>The database filters as left in this run (and the last one, with the database windows' "Remember my
    /// settings"); the Propellant Database's Manufacturer filter limits the powders <see cref="FindCommand"/> searches.
    /// Null: every manufacturer.</summary>
    public DbFilterPrefs? DbFilters
    {
        get => _dbFilters;
        init { _dbFilters = value; ShowMakers(); }
    }
    readonly DbFilterPrefs? _dbFilters;

    /// <summary>Where the Propellant Database keeps its Manufacturer filter (its table and the filter's header).</summary>
    public const string MakerFilterKey = "propellant.Db_Col_Maker";

    /// <summary>A manufacturer as the database filter groups it: whatever its case.</summary>
    static string MakerKey(PowderRow r) => r.Info.Maker.Trim().ToUpperInvariant();

    IReadOnlyCollection<string> MakersOff() => _dbFilters?.Get(MakerFilterKey) is { Count: > 0 } off
        ? off.ToHashSet(StringComparer.Ordinal) : [];

    /// <summary>The powders to search: those of the manufacturers ticked in the Propellant Database.</summary>
    IReadOnlyList<PowderRow> Searched()
    {
        ShowMakers();
        var off = MakersOff();
        return off.Count == 0 ? _rows : _rows.Where(r => !off.Contains(MakerKey(r))).ToList();
    }

    /// <summary>"Manufacturers searched: 5 of 17 …" while the Propellant Database's filter leaves some out; else empty.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMakersText))] string _makersText = "";
    public bool HasMakersText => MakersText.Length > 0;

    void ShowMakers()
    {
        var off = MakersOff();
        var all = _rows.Select(MakerKey).Distinct().ToList();
        var left = all.Count(m => !off.Contains(m));
        MakersText = left < all.Count ? Strings.Format("Synth_MakersFiltered", left, all.Count) : "";
    }

    void Add()
    {
        if (SelectedFound is { } f && Powders.All(p => !ReferenceEquals(p.Row, f.Row))) Powders.Add(f);
    }

    // ---- via shot development ----

    public SynthRowViewModel P { get; }
    public SynthRowViewModel V { get; }
    public SynthRowViewModel Bt { get; }
    public SynthRowViewModel Blt { get; }
    [ObservableProperty] bool _lvEnabled;
    [ObservableProperty] string _lvMinText = "";
    [ObservableProperty] string _lvMaxText = "";
    [ObservableProperty] bool _zEnabled;
    [ObservableProperty] string _zMinText = "";

    public ObservableCollection<PowderItem> Powders { get; } = new();
    [ObservableProperty] PowderItem? _selectedPowder;
    public IRelayCommand DeleteCommand { get; }
    public IAsyncRelayCommand StartCommand { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StartCaption))] bool _busy;
    [ObservableProperty] string _progressText = "";
    [ObservableProperty] int _discarded;

    /// <summary>GRT toggles the button: "Start synthesis.." and, while running, "Cancel process".</summary>
    public string StartCaption => Strings.Get(Busy ? "Synth_Cancel" : "Synth_Start");

    /// <summary>Stops a running search (the window is closing).</summary>
    public void Cancel() => _cts?.Cancel();

    partial void OnSelectedPowderChanged(PowderItem? value) => DeleteCommand.NotifyCanExecuteChanged();
    partial void OnBusyChanged(bool value) => DeleteCommand.NotifyCanExecuteChanged();

    /// <summary>The rows as the engine takes them (engine units, Lv as a fraction); disabled rows are not set.</summary>
    public SynthTargets Targets() => new(P.Band(), V.Band(), Bt.Band(), Blt.Band(),
        LvEnabled ? Percent(LvMinText) : 0, LvEnabled ? Percent(LvMaxText) : 0, ZEnabled ? Percent(ZMinText) : 0);

    static double Percent(string text) => Number(text) is { } v and > 0 ? v / 100 : 0;

    async Task StartAsync()
    {
        if (Busy) { _cts?.Cancel(); return; }
        if (_shotshell) { await _dialogs.ShowErrorAsync(Strings.Get("Synth_Shotshell")); return; }
        var targets = Targets().Normalized();
        if (!targets.Any) { await _dialogs.ShowErrorAsync(Strings.Get("Synth_NoTarget")); return; }
        var list = Powders.ToList();
        if (list.Count == 0) return;
        if (list.Count > 20 && !await _dialogs.ConfirmAsync(Strings.Format("Synth_Many", list.Count / 20 * 20),
                Strings.Get("Synth_Continue")))
            return;

        using var cts = _cts = new CancellationTokenSource();
        // candidate powders in an artificial load: BNP1 seeds stay in memory (not saved, no recompute of open documents)
        var settings = Bnp1PowderStore.InMemory(SettingsSource?.Invoke() ?? _settings, cts.Token);
        ModelLabel = ResultView.ModelText(settings);
        var filters = CurrentFilters();
        _runTargets = targets;
        SelectedResult = null;
        Results.Clear();
        Discarded = 0;
        Busy = true;
        bool noRoom = false;   // the case has no room for powder: no powder can be searched on this load
        try
        {
            for (int i = 0; i < list.Count; i++)
            {
                cts.Token.ThrowIfCancellationRequested();
                ProgressText = Strings.Format("Synth_Progress", i + 1, list.Count, list[i].Text);
                SynthResult r;
                try
                {
                    var load = PowderSynthesis.WithPropellant(_load, list[i].Row.Get);
                    var trial = LiveTrial(list[i].Text);
                    r = await Task.Run(() => PowderSynthesis.Compute(load, settings, targets, cts.Token, trial), cts.Token);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Discarded++;   // A powder the engine fails on is one more discarded; the search goes on
                    continue;
                }
                if (r.Error == PowderSynthesis.NoCaseVolume) { noRoom = true; break; }   // the same for every powder
                if (r.Error != null || r.Result is not { } res || !ResultView.HasNumbers(res)
                    || !PowderSynthesis.IsValid(PowderSynthesis.Rounded(res, _ps), targets, filters))
                    Discarded++;
                else Insert(Item(list[i], r.ChargeKg, res, targets));
            }
            if (noRoom) Discarded = list.Count - Results.Count;
            ProgressText = noRoom ? Strings.Get("Synth_NoCaseVolume") : Strings.Format("Synth_Finished", Results.Count, Discarded);
        }
        catch (OperationCanceledException)
        {
            ProgressText = Strings.Get("Synth_Cancelled");
        }
        finally
        {
            _cts = null;
            Busy = false;
            if (LiveDiagram) ShowSelected();
        }
    }

    // ---- results diagram ----

    /// <summary>The diagram beside the results list: the selected result, or with Live diagram each charge tried.</summary>
    public SynthChart Chart { get; }

    /// <summary>GRT's "Live diagram" (pref FindPropellantLiveDia): redraw at every charge the search tries.</summary>
    public bool LiveDiagram
    {
        get => _prefs.LiveDiagram;
        set { if (_prefs.LiveDiagram != value) { _prefs.LiveDiagram = value; OnPropertyChanged(); } }
    }

    sealed record Trial(string Name, double Kg, Result R);
    Trial? _pendingTrial;

    /// <summary>The search's per-trial callback (it runs on a worker thread): on the UI thread only the latest trial
    /// is drawn, so a fast search does not queue up redraws. Without a UI (tests) it draws in place.</summary>
    Action<double, Result>? LiveTrial(string name)
    {
        if (!LiveDiagram) return null;
        if (SynchronizationContext.Current is not AvaloniaSynchronizationContext)
            return (kg, r) => Chart.Show(name, kg, r);
        return (kg, r) =>
        {
            if (Interlocked.Exchange(ref _pendingTrial, new Trial(name, kg, r)) != null) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (Interlocked.Exchange(ref _pendingTrial, null) is { } t && Busy) Chart.Show(t.Name, t.Kg, t.R);
            });
        };
    }

    void ShowSelected() => Chart.Show(SelectedResult?.Name, SelectedResult?.ChargeKg ?? 0, SelectedResult?.Result);

    partial void OnSelectedResultChanged(SynthResultItem? value)
    {
        ShowDiagramCommand.NotifyCanExecuteChanged();
        ShowSelected();
    }

    /// <summary>File ▸ Show results-diagram (GRT's viasynth_ShowResultDiagram): the selected result's diagram as a
    /// 1400×1000 PNG in the print folder, opened in the image viewer.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedResult))]
    async Task ShowDiagram()
    {
        if (SelectedResult is not { } item) return;
        var path = Path.Combine(PrintFolder, Datasheet.Safe(item.Name) + " - " + Strings.Get("Synth_DiagramName") + ".png");
        try
        {
            Directory.CreateDirectory(PrintFolder);
            AtomicFile.WriteAllBytes(path, Picture(item, 1400, 1000));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message));
            return;
        }
        if (!Opener(path)) await _dialogs.ShowErrorAsync(Strings.Format("Help_OpenFailed", path));
    }

    bool HasSelectedResult() => SelectedResult != null;

    /// <summary>A result's diagram as PNG, drawn apart from the window's chart.</summary>
    byte[] Picture(SynthResultItem item, int width, int height)
    {
        var chart = new SynthChart(_units, _pMax);
        chart.Show(item.Name, item.ChargeKg, item.Result);
        return ChartPainter.Png(chart, width, height);
    }

    // ---- results ----

    public ObservableCollection<SynthResultItem> Results { get; } = new();
    [ObservableProperty] SynthSort _sortBy;
    [ObservableProperty] SynthResultItem? _selectedResult;

    partial void OnSortByChanged(SynthSort value)
    {
        var sorted = Results.ToList();
        Results.Clear();
        foreach (var r in sorted) Insert(r);
    }

    [RelayCommand]
    void Sort(SynthSort by) => SortBy = by;

    [RelayCommand]
    void DeleteResult()
    {
        if (SelectedResult is { } r) Results.Remove(r);
    }

    /// <summary>Inserts in the chosen order (GRT's rlistAddRow_AutoSort); stable, so equal values keep run order.</summary>
    void Insert(SynthResultItem item)
    {
        if (SortBy == SynthSort.None) { Results.Add(item); return; }
        int i = Results.Count;
        while (i > 0 && Compare(item, Results[i - 1]) < 0) i--;
        Results.Insert(i, item);
    }

    int Compare(SynthResultItem a, SynthResultItem b) => SortBy switch
    {
        SynthSort.PUp => a.Pressure.CompareTo(b.Pressure),
        SynthSort.PDown => b.Pressure.CompareTo(a.Pressure),
        SynthSort.VUp => a.Velocity.CompareTo(b.Velocity),
        SynthSort.VDown => b.Velocity.CompareTo(a.Velocity),
        SynthSort.BtUp => a.Bt.CompareTo(b.Bt),
        SynthSort.BtDown => b.Bt.CompareTo(a.Bt),
        SynthSort.BltUp => a.Blt.CompareTo(b.Blt),
        SynthSort.BltDown => b.Blt.CompareTo(a.Blt),
        _ => 0,
    };

    /// <summary>SynthResultDisplayValues_Create: charge, p, v, BT, BLT, fill, burnt, efficiency, energy; a targeted
    /// value gets ✔ (colored by its deviation) or ✘ (out of tolerance).</summary>
    SynthResultItem Item(PowderItem powder, double kg, Result r, SynthTargets t) =>
        Item(powder.Text, kg, r, PowderSynthesis.Marks(PowderSynthesis.Rounded(r, _ps), t));

    /// <summary>The result's line of values in the current units.</summary>
    SynthResultItem Item(string name, double kg, Result r, SynthMarks marks)
    {
        UnitDef p = _units.Result(Quantity.Pressure), v = _units.Result(Quantity.Velocity), e = _units.Result(Quantity.Energy);
        static string Pct(double f, string what) => (f * 100).ToString("0.0", Inv) + "% (" + what + ")";
        static string Ms(double ms, string what) => ms.ToString("0.0000", Inv) + " ms (" + what + ")";
        var values = new (string Text, SynthMark Mark)[]
        {
            (ResultView.Charge(kg, _units), default),
            (ResultView.Q(r.MaxPressure, p, "0"), marks.P),
            (ResultView.Q(r.MuzzleVelocity, v, "0"), marks.V),
            (Ms(r.MuzzleTime, Strings.Get("Synth_CellBt")), marks.Bt),
            (marks.Blt is { Targeted: false, Out: true } ? Strings.Get("Synth_Invalid") + " (" + Strings.Get("Synth_CellBlt") + ")"
                : Ms(r.BulletLeadTime10Pmax, Strings.Get("Synth_CellBlt")), marks.Blt),
            (Pct(r.LoadRatio, Strings.Get("Synth_CellFill")), marks.Lv),
            (Pct(r.z, Strings.Get("Synth_CellBurnt")), marks.Z),
            (Pct(r.Efficiency, Strings.Get("Synth_CellEff")), default),
            (ResultView.Q(r.MuzzleEnergy, e, "0"), default),
        };
        var cells = values.Select((x, i) =>
        {
            string text = x.Text + (i < values.Length - 1 ? ", " : "");
            int tone = x.Mark.Out ? SynthCell.OutTone : x.Mark.Targeted ? PowderSynthesis.DeviationBand(x.Mark.Deviation) : SynthCell.PlainTone;
            if (x.Mark.Targeted) text = (x.Mark.Out ? "✘" : "✔") + text;
            return new SynthCell(text, i == 0, tone);
        }).ToList();
        var level = ResultView.Level(r, _pMax);
        return new(name, kg, r, marks, cells, level == PressureLevel.OverMax,
            level == PressureLevel.NearMax || marks.AnyOut);
    }

    // ---- configuration file ----

    /// <summary>GRT's result_sortby keys, in <see cref="SynthSort"/> order.</summary>
    static readonly string[] SortKeys = ["", "p_up", "p_down", "v_up", "v_down", "bt_up", "bt_down", "blt_up", "blt_down"];

    /// <summary>The window's settings and shot list as the configuration file keeps them.</summary>
    public PowderSearchConfig ToConfig() => new(Source, Range, Factor, Number(ToleranceText) ?? 0,
        P.Config(), V.Config(), Bt.Config(), Blt.Config(),
        LvEnabled, Number(LvMinText) ?? 0, Number(LvMaxText) ?? 0, ZEnabled, Number(ZMinText) ?? 0,
        CurrentFilters(), SortKeys[(int)SortBy],
        Powders.Select(p => new PowderKey(p.Row.Info.Maker, p.Row.Info.Name, p.Row.Info.LotId)).ToList());

    /// <summary>Fills the window from a configuration. A shot-list powder found in neither database is left out (GRT
    /// skips it silently); a DB powder wins over a user powder of the same name.</summary>
    public void Apply(PowderSearchConfig c)
    {
        (Source, Range, Factor, ToleranceText) = (c.Source, c.Range, c.Factor, c.Tolerance.ToString("0.###", Inv));
        P.Apply(c.P); V.Apply(c.V); Bt.Apply(c.Bt); Blt.Apply(c.Blt);
        (LvEnabled, LvMinText, LvMaxText) = (c.LvEnabled, Text(c.LvMin), Text(c.LvMax));
        (ZEnabled, ZMinText) = (c.ZEnabled, Text(c.ZMin));
        var f = c.Filters;
        bool[] boxes = [f.PMin, f.PMax, f.VMin, f.VMax, f.BtMin, f.BtMax, f.BltMin, f.BltMax, f.LvMin, f.LvMax, f.ZMin, false];
        for (int i = 0; i < Filters.Count; i++) (Filters[i].Min, Filters[i].Max) = (boxes[2 * i], boxes[2 * i + 1]);
        SortBy = Array.IndexOf(SortKeys, c.SortBy) is var s and > 0 ? (SynthSort)s : SynthSort.None;
        Powders.Clear();
        foreach (var key in c.Powders)
            if (_rows.Where(r => r.Info.Maker == key.Maker && r.Info.Name == key.Name && r.Info.LotId == key.LotId)
                    .OrderBy(r => r.User).FirstOrDefault() is { } row)
                Powders.Add(new(row));
    }

    [RelayCommand]
    async Task OpenConfigAsync()
    {
        if (await _dialogs.OpenSearchConfigAsync() is not { } path) return;
        try { Apply(PowderSearchConfig.Parse(await Task.Run(() => BoundedFile.ReadAllText(path)), ToConfig())); }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Synth_ConfigError", path, e.Message));
        }
    }

    [RelayCommand]
    async Task SaveConfigAsync()
    {
        if (await _dialogs.SaveSearchConfigAsync(Path.GetFileNameWithoutExtension(FileName)) is not { } path) return;
        try { AtomicFile.WriteAllText(path, ToConfig().ToXml(), Utf8); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message));
        }
    }

    // ---- results list ----

    internal Func<string, bool> Opener { get; set; } = SystemOpener.Open;
    internal string PrintFolder { get; set; } = Path.Combine(Path.GetTempPath(), "GRTMultiPlatform");

    /// <summary>The results list as GRT's viasynth_ResultsPage builds it: the load, the windows as typed and the
    /// results marked against the last run's targets.</summary>
    public PowderSearchReport Report()
    {
        static SynthTolRow Row(SynthRowViewModel r) => r.Enabled
            ? SynthTolRow.From(r.TargetText, r.MinText, r.MaxText, r.Unit) : SynthTolRow.From("", "", "", r.Unit);
        var tolerances = new[]
        {
            Row(P), Row(V), Row(Bt), Row(Blt),
            LvEnabled ? SynthTolRow.From("", LvMinText, LvMaxText, "%") : SynthTolRow.From("", "", "", "%"),
            ZEnabled ? SynthTolRow.From("", ZMinText, "", "%") : SynthTolRow.From("", "", "", "%"),
        };
        return new(_header, tolerances, Results, _runTargets, _ps, _pMax, _units, BuildInfo.WindowTitle) { Picture = Picture };
    }

    [RelayCommand] Task ShowResultsText() => ShowResults(false);
    [RelayCommand] Task ShowResultsHtml() => ShowResults(true);
    [RelayCommand] Task ExportResultsText() => ExportResults(false);
    [RelayCommand] Task ExportResultsHtml() => ExportResults(true);

    async Task ShowResults(bool html)
    {
        var report = Report();
        var path = Path.Combine(PrintFolder, report.Title + (html ? ".html" : ".txt"));
        try
        {
            Directory.CreateDirectory(PrintFolder);
            AtomicFile.WriteAllText(path, html ? report.ToHtml() : report.ToText(), Utf8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message));
            return;
        }
        if (!Opener(path)) await _dialogs.ShowErrorAsync(Strings.Format("Help_OpenFailed", path));
    }

    async Task ExportResults(bool html)
    {
        var name = Path.GetFileNameWithoutExtension(FileName) + " - " + Strings.Get("Synth_ResultsName");
        if (await _dialogs.SaveResultsAsync(name, html) is not { Length: > 0 } path) return;
        var report = Report();
        try { AtomicFile.WriteAllText(path, html ? report.ToHtml() : report.ToText(), Utf8); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message));
        }
    }

    internal static string Text(double value) => value == 0 ? "" : value.ToString("0.###", Inv);

    internal static double? Number(string text) =>
        FieldViewModel.TryParse(text, out var v) ? v : null;
}
