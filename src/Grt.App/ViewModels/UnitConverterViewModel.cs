// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>One unit in the To list: GRT shows the From unit there but disabled.</summary>
public sealed record UnitChoice(string Unit, string Label, bool Enabled);

/// <summary>Extras ▸ Unit converter (GRT's UnitConvWin): both value boxes are inputs and
/// typing in one converts into the other. GRT picks the direction by which box has the focus; here it is the box
/// typed in last, so a unit or decimals change converts the same way. One per app, kept in the session.</summary>
public sealed partial class UnitConverterViewModel : ObservableObject
{
    bool _converting;
    bool _toTyped;   // To was typed in last: convert To → From

    public UnitConverterViewModel(UnitConverterState? state) => Load(state);

    /// <summary>Last session's units, values and decimals (missing or bad → UnitConverterState.Default); both texts
    /// are restored as they were, a missing To is computed.</summary>
    public void Load(UnitConverterState? state)
    {
        var s = (state ?? UnitConverterState.Default).Checked();
        _converting = true;
        (From, To, Decimals, FromValue, ToValue) = (s.From, s.To, s.Decimals, s.FromValue, s.ToValue);
        _converting = false;
        _toTyped = false;
        if (ToValue.Length == 0) Convert();
    }

    public UnitConverterState State => new(From, To, FromValue, ToValue, Decimals);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FromLabel), nameof(ToUnits))]
    string _from = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToLabel), nameof(ToUnits))]
    string _to = "";

    [ObservableProperty] string _fromValue = "";
    [ObservableProperty] string _toValue = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DecimalsText))]
    int _decimals;

    public string FromLabel => UnitConverter.Label(From);
    public string ToLabel => UnitConverter.Label(To);
    public string DecimalsText => Decimals.ToString(CultureInfo.InvariantCulture);
    public IReadOnlyList<int> DecimalChoices { get; } =
        Enumerable.Range(UnitConverter.MinDecimals, UnitConverter.MaxDecimals - UnitConverter.MinDecimals + 1).ToList();

    /// <summary>The From list: every group in GRT's order (the view puts a separator between groups).</summary>
    public IReadOnlyList<IReadOnlyList<string>> Families => UnitConverter.Families;

    public IReadOnlyList<UnitChoice> ToUnits =>
        (UnitConverter.FamilyOf(From) ?? []).Select(u => new UnitChoice(u, UnitConverter.Label(u), u != From)).ToList();

    partial void OnFromValueChanged(string value)
    {
        if (_converting) return;
        _toTyped = false;
        Convert();
    }

    partial void OnToValueChanged(string value)
    {
        if (_converting) return;
        _toTyped = true;
        Convert();
    }

    partial void OnDecimalsChanged(int value) => Convert();

    /// <summary>A From unit of another group takes that group's first other unit as To; the current To unit swaps
    /// the two (GRT's behavior there is not known).</summary>
    [RelayCommand]
    void SetFrom(string unit)
    {
        if (UnitConverter.FamilyOf(unit) == null || unit == From) return;
        string to = unit == To ? From : UnitConverter.PickTo(unit, To);
        _converting = true;
        (From, To) = (unit, to);
        _converting = false;
        Convert();
    }

    [RelayCommand]
    void SetTo(string unit)
    {
        if (unit == From || UnitConverter.FamilyOf(From)?.Contains(unit) != true) return;
        To = unit;
        Convert();
    }

    [RelayCommand]
    void SetDecimals(int n) => Decimals = Math.Clamp(n, UnitConverter.MinDecimals, UnitConverter.MaxDecimals);

    void Convert()
    {
        if (_converting || From.Length == 0 || To.Length == 0) return;
        _converting = true;
        try
        {
            if (_toTyped) FromValue = UnitConverter.Convert(ToValue, To, From, Decimals);
            else ToValue = UnitConverter.Convert(FromValue, From, To, Decimals);
        }
        finally { _converting = false; }
        OnPropertyChanged(nameof(State));
    }
}
