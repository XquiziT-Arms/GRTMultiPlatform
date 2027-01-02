// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.Xml.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Fields;
using Grt.App.Services;
using Grt.Core;
using Grt.Core.Import;
using Grt.Core.Report;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>One tab. Workspace events arrive on any thread; every UI-visible change goes through
/// <c>post</c> (Dispatcher.UIThread.Post in the app, inline in tests). After Dispose it ignores events.</summary>
public sealed partial class DocumentViewModel : ObservableObject, IChartSource, IDisposable
{
    readonly Workspace _ws;
    readonly ReloadingDb _db;
    readonly UserDb _user;
    readonly IDialogs _dialogs;
    readonly MeasurementClipboard _clipboard;
    readonly ShotGroupPrefs? _shotGroups;
    readonly Action<Action> _post;

    /// <summary>Runs an action on the thread this view model's changes come on, after the current one (or at once
    /// where the post runs inline).</summary>
    internal Action<Action> Post => _post;
    ReportPages? _pages;
    bool _disposed;

    public DocumentViewModel(Workspace ws, LoadDocument doc, ReloadingDb db, UserDb user, IDialogs dialogs, Action<Action> post,
        MeasurementClipboard? clipboard = null, ReportPages? pages = null, ShotGroupPrefs? shotGroups = null)
    {
        _ws = ws;
        _pages = pages;
        _db = db;
        _user = user;
        _dialogs = dialogs;
        _post = post;
        _clipboard = clipboard ?? new();
        _shotGroups = shotGroups;
        Document = doc;
        _awaitsPicks = doc.Path == null && !HasComponents;   // a new load, not a file or a copy
        Groups = FieldCatalog.Groups
            .Select(g => new FieldGroupViewModel(g, g.Fields.Select(f => new FieldViewModel(doc, f, () => _ws.Units)).ToList()))
            .ToList();
        foreach (var f in Groups.SelectMany(g => g.Fields))
            if (f.Def.Quantity is { } q)
                f.ChangeUnit = new RelayCommand(() => _ws.SetUnits(_ws.Units.Cycle(f.Def.Name, q)));
        PickCommand = new AsyncRelayCommand<FieldGroupViewModel>(PickAsync, g => g is { HasPicker: true });
        AddToDbCommand = new AsyncRelayCommand<FieldGroupViewModel>(AddToDbAsync, g => g is { HasPicker: true });
        GunDbCommand = new AsyncRelayCommand(GunDbAsync);
        PowderMassCommand = new AsyncRelayCommand(PowderMassAsync);
        Field("propellant", "mc").Assist = PowderMassCommand;
        InitialPressureCommand = new AsyncRelayCommand(InitialPressureAsync);
        // GRT's Initial pressure row is caliber ps, the solver's; its SetValue writes the bullet's gpressure too
        var ps = Field("caliber", "ps");
        ps.Assist = InitialPressureCommand;
        ps.AfterWrite = () => { if (ps.BaseValue is { } v) Field("projectile", "gpressure").SetBase(v); };
        Field("caliber", "oal").AfterWrite = OalTyped;   // OAL and seating depth move together
        Field("projectile", "gdepth").AfterWrite = OalFromSeating;
        Field("projectile", "glen").AfterWrite = KeepLengths;   // a longer bullet or case keeps the OAL (or CBTO)
        Field("caliber", "caselen").AfterWrite = KeepLengths;
        Field("caliber", "oal").MeasureNote = OalNote;
        Field("projectile", "cbto").AfterWrite = SeatFromComparator;   // CBTO + BBTO set the seating depth
        Field("projectile", "bbto").AfterWrite = SeatFromComparator;
        doc.ValueChanged += OnWholeLoadForComparator;   // Undo, Redo, Reload
        Field("projectile", "gfriction").InfoWindow = new AsyncRelayCommand(() => _dialogs.ShowInfoFrictionAsync());
        Field("projectile", "gUBCS").InfoWindow = new AsyncRelayCommand(() => _dialogs.ShowInfoMaterialAsync(new InfoMaterialViewModel()));
        Field("projectile", "gUBCS").Edit = UbcsViewModel.Command(Field("projectile", "gUBCS"), _dialogs, UbcsToDbAsync);
        foreach (var name in UserFields.Keys)   // the user's own names and Results lines
            Field("gun", name).Rename = new AsyncRelayCommand(() => RenameUserFieldAsync(name));
        UserFields.Changed += OnUserFieldsChanged;
        var jump = Field("gun", "gjump");   // GRT locks the jump behind its warning
        jump.Unlock = new AsyncRelayCommand(UnlockJumpAsync);
        UpdateJump(jump, doc);
        // The caliber (its caliberfile) decides straight-wall, so any section can change it
        _jump = jump;
        doc.ValueChanged += OnValueChangedForJump;
        TailCommand = new AsyncRelayCommand(TailAsync);
        Field("projectile", "gTailType").Assist = TailCommand;
        LadderStepsCommand = new AsyncRelayCommand(LadderStepsAsync);
        Field("propellant", "laddermc").Assist = LadderStepsCommand;
        Field("propellant", "mc").Check = LadderCheck;
        Field("propellant", "mc").Recheck();
        Field("caliber", "Dz").Check = DiameterCheck;   // Barrel grooves and projectile within 0.001"
        Field("projectile", "Dbul").Check = DiameterCheck;
        RecheckDiameters();
        ShowLadderMode();
        AeffCommand = new AsyncRelayCommand(AeffAsync);
        Field("caliber", "Aeff").Assist = AeffCommand;
        PtCommand = new AsyncRelayCommand(PtAsync);
        Field("propellant", "pt").Assist = PtCommand;
        PcdCommand = new AsyncRelayCommand(PcdAsync);
        Field("propellant", "pcd").Assist = PcdCommand;
        LeakageCommand = new AsyncRelayCommand(LeakageAsync);
        var actions = new SearchActions(PickCommand, AddToDbCommand, GunDbCommand, DbReason);
        LeftRows = GridRows.Left(Groups, actions, LeakageCommand);
        ProjectileRows = GridRows.Projectile(Groups, actions);
        Bnp1Panel = new Bnp1PowderViewModel(doc, () => Bnp1Store)
        {
            Settings = () => (ModelSettings.Bnp1HeatLoss, ModelSettings.Bnp1Covolume),
            OpenList = KolbeList,
        };
        PropellantRows = GridRows.Propellant(Groups, actions);
        CompactRows = GridRows.Compact(Groups, actions, LeakageCommand);
        _propellantAll = GridRows.WithBnp1Propellant(PropellantRows, Bnp1Panel);
        _compactAll = GridRows.WithBnp1Compact(CompactRows, Bnp1Panel);
        // BNP1 alone: without what BNP1 does not read, so its base and Ba row follows the propellant's 🔍 row
        _propellantBnp1 = GridRows.ForBnp1Alone(_propellantAll);
        _compactBnp1 = GridRows.ForBnp1Alone(_compactAll);
        _projectileBnp1 = GridRows.ForBnp1Alone(ProjectileRows);
        Bnp1Panel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Bnp1PowderViewModel.UsedText)) foreach (var r in PropellantSearch()) r.Update();
        };
        foreach (var r in InfoRows())
            if (r.CycleUnit is { } cycle) r.ChangeUnit = new RelayCommand(() => _ws.SetUnits(cycle(_ws.Units)));
        AppendixTabs = new(LoadAppendix.Read(doc).Select(NewTab));
        // A load always opens on Results; a saved hasfocus tab is kept, not shown.
        _ws.Computed += OnComputed;
        _ws.ComputeStarted += OnComputeStarted;
        _ws.DataChanged += OnDataChanged;
        _ws.UnitChanged += OnUnitChanged;
        _run = doc.CurveFocusIdx - 1;   // GRT's CurveFocusIdx: 0 the load (-1 here), n step n−1
        RestoreOverlays();
        // Undo, Redo and Reload put back an older appendix: write the overlays shown into it again.
        doc.ValueChanged += OnWholeLoadForOverlays;
        ApplyState();
    }

    /// <summary>The Primer Impulse Jump: usable for a straight-wall case only (Engine.CaseShape, which the solver
    /// also follows); otherwise grayed behind its Unlock button, with the reason as its tip. The value stays in the file.
    /// shallow-shouldered cases (7.62 x 39, 9.3 x 62, .35 Whelen) can jump too, so that Unlock asks
    /// to use it for this load anyway (gun gjumpAnyCase, which the solver follows too).</summary>
    static void UpdateJump(FieldViewModel jump, LoadDocument doc)
    {
        bool usable = JumpAvailable(doc) || JumpAnyCase(doc);
        jump.IsMuted = !usable;
        jump.UnavailableTip = usable ? null
            : Strings.Get("Field_Gjump_StraightWallOnly") + " " + Strings.Get("Field_Gjump_AnyCase_Tip");
        jump.IsLocked = !usable || JumpLocked(doc);
        // A jump that runs adds to the eff. case volume, so its label turns red and its tip says so
        jump.Warning = usable && doc.GetNumber("gun", "gjump") > 0 ? Strings.Get("Field_Gjump_Active_Tip") : null;
    }

    /// <summary>The load's case is straight-wall, so the Primer Impulse Jump counts.</summary>
    public static bool JumpAvailable(LoadDocument doc) => Grt.Engine.CaseShape.IsStraightWall(n => doc.GetVar("caliberfile", n));

    /// <summary>The user turned the straight-wall restriction off for this load.</summary>
    public static bool JumpAnyCase(LoadDocument doc) =>
        string.Equals(doc.Get("gun", "gjumpAnyCase")?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>GRT's jump lock: open once the user unlocked it (gjumpUnlock) or when the load already has a jump.</summary>
    static bool JumpLocked(LoadDocument doc) =>
        !string.Equals(doc.Get("gun", "gjumpUnlock"), "true", StringComparison.OrdinalIgnoreCase) && doc.GetNumber("gun", "gjump") == 0;

    async Task UnlockJumpAsync()
    {
        if (!JumpAvailable(Document) && !JumpAnyCase(Document))
        {
            if (!await _dialogs.ConfirmAsync(Strings.Get("Field_Gjump_AnyCase_Ask"), Strings.Get("Field_Gjump_AnyCase_Yes"))) return;
            Document.Set("gun", "gjumpAnyCase", "true", type: "boolean");
            if (!JumpLocked(Document)) return;   // a saved jump opens as soon as it counts
        }
        if (await _dialogs.ShowInfoGjumpAsync()) Document.Set("gun", "gjumpUnlock", "true", type: "boolean");
    }

    public LoadDocument Document { get; }
    public IReadOnlyList<FieldGroupViewModel> Groups { get; }
    /// <summary>GRT's three grids: caliber + gun (left), projectile and propellant (middle).</summary>
    IEnumerable<InfoRow> InfoRows() => LeftRows.Concat(ProjectileRows).Concat(PropellantRows).Concat(CompactRows).OfType<InfoRow>();

    /// <summary>BNP1 mode's two powder values (base and Ba), a row in the propellant lists shown only in BNP1 mode.</summary>
    public Bnp1PowderViewModel Bnp1Panel { get; }
    /// <summary>The store behind <see cref="Bnp1Panel"/> (set by the window; null = none).</summary>
    public Bnp1PowderStore? Bnp1Store { get; set; }

    /// <summary>BNP1 mode is on (set by the window for every tab): the panel's rows show.</summary>
    public bool Bnp1Mode
    {
        get => Bnp1Panel.IsVisible;
        set
        {
            Bnp1Panel.IsVisible = value;
            Bnp1Panel.Refresh();
            foreach (var r in PropellantSearch()) r.UseKolbe(value ? KolbeListCommand : null, () => Bnp1Panel.UsedText);
            MuteBnp1Unused();
            OnPropertyChanged(nameof(ModelTag));
            OnPropertyChanged(nameof(TabName));
        }
    }

    /// <summary>The propellant's name rows of both lists: with Kolbe's model they open the Kolbe list.</summary>
    IEnumerable<SearchRow> PropellantSearch() =>
        PropellantRows.Concat(CompactRows).OfType<SearchRow>().Where(r => r.Group.Def.Section == "propellant").Distinct();

    /// <summary>Opens the Kolbe powders list at a powder (the window's; null = none: the row does nothing).</summary>
    public Action<PowderName?>? OpenKolbeList { get; set; }

    /// <summary>Called once when a new load has its cartridge, projectile and powder: the window's note that their
    /// values are defaults to verify (null = none).</summary>
    public Func<Task>? NewLoadPicked { get; set; }

    bool _awaitsPicks;

    bool HasComponents => new[] { "caliber", "projectile", "propellant" }
        .All(t => DbEntry.NameInput(t) is { } name && !string.IsNullOrWhiteSpace(Document.Get(t, name)));

    async Task TellNewLoadAsync()
    {
        if (!_awaitsPicks || !HasComponents) return;
        _awaitsPicks = false;
        if (NewLoadPicked is { } tell) await tell();
    }

    /// <summary>The propellant pane's title with Kolbe's model: the Kolbe list at this load's powder.</summary>
    [RelayCommand]
    void KolbeList() => OpenKolbeList?.Invoke(Bnp1Panel.Powder);

    /// <summary>The Kolbe list's Use in the load: the load takes a powder's default (<paramref name="line"/> null) or one of
    /// its User lines. Another powder than the load's is first put in from the database (or the user's propellants), as the
    /// propellant list does, in the same Undo step. False when nothing changed.</summary>
    public async Task<bool> UseKolbeAsync(PowderName powder, Bnp1Entry? line)
    {
        if (Document.Locked) return false;
        void Take()
        {
            if (line is null) Bnp1LoadBa.Remove(Document);
            else Bnp1LoadBa.Set(Document, line);
        }
        if (Bnp1Panel.Powder == powder) Take();
        else
        {
            var item = _db.Search("propellant", powder.Name, int.MaxValue).FirstOrDefault(i => new PowderName(i.Maker, i.Name) == powder)
                ?? _user.Entries("propellant").Where(e => new PowderName(e.Get("mname"), e.Get("pname")) == powder)
                    .Select(e => new DbItem(0, e.Get("mname"), e.Get("pname"), e.Get("lotid"), "", e)).FirstOrDefault();
            if (item is null)
            {
                await _dialogs.ShowInfoAsync(Strings.Format("Bnp1List_NoPropellant", powder.ToString()));
                return false;
            }
            if (!await DbPickerViewModel.ApplyAsync(_db, _dialogs, "propellant", item, Document, DbApply, () => { KeepLengths(); Take(); })) return false;
        }
        Bnp1Panel.Refresh();
        await TellNewLoadAsync();
        return true;
    }

    /// <summary>Compare with Gordon's Reloading Tool is on (set by the window for every tab): GRT's run beside BNP1's
    /// still reads Initial pressure and Bullet resistance, so they stay open.</summary>
    public bool CompareGrt { get => _compareGrt; set { _compareGrt = value; MuteBnp1Unused(); } }
    bool _compareGrt;

    /// <summary>The BNP1 model has its own shot-start pressure and bore friction (Bnp1Solver.Setup), so the
    /// load's Initial pressure and Bullet resistance do nothing there. Greyed, read-only, with the reason as their tip,
    /// while BNP1 runs alone; the values stay in the file for GRT mode. The panes then leave out every field BNP1
    /// does not read (the *ShownRows, GridRows.Bnp1Unused).</summary>
    void MuteBnp1Unused()
    {
        bool unused = Bnp1Mode && !CompareGrt;
        if (unused != _bnp1Alone)
        {
            _bnp1Alone = unused;
            OnPropertyChanged(nameof(PropellantShownRows));
            OnPropertyChanged(nameof(CompactShownRows));
            OnPropertyChanged(nameof(ProjectileShownRows));
        }
        foreach (var f in (FieldViewModel[])[Field("caliber", "ps"), Field("projectile", "gfriction")])
        {
            f.IsMuted = unused;
            f.UnavailableTip = unused ? Strings.Get("Field_Bnp1NotUsed") : null;
        }
        // With Compare on, GRT's powder constants show beside Kolbe's row; their tip says they are Gordon's
        // model's only (Kolbe's γ and n are in its own row)
        string? note = Bnp1Mode && CompareGrt ? Strings.Get("Field_GordonModelOnly") : null;
        foreach (var (section, name) in GridRows.Bnp1Unused) Field(section, name).ModelNote = note;
    }

    public IReadOnlyList<object> LeftRows { get; }
    public IReadOnlyList<object> ProjectileRows { get; }
    public IReadOnlyList<object> PropellantRows { get; }
    /// <summary>GRT's compact list (klist), shown while Panels has Compact (compact mode's default).</summary>
    public IReadOnlyList<object> CompactRows { get; }
    /// <summary>What the propellant and compact grids show: the rows above plus BNP1 mode's base and Ba row (hidden in GRT mode).
    /// While BNP1 runs alone (Compare off) the fields it does not read are left out (GridRows.Bnp1Unused);
    /// their values stay in the load. GRT mode and Compare show GRT's rows as they are.</summary>
    public IReadOnlyList<object> PropellantShownRows => _bnp1Alone ? _propellantBnp1 : _propellantAll;
    public IReadOnlyList<object> CompactShownRows => _bnp1Alone ? _compactBnp1 : _compactAll;
    /// <summary>What the projectile grid shows: <see cref="ProjectileRows"/>, less Initial pressure and Bullet resistance
    /// while BNP1 runs alone.</summary>
    public IReadOnlyList<object> ProjectileShownRows => _bnp1Alone ? _projectileBnp1 : ProjectileRows;
    readonly IReadOnlyList<object> _propellantAll, _compactAll, _propellantBnp1, _compactBnp1, _projectileBnp1;
    /// <summary>BNP1 mode is on and Compare off: the panes leave out what BNP1 does not read.</summary>
    bool _bnp1Alone;

    /// <summary>View ▸ Expert mode off (set by the window for every tab). GRT's compact list folds the loading ladder
    /// under powder mass, open; its expert list shows the ladder as plain rows.</summary>
    [ObservableProperty] bool _compact;

    /// <summary>The panels View ▸ Show property fields ▸ shows (set by the window for every tab).</summary>
    [ObservableProperty] Panels _panels = Panels.ExpertLayout;

    /// <summary>The pane splits of the current mode (set by the window for every tab).</summary>
    [ObservableProperty] PaneSplits _splits = PaneSplits.Default;

    partial void OnCompactChanged(bool value)
    {
        var mc = Field("propellant", "mc");
        if (!value) { mc.Unfold(); return; }
        mc.Fold(Field("propellant", "laddercnt"), Field("propellant", "laddermc"));
        mc.ToggleCommand.Execute(null);
    }
    /// <summary>The load's appendix tabs, shown after Results (spec: appendix tabs). Kept in step with the load by
    /// SyncTabs: a tab keeps its view model while it is there.</summary>
    public ObservableCollection<AppendixTabViewModel> AppendixTabs { get; }
    /// <summary>The selected result tab: 0 is Results, n is AppendixTabs[n - 1]. Starts on the tab GRT saved with focus.</summary>
    [ObservableProperty] int _selectedTab;
    public IAsyncRelayCommand<FieldGroupViewModel> PickCommand { get; }
    public IAsyncRelayCommand<FieldGroupViewModel> AddToDbCommand { get; }
    /// <summary>GRT's rifle on the caliber row: the Gun Database for this load.</summary>
    public IAsyncRelayCommand GunDbCommand { get; }

    /// <summary>GRT's ★ on the Powder mass (mc) row: Assist - Propellant Mass.</summary>
    public IAsyncRelayCommand PowderMassCommand { get; }

    Task PowderMassAsync()
    {
        return _dialogs.ShowPowderMassAsync(NewPowderMass());
    }

    internal PowderMassViewModel NewPowderMass() =>
        new(Field("propellant", "mc"), Document, ModelSettings, _ws.StateOf(Document)?.Outcome) { SettingsSource = () => ModelSettings };

    /// <summary>GRT's ★ on the Initial pressure row (caliber ps): Assist - Initial Pressure.</summary>
    public IAsyncRelayCommand InitialPressureCommand { get; }

    Task InitialPressureAsync() =>
        _dialogs.ShowInitialPressureAsync(new InitialPressureViewModel(Field("caliber", "ps"), Field("projectile", "gpressure"), Document));

    /// <summary>GRT's ★ on the Tail type row: Assist - Projectile tail.</summary>
    public IAsyncRelayCommand TailCommand { get; }

    Task TailAsync() => _dialogs.ShowTailAsync(new TailViewModel(
        Field("projectile", "gTailType"), Field("projectile", "gtailh"), Field("projectile", "gTailDiaA"), Field("projectile", "gTailDiaB")));

    /// <summary>GRT's ★ on the ladder gap row: Loading ladder steps, for uneven steps.</summary>
    public IAsyncRelayCommand LadderStepsCommand { get; }

    Task LadderStepsAsync() => _dialogs.ShowLadderStepsAsync(
        new LadderStepsViewModel(Document, Field("propellant", "mc"), Field("propellant", "laddermc")));

    /// <summary>GRT's kErr_laddermc on the powder mass row: the uniform or custom ladder.</summary>
    string? LadderCheck()
    {
        var xml = Document.Snapshot();
        var (_, p) = GrtLoad.Parse(xml);
        return LadderDriver.LadderError(p, GrtLoad.LadderSteps(xml)) ? Strings.Get("Err_laddermc") : null;
    }

    /// <summary>GMP's own warning on the Barrel ∅ (grooves) and Projectile ∅ rows when the two are more
    /// than 0.001" apart (a wrong caliber or projectile pick, or a typo). The value still writes; a shotshell is not checked.</summary>
    string? DiameterCheck() =>
        DiametersDiffer(Field("caliber", "Dz").BaseValue, Field("projectile", "Dbul").BaseValue)
        && !string.Equals(Document.Get("caliber", "shotshell"), "true", StringComparison.OrdinalIgnoreCase)
            ? Strings.Get("Field_DiameterMismatch") : null;

    /// <summary>True when both diameters (m) are given and differ by more than 0.001 in.</summary>
    internal static bool DiametersDiffer(double? grooves, double? projectile) =>
        grooves is > 0 && projectile is > 0 && Math.Abs(grooves.Value - projectile.Value) > DiameterTolerance;

    /// <summary>0.001 in in m, with room for rounding (a .308" bullet in a .309" barrel is within).</summary>
    const double DiameterTolerance = 0.0254e-3 + 1e-9;

    void RecheckDiameters()
    {
        Field("caliber", "Dz").Recheck();
        Field("projectile", "Dbul").Recheck();
    }

    /// <summary>With custom ladder steps saved the Step size row reads "Custom" (the dialog's word),
    /// not the first gap; its button opens Loading ladder steps. "Automatically" shows the gap as before.</summary>
    void ShowLadderMode() => Field("propellant", "laddermc").StandIn =
        GrtLoad.LadderSteps(Document.Snapshot()) is { Count: > 0 } ? Strings.Get("LadderSteps_Custom") : null;

    /// <summary>GRT's ★ on the Aeff row and Extras ▸ "Calculator for the eff. cross section (Barrel)" (Ctrl+Shift+3):
    /// Assist - eff. cross section.</summary>
    public IAsyncRelayCommand AeffCommand { get; }

    Task AeffAsync() => _dialogs.ShowAeffAsync(new AeffViewModel(Document, Field("caliber", "Aeff"), Field("caliber", "Dz")));

    /// <summary>Extras ▸ Optimal Barrel Time on this load at the selected ladder box's charge (the load's own for its
    /// box or with no run yet). The velocity is the leftmost Measurements tab's average for that charge when it has
    /// one, else the computed muzzle velocity. <paramref name="openCopy"/> opens the copy it writes.</summary>
    /// <param name="reloadOpen">Reads an open load back after Create copy replaced its file (the main window's, which
    /// also refreshes the tab); <see cref="GrtLoadFile.Reload"/> when null.</param>
    public ObtViewModel NewObt(ObtPrefs prefs, Func<string, Task>? openCopy = null, Action<LoadDocument>? reloadOpen = null)
    {
        // The charge in use is the selected ladder step's, else the load's; the leftmost Measurements tab's
        // average for it when that tab has one, else its computed muzzle velocity
        var (o, stepKg) = CurrentRun();
        var step = o?.Steps.FirstOrDefault(s => s.Index == _run);
        var kg = stepKg ?? o?.MainChargeKg ?? GrtLoad.Parse(Document.Snapshot()).Item2.mc;
        var r = _run == -1 ? o?.Main : step?.Result;
        var v = ObtTool.MeasuredVelocity(LoadAppendix.Read(Document), kg)
            ?? (r != null && ResultView.HasNumbers(r) && r.MuzzleVelocity > 0 ? r.MuzzleVelocity : null);
        return new(Document, _ws.Units, ModelSettings, stepKg, prefs, _dialogs, openCopy, v)
        {
            SettingsSource = () => ModelSettings, UnitsSource = () => _ws.Units, FindOpen = _ws.FindPath, ReloadOpen = reloadOpen,
            NewAutoFit = NewAutoFit, HalfNodesApplied = UseHalfNodes,
        };
    }

    /// <summary>OBT's "Include half-nodes" for the engine: every open load recomputes its optimal barrel time.</summary>
    void UseHalfNodes(bool on)
    {
        if (_ws.Settings.HalfNodes != on) _ws.UseSettings(_ws.Settings with { HalfNodes = on });
    }

    /// <summary>The engine settings this load computes with: the workspace's, with this tab's own model while
    /// "Model applies to: This tab only" is on. Results, charts and every window opened from the load use these.</summary>
    public Settings ModelSettings => _ws.SettingsOf(Document);

    /// <summary>OBT ▸ Auto Fit… on this load: always from the original powder (the database or
    /// user DB entry the load's powder came from, else the load's own), over the load's chrono strings. It fits Gordon's
    /// model, Kolbe's or both; Kolbe's starts from the original powder's Kolbe Ba (its default,
    /// else the seed). Use this powder: <see cref="AcceptFitAsync"/>.</summary>
    internal ObtAutoFitViewModel NewAutoFit(double chronoM, double g1, double g7)
    {
        var load = Document.Snapshot();
        var strings = ObtAutoFit.Strings(load, chronoM, g1, g7);
        var own = PowderModel.From(load);
        var row = ObtAutoFit.FindOriginal(own.Key, PowderSearch.Load(_db, _user), own.Text("lotid"));
        var original = row is null ? own : ObtAutoFit.Original(load, row.Get);
        var origin = row is null ? AutoFitOrigin.Load : row.User ? AutoFitOrigin.UserDb : AutoFitOrigin.Database;
        AutoFitKolbe? kolbe = null;
        if (Bnp1Store is { } store)
        {
            var originalLoad = row is null ? load : PowderSynthesis.WithPropellant(load, row.Get);
            kolbe = new(originalLoad, ct => store.Original(originalLoad, ct));
        }
        return new(load, original, origin, strings, () => ModelSettings, _ws.Units, AcceptFitAsync, kolbe);
    }

    /// <summary>Auto Fit's Use this powder, one undo step: Gordon's fit saved to the user DB under its dated name and
    /// put in the load; Kolbe's Ba saved as a User line of the original powder (so Kolbe's powders list shows it under
    /// that powder) and kept as the load's own Ba. False when nothing could be saved.</summary>
    internal async Task<bool> AcceptFitAsync(AutoFitAccept fit)
    {
        UserEntry? added = null;
        Bnp1Entry? line = null;
        try
        {
            if (fit.Gordons is { } m) added = _user.Add("propellant", PowderCalibrationSave.ToEntry(m, fit.GordonsName));
            if (fit.Kolbe is { } k && Bnp1Store is { } store)
                line = store.SetLine(fit.KolbePowder, k with { Name = store.FreeName(fit.KolbePowder, k.Name ?? "") });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
            if (added is null) return false;
        }
        using (Document.UndoStep())
        {
            if (added is not null) DbEntry.Apply("propellant", added.Get, Document);
            if (line is not null) Bnp1LoadBa.Set(Document, line);
        }
        var said = new List<string>();
        if (added is not null) said.Add(Strings.Format("UserDb_Added", added.Get(DbEntry.NameColumn("propellant"))));
        if (line is not null) said.Add(Strings.Format("AutoFit_KolbeAdded", line.Name ?? "", fit.KolbePowder.ToString()));
        if (said.Count > 0) await _dialogs.ShowInfoAsync(string.Join("\n\n", said));
        return added is not null || line is not null;
    }

    /// <summary>Extras ▸ Ballistic calculator on this load (the selected ladder box's charge when one is selected).</summary>
    public BallisticViewModel NewBallistic(BallisticPrefs prefs) => new(Document, _ws.Units, ModelSettings,
        CurrentRun().StepKg, prefs, _dialogs) { UnitsSource = () => _ws.Units, SaveTrued = SaveTruedBcAsync };

    /// <summary>The Ballistic calculator's Keep in load: the trued BC kept in the load beside its projectile (one undo step;
    /// the projectile's own BCs stay as they are) and, with <paramref name="addToUserDb"/>, a copy of the load's projectile
    /// with the trued BC added to the user's projectiles under a name that says it is trued. The load keeps its projectile.
    /// False when the load is locked.</summary>
    internal async Task<bool> SaveTruedBcAsync(TruedBc trued, bool addToUserDb)
    {
        if (!LoadTruedBc.Set(Document, trued))
        {
            await _dialogs.ShowErrorAsync(Strings.Get("GunDb_Locked"));
            return false;
        }
        if (!addToUserDb) return true;
        const string table = "projectile";
        try
        {
            string how = Strings.Get(trued.Method == LoadTruedBc.Drops ? "Ballistic_TruedFromDrops" : "Ballistic_TruedFromSpeeds");
            double before = Document.GetNumber(table, trued.G7 ? "g7bc" : "g1bc");
            var entry = LoadTruedBc.UserEntry(Document, trued, name => Strings.Format("BcTruing_EntryName", name),
                Strings.Format("BcTruing_EntryDescr", trued.Model, BcTruingViewModel.Bc(trued.Bc), how, trued.Date,
                    before > 0 ? BcTruingViewModel.Bc(before) : "-"));
            var added = _user.Add(table, entry, Taken(table, entry.Get(DbEntry.NameColumn(table))));
            await _dialogs.ShowInfoAsync(Strings.Format("UserDb_Added", added.Get(DbEntry.NameColumn(table))));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or UserEntryGoneException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
        }
        return true;
    }

    /// <summary>The compute of the load as it is now (null while an edit's compute is pending) and the selected
    /// ladder box's charge for that input (null for the load itself). While a compute is pending the charge comes from
    /// the load's ladder settings, the same charges the pending run will use, never the previous run's.</summary>
    (ComputeOutcome? Outcome, double? StepKg) CurrentRun()
    {
        if (_ws.CurrentStateOf(Document)?.Outcome is { } o)
            return (o, o.Steps.FirstOrDefault(s => s.Index == _run)?.ChargeKg);
        if (_run < 0) return (null, null);
        var load = Document.Snapshot();
        var custom = GrtLoad.LadderSteps(load);
        var charges = custom is null ? [] : LadderDriver.StepCharges(GrtLoad.Parse(load).Item2, custom);
        return (null, _run < charges.Count ? charges[_run] : null);
    }

    /// <summary>Extras ▸ Parametric powder search on this load, over the given powders.</summary>
    public PowderSynthesisViewModel NewPowderSynthesis(IReadOnlyList<PowderRow> rows, PowderSynthesisPrefs? prefs = null) =>
        new(Document, () => _ws.Units, ModelSettings, rows, _dialogs, prefs) { SettingsSource = () => ModelSettings, DbFilters = DbFilters };

    /// <summary>GRT's ★ on the Pt row: Propellant Temperature Coefficients.</summary>
    public IAsyncRelayCommand PtCommand { get; }

    Task PtAsync() => _dialogs.ShowPtAsync(NewPt());

    internal PtViewModel NewPt() => new(Field("propellant", "tcc"), Field("propellant", "tch"),
        Document, ModelSettings, _ws.StateOf(Document)?.Outcome) { SettingsSource = () => ModelSettings };

    /// <summary>The ★ on the Bulk density (Pcd) row: Pcd from cases weighed empty, with water and with powder.</summary>
    public IAsyncRelayCommand PcdCommand { get; }

    Task PcdAsync() => _dialogs.ShowPcdAsync(NewPcd());

    internal PcdViewModel NewPcd() => new(Field("propellant", "pcd"), Field("propellant", "mc"), Field("caliber", "casevol"));

    /// <summary>Load Data ▸ "Gas-Leakage Edit.." and the ★ on the "Gas-Leakage (gas losses)" row: GRT's GasLeakageWin,
    /// lengths in the barrel length's unit and areas in Aeff's.</summary>
    public IAsyncRelayCommand LeakageCommand { get; }

    Task LeakageAsync() => _dialogs.ShowLeakageAsync(new LeakageViewModel(Document,
        Field("gun", "xe").DisplayUnit!, Field("caliber", "Aeff").DisplayUnit!, _dialogs));

    FieldViewModel Field(string section, string name) =>
        Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == section && f.Def.Name == name);

    /// <summary>An input by "section/name", or null.</summary>
    FieldViewModel? FieldByKey(string key) =>
        key.Split('/') is [var section, var name]
            ? Groups.SelectMany(g => g.Fields).FirstOrDefault(f => f.Def.Section == section && f.Def.Name == name)
            : null;

    /// <summary>Right-click ▸ Rename.. on the round count or tuner setting: the name and the Results line, app-wide.</summary>
    async Task RenameUserFieldAsync(string name)
    {
        if (await _dialogs.RenameFieldAsync(name, UserFields.Get(name)) is { } setting) UserFields.Set(name, setting);
    }

    /// <summary>A rename (here or in another tab or window): the rows show the new names, Results the new lines.</summary>
    void OnUserFieldsChanged() => _post(() =>
    {
        if (_disposed) return;
        foreach (var name in UserFields.Keys) Field("gun", name).RefreshLabel();
        if (_ws.StateOf(Document)?.Outcome is { } o) Show(o);
    });
    internal bool DbAvailable => _db.Available;
    public string? DbReason => _db.Available ? null : Strings.Format("Db_Unavailable", _db.Reason ?? "");

    /// <summary>The tab's name, without a " *": unsaved changes show only by the red name, as in GRT.</summary>
    public string Header => Document.Caption;

    /// <summary>Unsaved changes: the tab's name shows in red, as in GRT.</summary>
    public bool Changed => Document.Changed;

    /// <summary>The red name's second cue, for a screen reader (the tab's name) and on hover (the
    /// name's tip); the tab itself shows no mark, as a tester asked.</summary>
    public string TabName => (Changed ? $"{Header} ({Strings.Get("Tab_Unsaved")})" : Header)
        + (ModelTag ? ", " + Strings.Get("Label_Bnp1Model") : "");

    /// <summary>The tab's header shows a small "Kolbe" tag whenever the tab runs Kolbe's model, whatever
    /// the other tabs run and whatever the Model panel's "Model applies to" says (XquiziT Arms).</summary>
    public bool ModelTag => Bnp1Mode;
    public string? TabTip => Changed ? Strings.Get("Tab_Unsaved") : null;

    [ObservableProperty] IReadOnlyList<SummaryRow> _summary = [];
    [ObservableProperty] IReadOnlyList<string> _messages = [];
    [ObservableProperty] IReadOnlyList<LadderRow> _ladderRows = [];
    [ObservableProperty] IReadOnlyList<ChartCurve> _curves = [];
    [ObservableProperty] IReadOnlyList<ChartMarker> _markers = [];
    [ObservableProperty] IReadOnlyList<ChartBand> _bands = [];
    [ObservableProperty] IReadOnlyList<ChartTrace> _traces = [];
    /// <summary>The chart's notice line (IChartSource.ChartNote): the BNP1 heat loss, null in GRT mode.</summary>
    [ObservableProperty] string? _chartNote;
    [ObservableProperty] string? _error;
    [ObservableProperty] bool _isComputing = true;

    /// <summary>The shown results are out of date: a compute of this load has run longer than <see cref="StaleDelay"/>
    /// and its result is not in yet (Oct 29 review). The Results dim while it is on; a quick compute never sets
    /// it, so they do not flicker. Its result, an error included, clears it at once.</summary>
    [ObservableProperty] bool _resultsStale;

    /// <summary>How long a compute runs before <see cref="ResultsStale"/> turns on (tests shorten or lengthen it).</summary>
    internal TimeSpan StaleDelay { get; set; } = TimeSpan.FromMilliseconds(150);
    int _staleWait;   // bumped by each compute start and each result: a wait that is no longer the latest does nothing
    [ObservableProperty] ChartAxis _axis = ChartAxis.Travel;

    public bool HasLadder => LadderRows.Count > 0;

    /// <summary>The ladder box shown, as GRT selects one: its results fill the summary, messages and markers and
    /// its curve is drawn on top. Kept across recomputes while the step exists; the load otherwise.</summary>
    [ObservableProperty] LadderRow? _selectedLadderRow;
    int _run;   // the selected box's LadderRow.Run: a step's index, -1 the load
    bool _applying;

    partial void OnSelectedLadderRowChanged(LadderRow? value)
    {
        if (_applying || value == null || value.Run == _run) return;   // null: the strip's items were replaced
        _run = value.Run;
        Document.CurveFocusIdx = _run + 1;
        RaiseTrace();   // each box has its own overlay; this also redraws (the rows stay: replacing them mid-click undoes the ListBox's pick)
        RaiseResultText();
    }

    /// <summary>A click on the chart: the next box to the right, after the last the first. GRT always goes
    /// to the next lower charge; a tester asked for the strip's own order.</summary>
    public void NextLadderRow()
    {
        if (LadderRows.Count == 0) return;
        var i = LadderRows.ToList().FindIndex(r => r.Run == _run);
        SelectedLadderRow = LadderRows[(i + 1) % LadderRows.Count];
    }

    /// <summary>GRT's ▤▲/▼ button: false shows the lowest charge first and the load last,
    /// true the reverse. GRT keeps it nowhere; ours is the main window's app-wide session pref.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LadderArrow))] bool _ladderDescending;

    public string LadderArrow => LadderDescending ? "▤ ▼" : "▤ ▲";

    // The same rows in the other order; the strip clears its pick when its items change, so pick the shown box again.
    partial void OnLadderDescendingChanged(bool value)
    {
        LadderRows = [.. LadderRows.Reverse()];
        Select(LadderRows.FirstOrDefault(r => r.Run == _run));
    }

    IReadOnlyList<LadderRow> Ordered(IReadOnlyList<LadderRow> rows) => LadderDescending ? [.. rows.Reverse()] : rows;

    /// <summary>The results diagram's overlaid pressure-trace file for the ladder box
    /// shown, null for none, and the curve picked in its strip: 0 the average, 1 all, k ≥ 2 curve k − 2. GRT keeps one
    /// per box (the load and each step). A group's trace is saved with the load as its overlayidx and shown again on
    /// open; a temporary file (Browse, gallery) is not saved, as in GRT. Setting it picks Avg (GRT's strip reads All,
    /// Avg and starts on All; GMP puts Avg first and starts there).</summary>
    public Grt.Core.Import.TraceFile? Trace
    {
        get => _overlays.TryGetValue(_run, out var o) ? o.File : null;
        set
        {
            if (value == null) _overlays.Remove(_run);
            else _overlays[_run] = (value, 0, null);
            StoreOverlays(picked: true);
            RaiseTrace();
        }
    }
    readonly Dictionary<int, (Grt.Core.Import.TraceFile File, int Focus, string? Group)> _overlays = [];   // Group: the Key of a group's trace (LoadAppendix.Traces)
    Dictionary<int, double> _overlaySteps = [];   // the last outcome's step charges (kg) by index
    readonly HashSet<int> _restored = [];   // steps given their saved overlay on open, not matched to a charge yet

    /// <summary>The group overlays GRT saved (overlayidx) on their boxes, curve Avg. A box
    /// named by two groups keeps the first.</summary>
    void RestoreOverlays()
    {
        var boxes = LoadAppendix.OverlayIndexes(Document);
        if (boxes.All(b => b < 0)) return;   // reading the traces costs: most loads have none overlaid
        var groups = LoadAppendix.Traces(Document);
        for (var i = 0; i < groups.Count && i < boxes.Count; i++)
            if (boxes[i] >= 0 && _overlays.TryAdd(boxes[i] - 1, (groups[i].Trace, 0, groups[i].Key)) && boxes[i] > 0)
                _restored.Add(boxes[i] - 1);
    }

    /// <summary>Writes each group's box into the load as GRT's overlayidx, saved with the load. GRT keeps one box
    /// per trace; one shown on several boxes saves the lowest. <paramref name="picked"/> (the user's menu pick or
    /// Remove) marks the load modified when that changes the file, as GRT does, so closing asks to save it.</summary>
    void StoreOverlays(bool picked = false)
    {
        var groups = LoadAppendix.Traces(Document);
        if (groups.Count == 0) return;
        LoadAppendix.SetOverlayIndexes(Document, groups.Select(g =>
        {
            var key = g.Key;
            return _overlays.Where(o => o.Value.Group == key).Select(o => o.Key + 1).DefaultIfEmpty(-1).Min();
        }).ToList(), picked);
        if (picked) RefreshHeader();
    }

    /// <summary>A new ladder drops the overlays of steps that are gone or whose charge changed, so no box shows the
    /// trace of another charge (review5 T1). The load's own box keeps its overlay, and a step given its saved overlay
    /// on open is kept by the first ladder when that has the step. True when one was dropped (the load is told).</summary>
    bool DropStaleOverlays(ComputeOutcome o)
    {
        var steps = o.Steps.ToDictionary(s => s.Index, s => s.ChargeKg);
        var stale = _overlays.Keys.Where(run => run != -1 && !(_restored.Contains(run) && steps.ContainsKey(run)) &&
            (!steps.TryGetValue(run, out var kg) || !_overlaySteps.TryGetValue(run, out var was) || was != kg)).ToList();
        _overlaySteps = steps;
        _restored.Clear();
        foreach (var run in stale) _overlays.Remove(run);
        if (stale.Count > 0) StoreOverlays();
        return stale.Count > 0;
    }

    void RaiseTrace()
    {
        OnPropertyChanged(nameof(Trace));
        OnPropertyChanged(nameof(HasTrace));
        OnPropertyChanged(nameof(HasAnyTrace));
        OnPropertyChanged(nameof(TraceChoices));
        OnPropertyChanged(nameof(TraceFocus));
        Redraw();
    }

    /// <summary>Draws the shown outcome again without rebuilding the ladder strip (that would undo a box's pick).</summary>
    void Redraw()
    {
        if (_ws.StateOf(Document)?.Outcome is { } o) Show(o);
    }

    public bool HasTrace => Trace != null;

    /// <summary>True when any box (the load or a step) has an overlay: Remove all trace files is enabled.</summary>
    public bool HasAnyTrace => _overlays.Count > 0;

    /// <summary>Results menu ▸ Remove all trace files: clears the overlay of every box.</summary>
    public void RemoveAllTraces()
    {
        _overlays.Clear();
        StoreOverlays(picked: true);
        RaiseTrace();
    }

    /// <summary>The strip's boxes: Avg, All (Avg first), then each curve's number.</summary>
    public IReadOnlyList<string> TraceChoices => Trace is not { } t ? [] :
        [Strings.Get("Trace_Avg"), Strings.Get("Trace_All"), .. t.Curves.Select((_, i) => (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))];

    public int TraceFocus
    {
        get => _overlays.TryGetValue(_run, out var o) ? o.Focus : 0;
        set
        {
            if (!_overlays.TryGetValue(_run, out var o) || value == o.Focus || value < 0 || value > o.File.Curves.Count + 1) return;
            _overlays[_run] = o with { Focus = value };
            OnPropertyChanged();
            Redraw();
        }
    }

    /// <summary>GRT's "Automatically": the trace of the group whose charge reads the same as the box's (the load's
    /// box and, in a ladder, each step's) at the charge's display decimals; a later group with the same charge wins. A box with no
    /// match keeps what it has. True when some box got one.</summary>
    public bool OverlayAutomatically(IReadOnlyList<(string Tab, double MassKg, Grt.Core.Import.TraceFile Trace, string Key)> groups)
    {
        var u = _ws.Units;
        var byCharge = new Dictionary<string, (Grt.Core.Import.TraceFile Trace, string Key)>();
        foreach (var g in groups) byCharge[ResultView.Charge(g.MassKg, u)] = (g.Trace, g.Key);
        var o = _ws.StateOf(Document)?.Outcome;
        IEnumerable<(int Run, double Kg)> load = Field("propellant", "mc").BaseValue is { } mc ? [(-1, mc)] : [];
        var boxes = o is { Steps.Count: > 0 } ? load.Concat(o.Steps.Select(s => (s.Index, s.ChargeKg))) : load;
        var any = false;
        foreach (var (run, kg) in boxes)
            if (byCharge.TryGetValue(ResultView.Charge(kg, u), out var t))
            {
                _overlays[run] = (t.Trace, _overlays.TryGetValue(run, out var had) && run != -1 && had.Focus <= t.Trace.Curves.Count + 1 ? had.Focus : 0, t.Key);
                if (run != -1) _overlaySteps[run] = kg;   // matched to this charge (an outcome not shown yet keeps it)
                any = true;
            }
        StoreOverlays(picked: true);
        RaiseTrace();
        return any;
    }

    /// <summary>Results menu ▸ Overlay GRTrace/PressureTrace II file ▸: Automatically (when
    /// the load has appendix tabs), then each measurement group that holds a trace, "tab: file", ticked when it is the
    /// shown box's overlay. A null item is a separator.</summary>
    public IReadOnlyList<TraceMenuItem?> OverlayMenu()
    {
        var groups = LoadAppendix.Traces(Document);
        var shown = _overlays.TryGetValue(_run, out var o) ? o.Group : null;
        var items = new List<TraceMenuItem?>
        {
            new(Strings.Get("Results_TraceAuto"), false, AppendixTabs.Count > 0, () => { OverlayAutomatically(groups); return Task.CompletedTask; }),
        };
        if (groups.Count > 0) items.Add(null);
        foreach (var g in groups)
        {
            var key = g.Key;
            items.Add(new($"{g.Tab}: {g.Trace.Name}", key == shown, true, () =>
            {
                _overlays[_run] = (g.Trace, 0, key);
                StoreOverlays(picked: true);
                RaiseTrace();
                return Task.CompletedTask;
            }));
        }
        return items;
    }

    /// <summary>… (temporary) ▸: Browse.., then the gallery's .ptc / .grtrace files, read again on each pick and kept
    /// by nothing but the overlay. A bad file shows GRT's message and leaves the overlay as it was.</summary>
    public IReadOnlyList<TraceMenuItem?> TemporaryOverlayMenu()
    {
        var items = new List<TraceMenuItem?> { new(Strings.Get("Results_TraceBrowse"), false, true, BrowseTraceAsync) };
        var files = LoadAppendix.Read(Document).OfType<GalleryTab>().SelectMany(t => t.Items)
            .Where(i => i.Name.EndsWith(".ptc", StringComparison.OrdinalIgnoreCase) || i.Name.EndsWith(".grtrace", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (files.Count > 0) items.Add(null);
        foreach (var f in files)
            items.Add(new(f.Name, false, true, () => OverlayFileAsync(f.Name, () => Grt.Core.Import.TraceFile.Read(BoundedFile.Decode(f.Data), f.Name))));
        return items;
    }

    async Task BrowseTraceAsync()
    {
        var picked = await _dialogs.OpenImportFilesAsync(Strings.Get("FileType_Trace"), ImportFileKind.Trace);
        if (picked is [var path, ..]) await OverlayFileAsync(path, () => Grt.Core.Import.TraceFile.Load(path));
    }

    async Task OverlayFileAsync(string name, Func<Grt.Core.Import.TraceFile> read)
    {
        Grt.Core.Import.TraceFile file;
        try
        {
            file = read();
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_OpenFailed", name, e.Message));
            return;
        }
        Trace = file;
    }

    /// <summary>The menu's Hermite filter and rise-time calibration (the main window's, for every tab).</summary>
    [ObservableProperty] bool _traceHermite;
    [ObservableProperty] bool _traceCalibrate;

    partial void OnTraceHermiteChanged(bool value) => Redraw();
    partial void OnTraceCalibrateChanged(bool value) => Redraw();

    /// <summary>The summary split into its columns, left to right. The columns stay and take the new rows, so the
    /// lists update in place.</summary>
    public IReadOnlyList<SummaryColumn> SummaryColumns => _summaryColumns;
    readonly ObservableCollection<SummaryColumn> _summaryColumns = [];

    /// <summary>Peak pressure and muzzle velocity of the shown run, big above the lists (<see cref="ResultView.Headline"/>).</summary>
    [ObservableProperty] IReadOnlyList<SummaryRow> _headline = [];

    /// <summary>GRT's "Lists of the result values" (ViewResultsValueConfig): one name per line, a blank line starts
    /// the next column; blank is GRT's default. Set for every tab by the main window.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HeadlineInPicture))] string? _resultsLists;

    /// <summary>An exported picture shows the big line too when the lists leave out its values (the default lists do).</summary>
    public bool HeadlineInPicture => !ResultValueLists.HasHeadlineValues(ResultsLists);

    /// <summary>GRT's "Title &amp; Summary" (ViewResultsTitleSummaryConfig): the results heading in GRT's markup;
    /// blank keeps the built-in heading. Set for every tab by the main window.</summary>
    [ObservableProperty] string? _resultsSummary;

    partial void OnResultsSummaryChanged(string? value) => RaiseResultText();

    partial void OnResultsListsChanged(string? value)
    {
        if (_ws.StateOf(Document)?.Outcome is { } o) Show(o);
    }

    public bool HasMessages => Messages.Count > 0;
    partial void OnMessagesChanged(IReadOnlyList<string> value) => OnPropertyChanged(nameof(HasMessages));

    /// <summary>The shown run's peak pressure against the maximum: the warning's picture (GRT's): the hazard
    /// diamond over it, the orange triangle near it, else the plain warning sign.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverMax), nameof(IsNearMax), nameof(IsOtherWarning))]
    PressureLevel _pressureLevel;

    public bool IsOverMax => PressureLevel == PressureLevel.OverMax;
    public bool IsNearMax => PressureLevel == PressureLevel.NearMax;
    public bool IsOtherWarning => PressureLevel == PressureLevel.Ok;
    partial void OnSummaryChanged(IReadOnlyList<SummaryRow> value)
    {
        var columns = value.GroupBy(r => r.Column).OrderBy(g => g.Key).Select(g => g.ToList()).ToList();
        // one update at a time: with an inline post (tests, GMP Web) the constructor's ApplyState can meet a compute's
        lock (_summaryColumns)
        {
            for (int i = 0; i < columns.Count; i++)
                if (i == _summaryColumns.Count) _summaryColumns.Add(new SummaryColumn(columns[i]));
                else if (!_summaryColumns[i].Rows.SequenceEqual(columns[i])) _summaryColumns[i].Rows = columns[i];
            while (_summaryColumns.Count > columns.Count) _summaryColumns.RemoveAt(_summaryColumns.Count - 1);
        }
    }

    /// <summary>GRT's Results heading: the caliber, then "Projectile: …, Propellant: … (lot), charge" with
    /// " (Loading ladder)" when a ladder runs, and "L3/CL: …, L6/OAL: …" in the document's units. The charge is
    /// the selected ladder box's.</summary>
    /// <summary>Which model made the shown results, "" for GRT: BNP1 numbers must never pass for GRT's.</summary>
    public string ModelLabel => ResultView.ModelText(
        (Outcome is { } o ? o.Steps.FirstOrDefault(s => s.Index == _run)?.Result ?? o.Main : null)?.ModelLabel ?? "");
    public bool HasModelLabel => ModelLabel.Length > 0;
    public string ResultTitle => Document.Get("caliber", "CaliberName") ?? "";
    public string ResultProjectile => Name("projectile", "ProjectileName") is { Length: > 0 } n ? n
        : Join(Name("projectile", "mname"), Name("projectile", "pname"));

    public IReadOnlyList<ResultPart> ResultLine1
    {
        get
        {
            var o = _ws.StateOf(Document)?.Outcome;
            var step = o?.Steps.FirstOrDefault(s => s.Index == _run);
            var lot = Name("propellant", "lotid") is { Length: > 0 } l ? $" ({l})" : "";
            var charge = (step?.ChargeKg ?? Field("propellant", "mc").BaseValue) is { } kg
                ? ResultView.Charge(kg, ResultView.LoadChargeUnit(_ws.Units)) : Shown("propellant", "mc");
            return
            [
                new(Strings.Get("Result_Projectile"), ResultProjectile, ", "),
                new(Strings.Get("Result_Propellant"), Join(Name("propellant", "mname"), Name("propellant", "pname")) + lot + ", " + charge,
                    o is { Steps.Count: > 0 } ? Strings.Get("Result_LadderNote") : ""),
            ];
        }
    }

    public IReadOnlyList<ResultPart> ResultLine2 =>
    [
        new(Strings.Get("Result_CaseLength"), Shown("caliber", "caselen"), ", "),
        new(Strings.Get("Result_Oal"), Shown("caliber", "oal"), ", "),
        new(Strings.Get("Result_SeatingDepth"), Shown("projectile", "gdepth"), ", "),
        new(Strings.Get("Result_ProjectileLength"), Shown("projectile", "glen"), ", "),
        new(Strings.Get("Result_CaseVolume"), Shown("caliber", "casevol")),
    ];

    string Name(string section, string name) => (Document.Get(section, name) ?? "").Trim();
    static string Join(params string[] parts) => string.Join(" ", parts.Where(p => p.Length > 0));
    string Shown(string section, string name)
    {
        var f = Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == section && f.Def.Name == name);
        return $"{f.ShownValue} {f.UnitLabel}".Trim();   // the value in use, not text the box refused
    }

    void RaiseResultText()
    {
        OnPropertyChanged(nameof(ResultTitle));
        OnPropertyChanged(nameof(ModelLabel));
        OnPropertyChanged(nameof(HasModelLabel));
        OnPropertyChanged(nameof(ResultProjectile));
        OnPropertyChanged(nameof(ResultLine1));
        OnPropertyChanged(nameof(ResultLine2));
        OnPropertyChanged(nameof(SummaryHeading));
        OnPropertyChanged(nameof(HasSummaryHeading));
    }

    /// <summary>The configured results heading (<see cref="ResultsSummary"/>) with GRT's words and the report
    /// placeholders filled in for the selected curve; empty when none is set, and the built-in heading shows.</summary>
    public IReadOnlyList<SummaryLine> SummaryHeading
    {
        get
        {
            if (string.IsNullOrWhiteSpace(ResultsSummary)) return [];
            var values = new ReportValues(Document, Outcome, Units);
            return SummaryMarkup.Parse(GrtWords(ResultsSummary), t => PragmaExpander.Expand(t, values.Get));
        }
    }

    public bool HasSummaryHeading => SummaryHeading.Count > 0;

    // GRT's {kText…} words in its default heading; any other stays as typed.
    static readonly Dictionary<string, string> Words = new()
    {
        ["kTextGeschoss"] = "Result_Projectile",
        ["kTextTreibladung"] = "Result_Propellant",
        ["kTextSetztiefe"] = "Result_SeatingDepth",
        ["kTextGeschosslaenge"] = "Result_ProjectileLength",
        ["kTextHuelsenvolumen"] = "Result_CaseVolume",
    };

    static readonly System.Text.RegularExpressions.Regex Word = new(@"\{(kText\w+)\}");

    static string GrtWords(string text) =>
        Word.Replace(text, m => Words.TryGetValue(m.Groups[1].Value, out var key) ? Strings.Get(key) : m.Value);
    public string XLabel => ChartSeries.XLabel(_ws.Units, Axis);
    public string PressureLabel => ChartSeries.PressureLabel(_ws.Units);
    public string VelocityLabel => ChartSeries.VelocityLabel(_ws.Units);
    public string EnergyLabel => ChartSeries.EnergyLabel(_ws.Units);

    public UnitSet Units => _ws.Units;

    /// <summary>What this load's windows ask the user through (the report window uses it too).</summary>
    public IDialogs Dialogs => _dialogs;

    /// <summary>The latest compute result of this load, null before the first one.</summary>
    public ComputeOutcome? Outcome => _ws.StateOf(Document)?.Outcome;

    /// <summary>The View menu's ticks: on only while every unit is that system's.</summary>
    public bool IsMetric => _ws.Units.Is(UnitSet.Metric);
    public bool IsDefaultUnits => _ws.Units.Is(UnitSet.Default);
    public bool IsImperial
    {
        get => _ws.Units.Is(UnitSet.Imperial);
        set => _ws.SetUnits(value ? UnitSet.Imperial : UnitSet.Metric);
    }

    /// <summary>The toolbar's units button: Metric <-> Imperial in one click, masses too. Default (metric lengths and
    /// pressures, grain masses) goes to Imperial, and a mixed set (a changed result unit) to Metric; Default itself
    /// is picked in the View menu, whose radios follow because they read the same units. It was a three-step cycle
    /// with Default between Imperial and Metric, so from Imperial the masses changed only on the second
    /// click.</summary>
    [RelayCommand]
    void CycleUnits() => _ws.SetUnits(IsImperial ? UnitSet.Metric : IsMetric || IsDefaultUnits ? UnitSet.Imperial : UnitSet.Metric);

    /// <summary>The units button's tip, naming the set in use.</summary>
    public string UnitsTip => Strings.Format("Units_Tip", Strings.Plain(
        IsDefaultUnits ? "Units_Default" : IsMetric ? "Units_Metric" : IsImperial ? "Units_Imperial" : "Units_Mixed"));

    /// <summary>The results panel's Change Units ▸: the next unit for one result quantity, global and saved.</summary>
    [RelayCommand]
    void ChangeResultUnit(Quantity q) => _ws.SetUnits(_ws.Units.CycleResult(q));

    partial void OnAxisChanged(ChartAxis value) => ApplyState();
    partial void OnLadderRowsChanged(IReadOnlyList<LadderRow> value) => OnPropertyChanged(nameof(HasLadder));

    public string PathText => Document.Path ?? Document.CopyPath ?? Strings.Get("Path_NotSaved");
    public string PathTip => Document.Path is { } p ? p + "\n" + Strings.Get("Path_ShowInFolder") : PathText;

    public void RefreshHeader()
    {
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(Changed));
        OnPropertyChanged(nameof(TabName));
        OnPropertyChanged(nameof(TabTip));
        OnPropertyChanged(nameof(PathText));
        OnPropertyChanged(nameof(PathTip));
    }

    void OnComputed(LoadDocument d)
    {
        if (d != Document) return;
        _post(() =>
        {
            if (_disposed) return;
            _staleWait++;
            ResultsStale = false;
            // the load keeps its own seed, written with its next save, and the powder's saved Ba (yours or fitted), so
            // it gives the same results on another computer
            if (Bnp1Mode && Bnp1Store is { } store)
            {
                if (store.KeepBaIn(Document)) Bnp1Panel.Refresh();
                store.KeepSeedIn(Document);
            }
            ApplyState();
        });
    }

    // A compute of this load began: the results dim if it is still running after StaleDelay.
    void OnComputeStarted(LoadDocument d)
    {
        if (d != Document) return;
        _post(() =>
        {
            if (_disposed) return;
            Bnp1Panel.ShowSettings();   // the heat loss or the covolume may have changed
            var wait = ++_staleWait;
            _ = Task.Delay(StaleDelay).ContinueWith(_ => _post(() =>
            {
                if (!_disposed && wait == _staleWait) ResultsStale = true;
            }), TaskScheduler.Default);
        });
    }

    // The values the ladder check reads ("" = the whole load or a section): only these rerun it, a whole-load parse.
    static readonly HashSet<string> LadderInputs =
        new(["", "mc", "laddermc", "laddercnt", "laddersteps"], StringComparer.OrdinalIgnoreCase);

    // The values the diameter check reads.
    static readonly HashSet<string> DiameterInputs = new(["", "Dz", "Dbul", "shotshell"], StringComparer.OrdinalIgnoreCase);

    /// <summary>The info line's reminder of the inputs still to measure (Measured), or null when none are left.</summary>
    public string? MeasureNote => UnverifiedNote(Document);

    /// <summary>"Not verified yet: " and the fields of <paramref name="doc"/>; null when every one is verified.</summary>
    internal static string? UnverifiedNote(LoadDocument doc) => Measured.Unconfirmed(doc) is { Count: > 0 } left
        ? Strings.Format("Field_Measure_Note", string.Join(", ", left.Select(f => Strings.Get($"Field_{f.Section}_{f.Name}"))))
        : null;

    void OnDataChanged(LoadDocument d, string name)
    {
        if (d != Document) return;
        _post(() =>
        {
            if (_disposed) return;
            IsComputing = true;
            // name "" is the whole load (undo/redo) or a section (caliberfile): every field re-reads it. An invalid
            // field never writes, so a refresh is an outside edit: it clears the outline.
            foreach (var f in Groups.SelectMany(g => g.Fields))
                if (name.Length == 0 || string.Equals(f.Def.Name, Measured.Owner(name), StringComparison.OrdinalIgnoreCase)) f.Refresh();
            if (name.Length == 0) SyncTabs();
            OnPropertyChanged(nameof(MeasureNote));
            if (LadderInputs.Contains(name)) { Field("propellant", "mc").Recheck(); ShowLadderMode(); }
            if (DiameterInputs.Contains(name)) RecheckDiameters();
            RefreshHeader();
            // the results heading waits for the compute (ApplyState): it describes the numbers shown, not the inputs
        });
    }

    AppendixTabViewModel NewTab(AppendixTab t)
    {
        var vm = AppendixTabViewModel.For(t, Document, () => _ws.Units, _dialogs, _clipboard, _shotGroups, _ws.SetUnits, () => ModelSettings,
            () => !_disposed);
        if (vm is GalleryTabViewModel g) g.ShotGroupAdded = Show;
        return vm;
    }

    /// <summary>Selects the tab with hidden ID <paramref name="id"/> (a tab just added).</summary>
    void Show(long id)
    {
        if (_disposed) return;
        SyncTabs();
        SelectedTab = AppendixTabs.ToList().FindIndex(t => t.Id == id) + 1;
    }

    // After an appendix change or undo / redo: every tab still there keeps its view model (and view state) and follows
    // its tab; a new tab gets one; a gone tab's view model is disposed. The selection stays on its tab, or moves to the
    // nearest kept tab to its left (Results when none).
    void SyncTabs()
    {
        var tabs = LoadAppendix.Read(Document);
        var old = AppendixTabs.ToList();
        var selected = SelectedTab > 0 && SelectedTab <= old.Count ? old[SelectedTab - 1] : null;
        var ids = tabs.Select(t => t.Id).ToHashSet();
        for (var i = AppendixTabs.Count - 1; i >= 0; i--)
        {
            if (ids.Contains(AppendixTabs[i].Id)) continue;
            var gone = AppendixTabs[i];
            AppendixTabs.RemoveAt(i);
            (gone as IDisposable)?.Dispose();
        }
        for (var i = 0; i < tabs.Count; i++)
        {
            var at = -1;
            for (var j = i; j < AppendixTabs.Count && at < 0; j++)
                if (AppendixTabs[j].Id == tabs[i].Id) at = j;
            if (at < 0)
            {
                AppendixTabs.Insert(i, NewTab(tabs[i]));
                continue;
            }
            if (at != i) AppendixTabs.Move(at, i);
            AppendixTabs[i].Update(tabs[i]);
        }
        var keep = selected == null ? null : old.Take(old.IndexOf(selected) + 1).LastOrDefault(AppendixTabs.Contains);
        var select = keep == null ? 0 : AppendixTabs.IndexOf(keep) + 1;
        if (SelectedTab == select) OnPropertyChanged(nameof(SelectedTab));   // the view re-selects after its moves
        else SelectedTab = select;
    }

    /// <summary>GRT's "Add Note": an empty note titled "Note", last, selected.</summary>
    [RelayCommand] void AddNoteTab() => AddTab(NoteEdit.NewTab());

    /// <summary>GRT's "Add Report (replaces default report)": a report-template note holding the report:default-full page
    /// (UI language, English when missing, the user's edited copy first; empty when there is none), last, selected.
    /// Each pick adds another, as in GRT.</summary>
    [RelayCommand]
    void AddReportTab()
    {
        if (Document.Locked) return;
        AddTab(NoteEdit.NewReportTab((_pages ??= ReportPages.Default()).Read("report:default-full") ?? ""));
    }

    /// <summary>GRT's "Add Pictures/Files": an empty gallery titled "Pictures", last, selected.</summary>
    [RelayCommand] void AddPicturesTab() => AddTab(GalleryEdit.NewTab());

    /// <summary>GRT's "Add measurement results (universal)": an empty Measurement tab, last, selected.</summary>
    [RelayCommand] void AddMeasurementTab() => AddTab(MeasurementEdit.NewTab());

    /// <summary>GRT's "Add shot group (calculator)..": an empty Shot group tab ("Shot group", one group), last, selected.</summary>
    [RelayCommand]
    void AddShotGroupTab()
    {
        if (Document.Locked) return;
        AddTab(ShotGroupFile.Element(new ShotGroupSheet(Strings.Get("Sg_NewSheet"))
        {
            HasFocus = false,
            Groups = [new ShotGroup(Strings.Format("Sg_GroupName", 1))],
        }, 0));
    }

    [RelayCommand] Task AddCaldwellTab() => AddImportTabAsync(ImportDevice.Caldwell);
    [RelayCommand] Task AddLabradarFileTab() => AddImportTabAsync(ImportDevice.LabradarFile);
    [RelayCommand] Task AddLabradarFolderTab() => AddImportTabAsync(ImportDevice.LabradarFolder);
    [RelayCommand] Task AddMagnetoSpeedTab() => AddImportTabAsync(ImportDevice.MagnetoSpeed);
    [RelayCommand] Task AddProChronoTab() => AddImportTabAsync(ImportDevice.ProChrono);
    [RelayCommand] Task AddGarminXeroTab() => AddImportTabAsync(ImportDevice.GarminXero);
    [RelayCommand] Task AddFxConnectTab() => AddImportTabAsync(ImportDevice.FxConnect);
    [RelayCommand] Task AddAthlonTab() => AddImportTabAsync(ImportDevice.Athlon);
    [RelayCommand] Task AddShotMarkerTab() => AddImportTabAsync(ImportDevice.ShotMarker);
    [RelayCommand] Task AddGRTraceTab() => AddImportTabAsync(ImportDevice.GRTrace);
    [RelayCommand] Task AddPressureTraceTab() => AddImportTabAsync(ImportDevice.PressureTrace);

    /// <summary>A device's "Open a file from the gallery ▸" pick: that gallery file read as the device's
    /// export, into a new Measurement tab, as the device's Browse… does with a file on disk.</summary>
    [RelayCommand]
    Task AddImportFromGallery(GalleryImport? pick) => pick == null ? Task.CompletedTask : AddImportTabAsync(pick.Device, pick.Item);

    /// <summary>The files of the load's gallery tabs a device's import reads, by extension (as its Browse… dialog's
    /// filter): .csv for most, .csv/.xls/.xlsx for Garmin Xero, .xlsx for Athlon, .csv/.tar for ShotMarker, .ptc and .grtrace for the traces.</summary>
    public IReadOnlyList<GalleryItem> GalleryImportFiles(ImportDevice device) => GalleryImportFiles(device, GalleryFiles());

    // the load's gallery files that are not pictures, read once per menu
    List<GalleryItem> GalleryFiles() => GalleryFiles(Document);

    internal static List<GalleryItem> GalleryFiles(LoadDocument doc) =>
        [.. LoadAppendix.Read(doc).OfType<GalleryTab>().SelectMany(g => g.Items).Where(i => !i.IsPicture)];

    internal static List<GalleryItem> GalleryImportFiles(ImportDevice device, IEnumerable<GalleryItem> files)
    {
        string[] ext = device switch
        {
            ImportDevice.GarminXero => [".csv", ".xls", ".xlsx"],
            ImportDevice.Athlon => [".xlsx"],
            ImportDevice.ShotMarker => [".csv", ".tar"],
            ImportDevice.PressureTrace => [".ptc"],
            ImportDevice.GRTrace => [".grtrace"],
            _ => [".csv"],
        };
        return [.. files.Where(i => ext.Contains(Path.GetExtension(i.Name), StringComparer.OrdinalIgnoreCase))];
    }

    /// <summary>GRT's "+" device imports: the tab's Import dialogs and reading, then a new Measurement tab holding the
    /// charges, last, selected, as one undo step. Cancel adds no tab (GRT leaves an empty one); a read with nothing in it
    /// still adds the tab, as in GRT, and the problems follow in one message.</summary>
    async Task AddImportTabAsync(ImportDevice device, GalleryItem? fromGallery = null)
    {
        if (Document.Locked) return;
        if (device == ImportDevice.ShotMarker)
        {
            var (added, smProblems) = await ShotMarkerTabs.ImportAsync(_dialogs, Document, fromGallery);
            if (_disposed) return;
            if (added.Count > 0) Show(added[0]);
            if (smProblems.Count > 0) await _dialogs.ShowErrorAsync(string.Join("\n", smProblems));
            return;
        }
        if (await MeasurementTabViewModel.ReadImportAsync(_dialogs, Document, device, fromGallery) is not var (charges, problems)) return;
        if (_disposed || !AddTab(MeasurementEdit.AppendCharges(MeasurementEdit.NewTab(), charges))) return;
        if (problems.Count > 0) await _dialogs.ShowErrorAsync(string.Join("\n", problems));
    }

    /// <summary>Appends the tab as one undo step and selects it; false when the load is locked.</summary>
    bool AddTab(XElement tab)
    {
        if (Document.Locked) return false;
        long id;
        try
        {
            id = Document.AddAppendixTab(tab);
        }
        catch (InvalidOperationException) when (Document.Locked)
        {
            return false;
        }
        Show(id);
        return true;
    }

    /// <summary>× and right-click ▸ Close: asks "Close Tab?"; Yes takes the tab out as one undo step.</summary>
    [RelayCommand]
    async Task CloseTab(AppendixTabViewModel? tab)
    {
        if (tab == null || Document.Locked || !AppendixTabs.Contains(tab)) return;
        if (!await _dialogs.AskCloseTabAsync(tab.Title)) return;
        // the load can change while the dialog is open (an undo, a lock): the tab is found again by its ID
        if (_disposed || Document.Locked || LoadAppendix.Read(Document).FirstOrDefault(t => t.Id == tab.Id) is not { } now) return;
        try
        {
            Document.RemoveAppendixTab(now.Position);
        }
        catch (InvalidOperationException) when (Document.Locked)
        {
            return;
        }
        SyncTabs();
    }

    /// <summary>A tab dragged along the row takes the place of <paramref name="taken"/>, as one undo step; the selection
    /// stays on its tab. A locked load, or a drop on itself, changes nothing.</summary>
    public void MoveAppendixTab(AppendixTabViewModel tab, AppendixTabViewModel taken)
    {
        int from = AppendixTabs.IndexOf(tab), to = AppendixTabs.IndexOf(taken);
        if (Document.Locked || from < 0 || to < 0 || from == to) return;
        try
        {
            Document.MoveAppendixTab(from, to);
        }
        catch (InvalidOperationException) when (Document.Locked)
        {
            return;
        }
        SyncTabs();
    }

    /// <summary>GRT's "+" menu in its order, plus our Garmin Xero, FX and Athlon imports after ProChrono; null is a separator. A locked load has
    /// every item off. Each device import that reads files is a submenu, as the Shot group's picture
    /// menu: Browse… (the file dialog) and Open a file from the gallery ▸ (the load's gallery files it reads; off when
    /// there are none). LabRadar Folder picks a folder, so it stays one item.</summary>
    public IReadOnlyList<TabMenuItem?> AddMenuItems()
    {
        var on = !Document.Locked;
        var gallery = GalleryFiles();
        TabMenuItem Item(string key, ICommand command) => new(Strings.Get(key), command, on);
        TabMenuItem Import(string key, ImportDevice device, ICommand browse)
        {
            var files = GalleryImportFiles(device, gallery);
            return new(Strings.Get(key), null, on)
            {
                Children =
                [
                    new(Strings.Get("Results_TraceBrowse"), browse, on),
                    new(Strings.Get("Import_FromGallery"), null, on && files.Count > 0)
                    {
                        Children = [.. files.Select(f => new TabMenuItem(f.Name, AddImportFromGalleryCommand, on) { Parameter = new GalleryImport(device, f) })],
                    },
                ],
            };
        }
        return
        [
            Item("Tab_AddNote", AddNoteTabCommand), Item("Tab_AddReport", AddReportTabCommand), Item("Tab_AddPictures", AddPicturesTabCommand), null,
            Item("Tab_AddShotGroup", AddShotGroupTabCommand), null,
            Item("Tab_AddMeasurement", AddMeasurementTabCommand),
            Import("Tab_AddCaldwell", ImportDevice.Caldwell, AddCaldwellTabCommand),
            Import("Tab_AddLabradarFile", ImportDevice.LabradarFile, AddLabradarFileTabCommand),
            Item("Tab_AddLabradarFolder", AddLabradarFolderTabCommand),
            Import("Tab_AddMagnetoSpeed", ImportDevice.MagnetoSpeed, AddMagnetoSpeedTabCommand),
            Import("Tab_AddProChrono", ImportDevice.ProChrono, AddProChronoTabCommand),
            // ours, after GRT's own devices: the Import menu's wording
            Import("Import_GarminXero", ImportDevice.GarminXero, AddGarminXeroTabCommand),
            Import("Import_FxConnect", ImportDevice.FxConnect, AddFxConnectTabCommand),
            Import("Import_Athlon", ImportDevice.Athlon, AddAthlonTabCommand),
            Import("Import_ShotMarker", ImportDevice.ShotMarker, AddShotMarkerTabCommand), null,
            Import("Tab_AddGRTrace", ImportDevice.GRTrace, AddGRTraceTabCommand),
            Import("Tab_AddPressureTrace", ImportDevice.PressureTrace, AddPressureTraceTabCommand),
        ];
    }

    void OnUnitChanged(LoadDocument d)
    {
        if (d != Document) return;
        _post(() =>
        {
            if (_disposed) return;
            foreach (var f in Groups.SelectMany(g => g.Fields)) f.Refresh(keepRefused: true);   // a refused entry stays shown
            foreach (var r in InfoRows()) r.Update();
            foreach (var m in AppendixTabs.OfType<MeasurementTabViewModel>()) m.Refresh();
            OnPropertyChanged(nameof(Units));
            OnPropertyChanged(nameof(IsMetric));
            OnPropertyChanged(nameof(IsImperial));
            OnPropertyChanged(nameof(IsDefaultUnits));
            OnPropertyChanged(nameof(UnitsTip));
            OnPropertyChanged(nameof(XLabel));
            OnPropertyChanged(nameof(PressureLabel));
            OnPropertyChanged(nameof(VelocityLabel));
            OnPropertyChanged(nameof(EnergyLabel));
            ApplyState();
            RaiseResultText();
        });
    }

    void ApplyState()
    {
        OnPropertyChanged(nameof(XLabel));
        var state = _ws.StateOf(Document);
        if (state == null) return;
        IsComputing = false;
        Error = state.Error == null ? null : Strings.Format("Compute_Failed", state.Error);
        // with the numbers it describes: an edit's inputs, the summary's result.* values, a model switch's label
        RaiseResultText();
        if (state.Outcome is not { } o)
        {
            Summary = [];
            Headline = [];
            Messages = [];
            PressureLevel = PressureLevel.Ok;
            LadderRows = [];
            Select(null);
            Markers = [];
            Bands = [];
            Traces = [];
            Curves = [];
            return;
        }
        var dropped = DropStaleOverlays(o);   // first: whoever reads the new ladder finds only its charges' overlays
        LadderRows = Ordered(ResultView.Ladder(o, _ws.Units));
        if (_run != -1 && !o.Steps.Any(s => s.Index == _run))
        {
            _run = -1;
            Document.CurveFocusIdx = 0;   // the step is gone: the document shows the load too (view state, no change mark)
            foreach (var n in (string[])[nameof(Trace), nameof(HasTrace), nameof(HasAnyTrace), nameof(TraceChoices), nameof(TraceFocus)])
                OnPropertyChanged(n);   // the load's overlay shows now (Show below draws it)
        }
        else if (dropped)
            foreach (var n in (string[])[nameof(Trace), nameof(HasTrace), nameof(HasAnyTrace), nameof(TraceChoices), nameof(TraceFocus)])
                OnPropertyChanged(n);
        Select(LadderRows.FirstOrDefault(r => r.Run == _run));
        Show(o);
    }

    /// <summary>The selected run's results: the summary, messages, markers and curves.</summary>
    void Show(ComputeOutcome o)
    {
        var u = _ws.Units;
        var step = o.Steps.FirstOrDefault(s => s.Index == _run);
        var shown = step?.Result ?? o.Main;
        var summary = ResultView.Summary(shown, u, ResultsLists);
        if (summary.Count > 0 && UserFields.Rows(Document, FieldByKey) is { Count: > 0 } own)   // next to Recoil and Spin
        {
            var last = summary.Max(r => r.Column);
            summary = [.. summary, .. own.Select(r => r with { Column = last })];
        }
        if ((step == null ? o.Compare : step.Compare) is { } grt)   // GRT's column for the run shown, load or ladder step
            summary = [.. summary, .. ResultView.CompareRows(grt, u, summary.Count == 0 ? 0 : summary.Max(r => r.Column) + 1)];
        Summary = summary;
        // the same lines again keep their boxes: a new list rebuilds them all
        var headline = ResultView.Headline(shown, u);
        if (!headline.SequenceEqual(Headline)) Headline = headline;
        var messages = ResultView.Messages(shown, o.MaxAllowedPressure);
        if (o.Note != null) messages = [.. messages, o.Note];
        if (o.Ahead is { } ahead && ResultView.HasNumbers(shown))   // the rifle runs well ahead of the model
            messages = [.. messages, ResultView.SpeedAheadText(ahead, u)];
        if (!messages.SequenceEqual(Messages)) Messages = messages;
        PressureLevel = ResultView.Level(shown, o.MaxAllowedPressure);
        Markers = ChartSeries.Markers(shown, u, Axis);
        Bands = ResultView.HasNumbers(shown) ? ChartSeries.Bands(o.MaxAllowedPressure, u) : [];
        Traces = ResultView.HasNumbers(shown) ? ChartSeries.Traces(Trace, TraceFocus, shown, u, Axis, TraceCalibrate, TraceHermite) : [];
        ChartNote =ResultView.HasNumbers(o.Main) ? ChartSeries.HeatLossNote(ModelSettings) : null;
        Curves = ResultView.HasNumbers(o.Main) ? ChartSeries.Build(o, u, Axis, _run) : [];
    }

    void Select(LadderRow? row)
    {
        _applying = true;
        try { SelectedLadderRow = row; }
        finally { _applying = false; }
    }

    /// <summary>The database picker; the caliber one offers the Cartridge Designer.</summary>
    internal DbPickerViewModel NewPicker(string table) =>
        DbPickerViewModel.Create(_db, _user, table, _dialogs, () => _ws.Units, edit: DbEditSource?.Invoke(), setUnits: _ws.SetUnits,
            kolbe: table == "propellant" ? new KolbeCurve(() => Bnp1Mode, () => Bnp1Store, Bnp1Panel, post: _post, compare: () => CompareGrt) : null,
            filterPrefs: DbFilters);

    /// <summary>The app's Edit database switch, read when a picker opens (the window sets it after making its
    /// tabs), so the load's pickers edit Gordon's side too.</summary>
    public Func<DbEditMode?>? DbEditSource { get; init; }

    /// <summary>The apply warnings' kept answers (the main window's, saved in the session).</summary>
    public DbApplyPrefs DbApply { get; init; } = new();

    /// <summary>The database filters kept for the run (the main window's); null: every picker starts at All.</summary>
    public DbFilterPrefs? DbFilters { get; init; }

    /// <summary>Extras ▸ Cartridge Designer on this tab: its caliber in Tab mode (one designer per tab).</summary>
    public void OpenCartridgeDesigner() =>
        _dialogs.ShowCartridgeDesigner(this, () => CartridgeDesignerViewModel.ForLoad(this, _dialogs, () => _ws.Units, _user, _db, _ws.SetUnits));

    /// <summary>A name field clicked. When the load's entry is not in either database exactly, GRT's OpenFind asks
    /// first: Add to DB opens the editor and, once saved, the load takes the entry's
    /// maker, name and lot, so it can be renamed; Show similar opens the list searched on the name; Show all opens
    /// the whole list as on a new load; Cancel opens the whole list too, as Gordon's database window stays
    /// open after its Cancel, so another entry can be picked without saving this one. A blank name or an exact match opens the list at once;
    /// a projectile or propellant matches only with its values too (see <see cref="Holds"/>).</summary>
    async Task PickAsync(FieldGroupViewModel? group)
    {
        if (group?.Def.DbTable is not { } table) return;
        try
        {
            var entry = DbEntry.EntryFromLoad(table, Document);
            var name = entry.Get(DbEntry.NameColumn(table));
            var taken = Taken(table, name);
            if (name.Trim().Length > 0 && !Holds(table, name, DbEntry.Key(table, entry), taken) && RenamedSaami(table, name) == null)
            {
                switch (await _dialogs.AskNoMatchAsync(name))
                {
                    case DuplicateChoice.Cancel:
                    case DuplicateChoice.ShowAll: await PickAsync(group, "", all: true); return;
                    case DuplicateChoice.ShowSimilar: await PickAsync(group, name); return;
                }
                if (await SaveEntryAsync(table, entry, taken) is { } added)
                    DbEntry.Apply(table, added.Get, Document, c => c is "mname" or "lotid" || c == DbEntry.NameColumn(table));
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
            return;
        }
        await PickAsync(group, "");
    }

    /// <summary>A database holds the load's entry: one with its maker + name + lot and, for a projectile or
    /// propellant, its values too (his N550 with another Qex opened on GRT's N550 of the same date).
    /// A caliber's load lengths and case capacity are routinely the user's own, so its name is enough.</summary>
    bool Holds(string table, string name, string key, HashSet<string> taken) =>
        taken.Contains(key) && (table == "caliber" || WithKey(table, name, key).Any(e => DbEntry.SameValues(table, Document, e)));

    /// <summary>A load made with a "… (SAAMI)" caliber before the list's names lost it: the name of
    /// the SAAMI caliber listed without it, else null.</summary>
    string? RenamedSaami(string table, string name) =>
        table == "caliber" && DbEntry.WithoutSaami("SAAMI", name) is { } bare && DbEntry.RowKey(table, "SAAMI", bare, "") is var key
        && (_user.Entries(table).Any(e => DbEntry.RowKey(table, e) == key)
            || _db.Search(table, bare, int.MaxValue).Any(i => DbEntry.RowKey(table, i.Maker, i.Name, i.LotId) == key)) ? bare : null;

    /// <summary>The user's and GRT's entries with this maker + name + lot.</summary>
    IEnumerable<UserEntry> WithKey(string table, string name, string key) =>
        _user.Entries(table).Where(e => DbEntry.Key(table, e) == key)
            .Concat(_db.Search(table, name, int.MaxValue)
                .Where(i => DbEntry.Key(table, i.Maker, i.Name, i.LotId) == key)
                .Select(i => _db.Entry(table, i.Id)));

    /// <summary>The keys (maker + name + lot) of the user's entries and of GRT's entries found by the name.</summary>
    HashSet<string> Taken(string table, string name) =>
        _user.Entries(table).Select(e => DbEntry.Key(table, e))
            .Concat(_db.Search(table, name, int.MaxValue).Select(i => DbEntry.Key(table, i.Maker, i.Name, i.LotId)))
            .ToHashSet();

    /// <summary>Opens the entry in the editor so it can be renamed, then saves it as a user entry. Null when canceled.
    /// Renamed onto a GRT entry's maker + name + lot, it is saved as "… Copy1" like any other taken name.</summary>
    async Task<UserEntry?> SaveEntryAsync(string table, UserEntry entry, HashSet<string> taken)
    {
        using var editor = new EntryEditorViewModel(table, entry, () => _ws.Units, Strings.Plain("Cmd_AddToDb"), _db, _dialogs);
        if (!await _dialogs.EditEntryAsync(editor)) return null;
        var result = editor.Result();
        taken.UnionWith(Taken(table, result.Get(DbEntry.NameColumn(table))));
        var added = _user.Add(table, result, taken);
        await _dialogs.ShowInfoAsync(Strings.Format("UserDb_Added", added.Get(DbEntry.NameColumn(table))));
        return added;
    }

    async Task PickAsync(FieldGroupViewModel? group, string search, bool all = false)
    {
        if (group?.Def.DbTable is not { } table) return;
        var picker = NewPicker(table);
        if (table == "projectile" && !all) picker.DiameterFilter = Math.Max(0, Document.GetNumber("projectile", "Dbul"));
        if (all) { }   // Show all: nothing filtered or picked, as on a new empty load
        else if (search.Length > 0) picker.SearchSimilar(search);
        else
        {
            var load = DbEntry.FromLoad(table, Document).ToDictionary(c => c.Column, c => c.Value);
            string Get(string column) => load.GetValueOrDefault(column) ?? "";
            if (table == "caliber")
            {
                // the CIP and the SAAMI cartridge can have one name: the list opens on the load's own
                var name = Get(DbEntry.NameColumn(table));
                var org = (Document.GetVar("caliberfile", "standard") ?? "").Trim();
                picker.SelectCurrent("", name, "", i => org.Equals(i.Maker.Trim(), StringComparison.OrdinalIgnoreCase));
                if (!picker.OpensAtMatch && RenamedSaami(table, name) is { } bare)
                    picker.SelectCurrent("", bare, "", i => i.Maker.Trim().Equals("SAAMI", StringComparison.OrdinalIgnoreCase));
            }
            else picker.SelectCurrent(Get("mname"), Get(DbEntry.NameColumn(table)), Get("lotid"),
                i => DbEntry.SameValues(table, Document, i.User ?? _db.Entry(table, i.Id)));
        }
        var item = await _dialogs.PickAsync(picker);
        if (item == null) return;
        // the pick and the seating depth it moves are one Undo (opened by ApplyAsync after its questions)
        if (await DbPickerViewModel.ApplyAsync(_db, _dialogs, table, item, Document, DbApply, KeepLengths)) await TellNewLoadAsync();
    }

    /// <summary>GRT's link between the cartridge lengths: seating depth = projectile length + case
    /// length − OAL. Skipped while a length it needs is missing or the result would not be a depth.</summary>
    void SeatFromOal()
    {
        _depthBeforeComparator = null;
        Link(Field("projectile", "gdepth"), Field("caliber", "oal"));
        CbtoFromSeating();
    }

    /// <summary>A bullet or case length changed (typed or picked): with both comparator lengths CBTO leads, so the
    /// seating depth and OAL are worked out from it again (user); otherwise the OAL is kept.</summary>
    void KeepLengths()
    {
        if (ComparatorSet()) SeatFromComparator();
        else SeatFromOal();
    }

    /// <summary>An OAL typed in. With both comparator lengths CBTO leads (user): nothing else moves, an OAL
    /// that matches CBTO − BBTO + projectile length is verified (green), one that doesn't is left unverified (red) and
    /// its tip shows the worked-out length. Otherwise the seating depth (and CBTO) follow the OAL as before.</summary>
    void OalTyped()
    {
        if (!ComparatorSet()) { SeatFromOal(); return; }
        var oal = Field("caliber", "oal");
        if (MatchesComparator()) oal.ConfirmMeasureCommand.Execute(null);
        else oal.MarkUnverified();
        oal.NotifyTip();
    }

    bool ComparatorSet() => Field("projectile", "cbto").BaseValue > 0 && Field("projectile", "bbto").BaseValue > 0;

    /// <summary>The OAL CBTO and BBTO give: CBTO − BBTO + projectile length; null without all three.</summary>
    double? ComparatorOal()
    {
        double cbto = Field("projectile", "cbto").BaseValue ?? 0, bbto = Field("projectile", "bbto").BaseValue ?? 0,
            glen = Field("projectile", "glen").BaseValue ?? 0, value = cbto - bbto + glen;
        return cbto > 0 && bbto > 0 && glen > 0 && value > 0 ? value : null;
    }

    /// <summary>The OAL shows the worked-out length (to the decimals it shows).</summary>
    bool MatchesComparator()
    {
        var oal = Field("caliber", "oal");
        return ComparatorOal() is { } v && oal.BaseValue is { } now && oal.ShowBase(v) == oal.ShowBase(now);
    }

    /// <summary>An OAL GMP worked out from CBTO, BBTO and projectile length is verified (green): the user
    /// measured those three (user).</summary>
    void VerifyWorkedOutOal()
    {
        var oal = Field("caliber", "oal");
        if (MatchesComparator() && !oal.IsMeasureVerified) oal.ConfirmMeasureCommand.Execute(null);
        oal.NotifyTip();
    }

    /// <summary>The OAL's tip line with both comparator lengths: worked out from them, or (another value) the length they give.</summary>
    string? OalNote()
    {
        if (ComparatorOal() is not { } v) return null;
        return MatchesComparator() ? Strings.Get("Field_Oal_WorkedOut")
            : Strings.Format("Field_Oal_Mismatch", Field("caliber", "oal").ShowBase(v) + " " + Field("caliber", "oal").UnitLabel);
    }

    /// <summary>The same link the other way: OAL = projectile length + case length − seating depth.</summary>
    void OalFromSeating()
    {
        _depthBeforeComparator = null;
        Link(Field("caliber", "oal"), Field("projectile", "gdepth"));
        CbtoFromSeating();
        VerifyWorkedOutOal();
    }

    /// <summary>The seating depth before CBTO + BBTO first moved it, so a 0 in either puts it back.
    /// Forgotten once the depth moves another way (OAL, seating depth, bullet or case length, a pick, Undo, Redo, Reload).</summary>
    double? _depthBeforeComparator;

    /// <summary>A tester's comparator link: CBTO − BBTO is the case head to the bullet's base, so seating depth =
    /// case length − CBTO + BBTO, and OAL follows. Only when both are entered; a 0 (or blank) in either puts back
    /// the seating depth and OAL from before they moved it.</summary>
    void SeatFromComparator()
    {
        var gdepth = Field("projectile", "gdepth");
        double caselen = Field("caliber", "caselen").BaseValue ?? 0, cbto = Field("projectile", "cbto").BaseValue ?? 0,
            bbto = Field("projectile", "bbto").BaseValue ?? 0, depth = caselen - cbto + bbto;
        if (cbto <= 0 || bbto <= 0)
        {
            if (_depthBeforeComparator is not { } before) return;
            _depthBeforeComparator = null;
            gdepth.SetBase(before);
        }
        else
        {
            if (caselen <= 0 || depth <= 0) return;
            _depthBeforeComparator ??= gdepth.BaseValue;
            gdepth.SetBase(depth);
        }
        Link(Field("caliber", "oal"), gdepth);
        VerifyWorkedOutOal();
    }

    /// <summary>Keeps the comparator lengths true when the seating depth moves another way (OAL, seating depth,
    /// bullet or case length, a pick): CBTO = case length − seating depth + BBTO; BBTO is the bullet's own.</summary>
    void CbtoFromSeating()
    {
        double caselen = Field("caliber", "caselen").BaseValue ?? 0, depth = Field("projectile", "gdepth").BaseValue ?? 0,
            cbto = Field("projectile", "cbto").BaseValue ?? 0, bbto = Field("projectile", "bbto").BaseValue ?? 0,
            value = caselen - depth + bbto;
        if (caselen > 0 && depth > 0 && cbto > 0 && bbto > 0 && value > 0) Field("projectile", "cbto").SetBase(value);
    }

    void Link(FieldViewModel target, FieldViewModel from)
    {
        double glen = Field("projectile", "glen").BaseValue ?? 0, caselen = Field("caliber", "caselen").BaseValue ?? 0,
            known = from.BaseValue ?? 0, value = glen + caselen - known;
        if (glen > 0 && caselen > 0 && known > 0 && value > 0) target.SetBase(value);
    }

    /// <summary>GRT's "Add to DB": the load's caliber, projectile or propellant becomes a user entry. When maker +
    /// name + lot is already in either database, GRT's choice: add it as "... Copy1", show the similar entries, or cancel.
    /// Then, as GRT does, the entry opens in the editor so it can be renamed before it is saved; once saved, the load
    /// takes its maker, name and lot.</summary>
    async Task AddToDbAsync(FieldGroupViewModel? group)
    {
        if (group?.Def.DbTable is not { } table) return;
        try
        {
            var entry = DbEntry.EntryFromLoad(table, Document);
            var name = entry.Get(DbEntry.NameColumn(table));
            var taken = Taken(table, name);
            if (taken.Contains(DbEntry.Key(table, entry)))
            {
                switch (await _dialogs.AskDuplicateAsync(name))
                {
                    case DuplicateChoice.Cancel: return;
                    case DuplicateChoice.ShowSimilar: await PickAsync(group, name); return;
                }
            }
            if (await SaveEntryAsync(table, entry, taken) is { } added)   // the load takes the saved name, as on a pick (review6 F2)
                DbEntry.Apply(table, added.Get, Document, c => c is "mname" or "lotid" || c == DbEntry.NameColumn(table));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
        }
    }

    /// <summary>GRT's "Apply value to DB?" after the UBCS chart's OK: when the database's
    /// entry for the load's projectile (maker + name + lot; the user's own first, else GRT's) has no or another UBCS code,
    /// Yes saves the code there too, No only in the load, Back (false) returns to the chart. The same code, or a projectile
    /// without a name (nothing to look up or save), goes into the load without the question. GRT's own entries can't be
    /// changed, so Yes on one of them saves the load's projectile as the user's "… Copy1" (as Add to DB does) and the load
    /// takes that name.</summary>
    async Task<bool> UbcsToDbAsync(string code)
    {
        const string table = "projectile";
        var entry = DbEntry.EntryFromLoad(table, Document);
        var name = entry.Get(DbEntry.NameColumn(table));
        if (name.Trim().Length == 0) return true;
        try
        {
            var key = DbEntry.Key(table, entry);
            var own = _user.Entries(table).FirstOrDefault(e => DbEntry.Key(table, e) == key);
            var held = own ?? WithKey(table, name, key).FirstOrDefault();
            if (held != null && string.Equals(held.Get("gUBCS").Trim(), code, StringComparison.OrdinalIgnoreCase)) return true;
            switch (await _dialogs.AskUbcsToDbAsync())
            {
                case UbcsDbChoice.Back: return false;
                case UbcsDbChoice.No: return true;
            }
            if (own != null)
            {
                _user.Update(table, own, own.With("gUBCS", code));
                return true;
            }
            var added = _user.Add(table, entry.With("gUBCS", code), Taken(table, name));
            DbEntry.Apply(table, added.Get, Document, c => c is "mname" or "lotid" || c == DbEntry.NameColumn(table));
            await _dialogs.ShowInfoAsync(Strings.Format("UserDb_Added", added.Get(DbEntry.NameColumn(table))));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or UserEntryGoneException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
        }
        return true;
    }

    /// <summary>Opens the Gun Database with the load's gun selected. When none matches, GRT first offers to add it:
    /// Add to DB opens the gun editor ([Import..]) so it can be renamed, and OK saves it, puts it on the load (as the
    /// other Add to DBs do) and selects it. Select from DB
    /// (only when guns are saved) opens it to pick one; Cancel, here or in the editor, opens nothing.</summary>
    async Task GunDbAsync()
    {
        var gunDb = new GunDbViewModel(Document, _db, _user, _dialogs, () => _ws.Units) { DbFilters = DbFilters };
        if (!gunDb.SelectMatch() && gunDb.UserError == null)
        {
            var gunName = Document.Get("gun", "GunName");
            // Worded as the caliber, projectile and propellant question (GRT's kAlertNoExactMatchAddToDb).
            // A saved gun of the load's name with other values says what differs and offers to update it: adding
            // the load's gun can't take a name that is in use.
            var sameName = gunDb.SameName;
            var message = sameName != null
                ? Strings.Format("GunDb_SameNameOtherValues", sameName.Name, string.Join(", ", gunDb.SameNameDifferences()))
                : string.IsNullOrWhiteSpace(gunName) ? Strings.Get("GunDb_NoMatchUnnamed") : Strings.Format("Db_NoMatch", gunName);
            var choice = await _dialogs.AskGunNoMatchAsync(message, gunDb.Rows.Count > 0, sameName?.Settings != null);
            if (choice == GunNoMatchChoice.Cancel) return;
            if (choice is GunNoMatchChoice.AddToDb or GunNoMatchChoice.Update)
            {
                if (choice == GunNoMatchChoice.Update) await gunDb.UpdateFromLoadAsync();
                else await gunDb.ImportFromLoadAsync();
                if (gunDb.Selected == null && gunDb.UserError == null) return;   // the editor was cancelled
                // The load takes the saved gun (its name, and any edits), so the next open matches it.
                if (gunDb.Selected != null) await gunDb.ApplyAsync();
            }
            else if (sameName != null) gunDb.Selected = sameName;   // Choose from database: starts at the gun of that name
        }
        await _dialogs.ShowGunDbAsync(gunDb);
        await TellNewLoadAsync();   // a gun brings its cartridge
    }

    /// <summary>The load's tab was closed.</summary>
    public bool IsClosed => _disposed;

    // The document's ValueChanged handlers, named so Dispose takes them off again (a document
    // that outlives its tab must not keep this view model).
    readonly FieldViewModel _jump;
    void OnWholeLoadForComparator(LoadDocument _, string section, string __) { if (section == "") _depthBeforeComparator = null; }
    void OnValueChangedForJump(LoadDocument d, string _, string __) => _post(() => { if (!_disposed) UpdateJump(_jump, d); });
    void OnWholeLoadForOverlays(LoadDocument _, string section, string __)
    {
        if (section == "") _post(() => { if (!_disposed) StoreOverlays(); });
    }

    public void Dispose()
    {
        _disposed = true;
        UserFields.Changed -= OnUserFieldsChanged;
        Document.ValueChanged -= OnWholeLoadForComparator;
        Document.ValueChanged -= OnValueChangedForJump;
        Document.ValueChanged -= OnWholeLoadForOverlays;
        foreach (var r in InfoRows().Distinct()) r.Detach();
        Bnp1Panel.Detach();
        _ws.Computed -= OnComputed;
        _ws.ComputeStarted -= OnComputeStarted;
        _ws.DataChanged -= OnDataChanged;
        _ws.UnitChanged -= OnUnitChanged;
        foreach (var t in AppendixTabs.OfType<IDisposable>()) t.Dispose();
    }
}

/// <summary>One "+" menu entry: a command (with its parameter), or a submenu of <see cref="Children"/> (null: a separator).</summary>
public sealed record TabMenuItem(string Header, ICommand? Command, bool IsEnabled)
{
    public object? Parameter { get; init; }
    public IReadOnlyList<TabMenuItem?>? Children { get; init; }
}

/// <summary>A "+" menu device import of one gallery file.</summary>
public sealed record GalleryImport(ImportDevice Device, GalleryItem Item);
