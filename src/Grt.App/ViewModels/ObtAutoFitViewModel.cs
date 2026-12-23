// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>Where Auto Fit's starting powder came from.</summary>
public enum AutoFitOrigin { Database, UserDb, Load }

/// <summary>One chrono string in the Auto Fit table: the tick box and the numbers in the display units. Sim, gap and
/// predicted peak pressure before the fit (original powder) and after it (fitted powder); "" while not run or when the
/// run failed.</summary>
public sealed partial class AutoFitRow : ObservableObject
{
    readonly Action _changed;

    internal AutoFitRow(int index, string name, string charge, string muzzle, Action changed)
    {
        (Index, Name, Charge, Muzzle, _changed) = (index, name, charge, muzzle, changed);
    }

    public int Index { get; }
    public string Name { get; }
    public string Charge { get; }
    public string Muzzle { get; }
    [ObservableProperty] string _sim = "";
    [ObservableProperty] string _gap = "";
    [ObservableProperty] string _simAfter = "";
    [ObservableProperty] string _gapAfter = "";
    [ObservableProperty] string _peak = "";
    [ObservableProperty] string _peakAfter = "";
    /// <summary>The string is used in the fit (untick strings shot with another lot, barrel or temperature).</summary>
    [ObservableProperty] bool _isTicked;
    /// <summary>The tick box can be changed (step 1 only).</summary>
    [ObservableProperty] bool _canTick = true;

    partial void OnIsTickedChanged(bool value) => _changed();
}

/// <summary>Auto Fit's Kolbe half: <see cref="Load"/> is the load with the original powder in it,
/// <see cref="Start"/> gives that powder's original Kolbe base and Ba (its default, else the seed from Gordon's model;
/// null when there is none).</summary>
public sealed record AutoFitKolbe(XDocument Load, Func<CancellationToken, Bnp1Powder?> Start);

/// <summary>What Use this powder saves: Gordon's fitted powder under its name, and Kolbe's fitted Ba as a User line of
/// <see cref="KolbePowder"/> (the original powder); either can be null when it was not fitted or did not help.</summary>
public sealed record AutoFitAccept(PowderModel? Gordons, string GordonsName, Bnp1Entry? Kolbe, PowderName KolbePowder);

