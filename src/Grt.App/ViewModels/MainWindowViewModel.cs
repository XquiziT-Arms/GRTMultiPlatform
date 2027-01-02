// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using Grt.PluginHost;
using Host = Grt.PluginHost.PluginHost;

namespace Grt.App.ViewModels;

/// <summary>An entry of File → "Last opened..": the file name, the full path as its tooltip.</summary>
public sealed record RecentFile(string Path)
{
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>The menu text: the name, with its folder when another entry has the same name; '_' kept literal
    /// (a menu header's '_' marks the access key).</summary>
    public string Label { get; init; } = MenuText(System.IO.Path.GetFileName(Path));

    internal static string MenuText(string text) => text.Replace("_", "__", StringComparison.Ordinal);
}

/// <summary>Tabs mirror the Workspace: a document that comes on top gets a tab (from the toolbar or a
/// plugin's Load_File, on any thread), a closed one loses it. All tab changes go through <c>post</c>.</summary>
public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    readonly Workspace _ws;
    readonly Task<ReloadingDb> _dbTask;

    /// <summary>GRT's database. The app opens it off the UI thread while it starts (App.Compose), so the first use
    /// waits for it; by then the start-up has already waited (StartUpAsync).</summary>
    ReloadingDb Db => _dbTask.GetAwaiter().GetResult();
    readonly UserDb _user;
    readonly IDialogs _dialogs;

    public IDialogs Dialogs => _dialogs;
    readonly Action<Action> _post;
    readonly Host? _host;
    /// <summary>The Measurement tabs' Cut / Copy / Paste store, one for every open load.</summary>
    readonly MeasurementClipboard _clipboard = new();

    /// <summary><paramref name="group"/>: the main windows this one joins; only the first takes the documents already open.</summary>
    public MainWindowViewModel(Workspace ws, ReloadingDb db, UserDb user, IDialogs dialogs, Action<Action> post, Host? host = null,
        MainWindows? group = null) : this(ws, Task.FromResult(db), user, dialogs, post, host, group) { }

    /// <summary>With the database still being opened (App.Compose).</summary>
    public MainWindowViewModel(Workspace ws, Task<ReloadingDb> db, UserDb user, IDialogs dialogs, Action<Action> post, Host? host = null,
        MainWindows? group = null)
    {
        Shell = new AppShell(new ShellHost(this));
        Shell.PropertyChanging += OnShellChanging;
        Shell.PropertyChanged += OnShellChanged;
        _ws = ws;
        _dbTask = db;
        _user = user;
        _dialogs = dialogs;
        _post = post;
        _host = host;
        RefreshPlugins();
        _ws.Switched += OnSwitched;
        _ws.Closed += OnClosed;
        _ws.DataChanged += OnDataChanged;
        Group = group;
        group?.Register(this);
        InitWindows();
        if (group is { All.Count: > 1 }) return;
        foreach (var d in _ws.Documents) AddTab(d);
        Selected = Tabs.FirstOrDefault(t => t.Document == _ws.OnTop);
    }

    /// <summary>The Loads folder shipped beside the program, where Open and Save start for a load never saved.</summary>
    public string? LoadsFolder { get; init; }

    public ObservableCollection<DocumentViewModel> Tabs { get; } = new();
    /// <summary>Set by the window: commits a field edit that is still pending (fields commit on LostFocus).
    /// Runs before every save and close confirmation, so keyboard shortcuts and quitting see the typed value.</summary>
    public Action? CommitPendingEdit { get; set; }

    public ObservableCollection<PluginItem> PluginItems { get; } = new();

    /// <summary>The plugins' toolbar items, as GRT puts them on its toolbar.</summary>
    public ObservableCollection<PluginButton> PluginButtons { get; } = new();

    /// <summary>Rebuilds the Plugins menu (menu items) and the plugin toolbar buttons (toolbar items) from the
    /// host, as GRT splits them; call after <c>host.Start</c> has read the manifests.</summary>
    public void RefreshPlugins()
    {
        PluginItems.Clear();
        PluginButtons.Clear();
        if (_host == null) return;
        foreach (var p in _host.Plugins.Where(p => p.Enabled))
        {
            foreach (var i in p.MenuItems) PluginItems.Add(i);
            foreach (var i in p.ToolbarItems) PluginButtons.Add(PluginButton.For(p, i));
        }
    }

    [ObservableProperty] DocumentViewModel? _selected;

    /// <summary>The window-free side of this window: the View menu's session values, how they reach the
    /// tabs and the engine, and how the session keeps them. GMP Web hosts the same class.</summary>
    public AppShell Shell { get; }

    /// <summary>The shell's open loads are this window's tabs, its engine settings the workspace's.</summary>
    sealed class ShellHost(MainWindowViewModel vm) : IAppShellHost
    {
        public void ForEachTab(Action<DocumentViewModel> apply)
        {
            foreach (var t in vm.Tabs) apply(t);
        }

        public Settings Settings => vm._ws.Settings;

        public void UseSettings(Settings settings) => vm._ws.UseSettings(settings);

        public DocumentViewModel? CurrentTab => vm.Selected;

        public ModelChoice? ModelOf(DocumentViewModel tab) => vm._ws.ModelOf(tab.Document);

        public void SetModel(DocumentViewModel tab, ModelChoice? model) => vm._ws.SetModel(tab.Document, model);
    }

    /// <summary>The shell's changes are this view model's (the window binds here): same names, same order.</summary>
    void OnShellChanging(object? sender, System.ComponentModel.PropertyChangingEventArgs e) => OnPropertyChanging(e);

    void OnShellChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppShell.MonoIcons)) IconSet.Mono = Shell.MonoIcons;
        OnPropertyChanged(e);
        if (e.PropertyName == nameof(AppShell.DrawingActive))
        {
            OnPropertyChanged(nameof(DrawingKind));
            OnPropertyChanged(nameof(ZoomDrawingKind));
            OnPropertyChanged(nameof(DrawingTip));
        }
        if (e.PropertyName == nameof(AppShell.Bnp1Model))
        {
            OnPropertyChanged(nameof(GordonsModel));
            OnPropertyChanged(nameof(ModelButtonText));
            OnPropertyChanged(nameof(ModelTip));
        }
        if (e.PropertyName == nameof(AppShell.ModelPerTab)) OnPropertyChanged(nameof(ModelAllTabs));
    }

    /// <summary>The Model panel's "Model applies to": false = All load tabs, true = This tab only; the
    /// same in every window.</summary>
    public bool ModelPerTab { get => Shell.ModelPerTab; set => Shell.ModelPerTab = value; }

    /// <summary>"Model applies to: All load tabs" (the panel's first segment).</summary>
    public bool ModelAllTabs => !ModelPerTab;

    /// <summary>The Model panel's "Model applies to" segments: "all" All load tabs, "tab" This tab only.</summary>
    [RelayCommand]
    void UseModelScope(string scope) => ModelPerTab = scope == "tab";

    /// <summary>View → Dimensioning and Values table (GRT's ViewDrawingDimensioning / ViewDrawingDimensionsTable).</summary>
    public bool Dimensioning { get => Shell.Dimensioning; set => Shell.Dimensioning = value; }
    public bool ValuesTable { get => Shell.ValuesTable; set => Shell.ValuesTable = value; }

    /// <summary>View ▸ Cartridge Drawing ▸ 3D-effect and Glow/Shadow effect.</summary>
    public bool Effect3D { get => Shell.Effect3D; set => Shell.Effect3D = value; }
    public bool Glow { get => Shell.Glow; set => Shell.Glow = value; }

    /// <summary>View → Propellant graph.</summary>
    public bool PropellantGraph { get => Shell.PropellantGraph; set => Shell.PropellantGraph = value; }

    /// <summary>The results' yellow caution line, shown until its × is clicked; back at the next program start.</summary>
    public bool CautionLine { get => Shell.CautionLine; set => Shell.CautionLine = value; }

    /// <summary>View → Inspector / Tool Tips.</summary>
    public bool Inspector { get => Shell.Inspector; set => Shell.Inspector = value; }

    /// <summary>View → Mono icons, switched in every open window at once (IconSet.Mono).</summary>
    public bool MonoIcons { get => Shell.MonoIcons; set => Shell.MonoIcons = value; }

    /// <summary>View ▸ Expert mode.</summary>
    public bool ExpertMode { get => Shell.ExpertMode; set => Shell.ExpertMode = value; }

    /// <summary>The Model panel's model (the panel only, no longer in Extras), for every window.</summary>
    public bool Bnp1Model { get => Shell.Bnp1Model; set => Shell.Bnp1Model = value; }

    /// <summary>The BNP1 powder store BNP1 mode looks powders up in; null = no powder is known in BNP1 mode.</summary>
    public Bnp1PowderStore? Bnp1Store
    {
        get => Shell.Bnp1Store;
        init
        {
            Shell.Bnp1Store = _bnp1Store = value;
            if (value != null) value.Changed += OnBnp1StoreChanged;
            foreach (var t in Tabs) { t.Bnp1Store = value; t.Bnp1Panel.Refresh(); }   // the tabs made before this was set
        }
    }
    readonly Bnp1PowderStore? _bnp1Store;

    /// <summary>A powder was saved (the panel's edit, or a new seed): every open document recomputes through the
    /// workspace, and the panels re-read the store. Only BNP1 mode uses the store.</summary>
    void OnBnp1StoreChanged()
    {
        // Changed can come from a worker (a seed); Workspace.UseSettings snapshots the open documents, which the UI thread edits
        _post(() =>
        {
            if (_ws.Documents.Any(d => _ws.SettingsOf(d).Model == InteriorModel.Bnp1)) _ws.UseSettings(_ws.Settings);
            foreach (var t in Tabs.ToList()) t.Bnp1Panel.Refresh();
        });
    }

    /// <summary>The Model panel's "Kolbe powders…": every powder's
    /// Kolbe Ba and where it comes from, Back to starting value for your own; needs no load; nothing without a store.</summary>
    [RelayCommand]
    void OpenBnp1Powders() => OpenBnp1Powders(Selected?.Bnp1Panel.Powder);

    /// <summary>Opens the Kolbe list at a powder (the propellant pane's title with Kolbe's model); its Use in the load puts
    /// the picked line into the load on top.</summary>
    void OpenBnp1Powders(PowderName? at)
    {
        if (Bnp1Store is not { } store) return;
        _dialogs.ShowBnp1Powders(() => new Bnp1PowdersViewModel(() => Bnp1PowderList.Powders(Db), store, _dialogs, _post)
        {
            DbPowders = () => Bnp1PowderList.Powders(Db),   // The database's own: Kolbe defaults, the check file
            Edit = DbEdit,
            User = _user,   // Delete propellant… removes the user's own propellants
            Load = () => (Group?.Active ?? this).Selected,   // the one list serves every window
        }, at);
    }

    /// <summary>The Model panel's Compare with Gordon's Reloading Tool.</summary>
    public bool CompareGrt { get => Shell.CompareGrt; set => Shell.CompareGrt = value; }

    /// <summary>The Model panel's Heat loss, 0 to 1, for every window.</summary>
    public double Bnp1HeatLoss { get => Shell.Bnp1HeatLoss; set => Shell.Bnp1HeatLoss = value; }

    /// <summary>The Model panel's Covolume, on or off, for every window.</summary>
    public bool Bnp1Covolume { get => Shell.Bnp1Covolume; set => Shell.Bnp1Covolume = value; }

    /// <summary>A choice of the Model panel's Heat loss row; the parameter is the factor (invariant, "0" to "1").</summary>
    [RelayCommand]
    void UseBnp1HeatLoss(string factor) => Bnp1HeatLoss = double.Parse(factor, CultureInfo.InvariantCulture);

    /// <summary>The Heat loss row's choices, left to right.</summary>
    static readonly double[] HeatLossSteps = [1, 0.75, 0.5, 0.25, 0];

    /// <summary>Ctrl+H: the next heat loss choice down, None back to Full; only in BNP1 mode, as the panel's row.</summary>
    [RelayCommand]
    void NextBnp1HeatLoss()
    {
        if (!Bnp1Model) return;
        var at = Array.FindIndex(HeatLossSteps, h => Math.Abs(h - Bnp1HeatLoss) < 1e-9);
        Bnp1HeatLoss = HeatLossSteps[(at + 1) % HeatLossSteps.Length];   // a value off the list starts at Full
    }

    /// <summary>Ctrl+Shift+B, which does nothing outside BNP1 mode, as the panel's row is off there.</summary>
    [RelayCommand]
    void ToggleCompareGrt()
    {
        if (Bnp1Model) CompareGrt = !CompareGrt;
    }

    /// <summary>Ctrl+Shift+V, which does nothing outside BNP1 mode, as the panel's row is off there.</summary>
    [RelayCommand]
    void ToggleBnp1Covolume()
    {
        if (Bnp1Model) Bnp1Covolume = !Bnp1Covolume;
    }

    /// <summary>Ctrl+B: the other model.</summary>
    [RelayCommand]
    void ToggleBnp1Model()
    {
        if (Bnp1Startup.Available) Bnp1Model = !Bnp1Model;
    }

    /// <summary>The model of Gordon's Reloading Tool is in use (Kolbe's model is off); the Model panel's first segment.</summary>
    public bool GordonsModel => !Bnp1Model;

    /// <summary>The toolbar's Model button names the model in use.</summary>
    public string ModelButtonText => Strings.Get(Bnp1Model ? "Model_ButtonKolbe" : "Model_ButtonGordons");

    /// <summary>The Model button's tip: the model the loads run with, and that a click changes it.</summary>
    public string ModelTip => Strings.Get(Bnp1Model ? "Model_TipKolbe" : "Model_TipGordons");

    /// <summary>The Model panel's model segments: "Grt" the model of Gordon's Reloading Tool, "Bnp1" Kolbe's model. The
    /// same switch as Ctrl+B (the saved preference, the recalculation, the heat loss choices).</summary>
    [RelayCommand]
    void UseModel(string model)
    {
        if (model == "Bnp1") { if (Bnp1Startup.Available) Bnp1Model = true; }
        else Bnp1Model = false;
    }

    /// <summary>The Model panel's Compare On/Off ("1"/"0"); as Ctrl+Shift+B, only while Kolbe's model runs.</summary>
    [RelayCommand]
    void UseCompareGrt(string on)
    {
        if (Bnp1Model) CompareGrt = on == "1";
    }

    /// <summary>The Model panel's Covolume On/Off ("1"/"0"); as Ctrl+Shift+V, only while Kolbe's model runs.</summary>
    [RelayCommand]
    void UseBnp1Covolume(string on)
    {
        if (Bnp1Model) Bnp1Covolume = on == "1";
    }

    /// <summary>View ▸ Show property fields ▸ in Expert mode and in compact.</summary>
    public Panels ExpertPanels { get => Shell.ExpertPanels; set => Shell.ExpertPanels = value; }
    public Panels CompactPanels { get => Shell.CompactPanels; set => Shell.CompactPanels = value; }

    /// <summary>The panels shown now, from the current mode's set (the submenu's check marks).</summary>
    public Panels ShownPanels => Shell.ShownPanels;

    /// <summary>The pane splits each mode keeps.</summary>
    public PaneSplits ExpertSplits { get => Shell.ExpertSplits; set => Shell.ExpertSplits = value; }
    public PaneSplits CompactSplits { get => Shell.CompactSplits; set => Shell.CompactSplits = value; }

    public PaneSplits ShownSplits => Shell.ShownSplits;

    /// <summary>A splitter was dragged in a tab: the current mode keeps the new splits.</summary>
    public void KeepSplits(PaneSplits splits) => Shell.KeepSplits(splits);

    /// <summary>View ▸ Reset Window Positions: the panes go back to their default sizes too.</summary>
    public void ResetSplits() => Shell.ResetSplits();

    /// <summary>View ▸ Results & diagram ▸ Column: the results column first, in the middle or last (the menu's radio marks).</summary>
    public bool IsResultsLeft => Shell.IsResultsLeft;
    public bool IsResultsMiddle => Shell.IsResultsMiddle;
    public bool IsResultsRight => Shell.IsResultsRight;

    /// <summary>View ▸ Results & diagram ▸ Column on the left / in the middle / on the right (PaneSplits.ResultsLeft … ResultsRight).</summary>
    [RelayCommand]
    void PlaceResults(int at) => Shell.PlaceResults(at);

    /// <summary>GRT's Arrangement_AutoRemoveInsert: a shown panel is removed, a hidden one inserted.</summary>
    [RelayCommand]
    void TogglePanel(Panels panel) => Shell.TogglePanel(panel);

    /// <summary>View ▸ Show Arrangement Selection Window at Startup.</summary>
    public bool ArrangementAtStartup { get => Shell.ArrangementAtStartup; set => Shell.ArrangementAtStartup = value; }

    [RelayCommand]
    void ToggleArrangementAtStartup() => ArrangementAtStartup = !ArrangementAtStartup;

    /// <summary>View ▸ Explain the "user verified" boxes.</summary>
    public bool VerifyNotice { get => Shell.VerifyNotice; set => Shell.VerifyNotice = value; }

    [RelayCommand]
    void ToggleVerifyNotice() => VerifyNotice = !VerifyNotice;

    /// <summary>Explains the red, orange and green boxes while <paramref name="doc"/> has values not verified yet:
    /// <paramref name="intro"/>, the colours, how and why to verify, and which values are left. "Don't show this again"
    /// turns the note off for every window.</summary>
    async Task TellUnverifiedAsync(LoadDocument doc, string intro)
    {
        if (!VerifyNotice || DocumentViewModel.UnverifiedNote(doc) is not { } left) return;
        var text = string.Join("\n\n", intro, Strings.Get("Field_Measure_Legend"), Strings.Get("Verify_How"), Strings.Get("Verify_Why"), left);
        if (await _dialogs.ShowNoteAsync(Strings.Get("Verify_Title"), text, Strings.Get("Arrangement_DontShow"))) VerifyNotice = false;
    }

    /// <summary>The note for loads just opened: once, in the window and for the load that ended up last (on top) among
    /// those with values not verified yet.</summary>
    static Task TellOpenedAsync(List<(MainWindowViewModel Window, LoadDocument Doc)> opened)
    {
        var last = opened.FindLastIndex(o => Measured.Unconfirmed(o.Doc).Count > 0);
        return last < 0 ? Task.CompletedTask
            : opened[last].Window.TellUnverifiedAsync(opened[last].Doc, Strings.Format("Verify_Open", opened[last].Doc.Caption));
    }

    /// <summary>GRT's LayoutChooseWin at start: a picture sets Expert mode, Skip keeps it; "Do not display this dialog
    /// box again" turns the startup window off.</summary>
    public async Task ChooseArrangementAtStartAsync()
    {
        if (!ArrangementAtStartup) return;
        var (expert, dontShow) = await _dialogs.ChooseArrangementAsync();
        if (expert is { } e) ExpertMode = e;
        if (dontShow) ArrangementAtStartup = false;
    }

    /// <summary>View ▸ Results &amp; diagram ▸ p/l or p/t. The chart's own p/x button sets it too.</summary>
    public ChartAxis DiagramMode { get => Shell.DiagramMode; set => Shell.DiagramMode = value; }

    public bool IsTravelAxis => Shell.IsTravelAxis;
    public bool IsTimeAxis => Shell.IsTimeAxis;

    /// <summary>The Drawing pane's Cartridge | Chamber tab, GRT's pref ViewDrawingActive: 0 the cartridge, 1 the
    /// chamber panel (RenderCaliber_Chamber); the large view shows the chamber's CAD drawing as GRT's
    /// CaliberDrawingZoomWin mode 1. The Caliber DB window starts on it.</summary>
    public int DrawingActive { get => Shell.DrawingActive; set => Shell.DrawingActive = value; }

    public DrawingKind DrawingKind => DrawingActive == 1 ? DrawingKind.ChamberPanel : DrawingKind.Cartridge;
    public DrawingKind ZoomDrawingKind => DrawingActive == 1 ? DrawingKind.Chamber : DrawingKind.Cartridge;

    /// <summary>The toolbar's drawing button opens what the Drawing pane shows, so its tip names that: Cartridge drawing
    /// or Chamber drawing.</summary>
    public string DrawingTip => DrawingActive == 1 ? Strings.Get("Drawing_Chamber") : Strings.Plain("Cmd_CartridgeDrawing");

    /// <summary>The Results ladder strip's ▤▲/▼ order for every tab at once.</summary>
    public bool LadderDescending { get => Shell.LadderDescending; set => Shell.LadderDescending = value; }

    /// <summary>The results diagram menu's trace overlay toggles.</summary>
    public bool TraceHermite { get => Shell.TraceHermite; set => Shell.TraceHermite = value; }
    public bool TraceCalibrate { get => Shell.TraceCalibrate; set => Shell.TraceCalibrate = value; }

    /// <summary>View ▸ Results &amp; diagram ▸ Configure view of the result values.</summary>
    public string? ResultsSummary { get => Shell.ResultsSummary; set => Shell.ResultsSummary = value; }
    public string? ResultsLists { get => Shell.ResultsLists; set => Shell.ResultsLists = value; }

    /// <summary>View ▸ Results &amp; diagram ▸ Configure view of the result values.. (also the results context menu).</summary>
    [RelayCommand]
    void OpenResultValues() => _dialogs.ShowResultValues(new ResultValuesViewModel(ResultsSummary, ResultsLists, (s, l) =>
    {
        ResultsSummary = s;
        ResultsLists = l;
    }));

    [RelayCommand]
    void UseTravelAxis() => DiagramMode = ChartAxis.Travel;

    [RelayCommand]
    void UseTimeAxis() => DiagramMode = ChartAxis.Time;

    /// <summary>GRT's title: "<app> <version> - {PROJECT <path>} - [<file name>]", the project part only with a project,
    /// the file part only with a tab. No " *" for unsaved changes: the red tab name shows them, as in GRT.</summary>
    public string Title => Selected == null
        ? BuildInfo.WindowTitle + ProjectTitle
        : $"{BuildInfo.WindowTitle}{ProjectTitle} - [{Selected.Header}]";

    partial void OnSelectedChanged(DocumentViewModel? value)
    {
        if (value != null) _ws.SetOnTop(value.Document);
        Shell.ShowTab(value);   // With This tab only the Model panel and button follow the tab
        OnPropertyChanged(nameof(Title));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        SaveAsCommand.NotifyCanExecuteChanged();
        ShowDatasheetCommand.NotifyCanExecuteChanged();
        ExportResultsDiagramCommand.NotifyCanExecuteChanged();
        ExportResultsCommand.NotifyCanExecuteChanged();
    }

    void OnDataChanged(LoadDocument d, string _) => _post(() =>
    {
        if (Selected?.Document != d) return;
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        ShowDatasheetCommand.NotifyCanExecuteChanged();
    });

    /// <summary>Downloads (once, into the per-user cache) and opens the calibers' datasheets.</summary>
    public DatasheetViewer Datasheets
    {
        get => _datasheets ??= new DatasheetViewer(_dialogs, Datasheet.DefaultCacheRoot());
        init => _datasheets = value;
    }
    DatasheetViewer? _datasheets;

    /// <summary>GRT's Load Data ▸ Show caliber datasheet (Ctrl+Shift+D) and toolbar PDF button: the selected load's
    /// caliber sheet. Disabled without a load or when the caliber has no datasheet (GRT silently does nothing).</summary>
    [RelayCommand(CanExecute = nameof(CanShowDatasheet))]
    Task ShowDatasheetAsync() => Selected is { } tab
        ? Datasheets.ShowAsync(tab.Document.GetVar("caliberfile", "cippdf"), tab.Document.GetVar("caliberfile", "standard"))
        : Task.CompletedTask;

    bool CanShowDatasheet() => Selected is { } tab && DatasheetViewer.Has(tab.Document.GetVar("caliberfile", "cippdf"));

    /// <summary>GRT's Edit ▸ Undo: the selected load's last step.</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    void Undo() => Selected?.Document.Undo();
    bool CanUndo() => Selected?.Document.CanUndo == true;

    /// <summary>GRT's Edit ▸ Redo.</summary>
    [RelayCommand(CanExecute = nameof(CanRedo))]
    void Redo() => Selected?.Document.Redo();
    bool CanRedo() => Selected?.Document.CanRedo == true;

    void OnSwitched(LoadDocument d) => _post(() =>
    {
        if (!_ws.Documents.Contains(d)) return;   // closed before the post ran: never re-select it
        var tab = Tabs.FirstOrDefault(t => t.Document == d);
        if (tab == null)
        {
            if (!Takes(d)) return;                 // another window's document
            tab = AddTab(d);
        }
        else if (!FollowsOnTop) return;
        if (_ws.OnTop == d) Selected = tab;       // stale post (another document came on top): only keep the tab
    });

    DocumentViewModel AddTab(LoadDocument d)
    {
        var tab = new DocumentViewModel(_ws, d, Db, _user, _dialogs, _post, _clipboard, shotGroups: ShotGroups) { DbApply = DbApply, DbFilters = DbFilters, DbEditSource = () => DbEdit, OpenKolbeList = p => OpenBnp1Powders(p), NewLoadPicked = () => TellUnverifiedAsync(d, Strings.Get("Verify_New")) };
        Shell.Configure(tab);
        tab.PropertyChanged += OnTabChanged;
        _claimed.Remove(d);
        Tabs.Add(tab);
        Group?.SessionChanged?.Invoke();
        return tab;
    }

    /// <summary>Puts a tab at another place in the row, dragged by the user. The session
    /// and the project keep the new order; the selected tab stays selected.</summary>
    public void MoveTab(DocumentViewModel tab, int to)
    {
        int from = Tabs.IndexOf(tab);
        if (AppShell.MoveTarget(from, to, Tabs.Count) is not { } at) return;
        var selected = Selected;
        Tabs.Move(from, at);
        Selected = selected;
        Group?.SessionChanged?.Invoke();
    }

    /// <summary>A tab's chart p/x toggle switches the app-wide mode (GRT has one ViewDiagramMode); the selected tab's
    /// name shows in the title.</summary>
    void OnTabChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is not DocumentViewModel tab) return;
        if (e.PropertyName == nameof(DocumentViewModel.Header)) { if (tab == Selected) OnPropertyChanged(nameof(Title)); }
        else if (e.PropertyName == nameof(DocumentViewModel.Axis)) DiagramMode = tab.Axis;
        else if (e.PropertyName == nameof(DocumentViewModel.LadderDescending)) LadderDescending = tab.LadderDescending;
    }

    void OnClosed(LoadDocument d) => _post(() => LetGo(d));

    /// <summary>Drops the document's tab here without closing the document: it was closed, or moved to another window.</summary>
    internal void LetGo(LoadDocument d)
    {
        _claimed.Remove(d);
        var tab = Tabs.FirstOrDefault(t => t.Document == d);
        if (tab == null) return;
        var wasSelected = Selected == tab;
        Tabs.Remove(tab);
        tab.PropertyChanged -= OnTabChanged;
        tab.Dispose();
        // the workspace's next on-top document may be another window's: this window picks its own last tab
        if (wasSelected || Selected == null) Selected = Tabs.LastOrDefault();
        Group?.SessionChanged?.Invoke();
    }

    [RelayCommand]
    async Task NewAsync()
    {
        await DbOpenedAsync();
        Adopt(_ws.New);
    }

    /// <summary>A new tab needs the database; while the start-up still opens it, waiting here keeps the window
    /// responsive instead of blocking it in <see cref="Db"/>. Done at once when it is open.</summary>
    async Task DbOpenedAsync()
    {
        if (!_dbTask.IsCompleted) await _dbTask;
    }

    /// <summary>File ▸ Open..: every file picked, in order (the last one ends up selected).</summary>
    [RelayCommand]
    async Task OpenAsync()
    {
        var paths = await _dialogs.OpenLoadsAsync(LoadStart(Selected?.Document.Path));
        if (paths.Count > 0) RememberLoadFolder(paths[0]);
        await OpenPathsAsync(paths);
    }

    /// <summary>The loads and projects among files dragged from a file manager (other files are not ours).</summary>
    public static IReadOnlyList<string> Openable(IEnumerable<string> paths) => paths
        .Where(p => GrtLoadFile.IsLoadPath(p) || IsProject(p) || QuickLoadLoads.IsLoadFile(p)).ToList();

    /// <summary>Files dropped on the window open like File ▸ Open, in order; other files are left alone.</summary>
    public Task OpenDroppedAsync(IEnumerable<string> paths) => OpenPathsAsync(Openable(paths));

    /// <summary>Each file as <see cref="OpenPathAsync(string)"/> opens it, in order, with one note about values not
    /// verified yet after the last.</summary>
    public async Task OpenPathsAsync(IEnumerable<string> paths)
    {
        var opened = new List<(MainWindowViewModel, LoadDocument)>();
        foreach (var path in paths.ToList()) await OpenPathAsync(path, opened);
        await TellOpenedAsync(opened);
    }

    /// <summary>A load into this window; a .grtproject opens as its own window (GRT's Open accepts both).</summary>
    public async Task<LoadDocument?> OpenPathAsync(string path)
    {
        var opened = new List<(MainWindowViewModel, LoadDocument)>();
        var doc = await OpenPathAsync(path, opened);
        await TellOpenedAsync(opened);
        return doc;
    }

    /// <summary>The same without the note about values not verified yet: what was opened is added to
    /// <paramref name="opened"/>.</summary>
    async Task<LoadDocument?> OpenPathAsync(string path, List<(MainWindowViewModel Window, LoadDocument Doc)> opened)
    {
        if (QuickLoadLoads.IsLoadFile(path)) return await ImportQuickLoadAsync(path, opened);
        if (!IsProject(path)) return await OpenFileAsync(path, remember: true, opened);
        await OpenProjectFileAsync(path, opened);
        return null;
    }

    /// <summary><paramref name="opened"/> takes the load when it was not open yet (null: the session's loads coming back).</summary>
    async Task<LoadDocument?> OpenFileAsync(string path, bool remember, List<(MainWindowViewModel Window, LoadDocument Doc)>? opened = null)
    {
        await DbOpenedAsync();
        try
        {
            var wasOpen = _ws.FindPath(path) != null;
            var doc = Adopt(() => _ws.Open(path));
            if (remember) Remember(path);
            await TellRestoredFieldsAsync(doc);
            if (!wasOpen && doc != null) opened?.Add((this, doc));
            return doc;
        }
        catch (System.Xml.XmlException)   // not XML at all: the parser's text would only confuse
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_NotALoad", path));
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or System.Xml.XmlException
                                      or ArgumentException or NotSupportedException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_OpenFailed", path, e.Message));
            return null;
        }
    }

    /// <summary>The saved files in tab order and which was on top, kept for the next start (untitled tabs have
    /// no file to reopen).</summary>
    public LastOpen LastOpen()
    {
        var saved = Tabs.Where(t => t.Document.Path != null).ToList();
        return Shell.Save(new LastOpen(saved.Select(t => t.Document.Path!).ToList(), Math.Max(0, saved.IndexOf(Selected!)),
            _ws.Units.ToCfg(), Recent.Select(r => r.Path).ToList(), RecentProjects: RecentProjects.Select(r => r.Path).ToList(), PrintTextSize: PrintPrefs.TextSize, PrintZoom: PrintPrefs.Zoom,
            PrintMargins: PrintPrefs.Margins,
            UnitConverter: UnitConverter.State, ObtChronoDistance: Obt.ChronoDistance, ObtHalfNodes: Obt.HalfNodes,
            BurnRateHideNote: BurnRate.HideNote ? true : null, BurnRateByMaker: BurnRate.ByMaker ? true : null, ShotGroupFolder: ShotGroups.Folder, ShotGroupPanelWidth: ShotGroups.PanelWidth,
            ShotGroupDistanceImperial: ShotGroups.DistanceImperial, ShotGroupLengthImperial: ShotGroups.LengthImperial,
            BlackPowder: BlackPowder.State, Ballistic: Ballistic.State,
            BallisticUnits: Ballistic.Units.Count > 0 ? new Dictionary<string, string>(Ballistic.Units) : null,
            BallisticHiddenColumns: Ballistic.HiddenColumns.Count > 0 ? [.. Ballistic.HiddenColumns.Order(StringComparer.Ordinal)] : null,
            CalibrationFiles: Calibration.Files.Count > 0 ? Calibration.Files.ToList() : null, DbCaseVolume: DbApply.CaseVolume, DbProjectileLength: DbApply.ProjectileLength,
            PowderSearch: SynthPrefs.Config, PowderSearchLive: SynthPrefs.LiveDiagram ? true : null,
            ExportDiagramType: ExportDiagram.Output, ExportDiagramWidth: ExportDiagram.Width, ExportDiagramHeight: ExportDiagram.Height,
            ExportResults: ExportResults, ExportDrawing: ExportDrawingPrefs.Shared.Config, DbColumns: DbColumnPrefs.All, UserFields: UserFields.All,
            ViewGuiTextSize: ViewLook.Current.Sizes.Gui, ViewDiagramTextSize: ViewLook.Current.Sizes.Diagram,
            ViewToolbarSize: ViewLook.Current.Sizes.Toolbar, ColorPresetActive: ColorPresets.CurrentId,
            ColorPresetActiveName: ColorPresets.Current.Name,
            FindText: FindPrefs.Saved(FindPrefs.FindText), FindReplaceText: FindPrefs.Saved(FindPrefs.ReplaceText), FindRegEx: FindPrefs.Regex,
            FindFromCursor: FindPrefs.FromCursor, FindDoReplace: FindPrefs.DoReplace, GuiLanguage: Languages.Chosen,
            ColorPresetsUser: UserColorPresets.Save(ColorPresets),
            UpdateAuto: Updates.Auto ? true : null, UpdateDontAsk: Updates.DontAsk ? true : null, UpdateLastCheck: Updates.LastCheck, UpdateShown: Updates.Shown,
            TranslateSource: Translate.Source, TranslateDestination: Translate.Destination, TranslateItem: Translate.Item,
            TranslateFindText: FindPrefs.Cut(Translate.FindText), TranslateReplaceText: FindPrefs.Cut(Translate.ReplaceText),
            TranslateFindRegEx: Translate.FindRegEx, TranslateFindCaseSensitive: Translate.FindCaseSensitive,
            // Kept only through a restart (the copy of the .db); a plain quit leaves it off, so it asks again
            DbEditOn: DbEdit.On && Group?.Restarting == true ? true : null,
            // A new start is All, unless Remember my settings; GMP's own restart keeps them anyway
            DbFiltersRemember: DbFilters.Remember ? true : null, DbFilters: DbFilters.Saved(DbFilters.Remember || Group?.Restarting == true),
            // Powder Calibration's own settings, only while its Remember my settings is ticked
            CalibrationRemember: Calibration.Remember ? true : null, Calibration: Calibration.Remember ? Calibration.Settings : null));
    }

    /// <summary>GRT's File → "Last opened..", newest first.</summary>
    public ObservableCollection<RecentFile> Recent { get; init; } = new();
    public bool HasRecent => Recent.Count > 0;

    /// <summary>File → "Recently used projects..", newest first: GRT puts projects in Last opened;
    /// here they have their own list, so a project closed earlier can be opened again from a GMP started empty.</summary>
    public ObservableCollection<RecentFile> RecentProjects { get; init; } = new();
    public bool HasRecentProjects => RecentProjects.Count > 0;

    /// <summary>Last session's lists (App start). Projects still in the files list (older sessions) move to the
    /// projects list, after the ones already there.</summary>
    public void LoadRecent(IEnumerable<string> paths, IEnumerable<string>? projects = null)
    {
        var all = paths.ToList();
        SetRecent(all.Where(p => !IsProject(p)).ToList());
        var comparer = StringComparer.FromComparison(RecentFiles.PathComparison);
        SetRecentProjects((projects ?? []).Concat(all.Where(IsProject)).Distinct(comparer).ToList());
    }

    void SetRecent(IReadOnlyList<string> paths) => Fill(Recent, paths);

    void SetRecentProjects(IReadOnlyList<string> paths) => Fill(RecentProjects, paths);

    void Fill(ObservableCollection<RecentFile> into, IReadOnlyList<string> paths)
    {
        into.Clear();
        var list = paths.Take(RecentFiles.Max).ToList();
        foreach (var p in list) into.Add(new RecentFile(p) { Label = RecentFile.MenuText(AppShell.RecentLabel(list, p)) });
        RecentChanged();
    }

    /// <summary>A file goes to Last opened, a project to Recently used projects.</summary>
    void Remember(string path)
    {
        if (IsProject(path)) SetRecentProjects(RecentFiles.Add(RecentProjects.Select(r => r.Path).ToList(), path));
        else SetRecent(RecentFiles.Add(Recent.Select(r => r.Path).ToList(), path));
    }

    /// <summary>A file that is gone shows the open error and leaves the list.</summary>
    [RelayCommand]
    async Task OpenRecentAsync(RecentFile? file)
    {
        if (file == null) return;
        if (await OpenPathAsync(file.Path) == null && !File.Exists(file.Path))
            SetRecent(RecentFiles.Remove(Recent.Select(r => r.Path).ToList(), file.Path));
    }

    /// <summary>A project of the list opens as Open Project.. does (its own window, or the window already showing it);
    /// one that is gone shows the open error and leaves the list.</summary>
    [RelayCommand]
    async Task OpenRecentProjectAsync(RecentFile? file)
    {
        if (file == null) return;
        var opened = new List<(MainWindowViewModel, LoadDocument)>();
        await OpenProjectFileAsync(file.Path, opened);
        await TellOpenedAsync(opened);
        if (!File.Exists(file.Path))
            SetRecentProjects(RecentFiles.Remove(RecentProjects.Select(r => r.Path).ToList(), file.Path));
    }

    [RelayCommand]
    void UseMetric() => _ws.SetUnits(UnitSet.Metric);

    [RelayCommand]
    void UseImperial() => _ws.SetUnits(UnitSet.Imperial);

    [RelayCommand]
    void ToggleDimensioning() => Dimensioning = !Dimensioning;

    /// <summary>The results menu's Hermite filter and rise-time calibration items.</summary>
    [RelayCommand]
    void ToggleTraceHermite() => TraceHermite = !TraceHermite;

    [RelayCommand]
    void ToggleTraceCalibrate() => TraceCalibrate = !TraceCalibrate;

    [RelayCommand]
    void ToggleValuesTable() => ValuesTable = !ValuesTable;

    [RelayCommand]
    void ToggleEffect3D() => Effect3D = !Effect3D;

    [RelayCommand]
    void ToggleGlow() => Glow = !Glow;

    [RelayCommand]
    void TogglePropellantGraph() => PropellantGraph = !PropellantGraph;

    /// <summary>The × on the results' caution line: gone in every tab and window until the next start.</summary>
    [RelayCommand]
    void CloseCautionLine() => CautionLine = false;

    [RelayCommand]
    void ToggleInspector() => Inspector = !Inspector;

    [RelayCommand]
    void ToggleMonoIcons() => MonoIcons = !MonoIcons;

    [RelayCommand]
    void ToggleExpertMode() => ExpertMode = !ExpertMode;

    /// <summary>View ▸ Change GUI language.. (one for all windows).</summary>
    public GuiLanguages Languages { get; init; } = new(GuiLanguages.DefaultFolder(), null);

    /// <summary>A language (or Reset to default, English): GRT checks its file, saves the choice and asks for a
    /// restart in the new language; an unreadable file is said in the language shown now.</summary>
    [RelayCommand]
    async Task ChooseLanguageAsync(GuiLanguageItem item)
    {
        if (!AppShell.ChooseLanguage(Languages, item.Code))
        {
            await ShowAlertAsync(Languages.Alert(Languages.Running, "Alert_ChangeLanguageFailed"));
            return;
        }
        Group?.SessionChanged?.Invoke();   // kept at once, not only when GMP closes
        var (a, restart, later) = AppShell.LanguageChanged(Languages, item.Code);
        if (await _dialogs.AskAlertAsync(a.Title, a.Text, restart, later) && Group != null)
            await Group.RestartAsync();
    }

    Task ShowAlertAsync(GrtAlert a) => _dialogs.ShowAlertAsync(a.Title, a.Text, a.Button);

    /// <summary>The drawing, chart and icon flags from the last session; a session without them (older file) has them on.
    /// Also the print preview's text size and zoom (missing or bad → GRT's 85 % / 10 %) and margins (missing → 56 pt) the unit converter and the black powder calculator.</summary>
    public void LoadDrawingFlags(LastOpen session)
    {
        Shell.Load(session);
        PrintPrefs.TextSize = PrintPreviewLayout.SnapTextSize(session.PrintTextSize);
        PrintPrefs.Zoom = PrintPreviewLayout.ClampZoom(session.PrintZoom);
        PrintPrefs.Margins = PageMargins.FromSaved(session.PrintMargins);
        UnitConverter.Load(session.UnitConverter);
        Obt.ChronoDistance = session.ObtChronoDistance;
        Obt.HalfNodes = session.ObtHalfNodes ?? true;
        BurnRate.HideNote = session.BurnRateHideNote ?? false;
        BurnRate.ByMaker = session.BurnRateByMaker ?? false;
        ShotGroups.Folder = session.ShotGroupFolder;
        ShotGroups.PanelWidth = session.ShotGroupPanelWidth;
        (ShotGroups.DistanceImperial, ShotGroups.LengthImperial) = (session.ShotGroupDistanceImperial, session.ShotGroupLengthImperial);
        (Translate.Source, Translate.Destination, Translate.Item) = (session.TranslateSource, session.TranslateDestination, session.TranslateItem);
        Translate.FindText = FindPrefs.Cut(session.TranslateFindText ?? "");
        Translate.ReplaceText = FindPrefs.Cut(session.TranslateReplaceText ?? "");
        Translate.FindRegEx = session.TranslateFindRegEx == true;
        Translate.FindCaseSensitive = session.TranslateFindCaseSensitive == true;
        BlackPowder.Load(session.BlackPowder);
        Ballistic.State = session.Ballistic?.Checked(BallisticCalcState.Default(_ws.Units[Quantity.Length] == UnitCatalog.Inch));
        Ballistic.Units.Clear();
        foreach (var (key, symbol) in session.BallisticUnits ?? new Dictionary<string, string>())
            if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(symbol)) Ballistic.Units[key] = symbol;
        Ballistic.HiddenColumns.Clear();
        foreach (var key in session.BallisticHiddenColumns ?? [])
            if (BallisticViewModel.ColumnKeys.Skip(1).Contains(key)) Ballistic.HiddenColumns.Add(key);
        Calibration.Files = session.CalibrationFiles?.ToList() ?? [];
        Calibration.Remember = session.CalibrationRemember == true;
        Calibration.Settings = Calibration.Remember ? session.Calibration : null;
        DbApply.CaseVolume = session.DbCaseVolume;
        DbApply.ProjectileLength = session.DbProjectileLength;
        DbEdit.On = session.DbEditOn == true;   // a database window turns it off on an encrypted .db
        SynthPrefs.Config = session.PowderSearch;
        SynthPrefs.LiveDiagram = session.PowderSearchLive ?? false;
        ExportDiagram.Load(session.ExportDiagramType, session.ExportDiagramWidth, session.ExportDiagramHeight);
        ExportResults = ExportResultsConfig.Valid(session.ExportResults);
        ExportDrawingPrefs.Shared.Config = session.ExportDrawing ?? new();
        DbColumnPrefs.Load(session.DbColumns);
        UserFields.Load(session.UserFields);
        DbFilters.Load(session.DbFiltersRemember, session.DbFilters);
        FindPrefs.Load(session);
        Updates.Load(session);
    }

    /// <summary>Extras ▸ Unit converter's state: one for the app, kept in the session.</summary>
    public UnitConverterViewModel UnitConverter { get; init; } = new(null);

    /// <summary>GRT's Extras ▸ Unit converter (Ctrl+F8); needs no load.</summary>
    [RelayCommand]
    void OpenUnitConverter() => _dialogs.ShowUnitConverter(UnitConverter);

    /// <summary>Extras ▸ Black Powder Calculator's inputs: one for the app, kept in the session.</summary>
    public BlackPowderViewModel BlackPowder { get; init; } = new(null);

    /// <summary>GRT's Extras ▸ Black Powder Calculator (Ctrl+Shift+4); needs no load.</summary>
    [RelayCommand]
    void OpenBlackPowder()
    {
        BlackPowder.Units = () => _ws.Units;   // the graphs' axes follow View ▸ Metric / Imperial
        _dialogs.ShowBlackPowder(BlackPowder);
    }

    /// <summary>Extras ▸ Propellant burn rate chart's "Do not show this note again", kept in the session.</summary>
    public BurnRatePrefs BurnRate { get; init; } = new();

    /// <summary>GRT's Extras ▸ Propellant burn rate chart (Ctrl+Shift+1): every propellant of the DB and the user's
    /// file; needs no load, but marks the powder of the one on top.</summary>
    [RelayCommand]
    void OpenBurnRateChart() =>
        _dialogs.ShowBurnRateChart(() => new BurnRateChartViewModel(PowderSearch.Load(Db, _user), BurnRate, _dialogs, () =>
        {
            if (Selected?.Document is not { } load) return null;
            var powder = PowderSearch.OfLoad(load);
            return (new PowderName(powder.Maker, powder.Name), powder.LotId);
        }, DbFilters));

    /// <summary>GRT's Extras ▸ Parametric powder search (Ctrl+Shift+2) on the selected load, over every powder of the
    /// DB and the user's file; a new window each time, as GRT; nothing without a load.</summary>
    [RelayCommand]
    void OpenPowderSearch()
    {
        if (Selected is { } doc) _dialogs.ShowPowderSynthesis(doc.NewPowderSynthesis(PowderSearch.Load(Db, _user), SynthPrefs));
    }

    /// <summary>Extras ▸ Calculate shot groups' last folder, kept in the session.</summary>
    public ShotGroupPrefs ShotGroups { get; init; } = new();

    /// <summary>Help ▸ Translate Application..'s session values, shared by all windows.</summary>
    public TranslatePrefs Translate { get; init; } = new();

    /// <summary>Help ▸ Translate Application.. (GRT's EditTranslationWin): one window for all main windows.</summary>
    [RelayCommand]
    void OpenTranslate() => _dialogs.ShowTranslate(() => new TranslateViewModel(_dialogs, Languages, Translate));

    /// <summary>GRT's Extras ▸ Calculate shot groups (Ctrl+Shift+5): needs no load; lengths in inches and the
    /// distance in yards when the length unit is inches.</summary>
    [RelayCommand]
    void OpenShotGroups() =>
        _dialogs.ShowShotGroups(() => new ShotGroupViewModel(_dialogs, ShotGroups, _ws.Units[Quantity.Length] == UnitCatalog.Inch));

    /// <summary>Extras ▸ Optimal Barrel Time's chronograph distance and half-nodes flag, kept in the session.</summary>
    public ObtPrefs Obt { get; init; } = new();

    /// <summary>Extras ▸ Ballistic calculator's rifle, scope and conditions, kept in the session.</summary>
    public BallisticPrefs Ballistic { get; init; } = new();

    /// <summary>Extras ▸ Powder Calibration's load files, kept in the session; one list for all windows.</summary>
    public CalibrationPrefs Calibration { get; init; } = new();

    /// <summary>File ▸ Export results-diagram as picture's output and size, kept in the session.</summary>
    public ExportDiagramPrefs ExportDiagram { get; init; } = new();

    /// <summary>File ▸ Export results-diagram as picture.. (GRT's ExportResultsPicture): the dialog, then where to save
    /// (the load's name + ".png"), the picture at the chosen size and preset, then the file opened when asked.</summary>
    [RelayCommand(CanExecute = nameof(HasSelected))]
    async Task ExportResultsDiagram()
    {
        if (Selected is not { } doc) return;
        if (await _dialogs.ShowExportDiagramAsync(new ExportDiagramViewModel(ExportDiagram)) is not { } choice) return;
        if (await _dialogs.SavePictureAsync(doc.Document.Caption + ".png", title: Strings.Get("ExpDia_Title")) is not { } path) return;
        try
        {
            PictureFile.Write(path, DiagramPicture.Png(doc, choice.Output, choice.Width, choice.Height, choice.Light,
                PropellantGraph));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message));
            return;
        }
        if (choice.ShowAfter) Opener(path);
    }
    bool HasSelected() => Selected != null;

    /// <summary>File ▸ Export simulation results as..'s settings: one holder for all windows, kept in the session.</summary>
    public ExportResultsPrefs ExportResultsPrefs { get; init; } = new();

    public ExportResultsConfig ExportResults
    {
        get => ExportResultsPrefs.Config;
        set => ExportResultsPrefs.Config = value;
    }

    /// <summary>File ▸ Export simulation results as.. (GRT's ExportResultsWin): the dialog, then where to save (the
    /// load's name + the format's extension), the results tree written as XML, JSON, a CSV folder or ODS, then the
    /// file opened when asked.</summary>
    [RelayCommand(CanExecute = nameof(HasSelected))]
    async Task ExportResultsAsync()
    {
        if (Selected is not { } doc) return;
        if (_ws.StateOf(doc.Document)?.Outcome == null)
        {
            await _dialogs.ShowErrorAsync(Strings.Get("ExpRes_NoResults"));
            return;
        }
        if (await _dialogs.ShowExportResultsAsync(new ExportResultsViewModel(ExportResults)) is not { } choice) return;
        ExportResults = choice.Config;
        var format = choice.Config.Format;
        if (await _dialogs.SaveExportAsync(doc.Document.Caption + "." + format, format) is not { } path) return;
        // CSV writes a folder, which the save dialog's own "replace?" question does not cover; only an earlier
        // export may be replaced, anything else of that name is refused before asking
        if (format == "csv" && ResultsExport.CsvTaken(ResultsExport.CsvFolder(path)))
        {
            await _dialogs.ShowErrorAsync(Strings.Format("ExpRes_CsvNotExport", ResultsExport.CsvFolder(path)));
            return;
        }
        if (format == "csv" && Directory.Exists(ResultsExport.CsvFolder(path))
            && !await _dialogs.ConfirmAsync(Strings.Format("ExpRes_CsvReplace", ResultsExport.CsvFolder(path)), Strings.Get("ExpRes_CsvReplaceYes"))) return;
        // Read again: the input may have changed while the dialogs were open; a pending compute has no results yet.
        if (_ws.CurrentStateOf(doc.Document)?.Outcome is not { } outcome)
        {
            await _dialogs.ShowErrorAsync(Strings.Get("ExpRes_NoResults"));
            return;
        }
        string written;
        try
        {
            var tree = ResultsExport.Tree(doc.Document, outcome, _ws.Units, choice.Config, Path.GetFileName(path));
            written = ResultsExport.Write(path, tree, format);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message));
            return;
        }
        if (choice.ShowAfter) Opener(written);
    }

    /// <summary>The powder search's settings for the session.</summary>
    public PowderSynthesisPrefs SynthPrefs { get; init; } = new();

    /// <summary>GRT's Extras ▸ Optimal Barrel Time (OBT) (Ctrl+Shift+6) on the selected load; nothing without one.</summary>
    [RelayCommand]
    void OpenObt()
    {
        if (Selected is { } doc) _dialogs.ShowObt(() => doc.NewObt(Obt, OpenPathAsync, ReloadOpen), doc.Document);
    }

    /// <summary>Extras ▸ Ballistic calculator (Ctrl+Shift+8; ours, GRT has none) on the selected load; nothing without one.</summary>
    [RelayCommand]
    void OpenBallisticCalculator()
    {
        if (Selected is { } doc) _dialogs.ShowBallistic(() => doc.NewBallistic(Ballistic), doc.Document);
    }

    /// <summary>An open load read back from its file after a tool rewrote it (Calibration's Apply, OBT's Create copy),
    /// with its tab's header in whichever window holds it.</summary>
    void ReloadOpen(LoadDocument doc)
    {
        GrtLoadFile.Reload(doc);
        foreach (var w in Group?.All ?? [this])
            w.Tabs.FirstOrDefault(t => t.Document == doc)?.RefreshHeader();
    }

    /// <summary>The loads open in every window (Apply checks them all for unsaved changes).</summary>
    internal IEnumerable<LoadDocument> OpenDocuments() => (Group?.All ?? [this]).SelectMany(w => w.Tabs).Select(t => t.Document);

    /// <summary>Extras ▸ Powder Calibration.. (from Gordon's Specialist GRT): opens with or without a
    /// load. It keeps its own list, as it was left, and never adds the open load (Add files.. does);
    /// the open load's powder is only shown first when that file is in the list. So an unsaved load no longer
    /// stops it opening ("save first" is gone), and an open window is just brought to front, whichever load is
    /// open. Apply reloads the open tabs it wrote.</summary>
    [RelayCommand]
    void OpenPowderCalibration()
    {
        Calibration.Changed = () => Group?.SessionChanged?.Invoke();   // the session keeps the list at once
        _dialogs.ShowPowderCalibration(() => new PowderCalibrationViewModel(Selected?.ModelSettings ?? _ws.Settings, _user, _dialogs,
            () => OpenDocuments().ToList(), ReloadOpen,
            Calibration, Selected?.Document.Path, () => _ws.Units, () => Bnp1Store, db: Db, setUnits: _ws.SetUnits,
            chronoDistance: () => Obt.ChronoDistance));   // OBT's chronograph distance, as Auto Fit uses it
    }

    /// <summary>The drawing's export corner icon (GRT's MainEditWin.ibg_Action "export"): the drawing image export
    /// window for the selected load's caliber; nothing when the load has no caliber.</summary>
    [RelayCommand]
    async Task ExportDrawing()
    {
        if (Selected is not { } doc || string.IsNullOrEmpty(doc.Document.GetVar("caliberfile", "cipname"))) return;
        await _dialogs.ShowExportDrawingAsync(ExportDrawingViewModel.For(doc.Document, _ws.Units, _dialogs, Opener));
    }

    /// <summary>Extras ▸ Cartridge Designer: the selected load's caliber, or a new one when no load is open.</summary>
    [RelayCommand]
    void OpenCartridgeDesigner()
    {
        if (Selected is { } doc) doc.OpenCartridgeDesigner();
        else _dialogs.ShowCartridgeDesigner(new object(), () => CartridgeDesignerViewModel.New(_dialogs, () => _ws.Units, _user, Db, _ws.SetUnits));
    }

    /// <summary>The apply warnings' "Do not show this warning again" answers (case volume, projectile length), kept in
    /// the session.</summary>
    public DbApplyPrefs DbApply { get; init; } = new();

    /// <summary>The database windows' filters: kept for the run, and with Remember my settings in the
    /// session. One for every window.</summary>
    public DbFilterPrefs DbFilters { get; init; } = new();

    /// <summary>GRT's Extras ▸ Gun Database (Ctrl+F4, toolbar): with a load open, the load's gun database (its gun
    /// selected, Use in the load); with none, the stand-alone window, so a new user can start a gun database before
    /// making a load.</summary>
    [RelayCommand]
    async Task OpenGunDbAsync()
    {
        if (Selected is { } doc) await doc.GunDbCommand.ExecuteAsync(null);
        else await _dialogs.ShowGunDbAsync(new GunDbViewModel(null, Db, _user, _dialogs, () => _ws.Units) { DbFilters = DbFilters });
    }

    /// <summary>GRT's Extras ▸ Caliber database (Ctrl+F5): the database window, needs no load.</summary>
    [RelayCommand]
    void OpenCaliberDb() => OpenDb("caliber");

    /// <summary>GRT's Extras ▸ Projectile database (Ctrl+F6).</summary>
    [RelayCommand]
    void OpenProjectileDb() => OpenDb("projectile");

    /// <summary>GRT's Extras ▸ Propellant database (Ctrl+F7).</summary>
    [RelayCommand]
    void OpenPropellantDb() => OpenDb("propellant");

    /// <summary>Extras ▸ Bring back changes…: the user picks the other copy (the GMP folder on a USB stick taken to the
    /// range, or its UserData folder); its new and changed entries, BNP1 powders, files and loads are listed, and the
    /// ticked ones come into this copy. Nothing is deleted and the other copy is only read.</summary>
    [RelayCommand]
    async Task BringBackAsync()
    {
        var title = Strings.Get("BringBack_Title");
        if (await _dialogs.OpenFolderAsync(Strings.Get("BringBack_Pick")) is not { } folder) return;
        var from = BringBack.Find(folder);
        string? problem = from == null ? Strings.Format("BringBack_NotFound", folder)
            : BringBack.SameFolder(from.UserData, _user.Folder) ? Strings.Get("BringBack_Same") : null;
        IReadOnlyList<BringBackItem> items = [];
        if (problem == null)
            try { items = BringBack.Plan(from!, _user, LoadsFolder, Bnp1Store); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
            { problem = Strings.Format("BringBack_Unreadable", e.Message); }
        if (problem == null && items.Count == 0) problem = Strings.Format("BringBack_Nothing", folder);
        if (problem != null)
        {
            await _dialogs.ShowAlertAsync(title, problem, Strings.Get("Ok"));
            return;
        }
        var vm = new BringBackViewModel(folder, items);
        if (!await _dialogs.ShowBringBackAsync(vm)) return;
        var result = BringBack.Apply(vm.Chosen, _user, Bnp1Store);
        var done = Strings.Format("BringBack_Done", result.Entries, result.Files);
        if (result.Failed.Count > 0) done += "\n\n" + Strings.Format("BringBack_Failed", string.Join("\n", result.Failed));
        await _dialogs.ShowAlertAsync(title, done, Strings.Get("Ok"));
    }

    /// <summary>Edit database's copy: the database at <paramref name="path"/> (GRT's .db, decrypted in memory, or the
    /// shipped Database folder) becomes the plain database files in
    /// the user folder (off the UI thread, with progress), and GRT's datasheet folder beside it goes into the datasheet
    /// cache; <paramref name="keep"/> first keeps a copy of the Database folder. Null when canceled, or after the
    /// reason is shown (nothing changes: SavePlainFiles removes its temp folder).</summary>
    async Task<(PlainDbCounts Counts, int Sheets)?> SavePlainAsync(string path, bool keep)
    {
        var plain = ReloadingDb.PlainFolder(_user.Folder);
        PlainDbCounts? counts = null;
        var sheets = 0;
        var sheetRoot = Datasheets.CacheRoot;
        string? reason = null;
        try
        {
            if (!await _dialogs.RunWithProgressAsync(Strings.Get("DbEdit_Title"), Strings.Get("ImportDb_Progress"), (progress, cancel) => Task.Run(() =>
                {
                    using var db = ReloadingDb.Open(path);
                    if (!db.Available) { reason = db.Reason; return; }
                    if (keep) GordonsSide.KeepCopy(plain, DateTime.Now);
                    counts = db.SavePlainFiles(plain, progress, cancel);
                    // A tester's own copy, never moved aside at start as an old import (OldImport)
                    GordonsSide.MarkEdited(plain, DateTime.Now);
                    // not canceled: the database is in by now, and a sheet is copied whole or not at all
                    sheets = Datasheet.ImportFolder(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "datasheet"), sheetRoot);
                }, cancel)))
                return null;
        }
        // a file or folder error, or a database that opens but turns out odd part-way (a table or column missing)
        catch (Exception e) when (e is not OperationCanceledException) { reason = e.Message; }
        if (counts == null)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("ImportDb_Failed", reason ?? ""));
            return null;
        }
        return (counts, sheets);
    }

    // GRT's CaliberDatabaseWin.cdiaTabs_Open: the view starts on ViewDrawingActive, which it never writes
    void OpenDb(string table) => _dialogs.ShowDbWindow(table, () =>
    {
        var vm = DbPickerViewModel.Create(Db, _user, table, _dialogs, () => _ws.Units, standalone: true, edit: DbEdit, setUnits: _ws.SetUnits,
            kolbe: table == "propellant" ? new KolbeCurve(() => Bnp1Model, () => Bnp1Store, model: this, post: _post, compare: () => CompareGrt) : null,
            filterPrefs: DbFilters);
        vm.DrawingIndex = DrawingActive;
        return vm;
    });

    /// <summary>Extras ▸ Edit database… (one for every window; kept only through a restart).</summary>
    public DbEditMode DbEdit { get; init; } = new();

    /// <summary>The app found no database at all at its start (AppArgs.NoDatabase): Edit database offers an empty one.</summary>
    public bool NoDatabase { get; init; }

    /// <summary>Extras ▸ Edit database…: on asks the password every time (a wrong one says so,
    /// nothing else), then the item is ticked and a red bar in every window says so; off says it is off. The mode edits the plain files in the user folder: when GMP runs from
    /// GRT's encrypted .db, it offers to make them from that .db, then restarts on them with the mode on.
    /// With no database at all it offers to start an empty one.</summary>
    [RelayCommand]
    async Task ToggleDbEditAsync()
    {
        if (DbEdit.KolbeOn)
        {
            DbEdit.TurnOff();
            Group?.SessionChanged?.Invoke();
            await _dialogs.ShowInfoAsync(Strings.Get("DbEdit_Off"));
            return;
        }
        var canEdit = GordonsSide.CanEdit(Db, _user.Folder);
        var plain = ReloadingDb.PlainFolder(_user.Folder);
        var startEmpty = NoDatabase && !Db.Available && !ReloadingDb.HasPlainFiles(plain);
        // a database that can't be read, or one that isn't a file to copy from
        if (!canEdit && !startEmpty && !AppShell.CanCopyForEdit(Db))
        {
            await _dialogs.ShowErrorAsync(Strings.Get("DbEdit_NeedPlain"));
            return;
        }
        if (await _dialogs.AskPasswordAsync(Strings.Get("DbEdit_Title"), Strings.Get("DbEdit_Password")) is not { } password)
            return;
        var check = DbEdit.Check;
        if (!await Task.Run(() => check(password)))
        {
            // BNP1's password unlocks only the Kolbe powders window (no copy of the database needed)
            var kolbe = DbEdit.KolbeCheck;
            if (await Task.Run(() => kolbe(password)))
            {
                DbEdit.KolbeOnly = true;
                await _dialogs.ShowInfoAsync(Strings.Get("DbEdit_KolbeOn"));
                return;
            }
            await _dialogs.ShowErrorAsync(Strings.Get("DbEdit_Wrong"));
            return;
        }
        if (!canEdit)
        {
            var question = startEmpty ? Strings.Get("DbEdit_StartEmpty") : Strings.Format("DbEdit_MakeCopy", Db.Folder ?? Path.GetFileName(Db.Source!));
            if (!await _dialogs.AskAlertAsync(Strings.Get("DbEdit_Title"), question, Strings.Get("Ok"), Strings.Get("Cancel")))
                return;
            if (startEmpty)
            {
                try
                {
                    ReloadingDb.StartEmpty(plain);
                    GordonsSide.MarkEdited(plain, DateTime.Now);   // Not moved aside at the restart (OldImport)
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
                    return;
                }
            }
            else if (await SavePlainAsync(Db.Source!, GordonsSide.WasEdited(plain)) is null) return;
            // the next start opens the plain files and keeps the mode on (LoadDrawingFlags); a Cancel of the restart
            // leaves it on too, and the database windows turn it off until then (still the .db, or none)
            DbEdit.On = true;
            Group?.SessionChanged?.Invoke();
            if (Group != null) await Group.RestartAsync();
            return;
        }
        DbEdit.On = true;
        Group?.SessionChanged?.Invoke();
    }

    [RelayCommand]
    Task About() => _dialogs.ShowAboutAsync();

    /// <summary>Help ▸ Check for new version/update..: one for the app, so every window's toolbar shows the button.</summary>
    public UpdateCheck Updates { get; init; } = new();

    /// <summary>Help ▸ Check for new version/update.. (GRT's): the update window for a newer
    /// version, else "up to date" with Show Info; GRT's error when the file can't be read.</summary>
    [RelayCommand]
    async Task CheckForUpdateAsync()
    {
        UpdateInfo info;
        try { info = await Updates.CheckAsync(); }
        catch (UpdateCheckException ex)
        {
            await _dialogs.ShowAlertAsync(Strings.Get("Update_Title"), AppShell.UpdateErrorText(ex), Strings.Get("Ok"));
            return;
        }
        if (Updates.IsAvailable) await ShowUpdateAsync();
        else if (await _dialogs.ShowUpToDateAsync(info.Version))
            await ShowUpdateWindowAsync(Strings.Format("Update_Newest", info.Version), info.Text);
    }

    /// <summary>The toolbar's "New version … is available!" button: the update window again, without reading again.</summary>
    [RelayCommand]
    Task ShowUpdateAsync() =>
        Updates.Available is { } a ? ShowUpdateWindowAsync(Updates.Caption, a.Text) : Task.CompletedTask;

    async Task ShowUpdateWindowAsync(string heading, string text)
    {
        switch (await _dialogs.ShowUpdateInfoAsync(heading, text))
        {
            case UpdateChoice.Download: await OpenLinkAsync(UpdateCheck.DownloadsUrl); break;
            case UpdateChoice.Discord: await OpenLinkAsync(DiscordUrl); break;
        }
    }

    /// <summary>At start, as GRT: asks once whether to check automatically (until answered Yes or "Do not show this
    /// anymore"), then checks at most once a day. A newer version opens the update window once (GRT only showed the
    /// toolbar button), then only the button shows it; an error shows nothing.</summary>
    public async Task UpdateCheckAtStartAsync()
    {
        if (AppShell.AsksUpdateAtStart(Updates))
        {
            var (yes, dontAsk) = await _dialogs.AskAutoUpdateCheckAsync();
            Updates.Auto = yes;
            Updates.DontAsk = dontAsk;
        }
        if (!AppShell.UpdateDue(Updates)) return;
        try { await Updates.CheckAsync(); }
        catch (UpdateCheckException) { return; }
        if (Updates.Available is not { } newer || newer.Version == Updates.Shown) return;
        Updates.Shown = newer.Version;
        await ShowUpdateAsync();
    }

    /// <summary>Help ▸ Discord and Update Check's Discord button: GMP's own server (#releases), not GRT's.
    /// The server is private, so only members get in. GRT's YouTube item is left out (GMP has no channel).
    /// Kept by this name for the menu's binding and GMP Web.</summary>
    public const string DiscordUrl = AppLinks.Discord;

    /// <summary>Help ▸ Gordon's memorial site (<see cref="AppLinks.GordonMemorial"/>).</summary>
    public const string GordonMemorialUrl = AppLinks.GordonMemorial;

    /// <summary>Where GRT's manual PDFs are looked for: doku/pdf beside the program.</summary>
    public string ManualFolder { get; init; } = Path.Combine(AppContext.BaseDirectory, "doku", "pdf");

    /// <summary>Opens a file or link in the system's default app; false when nothing could open it. Tests swap it.</summary>
    public Func<string, bool> Opener { get; init; } = SystemOpener.Open;

    /// <summary>GRT's manual in <paramref name="folder"/>: the newest grt-manual-*-&lt;lang&gt;.pdf, else the newest
    /// English one, else null.</summary>
    public static string? FindManual(string folder, string lang)
    {
        if (!Directory.Exists(folder)) return null;
        string? Newest(string l) => Directory.EnumerateFiles(folder, "grt-manual-*.pdf")
            .Where(p => Path.GetFileNameWithoutExtension(p).EndsWith("-" + l, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => Path.GetFileName(p), StringComparer.Ordinal)
            .FirstOrDefault();
        return Newest(lang.ToLowerInvariant()) ?? Newest("en");
    }

    string? Manual() => FindManual(ManualFolder, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

    /// <summary>The Help ▸ Documentation (PDF) item shows only when doku/pdf exists beside the program: no zip ships
    /// a manual, so the item would otherwise be grayed out for every user with nothing saying why.</summary>
    public bool HasManualFolder => Directory.Exists(ManualFolder);

    /// <summary>GRT's Help ▸ Documentation (PDF), Shift+F1: the manual in the user's language, English otherwise.
    /// Disabled when the folder holds no manual PDF (hidden without the folder, HasManualFolder).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenManual))]
    Task OpenManualAsync() => Manual() is { } pdf ? OpenLinkAsync(pdf) : Task.CompletedTask;
    bool CanOpenManual() => Manual() != null;

    /// <summary>GRT's Help link items: opens the link (or file) in the system's browser/viewer.</summary>
    [RelayCommand]
    async Task OpenLinkAsync(string target)
    {
        if (!Opener(target)) await _dialogs.ShowErrorAsync(Strings.Format("Help_OpenFailed", target));
    }

    /// <summary>Save and Save as.. are grayed out with no tab open (there is nothing to save).</summary>
    [RelayCommand(CanExecute = nameof(HasSelected))]
    async Task SaveAsync() { if (Selected != null) await SaveAsync(Selected, saveAs: false); }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    async Task SaveAsAsync() { if (Selected != null) await SaveAsync(Selected, saveAs: true); }

    readonly SemaphoreSlim _saveGate = new(1, 1);

    /// <summary>True when saved. A failed save leaves the file and the document's state untouched.</summary>
    public async Task<bool> SaveAsync(DocumentViewModel tab, bool saveAs)
    {
        CommitPendingEdit?.Invoke();
        var doc = tab.Document;
        var path = doc.Path;
        // A copy saves straight to its place next to the source, unless a file got there.
        if (!saveAs && path == null && doc.CopyPath is { } target && !File.Exists(target)) path = target;
        if (saveAs || path == null)
        {
            path = await _dialogs.SaveLoadAsync(doc.Caption + GrtLoadFile.ExtensionOf(path ?? doc.CopyPath), LoadStart(path ?? doc.CopyPath));
            RememberLoadFolder(path);
        }
        if (path == null) return false;
        // two tabs on one file would overwrite each other's saves
        if (_ws.FindPath(path) is { } other && other != doc)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveOpenInTab", path));
            return false;
        }
        // The file is written off the UI thread; one save at a time, so two quick Ctrl+S never race
        string? failed = null;
        await _saveGate.WaitAsync();
        try
        {
            await GrtLoadFile.SaveAsync(doc, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            failed = e.Message;
        }
        finally
        {
            _saveGate.Release();
        }
        if (failed != null)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, failed));
            return false;
        }
        tab.RefreshHeader();
        RefreshCommand.NotifyCanExecuteChanged();
        ShowOnDiskCommand.NotifyCanExecuteChanged();
        Remember(path);
        OnPropertyChanged(nameof(Title));
        _host?.FileSaved(doc);
        Group?.SessionChanged?.Invoke();
        return true;
    }

    /// <summary>Refresh: the selected load as last saved, in the same tab. Unsaved changes are asked
    /// about first; an unreadable file shows the open error and the load stays as it is.</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    async Task RefreshAsync()
    {
        if (Selected is not { } tab) return;
        CommitPendingEdit?.Invoke();
        var doc = tab.Document;
        if (doc.Changed && !await _dialogs.ConfirmAsync(Strings.Format("Refresh_Confirm", doc.Caption), Strings.Get("Refresh_Yes")))
            return;
        try
        {
            GrtLoadFile.Reload(doc);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or System.Xml.XmlException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_OpenFailed", doc.Path!, e.Message));
            return;
        }
        tab.RefreshHeader();
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        await TellRestoredFieldsAsync(doc);
    }

    /// <summary>GRT leaves out GMP's own fields when it saves a load; GMP puts them back from the "GMP fields"
    /// note on open. Say which ones came back, so the user knows to save.</summary>
    async Task TellRestoredFieldsAsync(LoadDocument? doc)
    {
        if (doc?.TakeRestoredFields() is not { Count: > 0 } fields) return;
        await _dialogs.ShowAlertAsync(Strings.Get("GmpFields_Title"),
            Strings.Format("GmpFields_Restored", doc.Caption, string.Join(", ", fields)), Strings.Get("Ok"));
    }

    bool CanRefresh() => Selected?.Document.Path != null;

    /// <summary>File tab ▸ Create copy: the load without its attachments in a new unsaved tab, "name (n+1)".</summary>
    [RelayCommand]
    void CreateCopy(DocumentViewModel? tab) => AddCopy(tab, withAppendix: false);

    /// <summary>File tab ▸ Create copy (with attachments): the same with the appendix tabs.</summary>
    [RelayCommand]
    void CreateCopyWithAttachments(DocumentViewModel? tab) => AddCopy(tab, withAppendix: true);

    void AddCopy(DocumentViewModel? tab, bool withAppendix)
    {
        if (tab == null) return;
        CommitPendingEdit?.Invoke();
        var copy = tab.Document.CreateCopy(withAppendix, _ws.Documents);
        Adopt(() =>
        {
            _ws.Add(copy);
            return copy;
        });
    }

    /// <summary>Shows a file in the system's file manager. Tests swap it.</summary>
    public Action<string> ShowFile { get; init; } = LoadFolder.Show;

    /// <summary>File tab ▸ Show file on disk: the load's file selected in Finder/Explorer (its folder on Linux).
    /// Disabled for a load never saved.</summary>
    [RelayCommand(CanExecute = nameof(CanShowOnDisk))]
    void ShowOnDisk(DocumentViewModel? tab)
    {
        if (tab?.Document.Path is { } path) ShowFile(path);
    }
    static bool CanShowOnDisk(DocumentViewModel? tab) => tab?.Document.Path != null;

    [RelayCommand]
    async Task CloseTabAsync(DocumentViewModel? tab)
    {
        if (tab == null) return;
        // its Cartridge Designer first: a Save there writes into the load, which is then asked about
        if (!await _dialogs.ConfirmTabDesignerAsync(tab) || !await ConfirmCloseAsync(tab)) return;
        _dialogs.CloseTabDesigner(tab);
        _ws.Close(tab.Document);
    }

    async Task<bool> ConfirmCloseAsync(DocumentViewModel tab)
    {
        CommitPendingEdit?.Invoke();
        if (!tab.Document.Changed) return true;
        return await _dialogs.AskSaveChangesAsync(tab.Document.Caption) switch
        {
            SaveChoice.Save => await SaveAsync(tab, saveAs: false),
            SaveChoice.Discard => true,
            _ => false,
        };
    }

    /// <summary>Quit: asks for every changed document; false as soon as one is canceled.</summary>
    public async Task<bool> ConfirmCloseAllAsync()
    {
        foreach (var tab in Tabs.ToList())
            if (!await ConfirmCloseAsync(tab)) return false;
        return true;
    }

    [RelayCommand]
    void InvokePlugin(PluginItem? item)
    {
        if (item != null) _host?.Invoke(item.FullId);
    }

    public void Dispose()
    {
        if (_bnp1Store != null) _bnp1Store.Changed -= OnBnp1StoreChanged;
        _ws.Switched -= OnSwitched;
        _ws.Closed -= OnClosed;
        _ws.DataChanged -= OnDataChanged;
        DisposeWindows();
        foreach (var t in Tabs)
        {
            t.PropertyChanged -= OnTabChanged;
            t.Dispose();
        }
    }
}
