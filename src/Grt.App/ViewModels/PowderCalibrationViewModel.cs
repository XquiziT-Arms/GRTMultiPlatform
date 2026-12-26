// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Fields;
using Grt.App.Services;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>Extras ▸ Powder Calibration's load files, one list for the app and kept in the session.</summary>
public sealed class CalibrationPrefs
{
    public List<string> Files { get; set; } = [];

    /// <summary>"Remember my settings": the window opens with <see cref="Settings"/> instead of its
    /// own first settings (the lock boxes, Fit with and the pressure weight as the group set them). Off at first.</summary>
    public bool Remember { get; set; }

    /// <summary>The settings kept while <see cref="Remember"/> is ticked; null when it is not.</summary>
    public CalibrationSettings? Settings { get; set; }

    /// <summary>The list was changed in the window (files added, removed or cleared): the app writes the session at
    /// once, so a Clear stays cleared even when GMP does not close normally.</summary>
    public Action? Changed { get; set; }
}

/// <summary>A load file in the calibration list: its measured charges, and whether they take part.</summary>
public sealed partial class CalibrationFileNode : ObservableObject
{
    readonly Action _changed;

    public CalibrationFileNode(CalibrationFile file, Action changed) => (File, _changed) = (file, changed);

    public CalibrationFile File { get; }
    public string Path => File.Path;
    public string Name => System.IO.Path.GetFileNameWithoutExtension(File.Path);

    [ObservableProperty] bool _isChecked = true;

    partial void OnIsCheckedChanged(bool value) => _changed();

    /// <summary>The charges (by their place in <see cref="CalibrationFile.Charges"/>) unticked in the offsets list.</summary>
    public ISet<int> OffCharges { get; init; } = new HashSet<int>();

    /// <summary>The file for a run: its charges marked on or off.</summary>
    public CalibrationFile ForRun() => OffCharges.Count == 0 ? File
        : File with { Charges = [.. File.Charges.Select((c, i) => c with { Off = OffCharges.Contains(i) })] };
}

/// <summary>A powder (maker + name) and its files. Ticking it ticks all its files.</summary>
public sealed partial class CalibrationPowderNode(PowderName key) : ObservableObject
{
    public PowderName Key { get; } = key;
    public string Name => Key.ToString();
    public ObservableCollection<CalibrationFileNode> Files { get; } = [];

    public bool IsChecked
    {
        get => Files.All(f => f.IsChecked);
        set
        {
            foreach (var f in Files) f.IsChecked = value;
            OnPropertyChanged();
        }
    }

    /// <summary>A file was ticked or unticked: the powder's own tick may change.</summary>
    internal void TickChanged() => OnPropertyChanged(nameof(IsChecked));
}

/// <summary>One row of the model table. Every row can be typed, as in GRT; the fit's Ba, a0, z1 and z2 can also
/// be locked.</summary>
public sealed partial class CalibrationParam : ObservableObject
{
    readonly PowderCalibrationViewModel _vm;
    bool _showing;

    internal CalibrationParam(PowderCalibrationViewModel vm, string name) =>
        (_vm, Name) = (vm, name);

    public string Name { get; }
    /// <summary>A parameter the fit moves, so it has a lock box; Qex, pc and pcd too, ticked at first.</summary>
    public bool Lockable => PowderCalibrationFit.Fitted.Contains(Name) || PowderCalibrationFit.OptIn.Contains(Name);

    /// <summary>pc and pcd have a unit picker (easier in metric than imperial); it sets the app's unit
    /// for that value, as a click on its unit in the load window does.</summary>
    public bool HasUnitChoice => Name is "pc" or "pcd";
    public IReadOnlyList<string> UnitChoices { get; } = [.. UnitCatalog.For(Quantity.Density).Select(u => u.Label)];

    /// <summary>The picked unit's place in <see cref="UnitChoices"/>.</summary>
    public int UnitIndex
    {
        get => HasUnitChoice ? UnitCatalog.For(Quantity.Density).ToList().IndexOf(_vm.Units[Name, Quantity.Density]) : -1;
        set
        {
            var all = UnitCatalog.For(Quantity.Density).ToList();
            if (!HasUnitChoice || _showing || value < 0 || value >= all.Count || all[value] == _vm.Units[Name, Quantity.Density]) return;
            _vm.SetUnit(Name, all[value]);
        }
    }

    [ObservableProperty] string _text = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowsUnitText))] string _unit = "";
    /// <summary>The unit is shown as text (pt); pc and pcd show their picker instead.</summary>
    public bool ShowsUnitText => !HasUnitChoice && Unit.Length > 0;
    [ObservableProperty] bool _isLocked;
    /// <summary>The range the window keeps this value in (the fitted values only): a tooltip and a slider.</summary>
    [ObservableProperty] bool _hasRange;
    [ObservableProperty] double _minimum;
    [ObservableProperty] double _maximum = 1;
    [ObservableProperty] double _sliderValue;
    /// <summary>Arrow-key step of the slider; Page Up/Down moves ten.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LargeStep))] double _smallStep = 0.01;
    public double LargeStep => 10 * SmallStep;
    [ObservableProperty] string _tip = Strings.Get("Calibration_NoRange");

    /// <summary>The app's unit for pc and pcd (density) and pt (temperature), as the load window shows them;
    /// null for the rest, which are shown and typed as stored.</summary>
    internal static UnitDef? UnitOf(string name, UnitSet units) => name switch
    {
        "pc" or "pcd" => units[name, Quantity.Density],
        "pt" => units[name, Quantity.Temperature],
        _ => null,
    };

    /// <summary>Shows the model's value without committing it back.</summary>
    internal void Show(PowderModel? m)
    {
        _showing = true;
        var u = UnitOf(Name, _vm.Units);
        Unit = u == null ? "" : u == UnitCatalog.Celsius ? "°C" : u.Label;
        double shown = m == null ? 0 : u?.FromBase(m.Get(Name)) ?? m.Get(Name);
        Text = m == null ? ""
            : FieldCatalog.IsConstant(Name) ? FieldCatalog.ShowConstant(shown, CultureInfo.CurrentCulture)   // k, Ba, a0 at most 5 decimals
            : shown.ToString("G6", CultureInfo.CurrentCulture);
        if (m != null && PowderCalibrationFit.Range(Name, m) is var (min, max))
        {
            // the slider moves in the unit shown (pc, pcd); the rest have no unit
            double D(double v) => u?.FromBase(v) ?? v;
            (HasRange, Minimum, Maximum, SliderValue) = (true, D(min), D(max), D(Math.Clamp(m.Get(Name), min, max)));
            var step = PowderCalibrationFit.Step(Name) ?? (max - min) / 100;
            SmallStep = u == null ? step : step / u.Factor;
            Tip = Strings.Format("Calibration_Range", D(min).ToString("G6", CultureInfo.CurrentCulture), D(max).ToString("G6", CultureInfo.CurrentCulture));
        }
        else
        {
            HasRange = false;
            // the offsets run each file at its own powder temperature; only Apply to files uses this one
            Tip = Strings.Get(Name == "pt" ? "Calibration_PtTip" : "Calibration_NoRange");
        }
        if (HasUnitChoice) OnPropertyChanged(nameof(UnitIndex));
        _showing = false;
    }

    partial void OnTextChanged(string value)
    {
        if (_showing || _vm.Model is not { } m) return;
        if (!FieldViewModel.TryParse(value, out var v)) return;   // "." or "," like every other field
        if (UnitOf(Name, _vm.Units) is { } u) v = u.ToBase(v);
        _vm.EditModel(PowderCalibrationFit.Clamp(m.With(Name, v)));
    }

    partial void OnSliderValueChanged(double value)
    {
        if (_showing || !HasRange || _vm.Model is not { } m || !double.IsFinite(value)) return;
        if (UnitOf(Name, _vm.Units) is { } u) value = u.ToBase(value);
        _vm.EditModel(PowderCalibrationFit.Clamp(m.With(Name, value)));
    }

    partial void OnIsLockedChanged(bool value)
    {
        if (value) _vm.Locked.Add(Name); else _vm.Locked.Remove(Name);
        _vm.UpdateWarnings();   // Qex, pc or pcd unlocked without pressures
        _vm.SettingsChanged();
    }
}

/// <summary>A warning in the warnings column: a load's data-rule warnings (both models), or one about the fit's values
/// (Label names them; Gordon's model only).</summary>
public sealed record CalibrationWarning(string Label, string Text);

