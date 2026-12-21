// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.App.Fields;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>What BoreShapeView draws: the shape and the bore sizes in m. N 0 draws only the Z circle.</summary>
public sealed record BorePicture(BoreShape Shape, double Z, double F, double B, int N);

/// <summary>GRT's "Assist - eff. cross section" (AssistAeffWin).
/// The bore boxes are in Dz's unit and the result in Aeff's, both fixed when the window
/// opens. Apply writes Aeff and the load's CIP bore values caliberfile c_Z, c_F, c_b_ (mm) and c_N.</summary>
public sealed partial class AeffViewModel : ObservableObject
{
    const string Bore = "caliberfile";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly string[] Derived = [nameof(AngleText), nameof(LandWidthText), nameof(LandHeightText), nameof(Picture),
        nameof(ZValid), nameof(FValid), nameof(BValid), nameof(NValid), nameof(ResultValid), nameof(CanApply)];

    readonly LoadDocument _doc;
    readonly FieldViewModel _aeff;
    readonly UnitDef _len, _area;
    /// <summary>The bore boxes' text at opening; Apply leaves a var alone while its box still shows it, so the box
    /// rounding (2 places in mm, 4 in inches) never rewrites a stored CIP value the user did not touch.</summary>
    readonly Dictionary<string, string> _shown;

    public AeffViewModel(LoadDocument doc, FieldViewModel aeff, FieldViewModel dz)
    {
        (_doc, _aeff) = (doc, aeff);
        _len = dz.DisplayUnit!;
        _area = aeff.DisplayUnit!;
        LengthUnit = FileUnits.Pretty(_len.Symbol);
        AreaUnit = FileUnits.Pretty(_area.Symbol);
        double z = Var("c_Z") / 1000;
        if (z <= 0) z = dz.BaseValue ?? 0;
        _zText = Box(z);
        _fText = Box(Var("c_F") / 1000);
        _bText = Box(Var("c_b_") / 1000);
        double n = Math.Round(Var("c_N"));
        _nText = n > 0 ? n.ToString(Inv) : "";
        _shown = new() { ["c_Z"] = _zText, ["c_F"] = _fText, ["c_b_"] = _bText, ["c_N"] = _nText };
        if (Var("c_Z") <= 0) _shown.Remove("c_Z");   // from Dz: c_Z itself is still missing
        // A load without an Aeff opens on the computed one, so Apply is ready
        _resultText = aeff.BaseValue is { } a && a > 0 ? ShowArea(a) : Result is { } r ? ShowArea(r.Aeff) : "";
        double q = Var("c_Q");
        SpecText = q > 0 ? Strings.Format("Assist_Aeff_Spec", $"{ShowArea(q * 1e-6)} {AreaUnit}") : null;
    }

    public string LengthUnit { get; }
    public string AreaUnit { get; }
    /// <summary>"(Specification value: …)" from the load's CIP cross section c_Q; null when it has none.</summary>
    public string? SpecText { get; }
    public bool HasSpec => SpecText != null;
    public IReadOnlyList<string> Shapes { get; } =
        [Strings.Get("Assist_Aeff_Standard"), Strings.Get("Assist_Aeff_Round"), Strings.Get("Assist_Aeff_Sided")];

    [ObservableProperty] int _shapeIndex;
    [ObservableProperty] string _zText;
    [ObservableProperty] string _fText;
    [ObservableProperty] string _bText;
    [ObservableProperty] string _nText;
    [ObservableProperty] string _resultText;
    [ObservableProperty] string? _error;

    partial void OnShapeIndexChanged(int value) => Recompute();
    partial void OnZTextChanged(string value) => Recompute();
    partial void OnFTextChanged(string value) => Recompute();
    partial void OnBTextChanged(string value) => Recompute();
    partial void OnNTextChanged(string value) => Recompute();
    partial void OnResultTextChanged(string value)
    {
        OnPropertyChanged(nameof(ResultValid));
        OnPropertyChanged(nameof(CanApply));
    }

    /// <summary>GRT: any input or shape change recomputes the labels and overwrites the result box; with an
    /// incomplete input the result box is left as it is.</summary>
    void Recompute()
    {
        if (Result is { } r) ResultText = ShowArea(r.Aeff);
        foreach (var name in Derived) OnPropertyChanged(name);
    }

