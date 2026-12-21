// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>GRT's "Assist - Projectile tail". The boxes are in the
/// document's length unit; Apply writes gTailType, gtailh, gTailDiaA and gTailDiaB.</summary>
public sealed partial class TailViewModel : ObservableObject
{
    readonly FieldViewModel _type, _l, _a, _b;
    readonly UnitDef _unit;

    public TailViewModel(FieldViewModel type, FieldViewModel l, FieldViewModel a, FieldViewModel b)
    {
        (_type, _l, _a, _b) = (type, l, a, b);
        _unit = l.DisplayUnit!;
        Unit = _unit.Symbol;
        _lText = Show(l); _aText = Show(a); _bText = Show(b);
        _cardIndex = (int)TailAssist.CardFor((int)(type.BaseValue ?? 0), a.BaseValue ?? 0, b.BaseValue ?? 0);
    }

    public string Unit { get; }

    /// <summary>GRT's tail boxes show inches with 4 places (0.2441), one more than the grid's input format; other
    /// units use the field's own format.</summary>
    string Show(FieldViewModel f) => _unit.Symbol == "in"
        ? _unit.FromBase(f.BaseValue ?? 0).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)
        : f.ShowBase(f.BaseValue ?? 0);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Card), nameof(CardName), nameof(UsesL), nameof(UsesA), nameof(UsesB))]
    [NotifyPropertyChangedFor(nameof(LValid), nameof(AValid), nameof(BValid), nameof(CanApply))]
    int _cardIndex;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(LValid), nameof(CanApply))] string _lText;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AValid), nameof(BValid), nameof(CanApply))] string _aText;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AValid), nameof(BValid), nameof(CanApply))] string _bText;
    [ObservableProperty] string? _error;

    TailCard _last;

    /// <summary>A ListBox deselect (index -1) or any out-of-range index keeps the last card.</summary>
    partial void OnCardIndexChanged(int value)
    {
        if (value is >= 0 and <= 3) _last = (TailCard)value;
        else CardIndex = (int)_last;
    }

    partial void OnCardIndexChanging(int value)
    {
        if (CardIndex is >= 0 and <= 3) _last = (TailCard)CardIndex;
    }

    public TailCard Card => CardIndex is >= 0 and <= 3 ? (TailCard)CardIndex : _last;
    public string CardName => Strings.Get($"Assist_Tail_{Card}");
    public bool UsesL => TailAssist.UsesL(Card);
    public bool UsesA => TailAssist.UsesA(Card);
    public bool UsesB => TailAssist.UsesB(Card);

    static double? Num(string text) => FieldViewModel.TryParse(text, out double v) ? v : null;

    /// <summary>GRT's ButtonsEnable: B must be below A when B is shown; both go red otherwise.</summary>
    bool BNotBelowA => UsesB && Num(AText) is { } a && Num(BText) is { } b && b >= a;

    public bool LValid => !UsesL || Num(LText) is > 0;
    public bool AValid => !UsesA || (Num(AText) is > 0 && !BNotBelowA);
    public bool BValid => !UsesB || (Num(BText) is > 0 && !BNotBelowA);
    public bool CanApply => LValid && AValid && BValid;

    /// <summary>Writes the card's code and sizes (unused ones as 0). False (window stays open) when a shown box is
    /// invalid or the document refused a write (Error set).</summary>
    public bool Apply()
    {
        if (!CanApply) return false;
        using var step = _type.UndoStep();
        double Base(string text) => Num(text) is { } v ? _unit.ToBase(v) : 0;
        var v = TailAssist.Values(Card, Base(LText), Base(AText), Base(BText));
        // the type last: the Projectile Database editor blanks the sizes when it turns flatbase
        foreach (var (f, value) in new[] { (_l, v.L), (_a, v.A), (_b, v.B), (_type, (double)v.TailType) })
        {
            f.SetBase(value);
            if (f.IsInvalid) { Error = f.Problem; return false; }
        }
        return true;
    }
}
