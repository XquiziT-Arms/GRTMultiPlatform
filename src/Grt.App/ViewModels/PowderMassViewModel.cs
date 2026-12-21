// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>One target of the powder mass assistant, typed in a display unit.</summary>
public sealed partial class ChargeTargetRow : ObservableObject
{
    readonly Func<UnitDef?> _unit;
    readonly double _scale;          // display → engine when there is no UnitDef (% → fraction, ms → ms)
    readonly string _format;
    readonly double? _current;       // engine value of the load's last result
    readonly Action _changed;
    string _text = "";

    public ChargeTargetRow(ChargeLimit limit, string label, Func<UnitDef?> unit, string fixedUnit, double scale,
        string format, double? current, Action changed)
    {
        Limit = limit;
        Label = label;
        _unit = unit;
        Unit = unit()?.Label ?? fixedUnit;
        _scale = scale;
        _format = format;
        _current = current;
        _changed = changed;
        ClearCommand = new RelayCommand(() => Text = "");
        TakeCurrentCommand = new RelayCommand(() => { if (_current is { } c) SetEngine(c); });
    }

    public ChargeLimit Limit { get; }
    public string Label { get; }
    public string Unit { get; }
    public bool HasSlider => Limit == ChargeLimit.LoadRatio;
    public IRelayCommand ClearCommand { get; }
    public IRelayCommand TakeCurrentCommand { get; }
    [ObservableProperty] bool _isReached;
    [ObservableProperty] bool _isInvalid;

    public string Text
    {
        get => _text;
        set
        {
            if (!SetProperty(ref _text, value)) return;
            IsInvalid = value.Trim().Length > 0 && !FieldViewModel.TryParse(value, out _);
            OnPropertyChanged(nameof(SliderValue));
            _changed();
        }
    }

    /// <summary>The target in engine units; null when the box is empty, invalid or not positive (GRT: 0 = no target).</summary>
    public double? EngineValue =>
        FieldViewModel.TryParse(_text, out double v) && v > 0 ? _unit() is { } u ? u.ToBase(v) : v * _scale : null;

    /// <summary>Load ratio slider, 0–150 %. Only a drag writes the box: the slider pushing back its own clamped
    /// value (a typed 200 %, or the hidden slider on the other rows) must not rewrite what was typed.</summary>
    public double SliderValue
    {
        get => HasSlider && EngineValue is { } e ? Math.Clamp(e / _scale, 0, 150) : 0;
        set
        {
            if (!HasSlider || Math.Abs(value - SliderValue) < 1e-9) return;
            Text = Math.Round(value, 1).ToString("0.0", CultureInfo.InvariantCulture);
        }
    }

    public void SetEngine(double engine) =>
        Text = (_unit() is { } u ? u.FromBase(engine) : engine / _scale).ToString(_format, CultureInfo.InvariantCulture);
}

/// <summary>GRT's "Assist - Propellant Mass".</summary>
public sealed partial class PowderMassViewModel : ObservableObject
{
    readonly FieldViewModel _mc;
    readonly LoadDocument _doc;
    readonly Settings _settings;
    /// <summary>Set by <see cref="DocumentViewModel"/>: the workspace's current settings, read when a search starts.</summary>
    public Func<Settings>? SettingsSource { get; init; }
    /// <summary>Which model made the shown numbers: "" for GRT, "BNP1 model" for BNP1 mode.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasModelLabel))] string _modelLabel = "";
    public bool HasModelLabel => ModelLabel.Length > 0;
    readonly double _pmax;   // bar, the caliber's allowed maximum