    /// <summary>A ComboBox deselect (-1) or any out-of-range index computes as Standard.</summary>
    public BoreShape Shape => ShapeIndex is >= 0 and <= 2 ? (BoreShape)ShapeIndex : BoreShape.Standard;

    double Var(string name) => FieldViewModel.TryParse(_doc.GetVar(Bore, name) ?? "", out double v) ? v : 0;
    static double? Num(string text) => FieldViewModel.TryParse(text, out double v) ? v : null;

    /// <summary>A box's length in m when it holds a number above 0.</summary>
    double? Length(string text) => Num(text) is { } v && v > 0 ? _len.ToBase(v) : null;

    double? Grooves => Num(NText) is { } n && n >= 1 && n == Math.Round(n) ? n : null;

    /// <summary>The calculation in base units (m, m²) when all four inputs are usable.</summary>
    BoreResult? Result => Length(ZText) is { } z && Length(FText) is { } f && Length(BText) is { } b && Grooves is { } n
        ? BoreArea.Compute(Shape, z, f, b, n) : null;

    /// <summary>GRT's tail and Aeff boxes show inches with 4 places; other units their own decimals.</summary>
    string ShowLength(double m) => _len.Symbol == "in"
        ? _len.FromBase(m).ToString("0.0000", Inv)
        : _len.FromBase(m).ToString("0." + new string('#', _len.Decimals), Inv);

    string ShowArea(double m2) => _area.FromBase(m2).ToString("0." + new string('#', _area.Decimals), Inv);

    string Box(double m) => m > 0 ? ShowLength(m) : "";

    public string AngleText => Result is { } r ? r.GrooveAngleDeg.ToString("0.00", Inv) + " °" : "";
    public string LandWidthText => Result is { } r ? ShowLength(r.LandWidth) : "";
    public string LandHeightText => Result is { } r ? ShowLength(r.LandHeight) : "";

    // GRT's ButtonsEnable: these boxes go red; Apply needs none red.
    bool FNotBelowZ => Length(ZText) is { } z && Length(FText) is { } f && f >= z;
    bool LandsGone => Result is { LandWidth: <= 0 };
    public bool ZValid => Length(ZText) != null && !FNotBelowZ;
    public bool FValid => Length(FText) != null && !FNotBelowZ;
    public bool BValid => Length(BText) != null && !LandsGone;
    public bool NValid => Grooves != null && !LandsGone;
    public bool ResultValid => Num(ResultText) is { } a && a > 0;
    public bool CanApply => ZValid && FValid && BValid && NValid && ResultValid;

    public BorePicture? Picture => Length(ZText) is not { } z ? null
        : ZValid && FValid && BValid && NValid
            ? new BorePicture(Shape, z, Length(FText)!.Value, Length(BText)!.Value, (int)Math.Min(Grooves!.Value, 360))
            : new BorePicture(Shape, z, 0, 0, 0);

    /// <summary>Writes Aeff (the result box) and the bore values. False (window stays open) when a box is red or
    /// the document refused a write (Error set); Aeff goes first, so a refusal leaves the bore values untouched.</summary>
    public bool Apply()
    {
        if (!CanApply) return false;
        using var step = _aeff.UndoStep();
        _aeff.SetBase(_area.ToBase(Num(ResultText)!.Value));
        if (_aeff.IsInvalid) { Error = _aeff.Problem; return false; }
        // mm rounded to 4 places: 0.2839 in is 7.2111 mm, not 7.2110599999999995
        string Mm(string text) => LoadDocument.Format(Math.Round(Length(text)!.Value * 1000, 4));
        try
        {
            void Write(string name, string text, string value)
            {
                if (!(_shown.TryGetValue(name, out var shown) && shown == text)) _doc.SetVar(Bore, name, value);
            }
            Write("c_Z", ZText, Mm(ZText));
            Write("c_F", FText, Mm(FText));
            Write("c_b_", BText, Mm(BText));
            Write("c_N", NText, LoadDocument.Format(Grooves!.Value));
        }
        catch (InvalidOperationException e) { Error = e.Message; return false; }
        return true;
    }
}
