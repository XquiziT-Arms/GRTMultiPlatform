// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using Grt.App.Services;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>What an <see cref="AppShell"/> needs from the program that hosts it: GMP's main window (one workspace, its
/// tabs on the UI thread) or GMP Web's AppState (a workspace per load, each behind its own lock).</summary>
public interface IAppShellHost
{
    /// <summary>Runs <paramref name="apply"/> on every open load's view model, where that view model may be changed.</summary>
    void ForEachTab(Action<DocumentViewModel> apply);

    /// <summary>The engine settings the open loads compute with.</summary>
    Settings Settings { get; }

    /// <summary>New engine settings for every open load (each recomputes).</summary>
    void UseSettings(Settings settings);

    /// <summary>The load whose model the Model panel shows while "Model applies to: This tab only" is on (the selected
    /// tab); null = none, and This tab only then changes no load.</summary>
    DocumentViewModel? CurrentTab => null;

    /// <summary>The tab's own model, null when it computes with the shared settings.</summary>
    ModelChoice? ModelOf(DocumentViewModel tab) => null;

    /// <summary>Gives the tab its own model (null: the shared settings again); only that load recomputes.</summary>
    void SetModel(DocumentViewModel tab, ModelChoice? model) { }
}

/// <summary>The main window's logic that is not about windows: the View menu's session
/// values with their defaults, how they reach every tab and the engine, how they are kept in the session, and the
/// small rules of the File, View, Extras and Help menus. GMP's MainWindowViewModel is the Avalonia side over it; GMP Web's
/// AppState hosts the same class, so both follow one copy.</summary>
public sealed partial class AppShell : ObservableObject
{
    readonly IAppShellHost _host;

    public AppShell(IAppShellHost host) => _host = host;

    /// <summary>View → Dimensioning and Values table: the cartridge drawing's dimension lines and values table
    /// (GRT's ViewDrawingDimensioning / ViewDrawingDimensionsTable), kept in the session.</summary>
    [ObservableProperty] bool _dimensioning = true;
    [ObservableProperty] bool _valuesTable = true;

    /// <summary>View ▸ Cartridge Drawing ▸ 3D-effect and Glow/Shadow effect (GRT's ViewDrawingEffect3D /
    /// ViewDrawingEffectGlow, off by default; Glow draws only with 3D), kept in the session.</summary>
    [ObservableProperty] bool _effect3D;
    [ObservableProperty] bool _glow;

    /// <summary>View → Propellant graph: the propellant chart beside the result summary (GRT's
    /// ViewDiagramShowPropellantGraph, off in GRT, on here by default), kept in the session.</summary>
    [ObservableProperty] bool _propellantGraph = true;

    /// <summary>The results' yellow caution line: there at every program start, until its ×. Never kept in the
    /// session.</summary>
    [ObservableProperty] bool _cautionLine = true;

    /// <summary>View → Inspector / Tool Tips: the info line above the panels with the help of the
    /// property row under the mouse; off hides the line and gives its room to the panels. On by default, kept in the
    /// session (GMP's own, GRT's line is always there).</summary>
    [ObservableProperty] bool _inspector = true;

    /// <summary>View → Mono icons: GRT's black-and-white toolbar pictures instead of the colored ones (GRT's
    /// ViewMonoIcons, off by default), kept in the session.</summary>
    [ObservableProperty] bool _monoIcons;

    /// <summary>View ▸ Expert mode: GRT's three input lists and the cartridge drawing; off is GRT's compact
    /// arrangement, one list with the main values (GRT's ViewExpertMode, on in Gordon's cfg). For every tab at once
    /// and kept in the session.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownPanels), nameof(IsResultsLeft), nameof(IsResultsMiddle), nameof(IsResultsRight))]
    bool _expertMode = true;

    partial void OnExpertModeChanged(bool value)
    {
        _host.ForEachTab(t => t.Compact = !value);
        PushPanels();
    }

    /// <summary>Extras ▸ BNP1 model: the optional second interior-ballistics model (off = GRT's). Switching replaces the
    /// engine settings, which recomputes every open document. Not kept: every start is Gordon's model.</summary>
    [ObservableProperty] bool _bnp1Model;

    /// <summary>The BNP1 powder store BNP1 mode looks powders up in; null = no powder is known in BNP1 mode.</summary>
    public Bnp1PowderStore? Bnp1Store { get; set; }

