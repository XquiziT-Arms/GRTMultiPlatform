// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Fields;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>GRT's "Propellant Temperature Coefficients" (AssistPtWin).
/// Temperatures in the powder temperature's unit, velocities in the result unit, fixed when the window opens. Normal is fixed at
/// 21 °C. Calculate fits tcc/tch (TempCoeffSearch); OK writes the two result boxes into the load.</summary>
public sealed partial class PtViewModel : ObservableObject
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly string[] Derived = [nameof(CalcHint), nameof(ColdTempValid), nameof(HotTempValid), nameof(ColdVValid),
        nameof(NormalVValid), nameof(HotVValid)];

    readonly FieldViewModel _tcc, _tch;
    readonly LoadDocument _doc;
    readonly Settings _settings;
    /// <summary>Set by <see cref="DocumentViewModel"/>: the workspace's current settings, read when a fit starts.</summary>
    public Func<Settings>? SettingsSource { get; init; }
    /// <summary>Which model made the fitted values: "" for GRT, "BNP1 model" for BNP1 mode.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasModelLabel))] string _modelLabel = "";
    public bool HasModelLabel => ModelLabel.Length > 0;
    readonly bool _hasResult;
    readonly UnitDef _temp, _vel;
    int _inputs;   // bumped on every input edit; a fit started before an edit is dropped

    public PtViewModel(FieldViewModel tcc, FieldViewModel tch, LoadDocument doc, Settings settings, ComputeOutcome? outcome)
    {
        (_tcc, _tch, _doc, _settings) = (tcc, tch, doc, settings);
        ModelLabel = ResultView.ModelText(settings);
        _hasResult = outcome is { } o && ResultView.HasNumbers(o.Main) && o.Main.MuzzleVelocity > 0;
        _temp = tcc.Units["pt", Quantity.Temperature];
        _vel = tcc.Units.Result(Quantity.Velocity);   // As the results, a ruler click included
        TempUnit = FileUnits.Pretty(_temp.Symbol);
        VelocityUnit = FileUnits.Pretty(_vel.Symbol);
        _coldTempText = ShowTemp(-20);
        _hotTempText = ShowTemp(60);
        NormalTempText = ShowTemp(TempCoeffSearch.Reference);
        CalculateCommand = new AsyncRelayCommand(CalculateAsync, CanCalculate);
    }

    public string TempUnit { get; }
    public string VelocityUnit { get; }
    public string NormalTempText { get; }
    public IAsyncRelayCommand CalculateCommand { get; }

    [ObservableProperty] string _coldTempText;
    [ObservableProperty] string _hotTempText;
    [ObservableProperty] string _coldVText = "";
    [ObservableProperty] string _normalVText = "";
    [ObservableProperty] string _hotVText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TccValid), nameof(CanApply))] string _tccText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TchValid), nameof(CanApply))] string _tchText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanApply))] string? _error;

    partial void OnColdTempTextChanged(string value) => InputChanged();
    partial void OnHotTempTextChanged(string value) => InputChanged();
    partial void OnColdVTextChanged(string value) => InputChanged();
    partial void OnNormalVTextChanged(string value) => InputChanged();
    partial void OnHotVTextChanged(string value) => InputChanged();

    /// <summary>GRT's ValueReset: any input edit clears the results.</summary>
    void InputChanged()
    {
        _inputs++;
        TccText = "";
        TchText = "";
        Error = null;
        foreach (var name in Derived) OnPropertyChanged(name);
        CalculateCommand.NotifyCanExecuteChanged();
    }

    static double? Num(string text) => FieldViewModel.TryParse(text, out double v) ? v : null;

    /// <summary>Whole degrees, as GRT rounds them (21 °C is 69.8 °F, shown 70).</summary>
    string ShowTemp(double c) => _temp.FromBase(c).ToString("0", Inv);

    /// <summary>A box's temperature in °C, rounded to whole degrees as GRT's ButtonsEnable does.</summary>
    double? Celsius(string text) => Num(text) is { } v ? Math.Round(_temp.ToBase(v), MidpointRounding.AwayFromZero) : null;
    double? Exact(string text) => Num(text) is { } v ? _temp.ToBase(v) : null;
    /// <summary>A box's velocity in m/s when it is in GRT's 0 < v ≤ 2999.</summary>
    double? Speed(string text) => Num(text) is { } v && _vel.ToBase(v) is var ms && ms > 0 && ms <= 2999 ? ms : null;

    public bool ColdTempValid => Celsius(ColdTempText) is < 21;
    public bool HotTempValid => Celsius(HotTempText) is > 21 and <= 60;
    public bool ColdVValid => Speed(ColdVText) != null;
    public bool NormalVValid => Speed(NormalVText) != null;
    public bool HotVValid => Speed(HotVText) != null;
    public bool TccValid => TccText == "" || Num(TccText) != null;
    public bool TchValid => TchText == "" || Num(TchText) != null;

    public bool CanApply => Error == null && Num(TccText) is { } c && Num(TchText) is { } h && !(c == 0 && h == 0);

    /// <summary>Why Calculate is off ("" when it is on).</summary>
    public string CalcHint => !_hasResult ? Strings.Get("Assist_Pt_NeedResult") : CanCalculate() ? "" : Strings.Get("Assist_Pt_NeedValues");

    bool CanCalculate() => _hasResult && ColdTempValid && HotTempValid && ColdVValid && NormalVValid && HotVValid;

    async Task CalculateAsync()
    {
        int started = _inputs;
        double coldT = Exact(ColdTempText)!.Value, hotT = Exact(HotTempText)!.Value;
        double coldV = Speed(ColdVText)!.Value, normalV = Speed(NormalVText)!.Value, hotV = Speed(HotVText)!.Value;
        TempCoeffResult fit;
        try
        {
            var xml = _doc.Snapshot();
            var settings = SettingsSource?.Invoke() ?? _settings;
            ModelLabel = ResultView.ModelText(settings);
            fit = await Task.Run(() => TempCoeffSearch.Fit(xml, settings, coldT, coldV, normalV, hotT, hotV));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            if (started == _inputs) Error = Strings.Format("Compute_Failed", e.Message);   // Shown, never a crash
            return;
        }
        if (started != _inputs) return;
        if (fit.Failed) { Error = Strings.Get("Assist_Pt_" + fit.Failure); return; }
        TccText = fit.Tcc.ToString("0.0000", Inv);
        TchText = fit.Tch.ToString("0.0000", Inv);
    }

    /// <summary>Writes tcc and tch. False (window stays open, Error set) when OK is not possible or the document
    /// refused a write.</summary>
    public bool Apply()
    {
        if (!CanApply) return false;
        using var step = _tcc.UndoStep();
        foreach (var (field, text) in new[] { (_tcc, TccText), (_tch, TchText) })
        {
            field.SetBase(Num(text)!.Value);
            if (field.IsInvalid) { Error = field.Problem; return false; }
        }
        return true;
    }
}
