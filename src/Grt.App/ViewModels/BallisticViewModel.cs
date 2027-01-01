// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;
using Grt.Engine;
using Ext = Grt.Engine.Exterior;

namespace Grt.App.ViewModels;

/// <summary>Extras ▸ Ballistic calculator's saved inputs, one for the app and kept in the session (null until the
/// window changes one: the defaults then follow the unit system).</summary>
public sealed class BallisticPrefs
{
    public BallisticCalcState? State { get; set; }

    /// <summary>The boxes whose unit was clicked to another one (box key → unit symbol, e.g. "zero" → "m"); a box not
    /// here follows the app's units. Kept in the session like <see cref="State"/>.</summary>
    public Dictionary<string, string> Units { get; } = [];

    /// <summary>The table columns unticked under Columns (<see cref="BallisticViewModel.ColumnKeys"/>); left out of the
    /// table, Copy table and Export as CSV. Kept in the session like <see cref="State"/>.</summary>
    public HashSet<string> HiddenColumns { get; } = [];
}

/// <summary>A column of the dope table under the window's Columns button: ticked = shown (badger.106:
/// hide the ones you don't use, for a tidy table and print-out).</summary>
public sealed partial class BallisticColumn(string key, Action changed) : ObservableObject
{
    public string Key { get; } = key;

    /// <summary>The heading, with its unit, on one line.</summary>
    [ObservableProperty] string _name = "";

    [ObservableProperty] bool _isShown = true;

    partial void OnIsShownChanged(bool value) => changed();
}

/// <summary>One input box: its text in <see cref="Unit"/>, valid when it parses (or is empty and optional) and passes
/// the box's own check.</summary>
public sealed partial class BallisticInput : ObservableObject
{
    readonly Func<double, bool> _ok;
    readonly bool _optional;
    readonly Func<string>? _hint;

    public BallisticInput(string text, string unit, Func<double, bool> ok, bool optional = false, Func<string>? hint = null) =>
        (_text, _unit, _ok, _optional, _hint) = (text, unit, ok, optional, hint);

    /// <summary>The unit label beside the box; changes with the app's units or a click on it.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Hint))] string _unit;

    /// <summary>A click on the unit beside the box: the next unit for this box only (a tester and Hackstock | Stefan);
    /// null for a box with no unit to switch.</summary>
    public IRelayCommand? ChangeUnit { get; internal set; }
    public bool HasUnitSwitch => ChangeUnit != null;

    /// <summary>What the box takes, in its unit ("Type a number from -60 to 80."): the box's tip and its
    /// description for a screen reader, so a red box says why without the colour.</summary>
    public string? Hint => _hint?.Invoke();

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Valid), nameof(Value))] string _text;

    /// <summary>The typed number, null when empty or invalid.</summary>
    public double? Value => FieldViewModel.TryParse(Text, out double v) && double.IsFinite(v) && _ok(v) ? v : null;

    public bool Valid => Value != null || _optional && string.IsNullOrWhiteSpace(Text);
}

/// <summary>A muzzle velocity source: the simulated load, a measured charge (average of its included shots) or Custom
/// (VelocityMs null: the box as typed).</summary>
public sealed record BallisticMvSource(string Text, double? VelocityMs);

/// <summary>One dope table row, formatted in the window's units; Subsonic when the bullet is below Mach 1 there.</summary>
public sealed record BallisticRow(string Range, string Drop, string ElevationMil, string ElevationMoa, string Wind,
    string WindageMil, string WindageMoa, string Velocity, string Energy, string Time, string Mach, bool Subsonic);

/// <summary>A point of the trajectory chart in display units: range, drop (negative = below the line of sight).</summary>
public sealed record BallisticPoint(double Range, double Drop, bool Subsonic);