    public PowderMassViewModel(FieldViewModel mc, LoadDocument doc, Settings settings, ComputeOutcome? outcome)
    {
        _mc = mc;
        _doc = doc;
        _settings = settings;
        _pmax = outcome?.MaxAllowedPressure ?? 0;
        ModelLabel = ResultView.ModelText(outcome?.Main.ModelLabel ?? "");
        var r = outcome is { } o && ResultView.HasNumbers(o.Main) ? o.Main : null;
        UnitDef? U(Quantity q) => mc.Units[q];
        LoadRatio = Row(ChargeLimit.LoadRatio, "Assist_Mc_LoadRatio", () => null, "%", 0.01, "0.000", r?.LoadRatio);
        MaxPressure = Row(ChargeLimit.MaxPressure, "Assist_Mc_MaxPressure", () => U(Quantity.Pressure), "", 1, "0", r?.MaxPressure);
        MuzzleVelocity = Row(ChargeLimit.MuzzleVelocity, "Assist_Mc_MuzzleVelocity", () => U(Quantity.Velocity), "", 1, "0.0", r?.MuzzleVelocity);
        BarrelTime = Row(ChargeLimit.BarrelTime, "Assist_Mc_BarrelTime", () => null, "ms", 1, "0.0000", r?.MuzzleTime);
        BulletLeadTime = Row(ChargeLimit.BulletLeadTime, "Assist_Mc_BulletLeadTime", () => null, "ms", 1, "0.0000", r?.BulletLeadTime10Pmax);
        Rows = [LoadRatio, MaxPressure, MuzzleVelocity, BarrelTime, BulletLeadTime];
        PmaxMinus15Command = new RelayCommand(() => MaxPressure.SetEngine(_pmax * 0.85), () => _pmax > 0);
        PmaxMinus25Command = new RelayCommand(() => MaxPressure.SetEngine(_pmax * 0.75), () => _pmax > 0);
        CalculateCommand = new AsyncRelayCommand(CalculateAsync, CanCalculate);
    }

    ChargeTargetRow Row(ChargeLimit l, string key, Func<UnitDef?> unit, string fixedUnit, double scale, string format, double? current) =>
        new(l, Strings.Get(key), unit, fixedUnit, scale, format, current, OnTargetChanged);

    public ChargeTargetRow LoadRatio { get; }
    public ChargeTargetRow MaxPressure { get; }
    public ChargeTargetRow MuzzleVelocity { get; }
    public ChargeTargetRow BarrelTime { get; }
    public ChargeTargetRow BulletLeadTime { get; }
    public IReadOnlyList<ChargeTargetRow> Rows { get; }
    public IRelayCommand PmaxMinus15Command { get; }
    public IRelayCommand PmaxMinus25Command { get; }
    public IAsyncRelayCommand CalculateCommand { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasResult))] double? _chargeKg;
    [ObservableProperty] string? _resultText;
    [ObservableProperty] string? _error;
    public bool HasResult => ChargeKg != null;

    ChargeTargets Targets() => new(LoadRatio.EngineValue, MaxPressure.EngineValue, MuzzleVelocity.EngineValue,
        BarrelTime.EngineValue, BulletLeadTime.EngineValue);

    bool CanCalculate() => Rows.All(r => !r.IsInvalid) && Targets().Any;

    void OnTargetChanged()
    {
        ClearResult();
        CalculateCommand.NotifyCanExecuteChanged();
    }

    void ClearResult()
    {
        ChargeKg = null;
        ResultText = null;
        Error = null;
        foreach (var r in Rows) r.IsReached = false;
    }

    async Task CalculateAsync(CancellationToken ct)
    {
        ClearResult();
        var targets = Targets();
        ChargeSearchResult found;
        try
        {
            var xml = _doc.Snapshot();
            var settings = SettingsSource?.Invoke() ?? _settings;
            ModelLabel = ResultView.ModelText(settings);   // refined from the result below (seeded Ba)
            found = await Task.Run(() => ChargeSearch.Find(xml, settings, targets, ct));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Error = Strings.Format("Compute_Failed", e.Message);   // Shown as OBT shows it, never a crash
            return;
        }
        if (found.Result is { } fr) ModelLabel = ResultView.ModelText(fr.ModelLabel);
        if (found.Failed) { Error = Strings.Get("Assist_Mc_" + found.Failure); return; }
        ChargeKg = found.ChargeKg;
        ResultText = ResultView.Charge(found.ChargeKg, _mc.DisplayUnit!);
        var hit = ChargeSearch.Reached(targets, found.Result!);
        foreach (var r in Rows) r.IsReached = hit.Contains(r.Limit);
    }

    /// <summary>Writes the result into mc. False (window stays open, Error set) when there is no result or the
    /// document refused the write.</summary>
    public bool Apply()
    {
        if (ChargeKg is not { } kg) return false;
        _mc.SetBase(kg);
        if (!_mc.IsInvalid) return true;
        Error = _mc.Problem;
        return false;
    }
}