    /// <summary>Extras ▸ Compare with GRT: in BNP1 mode the main result also shows GRT's answer for the same load (dashed
    /// chart curves, a GRT column). Off at every start; with BNP1 mode off the choice is kept and ignored.</summary>
    [ObservableProperty] bool _compareGrt;

    /// <summary>Extras ▸ BNP1 heat loss: how much of P-Max's barrel heat loss BNP1 mode uses, from 0 (none, closest to
    /// Gordon's Reloading Tool) to 1 (P-Max, the default). Kept in the session.</summary>
    [ObservableProperty] double _bnp1HeatLoss = 1;

    partial void OnBnp1HeatLossChanging(double value)
    {
        if (!(value >= 0 && value <= 1)) throw new ArgumentOutOfRangeException(nameof(value), value, "The BNP1 heat loss is from 0 to 1.");
    }

    partial void OnBnp1HeatLossChanged(double value) => ModelChanged();

    /// <summary>Extras ▸ BNP1 covolume: on (the default) is P-Max's Noble-Abel covolume, 0.92 cm³/g; off is the ideal-gas
    /// baseline, the burnt powder keeping its grains' own volume (the gas law of Gordon's Reloading Tool). Kept in the session.</summary>
    [ObservableProperty] bool _bnp1Covolume = true;

    partial void OnBnp1CovolumeChanged(bool value) => ModelChanged();

    partial void OnBnp1ModelChanged(bool value) => ModelChanged();

    partial void OnCompareGrtChanged(bool value) => ModelChanged();

    /// <summary>The Model panel's "Model applies to": false is All load tabs, one model for
    /// every tab and window; true (the default; a load saved in Kolbe's model opened in Gordon's under All load tabs) is
    /// This tab only, each load tab keeps its own model and Kolbe options, the panel and the toolbar's Model button show
    /// the selected tab's, and a change changes only that tab. Kept in the session and the same in every window
    /// (MainWindows.SyncPrefs, which leaves the model itself alone while this is on).</summary>
    [ObservableProperty] bool _modelPerTab = true;

    partial void OnModelPerTabChanged(bool value)
    {
        if (value)
        {
            var m = Choice;   // every tab ran the shared model: each keeps it as its own
            _host.ForEachTab(t => Give(t, m));
        }
        else
        {
            // back to All load tabs: every tab takes the current tab's model (the panel shows it), no prompt
            ApplyModelSettings();
            _host.ForEachTab(t =>
            {
                _host.SetModel(t, null);
                t.Bnp1Mode = Bnp1Model;
                t.CompareGrt = CompareGrt;
            });
        }
    }

    /// <summary>The model and Kolbe options the Model panel shows (with This tab only, the current tab's).</summary>
    public ModelChoice Choice => new(Bnp1Model ? InteriorModel.Bnp1 : InteriorModel.Grt, CompareGrt, Bnp1HeatLoss, Bnp1Covolume);

    /// <summary>True while the panel's values are only being shown for another tab (<see cref="ShowTab"/>,
    /// <see cref="ShowChoice"/>): nothing is applied, and the window opens no heat loss choices.</summary>
    public bool ShowingTab { get; private set; }

    /// <summary>The model switch, Compare, heat loss or covolume changed: for every tab (All load tabs), or for the
    /// current tab only (This tab only), which keeps it in its load.</summary>
    void ModelChanged()
    {
        if (ShowingTab) return;
        if (!ModelPerTab)
        {
            _host.ForEachTab(t => { t.Bnp1Mode = Bnp1Model; t.CompareGrt = CompareGrt; });
            ApplyModelSettings();
            return;
        }
        if (_host.CurrentTab is { } tab)
        {
            Give(tab, Choice);
            if (Bnp1Store != null) Bnp1Store.SeedSettings = Choice.Apply(_host.Settings);
        }
    }

    /// <summary><paramref name="tab"/> runs <paramref name="m"/> on its own and its load keeps it.</summary>
    void Give(DocumentViewModel tab, ModelChoice m)
    {
        if (m.Model == InteriorModel.Bnp1 && !Bnp1Startup.Available) m = m with { Model = InteriorModel.Grt };   // hidden: Gordon's
        tab.Bnp1Mode = m.Model == InteriorModel.Bnp1;
        tab.CompareGrt = m.CompareGrt;
        _host.SetModel(tab, m);
        LoadModel.WriteQuiet(tab.Document, m);
        tab.Bnp1Panel.ShowSettings();   // the note "calibrated with ..." at once, as with All load tabs
    }

