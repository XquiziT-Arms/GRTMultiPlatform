// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>GRT's ★ "Loading ladder steps" on the ladder gap row (AssistLadderStepsWin). "Automatically" is the uniform
/// ladder; "Custom" lets each step have its own gap, typed as the gap or as the charge. Both columns use the charge's
/// unit. Apply saves the steps (and laddermc = the first gap) as one undo step; closing without Apply writes
/// nothing.</summary>
public sealed partial class LadderStepsViewModel : ObservableObject
{
    readonly LoadDocument _doc;
    readonly FieldViewModel _mc, _laddermc;
    readonly LadderStepsEdit _edit;

    public LadderStepsViewModel(LoadDocument doc, FieldViewModel mc, FieldViewModel laddermc)
    {
        (_doc, _mc, _laddermc) = (doc, mc, laddermc);
        _edit = LadderStepsEdit.Open(doc.Snapshot());
        _isCustom = _edit.Custom;
        Unit = mc.DisplayUnit?.Symbol ?? "kg";   // no display unit: values are kg, as ShowBase shows them
        Main = new LadderStepRow(this, -1);
        Steps = new(Enumerable.Range(0, _edit.Count).Select(i => new LadderStepRow(this, i)));
    }

    public string Unit { get; }

    /// <summary>Row 1, "Main charge": the load's own charge, read only.</summary>
    public LadderStepRow Main { get; }

    /// <summary>The "Gradation" rows, shown in "Custom" only.</summary>
    public ObservableCollection<LadderStepRow> Steps { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsAutomatic))] bool _isCustom;
    [ObservableProperty] string? _error;

    public bool IsAutomatic { get => !IsCustom; set => IsCustom = !value; }

    /// <summary>Switching keeps the edited gaps, as GRT's rdo_mode_Action.</summary>
    partial void OnIsCustomChanged(bool value) => _edit.Custom = value;

    internal string Show(double kg) => _mc.ShowBase(kg);

    internal bool TryRead(string text, out double kg)
    {
        kg = 0;
        if (!FieldViewModel.TryParse(text, out double v)) return false;
        kg = _mc.DisplayUnit is { } unit ? unit.ToBase(v) : v;
        return true;
    }

    internal double Mc => _edit.Mc;
    internal double Gap(int i) => _edit.Gap(i);
    internal double Charge(int i) => _edit.Charge(i);
    internal void SetGap(int i, double kg) { _edit.SetGap(i, kg); Refresh(); }
    internal void SetCharge(int i, double kg) { _edit.SetCharge(i, kg); Refresh(); }

    void Refresh() { foreach (var r in Steps) r.Refresh(); }

    /// <summary>Saves the choice. Nothing is written when nothing changed (same mode, same gaps), so an unedited
    /// OK leaves a GRT load unchanged. The steps go in the &lt;laddersteps&gt; element; an older URL-encoded
    /// &lt;input name="laddersteps"&gt; is removed in the same undo step. False (window stays open, Error set) when
    /// the document refused the write: it is locked, and the first write checks that before anything changes.</summary>
    public bool Apply()
    {
        if (!_edit.Changed) return true;
        try
        {
            using var step = _laddermc.UndoStep();
            _doc.SetElement("propellant", _edit.Xml());
            _doc.RemoveInput("propellant", "laddersteps");
            if (_edit.FirstGap is { } first)
            {
                _laddermc.SetBase(first);
                if (_laddermc.IsInvalid) { Error = _laddermc.Problem; return false; }
            }
        }
        catch (InvalidOperationException e)   // locked document
        {
            Error = e.Message;
            return false;
        }
        return true;
    }
}

/// <summary>One row of the ladder steps list. Typing commits when the box loses focus; text that is not a number
/// goes back to the stored value.</summary>
public sealed class LadderStepRow : ObservableObject
{
    readonly LadderStepsViewModel _owner;
    readonly int _index;
    string _gapText = "", _chargeText = "";

    internal LadderStepRow(LadderStepsViewModel owner, int index)
    {
        (_owner, _index) = (owner, index);
        Refresh();
    }

    /// <summary>The run number: the load is run 1, step i is run i + 2.</summary>
    public int Number => _index + 2;
    public string Label => Strings.Get(IsMain ? "LadderSteps_MainCharge" : "LadderSteps_Gradation");
    public bool IsMain => _index < 0;

    public string GapText
    {
        get => _gapText;
        set
        {
            if (IsMain || value == _gapText) return;
            if (_owner.TryRead(value, out double kg)) _owner.SetGap(_index, kg);
            else Refresh();
        }
    }

    public string ChargeText
    {
        get => _chargeText;
        set
        {
            if (IsMain || value == _chargeText) return;
            if (_owner.TryRead(value, out double kg)) _owner.SetCharge(_index, kg);
            else Refresh();
        }
    }

    internal void Refresh()
    {
        SetProperty(ref _gapText, IsMain ? "" : _owner.Show(_owner.Gap(_index)), nameof(GapText));
        SetProperty(ref _chargeText, _owner.Show(IsMain ? _owner.Mc : _owner.Charge(_index)), nameof(ChargeText));
        // A rejected entry left the box showing the typed text; raise anyway so the binding reads the value back.
        OnPropertyChanged(nameof(GapText));
        OnPropertyChanged(nameof(ChargeText));
    }
}
