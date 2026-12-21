// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.App.Fields;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>The ★ on the Bulk density (Pcd) row: the user weighs up to ten cases empty, filled with the powder (struck
/// level at the mouth), then emptied and filled with water, so no powder goes into a wet case. Pcd = average
/// powder weight ÷ average water weight × the density of water; the case volume is the average water weight as water
/// (one grain of water fills one grain H2O). Weights are in the powder mass's display unit, the results in Pcd's and
/// the case volume's. Apply writes the ticked ones and marks them verified, in one Undo step.</summary>
public sealed partial class PcdViewModel : ObservableObject
{
    /// <summary>Water at room temperature (about 20 °C), kg/m³.</summary>
    public const double WaterDensity = 998;
    public const int MaxCases = 10;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Case volume (m³) per kg of water: a grain of water fills a grain H2O.</summary>
    public static readonly double WaterVolumePerKg = UnitCatalog.GrainH2O.Factor / Grt.Engine.Units.Grain;

    readonly FieldViewModel _pcd, _caseVolume;
    readonly UnitDef _mass, _density, _volume;

    public PcdViewModel(FieldViewModel pcd, FieldViewModel charge, FieldViewModel caseVolume)
    {
        (_pcd, _caseVolume) = (pcd, caseVolume);
        _mass = charge.DisplayUnit!;
        _density = pcd.DisplayUnit!;
        _volume = caseVolume.DisplayUnit!;
        MassUnit = FileUnits.Pretty(_mass.Symbol);
        DensityUnit = FileUnits.Pretty(_density.Symbol);
        VolumeUnit = FileUnits.Pretty(_volume.Symbol);
        Cases = Enumerable.Range(1, MaxCases).Select(i => new PcdCase(i, this)).ToList();
        UnitsText = Strings.Format("Assist_Pcd_Units", MassUnit);
        CurrentText = pcd.BaseValue is { } v && v > 0
            ? Strings.Format("Assist_Pcd_Current", $"{ShowDensity(v)} {DensityUnit}") : null;
        CanApplyCaseVolume = caseVolume.MeasureState != MeasureState.Verified;
        CurrentCaseVolumeText = caseVolume.BaseValue is { } cv && cv > 0
            ? Strings.Format("Assist_Pcd_CurrentCaseVolume", $"{ShowVolume(cv)} {VolumeUnit}") : null;
    }

    public string MassUnit { get; }
    public string DensityUnit { get; }
    public string VolumeUnit { get; }
    public IReadOnlyList<PcdCase> Cases { get; }
    /// <summary>"All weights in gr." (the powder mass's unit).</summary>
    public string UnitsText { get; }
    /// <summary>"Pcd now: …" with the load's Pcd when the window opened; null without one.</summary>
    public string? CurrentText { get; }
    /// <summary>"Case volume in the load now: …"; null without one.</summary>
    public string? CurrentCaseVolumeText { get; }

    [ObservableProperty] string _powderText = "";
    [ObservableProperty] string _waterText = "";
    [ObservableProperty] string _resultText = "";
    [ObservableProperty] string _caseVolumeText = "";
    /// <summary>The ticks: which results Apply writes (both at first).</summary>
    [ObservableProperty] bool _applyPcd = true;
    /// <summary>Off by default: the load's Case volume is often measured and verified already.</summary>
    /// <summary>Always false while <see cref="CanApplyCaseVolume"/> is.</summary>
    public bool ApplyCaseVolume
    {
        get => _applyCaseVolume;
        set
        {
            if (SetProperty(ref _applyCaseVolume, value && CanApplyCaseVolume)) UpdateCanApply();
            else if (value != _applyCaseVolume) OnPropertyChanged();   // a refused tick: the box unticks again
        }
    }
    bool _applyCaseVolume;
    /// <summary>False when the Caliber pane's Case volume was verified as the window opened: its tick
    /// is grayed out and stays off, so the assistant can't replace a verified value.</summary>
    public bool CanApplyCaseVolume { get; }
    [ObservableProperty] string _countText = "";
    [ObservableProperty] bool _canApply;
    [ObservableProperty] string? _error;

    /// <summary>The computed Pcd in kg/m³; null until one case is complete and no box is bad.</summary>
    public double? Result { get; private set; }
    /// <summary>The case volume in m³ from the average water weight; null when <see cref="Result"/> is.</summary>
    public double? CaseVolume { get; private set; }

    partial void OnApplyPcdChanged(bool value) => UpdateCanApply();
    void UpdateCanApply() => CanApply = Result != null && (ApplyPcd || ApplyCaseVolume);