    /// <summary>With This tab only, the panel and the Model button show <paramref name="tab"/>'s model (the
    /// selected tab changed); nothing else changes.</summary>
    public void ShowTab(DocumentViewModel? tab)
    {
        if (!ModelPerTab || tab == null) return;
        ShowChoice(_host.ModelOf(tab) ?? Choice);
    }

    /// <summary>Puts <paramref name="m"/> in the panel's values without applying it to any load.</summary>
    public void ShowChoice(ModelChoice m)
    {
        ShowingTab = true;
        try
        {
            Bnp1Model = m.Model == InteriorModel.Bnp1;
            CompareGrt = m.CompareGrt;
            Bnp1HeatLoss = m.Bnp1HeatLoss;
            Bnp1Covolume = m.Bnp1Covolume;
        }
        finally { ShowingTab = false; }
    }

    /// <summary>The one place the model switch, Compare with GRT, the heat loss and the covolume become engine settings, so
    /// they cannot drift apart; recomputes every open document when something changed.</summary>
    void ApplyModelSettings()
    {
        var model = Bnp1Model ? InteriorModel.Bnp1 : InteriorModel.Grt;
        var now = _host.Settings;
        if (now.Model == model && now.CompareGrt == CompareGrt && now.Bnp1HeatLoss == Bnp1HeatLoss && now.Bnp1Covolume == Bnp1Covolume) return;   // another window already switched
        var settings = now with
        {
            Model = model, CompareGrt = CompareGrt, Bnp1HeatLoss = Bnp1HeatLoss, Bnp1Covolume = Bnp1Covolume, Bnp1Powder = Bnp1Store is { } s ? s.Resolve : null,
        };
        if (Bnp1Store != null) Bnp1Store.SeedSettings = settings;
        _host.UseSettings(settings);
        _host.ForEachTab(t => t.Bnp1Panel.ShowSettings());   // the note "calibrated with ..." at once, also for a load that cannot run
    }