/// <summary>Extras ▸ Powder Calibration.. (Gordon's Specialist "Powder-Model Analysis &amp; Calibration", spec): load
/// files grouped by powder, the selected powder's model run at every measured charge of its ticked files, the offsets,
/// an automatic fit, and saving to the user DB or the files. Only the selected powder's files are ever run together.
/// Nothing is written until Save or Apply is clicked.</summary>
public sealed partial class PowderCalibrationViewModel : ObservableObject
{
    readonly Settings _settings;
    readonly UserDb _user;
    readonly IDialogs _dialogs;
    readonly Func<IEnumerable<LoadDocument>> _openDocs;
    readonly Action<LoadDocument> _reload;
    readonly CalibrationPrefs _prefs;
    readonly Func<UnitSet> _units;
    readonly Action<UnitSet> _setUnits;
    UnitSet? _ownUnits;   // the units when the window was given none to follow (tests)
    readonly ReloadingDb? _db;   // for the DB editor's powder pictures
    readonly Func<Bnp1PowderStore?> _bnp1Store;
    readonly Func<Bnp1PowderStore, System.Xml.Linq.XDocument, Bnp1Powder?> _seed;
    int _bnp1Gen;
    bool _bnp1FromFit;
    Settings GrtSettings => _settings with { Model = InteriorModel.Grt };   // GRT mode is always GRT's engine
    CancellationTokenSource? _computeCts, _fitCts;
    int _run;
    bool _bnp1Init;
    double? _bnp1StartBa;
    Bnp1Entry? _bnp1Loaded;   // the entry on screen, so an unedited Save keeps its Source and FittedFrom
    Bnp1Base _bnp1StartBase;
    readonly Func<double?> _chronoDistance;

    /// <summary>Kolbe mode's files: each charge's speed worked back to the muzzle from the chronograph distance set in
    /// Extras ▸ Optimal Barrel Time with the load's bullet BC, as OBT Auto Fit does; as measured with no distance or
    /// BC.</summary>
    static IReadOnlyList<CalibrationFile> AtMuzzle(IReadOnlyList<CalibrationFile> files, double? distanceM) =>
        [.. files.Select(f => PowderCalibration.AtMuzzle(f, distanceM))];

    public PowderCalibrationViewModel(Settings settings, UserDb user, IDialogs dialogs,
        Func<IEnumerable<LoadDocument>> openDocs, Action<LoadDocument> reload, CalibrationPrefs prefs, string? currentPath = null,
        Func<UnitSet>? units = null, Func<Bnp1PowderStore?>? bnp1Store = null, Func<Bnp1PowderStore, System.Xml.Linq.XDocument, Bnp1Powder?>? seed = null,
        ReloadingDb? db = null, Action<UnitSet>? setUnits = null, Func<double?>? chronoDistance = null)
    {
        (_settings, _user, _dialogs, _openDocs, _reload, _prefs) = (settings, user, dialogs, openDocs, reload, prefs);
        _chronoDistance = chronoDistance ?? (() => null);
        _db = db;
        _bnp1Store = bnp1Store ?? (() => null);
        _seed = seed ?? ((st, load) => st.Resolve(load));
        _showKolbe = settings.Model == InteriorModel.Bnp1;   // the table and chart start on the app's model
        // a unit picked here goes to the app (setUnits); with none to tell, the window keeps it itself
        _units = () => _ownUnits ?? units?.Invoke() ?? UnitSet.Metric;
        _setUnits = setUnits ?? (u => _ownUnits = u);
        Parameters = new[] { "Qex", "k", "Ba", "a0", "a1", "z1", "z2", "pn", "eta", "pc", "pcd", "pt", "tcc", "tch" }
            .Select(n => new CalibrationParam(this, n)).ToList();
        _restoring = true;   // the first settings must not overwrite the kept ones
        // Qex, pc and pcd have lock boxes too; ticked at first, so Fit moves them only when unticked
        foreach (var p in Parameters.Where(p => PowderCalibrationFit.OptIn.Contains(p.Name))) p.IsLocked = true;
        // The first settings above are the group's; Remember my settings opens with the user's own
        if (prefs.Remember) Restore(prefs.Settings);
        _rememberSettings = prefs.Remember;
        _restoring = false;
        Powders.CollectionChanged += (_, _) => { ClearCommand.NotifyCanExecuteChanged(); OnPropertyChanged(nameof(HasFiles)); };
        // The window opens with only its own remembered list, as it was left (an emptied list stays empty);
        // the load open in the main window is not added, only its powder is shown when that file is in the list.
        Ready = LoggedAsync(AddFilesAsync([.. prefs.Files], currentPath));
    }

    /// <summary>Nothing in the app awaits <see cref="Ready"/>: a fault while the remembered files load is a line in the
    /// log instead of going unseen.</summary>
    async Task LoggedAsync(Task loading)
    {
        try { await loading; }
        catch (Exception e) { Log.Add(Strings.Format("Calibration_Unreadable", e.Message)); }
    }

    /// <summary>The app's units (View ▸ units) for the offsets, the parameters and the chart's temperatures.</summary>
    public UnitSet Units => _units();

    /// <summary>Done when the remembered files are in the list.</summary>
    public Task Ready { get; }

    /// <summary>The newest offsets run (tests await it).</summary>
    public Task Computing { get; private set; } = Task.CompletedTask;

    public ObservableCollection<CalibrationPowderNode> Powders { get; } = [];
    public ObservableCollection<string> Log { get; } = [];

    /// <summary>The list has a load file. Without one the window shows how to start (Add files..) instead of blank
    /// panes.</summary>
    public bool HasFiles => Powders.Count > 0;