    internal void Recompute()
    {
        var done = Cases.Where(c => c.IsComplete).ToList();
        bool bad = Cases.Any(c => c.IsBad);
        if (done.Count == 0)
        {
            (PowderText, WaterText, ResultText, CaseVolumeText, CountText, Result, CaseVolume) = ("", "", "", "", "", null, null);
            UpdateCanApply();
            return;
        }
        double powder = done.Average(c => c.Powder!.Value), water = done.Average(c => c.Water!.Value);
        PowderText = ShowMass(powder);
        WaterText = ShowMass(water);
        CountText = Strings.Format("Assist_Pcd_Count", done.Count);
        Result = bad ? null : powder / water * WaterDensity;
        CaseVolume = bad ? null : water * WaterVolumePerKg;
        ResultText = Result is { } r ? ShowDensity(r) : "";
        CaseVolumeText = CaseVolume is { } v ? ShowVolume(v) : "";
        UpdateCanApply();
        Error = null;
    }

    /// <summary>Writes the ticked results into Pcd and the case volume (one Undo step) and marks them verified; false
    /// when the load refused one.</summary>
    public bool Apply()
    {
        if (!CanApply || Result is not { } r || CaseVolume is not { } v) return false;
        using var step = _pcd.UndoStep();
        return (!ApplyPcd || Write(_pcd, r)) && (!ApplyCaseVolume || Write(_caseVolume, v));
    }

    bool Write(FieldViewModel field, double value)
    {
        field.SetBase(value);
        if (field.IsInvalid) { Error = field.Problem; return false; }
        if (field.NeedsMeasure) field.ConfirmMeasureCommand.Execute(null);
        return true;
    }

    internal double ToKg(double shown) => _mass.ToBase(shown);
    internal string ShowMass(double kg) => Show(_mass.FromBase(kg), _mass.Decimals);
    string ShowDensity(double kgM3) => Show(_density.FromBase(kgM3), _density.Decimals);
    string ShowVolume(double m3) => Show(_volume.FromBase(m3), _volume.Decimals);
    static string Show(double v, int decimals) => v.ToString("0." + new string('#', Math.Max(decimals, 1)), Inv);
}

/// <summary>One weighed case: empty, filled with powder, then filled with water. All three blank = not used.</summary>
public sealed partial class PcdCase : ObservableObject
{
    readonly PcdViewModel _owner;

    internal PcdCase(int number, PcdViewModel owner) => (Number, _owner) = (number, owner);

    public int Number { get; }

    [ObservableProperty] string _emptyText = "";
    [ObservableProperty] string _powderFilledText = "";
    [ObservableProperty] string _waterFilledText = "";

    partial void OnEmptyTextChanged(string value) => Changed();
    partial void OnPowderFilledTextChanged(string value) => Changed();
    partial void OnWaterFilledTextChanged(string value) => Changed();

    double? Read(string text) => FieldViewModel.TryParse(text, out var v) && v > 0 ? _owner.ToKg(v) : null;
    bool IsBlank => EmptyText.Trim().Length == 0 && PowderFilledText.Trim().Length == 0 && WaterFilledText.Trim().Length == 0;

    /// <summary>Powder and water weights (kg) inside the case; null when a box is missing or not more than empty.</summary>
    public double? Powder => Read(EmptyText) is { } e && Read(PowderFilledText) is { } p && p > e ? p - e : null;
    public double? Water => Read(EmptyText) is { } e && Read(WaterFilledText) is { } w && w > e ? w - e : null;
    public bool IsComplete => Powder != null && Water != null;
    /// <summary>Some boxes typed in but the case can't be used: it blocks Apply so a case is never left out unseen.</summary>
    public bool IsBad => !IsBlank && !IsComplete;

    public bool EmptyValid => IsBlank || Read(EmptyText) != null;
    public bool PowderValid => IsBlank || Powder != null;
    public bool WaterValid => IsBlank || Water != null;
    public string PowderNetText => Powder is { } p ? _owner.ShowMass(p) : "";
    public string WaterNetText => Water is { } w ? _owner.ShowMass(w) : "";

    void Changed()
    {
        foreach (var n in new[] { nameof(Powder), nameof(Water), nameof(IsComplete), nameof(IsBad), nameof(EmptyValid),
                     nameof(PowderValid), nameof(WaterValid), nameof(PowderNetText), nameof(WaterNetText) })
            OnPropertyChanged(n);
        _owner.Recompute();
    }
}
