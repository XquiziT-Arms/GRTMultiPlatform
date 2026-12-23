// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Xml.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>Extras ▸ OBT's settings, one for the app and kept in the session (GRT's OBTChronoDistance, meters, and
/// OBTHalfNodes).</summary>
public sealed class ObtPrefs
{
    public double? ChronoDistance { get; set; }
    public bool HalfNodes { get; set; } = true;
}

/// <summary>One item of GRT's node popup; yellow above node 7, red above node 10.</summary>
public sealed record ObtNodeItem(ObtNode Node, string Text)
{
    public bool IsDoubtful => ObtTool.Level(Node) == ObtTool.NodeLevel.Doubtful;
    public bool IsUnreliable => ObtTool.Level(Node) == ObtTool.NodeLevel.Unreliable;
}

/// <summary>A line of the results page's notes: GRT's calibration and adjustment messages.</summary>
public sealed record ObtMessage(string Text, bool IsError);

/// <summary>GRT's OBTWin: page 1 the inputs, page 2 the calibrated results, the node list
/// and the node charge adjustment. Works on a copy of the load taken when it opens; the load itself is never
/// changed. Velocities in the result unit, the barrel length in its field's unit, the chronograph distance in m (ft
/// when the barrel length is in inches).</summary>
public sealed partial class ObtViewModel : ObservableObject
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    XDocument _load;
    readonly Settings _settings;
    /// <summary>Set by <see cref="DocumentViewModel.NewObt"/>: the workspace's current settings, read when a compute starts, so a
    /// model switch while the window is open applies to the next compute.</summary>
    public Func<Settings>? SettingsSource { get; init; }
    Settings Current => SettingsSource?.Invoke() ?? _settings;
    string _modelLabel = "";
    /// <summary>Which model made the numbers shown: "" for GRT, "BNP1 model" for BNP1 mode.</summary>
    public string ModelLabel { get => _modelLabel; private set { if (_modelLabel == value) return; _modelLabel = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasModelLabel)); } }
    public bool HasModelLabel => ModelLabel.Length > 0;
    /// <summary>Set by <see cref="DocumentViewModel.NewObt"/>: the workspace's current units, read by <see cref="RefreshUnits"/>.</summary>
    public Func<UnitSet>? UnitsSource { get; init; }
    UnitSet _units;
    UnitDef _vel;
    bool _feet;
    readonly double _xe;
    /// <summary>The velocity and chronograph boxes' text as the tool last filled it, with the value it stands for
    /// (m/s, m): a unit change re-formats that value, never the rounded text.</summary>
    (string Text, double Si)? _velocityShown, _chronoShown;
    readonly ObtPrefs _prefs;
    readonly IDialogs _dialogs;
    readonly LoadDocument _doc;
    readonly Func<string, Task>? _openCopy;
    readonly string _name;
    readonly string? _folder;
    readonly double _chargeKg;
    ObtCalibration? _cal;
    readonly CancellationTokenSource _cts = new();
    double? _adjustedKg;
    Result? _adjusted;
    string? _adjustMessage;
    bool _adjustFailed;

    /// <param name="stepKg">The selected ladder box's charge; null for the load's own.</param>
    /// <param name="openCopy">Opens a written copy as the active load, as GRT does.</param>
    /// <param name="measuredVelocity">A measured velocity (m/s) for the velocity box, still editable.</param>
    public ObtViewModel(LoadDocument doc, UnitSet units, Settings settings, double? stepKg, ObtPrefs prefs, IDialogs dialogs,
        Func<string, Task>? openCopy = null, double? measuredVelocity = null)
    {
        (_units, _settings, _prefs, _dialogs, _openCopy, _doc) = (units, settings, prefs, dialogs, openCopy, doc);
        var snapshot = doc.Snapshot();
        _load = stepKg is { } kg ? ObtTool.WithCharge(snapshot, kg) : snapshot;
        var (w, p) = GrtLoad.Parse(_load);
        _chargeKg = p.mc;
        _name = doc.Path is { } path ? Path.GetFileName(path) : doc.Caption + ".grtload";
        _folder = Path.GetDirectoryName(doc.Path);
        FileName = _name;

        _xe = w.xe;
        ShowUnits();
        if (measuredVelocity is { } mv) _velocityShown = (_velocityText = Fixed(_vel, mv), mv);
        var start = ObtTool.Run(_load, settings);
        _modelLabel = ResultView.ModelText(start.ModelLabel);
        BltText = Blt(start);

        // 0 (a radar chronograph at the muzzle) until a distance is saved, so Auto Fit works at once
        _chronoShown = (_chronoText = Distance(prefs.ChronoDistance ?? 0), prefs.ChronoDistance ?? 0);
        var ld = new LoadDocument(_load);
        double g1 = ld.GetNumber("projectile", "g1bc"), g7 = ld.GetNumber("projectile", "g7bc");
        _bcText = g1 > 0 ? g1.ToString("0.###", Inv) : "";
        _g7Text = g7 > 0 ? g7.ToString("0.###", Inv) : "";
        _halfNodes = prefs.HalfNodes;
        ComputeCommand = new AsyncRelayCommand(ComputeAsync, () => MuzzleVelocity != null && !Busy);
        ComputeChargeCommand = new AsyncRelayCommand(ComputeChargeAsync, () => SelectedNode != null && _cal?.Load != null && !Busy);
        CreateCopyCommand = new AsyncRelayCommand(CreateCopyAsync, () => _cal?.Load != null && !Busy);
        AutoFitCommand = new AsyncRelayCommand(AutoFitAsync, () => NewAutoFit != null && ChronoMetres is { } d && BcValid && G7Valid
            && (d == 0 || Bc != null || G7 != null) && !Busy && !IsResults);
    }

    static string Blt(Result r) => ResultView.HasNumbers(r) ? r.BulletLeadTime10Pmax.ToString("0.0000", Inv) : "-";

    /// <summary>Set by <see cref="DocumentViewModel.NewObt"/>: the load open in a tab on a path, if any (every window's).
    /// Create copy refuses a path whose tab has unsaved edits and reads an unedited one back after writing.</summary>
    public Func<string, LoadDocument?>? FindOpen { get; init; }
    /// <summary>Reads an open load back from its file after Create copy replaced it (the main window also refreshes the
    /// tab's header); <see cref="GrtLoadFile.Reload"/> when not set.</summary>
    public Action<LoadDocument>? ReloadOpen { get; init; }

    public string FileName { get; }
    public string BarrelLengthText { get; private set; } = "";
    public string BarrelLengthUnit { get; private set; } = "";
    public string BltText { get; private set; }
    public string VelocityLabel { get; private set; } = "";
    public string VelocityUnit { get; private set; } = "";
    public string ChronoUnit { get; private set; } = "";

    /// <summary>The units' part of page 1 from the stored values: the barrel length, the labels, the velocity unit.</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_vel))]
    void ShowUnits()
    {
        var xe = _units["xe", Quantity.Length];
        BarrelLengthText = Fixed(xe, _xe);
        BarrelLengthUnit = xe.Label;
        _feet = xe == UnitCatalog.Inch;
        ChronoUnit = _feet ? "ft" : "m";
        _vel = _units.Result(Quantity.Velocity);   // The unit over the diagram, a ruler click included
        VelocityUnit = _vel.Label;
        VelocityLabel = Strings.Format("Obt_Velocity", ResultView.Charge(_chargeKg, _units));
        foreach (var name in new[] { nameof(BarrelLengthText), nameof(BarrelLengthUnit), nameof(ChronoUnit), nameof(VelocityUnit), nameof(VelocityLabel) })
            OnPropertyChanged(name);
    }

    /// <summary>The main window changed its units (View ▸ Units): the boxes, labels and results show them from the
    /// values kept in m/s and m, so going back gives the same text. A box whose text the tool did not fill converts
    /// from the number typed; one holding refused text keeps it.</summary>
    public void RefreshUnits()
    {
        if (UnitsSource?.Invoke() is not { } units) return;
        double? velocity = _velocityShown is { } vs && VelocityText == vs.Text ? vs.Si : Velocity;
        double? chrono = _chronoShown is { } cs && ChronoText == cs.Text ? cs.Si : ChronoMetres;
        _units = units;
        ShowUnits();
        if (velocity is { } v) _velocityShown = (VelocityText = Fixed(_vel, v), v);
        if (chrono is { } d)
        {
            _chronoShown = (ChronoText = Distance(d), d);
            _prefs.ChronoDistance = d;   // not the rounded text's metres
        }
        OnPropertyChanged(nameof(MuzzleVelocityText));
        if (_cal != null) ShowState();
    }

    /// <summary>A value in <paramref name="u"/> with the unit's decimals, as the fields show it.</summary>
    static string Fixed(UnitDef u, double si) => u.FromBase(si).ToString("0." + new string('0', u.Decimals), Inv);

    /// <summary>The chronograph distance box's text for <paramref name="metres"/>.</summary>
    string Distance(double metres) => (_feet ? metres / Units.Foot : metres).ToString("0.###", Inv);

    public IAsyncRelayCommand ComputeCommand { get; }
    public IAsyncRelayCommand ComputeChargeCommand { get; }
    public IAsyncRelayCommand CreateCopyCommand { get; }

    /// <summary>Page 1 ▸ Auto Fit…: fits the original powder to every chrono string of the load at
    /// once, in a guided window. Needs the chronograph distance (and a BC when it is not at the muzzle), not a reading.</summary>
    public IAsyncRelayCommand AutoFitCommand { get; }

    /// <summary>Set by <see cref="DocumentViewModel.NewObt"/>: the Auto Fit window's view model for the chronograph
    /// distance (m) and G1 and G7 BCs (0: none). Throws InvalidDataException when the load has no chrono strings.</summary>
    public Func<double, double, double, ObtAutoFitViewModel>? NewAutoFit { get; init; }
    public bool HasAutoFit => NewAutoFit != null;

    async Task AutoFitAsync()
    {
        if (NewAutoFit is not { } make || ChronoMetres is not { } d) return;
        ObtAutoFitViewModel vm;
        try { vm = make(d, Bc ?? 0, G7 ?? 0); }
        catch (InvalidDataException) { await _dialogs.ShowInfoAsync(Strings.Get("AutoFit_NoStrings")); return; }
        await _dialogs.ShowObtAutoFitAsync(vm);
        if (vm.UsedKolbe != null) _load = Bnp1LoadBa.WithOwnBaOf(_load, _doc.Snapshot());
        if (vm.Used is { } m) UseFitted(m);
        else if (vm.UsedKolbe != null) UseFitted(null);
    }

    /// <summary>After Auto Fit's Use this powder: this window works on the fitted powder (and Kolbe Ba) from now on (the
    /// load in the tab got it too); its bullet lead time is worked out again.</summary>
    internal void UseFitted(PowderModel? m)
    {
        if (m != null) _load = m.ApplyTo(_load, keepTemperature: true);
        var start = ObtTool.Run(_load, Current);
        BltText = Blt(start);
        OnPropertyChanged(nameof(BltText));
    }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(VelocityValid), nameof(MuzzleVelocityText))] string _velocityText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ChronoValid), nameof(BcValid), nameof(G7Valid), nameof(MuzzleVelocityText))]
    string _chronoText;
    /// <summary>The G1 BC box (GRT's tf_bc).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BcValid), nameof(G7Valid), nameof(MuzzleVelocityText))] string _bcText;
    /// <summary>The G7 BC box, used when there is no G1 BC.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BcValid), nameof(G7Valid), nameof(MuzzleVelocityText))] string _g7Text;

    /// <summary>False: page 1 (inputs); true: page 2 (results).</summary>
    [ObservableProperty] bool _isResults;
    partial void OnIsResultsChanged(bool value) => AutoFitCommand.NotifyCanExecuteChanged();
    [ObservableProperty] bool _busy;
    [ObservableProperty] bool _halfNodes;
    [ObservableProperty] ObtNodeItem? _selectedNode;
    [ObservableProperty] IReadOnlyList<SummaryRow> _summary = [];
    [ObservableProperty] IReadOnlyList<ObtMessage> _messages = [];
    [ObservableProperty] string _currentBltText = "-";
    [ObservableProperty] string _targetObtText = "-";
    [ObservableProperty] string _chargeText = "-";

    public ObservableCollection<ObtNodeItem> Nodes { get; } = new();

    partial void OnVelocityTextChanged(string value) => ComputeCommand.NotifyCanExecuteChanged();
    partial void OnBcTextChanged(string value)
    {
        ComputeCommand.NotifyCanExecuteChanged();
        AutoFitCommand.NotifyCanExecuteChanged();
    }
    partial void OnG7TextChanged(string value)
    {
        ComputeCommand.NotifyCanExecuteChanged();
        AutoFitCommand.NotifyCanExecuteChanged();
    }

    partial void OnChronoTextChanged(string value)
    {
        if (ChronoMetres is { } m) _prefs.ChronoDistance = m;
        ComputeCommand.NotifyCanExecuteChanged();
        AutoFitCommand.NotifyCanExecuteChanged();
    }

    partial void OnBusyChanged(bool value)
    {
        AutoFitCommand.NotifyCanExecuteChanged();
        ComputeCommand.NotifyCanExecuteChanged();
        ComputeChargeCommand.NotifyCanExecuteChanged();
        CreateCopyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Set by <see cref="DocumentViewModel.NewObt"/>: the half-node choice for the results header's optimal
    /// barrel time (GRT's OBTHalfNodes is one setting for both), so every open load computes with it.</summary>
    public Action<bool>? HalfNodesApplied { get; init; }

    /// <summary>GRT's halfnodes_Action: the list again (no new run), nearest selected; kept in the session and used by
    /// the results header too.</summary>
    partial void OnHalfNodesChanged(bool value)
    {
        _prefs.HalfNodes = value;
        HalfNodesApplied?.Invoke(value);
        if (_cal?.Result != null) ListNodes();
    }

    /// <summary>True while the tool lists the nodes and selects one itself.</summary>
    bool _listing;

    /// <summary>A new node: its target; the charge found for the old one no longer applies. A node above 7 the
    /// user picks brings up a note they click away; not when the tool selects it.</summary>
    partial void OnSelectedNodeChanged(ObtNodeItem? value)
    {
        TargetObtText = value != null ? Ms(value.Node.Time) : "-";
        ClearAdjustment();
        ComputeChargeCommand.NotifyCanExecuteChanged();
        if (!_listing && value != null && ObtTool.Level(value.Node) != ObtTool.NodeLevel.Normal)
            _dialogs.ShowInfoAsync(Strings.Get("Obt_DoubtfulNode")).Forget();
    }

    static double? Num(string text) => FieldViewModel.TryParse(text, out double v) ? v : null;

    double? Velocity => Num(VelocityText) is { } v && v > 0 ? _vel.ToBase(v) : null;
    double? ChronoMetres => Num(ChronoText) is { } d && d >= 0 ? (_feet ? d * Units.Foot : d) : null;
    double? Bc => Num(BcText) is { } b && b > 0 ? b : null;
    double? G7 => Num(G7Text) is { } b && b > 0 ? b : null;

    /// <summary>A BC is needed only when the chronograph is not at the muzzle (0 or not yet typed: not needed).</summary>
    bool BcNeeded => ChronoMetres is > 0;

    public bool VelocityValid => Velocity != null;
    public bool ChronoValid => ChronoMetres != null;
    /// <summary>A box is red when its text is not a BC, or when a BC is needed and neither box has one; an empty box is
    /// fine while the other has a BC or none is needed.</summary>
    public bool BcValid => BcBoxValid(BcText, Bc);
    public bool G7Valid => BcBoxValid(G7Text, G7);
    bool BcBoxValid(string text, double? bc) =>
        bc != null || string.IsNullOrWhiteSpace(text) && (!BcNeeded || Bc != null || G7 != null);

    /// <summary>v0 in m/s, null while an input is missing or invalid. G1 first, then G7; no BC at 0 m.</summary>
    double? MuzzleVelocity => Velocity is { } v && ChronoMetres is { } d && BcValid && G7Valid
        ? ObtTool.MuzzleVelocity(v, d, Bc ?? 0, G7 ?? 0) : null;

    /// <summary>GRT's "Muzzle velocity (recalculated) = …", in the velocity unit; "-" while it cannot be worked out.</summary>
    public string MuzzleVelocityText => MuzzleVelocity is { } v ? Speed(v) : "-";

    string Speed(double ms) => _vel.FromBase(ms).ToString(_vel.Decimals == 0 ? "0" : "0.0", Inv);
    static string Ms(double ms) => ms.ToString("0.0000", Inv) + " ms";

    [RelayCommand]
    void Back() => IsResults = false;

    /// <summary>The window is closing: a running calibration or charge search stops.</summary>
    public void Cancel() => _cts.Cancel();

    async Task ComputeAsync()
    {
        if (MuzzleVelocity is not { } target) return;
        Busy = true;
        try
        {
            var load = _load;
            var settings = Current;
            var ct = _cts.Token;
            _cal = await Task.Run(() => ObtTool.CalibrateToVelocity(load, settings, target, ct), ct);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e)
        {
            Busy = false;
            await _dialogs.ShowErrorAsync(Strings.Format("Compute_Failed", e.Message));
            return;   // the inputs page stays
        }
        finally { Busy = false; }
        _adjustedKg = null;
        _adjusted = null;
        _adjustMessage = null;
        IsResults = true;
        if (_cal.Result is { } r)
        {
            ModelLabel = ResultView.ModelText(r.ModelLabel);
            CurrentBltText = Ms(r.BulletLeadTime10Pmax);
            ListNodes();
        }
        else
        {
            CurrentBltText = "-";
            ListNodes();
        }
        ShowState();
        CreateCopyCommand.NotifyCanExecuteChanged();
    }

    bool ShotStartTooHigh => _cal is { Load: { } l, Result: { } r } && ObtTool.ShotStartTooHigh(l, r);

    /// <summary>GRT's ComputeOBT: the nodes of the calibrated lead time, nearest selected. From node 1 up, 5
    /// entries each side of the nearest (<see cref="ObtTool.Listed"/>). None when the shot starts at or above 10 % pmax.</summary>
    void ListNodes()
    {
        _listing = true;
        try { FillNodes(); }
        finally { _listing = false; }
    }

    void FillNodes()
    {
        Nodes.Clear();
        if (_cal is not { Load: { } load, Result: { } r } || ShotStartTooHigh) { SelectedNode = null; return; }
        var (nodes, nearest) = ObtTool.Listed(Obt.Nodes(GrtLoad.Parse(load).W.xe, r.BulletLeadTime10Pmax, HalfNodes));
        ObtNodeItem? selected = null;
        foreach (var n in nodes)
        {
            var text = Strings.Format("Obt_NodeItem", n.Name, n.Time.ToString("0.0000", Inv), ObtTool.DeviationText(n.Deviation));
            if (nearest != null)
                text += ObtTool.Direction(n, nearest) switch
                {
                    ObtTool.Powder.More => Strings.Get("Obt_MorePowder"),
                    ObtTool.Powder.Less => Strings.Get("Obt_LessPowder"),
                    _ => "",
                };
            var item = new ObtNodeItem(n, text);
            Nodes.Add(item);
            if (n == nearest) selected = item;
        }
        SelectedNode = selected;
    }

    void ClearAdjustment()
    {
        if (_adjustedKg == null && _adjustMessage == null) return;
        _adjustedKg = null;
        _adjusted = null;
        _adjustMessage = null;
        ShowState();
    }

    /// <summary>The summary of the latest run (the adjusted charge's once there is one), the charge and the notes.</summary>
    void ShowState()
    {
        var messages = new List<ObtMessage>();
        if (_cal == null) { Messages = messages; return; }
        if (_cal.Error == ObtTool.CalibrationBnp1) messages.Add(new(Strings.Get("Obt_CalibrationBnp1"), true));
        else if (_cal.Error != null) messages.Add(new(Strings.Get("Obt_CalibrationFailed"), true));
        else messages.Add(new(Strings.Get("Obt_CalibrationOk"), false));
        if (ShotStartTooHigh) messages.Add(new(Strings.Get("Obt_ShotStartError"), true));
        if (_cal.Error == null)   // GRT: after the 10 % Pmax check
        {
            var limit = (ObtTool.MaxDeviation * 100).ToString("0.0", Inv) + "%";
            foreach (var name in ObtTool.DeviationErrors(_cal))
                messages.Add(new(Strings.Format("Obt_DeviationError", name, limit), true));
        }
        if (_adjustMessage != null) messages.Add(new(_adjustMessage, _adjustFailed));
        Messages = messages;
        ChargeText = _adjustedKg is { } kg ? ResultView.Charge(kg, _units) : "-";
        Summary = _cal.Result is { } r ? SummaryOf(_adjusted ?? r, _adjustedKg ?? _chargeKg) : [];
    }

    /// <summary>GRT's values over its diagram: powder mass to Deviation (Ba). κ is the propellant's k.</summary>
    IReadOnlyList<SummaryRow> SummaryOf(Result r, double chargeKg)
    {
        var c = _cal!;
        var p = _units.Result(Quantity.Pressure);
        static string Pct(double f) => (f * 100).ToString("0.0", Inv) + " %";
        string dev = (c.Factor * 100).ToString("+0.000;-0.000;+0.000", Inv) + " %";
        return
        [
            new(Strings.Get("Obt_PowderMass"), ResultView.Charge(chargeKg, _units)),
            new(Strings.Get("Obt_MaxPressure"), p.FromBase(r.MaxPressure).ToString("0", Inv) + " " + p.Label, ResultKind.Pressure),
            new(Strings.Get("Result_MuzzleVelocity"), Speed(r.MuzzleVelocity) + " " + _vel.Label, ResultKind.Velocity),
            new(Strings.Get("Obt_Blt"), Ms(r.BulletLeadTime10Pmax), ResultKind.Time),
            new(Strings.Get("Obt_LoadRatio"), Pct(r.LoadRatio)),
            new(Strings.Get("Obt_Burnt"), Pct(r.z)),
            new(Strings.Get("Obt_Kappa"), c.K.ToString("0.0000", Inv)),
            new(Strings.Get("Obt_Ba"), c.Ba.ToString("0.0000", Inv)),
            new(Strings.Get("Obt_DeviationK"), dev),
            new(Strings.Get("Obt_DeviationBa"), dev),
        ];
    }

    /// <summary>GRT's calibrateToCharge on the calibrated copy: the charge whose lead time reaches the node.</summary>
    async Task ComputeChargeAsync()
    {
        if (SelectedNode is not { } node || _cal?.Load is not { } load) return;
        Busy = true;
        ChargeSearchResult found;
        var settings = Current;
        var ct = _cts.Token;
        try { found = await Task.Run(() => ObtTool.AdjustCharge(load, settings, node.Node.Time, ct), ct); }
        catch (OperationCanceledException) { return; }
        catch (Exception e)
        {
            Busy = false;
            await _dialogs.ShowErrorAsync(Strings.Format("Compute_Failed", e.Message));
            return;
        }
        finally { Busy = false; }
        if (node != SelectedNode) return;   // another node was picked meanwhile
        if (found.Result is { } fr) ModelLabel = ResultView.ModelText(fr.ModelLabel);
        _adjustFailed = found.Failed;
        _adjustMessage = Strings.Get(_adjustFailed ? "Obt_AdjustFailed" : "Obt_AdjustOk");
        _adjustedKg = _adjustFailed ? null : found.ChargeKg;
        _adjusted = _adjustFailed ? null : found.Result;
        ShowState();
    }

    /// <summary>"Create grtload file copy with the calibrated values.": the calibrated powder and, once computed, the
    /// node's charge, saved where the user picks (the save dialog asks before replacing a file).</summary>
    async Task CreateCopyAsync()
    {
        if (_cal?.Load is not { } load) return;
        var path = await _dialogs.SaveLoadAsync(ObtTool.CopyName(_name), _folder);
        if (path == null) return;
        // The file may be open in a tab (an earlier copy, or the source itself). With unsaved edits it is refused,
        // as Save refuses a file open in another tab; unedited, the tab is read back so it shows what was written
        // and can never save the old values over it.
        var open = FindOpen?.Invoke(path);
        if (open is { Changed: true })
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveOpenInTab", path));
            return;
        }
        try { ObtTool.WriteCopy(load, _adjustedKg, path); }
        catch (IOException e) { await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message)); return; }
        if (open != null)
        {
            try { (ReloadOpen ?? GrtLoadFile.Reload)(open); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Xml.XmlException)
            {
                await _dialogs.ShowErrorAsync(Strings.Format("Error_OpenFailed", path, e.Message));
                return;
            }
        }
        if (_openCopy != null) await _openCopy(path);
    }
}