    [ObservableProperty] CalibrationPowderNode? _selectedPowder;
    /// <summary>The powder or file picked in the tree: what Remove takes off the list.</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RemoveCommand))] object? _selectedNode;
    /// <summary>The powder's model being fitted; Fit, Reset, Save and Apply need one.</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(FitCommand), nameof(ResetCommand), nameof(SaveToUserDbCommand),
        nameof(ApplyToFilesCommand))] PowderModel? _model;
    /// <summary>The selected powder as stored in its first ticked file: the gray curve, and what Reset goes back to.</summary>
    [ObservableProperty] PowderModel? _startModel;
    [ObservableProperty] CalibrationResult? _offsets;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(FitCommand), nameof(AbortCommand), nameof(ResetCommand),
        nameof(SaveToUserDbCommand), nameof(ApplyToFilesCommand), nameof(RemoveCommand), nameof(ClearCommand),
        nameof(UndoWriteCommand))] bool _busy;
    /// <summary>The fit's progress, 0..1.</summary>
    [ObservableProperty] double _progress;
    [ObservableProperty] double _pressureWeight = 0.5;

    /// <summary>The model the table, chart, offsets and warnings show (starts as the app's Interior model): Kolbe's shows
    /// its base and Ba panel, Gordon's its parameter grid with the lock boxes. Fit fits every ticked model whichever is
    /// shown (both at the same time, as OBT Auto Fit).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowGordons), nameof(WarningsHeading)),
        NotifyCanExecuteChangedFor(nameof(SaveToUserDbCommand), nameof(ApplyToFilesCommand))]
    bool _showKolbe;
    /// <summary>The other side of the switch: Gordon's model shown.</summary>
    public bool ShowGordons { get => !ShowKolbe; set => ShowKolbe = !value; }

    /// <summary>Fit fits Gordon's model (its parameters, as the lock boxes allow); ticked at first.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanShowBoth), nameof(ModelWarning)), NotifyCanExecuteChangedFor(nameof(FitCommand))]
    bool _fitGordons = true;
    /// <summary>Fit fits Kolbe's model (Ba only); ticked at first. It counts only while the powder has a Ba to start from
    /// (<see cref="KolbeAvailable"/>).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(KolbeTicked), nameof(CanShowBoth), nameof(ModelWarning)),
        NotifyCanExecuteChangedFor(nameof(FitCommand))]
    bool _fitKolbe = true;

    /// <summary>The powder has a Kolbe Ba to start a fit from (known, typed or seeded; not while it is being seeded).</summary>
    public bool KolbeAvailable => Bnp1Ba != null && !Bnp1Seeding;
    /// <summary>The Kolbe tick box: shows unticked and greyed while there is no Ba; the user's choice comes back with one.</summary>
    public bool KolbeTicked { get => FitKolbe && KolbeAvailable; set => FitKolbe = value; }
    /// <summary>Why the Kolbe box is greyed ("" when it is not): the selected powder has no Kolbe Ba to start from.</summary>
    public string KolbeNote => SelectedPowder != null && !Bnp1Seeding && Bnp1Ba == null ? Strings.Get("AutoFit_NoKolbe") : "";
    /// <summary>Nothing would be fitted: no box ticked (or only Kolbe's, greyed). Fit is off.</summary>
    public string ModelWarning => !FitGordons && !KolbeTicked ? Strings.Get("AutoFit_NeedModel") : "";
    /// <summary>The switch shows while both models are ticked, or both were fitted on this powder.</summary>
    public bool CanShowBoth => FitGordons && FitKolbe || _gordonsFitted && _kolbeFitted;

    void KolbeStateChanged()
    {
        OnPropertyChanged(nameof(KolbeAvailable));
        OnPropertyChanged(nameof(KolbeTicked));
        OnPropertyChanged(nameof(KolbeNote));
        OnPropertyChanged(nameof(ModelWarning));
        FitCommand.NotifyCanExecuteChanged();
    }

    partial void OnFitGordonsChanged(bool value)
    {
        if (!value && FitKolbe && !CanShowBoth) ShowKolbe = true;   // the one ticked is the one shown
        SettingsChanged();
    }

    partial void OnFitKolbeChanged(bool value)
    {
        if (!value && FitGordons && !CanShowBoth) ShowKolbe = false;
        SettingsChanged();
    }

    partial void OnPressureWeightChanged(double value) => SettingsChanged();

    bool _restoring;

    /// <summary>"Remember my settings": ticked, the lock boxes, Fit with and the pressure weight
    /// are kept in the session and the window opens with them, from version to version; unticked, it opens with its
    /// own first settings again. Off at first.</summary>
    [ObservableProperty] bool _rememberSettings;

    partial void OnRememberSettingsChanged(bool value)
    {
        _prefs.Remember = value;
        Keep();
    }

    /// <summary>A setting changed: kept at once while Remember my settings is ticked.</summary>
    internal void SettingsChanged()
    {
        if (!_restoring && _prefs.Remember) Keep();
    }

    void Keep()
    {
        _prefs.Settings = _prefs.Remember ? CurrentSettings() : null;
        _prefs.Changed?.Invoke();
    }

    /// <summary>The settings Remember my settings keeps: the lockable values whose box is ticked, in the table's order.</summary>
    public CalibrationSettings CurrentSettings() => new(
        [.. Parameters.Where(p => p.Lockable && p.IsLocked).Select(p => p.Name)], FitGordons, FitKolbe, PressureWeight);

    /// <summary>Puts kept settings back; a missing or bad one keeps the window's own.</summary>
    void Restore(CalibrationSettings? kept)
    {
        if (kept == null) return;
        if (kept.Locked is { } locked)
            foreach (var p in Parameters.Where(p => p.Lockable)) p.IsLocked = locked.Contains(p.Name);
        if (kept.FitGordons is { } g) FitGordons = g;
        if (kept.FitKolbe is { } k) FitKolbe = k;
        if (kept.PressureWeight is { } w && double.IsFinite(w)) PressureWeight = Math.Clamp(w, 0, 1);
    }
    /// <summary>The app's Extras ▸ BNP1 heat loss when the window opened, which BNP1 mode's runs and fits here use.</summary>
    public string Bnp1HeatLossText => Strings.Format("Calibration_Bnp1HeatLoss", Math.Round(_settings.Bnp1HeatLoss * 100));
    /// <summary>The Kolbe panel's chronograph line: the distance from Extras ▸ Optimal Barrel Time its speeds are worked
    /// back from (in ft when the barrel length shows in inches, as OBT shows it); that they stay as measured when no
    /// ticked load has a bullet BC; else that they are taken at the muzzle. Raised again by every run and fit and by a
    /// units change (<see cref="ChronoChanged"/>), so it shows what they use.</summary>
    public string Bnp1ChronoText
    {
        get
        {
            if (_chronoDistance() is not (> 0 and var d)) return Strings.Get("Calibration_Bnp1ChronoNone");
            var shown = _units()["xe", Quantity.Length] == UnitCatalog.Inch
                ? (d / Grt.Engine.Units.Foot).ToString("0.###", CultureInfo.CurrentCulture) + " ft"
                : d.ToString("0.###", CultureInfo.CurrentCulture) + " m";
            var files = SelectedPowder?.Files.Where(f => f.IsChecked).ToList() ?? [];
            return Strings.Format(files.Count > 0 && !files.Any(f => PowderCalibration.HasBc(f.File.Load))
                ? "Calibration_Bnp1ChronoNoBc" : "Calibration_Bnp1Chrono", shown);
        }
    }

    /// <summary>Shows <see cref="Bnp1ChronoText"/> again: the distance (set in Optimal Barrel Time, which has no change
    /// event), the units or the ticked files may have changed.</summary>
    void ChronoChanged() => OnPropertyChanged(nameof(Bnp1ChronoText));

    /// <summary>The app's Extras ▸ BNP1 covolume when the window opened, which BNP1 mode's runs and fits here use.</summary>
    public string Bnp1CovolumeText => Strings.Get(_settings.Bnp1Covolume ? "Calibration_Bnp1CovolumeOn" : "Calibration_Bnp1CovolumeOff");
    /// <summary>The powder's BNP1 base (picked; the fit never changes it) and Ba (typed or fitted); null = none known.</summary>
    [ObservableProperty] Bnp1Base _bnp1BaseKind;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(FitCommand), nameof(SaveToUserDbCommand))] double? _bnp1Ba;
    /// <summary>The Ba box: Ba as text; "." or "," is the decimal point whatever the locale. Empty clears
    /// Ba; text that is not a number is ignored.</summary>
    [ObservableProperty] string _bnp1BaText = "";
    bool _showingBa;
    /// <summary>Ba came from seeding (GRT's Ba), not from the user or a fit.</summary>
    [ObservableProperty] bool _bnp1Seeded;
    /// <summary>Why BNP1 mode has no Ba to work with ("" when it has).</summary>
    [ObservableProperty] string _bnp1Message = "";
    /// <summary>The warnings column: in Gordon's model first the fit's values (Qex, pc or pcd unlocked with no pressure;
    /// pc outside smokeless powders' range), then the loads (rows) with data-rule warnings, in both models. Warnings
    /// never exclude a load or stop a fit.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasWarnings))] IReadOnlyList<CalibrationWarning> _warnings = [];
    /// <summary>The warnings box (its heading too) shows only when there is a warning: not on an empty list.</summary>
    public bool HasWarnings => Warnings.Count > 0;
    /// <summary>The box's heading: "BNP1 model data warnings" in BNP1 mode, "Load data warnings" in Gordon's.</summary>
    public string WarningsHeading => Strings.Get(ShowKolbe ? "Calibration_Bnp1Warnings" : "Calibration_Warnings");

    internal void UpdateWarnings()
    {
        if (Offsets is not { } r) { Warnings = []; return; }
        var w = new List<CalibrationWarning>();
        if (!ShowKolbe)
        {
            var free = PowderCalibrationFit.OptIn.Where(n => !Locked.Contains(n)).ToList();
            if (free.Count > 0 && !PowderCalibration.HasPressure(r))
                w.Add(new(string.Join(", ", free), Strings.Get("Calibration_WarnNoPressure")));
            if (Model is { } m && PowderCalibration.PcOutsideSmokeless(m))
            {
                var u = Units["pc", Quantity.Density];
                string D(double kg) => u.FromBase(kg).ToString("G4", CultureInfo.CurrentCulture);
                w.Add(new("pc", Strings.Format("Calibration_WarnPcSmokeless",
                    D(PowderCalibration.SmokelessPcLow), D(PowderCalibration.SmokelessPcHigh), u.Label)));
            }
        }
        w.AddRange(r.Rows.Where(x => !x.Off).Select(x => new CalibrationWarning(
                System.IO.Path.GetFileNameWithoutExtension(x.File) + " · " + x.Charge,
                string.Join("; ", PowderCalibration.DataRuleWarnings(x, x.LoadRatio ?? 1).Select(Strings.Get))))
            .Where(x => x.Text.Length > 0));
        Warnings = w;
    }

    /// <summary>Locks every value but Ba (and unlocks Ba): Fit then moves Ba alone, the fit BNP1 advises from speeds
    /// only. An option; the window still starts with its own locks.</summary>
    [RelayCommand]
    void BaOnly()
    {
        foreach (var p in Parameters.Where(p => p.Lockable)) p.IsLocked = p.Name != "Ba";
    }

    /// <summary>The powder is being seeded from GRT (off the UI thread); Kolbe's box stays greyed until its Ba is known.</summary>
    [ObservableProperty] bool _bnp1Seeding;

    partial void OnBnp1SeedingChanged(bool value) => KolbeStateChanged();
    /// <summary>The newest seeding (tests await it).</summary>
    public Task Bnp1SeedTask { get; private set; } = Task.CompletedTask;

    public IReadOnlyList<string> Bnp1BaseChoices { get; } = [Strings.Get("Label_Bnp1Single"), Strings.Get("Label_Bnp1Double")];

    /// <summary>The base picker's index (Single, Double).</summary>
    public int Bnp1BaseIndex
    {
        get => (int)Bnp1BaseKind;
        set { if (value is 0 or 1) Bnp1BaseKind = (Bnp1Base)value; }
    }

    partial void OnBnp1BaseKindChanged(Bnp1Base value)
    {
        OnPropertyChanged(nameof(Bnp1BaseIndex));
        BnpEdited();
    }

    partial void OnBnp1BaChanged(double? value)
    {
        KolbeStateChanged();
        _showingBa = true;
        // The box shows and takes the book's 1/(s·bar); Bnp1Ba stays GRT's 1/(s·at)
        try { Bnp1BaText = value is { } ba ? FieldCatalog.ShowConstant(Bnp1Book.ToBookBa(ba), CultureInfo.CurrentCulture) : ""; }
        finally { _showingBa = false; }
        BnpEdited();
    }

    partial void OnBnp1BaTextChanged(string value)
    {
        if (_showingBa) return;
        if (string.IsNullOrWhiteSpace(value)) Bnp1Ba = null;
        else if (FieldViewModel.TryParse(value, out var v)) Bnp1Ba = Bnp1Book.FromBookBa(v);
    }

    // the user typed a base or Ba: it is no longer the seeded one, and the offsets are run again
    void BnpEdited()
    {
        if (_bnp1Init) return;
        Bnp1Seeded = false;
        _bnp1FromFit = false;
        _kolbeUnsaved = true;   // a typed base or Ba is unsaved work, like a fit
        _kolbeNoHelp = false;
        if (ShowKolbe && Model != null) SetModel(Model);
    }

    partial void OnShowKolbeChanged(bool value)
    {
        Warnings = [];   // the other model's rows; the new offsets fill them again
        if (Model != null) SetModel(Model);
    }

    partial void OnOffsetsChanged(CalibrationResult? value) => UpdateWarnings();

    /// <summary>Takes the selected powder's base and Ba from the first ticked load when it keeps its own (a User line picked
    /// for it), else what the store says it runs on (the powder's default, its seed or a User line); else it is seeded from GRT the
    /// normal way (the store's Resolve on the first file: the seed goes with that load and is not saved).
    /// Neither gives a Ba: the message says so and Fit stays off.</summary>
    void InitBnp1()
    {
        int gen = ++_bnp1Gen;
        _bnp1Init = true;
        try
        {
            Bnp1Message = "";
            Bnp1Ba = null;
            Bnp1Seeded = false;
            Bnp1Seeding = false;
            _bnp1FromFit = false;
            _bnp1StartBa = null;
            _bnp1Loaded = null;
            Bnp1SeedTask = Task.CompletedTask;
            if (SelectedPowder is not { } node) return;
            var first = node.Files.FirstOrDefault(f => f.IsChecked) ?? node.Files[0];
            var store = _bnp1Store();
            var entry = store is null ? null : LoadsOwn(store, node.Key, first.File.Load) ?? store.For(first.File.Load);
            if (entry != null) { ShowEntry(entry); return; }
            Bnp1BaseKind = DefaultBase(first.File.Load, node.Key, store);
            if (store == null) { Bnp1Message = Strings.Get("Calibration_Bnp1NoBa"); return; }
            Bnp1Seeding = true;
            Bnp1SeedTask = SeedAsync(store, node, first.File.Load, gen);
        }
        finally { _bnp1Init = false; }
    }

    /// <summary>The load's own Ba, as the powder's User line it was picked from when that line still has the same values;
    /// null when the load keeps none of its own (or only its seed).</summary>
    static Bnp1Entry? LoadsOwn(Bnp1PowderStore store, PowderName powder, System.Xml.Linq.XDocument load)
    {
        if (Bnp1LoadBa.Read(load) is not { Source: not Bnp1Entry.SeededSource } own) return null;
        return store.Lines(powder).FirstOrDefault(l => l.Ba == own.Ba && l.Base == own.Base && l.Name == own.Name) ?? own;
    }

    void ShowEntry(Bnp1Entry entry)
    {
        _bnp1Loaded = entry;
        Bnp1BaseKind = _bnp1StartBase = entry.Base;
        Bnp1Ba = _bnp1StartBa = entry.Ba;
        Bnp1Seeded = entry.Source == Bnp1Entry.SeededSource;
    }

    // Seeds from GRT on a worker; a result for a powder or mode no longer shown (gen moved on) is dropped.
    async Task SeedAsync(Bnp1PowderStore store, CalibrationPowderNode node, System.Xml.Linq.XDocument load, int gen)
    {
        Bnp1Powder? seeded = null;
        try { seeded = await Task.Run(() => _seed(store, load)); }
        catch (Exception) { /* no seed (a cancel too): the message below */ }
        if (gen != _bnp1Gen) return;
        _bnp1Init = true;
        try
        {
            Bnp1Seeding = false;
            if (store.For(load) is { } entry) ShowEntry(entry);   // the seed, or a default or a line that landed meanwhile
            else if (seeded is not null) ShowEntry(new Bnp1Entry(seeded.Base, seeded.Ba, Bnp1Entry.SeededSource, null, DateTime.UtcNow));
            else Bnp1Message = Strings.Get("Calibration_Bnp1NoBa");
        }
        finally { _bnp1Init = false; }
        if (Model != null && Bnp1Ba != null) SetModel(Model);
    }

    /// <summary>The base table's base for the powder (a user's copy its parent's), Qex's guess last.</summary>
    static Bnp1Base DefaultBase(System.Xml.Linq.XDocument load, PowderName key, Bnp1PowderStore? store)
    {
        try
        {
            double qex = GrtLoad.Parse(load).P.Qex;
            return store is not null ? store.BaseFor(key, qex).Base : Bnp1BaseTable.Current.Resolve(key, qex).Base;
        }
        catch (Exception e) when (e is not OperationCanceledException) { return Bnp1Base.Single; }
    }

    /// <summary>Values the fit leaves alone (their lock boxes are ticked).</summary>
    public ISet<string> Locked { get; } = new HashSet<string>();

    /// <summary>The model's values in GRT's grid order (Specialist plist); typed Ba, a0, z1, z2 are clamped to the fit's
    /// bounds.</summary>
    public IReadOnlyList<CalibrationParam> Parameters { get; }

    partial void OnModelChanged(PowderModel? value)
    {
        foreach (var p in Parameters) p.Show(value);
        UpdateWarnings();   // pc's range check
    }

    /// <summary>The main window changed its units: pc, pcd, pt and the offsets panel show them.</summary>
    public void RefreshUnits()
    {
        foreach (var p in Parameters) p.Show(Model);
        OnPropertyChanged(nameof(Units));
        ChronoChanged();   // the distance in m or ft
        UpdateWarnings();   // pc's range is in its unit
    }

    /// <summary>pc's or pcd's unit picked in this window: the app's unit for that value changes, as a click on
    /// its unit in the load window, and the row shows the value in it.</summary>
    internal void SetUnit(string key, UnitDef unit)
    {
        _setUnits(Units.With(key, unit));
        RefreshUnits();   // the app also refreshes open tools; this one at once, the same either way
    }

    /// <summary>Add files..: picks load files and adds them.</summary>
    [RelayCommand]
    async Task AddFiles() =>
        await AddFilesAsync(await _dialogs.OpenImportFilesAsync(Strings.Get("Calibration_AddFiles"), ImportFileKind.Load));

    /// <summary>Add files.. ▸ From open loads: adds every load open in GMP (all tabs of every window), as
    /// saved on disk. A load never saved has no file to add: the log says to save it first.</summary>
    [RelayCommand]
    async Task AddOpenLoads()
    {
        var open = _openDocs().ToList();
        if (open.Any(d => d.Path == null)) Log.Add(Strings.Get("Calibration_SaveFirst"));
        await AddFilesAsync(open.Where(d => d.Path != null).Select(d => d.Path!));
    }

    /// <summary>Adds load files to the list under their powder. A file already listed is ignored; one that can't be read
    /// is named in the log and skipped. The list is remembered. The powder of the first new file is shown (Fit and
    /// Save work on the files just added), unless a fit on the shown powder is unsaved or running.</summary>
    public Task AddFilesAsync(IEnumerable<string> paths) => AddFilesAsync(paths, null);

    /// <summary><see cref="AddFilesAsync(IEnumerable{string})"/>, showing the powder of <paramref name="show"/> (the load open
    /// in the main window) instead of the first new file's when that file is listed; it is never added.</summary>
    async Task AddFilesAsync(IEnumerable<string> paths, string? show)
    {
        var known = new HashSet<string>(Powders.SelectMany(p => p.Files).Select(f => Full(f.Path)), Comparer);
        var wanted = paths.Where(p => !string.IsNullOrWhiteSpace(p)).Where(p => known.Add(Full(p))).ToList();
        if (wanted.Count == 0) return;
        var read = await Task.Run(() => wanted.Select(p =>
        {
            try { return ((CalibrationFile?)PowderCalibration.Read(p), (string?)null); }
            catch (InvalidDataException e) { return ((CalibrationFile?)null, (string?)e.Message); }
            // any other fault is this file's line in the log, not a lost task (the
            // remembered files load from the constructor, where nothing awaits the task)
            catch (Exception e) { return ((CalibrationFile?)null, (string?)$"{System.IO.Path.GetFileName(p)}: {e.Message}"); }
        }).ToList());
        CalibrationPowderNode? wantedNode = null;
        foreach (var (file, error) in read)
        {
            if (file == null) { Log.Add(Strings.Format("Calibration_Unreadable", error!)); continue; }
            var node = Powders.FirstOrDefault(p => p.Key.Equals(file.Powder));
            if (node == null) Powders.Add(node = new CalibrationPowderNode(file.Powder));
            node.Files.Add(new CalibrationFileNode(file, () => FileTicked(node)));
            wantedNode ??= node;
        }
        RememberFiles();
        if (show != null)
            wantedNode = Powders.FirstOrDefault(p => p.Files.Any(f => Comparer.Equals(Full(f.Path), Full(show)))) ?? wantedNode;
        if (SelectedPowder == null && Powders.Count > 0) SelectedPowder = wantedNode ?? Powders[0];
        else if (wantedNode != null && wantedNode != SelectedPowder && !HasUnsavedFit) SelectedPowder = wantedNode;
        else if (Model != null) SetModel(Model);   // a file added to the shown powder is run too
        UpdateFileNotes();
    }

    // The log's "counted once" lines shown now, so they can leave it again.
    List<string> _fileNotes = [];

    /// <summary>The log's "counted once" lines are about the selected powder's ticked files only: one
    /// goes when another powder is picked or its file is unticked or removed, and comes back with it.</summary>
    void UpdateFileNotes()
    {
        var old = _fileNotes;
        _fileNotes = (SelectedPowder?.Files ?? []).Where(f => f.IsChecked && f.File.Duplicates > 0)
            .Select(f => Strings.Format("Calibration_Duplicates", System.IO.Path.GetFileName(f.Path), f.File.Duplicates))
            .Distinct().ToList();
        foreach (var gone in old.Except(_fileNotes)) Log.Remove(gone);
        foreach (var added in _fileNotes.Except(old)) Log.Add(added);
    }

    partial void OnSelectedPowderChanged(CalibrationPowderNode? value)
    {
        // a fit belongs to its powder and goes with it
        _gordonsUnsaved = _kolbeUnsaved = _gordonsNoHelp = _kolbeNoHelp = _gordonsFitted = _kolbeFitted = false;
        OnPropertyChanged(nameof(CanShowBoth));
        OnPropertyChanged(nameof(KolbeNote));
        UpdateFileNotes();
        if (value == null)
        {
            _computeCts?.Cancel();
            _run++;   // a run still going must not show its offsets
            _bnp1Gen++;
            Bnp1Seeding = false;
            StartModel = Model = null;
            Offsets = null;
            return;
        }
        var first = value.Files.FirstOrDefault(f => f.IsChecked) ?? value.Files[0];
        StartModel = PowderModel.From(first.File.Load);
        InitBnp1();   // both models: whether Kolbe's can be fitted shows at once
        SetModel(StartModel);
    }

    bool CanRemove() => !Busy && SelectedNode is CalibrationPowderNode or CalibrationFileNode;

    /// <summary>Remove: takes the picked file, or the picked powder with all its files, off the list. The files
    /// themselves are not touched. A powder left with no files goes too; the selected powder's offsets are run again.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    void Remove()
    {
        CalibrationPowderNode? powder = null;
        switch (SelectedNode)
        {
            case CalibrationPowderNode p:
                powder = p;
                p.Files.Clear();
                break;
            case CalibrationFileNode f:
                powder = Powders.FirstOrDefault(p => p.Files.Contains(f));
                powder?.Files.Remove(f);
                powder?.TickChanged();
                break;
        }
        SelectedNode = null;
        if (powder == null) return;
        if (powder.Files.Count == 0)
        {
            Powders.Remove(powder);
            if (powder == SelectedPowder) SelectedPowder = Powders.FirstOrDefault();
            if (Powders.Count == 0) Log.Clear();   // An emptied list is cleared, as by Clear
        }
        else if (powder == SelectedPowder && Model != null) SetModel(Model);
        UpdateFileNotes();
        RememberFiles();
    }

    bool CanClear() => !Busy && Powders.Count > 0;

    /// <summary>Clear: empties the list after asking. The files themselves are not touched.</summary>
    [RelayCommand(CanExecute = nameof(CanClear))]
    async Task Clear()
    {
        if (!await _dialogs.ConfirmAsync(Strings.Get("Calibration_ClearConfirm"), Strings.Get("Calibration_Clear"))) return;
        SelectedNode = null;
        SelectedPowder = null;
        Powders.Clear();
        Log.Clear();   // The messages were about the files just cleared
        RememberFiles();
    }

    void RememberFiles()
    {
        _prefs.Files = Powders.SelectMany(p => p.Files).Select(f => f.Path).ToList();
        _prefs.Changed?.Invoke();
    }

    void FileTicked(CalibrationPowderNode node)
    {
        node.TickChanged();
        UpdateFileNotes();
        if (node == SelectedPowder && Model != null) SetModel(Model);
    }

    /// <summary>The selected powder's ticked files: the only ones run together, their unticked charges marked off.</summary>
    IReadOnlyList<CalibrationFile> Checked() =>
        SelectedPowder?.Files.Where(f => f.IsChecked).Select(f => f.ForRun()).ToList() ?? [];

    /// <summary>The offsets list's check box: ticks a charge on or off. An off charge is still shown,
    /// but left out of the Vmax/Pmax stats and of the fit. Not while a fit runs.</summary>
    public void SetChargeOn(CalibrationRow row, bool on)
    {
        if (Busy || SelectedPowder?.Files.FirstOrDefault(f => Comparer.Equals(Full(f.Path), Full(row.Path))) is not { } node) return;
        if (on ? !node.OffCharges.Remove(row.ChargeIndex) : !node.OffCharges.Add(row.ChargeIndex)) return;
        if (Offsets != null) Offsets = MarkOff(Offsets);   // the values don't change: only the stats, at once
    }

    // A fit needs at least one ticked charge in a ticked file.
    static bool AnyOn(IReadOnlyList<CalibrationFile> files) => files.Any(f => f.Charges.Any(c => !c.Off));

    // The rows marked as their charges are now ticked, with the stats again (a run started before a tick shows it too).
    CalibrationResult MarkOff(CalibrationResult r)
    {
        var nodes = SelectedPowder?.Files.ToList() ?? [];
        bool Off(CalibrationRow row) => nodes.FirstOrDefault(f => Comparer.Equals(Full(f.Path), Full(row.Path)))
            ?.OffCharges.Contains(row.ChargeIndex) == true;
        return r.Rows.Any(row => row.Off != Off(row))
            ? CalibrationResult.Of([.. r.Rows.Select(row => row with { Off = Off(row) })])
            : r;
    }

    /// <summary>The user changed the model by hand (typed, slid, or dragged on the chart): shown and run like
    /// <see cref="SetModel"/>, and unsaved work like a fit, so closing or picking another powder asks first.</summary>
    public void EditModel(PowderModel m)
    {
        _gordonsUnsaved = true;
        _gordonsNoHelp = false;
        SetModel(m);
    }

    /// <summary>Picks another powder in the list. Changes to the model not yet saved or applied are asked about
    /// first, as on close; false when the user keeps them (the powder stays).</summary>
    public async Task<bool> SelectPowderAsync(CalibrationPowderNode powder)
    {
        if (powder == SelectedPowder) return true;
        if (HasUnsavedFit && !await _dialogs.ConfirmAsync(Strings.Get("Calibration_SwitchUnsaved"), Strings.Get("Calibration_SwitchAnyway")))
            return false;
        SelectedPowder = powder;
        return true;
    }

    /// <summary>Shows <paramref name="m"/> and runs its offsets, cancelling the run in progress: only the newest
    /// run's offsets are shown.</summary>
    public void SetModel(PowderModel m)
    {
        Model = m;
        _computeCts?.Cancel();
        var cts = _computeCts = new CancellationTokenSource();
        Computing = ComputeAsync(m, Checked(), ++_run, cts.Token);
    }

    async Task ComputeAsync(PowderModel m, IReadOnlyList<CalibrationFile> files, int run, CancellationToken ct)
    {
        CalibrationResult r;
        Bnp1Powder? bnp1 = ShowKolbe ? Bnp1Ba is { } ba ? new Bnp1Powder(Bnp1BaseKind, ba, Bnp1Seeded) : null : null;
        if (ShowKolbe && bnp1 == null) { if (run == _run) Offsets = null; return; }   // no Ba known: nothing to run
        // Kolbe's runs the loads as they are (as its fit does), not Gordon's values shown or fitted in this window
        var kolbeModel = StartModel ?? m;
        var chrono = _chronoDistance();
        ChronoChanged();   // the line shows the distance this run uses
        try
        {
            r = await Task.Run(() => bnp1 == null ? PowderCalibration.Compute(m, files, GrtSettings, ct)
                : PowderCalibration.Compute(kolbeModel, AtMuzzle(files, chrono), _settings, bnp1, ct), ct);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e)   // Logged, not left unobserved in Computing
        {
            if (run == _run && !ct.IsCancellationRequested) { Offsets = null; Log.Add(Strings.Format("Compute_Failed", e.Message)); }
            return;
        }
        if (run == _run && !ct.IsCancellationRequested) Offsets = MarkOff(r);
    }

    bool Idle() => !Busy && Model != null;
    bool CanAbort() => Busy;
    // a ticked Kolbe's waits for its seed, so Fit never skips it unseen
    bool CanFit() => Idle() && (FitGordons || KolbeTicked) && !(FitKolbe && Bnp1Seeding);
    bool CanSave() => Idle() && (!ShowKolbe || Bnp1Ba != null || _gordonsUnsaved || _gordonsNoHelp);
    bool CanApply() => Idle() && !ShowKolbe;   // Kolbe values are never written into load files

    /// <summary>A model's fit log line, named when both models were fitted.</summary>
    void LogFit(string model, bool both, string line) =>
        Log.Add(both ? Strings.Format("Calibration_ModelLog", Strings.Get(model), line) : line);

    static string FitLine(bool aborted, int runs, double score) => aborted ? Strings.Format("Calibration_Aborted", runs)
        : Strings.Format("Calibration_Fitted", runs, score.ToString("G4", CultureInfo.CurrentCulture));

    /// <summary>Fit: every ticked model, Gordon's then Kolbe's, with one progress bar and one Abort (as OBT Auto Fit). An
    /// abort or a dropped fit in Gordon's skips Kolbe's. A fit no better on the loads than the powder as it started
    /// (Reset's values) leaves the values as they were and is not saved.</summary>
    [RelayCommand(CanExecute = nameof(CanFit))]
    async Task Fit()
    {
        if (Model is not { } start || SelectedPowder is not { } powder) return;
        var files = Checked();
        if (!AnyOn(files)) return;
        bool gordons = FitGordons, kolbe = KolbeTicked;
        int parts = (gordons ? 1 : 0) + (kolbe ? 1 : 0);
        if (parts == 0) return;
        _computeCts?.Cancel();
        _run++;
        var cts = _fitCts = new CancellationTokenSource();
        Busy = true;
        Progress = 0;
        bool shownSet = false;   // the shown model's offsets came from its fit
        try
        {
            if (gordons)
            {
                var (go, shown) = await FitGordonsPart(start, files, powder, parts == 2, PartProgress(0, parts), cts.Token);
                shownSet |= shown;
                if (!go) return;
            }
            if (kolbe) shownSet |= await FitKolbePart(files, powder, parts == 2, PartProgress(parts - 1, parts), cts.Token);
        }
        catch (Exception e) when (e is not OperationCanceledException) { Log.Add(Strings.Format("Compute_Failed", e.Message)); }
        finally
        {
            Busy = false;
            Progress = 0;
            _fitCts = null;
            OnPropertyChanged(nameof(CanShowBoth));
            // the shown model was not fitted (or its fit stopped early): its offsets are run again
            if (!shownSet && SelectedPowder == powder && Model is { } m) SetModel(m);
        }
    }

    Progress<FitProgress> PartProgress(int part, int parts) => new(p => Progress = (part + (double)p.Runs / p.MaxRuns) / parts);

    /// <summary>Gordon's part of Fit; false when it stopped (aborted, dropped or failed), so Kolbe's is skipped. Shown:
    /// the offsets on screen are its fit's.</summary>
    async Task<(bool Go, bool Shown)> FitGordonsPart(PowderModel start, IReadOnlyList<CalibrationFile> files, CalibrationPowderNode powder,
        bool both, IProgress<FitProgress> progress, CancellationToken ct)
    {
        // Qex, pc and pcd are fitted only with their lock box unticked; anchored on the start model (Reset's),
        // so Fit again on a fit's result gives it back
        var anchor = StartModel ?? start;
        var options = new FitOptions(PressureWeight, new HashSet<string>(Locked), Also: new HashSet<string>(PowderCalibrationFit.OptIn),
            Anchor: StartModel);
        var w = PressureWeight;
        var (r, was) = await Task.Run(() =>
        {
            var fit = PowderCalibrationFit.Run(start, files, GrtSettings, options, progress, ct);
            // the loads' score with the powder as it started, to tell whether the fit helped
            double? before = fit.Aborted || fit.Runs == 0 ? null
                : PowderCalibrationFit.Score(PowderCalibration.Compute(anchor, files, GrtSettings, CancellationToken.None), anchor, anchor, w);
            return (fit, before);
        });
        // the model belongs to the powder the fit started on; it is never put on another one
        if (SelectedPowder != powder) { Log.Add(Strings.Format("Calibration_FitDropped", start.Key)); return (false, false); }
        bool shown = false, helped = true;
        if (r.Runs > 0)
        {
            _gordonsFitted = true;
            helped = was is not { } b || PowderCalibrationFit.Score(r.Offsets, r.Model, r.Model, w) < b;
            if (helped)
            {
                (_gordonsUnsaved, _gordonsNoHelp) = (true, false);
                Model = r.Model;
                if (!ShowKolbe) { Offsets = r.Offsets; Computing = Task.CompletedTask; shown = true; }
            }
            else _gordonsNoHelp = true;   // the values stay as they were
        }
        LogFit("AutoFit_ModelGordons", both, FitLine(r.Aborted, r.Runs, r.Score));
        if (!helped) Log.Add(Strings.Get("AutoFit_NotSavedGordons"));
        return (!r.Aborted, shown);
    }

    /// <summary>Kolbe's part of Fit: Ba only, the base as picked, from the powder's original Ba (<see cref="Bnp1PowderStore.Original"/>:
    /// the book's or a maker fit, else the seed from Gordon's model), not the one saved or shown; the Ba shown when the
    /// original can't be had (no store, the seed failed or aborted) or is for another base than the one picked; the log names
    /// the start only when it is the original. Kolbe's speeds are compared at the muzzle (<see cref="AtMuzzle"/>). True
    /// when the offsets on screen are its fit's.</summary>
    async Task<bool> FitKolbePart(IReadOnlyList<CalibrationFile> files, CalibrationPowderNode powder, bool both,
        IProgress<FitProgress> progress, CancellationToken ct)
    {
        if (Bnp1Ba is not { } shownBa) return false;
        var options = new FitOptions(PressureWeight);
        var kind = Bnp1BaseKind;
        var store = _bnp1Store();
        var chrono = _chronoDistance();
        // the fit is judged against the powder's Ba as it started (Reset's), else the one shown
        var startBa = _bnp1StartBa is { } sb && _bnp1StartBase == kind ? sb : shownBa;
        var w = PressureWeight;
        ChronoChanged();   // the line shows the distance this fit uses
        var (r, original, was) = await Task.Run(() =>
        {
            Bnp1Powder? shipped;
            try { shipped = store?.Original(files[0].Load, ct); }
            catch (OperationCanceledException) { shipped = null; }   // Abort while seeding: the fit stops at once
            // the original's Ba only for the base it was found for; another base picked: the Ba shown
            double? original = shipped is { } o && o.Base == kind ? o.Ba : null;
            var atMuzzle = AtMuzzle(files, chrono);
            var fit = PowderCalibrationFit.RunBnp1(kind, original ?? shownBa, atMuzzle, _settings, progress, ct, options);
            double? before = fit.Aborted || fit.Runs == 0 ? null
                : PowderCalibrationFit.ScoreBnp1(PowderCalibration.Compute(PowderModel.From(files[0].Load), atMuzzle, _settings,
                    new Bnp1Powder(kind, startBa), CancellationToken.None), startBa, startBa, w);
            return (fit, original, before);
        });
        if (original is { } ba)
            Log.Add(Strings.Format("Calibration_Bnp1FitStart", FieldCatalog.ShowConstant(Bnp1Book.ToBookBa(ba), CultureInfo.CurrentCulture)));
        if (SelectedPowder != powder) { Log.Add(Strings.Format("Calibration_FitDropped", powder.Key)); return false; }
        bool shown = false, helped = true;
        if (r.Runs > 0)
        {
            _kolbeFitted = true;
            helped = was is not { } b || PowderCalibrationFit.ScoreBnp1(r.Offsets, r.Ba, r.Ba, w) < b;
            if (helped)
            {
                _bnp1Init = true;
                try { Bnp1Ba = r.Ba; Bnp1Seeded = false; _bnp1FromFit = true; }
                finally { _bnp1Init = false; }
                (_kolbeUnsaved, _kolbeNoHelp) = (true, false);
                if (ShowKolbe) { Offsets = r.Offsets; Computing = Task.CompletedTask; shown = true; }
            }
            else _kolbeNoHelp = true;   // the Ba stays as it was
        }
        LogFit("AutoFit_ModelKolbe", both, FitLine(r.Aborted, r.Runs, r.Score));
        if (!helped) Log.Add(Strings.Get("AutoFit_NotSavedKolbe"));
        return shown;
    }

    [RelayCommand(CanExecute = nameof(CanAbort))]
    void Abort() => _fitCts?.Cancel();

    /// <summary>A fit result or a hand-tuned model (either model) not yet saved or applied to files, or a fit still running.</summary>
    public bool HasUnsavedFit => _gordonsUnsaved || _kolbeUnsaved || Busy;
    // each model's own: unsaved work; its last fit did not help (Save leaves it out and says so); fitted on this powder
    bool _gordonsUnsaved, _kolbeUnsaved, _gordonsNoHelp, _kolbeNoHelp, _gordonsFitted, _kolbeFitted;

    /// <summary>Stops a running fit and computation (the window closes).</summary>
    public void Cancel()
    {
        _fitCts?.Cancel();
        _computeCts?.Cancel();
    }

    /// <summary>True when the window may close: nothing unsaved, or the user lets the fit go. It only asks; the window
    /// stops the running work when it closes (a quit can still be canceled by another window).</summary>
    public async Task<bool> CanCloseAsync() =>
        !HasUnsavedFit || await _dialogs.ConfirmAsync(Strings.Get("Calibration_CloseUnsaved"), Strings.Get("Calibration_CloseAnyway"));

    /// <summary>Reset: the model shown goes back to the powder as it started; the other keeps its values.</summary>
    [RelayCommand(CanExecute = nameof(Idle))]
    void Reset()
    {
        if (ShowKolbe)
        {
            (_kolbeUnsaved, _kolbeNoHelp) = (false, false);
            _bnp1Init = true;
            _bnp1FromFit = false;
            try { Bnp1BaseKind = _bnp1StartBase; Bnp1Ba = _bnp1StartBa; }
            finally { _bnp1Init = false; }
            if (Model != null) SetModel(Model);
            return;
        }
        (_gordonsUnsaved, _gordonsNoHelp) = (false, false);
        if (StartModel != null) SetModel(StartModel);
    }

    /// <summary>Save of Kolbe's model: the base and Ba go to bnp1-powders.json as a User line of the powder, "fitted" (with the
    /// file names) and with the covolume and heat loss it was calibrated with; its name is asked. The name of the line on
    /// screen kept updates that line. The powder's default, GRT's database and the load files are not touched.</summary>
    async Task SaveBnp1()
    {
        if (SelectedPowder is not { } powder || Bnp1Ba is not { } ba || _bnp1Store() is not { } store) return;
        if (!(ba > 0) || !double.IsFinite(ba)) { await _dialogs.ShowErrorAsync(Strings.Get("Bnp1_BaPositive")); return; }
        var names = string.Join(", ", Checked().Select(f => System.IO.Path.GetFileName(f.Path)));
        var (startBa, startBase, loaded, unsaved) = (_bnp1StartBa, _bnp1StartBase, _bnp1Loaded, _kolbeUnsaved);
        try
        {
            bool edited = _bnp1Loaded is null || ba != _bnp1Loaded.Ba || Bnp1BaseKind != _bnp1Loaded.Base;
            // an unedited starting value (the book's or the maker's load data) stays GMP's (not copied into the user's file); an unedited seed stays with its load
            // and a User line as it is has nothing to save
            if (!_bnp1FromFit && !edited && (Bnp1Book.IsStarting(_bnp1Loaded) || _bnp1Loaded!.Id is not null
                || _bnp1Loaded.Source is Bnp1Entry.SeededSource)) return;
            // the line on screen, as the file has it now: what its kept name updates and Undo puts back
            var line = _bnp1Loaded?.Id is { } id ? store.Lines(powder.Key).FirstOrDefault(l => l.Id == id) : null;
            var suggested = line is not null ? Bnp1PowderViewModel.LineName(line) : store.FreeName(powder.Key, Suggested());
            if ((await _dialogs.AskTextAsync(Strings.Format("Bnp1List_AddLineTitle", powder.Key.ToString()) + "\n" + Strings.Get("Bnp1List_AskLineName"),
                suggested))?.Trim() is not { Length: > 0 } name) return;
            var before = line is not null && string.Equals(name, suggested, StringComparison.CurrentCultureIgnoreCase) ? line : null;
            var entry = (_bnp1FromFit ? new Bnp1Entry(Bnp1BaseKind, ba, "fitted", names, DateTime.UtcNow)
                : new Bnp1Entry(Bnp1BaseKind, ba, "user", null, DateTime.UtcNow)) with
            {
                Id = before?.Id,
                Name = store.FreeName(powder.Key, name, before?.Id),
                Note = before?.Note,   // The updated line keeps its note
                Covolume = _settings.Bnp1Covolume,
                HeatLoss = _settings.Bnp1HeatLoss,
            };
            entry = store.SetLine(powder.Key, entry);
            _bnp1Loaded = entry;
            Wrote(() => UndoBnp1Save(store, powder, before, entry, startBa, startBase, loaded, unsaved));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
            return;
        }
        _bnp1StartBa = ba;
        _bnp1StartBase = Bnp1BaseKind;
        _kolbeUnsaved = false;
        Log.Add(Strings.Format("Calibration_Bnp1Saved", powder.Key + ": " + Bnp1PowderViewModel.LineName(_bnp1Loaded!)));
    }

    /// <summary>A new User line's suggested name: the first ticked load's file name.</summary>
    string Suggested() => Checked().FirstOrDefault() is { } f ? System.IO.Path.GetFileNameWithoutExtension(f.Path) : Strings.Get("Bnp1_LineUnnamed");

    /// <summary>Save: each model with unsaved work, Gordon's then Kolbe's (Gordon's to the user database, Kolbe's as a
    /// User line); with none, the model shown, as before there were two. A model whose last fit did not help is left
    /// out and the log says so.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    async Task SaveToUserDb()
    {
        bool gordons = _gordonsUnsaved || _gordonsNoHelp, kolbe = _kolbeUnsaved || _kolbeNoHelp;
        if (!gordons && !kolbe) (gordons, kolbe) = (!ShowKolbe, ShowKolbe);
        if (gordons)
        {
            if (_gordonsNoHelp) Log.Add(Strings.Get("AutoFit_NotSavedGordons"));
            else await SaveGordons();
        }
        if (kolbe)
        {
            if (_kolbeNoHelp) Log.Add(Strings.Get("AutoFit_NotSavedKolbe"));
            else await SaveBnp1();
        }
    }

    /// <summary>Save of Gordon's model: to the user database, an update of the user's own entry or a dated copy.</summary>
    async Task SaveGordons()
    {
        if (Model is not { } m) return;
        var (unsaved, powder) = (_gordonsUnsaved, SelectedPowder);
        try
        {
            string name;
            UserEntry? added = null;
            if (PowderCalibrationSave.FindUserEntry(_user, m.Key) is { } own)
            {
                name = own.Get("pname");
                switch (await _dialogs.AskCalibrationSaveAsync(name))
                {
                    case CalibrationSaveChoice.Update:
                        var written = _user.Update("propellant", own, PowderCalibrationSave.UpdateOf(own, m));
                        var updated = name;
                        Wrote(() => UndoUserDbSave(() => _user.Restore("propellant", written, own), "Calibration_UndoneEntry", updated, unsaved, powder));
                        break;
                    case CalibrationSaveChoice.Copy:
                        name = PowderCalibrationSave.CopyName(m.Key, DateTime.Today);
                        added = _user.Add("propellant", PowderCalibrationSave.ToEntry(m, name));
                        break;
                    default:
                        return;
                }
            }
            else
            {
                name = PowderCalibrationSave.CopyName(m.Key, DateTime.Today);
                added = _user.Add("propellant", PowderCalibrationSave.ToEntry(m, name));
            }
            // a new copy: Undo takes it out again (as the DB editor below may leave it; the lambda sees the last one)
            if (added != null) Wrote(() => UndoUserDbSave(() => _user.Delete("propellant", added!), "Calibration_UndoneCopy", added!.Get("pname"), unsaved, powder));
            _gordonsUnsaved = false;
            // The name as saved: the user DB adds " CopyN" when the dated name is taken (a second save the same day).
            if (added != null) name = added.Get("pname");
            Log.Add(Strings.Format("Calibration_Saved", name));
            await _dialogs.ShowInfoAsync(Strings.Format("UserDb_Added", name));
            // After OK a new copy opens in the DB editor, so notes can be written into it.
            // Cancel keeps the copy as saved.
            if (added != null)
            {
                using var editor = new EntryEditorViewModel("propellant", added, _units, Strings.Plain("Picker_Edit"), _db, _dialogs);
                if (await _dialogs.EditEntryAsync(editor)) added = _user.Update("propellant", added, editor.Result());
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
        }
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    async Task ApplyToFiles()
    {
        if (Model is not { } m) return;
        var paths = Checked().Select(f => f.Path).ToList();
        if (paths.Count == 0) return;
        var list = string.Join("\n", paths.Select(System.IO.Path.GetFileName));
        if (!await _dialogs.ConfirmAsync(Strings.Format("Calibration_ApplyConfirm", list), Strings.Get("Calibration_Apply")))
            return;
        var open = _openDocs().Where(d => d.Path != null).ToList();
        LoadDocument? OpenOn(string path) => open.FirstOrDefault(d => string.Equals(Full(d.Path!), Full(path), RecentFiles.PathComparison));
        // each file's bytes before and after, so Undo can put it back
        var before = paths.Select(BytesOf).ToList();
        var (startBefore, unsaved, powder) = (StartModel, _gordonsUnsaved, SelectedPowder);
        var rows = PowderCalibrationSave.ApplyToFiles(m, paths, p => OpenOn(p)?.Changed == true);
        var applied = new List<(string Path, byte[] Before, byte[] After)>();
        for (int i = 0; i < rows.Count; i++)
            if (rows[i].Error == null && before[i] is { } b && BytesOf(rows[i].Path) is { } a) applied.Add((rows[i].Path, b, a));
        if (applied.Count > 0) Wrote(() => UndoApply(applied, paths[0], startBefore, unsaved, powder));
        bool any = false;
        foreach (var (path, error) in rows)
        {
            var name = System.IO.Path.GetFileName(path);
            if (error != null) { Log.Add(Strings.Format("Calibration_ApplyFailed", name, error)); continue; }
            Log.Add(Strings.Format("Calibration_Applied", name));
            _gordonsUnsaved = false;
            any = true;
            if (OpenOn(path) is { } doc) _reload(doc);
            Reread(path);
            // the first ticked file now holds the model: the gray start curve and Reset start from it
            if (path == paths[0]) StartModel = m;
        }
        if (any && Model == m) SetModel(m);   // the offsets of the files as written
    }

    static byte[]? BytesOf(string path)
    {
        try { return File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // What Undo takes back: this window's Saves and Applies, the newest last.
    readonly List<Func<Task>> _writes = [];

    void Wrote(Func<Task> undo)
    {
        _writes.Add(undo);
        UndoWriteCommand.NotifyCanExecuteChanged();
    }

    bool CanUndoWrite() => !Busy && _writes.Count > 0;

    /// <summary>Takes back the last Save or Apply made in this window: the load files, the user DB entry or the BNP1
    /// value go back to what they were. Something changed since is left as it is (a line in the log says so). The
    /// values on screen stay, so the fit can be saved or applied again.</summary>
    [RelayCommand(CanExecute = nameof(CanUndoWrite))]
    async Task UndoWrite()
    {
        if (_writes.Count == 0) return;
        var undo = _writes[^1];
        _writes.RemoveAt(_writes.Count - 1);
        UndoWriteCommand.NotifyCanExecuteChanged();
        await undo();
    }

    Task UndoApply(List<(string Path, byte[] Before, byte[] After)> files, string first, PowderModel? startBefore,
        bool unsaved, CalibrationPowderNode? powder)
    {
        var open = _openDocs().Where(d => d.Path != null).ToList();
        LoadDocument? OpenOn(string path) => open.FirstOrDefault(d => string.Equals(Full(d.Path!), Full(path), RecentFiles.PathComparison));
        bool any = false;
        foreach (var (path, before, after) in files)
        {
            var name = System.IO.Path.GetFileName(path);
            var error = OpenOn(path)?.Changed == true ? PowderCalibrationSave.Unsaved : PowderCalibrationSave.PutBack(path, before, after);
            if (error == PowderCalibrationSave.ChangedSince) { Log.Add(Strings.Format("Calibration_UndoChanged", name)); continue; }
            if (error != null) { Log.Add(Strings.Format("Calibration_UndoFailed", name, error)); continue; }
            Log.Add(Strings.Format("Calibration_UndoneFile", name));
            any = true;
            if (OpenOn(path) is { } doc) _reload(doc);
            Reread(path);
            if (path == first && SelectedPowder == powder) StartModel = startBefore;
        }
        if (any && SelectedPowder == powder)
        {
            _gordonsUnsaved = unsaved;
            if (Model is { } m) SetModel(m);   // the offsets of the files as they are again
        }
        return Task.CompletedTask;
    }

    async Task UndoUserDbSave(Func<bool> putBack, string done, string name, bool unsaved, CalibrationPowderNode? powder)
    {
        try
        {
            if (!putBack()) { Log.Add(Strings.Format("Calibration_UndoChanged", name)); return; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
            return;
        }
        Log.Add(Strings.Format(done, name));
        if (SelectedPowder == powder) _gordonsUnsaved = unsaved;
    }

    async Task UndoBnp1Save(Bnp1PowderStore store, CalibrationPowderNode powder, Bnp1Entry? before, Bnp1Entry written,
        double? startBa, Bnp1Base startBase, Bnp1Entry? loaded, bool unsaved)
    {
        var key = powder.Key;
        try
        {
            if (store.Lines(key).FirstOrDefault(l => l.Id == written.Id) != written) { Log.Add(Strings.Format("Calibration_UndoChanged", key)); return; }
            if (before != null) store.SetLine(key, before);
            else store.RemoveLine(key, written.Id!);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
            return;
        }
        Log.Add(Strings.Format("Calibration_UndoneBnp1", key));
        if (SelectedPowder == powder)
            (_bnp1StartBa, _bnp1StartBase, _bnp1Loaded, _kolbeUnsaved) = (startBa, startBase, loaded, unsaved);
    }

    // The written file's new propellant, so the list and a later Reset start from what is on disk.
    void Reread(string path)
    {
        foreach (var p in Powders)
            for (int i = 0; i < p.Files.Count; i++)
                if (string.Equals(Full(p.Files[i].Path), Full(path), RecentFiles.PathComparison))
                {
                    try
                    {
                        var f = PowderCalibration.Read(path);
                        var old = p.Files[i];
                        p.Files[i] = new CalibrationFileNode(f, () => FileTicked(p)) { IsChecked = old.IsChecked, OffCharges = old.OffCharges };
                    }
                    catch (InvalidDataException e) { Log.Add(Strings.Format("Calibration_Unreadable", e.Message)); }
                }
        UpdateFileNotes();
    }

    static StringComparer Comparer =>
        RecentFiles.PathComparison == StringComparison.Ordinal ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    /// <summary>The full path; a path the system refuses stays as written (it is then only unreadable).</summary>
    static string Full(string path)
    {
        try { return System.IO.Path.GetFullPath(path); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException) { return path; }
    }
}