    /// <summary>View ▸ Show property fields ▸ in Expert mode and in compact: each mode keeps its own panels (GRT's
    /// ViewFieldArrangement / ViewFieldArrangementCompact). For every tab and kept in the session.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownPanels))]
    Panels _expertPanels = Panels.ExpertLayout;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownPanels))]
    Panels _compactPanels = Panels.CompactLayout;

    partial void OnExpertPanelsChanged(Panels value) => PushPanels();
    partial void OnCompactPanelsChanged(Panels value) => PushPanels();

    /// <summary>The panels shown now, from the current mode's set (the submenu's check marks).</summary>
    public Panels ShownPanels => ExpertMode ? ExpertPanels : CompactPanels;

    void PushPanels() => _host.ForEachTab(t => (t.Panels, t.Splits) = (ShownPanels, ShownSplits));

    /// <summary>The pane splits each mode keeps (GRT's ViewFieldArrangement / ViewFieldArrangementCompact): a dragged
    /// splitter sets them for every tab and window; kept in the session.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsResultsLeft), nameof(IsResultsMiddle), nameof(IsResultsRight))]
    PaneSplits _expertSplits = PaneSplits.Default;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsResultsLeft), nameof(IsResultsMiddle), nameof(IsResultsRight))]
    PaneSplits _compactSplits = PaneSplits.Default;

    /// <summary>View ▸ Results & diagram ▸ Column (ours): the radio marks for the current mode.</summary>
    public bool IsResultsLeft => ShownSplits.ResultsAt == PaneSplits.ResultsLeft;
    public bool IsResultsMiddle => ShownSplits.ResultsAt == PaneSplits.ResultsMiddle;
    public bool IsResultsRight => ShownSplits.ResultsAt == PaneSplits.ResultsRight;

    /// <summary>View ▸ Results & diagram ▸ Column: the current mode's results column moves; the widths stay with their columns,
    /// View ▸ Reset Window Positions puts it back on the right.</summary>
    public void PlaceResults(int at)
    {
        if (at is < PaneSplits.ResultsLeft or > PaneSplits.ResultsRight) return;
        KeepSplits(ShownSplits with { ResultsAt = at });
    }

    partial void OnExpertSplitsChanged(PaneSplits value) => PushPanels();
    partial void OnCompactSplitsChanged(PaneSplits value) => PushPanels();

    public PaneSplits ShownSplits => ExpertMode ? ExpertSplits : CompactSplits;

    /// <summary>A splitter was dragged in a tab: the current mode keeps the new splits.</summary>
    public void KeepSplits(PaneSplits splits)
    {
        if (ExpertMode) ExpertSplits = splits;
        else CompactSplits = splits;
    }

    /// <summary>View ▸ Reset Window Positions: the panes go back to their default sizes too.</summary>
    public void ResetSplits() => (ExpertSplits, CompactSplits) = (PaneSplits.Default, PaneSplits.Default);

    /// <summary>GRT's Arrangement_AutoRemoveInsert: a shown panel is removed, a hidden one inserted.</summary>
    public void TogglePanel(Panels panel)
    {
        if (ExpertMode) ExpertPanels ^= panel;
        else CompactPanels ^= panel;
    }

    /// <summary>View ▸ Show Arrangement Selection Window at Startup (GRT's ViewExpertModeFirstChoose, on in Gordon's
    /// cfg): the start asks for compact or expert. Kept in the session.</summary>
    [ObservableProperty] bool _arrangementAtStartup = true;

    /// <summary>View ▸ Explain the "user verified" boxes (ours): the note shown when a load is opened with values not
    /// verified yet, and once a new load has its components. "Don't show this again" turns it off. Kept in the session.</summary>
    [ObservableProperty] bool _verifyNotice = true;

    /// <summary>View ▸ Results &amp; diagram ▸ p/l or p/t: the results chart's x axis, bullet path or time (GRT's
    /// ViewDiagramMode 0 / 1), for every tab at once and kept in the session. The chart's own p/x button sets it too.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTravelAxis), nameof(IsTimeAxis))]
    ChartAxis _diagramMode = ChartAxis.Travel;

    public bool IsTravelAxis => DiagramMode == ChartAxis.Travel;
    public bool IsTimeAxis => DiagramMode == ChartAxis.Time;

    partial void OnDiagramModeChanged(ChartAxis value) => _host.ForEachTab(t => t.Axis = value);

    /// <summary>The Drawing pane's Cartridge | Chamber tab, GRT's pref ViewDrawingActive: 0 the cartridge, 1 the
    /// chamber panel (RenderCaliber_Chamber).</summary>
    [ObservableProperty] int _drawingActive;

    partial void OnDrawingActiveChanged(int value)
    {
        if (value is < 0 or > 1) DrawingActive = Math.Clamp(value, 0, 1);   // GRT: clamp(pref, 0..1)
    }

    /// <summary>The Results ladder strip's ▤▲/▼ order for every tab at once, kept in the session like
    /// DiagramMode (GRT keeps it nowhere). The strip's own button sets it too.</summary>
    [ObservableProperty] bool _ladderDescending;

    partial void OnLadderDescendingChanged(bool value) => _host.ForEachTab(t => t.LadderDescending = value);

    /// <summary>The results diagram menu's trace overlay toggles (GRT's prefs DiagramCurvePtcHermite and
    /// DiagramCurvePtcTimeCalibration) for every tab at once, kept in the session.</summary>
    [ObservableProperty] bool _traceHermite;
    [ObservableProperty] bool _traceCalibrate;

    partial void OnTraceHermiteChanged(bool value) => _host.ForEachTab(t => t.TraceHermite = value);

    partial void OnTraceCalibrateChanged(bool value) => _host.ForEachTab(t => t.TraceCalibrate = value);

    /// <summary>View ▸ Results &amp; diagram ▸ Configure view of the result values: GRT's summary heading
    /// (ViewResultsTitleSummaryConfig) and lists of the result values (ViewResultsValueConfig), for every tab at once
    /// and kept in the session. Blank is GRT's default.</summary>
    [ObservableProperty] string? _resultsSummary;
    [ObservableProperty] string? _resultsLists;

    partial void OnResultsSummaryChanged(string? value) => _host.ForEachTab(t => t.ResultsSummary = value);

    partial void OnResultsListsChanged(string? value) => _host.ForEachTab(t => t.ResultsLists = value);

    /// <summary>A new tab takes the app-wide values (MainWindowViewModel.AddTab).</summary>
    public void Configure(DocumentViewModel tab)
    {
        tab.Axis = DiagramMode;
        tab.LadderDescending = LadderDescending;
        tab.TraceHermite = TraceHermite;
        tab.TraceCalibrate = TraceCalibrate;
        tab.Compact = !ExpertMode;
        tab.Bnp1Store = Bnp1Store;
        tab.Bnp1Mode = Bnp1Model;
        tab.CompareGrt = CompareGrt;
        tab.Panels = ShownPanels;
        tab.Splits = ShownSplits;
        tab.ResultsSummary = ResultsSummary;
        tab.ResultsLists = ResultsLists;
        // With This tab only a tab keeps the model it already has (moved from another window), else the one its
        // load remembers, else the current tab's (the panel's); with All load tabs a remembered model is ignored
        if (ModelPerTab) Give(tab, _host.ModelOf(tab) ?? LoadModel.Read(tab.Document.Snapshot()) ?? Choice);
    }

    /// <summary>The values from the last session; a session without them (older file) has GMP's defaults.</summary>
    public void Load(LastOpen session)
    {
        Dimensioning = session.Dimensioning ?? true;
        ValuesTable = session.ValuesTable ?? true;
        Effect3D = session.Effect3D ?? false;
        Glow = session.Glow ?? false;
        PropellantGraph = session.PropellantGraph ?? true;
        Inspector = session.Inspector ?? true;
        MonoIcons = session.MonoIcons;
        ExpertMode = session.ExpertMode ?? true;
        // Every start is Gordon's model alone, Compare off; a session saved in Kolbe's model is not restored
        Bnp1Model = false;
        CompareGrt = false;
        Bnp1HeatLoss = Bnp1Startup.HeatLoss(session);
        Bnp1Covolume = Bnp1Startup.Covolume(session);
        ModelPerTab = session.ModelPerTab != false;   // after the model: This tab only gives the open tabs the session's
        ArrangementAtStartup = session.ArrangementAtStartup ?? true;
        VerifyNotice = session.VerifyNotice ?? true;
        ExpertPanels = session.ExpertPanels is { } ep ? (Panels)ep & Panels.All : Panels.ExpertLayout;
        CompactPanels = session.CompactPanels is { } cp ? (Panels)cp & Panels.All : Panels.CompactLayout;
        ExpertSplits = PaneSplits.Checked(session.ExpertSplits);
        CompactSplits = PaneSplits.Checked(session.CompactSplits);
        DiagramMode = session.DiagramMode == 1 ? ChartAxis.Time : ChartAxis.Travel;
        DrawingActive = Math.Clamp(session.DrawingActive ?? 0, 0, 1);
        LadderDescending = session.LadderDescending == true;
        TraceHermite = session.TraceHermite == true;
        TraceCalibrate = session.TraceCalibrate == true;
        ResultsSummary = session.ResultsSummary;
        ResultsLists = session.ResultsLists;
    }

    /// <summary><paramref name="session"/> with these values, as the session file keeps them (a default is often left out).</summary>
    public LastOpen Save(LastOpen session) => session with
    {
        Dimensioning = Dimensioning, ValuesTable = ValuesTable, Effect3D = Effect3D ? true : null, Glow = Glow ? true : null,
        PropellantGraph = PropellantGraph, Inspector = Inspector ? null : false, MonoIcons = MonoIcons,
        DiagramMode = DiagramMode == ChartAxis.Time ? 1 : 0, DrawingActive = DrawingActive == 1 ? 1 : null,
        LadderDescending = LadderDescending ? true : null, TraceHermite = TraceHermite ? true : null,
        TraceCalibrate = TraceCalibrate ? true : null, ResultsSummary = Pref(ResultsSummary), ResultsLists = Pref(ResultsLists),
        ExpertMode = ExpertMode, Bnp1Model = null, CompareGrt = null,   // Never restored, so not kept
        Bnp1HeatLoss = Bnp1HeatLoss == 1 ? null : Bnp1HeatLoss, Bnp1Covolume = Bnp1Covolume ? null : false, ModelPerTab = ModelPerTab ? null : false, ArrangementAtStartup = ArrangementAtStartup,
        VerifyNotice = VerifyNotice ? null : false,
        ExpertPanels = (int)ExpertPanels, CompactPanels = (int)CompactPanels, ExpertSplits = ExpertSplits, CompactSplits = CompactSplits,
    };

    static string? Pref(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary>File ▸ Last opened..'s text for <paramref name="path"/> in <paramref name="list"/>: the file name, with its
    /// folder when another entry has the same name (GMP's menu doubles a '_' on top, see RecentFile.MenuText).</summary>
    public static string RecentLabel(IReadOnlyList<string> list, string path)
    {
        var name = Path.GetFileName(path);
        var same = list.Count(q => string.Equals(Path.GetFileName(q), name, RecentFiles.PathComparison)) > 1;
        var folder = Path.GetFileName(Path.GetDirectoryName(path) ?? "");
        return same && folder.Length > 0 ? $"{name} ({folder})" : name;
    }

    /// <summary>Where a tab dragged from <paramref name="from"/> to <paramref name="to"/> goes in a row of
    /// <paramref name="count"/>: the place kept in the row, or null when nothing moves.</summary>
    public static int? MoveTarget(int from, int to, int count)
    {
        to = Math.Clamp(to, 0, count - 1);
        return from < 0 || from == to ? null : to;
    }

    /// <summary>GRT's ProjectFile.Changed: the saved loads (in order) are no longer the project's list. Unsaved loads have
    /// no file, so they are not part of a project.</summary>
    public static bool ProjectChanged(IEnumerable<string> saved, IEnumerable<string> items) =>
        !saved.Select(FullPath).SequenceEqual(items.Select(FullPath), PathComparer);

    static readonly StringComparer PathComparer = StringComparer.FromComparison(RecentFiles.PathComparison);

    /// <summary>The full path, or the path as written when it can't be made full.</summary>
    public static string FullPath(string path)
    {
        try { return Path.GetFullPath(path); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return path; }
    }

    /// <summary>View ▸ Change GUI language..'s choice: false when the language file can't be read (GRT's
    /// Alert_ChangeLanguageFailed, the choice stays); else the choice is made, to be kept in the session.</summary>
    public static bool ChooseLanguage(GuiLanguages languages, string? code)
    {
        if ((code ?? "en") != "en" && languages.TryLoad(code!) == null)
        {
            languages.ShowChoice();
            return false;
        }
        languages.Choose(code);
        return true;
    }

    /// <summary>GRT's restart question after a language change, in the new language, with Restart now (default) and Later
    /// in place of its OK.</summary>
    public static (GrtAlert Alert, string Restart, string Later) LanguageChanged(GuiLanguages languages, string? code)
    {
        code ??= "en";
        var a = languages.Alert(code, "Alert_LanguageChanged");
        return (a with { Message = a.Message.Replace("{lang}", GuiLanguages.Label(code)) },
            languages.Own(code, "Cmd_RestartNow"), languages.Own(code, "Cmd_Later"));
    }

    /// <summary>Extras ▸ Edit database… on a database that can't be edited: true when it is Gordon's Reloading Tool's own
    /// file or the database that ships with the app, which GMP offers to copy to the plain files (DbEdit_MakeCopy);
    /// false when there is nothing to copy from.</summary>
    public static bool CanCopyForEdit(ReloadingDb db) =>
        db.Available && (db.Folder is { } folder ? Directory.Exists(folder) : File.Exists(db.Source));

    /// <summary>The update check's error text: no connection or a timeout (the exception wraps the network error) says so;
    /// an HTTP error or a file that isn't an update file names what went wrong.</summary>
    public static string UpdateErrorText(UpdateCheckException ex) =>
        ex.InnerException is null ? Strings.Format("Update_ErrorServer", ex.Message) : Strings.Get("Update_Error");

    /// <summary>The start's question whether to check automatically is asked until answered Yes or "Do not show this anymore".</summary>
    public static bool AsksUpdateAtStart(UpdateCheck updates) => !updates.Auto && !updates.DontAsk;

    /// <summary>The start's silent check: on when checking automatically, at most once a day.</summary>
    public static bool UpdateDue(UpdateCheck updates) => updates.Auto && UpdateInfo.IsDue(updates.LastCheck, updates.Now());
}