/// <summary>Extras ▸ Ballistic calculator (ours: GRT has none; on Gordon's 2023 roadmap): a dope table for the load open
/// when it opened, from the exterior ballistics engine (Grt.Engine.Exterior, point mass, G1/G7). The bullet comes from
/// the load and may be edited here (never written back); the rifle, scope and conditions are app-wide
/// (<see cref="BallisticPrefs"/>). Recalculates on every change; an invalid input empties the table and says why.
/// Ranges in yd, drops in in, wind in mph, pressure in inHg and altitude in ft when the length unit is inches; m, mm,
/// m/s, hPa and m otherwise. Velocity, energy, temperature and the bullet's fields follow the unit table.</summary>
public sealed partial class BallisticViewModel : ObservableObject
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const int MaxRows = 1000;

    static readonly UnitDef Metre = new(Quantity.Length, "m", 1, 0);
    static readonly UnitDef Yard = new(Quantity.Length, "yd", Grt.Engine.Units.Yard, 0);
    static readonly UnitDef Foot = new(Quantity.Length, "ft", Grt.Engine.Units.Foot, 0);
    static readonly UnitDef Mps = new(Quantity.Velocity, "m/s", 1, 1);
    static readonly UnitDef Mph = new(Quantity.Velocity, "mph", 0.44704, 1);
    static readonly UnitDef HectoPascal = new(Quantity.Pressure, "hPa", 100, 1);
    static readonly UnitDef InHg = new(Quantity.Pressure, "inHg", 3386.389, 2);

    readonly XDocument _load;
    readonly Settings _settings;
    readonly BallisticPrefs _prefs;
    readonly IDialogs _dialogs;
    readonly string _name;
    /// <summary>The table's and chart's units: drop and wind in the app's length, velocity and energy as Results.</summary>
    UnitDef _drop, _vel, _energy;
    /// <summary>The unit each box with one shows now: its click choice, or the app's units for it.</summary>
    readonly Dictionary<string, UnitDef> _boxUnits = [];
    readonly Dictionary<string, UnitDef> _defaultUnits = [];
    UnitSet _appUnits;
    readonly double _loadPtC;
    readonly double? _simMs;
    readonly BallisticMvSource _custom;
    readonly Dictionary<double, double?> _ptDelta = new();
    readonly List<BallisticInput> _inputs = [];
    readonly Dictionary<BallisticInput, (string Text, double Si)> _shown = [];
    /// <summary>A box with a unit: its key (in <see cref="BallisticPrefs.Units"/>) and its text for an SI value in the unit it is in now.</summary>
    sealed record UnitBox(string Key, Func<double, string> Text);
    readonly Dictionary<BallisticInput, UnitBox> _unitBoxes = [];
    /// <summary>Set by <see cref="DocumentViewModel.NewBallistic"/>: the workspace's current units, read by <see cref="RefreshUnits"/>.</summary>
    public Func<UnitSet>? UnitsSource { get; init; }

    /// <summary>The muzzle velocity the last table was solved with (m/s, before a powder temperature correction).</summary>
    internal double MuzzleVelocityMs { get; private set; }
    /// <summary>"BNP1 model" (and a seeded Ba) when the muzzle speed comes from BNP1 mode, "" for GRT. A window keeps the model it
    /// opened with (its speed, and the powder-temperature steps from it, stay one model); reopen it after switching.</summary>
    public string ModelLabel { get; }
    public bool HasModelLabel => ModelLabel.Length > 0;
    BallisticCalcState _state;
    readonly BallisticCalcState _opened;
    bool _settingVelocity, _converting;

    /// <param name="stepKg">The selected ladder box's charge; null for the load's own.</param>
    public BallisticViewModel(LoadDocument doc, UnitSet units, Settings settings, double? stepKg, BallisticPrefs prefs,
        IDialogs dialogs)
    {
        (_settings, _prefs, _dialogs) = (settings, prefs, dialogs);
        var snapshot = doc.Snapshot();
        _load = stepKg is { } kg ? ObtTool.WithCharge(snapshot, kg) : snapshot;
        var (w, p) = GrtLoad.Parse(_load);
        _name = doc.Path is { } path ? Path.GetFileNameWithoutExtension(path) : doc.Caption;
        FileName = doc.Path is { } fp ? Path.GetFileName(fp) : doc.Caption + ".grtload";
        _loadPtC = p.pt;
        LoadHeader = HeaderOf(_name, new LoadDocument(_load), p.mc, units);

        bool imperial = PickUnits(units);
        _state = _opened = prefs.State ?? BallisticCalcState.Default(imperial);

        // muzzle velocity sources: the simulation, the measured charges, Custom
        var run = ObtTool.Run(_load, settings);
        ModelLabel = ResultView.ModelText(run.ModelLabel);   // the numbers below come from this model; _settings stays with it
        _simMs = ResultView.HasNumbers(run) && run.MuzzleVelocity > 0 ? run.MuzzleVelocity : null;
        var sources = new List<BallisticMvSource>();
        BallisticMvSource? sameMass = null;
        if (_simMs is { } sim) sources.Add(new(Strings.Format("Ballistic_MvSimulated", ResultView.Charge(p.mc, units)), sim));
        foreach (var tab in LoadAppendix.Read(new LoadDocument(_load)).OfType<MeasurementTab>())
            foreach (var c in tab.Charges)
            {
                if (c.Shots.Count(s => !s.Excluded && c.Velocity(s) is > 0) == 0) continue;
                if (ChargeStats.For(c, null)?.Velocity is not { Avg: > 0 } v) continue;
                var source = new BallisticMvSource(Strings.Format("Ballistic_MvMeasured", tab.Title, c.Name), v.Avg);
                sources.Add(source);
                if (sameMass == null && c.MassKg > 0 && Math.Abs(c.MassKg - p.mc) < ObtTool.SameChargeKg) sameMass = source;
            }
        _custom = new(Strings.Get("Ballistic_MvCustom"), null);
        sources.Add(_custom);
        Sources = sources;

        var ld = new LoadDocument(_load);
        double g1 = ld.GetNumber("projectile", "g1bc"), g7 = ld.GetNumber("projectile", "g7bc");
        static bool Pos(double v) => v > 0;
        static bool NonNeg(double v) => v >= 0;
        Func<string> pos = () => Strings.Get("Ballistic_HintPositive"), nonNeg = () => Strings.Get("Ballistic_HintNonNegative"),
            optional = () => Strings.Get("Ballistic_HintOptional");
        Func<string> InUnit(Func<UnitDef> unit, double lo, double hi) =>
            () => Strings.Format("Ballistic_HintRange", Hint(unit().FromBase(lo)), Hint(unit().FromBase(hi)));
        Func<string> Between(double lo, double hi) => () => Strings.Format("Ballistic_HintRange", Hint(lo), Hint(hi));
        Velocity = Add(new BallisticInput("", Label(U(KeyMv)), Pos, hint: pos));
        _unitBoxes[Velocity] = new(KeyMv, Speed);
        Velocity.ChangeUnit = new RelayCommand(() => CycleUnit(KeyMv));
        G1 = Add(new BallisticInput(g1 > 0 ? g1.ToString("0.###", Inv) : "", "", Pos, optional: true, optional));
        G7 = Add(new BallisticInput(g7 > 0 ? g7.ToString("0.###", Inv) : "", "", Pos, optional: true, optional));
        _useG7 = g7 > 0;
        (_databaseG1, _databaseG7) = (g1, g7);
        _bullet = $"{ld.Get("projectile", "mname")?.Trim()} {ld.Get("projectile", "pname")?.Trim()}".Trim();
        // a trued BC the load keeps for its projectile is flown from the start, in its own model
        if (LoadTruedBc.Read(ld) is { } trued)
        {
            _trued = trued;
            (trued.G7 ? G7 : G1).Text = BcTruingViewModel.Bc(trued.Bc);
            _useG7 = trued.G7;
        }
        TrueBcCommand = new AsyncRelayCommand(TrueBcAsync);
        SwitchBcCommand = new RelayCommand(SwitchBc);
        Weight = Box(KeyWeight, si => Show(U(KeyWeight), si, U(KeyWeight).Decimals, positive: true), w.mp, Pos, hint: pos);
        Diameter = Box(KeyDiameter, si => Show(U(KeyDiameter), si, U(KeyDiameter).Decimals, positive: true), w.Dbul, Pos, optional: true, optional);
        Length = Box(KeyLength, si => Show(U(KeyLength), si, U(KeyLength).Decimals, positive: true), w.gLen, Pos, optional: true, optional);
        Twist = Box(KeyTwist, si => Show(U(KeyTwist), si, U(KeyTwist).Decimals, positive: true), w.twistlen / 1000, Pos, optional: true, optional);
        PowderTemp = Box(KeyPowderTemp, si => Show(U(KeyPowderTemp), si, 1), _loadPtC, v => U(KeyPowderTemp).ToBase(v) is >= -60 and <= 80,
            hint: InUnit(() => U(KeyPowderTemp), -60, 80));
        _twistRightHand = _state.TwistRightHand;
        _powderTempCorrection = _state.PowderTempCorrection;

        var s = _state;
        SightHeight = Box(KeySight, si => Show(U(KeySight), si, U(KeySight).Decimals - 1), s.SightHeightM, v => v >= 0 && U(KeySight).ToBase(v) <= 1,
            hint: InUnit(() => U(KeySight), 0, 1));
        Zero = Box(KeyZero, si => Show(U(KeyZero), si, 0), s.ZeroRangeM, Pos, hint: pos);
        RangeStart = Box(KeyFrom, si => Show(U(KeyFrom), si, 0), s.RangeStartM, NonNeg, hint: nonNeg);
        RangeStep = Box(KeyStep, si => Show(U(KeyStep), si, 0), s.RangeStepM, Pos, hint: pos);
        RangeMax = Box(KeyTo, si => Show(U(KeyTo), si, 0), s.RangeMaxM, NonNeg, hint: nonNeg);
        Temperature = Box(KeyAirTemp, si => Show(U(KeyAirTemp), si, 1), s.TemperatureC, v => U(KeyAirTemp).ToBase(v) is > -100 and < 100,
            hint: InUnit(() => U(KeyAirTemp), -100, 100));
        Pressure = Box(KeyPressure, si => Show(U(KeyPressure), si, U(KeyPressure).Decimals), s.PressurePa, v => U(KeyPressure).ToBase(v) is > 1 and <= 2e5,
            hint: () => Strings.Format("Ballistic_HintMax", Hint(U(KeyPressure).FromBase(2e5))));
        Altitude = Box(KeyAltitude, si => Show(U(KeyAltitude), si, 0), s.AltitudeM, v => U(KeyAltitude).ToBase(v) is >= -1000 and <= 20000,
            hint: InUnit(() => U(KeyAltitude), -1000, 20000));
        Humidity = Add(new BallisticInput(Show(UnitPct, s.HumidityPct, 0), "%", v => v is >= 0 and <= 100, hint: Between(0, 100)), s.HumidityPct);
        WindSpeed = Box(KeyWind, si => Show(U(KeyWind), si, 1), s.WindSpeedMs, NonNeg, hint: nonNeg);
        WindDirection = Add(new BallisticInput(DirectionText(s.WindDirectionDeg, s.WindClock), "", v => Math.Abs(v) <= 360, hint: Between(-360, 360)), s.WindDirectionDeg);
        Inclination = Add(new BallisticInput(Show(UnitDeg, s.InclinationDeg, 0), "°", v => v is >= -90 and <= 90, hint: Between(-90, 90)), s.InclinationDeg);
        Latitude = Add(new BallisticInput(Show(UnitDeg, s.LatitudeDeg, 1), "°", v => v is >= -90 and <= 90, hint: Between(-90, 90)), s.LatitudeDeg);
        Azimuth = Add(new BallisticInput(Show(UnitDeg, s.AzimuthDeg, 0), "°", v => Math.Abs(v) <= 360, hint: Between(-360, 360)), s.AzimuthDeg);
        _useAltitude = s.UseAltitude;
        _windClock = s.WindClock;
        _coriolis = s.Coriolis;
        _spinDrift = s.SpinDrift;
        _aeroJump = s.AeroJump;

        _selectedSource = sameMass ?? (_simMs != null ? sources[0] : _custom);
        ShowSourceVelocity(_selectedSource);
        Velocity.PropertyChanged += OnVelocityTyped;

        CopyTableCommand = new AsyncRelayCommand(CopyTableAsync, () => Rows.Count > 0);
        ExportCsvCommand = new AsyncRelayCommand(ExportCsvAsync, () => Rows.Count > 0);
        Columns = [.. ColumnKeys.Select(k => new BallisticColumn(k, ColumnTicked) { IsShown = k == ColumnKeys[0] || !prefs.HiddenColumns.Contains(k) })];
        NameColumns();
        Recalc();
    }

    /// <summary>The table's columns in order, as kept in <see cref="BallisticPrefs.HiddenColumns"/>; Range always shows.</summary>
    public static readonly IReadOnlyList<string> ColumnKeys =
        ["range", "drop", "elevMil", "elevMoa", "wind", "windMil", "windMoa", "velocity", "energy", "time", "mach"];

    static readonly string[] ColumnWidths = ["58", "62", "56", "58", "62", "56", "58", "62", "62", "52", "*"];

    /// <summary>Every column of the table, Range first.</summary>
    public IReadOnlyList<BallisticColumn> Columns { get; }

    /// <summary>The columns the Columns button can hide: all but Range.</summary>
    public IEnumerable<BallisticColumn> ColumnChoices => Columns.Skip(1);

    /// <summary>The table grid's widths: an unticked column is 0 wide.</summary>
    public string TableColumns => string.Join(",", Columns.Select((c, i) => c.IsShown || i == Columns.Count - 1 ? ColumnWidths[i] : "0"));

    void ColumnTicked()
    {
        if (Columns == null) return;   // still building
        foreach (var c in Columns)
            if (c.IsShown) _prefs.HiddenColumns.Remove(c.Key);
            else _prefs.HiddenColumns.Add(c.Key);
        OnPropertyChanged(nameof(TableColumns));
    }

    void NameColumns()
    {
        if (Columns == null) return;
        var headers = Headers;
        for (var i = 0; i < Columns.Count; i++) Columns[i].Name = headers[i].Replace('\n', ' ');
    }

    static readonly UnitDef UnitPct = new(Quantity.Length, "%", 1, 0), UnitDeg = new(Quantity.Length, "°", 1, 0);

    // the boxes' keys in BallisticPrefs.Units
    const string KeyMv = "mv", KeyWeight = "weight", KeyDiameter = "diameter", KeyLength = "length", KeyTwist = "twist",
        KeyPowderTemp = "powderTemp", KeySight = "sightHeight", KeyZero = "zero", KeyFrom = "rangeStart", KeyStep = "rangeStep",
        KeyTo = "rangeMax", KeyAirTemp = "temperature", KeyPressure = "pressure", KeyAltitude = "altitude", KeyWind = "windSpeed";

    static readonly UnitDef Centimetre = new(Quantity.Length, "cm", 0.01, 2);
    static readonly UnitDef KmPerHour = new(Quantity.Velocity, "km/h", 1 / 3.6, 1);
    static readonly UnitDef MmHg = new(Quantity.Pressure, "mmHg", 133.322387415, 1);

    /// <summary>The units a click on a box's unit goes through, in order (wrapping).</summary>
    static readonly Dictionary<string, UnitDef[]> UnitChoices = new()
    {
        [KeyMv] = [UnitCatalog.MetrePerSecond, UnitCatalog.FootPerSecond],
        [KeyWeight] = [UnitCatalog.Gram, UnitCatalog.Grain],
        [KeyDiameter] = [UnitCatalog.Millimetre, UnitCatalog.Inch],
        [KeyLength] = [UnitCatalog.Millimetre, UnitCatalog.Inch],
        [KeyTwist] = [UnitCatalog.Millimetre, UnitCatalog.Inch],
        [KeyPowderTemp] = [UnitCatalog.Celsius, UnitCatalog.Fahrenheit],
        [KeySight] = [UnitCatalog.Millimetre, Centimetre, UnitCatalog.Inch],
        [KeyZero] = [Metre, Yard],
        [KeyFrom] = [Metre, Yard],
        [KeyStep] = [Metre, Yard],
        [KeyTo] = [Metre, Yard],
        [KeyAirTemp] = [UnitCatalog.Celsius, UnitCatalog.Fahrenheit],
        [KeyPressure] = [HectoPascal, MmHg, InHg],
        [KeyAltitude] = [Metre, Foot],
        [KeyWind] = [Mps, KmPerHour, Mph],
    };

    /// <summary>The unit the box with this key shows now.</summary>
    UnitDef U(string key) => _boxUnits[key];

    /// <summary>The table's and chart's range: the Step box's unit, so the rows land on round numbers.</summary>
    UnitDef TableRange => U(KeyStep);

    /// <summary>The units the window shows for <paramref name="units"/> (a box clicked to another unit keeps it);
    /// true when the app's are the imperial ones.</summary>
    [MemberNotNull(nameof(_drop), nameof(_vel), nameof(_energy), nameof(_appUnits))]
    bool PickUnits(UnitSet units)
    {
        _appUnits = units;
        bool imperial = units[Quantity.Length] == UnitCatalog.Inch;
        UnitDef range = imperial ? Yard : Metre;
        _drop = imperial ? UnitCatalog.Inch : UnitCatalog.Millimetre;
        _vel = units.Result(Quantity.Velocity);   // Results ▸ Change units, like the summary
        _energy = units.Result(Quantity.Energy);
        _defaultUnits[KeyMv] = _vel;
        _defaultUnits[KeyWeight] = units["mp", Quantity.Mass];
        _defaultUnits[KeyDiameter] = units["Dbul", Quantity.Length];
        _defaultUnits[KeyLength] = units["glen", Quantity.Length];
        _defaultUnits[KeyTwist] = units["twistlen", Quantity.Length];
        _defaultUnits[KeyPowderTemp] = _defaultUnits[KeyAirTemp] = units["pt", Quantity.Temperature];
        _defaultUnits[KeySight] = _drop;
        _defaultUnits[KeyZero] = _defaultUnits[KeyFrom] = _defaultUnits[KeyStep] = _defaultUnits[KeyTo] = range;
        _defaultUnits[KeyPressure] = imperial ? InHg : HectoPascal;
        _defaultUnits[KeyAltitude] = imperial ? Foot : Metre;
        _defaultUnits[KeyWind] = imperial ? Mph : Mps;
        foreach (var (key, unit) in _defaultUnits)
            _boxUnits[key] = _prefs.Units.TryGetValue(key, out var symbol)
                && UnitChoices[key].FirstOrDefault(u => u.Symbol == symbol) is { } chosen ? chosen : unit;
        return imperial;
    }

    /// <summary>A click on a box's unit: that box, and only it, shows the next unit (a tester and Hackstock | Stefan);
    /// its value stays the same. Back at the app's unit for it, it follows the app's units again.</summary>
    void CycleUnit(string key)
    {
        var choices = UnitChoices[key];
        var next = choices[(Array.IndexOf(choices, U(key)) + 1) % choices.Length];
        if (next == _defaultUnits[key]) _prefs.Units.Remove(key);
        else _prefs.Units[key] = next.Symbol;
        Reunit(() => PickUnits(_appUnits));
    }

    /// <summary>The main window changed its units (View ▸ Units): every box, unit label, the table, chart and summary
    /// show them. A box still showing the text the tool filled in converts from the exact value behind it (so going
    /// back gives the same text); one the user typed converts from the number typed, which the solver then keeps; one
    /// holding refused text, or left empty, stays as it is.</summary>
    public void RefreshUnits()
    {
        if (UnitsSource?.Invoke() is { } units) Reunit(() => PickUnits(units));
    }

    /// <summary>Shows the boxes in the units <paramref name="pick"/> chooses, as <see cref="RefreshUnits"/> says.</summary>
    void Reunit(Action pick)
    {
        var si = new Dictionary<BallisticInput, double>();
        foreach (var (box, u) in _unitBoxes)
            if (_shown.TryGetValue(box, out var shown) && box.Text == shown.Text) si[box] = shown.Si;
            else if (box.Value is { } v) si[box] = U(u.Key).ToBase(v);
        pick();
        _converting = _settingVelocity = true;
        try
        {
            foreach (var (box, u) in _unitBoxes)
            {
                box.Unit = Label(U(u.Key));
                if (!si.TryGetValue(box, out var value)) continue;
                box.Text = u.Text(value);
                _shown[box] = (box.Text, value);
            }
        }
        finally { _converting = _settingVelocity = false; }
        foreach (var name in new[] { nameof(RangeUnit), nameof(DropUnit), nameof(VelocityUnit), nameof(EnergyUnit), nameof(Headers) })
            OnPropertyChanged(name);
        NameColumns();
        Recalc();
    }

    /// <summary>A box in a unit, shown from <paramref name="si"/>: while its text is as shown, the value behind it
    /// stays exactly <paramref name="si"/> (a rounded display never changes it).</summary>
    BallisticInput Box(string key, Func<double, string> text, double si, Func<double, bool> ok, bool optional = false,
        Func<string>? hint = null)
    {
        var input = new BallisticInput(text(si), Label(U(key)), ok, optional, hint) { ChangeUnit = new RelayCommand(() => CycleUnit(key)) };
        _unitBoxes[input] = new(key, text);
        return Add(input, si);
    }

    /// <summary>A box shown from <paramref name="si"/>: while its text is as shown, the saved value stays exactly
    /// <paramref name="si"/> (a rounded display never changes it).</summary>
    BallisticInput Add(BallisticInput input, double si)
    {
        _shown[input] = (input.Text, si);
        return Add(input);
    }

    BallisticInput Add(BallisticInput input)
    {
        _inputs.Add(input);
        input.PropertyChanged += OnInputChanged;
        return input;
    }

    /// <summary>The unit label beside a box: °C for the stored "Cel".</summary>
    static string Label(UnitDef u) => u == UnitCatalog.Celsius ? "°C" : u.Label;

    /// <summary>A limit in a box's hint, as the boxes show numbers.</summary>
    static string Hint(double v) => Math.Round(v, 2).ToString("0.##", Inv);

    static string Show(UnitDef u, double si, int decimals, bool positive = false) =>
        positive && !(si > 0) ? "" : u.FromBase(si).ToString(decimals <= 0 ? "0" : "0." + new string('#', decimals), Inv);

    /// <summary>The velocity box's text for <paramref name="ms"/>.</summary>
    string Speed(double ms) => U(KeyMv).FromBase(ms).ToString(U(KeyMv).Decimals == 0 ? "0" : "0.0", Inv);

    /// <summary>The direction box: a clock hour (12 = head wind, 3 = from the right) or degrees.</summary>
    static string DirectionText(double deg, bool clock) =>
        clock ? ((deg / 30 % 12 + 12) % 12 is var h && h == 0 ? 12 : h).ToString("0.#", Inv) : deg.ToString("0.#", Inv);

    public string FileName { get; }

    /// <summary>Which load the chart and table are for: its name, cartridge, bullet, powder (lot) and charge (the ladder
    /// box's when opened on one). Shown above the inputs and put above the table when it's copied or exported, so
    /// printed or saved tables of several loads can be told apart.</summary>
    public string LoadHeader { get; }

    internal static string HeaderOf(string name, LoadDocument ld, double chargeKg, UnitSet units)
    {
        static string Join(params string?[] parts) => string.Join(" ", parts.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));
        var bullet = ld.Get("projectile", "ProjectileName") is { Length: > 0 } pn ? pn.Trim() : Join(ld.Get("projectile", "mname"), ld.Get("projectile", "pname"));
        var powder = Join(ld.Get("propellant", "mname"), ld.Get("propellant", "pname"));
        if (powder.Length > 0 && ld.Get("propellant", "lotid") is { } lot && !string.IsNullOrWhiteSpace(lot)) powder += $" ({lot.Trim()})";
        if (chargeKg > 0) powder = Join(powder, ResultView.Charge(chargeKg, units));
        var parts = new[] { ld.Get("caliber", "CaliberName")?.Trim(), bullet, powder }.Where(x => !string.IsNullOrEmpty(x)).ToList();
        return parts.Count == 0 ? name : name + ":  " + string.Join("  ·  ", parts);
    }

    public string RangeUnit => TableRange.Label;
    public string DropUnit => _drop.Label;
    public string VelocityUnit => _vel.Label;
    public string EnergyUnit => _energy.Label;

    public IReadOnlyList<BallisticMvSource> Sources { get; }
    public BallisticInput Velocity { get; }
    public BallisticInput G1 { get; }
    public BallisticInput G7 { get; }
    public BallisticInput Weight { get; }
    public BallisticInput Diameter { get; }
    public BallisticInput Length { get; }
    public BallisticInput Twist { get; }
    public BallisticInput PowderTemp { get; }
    public BallisticInput SightHeight { get; }
    public BallisticInput Zero { get; }
    public BallisticInput RangeStart { get; }
    public BallisticInput RangeStep { get; }
    public BallisticInput RangeMax { get; }
    public BallisticInput Temperature { get; }
    public BallisticInput Pressure { get; }
    public BallisticInput Altitude { get; }
    public BallisticInput Humidity { get; }
    public BallisticInput WindSpeed { get; }
    public BallisticInput WindDirection { get; }
    public BallisticInput Inclination { get; }
    public BallisticInput Latitude { get; }
    public BallisticInput Azimuth { get; }

    [ObservableProperty] BallisticMvSource _selectedSource;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(UseG1))] bool _useG7;
    [ObservableProperty] bool _twistRightHand;
    [ObservableProperty] bool _powderTempCorrection;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(UsePressure))] bool _useAltitude;
    [ObservableProperty] bool _windClock;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(WindNoteShown))] bool _coriolis;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(WindNoteShown))] bool _spinDrift;

    /// <summary>The note under the table: the wind columns carry spin drift and Coriolis, so they
    /// aren't zero in still air while either is on.</summary>
    public bool WindNoteShown => SpinDrift || Coriolis;
    [ObservableProperty] bool _aeroJump;

    /// <summary>The other radio buttons' side.</summary>
    public bool UseG1 { get => !UseG7; set => UseG7 = !value; }
    public bool UsePressure { get => !UseAltitude; set => UseAltitude = !value; }

    [ObservableProperty] IReadOnlyList<BallisticRow> _rows = [];
    [ObservableProperty] IReadOnlyList<BallisticPoint> _points = [];
    [ObservableProperty] string _summary = "";
    [ObservableProperty] string _message = "";

    public IAsyncRelayCommand CopyTableCommand { get; }
    public IAsyncRelayCommand ExportCsvCommand { get; }

    /// <summary>Puts text on the system clipboard; set by the window.</summary>
    public Func<string, Task>? CopyText { get; set; }

    partial void OnSelectedSourceChanged(BallisticMvSource value)
    {
        if (value is null) { SelectedSource = _custom; return; }   // a cleared ComboBox selection means Custom
        ShowSourceVelocity(value);
        Recalc();
    }

    void ShowSourceVelocity(BallisticMvSource source)
    {
        if (source.VelocityMs is not { } ms) return;   // Custom keeps the box as it is
        _settingVelocity = true;
        try
        {
            Velocity.Text = Speed(ms);
            _shown[Velocity] = (Velocity.Text, ms);   // the solver gets the exact value, not the rounded display
        }
        finally { _settingVelocity = false; }
    }

    /// <summary>Typing a velocity makes it Custom.</summary>
    void OnVelocityTyped(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BallisticInput.Text) && !_settingVelocity && SelectedSource != _custom)
            SelectedSource = _custom;
    }

    /// <summary>Switching clock ↔ degrees converts the direction box.</summary>
    partial void OnWindClockChanged(bool value)
    {
        if (WindDirection.Value is { } v)
        {
            _converting = true;
            double deg = _shown.TryGetValue(WindDirection, out var shown) && WindDirection.Text == shown.Text ? shown.Si : value ? v : v * 30;
            try
            {
                WindDirection.Text = DirectionText(deg, value);
                _shown[WindDirection] = (WindDirection.Text, deg);
            }
            finally { _converting = false; }
        }
        Recalc();
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(UseG7) or nameof(TwistRightHand) or nameof(PowderTempCorrection) or nameof(UseAltitude)
            or nameof(Coriolis) or nameof(SpinDrift) or nameof(AeroJump))
            Recalc();
    }

    void OnInputChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BallisticInput.Text) && !_converting) Recalc();
    }

    /// <summary>The direction in degrees (from, clockwise from 12 o'clock).</summary>
    double? DirectionDeg => WindDirection.Value is { } v ? (WindClock ? v * 30 : v) : null;

    /// <summary>The rifle and conditions as they are now: a box that is not valid keeps its last good value.</summary>
    BallisticCalcState CurrentState()
    {
        var s = _state;
        double Si(BallisticInput i, UnitDef u, double old) =>
            _shown.TryGetValue(i, out var shown) && i.Text == shown.Text ? shown.Si : i.Value is { } v ? u.ToBase(v) : old;
        double Plain(BallisticInput i, double old) => Si(i, UnitPct, old);
        double? dir = _shown.TryGetValue(WindDirection, out var d0) && WindDirection.Text == d0.Text ? d0.Si : DirectionDeg;
        return s with
        {
            SightHeightM = Si(SightHeight, U(KeySight), s.SightHeightM), ZeroRangeM = Si(Zero, U(KeyZero), s.ZeroRangeM),
            RangeStartM = Si(RangeStart, U(KeyFrom), s.RangeStartM), RangeStepM = Si(RangeStep, U(KeyStep), s.RangeStepM),
            RangeMaxM = Si(RangeMax, U(KeyTo), s.RangeMaxM), TemperatureC = Si(Temperature, U(KeyAirTemp), s.TemperatureC),
            UseAltitude = UseAltitude, PressurePa = Si(Pressure, U(KeyPressure), s.PressurePa),
            AltitudeM = Si(Altitude, U(KeyAltitude), s.AltitudeM), HumidityPct = Plain(Humidity, s.HumidityPct),
            WindSpeedMs = Si(WindSpeed, U(KeyWind), s.WindSpeedMs), WindDirectionDeg = dir ?? s.WindDirectionDeg,
            WindClock = WindClock, InclinationDeg = Plain(Inclination, s.InclinationDeg), Coriolis = Coriolis,
            LatitudeDeg = Plain(Latitude, s.LatitudeDeg), AzimuthDeg = Plain(Azimuth, s.AzimuthDeg),
            SpinDrift = SpinDrift, AeroJump = AeroJump, TwistRightHand = TwistRightHand, PowderTempCorrection = PowderTempCorrection,
        };
    }

    /// <summary>The engine's muzzle velocity change for the powder temperature box against the load's own (both runs of
    /// the interior engine); null when either run has no result.</summary>
    double? PowderTempDelta(double tempC)
    {
        if (Math.Abs(tempC - _loadPtC) < 1e-9) return 0;
        if (_ptDelta.TryGetValue(tempC, out var cached)) return cached;
        double? delta = null;
        if (_simMs is { } baseMs)
        {
            var doc = new LoadDocument(new XDocument(_load));
            doc.Set("propellant", "pt", LoadDocument.Format(tempC), "Cel", "decimal");
            var r = ObtTool.Run(doc.Xml, _settings);
            if (ResultView.HasNumbers(r) && r.MuzzleVelocity > 0) delta = r.MuzzleVelocity - baseMs;
        }
        return _ptDelta[tempC] = delta;
    }

    void Fail(string key)
    {
        Rows = [];
        Points = [];
        Summary = "";
        Message = Strings.Get(key);
        CopyTableCommand?.NotifyCanExecuteChanged();
        ExportCsvCommand?.NotifyCanExecuteChanged();
    }

    /// <summary>The table, chart and summary for the inputs as they are; the message line when they can't be used.</summary>
    void Recalc()
    {
        if (CopyTableCommand == null) return;   // still building
        _state = CurrentState();
        if (_prefs.State != null || _state != _opened) _prefs.State = _state;
        NotifyTrued();
        var bc = UseG7 ? G7 : G1;
        if (_inputs.Any(i => !i.Valid && !Unused(i)) || bc.Value == null || Velocity.Value == null)
        {
            Fail(bc.Value == null && bc.Valid ? "Ballistic_NeedBc" : "Ballistic_Invalid");
            return;
        }
        var s = _state;
        double start = s.RangeStartM, step = s.RangeStepM, max = s.RangeMaxM;
        if (max < start) { Fail("Ballistic_Invalid"); return; }
        // Count first: at huge values start + i*step stops moving, and !(<=) also catches NaN/infinity.
        double count = Math.Floor((max - start) / step + 1e-9) + 1;
        if (!(count <= MaxRows)) { Fail("Ballistic_TooManyRows"); return; }
        var ranges = new List<double>((int)count);
        for (int i = 0; i < (int)count; i++) ranges.Add(start + i * step);

        double mv = TypedVelocity();
        MuzzleVelocityMs = mv;
        if (FlownVelocity(mv) is not { } flown) { Fail("Ballistic_NoPowderTemp"); return; }
        mv = flown;
        var (massKg, dia, len, twist) = Projectile();

        Ext.TrajectorySolution solution;
        Ext.Atmosphere air;
        try
        {
            air = Air(s);
            var drag = UseG7 ? Ext.StandardDrag.G7(bc.Value.Value) : Ext.StandardDrag.G1(bc.Value.Value);
            solution = new Ext.Solver().Solve(Shot(drag, mv, s, ranges, air));
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            Fail("Ballistic_NoSolution");
            return;
        }

        string F(double v, int decimals)
        {
            string t = v.ToString(decimals <= 0 ? "0" : "0." + new string('0', decimals), Inv);
            return t[0] == '-' && t.AsSpan(1).Trim("0.").IsEmpty ? t[1..] : t;   // -0.0 rounds to nothing: 0.0
        }
        int dropDec = _drop == UnitCatalog.Inch ? 1 : 0;
        Rows = solution.Rows.Select(r => new BallisticRow(
            F(TableRange.FromBase(r.RangeM), 0), F(_drop.FromBase(r.DropM), dropDec), F(r.ElevationMil, 2), F(r.ElevationMoa, 2),
            F(_drop.FromBase(r.WindM), dropDec), F(r.WindageMil, 2), F(r.WindageMoa, 2),
            F(_vel.FromBase(r.Velocity), _vel.Decimals == 0 ? 0 : 1), F(_energy.FromBase(r.EnergyJ), 0), F(r.TimeOfFlight, 3),
            r.Supersonic ? F(r.Mach, 2) : Strings.Format("Ballistic_Subsonic", F(r.Mach, 2)), !r.Supersonic)).ToList();
        Points = solution.Rows.Select(r => new BallisticPoint(TableRange.FromBase(r.RangeM), _drop.FromBase(r.DropM), !r.Supersonic)).ToList();

        var parts = new List<string>
        {
            Strings.Format("Ballistic_SummaryMv", F(_vel.FromBase(mv), _vel.Decimals == 0 ? 0 : 1), _vel.Label),
            Strings.Format("Ballistic_SummaryZero", F(Ext.Units.RadToMil(solution.ZeroAngleRad), 2), F(Ext.Units.RadToMoa(solution.ZeroAngleRad), 2)),
        };
        if (dia is { } d1 && len is { } l1 && twist is { } t1)
            parts.Add(Strings.Format("Ballistic_SummarySg", F(Ext.Stability.MillerSg(massKg, d1, l1, t1, mv, air), 2)));
        if (solution.Rows.Count < ranges.Count) parts.Add(Strings.Get("Ballistic_SummaryShort"));
        Summary = string.Join("   ·   ", parts);
        Message = "";
        CopyTableCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    /// <summary>A box the inputs as they are don't use: pressure or altitude (the other one is used), latitude and azimuth
    /// without Coriolis, the powder temperature without its correction.</summary>
    bool Unused(BallisticInput i) => (i == Pressure && UseAltitude) || (i == Altitude && !UseAltitude)
        || ((i == Latitude || i == Azimuth) && !Coriolis) || (i == PowderTemp && !PowderTempCorrection);

    /// <summary>The velocity box's muzzle velocity (m/s): the exact value behind the text while it is as shown.</summary>
    double TypedVelocity() =>
        _shown.TryGetValue(Velocity, out var mvShown) && Velocity.Text == mvShown.Text ? mvShown.Si : U(KeyMv).ToBase(Velocity.Value!.Value);

    /// <summary>The muzzle velocity flown: <paramref name="typed"/>, with the powder temperature step when that is ticked;
    /// null when the interior engine has no result for the step.</summary>
    double? FlownVelocity(double typed) =>
        !PowderTempCorrection ? typed : PowderTempDelta(U(KeyPowderTemp).ToBase(PowderTemp.Value!.Value)) is { } d ? typed + d : null;

    /// <summary>The bullet's mass (kg), and its diameter, length and the twist (m) when given (the length estimated when
    /// only it is missing).</summary>
    (double MassKg, double? Dia, double? Len, double? Twist) Projectile()
    {
        double massKg = U(KeyWeight).ToBase(Weight.Value!.Value);
        double? dia = Diameter.Value is { } dv ? U(KeyDiameter).ToBase(dv) : null;
        double? twist = Twist.Value is { } tv ? U(KeyTwist).ToBase(tv) : null;
        double? len = Length.Value is { } lv ? U(KeyLength).ToBase(lv) : dia is { } d0 && twist != null ? Ext.BulletLength.EstimateM(massKg, d0) : null;
        return (massKg, dia, len, twist);
    }

    static Ext.Atmosphere Air(BallisticCalcState s) =>
        new(Ext.Units.CelsiusToKelvin(s.TemperatureC), s.StationPressurePa, s.HumidityPct / 100);

    /// <summary>The engine's shot for the boxes as they are, flying <paramref name="drag"/> from <paramref name="mv"/>.</summary>
    Ext.ShotInputs Shot(Ext.IDragModel drag, double mv, BallisticCalcState s, IReadOnlyList<double> ranges, Ext.Atmosphere air)
    {
        var (massKg, dia, len, twist) = Projectile();
        double dir = s.WindDirectionDeg * Math.PI / 180;
        return new Ext.ShotInputs
        {
            DragModel = drag,
            MuzzleVelocity = mv,
            SightHeight = s.SightHeightM,
            ZeroRange = s.ZeroRangeM,
            MassKg = massKg,
            Ranges = ranges,
            Atmosphere = air,
            Wind = new Ext.Vec3(-s.WindSpeedMs * Math.Cos(dir), 0, -s.WindSpeedMs * Math.Sin(dir)),
            BulletDiameterM = dia,
            BulletLengthM = len,
            TwistRateMPerTurn = twist,
            TwistRightHand = TwistRightHand,
            LatitudeDeg = Coriolis ? s.LatitudeDeg : null,
            AzimuthDeg = Coriolis ? s.AzimuthDeg : null,
            InclinationDeg = s.InclinationDeg,
            EnableSpinDrift = SpinDrift,
            EnableAeroJump = AeroJump,
            EnableCoriolis = Coriolis,
        };
    }

    // ── trued BC ────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Set by <see cref="DocumentViewModel.NewBallistic"/>: keeps a trued BC in the load (and, when asked, adds
    /// a copy of the bullet with it to the user's projectiles); false when it could not be kept. Without it a trued BC is
    /// used in this window only.</summary>
    public Func<TruedBc, bool, Task<bool>>? SaveTrued { get; init; }

    /// <summary>The load's own BCs (its projectile's g1bc and g7bc, 0 when none): the database's, never changed here.</summary>
    readonly double _databaseG1, _databaseG7;
    readonly string _bullet;
    TruedBc? _trued;

    public IAsyncRelayCommand TrueBcCommand { get; }
    public IRelayCommand SwitchBcCommand { get; }

    /// <summary>The load has a trued BC for its projectile.</summary>
    public bool HasTrued => _trued != null;

    /// <summary>The trued BC is the one flown now: its model is picked and its box holds it.</summary>
    public bool UsingTrued => _trued is { } t && UseG7 == t.G7 && (t.G7 ? G7 : G1).Value is { } v && Math.Abs(v - t.Bc) < 5e-5;

    /// <summary>The line under the BC boxes: which trued BC the load has, how and when it was trued, and whether it is flown.</summary>
    public string TruedNote => _trued is not { } t ? ""
        : Strings.Format(UsingTrued ? "Ballistic_TruedInUse" : "Ballistic_TruedNotInUse", t.Model, BcTruingViewModel.Bc(t.Bc),
            Strings.Get(t.Method == LoadTruedBc.Drops ? "Ballistic_TruedFromDrops" : "Ballistic_TruedFromSpeeds"), t.Date);

    /// <summary>The button beside <see cref="TruedNote"/>: back to the database BC, or to the trued one.</summary>
    public string SwitchBcText => Strings.Get(UsingTrued ? "Ballistic_UseDatabaseBc" : "Ballistic_UseTruedBc");

    void NotifyTrued()
    {
        OnPropertyChanged(nameof(HasTrued));
        OnPropertyChanged(nameof(UsingTrued));
        OnPropertyChanged(nameof(TruedNote));
        OnPropertyChanged(nameof(SwitchBcText));
    }

    static string BcText(double bc) => bc > 0 ? bc.ToString("0.###", Inv) : "";

    /// <summary>The BC boxes and the model: the trued BC in its model's box and that model picked, the other box as the
    /// load has it; or both as the load has them, G7 picked when the load has a G7 BC (as the window opens).</summary>
    void ShowBc(bool trued)
    {
        var t = trued ? _trued : null;
        G1.Text = t is { G7: false } ? BcTruingViewModel.Bc(t.Bc) : BcText(_databaseG1);
        G7.Text = t is { G7: true } ? BcTruingViewModel.Bc(t.Bc) : BcText(_databaseG7);
        UseG7 = t?.G7 ?? _databaseG7 > 0;
        NotifyTrued();
    }

    void SwitchBc() => ShowBc(!UsingTrued);

    /// <summary>The calculator's shot for truing: the boxes as they are, whatever the BC boxes and the table's ranges
    /// hold (the truing sets both); null when another box can't be used.</summary>
    internal Ext.ShotInputs? TruingShot()
    {
        if (_inputs.Any(i => !i.Valid && !Unused(i) && i != G1 && i != G7 && i != RangeStart && i != RangeStep && i != RangeMax)
            || Velocity.Value == null || Weight.Value == null)
            return null;
        var s = CurrentState();
        if (FlownVelocity(TypedVelocity()) is not { } mv) return null;
        try { return Shot(Ext.StandardDrag.G1(0.5), mv, s, [], Air(s)); }
        catch (ArgumentException) { return null; }
    }

    /// <summary>True the BC…: the truing window on the calculator's shot; Keep in load keeps the found BC in the load
    /// (<see cref="SaveTrued"/>) and flies it here.</summary>
    async Task TrueBcAsync()
    {
        var vm = new BcTruingViewModel(TruingShot, UseG7, _databaseG1, _databaseG7, U(KeyZero), U(KeyMv), _bullet, SaveTrued != null);
        if (!await _dialogs.ShowBcTruingAsync(vm) || vm.Result is not { } trued) return;
        if (SaveTrued != null && !await SaveTrued(trued, vm.AddToUserDb)) return;
        _trued = trued;
        ShowBc(true);
    }

    /// <summary>The table's column headings, with the units.</summary>
    public IReadOnlyList<string> Headers =>
    [
        Strings.Format("Ballistic_ColRange", RangeUnit), Strings.Format("Ballistic_ColDrop", DropUnit),
        Strings.Get("Ballistic_ColElevMil"), Strings.Get("Ballistic_ColElevMoa"), Strings.Format("Ballistic_ColWind", DropUnit),
        Strings.Get("Ballistic_ColWindMil"), Strings.Get("Ballistic_ColWindMoa"), Strings.Format("Ballistic_ColVelocity", VelocityUnit),
        Strings.Format("Ballistic_ColEnergy", EnergyUnit), Strings.Get("Ballistic_ColTime"), Strings.Get("Ballistic_ColMach"),
    ];

    /// <summary>The table as text: the load header and the summary line, a blank line, the headings, then one line per row, cells split by <paramref name="separator"/>
    /// (subsonic Mach cells carry the marker); only the ticked columns.</summary>
    public string TableText(char separator)
    {
        var shown = Enumerable.Range(0, Columns.Count).Where(i => Columns[i].IsShown).ToArray();
        string Line(IReadOnlyList<string> cells) => string.Join(separator, shown.Select(i => cells[i]));
        var sb = new StringBuilder();
        string Cell(string text) => separator == ',' ? "\"" + text.Replace("\"", "\"\"") + "\"" : text;
        sb.Append(Cell(LoadHeader)).Append('\n');   // which load the table is for
        if (Summary.Length > 0) sb.Append(Cell(Summary)).Append('\n');
        sb.Append('\n');
        sb.Append(Line(Headers)).Append('\n');
        foreach (var r in Rows)
            sb.Append(Line([r.Range, r.Drop, r.ElevationMil, r.ElevationMoa, r.Wind, r.WindageMil, r.WindageMoa,
                r.Velocity, r.Energy, r.Time, r.Mach])).Append('\n');
        return sb.ToString();
    }

    async Task CopyTableAsync()
    {
        if (CopyText != null && Rows.Count > 0) await CopyText(TableText('\t'));
    }

    async Task ExportCsvAsync()
    {
        if (Rows.Count == 0) return;
        var path = await _dialogs.SaveExportAsync(_name + " ballistics.csv", "csv");
        if (path == null) return;
        try { AtomicFile.WriteAllText(path, TableText(','), new UTF8Encoding(false)); }
        catch (Exception e) when (e is not OperationCanceledException) { await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message)); }
    }
}