/// <summary>Extras ▸ Optimal Barrel Time ▸ Auto Fit, a guided three-step window: 1. the chrono
/// strings against the original powder, the straight part ticked for the user, who can change the ticks; 2. the fit,
/// with Stop; 3. the strings against the fitted powder, a plain verdict and what changed. Nothing is used until the
/// user presses Use this powder. It fits Gordon's model, Kolbe's model or both (tick boxes, both
/// ticked at first): Gordon's fit is saved as "Name (fitted date)" in the user's own database and put in the load;
/// Kolbe's Ba as the User line "Auto Fit date" of the original powder in Kolbe's powders list, and in the load.
/// The table, chart and verdict show one model at a time (the load's model at first).
/// Speeds are muzzle velocities, worked back from the chronograph with the OBT window's distance and BC.</summary>
public sealed partial class ObtAutoFitViewModel : ObservableObject
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>One model's runs: before (the original powder), the fit and after.</summary>
    sealed class Run
    {
        public AutoFitCheck? Before, After;
        public PowderModel? Fitted;
        public Bnp1Powder? Start, FittedKolbe;
        public string Verdict = "", Pressure = "";
        public bool Good, CanUse;
        public AutoFitCaution? Caution;
        public IReadOnlyList<string> Changes = [];
        public void Clear()
        {
            After = null; Fitted = null; FittedKolbe = null; Verdict = Pressure = ""; Good = CanUse = false; Caution = null;
            Changes = [];
        }
    }

    readonly XDocument _load;
    readonly PowderModel _original;
    readonly IReadOnlyList<AutoFitString> _strings;
    readonly Func<Settings> _settings;
    readonly Func<AutoFitAccept, Task<bool>> _accept;
    readonly AutoFitKolbe? _kolbe;
    readonly UnitDef _vel, _mass, _pres;
    readonly Func<DateTime> _today;
    readonly Run _gordons = new(), _kolbes = new();
    CancellationTokenSource _cts = new();
    HashSet<int> _fittedTicks = [];
    bool _closing;

    /// <param name="load">A copy of the load with its Measurements tabs.</param>
    /// <param name="original">The powder the fit starts from (always the original, not a tuned copy).</param>
    /// <param name="strings">The chrono strings, from <see cref="ObtAutoFit.Strings"/>.</param>
    /// <param name="accept">Saves what was fitted and puts it in the load; false when it could not.</param>
    /// <param name="kolbe">Kolbe's half; null: only Gordon's model can be fitted.</param>
    public ObtAutoFitViewModel(XDocument load, PowderModel original, AutoFitOrigin origin, IReadOnlyList<AutoFitString> strings,
        Func<Settings> settings, UnitSet units, Func<AutoFitAccept, Task<bool>> accept, AutoFitKolbe? kolbe = null,
        Func<DateTime>? today = null)
    {
        (_load, _original, _strings, _settings, _accept, _kolbe) = (load, original, strings, settings, accept, kolbe);
        _today = today ?? (() => DateTime.Today);
        _vel = units.Result(Quantity.Velocity);
        _mass = units["charge", Quantity.Mass];
        _pres = units.Result(Quantity.Pressure);
        var powder = original.Key.ToString();
        OriginText = origin switch
        {
            AutoFitOrigin.Database => Strings.Format("AutoFit_FromDb", powder),
            AutoFitOrigin.UserDb => Strings.Format("AutoFit_FromUser", powder),
            _ => Strings.Format("AutoFit_FromLoad", powder),
        };
        Rows = strings.Select((s, i) => new AutoFitRow(i, s.Name, ResultView.ChargeNumber(s.ChargeKg, _mass), Speed(s.MuzzleMs),
            OnTicksChanged)).ToList();
        _showKolbe = kolbe != null && settings().Model == InteriorModel.Bnp1;
        FitCommand = new AsyncRelayCommand(FitAsync, () => Step == 1 && !Checking && Ticked.Count >= ObtAutoFit.MinStrings
            && (FitGordons || FitKolbe && KolbeAvailable));
        Ready = CheckBeforeAsync();
    }

    public IReadOnlyList<AutoFitRow> Rows { get; }
    public string ChargeHeader => Strings.Format("AutoFit_ChargeHeader", _mass.Label);
    public string MuzzleHeader => Strings.Format("AutoFit_MuzzleHeader", _vel.Label);
    public string SimHeader => Strings.Format("AutoFit_SimHeader", _vel.Label);
    public string SimAfterHeader => Strings.Format("AutoFit_SimAfterHeader", _vel.Label);
    public string PeakHeader => Strings.Format("AutoFit_PeakHeader", _pres.Label);
    public string PeakAfterHeader => Strings.Format("AutoFit_PeakAfterHeader", _pres.Label);
    public string ChargeUnit => _mass.Label;
    public string VelocityUnit => _vel.Label;
    public string OriginText { get; }

    /// <summary>Done when the original powder's runs of every string are in (step 1 ready).</summary>
    public Task Ready { get; }

    /// <summary>1: choose the strings; 2: fitting; 3: check the result.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsPick), nameof(IsFitting), nameof(IsResult), nameof(StepTitle), nameof(StepHelp),
        nameof(CanShowBoth))]
    int _step = 1;
    /// <summary>"Step 1 of 3: …" and what to do on it, so a user who is not a ballistics expert is walked through.</summary>
    public string StepTitle => Strings.Get($"AutoFit_Step{Step}");
    public string StepHelp => Strings.Get($"AutoFit_Help{Step}");
    public bool IsPick => Step == 1;
    public bool IsFitting => Step == 2;
    public bool IsResult => Step == 3;

    /// <summary>Fit Gordon's model (ticked at first).</summary>
    [ObservableProperty] bool _fitGordons = true;
    /// <summary>Fit Kolbe's model (ticked at first; off when the powder has no Kolbe Ba to start from).</summary>
    [ObservableProperty] bool _fitKolbe = true;
    /// <summary>The powder has a Kolbe Ba to start from (the store is there and the seed worked).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanShowBoth))] bool _kolbeAvailable;
    /// <summary>Why Kolbe's model can't be fitted, when it can't.</summary>
    [ObservableProperty] string _kolbeNote = "";

    /// <summary>The table, chart and verdict show Kolbe's model (else Gordon's).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowGordons))] bool _showKolbe;
    public bool ShowGordons { get => !ShowKolbe; set => ShowKolbe = !value; }
    /// <summary>Both models can be shown: step 1 with a Kolbe Ba, step 3 when both were fitted.</summary>
    public bool CanShowBoth => KolbeAvailable && (Step != 3 || _gordons.After != null && _kolbes.After != null);

    /// <summary>The original powder's runs are still going.</summary>
    [ObservableProperty] bool _checking = true;
    [ObservableProperty] IReadOnlyList<ChronoVsSimPoint> _points = [];
    /// <summary>Step 1: what the tool ticked and why.</summary>
    [ObservableProperty] string _suggestionText = "";
    /// <summary>Step 1: the ticked strings' gaps, or what is missing.</summary>
    [ObservableProperty] string _pickText = "";
    /// <summary>Step 1: shown in red (too few ticked, not one straight line, no model ticked, the fit stopped).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasWarning))] string _warning = "";
    public bool HasWarning => Warning.Length > 0;
    [ObservableProperty] double _progress;
    [ObservableProperty] string _progressText = "";
    /// <summary>Step 3: the shown model's verdict and what changed; the checked range and what Use saves.</summary>
    [ObservableProperty] string _verdict = "";
    [ObservableProperty] bool _verdictGood;
    /// <summary>Step 3: speed and peak pressure before and after the fit at the top ticked charge.</summary>
    [ObservableProperty] string _pressureText = "";
    /// <summary>Step 3: the shown model's fit tripped the safety guard (<see cref="ObtAutoFit.Caution(PowderModel, PowderModel, AutoFitCheck, AutoFitCheck, IReadOnlySet{int})"/>).</summary>
    [ObservableProperty] bool _cautioned;
    [ObservableProperty] string _rangeText = "";
    [ObservableProperty] IReadOnlyList<string> _changes = [];
    [ObservableProperty] string _saveText = "";
    [ObservableProperty] bool _canUse;

    /// <summary>Gordon's fitted powder, once the user pressed Use this powder and it was saved.</summary>
    public PowderModel? Used { get; internal set; }
    /// <summary>Kolbe's fitted base and Ba, once saved.</summary>
    public Bnp1Powder? UsedKolbe { get; private set; }

    /// <summary>The window should close (Use this powder done, Don't use, Cancel).</summary>
    public event EventHandler? CloseRequested;

    public IAsyncRelayCommand FitCommand { get; }

    HashSet<int> Ticked => Rows.Where(r => r.IsTicked).Select(r => r.Index).ToHashSet();
    Run Shown => ShowKolbe ? _kolbes : _gordons;

    async Task CheckBeforeAsync()
    {
        var settings = _settings();
        var ct = _cts.Token;
        try
        {
            (_gordons.Before, _kolbes.Start, _kolbes.Before) = await Task.Run(() =>
            {
                var g = ObtAutoFit.Check(_original, _load, _strings, AllTicked(), ObtAutoFit.Gordons(settings), ct);
                Bnp1Powder? start = null;
                AutoFitCheck? k = null;
                if (_kolbe != null)
                {
                    try { start = _kolbe.Start(ct); }
                    catch (Exception e) when (e is not OperationCanceledException) { start = null; }
                    if (start != null) k = ObtAutoFit.CheckKolbe(start, _kolbe.Load, _strings, AllTicked(), settings, ct);
                }
                return (g, start, k);
            }, ct);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e)
        {
            Warning = Strings.Format("AutoFit_Failed", e.Message);
            Checking = false;
            return;
        }
        KolbeAvailable = _kolbes.Before != null;
        if (!KolbeAvailable)
        {
            FitKolbe = false;
            ShowKolbe = false;
            KolbeNote = Strings.Get("AutoFit_NoKolbe");
        }
        var suggested = ObtAutoFit.SuggestRange(Shown.Before!.Points);
        foreach (var r in Rows) r.IsTicked = suggested.Contains(r.Index);
        if (suggested.Count > 0)
        {
            var kg = suggested.Select(i => _strings[i].ChargeKg).ToList();
            SuggestionText = Strings.Format("AutoFit_Suggested", suggested.Count, ResultView.ChargeNumber(kg.Min(), _mass),
                ResultView.ChargeNumber(kg.Max(), _mass), _mass.Label);
        }
        Checking = false;
        ShowRuns();
        OnTicksChanged();
    }

    HashSet<int> AllTicked() => Enumerable.Range(0, _strings.Count).ToHashSet();

    partial void OnCheckingChanged(bool value) => FitCommand.NotifyCanExecuteChanged();
    partial void OnFitGordonsChanged(bool value) => OnTicksChanged();
    partial void OnFitKolbeChanged(bool value) => OnTicksChanged();
    partial void OnShowKolbeChanged(bool value)
    {
        ShowRuns();
        OnTicksChanged();
    }

    partial void OnStepChanged(int value)
    {
        foreach (var r in Rows) r.CanTick = value == 1;
        FitCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The shown model's runs into the table, the chart and (step 3) the verdict.</summary>
    void ShowRuns()
    {
        var run = Shown;
        if (run.Before == null) return;
        for (int i = 0; i < Rows.Count; i++)
        {
            var p = run.Before.Points[i];
            Rows[i].Sim = p.SimMs is { } s ? Speed(s) : "";
            Rows[i].Gap = Gap(p.GapMs);
            Rows[i].Peak = Pressure(p);
            var a = run.After?.Points[i];
            Rows[i].SimAfter = a?.SimMs is { } sa ? Speed(sa) : "";
            Rows[i].GapAfter = Gap(a?.GapMs);
            Rows[i].PeakAfter = Pressure(a);
        }
        Points = PointsOf((run.After ?? run.Before).Points);
        Verdict = run.Verdict;
        VerdictGood = run.Good;
        PressureText = run.Pressure;
        Cautioned = run.Caution?.Any == true;
        Changes = run.Changes;
    }

    /// <summary>A tick changed: the step 1 stats again from the runs already made (no new run).</summary>
    void OnTicksChanged()
    {
        FitCommand.NotifyCanExecuteChanged();
        if (Shown.Before is not { } before || Step != 1) return;
        var ticked = Ticked;
        var s = ObtAutoFit.Stats(before.Points, ticked);
        Warning = !FitGordons && !(FitKolbe && KolbeAvailable) ? Strings.Get("AutoFit_NeedModel")
            : s.Used < ObtAutoFit.MinStrings ? Strings.Get("AutoFit_NeedTwo")
            : !s.Straight ? Strings.Get("AutoFit_NotStraight") : "";
        PickText = s.Used > 0
            ? Strings.Format("AutoFit_Ticked", s.Used, Gap(s.AverageGapMs), _vel.Label, Gap(s.LargestGapMs), Speed(s.ToleranceMs))
            : "";
    }

    async Task FitAsync()
    {
        var settings = _settings();
        var ticked = Ticked;
        bool gordons = FitGordons, kolbe = FitKolbe && KolbeAvailable && _kolbe != null;
        Warning = "";
        Progress = 0;
        ProgressText = "";
        _gordons.Clear();
        _kolbes.Clear();
        Step = 2;
        _cts = new();
        var ct = _cts.Token;
        int parts = (gordons ? 1 : 0) + (kolbe ? 1 : 0), part = 0;
        IProgress<FitProgress> Reporter(string model, int at) => new Progress<FitProgress>(p =>
        {
            Progress = ((p.MaxRuns > 0 ? (double)p.Runs / p.MaxRuns : 0) + at) / parts;
            ProgressText = Strings.Format("AutoFit_ProgressModel", model, p.Runs, p.MaxRuns);
        });
        bool stopped = false;
        try
        {
            if (gordons)
            {
                var progress = Reporter(Strings.Get("AutoFit_ModelGordons"), part++);
                var (fit, after) = await Task.Run(() =>
                {
                    var f = ObtAutoFit.Fit(_original, _load, _strings, ticked, settings, progress, ct);
                    ct.ThrowIfCancellationRequested();
                    return (f, f.Aborted ? null : ObtAutoFit.Check(f.Model, _load, _strings, ticked, ObtAutoFit.Gordons(settings), ct));
                }, ct);
                stopped = fit.Aborted;
                if (!stopped) (_gordons.Fitted, _gordons.After) = (fit.Model, after);
            }
            if (kolbe && !stopped)
            {
                var progress = Reporter(Strings.Get("AutoFit_ModelKolbe"), part++);
                var start = _kolbes.Start!;
                var (fit, after) = await Task.Run(() =>
                {
                    var f = ObtAutoFit.FitKolbe(start, _kolbe!.Load, _strings, ticked, settings, progress, ct);
                    ct.ThrowIfCancellationRequested();
                    return (f, f.Aborted || f.Runs == 0 ? null
                        : ObtAutoFit.CheckKolbe(start with { Ba = f.Ba, Seeded = false }, _kolbe.Load, _strings, ticked, settings, ct));
                }, ct);
                stopped = after == null;
                if (!stopped) (_kolbes.FittedKolbe, _kolbes.After) = (start with { Ba = fit.Ba, Seeded = false }, after);
            }
        }
        catch (OperationCanceledException) { stopped = true; }
        catch (Exception e)
        {
            if (_closing) return;
            Step = 1;
            ShowRuns();
            Warning = Strings.Format("AutoFit_Failed", e.Message);
            return;
        }
        if (_closing) return;
        if (stopped)
        {
            _gordons.Clear();
            _kolbes.Clear();
            Step = 1;
            ShowRuns();
            Warning = Strings.Get("AutoFit_Stopped");
            return;
        }
        ShowResult(ticked);
    }

    void ShowResult(HashSet<int> ticked)
    {
        _fittedTicks = ticked;
        if (_gordons is { After: { } ga, Before: { } gb, Fitted: { } gm })
            _gordons.Caution = ObtAutoFit.Caution(_original, gm, gb, ga, ticked);
        if (_kolbes is { After: { } ka, Before: { } kb })
            _kolbes.Caution = ObtAutoFit.Caution(kb, ka, ticked, []);   // Ba alone: nothing to trade it against
        Judge(_gordons, ticked);
        Judge(_kolbes, ticked);
        _gordons.Changes = _gordons.Fitted is { } m ? ObtAutoFit.Changes(_original, m)
            .Select(c => Strings.Format("AutoFit_Change", c.Name, Value(c.Before), Value(c.After), Percent(c.Before, c.After)))
            .ToList() : [];
        _kolbes.Changes = _kolbes.FittedKolbe is { } k
            ? [Strings.Format("AutoFit_Change", "Ba", Bnp1PowderViewModel.Show(_kolbes.Start!.Ba), Bnp1PowderViewModel.Show(k.Ba),
                Percent(_kolbes.Start.Ba, k.Ba))]
            : [];
        var kg = ticked.Select(i => _strings[i].ChargeKg).ToList();
        RangeText = Strings.Format("AutoFit_Range", ResultView.ChargeNumber(kg.Min(), _mass), ResultView.ChargeNumber(kg.Max(), _mass), _mass.Label);
        var save = new List<string>();
        if (_gordons.After != null)
            save.Add(_gordons.CanUse ? Strings.Format("AutoFit_SaveAs", SaveName) : Strings.Get("AutoFit_NotSavedGordons"));
        if (_kolbes.After != null)
            save.Add(_kolbes.CanUse ? Strings.Format("AutoFit_SaveAsKolbe", KolbeSaveName, _original.Key.ToString())
                : Strings.Get("AutoFit_NotSavedKolbe"));
        SaveText = string.Join("\n", save);
        CanUse = _gordons.CanUse || _kolbes.CanUse;
        if (_gordons.After == null) ShowKolbe = true;
        else if (_kolbes.After == null) ShowKolbe = false;
        Step = 3;
        ShowRuns();
    }

    /// <summary>The verdict of one fitted model: close, better or worse than the original; a fit that would be close or
    /// better but tripped the safety guard gets the caution instead (Use stays, the user decides), never "Good fit".</summary>
    void Judge(Run run, HashSet<int> ticked)
    {
        if (run.After is not { } after || run.Before is null) return;
        var before = ObtAutoFit.Stats(run.Before.Points, ticked);
        double was = Math.Abs(before.LargestGapMs ?? double.PositiveInfinity), now = Math.Abs(after.LargestGapMs ?? double.PositiveInfinity);
        run.Pressure = TopPressure(run.Caution);
        if (run.Caution is { Any: true } caution && (after.Close || now < was))
        {
            var lines = new List<string> { Strings.Format("AutoFit_Caution", Gap(after.LargestGapMs), _vel.Label, Gap(before.LargestGapMs)) };
            if (caution.MovedFar)
                lines.Add(Strings.Format("AutoFit_CautionMoved",
                    string.Join(", ", caution.FarMoves.Select(m => $"{m.Name} {Percent(m.Before, m.After)}"))));
            if (caution.PressureFellAsSpeedRose)
                lines.Add(Strings.Format("AutoFit_CautionPressure", TopNumbers(caution)));
            run.Verdict = string.Join("\n", lines);
            (run.Good, run.CanUse) = (false, true);
        }
        else if (after.Close)
        {
            run.Verdict = Strings.Format("AutoFit_Close", Speed(after.ToleranceMs), _vel.Label, Gap(before.LargestGapMs));
            (run.Good, run.CanUse) = (true, true);
        }
        else if (now < was)
        {
            run.Verdict = Strings.Format("AutoFit_Better", Gap(after.LargestGapMs), _vel.Label, Gap(before.LargestGapMs), Speed(after.ToleranceMs));
            (run.Good, run.CanUse) = (false, true);
        }
        else
        {
            run.Verdict = Strings.Format("AutoFit_Worse", Gap(after.LargestGapMs), _vel.Label, Gap(before.LargestGapMs));
            (run.Good, run.CanUse) = (false, false);
        }
    }

    /// <summary>"Name (fitted yyyy-MM-dd)".</summary>
    public string SaveName => ObtAutoFit.FittedName(_original.Key.Name, _today());

    /// <summary>The Kolbe line's name: "Auto Fit yyyy-MM-dd".</summary>
    public string KolbeSaveName => ObtAutoFit.KolbeLineName(_today());

    [RelayCommand]
    void Stop() => _cts.Cancel();

    /// <summary>Step 3 ▸ Back: the strings again with the original powder, to change the ticks and fit again.</summary>
    [RelayCommand]
    void Back()
    {
        if (Shown.Before == null) return;
        _gordons.Clear();
        _kolbes.Clear();
        Step = 1;
        ShowRuns();
        OnTicksChanged();
    }

    /// <summary>Use this powder: what was fitted and helped is saved and put in the load; the window closes.</summary>
    [RelayCommand]
    async Task Use()
    {
        if (!CanUse) return;
        var gordons = _gordons.CanUse ? _gordons.Fitted : null;
        Bnp1Entry? kolbe = null;
        if (_kolbes.CanUse && _kolbes.FittedKolbe is { } k)
        {
            var settings = _settings();
            kolbe = new Bnp1Entry(k.Base, k.Ba, "fitted", Strings.Get("AutoFit_Title"), DateTime.UtcNow)
            {
                Name = KolbeSaveName,
                Covolume = settings.Bnp1Covolume,
                HeatLoss = settings.Bnp1HeatLoss,
            };
        }
        if (!await _accept(new AutoFitAccept(gordons, SaveName, kolbe, _original.Key))) return;
        Used = gordons;
        UsedKolbe = kolbe is null ? null : _kolbes.FittedKolbe;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Don't use / Cancel: nothing is changed.</summary>
    [RelayCommand]
    void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>The window is closing: a running check or fit stops.</summary>
    public void Cancel()
    {
        _closing = true;
        _cts.Cancel();
    }

    /// <summary>"At the top ticked charge …: speed a → b, peak pressure c → d", or "" when it didn't run both times.</summary>
    string TopPressure(AutoFitCaution? c) =>
        c is { TopBefore.SimBar: not null, TopAfter.SimBar: not null } ? Strings.Format("AutoFit_TopPressure", TopNumbers(c)) : "";

    /// <summary>The charge and its unit, speed before → after and unit, pressure before → after and unit ({0}–{7}).</summary>
    object[] TopNumbers(AutoFitCaution c) =>
    [
        ResultView.ChargeNumber(c.TopBefore!.String.ChargeKg, _mass), _mass.Label,
        Speed(c.TopBefore.SimMs!.Value), Speed(c.TopAfter!.SimMs!.Value), _vel.Label,
        Pressure(c.TopBefore), Pressure(c.TopAfter), _pres.Label,
    ];

    /// <summary>The point's predicted peak pressure in the user's pressure unit; "" when the run failed.</summary>
    string Pressure(AutoFitPoint? p) =>
        p?.SimBar is { } bar ? _pres.FromBase(bar).ToString("0", Inv) : "";   // as the results show pressures

    IReadOnlyList<ChronoVsSimPoint> PointsOf(IReadOnlyList<AutoFitPoint> points) => points
        .Select(p => new ChronoVsSimPoint(p.String.Name, _mass.FromBase(p.String.ChargeKg), _vel.FromBase(p.String.MuzzleMs),
            p.SimMs is { } s ? _vel.FromBase(s) : null)).ToList();

    string Speed(double ms) => Math.Round(_vel.FromBase(ms), 1).ToString("0.0", Inv);

    string Gap(double? ms)
    {
        if (ms is not { } v) return "";
        var x = Math.Round(_vel.FromBase(v), 1);
        if (x == 0) x = 0;   // no "-0.0"
        return (x > 0 ? "+" : "") + x.ToString("0.0", Inv);
    }

    static string Value(double v) => v.ToString("0.#####", Inv);

    static string Percent(double before, double after) =>
        before != 0 ? ((after - before) / Math.Abs(before) * 100).ToString("+0.0;-0.0;0.0", Inv) + " %" : "-";
}
