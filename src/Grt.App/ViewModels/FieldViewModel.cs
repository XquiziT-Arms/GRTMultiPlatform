// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Fields;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>One input of the form. Text is the value in the document's display unit; setting it
/// commits to the document when it parses, otherwise the field is outlined and the document keeps
/// its last valid value. Refresh() re-reads the document (after a unit switch or an outside edit); a unit switch
/// keeps a refused text shown until the stored value changes.</summary>
public sealed partial class FieldViewModel : ObservableObject
{
    readonly LoadDocument _doc;
    readonly Func<UnitSet> _units;
    string _text = "";
    bool _emptied;   // the user emptied the box: it is 0 and stays empty until the value changes
    // Text the box refused (not a number, locked document) and the stored value then: a Refresh keeps showing it,
    // outlined, until the stored value changes.
    (string Text, string? Problem, string? Stored)? _refused;
    bool _checked;
    readonly bool _blankWhenMissing;

    /// <param name="blankWhenMissing">Shows a number the document lacks as empty instead of 0 (the gun editor's new gun).</param>
    public FieldViewModel(LoadDocument doc, FieldDef def, Func<UnitSet> units, bool blankWhenMissing = false)
    {
        _blankWhenMissing = blankWhenMissing;
        _doc = doc;
        Def = def;
        _units = units;
        Label = UserFields.IsRenamable(def) ? UserFields.Label(def.Name) : Strings.Get(def.LabelKey);
        Choices = def.ChoiceKeys?.Select(k => Strings.Find(k) ?? k).ToArray();   // a count's key is its number
        _info = Strings.Find($"Info_{def.Section}_{def.Name}");
        _shotInfo = Strings.Find($"Info_{def.Section}_{def.Name}_Shot");
        Refresh();
    }

    public FieldDef Def { get; }
    /// <summary>The load this field reads and writes.</summary>
    public LoadDocument Document => _doc;
    /// <summary>The row's name: the user's own for the two renamable fields (UserFields).</summary>
    public string Label { get; private set; }
    readonly string? _info, _shotInfo;

    /// <summary>Right-click ▸ Rename.. on the row's name (the round count and tuner setting only); null where the name
    /// can't be changed. Set by DocumentViewModel.</summary>
    public ICommand? Rename { get; set; }

    /// <summary>Right-click ▸ Reset to default: the default name, without a Results line.</summary>
    [RelayCommand]
    void ResetName() => UserFields.Reset(Def.Name);

    /// <summary>Shows the user's name again after a rename.</summary>
    internal void RefreshLabel()
    {
        if (!UserFields.IsRenamable(Def)) return;
        var label = UserFields.Label(Def.Name);
        if (label == Label) return;
        Label = label;
        OnPropertyChanged(nameof(Label));
    }

    /// <summary>GRT's hover help for this input, shown on the info line (worded for shot and wads when the load is a
    /// shotshell, as GRT does); null where GRT has none.</summary>
    public string? Info => _shotInfo is not null
        && string.Equals(_doc.Get("caliber", "shotshell"), "true", StringComparison.OrdinalIgnoreCase) ? _shotInfo
        : UserFields.IsRenamable(Def) && _info is { } info ? info + " " + Strings.Get("UserField_Info") : _info;
    public bool IsFlag => Def.Kind == FieldKind.Flag;
    public bool IsChoice => Def.ChoiceKeys != null;
    public bool IsTextBox => !IsFlag && !IsChoice && !IsLocked && StandIn == null;

    /// <summary>A word shown in place of the value, read-only, its button opening the row's ★ (the
    /// ladder Step size reads "Custom" while the load has custom steps); null shows the value. Set by DocumentViewModel.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsTextBox), nameof(HasStandIn))] string? _standIn;
    public bool HasStandIn => StandIn != null;

    /// <summary>GRT's locked input (Bullet jump): an Unlock button shows in place of the value until the user
    /// reads its warning. Set by DocumentViewModel.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsTextBox))] bool _isLocked;
    /// <summary>The lock's Unlock button; null for inputs GRT never locks.</summary>
    public ICommand? Unlock { get; set; }

    /// <summary>GRT's dropdown names for a choice input's values 0, 1, …; null for other inputs.</summary>
    public IReadOnlyList<string>? Choices { get; }

    /// <summary>The selected dropdown entry: the input's value less Def.ChoiceFirst; -1 when it names none. A count
    /// outside the list shows as the nearest entry (ladder steps 0 as "1 (disabled)", 20 as 15, as the ladder runs).</summary>
    public int ChoiceIndex
    {
        get
        {
            int n = Choices?.Count ?? 0;
            if (BaseValue is not double v || v != Math.Round(v) || n == 0) return -1;
            double i = v - Def.ChoiceFirst;
            if (Def.ChoicesAreCounts) return (int)Math.Clamp(i, 0, n - 1);
            return i >= 0 && i < n ? (int)i : -1;
        }
        set
        {
            if (value >= 0 && value != ChoiceIndex) Text = (value + Def.ChoiceFirst).ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Greyed and read-only as GRT shows it (the tail's sizes on a flat base).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ToneHelp), nameof(HelpText))] bool _isMuted;

    /// <summary>Why the input can't be used now, shown as its tip (Primer Impulse Jump on a case that isn't
    /// straight-wall); null when it can. Set by DocumentViewModel together with IsMuted.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Tip), nameof(UnlockTip))] string? _unavailableTip;

    /// <summary>The Unlock button's tip: why the input is locked (not straight-wall, unlock to use it anyway),
    /// else GRT's read-the-warning tip.</summary>
    public string UnlockTip => UnavailableTip ?? Strings.Get("Field_Unlock_Tip");
    /// <summary>A note that turns the label red and is the input's tip (the Primer Impulse Jump while it runs: it adds to
    /// the eff. case volume); null for none. Set by DocumentViewModel.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDanger), nameof(Tip), nameof(ToneHelp), nameof(HelpText))] string? _warning;
    public bool IsDanger => Def.Tone == FieldTone.Danger || Warning != null;
    public bool IsGood => Def.Tone == FieldTone.Good;
    public bool IsDim => Def.Tone == FieldTone.Dim;

    /// <summary>What the row's label colour means, as GMP's help (Input fields) says, for screen readers only: the
    /// label's and the input's HelpText; the colours stay as they are. A muted row is gray
    /// whatever its tone (its style comes last). Null for a plain row.</summary>
    public string? ToneHelp => IsMuted ? Strings.Get("Field_Tone_Muted") : Warning != null ? null : Def.Tone switch
    {
        FieldTone.Danger => Strings.Get("Field_Tone_Danger"),
        FieldTone.Good => Strings.Get("Field_Tone_Good"),
        FieldTone.Dim => Strings.Get("Field_Tone_Dim"),
        _ => null,
    };

    /// <summary>The input's HelpText: its tip (shown on hover as before), then what the label colour means.</summary>
    public string? HelpText => ToneHelp is not { } tone ? Tip : Tip is { } tip ? tip + "\n\n" + tone : tone;

    // Tip is raised from several places (its inputs' NotifyPropertyChangedFor and NotifyMeasure): HelpText follows it
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(Tip)) OnPropertyChanged(nameof(HelpText));
    }

    /// <summary>Grid columns the input takes: text has no unit, so it also takes the unit column (with an Edit.. button,
    /// all of it but the narrow pencil at its right end, so a whole UBCS code shows).</summary>
    public int InputSpan => Def.Kind == FieldKind.Text ? 2 : 1;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(UnitText))] string _unitLabel = "";

    /// <summary>The unit column: the unit, or "(default)" while a 0 stands for the standard value.</summary>
    public string UnitText => UsesStandard ? Strings.Get("Field_DefaultNote") : UnitLabel;

    /// <summary>A powder's tcc or tch of 0 shows the standard value it stands for, grayed in the
    /// empty box with "(default)" beside it. The file keeps the 0.</summary>
    public string? Placeholder => Def.Standard is { } s ? Show(ToDisplay(s)) : null;

    /// <summary>The input is 0 and the standard value is used.</summary>
    public bool UsesStandard => Def.Standard != null && BaseValue == 0;

    /// <summary>The Default button: shows on a tcc or tch of the user's own.</summary>
    public bool CanUseStandard => Def.Standard != null && BaseValue != 0;

    /// <summary>The Default button: back to 0, the standard value.</summary>
    [RelayCommand]
    void UseStandard() => Text = "";

    readonly List<FieldViewModel> _children = [];
    /// <summary>Inputs GRT folds under this row's ▸ (tail type: the tail's sizes; powder temperature: its coefficients).</summary>
    public IReadOnlyList<FieldViewModel> Children => _children;
    public bool HasChildren => _children.Count > 0;
    public bool IsChild { get => _isChild; private set => SetProperty(ref _isChild, value); }
    bool _isChild;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Glyph))] bool _isExpanded;
    [ObservableProperty] bool _isShown = true;
    public string Glyph => IsExpanded ? "▾" : "▸";

    /// <summary>Folds <paramref name="children"/> under this row, closed.</summary>
    public FieldViewModel Fold(params FieldViewModel[] children)
    {
        foreach (var c in children) { c.IsChild = true; c.IsShown = false; }
        _children.AddRange(children);
        OnPropertyChanged(nameof(HasChildren));
        return this;
    }

    /// <summary>Makes the folded rows plain rows again (powder mass's ladder in GRT's expert lists).</summary>
    public void Unfold()
    {
        foreach (var c in _children) { c.IsChild = false; c.IsShown = true; }
        _children.Clear();
        IsExpanded = false;
        OnPropertyChanged(nameof(HasChildren));
    }

    [RelayCommand]
    void Toggle()
    {
        IsExpanded = !IsExpanded;
        foreach (var c in _children) c.IsShown = IsExpanded;
    }

    /// <summary>The document's value in the base unit (m, kg, bar, …), a number without a unit as it is; null for
    /// text and flags. Raised after every write and refresh, so rows worked out from it follow the document.</summary>
    public double? BaseValue => Def.Kind is FieldKind.Text or FieldKind.Flag ? null
        : StoredUnit is { } s ? s.ToBase(_doc.GetNumber(Def.Section, Def.Name)) : _doc.GetNumber(Def.Section, Def.Name);

    /// <summary>The document's display units now.</summary>
    public UnitSet Units => _units();

    /// <summary>A base-unit value shown the way this input shows its own.</summary>
    public string ShowBase(double value) => Show(DisplayUnit is { } d ? d.FromBase(value) : value);

    /// <summary>An undo step on this input's document: an assistant writing several inputs is one Undo.</summary>
    public IDisposable UndoStep() => _doc.UndoStep();

    /// <summary>Writes a base-unit value at full precision through the typing path (dirty state, recompute);
    /// an assistant's result, which the shown text would round.</summary>
    public void SetBase(double value) => SetStored(StoredUnit is { } s ? s.FromBase(value) : value);

    /// <summary><see cref="SetBase"/> for a value in the display unit (an assistant's result box): converted as a typed
    /// value is, so 0.40123 cm² stores 40.123 mm² exactly.</summary>
    public void SetShown(double shown) => SetStored(FromDisplay(shown));

    void SetStored(double stored)
    {
        // A linked input rewritten (OAL from CBTO) that still shows the same value keeps its mark.
        var state = MeasureState;
        bool keep = CanMeasure && state != Grt.Core.MeasureState.Unverified
            && Show(ToDisplay(_doc.GetNumber(Def.Section, Def.Name))) == Show(ToDisplay(stored));
        using var step = keep ? _doc.UndoStep() : null;
        Write(() => _doc.SetNumber(Def.Section, Def.Name, stored, StoredUnit?.Symbol ?? Def.FileUnit));
        if (keep && !IsInvalid)
        {
            if (state == Grt.Core.MeasureState.Entered) MarkEntered();
            else ConfirmMeasure();
        }
        if (!IsInvalid) SetProperty(ref _text, Show(ToDisplay(stored)), nameof(Text));
    }

    /// <summary>Runs after a typed value is written, in the same Undo step: the inputs that follow it (Initial
    /// pressure also writes the caliber's ps, which the solver reads; OAL sets the seating depth).</summary>
    public Action? AfterWrite { get; set; }

    /// <summary>GRT's ★ "Input-help by Assist" for this input; null when it has none.</summary>
    public ICommand? Assist { get; set; }
    public bool HasAssist => Assist != null;

    /// <summary>GRT's blue ◇ "Important information about this value": an info window for this input; null when it has none.</summary>
    public ICommand? InfoWindow { get; set; }
    public bool HasInfoWindow => InfoWindow != null;

    /// <summary>GRT's pencil "Edit.." after a text input: its editor (the UBCS chart on Construction / Material);
    /// null when it has none. The box stays for typing; the button is a narrow pencil at the unit column's right end.</summary>
    public ICommand? Edit
    {
        get => _edit;
        set
        {
            _edit = value;
            OnPropertyChanged(nameof(HasEdit));
            OnPropertyChanged(nameof(InputSpan));
        }
    }
    ICommand? _edit;
    public bool HasEdit => Edit != null;

    /// <summary>GRT's ruler after the value: this input's next unit, for every tab; null when it has no unit.</summary>
    public ICommand? ChangeUnit { get; set; }
    public bool HasRuler => ChangeUnit != null;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsFlagged))] bool _isInvalid;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Tip))] string? _problem;

    /// <summary>A GRT check across inputs shown on this row (kErr_laddermc on powder mass): its message, or null.
    /// Recheck() runs it. It outlines the row like a bad value, but the value is fine and still writes.</summary>
    public Func<string?>? Check { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsFlagged), nameof(Tip))] string? _loadError;
    public void Recheck() => LoadError = Check?.Invoke();

    /// <summary>The row is outlined: a bad value or a failed check.</summary>
    public bool IsFlagged => IsInvalid || LoadError != null;
    /// <summary>Which model reads the input, shown as its tip after any problem: "Gordon's model only" on GRT's
    /// powder constants while Kolbe's model runs beside it (Compare). Set by DocumentViewModel; null otherwise.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Tip))] string? _modelNote;

    /// <summary>A line put before the measure tip (the OAL: worked out from CBTO and BBTO, or the length they give); set by
    /// DocumentViewModel, read each time the tip is shown.</summary>
    public Func<string?>? MeasureNote { get; set; }

    /// <summary>Shows the tip again after something its MeasureNote reads has changed.</summary>
    public void NotifyTip() => OnPropertyChanged(nameof(Tip));

    public string? Tip => UnavailableTip ?? Warning ?? Problem ?? LoadError ?? ModelNote ?? (CanMeasure ? (MeasureNote?.Invoke() is { } note ? note + "\n\n" : "") + Strings.Get(MeasureState switch
    {
        Grt.Core.MeasureState.Verified => "Field_Measure_TipVerified",
        Grt.Core.MeasureState.Entered => "Field_Measure_TipEntered",
        _ => "Field_Measure_Tip",
    }) + "\n\n" + Strings.Get("Field_Measure_Legend") : null);

    /// <summary>One of the inputs a user should measure for their own gun and components (Measured.Fields).</summary>
    public bool CanMeasure => Measured.Applies(Def.Section, Def.Name);
    /// <summary>Red unverified, orange typed in by the user, green verified by the user; back to unverified or
    /// typed in when the value changes.</summary>
    public MeasureState MeasureState => Measured.State(_doc, Def.Section, Def.Name);
    /// <summary>Not verified yet: the ✓ shows.</summary>
    public bool NeedsMeasure => CanMeasure && MeasureState != Grt.Core.MeasureState.Verified;
    public bool IsMeasureUnverified => CanMeasure && MeasureState == Grt.Core.MeasureState.Unverified;
    public bool IsMeasureEntered => CanMeasure && MeasureState == Grt.Core.MeasureState.Entered;
    public bool IsMeasureVerified => CanMeasure && MeasureState == Grt.Core.MeasureState.Verified;

    /// <summary>The ✓ beside a marked input: the user verified the value shown.</summary>
    [RelayCommand]
    void ConfirmMeasure() => Write(() => Measured.Confirm(_doc, Def.Section, Def.Name));

    /// <summary>The ✕ beside a verified input: takes the verification back.</summary>
    [RelayCommand]
    void UnconfirmMeasure() => Write(() => Measured.Unconfirm(_doc, Def.Section, Def.Name));

    void MarkEntered() => Write(() => Measured.Enter(_doc, Def.Section, Def.Name));

    /// <summary>Takes the typed-in and verified marks away: red (an OAL that doesn't match CBTO and BBTO).</summary>
    public void MarkUnverified() => Write(() => { Measured.Unconfirm(_doc, Def.Section, Def.Name); Measured.Unenter(_doc, Def.Section, Def.Name); });

    void NotifyMeasure()
    {
        if (!CanMeasure) return;
        OnPropertyChanged(nameof(MeasureState));
        OnPropertyChanged(nameof(NeedsMeasure));
        OnPropertyChanged(nameof(IsMeasureUnverified));
        OnPropertyChanged(nameof(IsMeasureEntered));
        OnPropertyChanged(nameof(IsMeasureVerified));
        OnPropertyChanged(nameof(Tip));
    }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value && !IsInvalid) return;
            SetProperty(ref _text, value);
            Commit(value);
        }
    }

    /// <summary>The value in use, for the results heading: the stored number while the box holds refused text,
    /// otherwise the box text.</summary>
    public string ShownValue => _refused != null && Def.Kind is FieldKind.Number or FieldKind.Integer
        ? Show(ToDisplay(_doc.GetNumber(Def.Section, Def.Name))) : Text;

    public bool IsChecked
    {
        get => _checked;
        set
        {
            if (!SetProperty(ref _checked, value)) return;
            Write(() => _doc.Set(Def.Section, Def.Name, value ? "true" : "false", "", "boolean"));
        }
    }

    /// <summary>Display unit for this field now: the unit table's for its name (GRT's ValueUnits key), null when it
    /// has no quantity (the stored unit shows).</summary>
    public UnitDef? DisplayUnit => Def.Quantity is { } q ? _units()[Def.Name, q] : null;
    /// <summary>The unit the value is stored in: GRT's fixed one, as its solver ignores the attribute except on mp.</summary>
    UnitDef? StoredUnit => FileUnits.Of(GrtLoad.ReadsUnit(Def.Section, Def.Name) ? _doc.UnitOf(Def.Section, Def.Name) : null, Def.FileUnit);

    /// <summary>Re-reads the box from the document. <paramref name="keepRefused"/> (a unit switch): text the box
    /// refused stays as typed, outlined, while the stored value is the same; an outside edit (undo, a DB fill) clears it.</summary>
    public void Refresh(bool keepRefused = false)
    {
        var refused = keepRefused && _refused is { } r && r.Stored == _doc.Get(Def.Section, Def.Name) ? _refused : null;
        _refused = null;
        IsInvalid = false;
        Problem = null;
        UnitLabel = FileUnits.Pretty(DisplayUnit?.Symbol ?? _doc.UnitOf(Def.Section, Def.Name) ?? Def.FileUnit);
        switch (Def.Kind)
        {
            case FieldKind.Flag:
                SetProperty(ref _checked, string.Equals(_doc.Get(Def.Section, Def.Name), "true", StringComparison.OrdinalIgnoreCase), nameof(IsChecked));
                break;
            case FieldKind.Text:
                SetProperty(ref _text, _doc.Get(Def.Section, Def.Name) ?? "", nameof(Text));
                break;
            default:
                double value = _doc.GetNumber(Def.Section, Def.Name);
                // A box the user emptied is 0 (Commit) and stays empty, as GRT's does; "0" put a paste in front of it.
                // A 0 standing for a standard value is empty too, with the standard value grayed in it (Placeholder).
                _emptied &= value == 0;
                SetProperty(ref _text, _emptied || _blankWhenMissing && _doc.Get(Def.Section, Def.Name) == null
                    || Def.Standard != null && value == 0 ? "" : Show(ToDisplay(value)), nameof(Text));
                break;
        }
        // A stored non-number (the file's own, or back after an undo) shows as it is, outlined.
        if (Def.Kind is FieldKind.Number or FieldKind.Integer
            && _doc.InvalidFields().Any(f => Same(f.Section, Def.Section) && Same(f.Name, Def.Name)))
        {
            SetProperty(ref _text, _doc.Get(Def.Section, Def.Name) ?? "", nameof(Text));
            IsInvalid = true;
            Problem = Strings.Get("Field_NotANumber");
        }
        if (refused is { } k)
        {
            SetProperty(ref _text, k.Text, nameof(Text));
            IsInvalid = true;
            Problem = k.Problem;
            _refused = k;
        }
        NotifyValue();
    }

    void NotifyValue()
    {
        OnPropertyChanged(nameof(BaseValue));
        OnPropertyChanged(nameof(ChoiceIndex));
        OnPropertyChanged(nameof(UsesStandard));
        OnPropertyChanged(nameof(CanUseStandard));
        OnPropertyChanged(nameof(UnitText));
        NotifyMeasure();
    }

    void Commit(string text)
    {
        if (Def.Kind == FieldKind.Text)
        {
            Write(() => _doc.Set(Def.Section, Def.Name, text));
            return;
        }
        // GRT reads an emptied input as Val("") = 0; keeping the old value behind a blank box hid what the solver uses.
        // The box is left as typed (rewriting it to "0" put a paste or the next key in front of the 0).
        double shown = 0;
        _emptied = string.IsNullOrWhiteSpace(text);
        if (!_emptied && (!TryParse(text, out shown) || (Def.Kind == FieldKind.Integer && shown != Math.Round(shown) && !UserFields.TakesDecimals(Def))))
        {
            IsInvalid = true;
            // the hint names the decimal signs: "2,8" from a Spanish keyboard in the English UI is the usual cause
            Problem = Def.Kind == FieldKind.Integer ? Strings.Get("Field_NotAWholeNumber")
                : Strings.Get("Field_NotANumber") + "\n" + NotANumberHint(text);
            _refused = (text, Problem, _doc.Get(Def.Section, Def.Name));
            return;
        }
        double stored = FromDisplay(shown);
        if (!double.IsFinite(stored))   // 1e308 in overflows in mm; the file would get "Infinity", which GRT reads as 0
        {
            IsInvalid = true;
            Problem = Strings.Format("Field_TooLarge", UnitLabel);
            _refused = (text, Problem, _doc.Get(Def.Section, Def.Name));
            return;
        }
        if (stored < Def.Min || stored > Def.Max)   // the help's limits (Sebert factor 0 to 1)
        {
            IsInvalid = true;
            Problem = Strings.Format("Field_OutOfRange", Show(ToDisplay(Def.Min ?? double.NegativeInfinity)),
                Show(ToDisplay(Def.Max ?? double.PositiveInfinity)));
            _refused = (text, Problem, _doc.Get(Def.Section, Def.Name));
            return;
        }
        // Typing back what is shown must not rewrite the full-precision value with the rounded one; a value typed with
        // more decimals than the box shows is written (Ba 0.6123456 in a 5-decimal box is kept, not dropped).
        if (TypedBack(ToDisplay(_doc.GetNumber(Def.Section, Def.Name)), shown) && _doc.InvalidFields().All(f => !Same(f.Name, Def.Name)))
        {
            IsInvalid = false;
            Problem = null;
            _refused = null;
            if (IsMeasureUnverified) MarkEntered();   // typed in: the user's own value
            return;
        }
        string unit = StoredUnit?.Symbol ?? Def.FileUnit;
        using var step = AfterWrite is null && !CanMeasure ? null : _doc.UndoStep();
        Write(() => _doc.SetNumber(Def.Section, Def.Name, stored, unit));
        if (IsInvalid) return;
        if (CanMeasure) MarkEntered();
        AfterWrite?.Invoke();
    }

    void Write(Action write)
    {
        try
        {
            write();
            IsInvalid = false;
            Problem = null;
            _refused = null;
            NotifyValue();
        }
        catch (InvalidOperationException e)   // locked document
        {
            IsInvalid = true;
            Problem = e.Message;
            if (Def.Kind != FieldKind.Flag) _refused = (_text, Problem, _doc.Get(Def.Section, Def.Name));
        }
    }

    // UnitCatalog.Convert: units a power of ten apart (g/cm³ → kg/m³, cm² → mm²) shift the decimal point, so a value
    // typed in another unit stores the very number typing it in the file's unit does.
    double ToDisplay(double stored) =>
        DisplayUnit is { } d && StoredUnit is { } s ? UnitCatalog.Convert(stored, s, d) : stored;

    double FromDisplay(double shown) =>
        DisplayUnit is { } d && StoredUnit is { } s ? UnitCatalog.Convert(shown, d, s) : shown;

    /// <summary>Rounded to the display unit's (or the field's) decimals, trailing zeros dropped (kept for powder
    /// mass in grain); otherwise 10 significant digits, which hides binary noise (57.149999999999999 → 57.15).</summary>
    bool TypedBack(double current, double typed) => current == typed
        || double.TryParse(Show(current), NumberStyles.Float, CultureInfo.InvariantCulture, out var back) && back == typed;

    // Inches show 4 decimals as Gordon's Reloading Tool does (2.8601, not 2.86), as the Cartridge Designer.
    string Show(double v) => (DisplayUnit is { } u ? CaliberRowViewModel.Decimals(u) : Def.Decimals) is int d
        ? v.ToString(d == 0 ? "0" : "0." + new string(Def.KeepsGrainZeros && DisplayUnit == UnitCatalog.Grain ? '0' : '#', d), CultureInfo.InvariantCulture)
        : v.ToString("G10", CultureInfo.InvariantCulture);

    /// <summary>Invariant number; a single ',' is taken as the decimal point (German GRT users). "62,000" (one to three
    /// digits, a comma, three digits) is refused under a UI language that writes decimals with '.': there it is
    /// 62000 typed with a thousands separator, and taking it as 62 would be silently wrong.</summary>
    internal static bool TryParse(string text, out double v) => TryParse(text, NumberCulture(Strings.Translation?.Code), out v);

    /// <inheritdoc cref="TryParse(string, out double)"/>
    internal static bool TryParse(string text, CultureInfo culture, out double v)
    {
        var t = text.Trim();
        if (t.Count(c => c == ',') == 1 && !t.Contains('.'))
        {
            if (LooksLikeThousands(t) && culture.NumberFormat.NumberDecimalSeparator != ",") { v = 0; return false; }
            t = t.Replace(',', '.');
        }
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    }

    /// <summary>The number rules of the UI language <paramref name="code"/> (null: English, as written).</summary>
    internal static CultureInfo NumberCulture(string? code)
    {
        if (code is { Length: > 0 } c && c != "en")
            try { return CultureInfo.GetCultureInfo(c); }
            catch (CultureNotFoundException) { }
        return English;
    }

    static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

    /// <summary>"62,000", "-2,850": a whole number written with one thousands separator.</summary>
    static bool LooksLikeThousands(string t)
    {
        int i = t.Length > 0 && t[0] is '+' or '-' ? 1 : 0, comma = t.IndexOf(',');
        return comma - i is >= 1 and <= 3 && t.Length - comma - 1 == 3 && t[i] != '0'
            && t.AsSpan(i, comma - i).IndexOfAnyExceptInRange('0', '9') < 0
            && t.AsSpan(comma + 1).IndexOfAnyExceptInRange('0', '9') < 0;
    }

    /// <summary>The hint for <paramref name="text"/> that <see cref="TryParse(string, out double)"/> refused: what
    /// to type instead of a thousands separator, else the decimal signs.</summary>
    internal static string NotANumberHint(string text)
    {
        var t = text.Trim();
        return t.Count(c => c == ',') == 1 && !t.Contains('.') && LooksLikeThousands(t)
            ? Strings.Format("Field_ThousandsComma", t.Replace(",", ""), t.Replace(',', '.'))
            : Strings.Get("Field_NotANumber_Hint");
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
