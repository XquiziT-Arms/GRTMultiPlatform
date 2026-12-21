// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>The project a window shows (GRT's MainEditWin.ProjectFile): its file and the tab paths last saved or read.</summary>
public sealed record ProjectLink(string Path, IReadOnlyList<string> Items);

/// <summary>File ▸ New Window / Open to new window / Close / Change window / Quit and the five project items.</summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>All main windows; null for a lone view model (tests, designer).</summary>
    public MainWindows? Group { get; }

    internal Workspace Workspace => _ws;

    /// <summary>Documents added from this window whose Switched post has not run yet.</summary>
    readonly HashSet<LoadDocument> _claimed = new();

    /// <summary>Set by the window: its outer rectangle and maximized flag, for the project file and the session.</summary>
    public Func<WindowRect>? Placement { get; set; }

    void InitWindows()
    {
        Tabs.CollectionChanged += OnTabsChanged;
        if (Group != null) Group.CountChanged += OnWindowCountChanged;
    }

    void DisposeWindows()
    {
        Tabs.CollectionChanged -= OnTabsChanged;
        if (Group != null) Group.CountChanged -= OnWindowCountChanged;
    }

    void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnProjectStateChanged();
    }

    void OnWindowCountChanged()
    {
        CloseWindowCommand.NotifyCanExecuteChanged();
        ChangeWindowCommand.NotifyCanExecuteChanged();
    }

    internal bool Owns(LoadDocument d) => _claimed.Contains(d) || Tabs.Any(t => t.Document == d);

    /// <summary>Whether a Switched document without a tab gets one here: the window it was opened in, else the active one.</summary>
    bool Takes(LoadDocument d) => Group == null || (Group.OwnerOf(d) is { } owner ? owner == this : Group.Active == this);

    /// <summary>Only the active window follows the workspace's on-top document to an existing tab: closing a tab must
    /// not change another window's selection.</summary>
    bool FollowsOnTop => Group == null || Group.Active == this;

    /// <summary>Adds a document from this window (New, Open, copies). A file already open in another window is shown
    /// there instead, and that window comes to the front.</summary>
    LoadDocument Adopt(Func<LoadDocument> add)
    {
        var doc = Group == null ? add() : Group.As(this, add);
        if (Group?.OwnerOf(doc) is { } owner && owner != this) owner.Reveal(doc);
        else if (Tabs.All(t => t.Document != doc)) _claimed.Add(doc);
        return doc;
    }

    void Reveal(LoadDocument? doc)
    {
        if (Tabs.FirstOrDefault(t => t.Document == doc) is { } tab) Selected = tab;
        Group?.Activate(this);
        Group?.Front?.Invoke(this);
    }

    /// <summary>True while nothing is (about to be) open here.</summary>
    internal bool IsEmpty => Tabs.Count == 0 && _claimed.Count == 0;

    /// <summary>A new window's view model: the same services and the same shared prefs objects.</summary>
    internal MainWindowViewModel Sibling()
    {
        var vm = new MainWindowViewModel(_ws, _dbTask, _user, _dialogs, _post, _host, Group)
        {
            LoadsFolder = LoadsFolder, Datasheets = Datasheets, ManualFolder = ManualFolder, Opener = Opener, ShowFile = ShowFile,
            Recent = Recent, RecentProjects = RecentProjects, UnitConverter = UnitConverter, BlackPowder = BlackPowder, BurnRate = BurnRate,
            ShotGroups = ShotGroups, Obt = Obt, Ballistic = Ballistic, ExportDiagram = ExportDiagram, SynthPrefs = SynthPrefs, DbApply = DbApply, DbFilters = DbFilters,
            ExportResultsPrefs = ExportResultsPrefs, ColorPresets = ColorPresets, FindPrefs = FindPrefs, Languages = Languages,
            Updates = Updates, DbEdit = DbEdit, NoDatabase = NoDatabase, Translate = Translate, Bnp1Store = Bnp1Store, Calibration = Calibration,
        };
        foreach (var name in new[] { nameof(Dimensioning), nameof(ValuesTable), nameof(Effect3D), nameof(Glow), nameof(PropellantGraph), nameof(CautionLine), nameof(Inspector), nameof(MonoIcons),
                     nameof(DiagramMode), nameof(DrawingActive), nameof(LadderDescending), nameof(TraceHermite), nameof(TraceCalibrate), nameof(ResultsSummary), nameof(ResultsLists), nameof(ExpertMode), nameof(ModelPerTab), nameof(Bnp1Model), nameof(CompareGrt), nameof(Bnp1HeatLoss), nameof(Bnp1Covolume),
                     nameof(ArrangementAtStartup), nameof(VerifyNotice), nameof(ExpertPanels), nameof(CompactPanels), nameof(ExpertSplits), nameof(CompactSplits) })
            vm.CopyPref(this, name);
        return vm;
    }

    internal void CopyPref(MainWindowViewModel from, string name)
    {
        switch (name)
        {
            case nameof(Dimensioning): Dimensioning = from.Dimensioning; break;
            case nameof(ValuesTable): ValuesTable = from.ValuesTable; break;
            case nameof(Effect3D): Effect3D = from.Effect3D; break;
            case nameof(Glow): Glow = from.Glow; break;
            case nameof(PropellantGraph): PropellantGraph = from.PropellantGraph; break;
            case nameof(CautionLine): CautionLine = from.CautionLine; break;
            case nameof(Inspector): Inspector = from.Inspector; break;
            case nameof(MonoIcons): MonoIcons = from.MonoIcons; break;
            case nameof(DiagramMode): DiagramMode = from.DiagramMode; break;
            case nameof(DrawingActive): DrawingActive = from.DrawingActive; break;
            case nameof(LadderDescending): LadderDescending = from.LadderDescending; break;
            case nameof(TraceHermite): TraceHermite = from.TraceHermite; break;
            case nameof(TraceCalibrate): TraceCalibrate = from.TraceCalibrate; break;
            case nameof(ResultsSummary): ResultsSummary = from.ResultsSummary; break;
            case nameof(ResultsLists): ResultsLists = from.ResultsLists; break;
            case nameof(ExpertMode): ExpertMode = from.ExpertMode; break;
            case nameof(ModelPerTab):
                // Back to All load tabs from another window: this window's tabs take that window's model
                if (ModelPerTab && !from.ModelPerTab) Shell.ShowChoice(from.Shell.Choice);
                ModelPerTab = from.ModelPerTab;
                break;
            case nameof(Bnp1Model): Bnp1Model = from.Bnp1Model; break;
            case nameof(CompareGrt): CompareGrt = from.CompareGrt; break;
            case nameof(Bnp1HeatLoss): Bnp1HeatLoss = from.Bnp1HeatLoss; break;
            case nameof(Bnp1Covolume): Bnp1Covolume = from.Bnp1Covolume; break;
            case nameof(ArrangementAtStartup): ArrangementAtStartup = from.ArrangementAtStartup; break;
            case nameof(VerifyNotice): VerifyNotice = from.VerifyNotice; break;
            case nameof(ExpertPanels): ExpertPanels = from.ExpertPanels; break;
            case nameof(CompactPanels): CompactPanels = from.CompactPanels; break;
            case nameof(ExpertSplits): ExpertSplits = from.ExpertSplits; break;
            case nameof(CompactSplits): CompactSplits = from.CompactSplits; break;
        }
    }

    /// <summary>The shared Last opened or Recently used projects list changed: every window's menu follows.</summary>
    void RecentChanged()
    {
        foreach (var vm in Group?.All ?? [this])
        {
            vm.OnPropertyChanged(nameof(HasRecent));
            vm.OnPropertyChanged(nameof(HasRecentProjects));
        }
    }

    /// <summary>GRT's LastProjectFolder: where the project dialogs start without a project; one for all windows.</summary>
    public string? ProjectFolder
    {
        get => Group != null ? Group.ProjectFolder : _projectFolder;
        set
        {
            if (Group != null) Group.ProjectFolder = value;
            else _projectFolder = value;
        }
    }
    string? _projectFolder;

    /// <summary>The project this window shows; null for an ordinary window.</summary>
    [ObservableProperty] ProjectLink? _project;

    partial void OnProjectChanged(ProjectLink? value) => OnProjectStateChanged();

    void OnProjectStateChanged()
    {
        OnPropertyChanged(nameof(ProjectChanged));
        OnPropertyChanged(nameof(Title));
        SaveProjectCommand.NotifyCanExecuteChanged();
        ShowProjectOnDiskCommand.NotifyCanExecuteChanged();
        CloseProjectCommand.NotifyCanExecuteChanged();
    }

    /// <summary>GRT's ProjectFile.Changed: the window's saved tabs (in order) are no longer the project's list. Unsaved
    /// tabs have no file, so they are not part of a project.</summary>
    public bool ProjectChanged => Project is { } p && AppShell.ProjectChanged(ProjectItems(), p.Items);

    List<string> SavedPaths() => Tabs.Select(t => t.Document.Path).OfType<string>().ToList();

    /// <summary>The title's project part, GRT's " - {PROJECT path}"; empty without a project. No " *" when changed:
    /// the title bar shows no unsaved mark, only the red tab does.</summary>
    string ProjectTitle => Project is { } p
        ? $" - {{{Strings.Get("Title_Project")} {p.Path}}}"
        : "";

    bool HasProject() => Project != null;

    bool HasSiblings() => Group?.All.Count > 1;

    static bool IsProject(string path) => path.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>GRT's File ▸ New Window.. (Ctrl+Shift+N): a new window, cascaded, with a new load.</summary>
    [RelayCommand]
    void NewWindow()
    {
        if (Group == null) return;
        var vm = Sibling();
        Group.Show?.Invoke(vm, null);
        vm.Adopt(_ws.New);
    }

    /// <summary>GRT's File ▸ Open to new window.. (Ctrl+Shift+O, toolbar ttbOpenNew): the Open dialog, then the file
    /// in a new window (a project as its own window).</summary>
    [RelayCommand]
    async Task OpenToNewWindowAsync()
    {
        if (await _dialogs.OpenLoadAsync(LoadFolder.StartFor(Selected?.Document.Path, LoadsFolder)) is { } path)
            await OpenInNewWindowAsync(path);
    }

    /// <summary>A file in a new window; one already open is shown in its window, a failed one leaves no window.</summary>
    public async Task OpenInNewWindowAsync(string path)
    {
        if (IsProject(path) || Group == null)
        {
            await OpenPathAsync(path);
            return;
        }
        if (_ws.FindPath(path) is { } open && Group.OwnerOf(open) is { } owner)
        {
            owner.Reveal(open);
            Remember(path);
            return;
        }
        var vm = Sibling();
        var opened = new List<(MainWindowViewModel, LoadDocument)>();
        if (await vm.OpenPathAsync(path, opened) == null)
        {
            Group.Release(vm);
            vm.Dispose();
            return;
        }
        Group.Show?.Invoke(vm, null);
        await TellOpenedAsync(opened);   // over the new window
    }

    /// <summary>GRT's File ▸ Open Project.. (Alt+O): a .grtproject as a new window.</summary>
    [RelayCommand]
    async Task OpenProjectAsync()
    {
        if (await _dialogs.OpenProjectAsync(Project is { } p ? Path.GetDirectoryName(p.Path) : ProjectFolder) is { } path)
            await OpenPathsAsync([path]);
    }

    /// <summary>GRT's: a new window from the project (rectangle, one tab per file, the active tab). A
    /// project already shown comes to the front; a file that can't be opened shows the open error and is left out (the
    /// project then counts as changed); a file open in another window stays there.</summary>
    async Task OpenProjectFileAsync(string path, List<(MainWindowViewModel Window, LoadDocument Doc)> opened)
    {
        if (Group?.WithProject(path) is { } shown)
        {
            shown.Reveal(null);
            Remember(path);
            return;
        }
        ProjectFile file;
        try
        {
            file = ProjectFile.Read(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or System.Xml.XmlException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_OpenFailed", path, e.Message));
            return;
        }
        ProjectFolder = Path.GetDirectoryName(path);
        Remember(path);
        var vm = Group == null ? this : Sibling();
        try
        {
            await vm.LoadProjectAsync(path, file.Items, file.ActiveIdx, opened);
        }
        catch when (vm != this)
        {
            Group!.Release(vm);   // no window that is never shown
            vm.Dispose();
            throw;
        }
        if (vm != this) Group!.Show?.Invoke(vm, file.Window);
    }

    async Task LoadProjectAsync(string path, IReadOnlyList<string> items, int active, List<(MainWindowViewModel Window, LoadDocument Doc)> opened)
    {
        LoadDocument? onTop = null;
        for (var i = 0; i < items.Count; i++)
        {
            var doc = TakeFromAnotherWindow(items[i]) ?? await OpenFileAsync(items[i], remember: false, opened);
            // The tab now, in the project's order, not from the workspace's posted Switched: by then the window
            // shows, its tab row selects the first tab that arrives, and the project's active tab was not selected
            if (doc != null && _claimed.Contains(doc)) AddTab(doc);
            if (i == active) onTop = doc;
        }
        // the note about values not verified yet speaks of the load on top
        if (opened.FindIndex(o => o.Doc == onTop) is >= 0 and var at)
        {
            var top = opened[at];
            opened.RemoveAt(at);
            opened.Add(top);
        }
        Project = new ProjectLink(path, items);
        if (onTop != null && Tabs.FirstOrDefault(t => t.Document == onTop) is { } tab) Selected = tab;
        else if (onTop != null && Owns(onTop)) _ws.SetOnTop(onTop);
    }

    /// <summary>A project load already open in another window moves to the project's window, edits and all (it stayed
    /// in the other window, the project window opened empty, and saving it wrote an empty project). Null when no other
    /// window has it open.</summary>
    LoadDocument? TakeFromAnotherWindow(string path)
    {
        if (Group == null || _ws.FindPath(path) is not { } doc || Group.OwnerOf(doc) is not { } owner || owner == this) return null;
        owner.LetGo(doc);
        if (Tabs.All(t => t.Document != doc)) AddTab(doc);
        return doc;
    }

    /// <summary>The project's file list as it stands: the saved tabs in order, plus the project's loads now shown in
    /// another window (they moved to another project's window): those are still the project's.</summary>
    List<string> ProjectItems()
    {
        var items = SavedPaths();
        if (Project is not { } p || Group == null) return items;
        var full = items.Select(AppShell.FullPath).ToList();
        for (var i = 0; i < p.Items.Count; i++)
        {
            var path = p.Items[i];
            if (full.Contains(AppShell.FullPath(path), StringComparer.FromComparison(RecentFiles.PathComparison))) continue;
            if (_ws.FindPath(path) is not { } d || Group.OwnerOf(d) is not { } o || o == this) continue;
            var at = Math.Min(i, items.Count);
            items.Insert(at, path);
            full.Insert(at, AppShell.FullPath(path));
        }
        return items;
    }

    /// <summary>GRT's File ▸ Save Project changes (Alt+S): the window into its project file. Enabled with a project.</summary>
    [RelayCommand(CanExecute = nameof(HasProject))]
    Task SaveProjectAsync() => SaveProjectAsync(saveAs: false);

    /// <summary>GRT's File ▸ Save this window as Project.. (Shift+Alt+S): always enabled; the dialog starts in the old
    /// project's folder with its name.</summary>
    [RelayCommand]
    Task SaveAsProjectAsync() => SaveProjectAsync(saveAs: true);

    /// <summary>GRT's FileSaveProject: the window rectangle, every saved tab's path and the active one. The loads
    /// themselves are not saved.</summary>
    public async Task<bool> SaveProjectAsync(bool saveAs)
    {
        var path = Project?.Path;
        if (saveAs || path == null)
        {
            var name = path != null ? Path.GetFileName(path) : (Selected?.Document.Caption ?? Strings.Get("App_ProjectName")) + ProjectFile.Extension;
            path = await _dialogs.SaveProjectAsync(name, path != null ? Path.GetDirectoryName(path) : ProjectFolder);
            if (path == null) return false;
        }
        var items = ProjectItems();
        var file = new ProjectFile(items, Math.Max(0, Selected?.Document.Path is { } on ? items.IndexOf(on) : 0), Placement?.Invoke());
        try
        {
            file.Write(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message));
            return false;
        }
        ProjectFolder = Path.GetDirectoryName(path);
        Project = new ProjectLink(path, items);
        Remember(path);
        OnProjectStateChanged();
        return true;
    }

    /// <summary>GRT's File ▸ Show Project on disk..: the project file in Finder/Explorer (its folder on Linux).</summary>
    [RelayCommand(CanExecute = nameof(HasProject))]
    void ShowProjectOnDisk()
    {
        if (Project is { } p) ShowFile(p.Path);
    }

    /// <summary>GRT's File ▸ Close Project: asks to save a changed project (Save / Cancel / Discard); the tabs stay
    /// and the window becomes an ordinary one.</summary>
    [RelayCommand(CanExecute = nameof(HasProject))]
    async Task CloseProjectAsync()
    {
        if (Project != null && await ConfirmProjectAsync()) Project = null;
    }

    async Task<bool> ConfirmProjectAsync()
    {
        if (!ProjectChanged) return true;
        return await _dialogs.AskSaveChangesAsync(Path.GetFileName(Project!.Path)) switch
        {
            SaveChoice.Save => await SaveProjectAsync(saveAs: false),
            SaveChoice.Discard => true,
            _ => false,
        };
    }

    /// <summary>Something to ask before the window closes: a changed load or a changed project.</summary>
    internal bool NeedsConfirm => Tabs.Any(t => t.Document.Changed) || ProjectChanged;

    /// <summary>Closing the window or quitting: the tool windows it owns (translation editor, shot groups, cartridge
    /// designers), then every changed load, then a changed project; false when canceled. The tool windows go first: a
    /// designer's Save writes into its load, which is then asked like any other change. Asked again while still
    /// asking (a Quit during the window's close), it joins the questions already open instead of asking twice.</summary>
    public Task<bool> ConfirmCloseWindowAsync() =>
        _confirming is { IsCompleted: false } running ? running : _confirming = AskCloseWindowAsync();

    Task<bool>? _confirming;

    async Task<bool> AskCloseWindowAsync() =>
        await _dialogs.ConfirmToolWindowsAsync(this) && await ConfirmCloseAllAsync() && await ConfirmProjectAsync();

    /// <summary>The window's X: with other windows open GRT asks Back / Quit program / Close window; a window
    /// alone just closes (that ends the program, as Quit). File ▸ Close and Quit don't ask this.</summary>
    public async Task<CloseWindowChoice> AskTitleBarCloseAsync() =>
        HasSiblings() ? await _dialogs.AskCloseWindowAsync() : CloseWindowChoice.CloseWindow;

    /// <summary>GRT's File ▸ Close: closes this window (its loads are asked about). Enabled with another window open.</summary>
    [RelayCommand(CanExecute = nameof(HasSiblings))]
    void CloseWindow() => Group?.Close?.Invoke(this);

    /// <summary>GRT's File ▸ Change window (Ctrl+W): the next main window to the front. Enabled like Close.</summary>
    [RelayCommand(CanExecute = nameof(HasSiblings))]
    void ChangeWindow() => Group?.Next(this);

    /// <summary>GRT's File ▸ Quit (Ctrl+Q): every window's changes asked about, then all close.</summary>
    [RelayCommand]
    Task QuitAsync() => Group?.QuitAsync() ?? Task.CompletedTask;

    /// <summary>This window for the session: saved tabs, the one on top, the project and the rectangle.</summary>
    public WindowSession WindowSession()
    {
        var saved = Tabs.Where(t => t.Document.Path != null).ToList();
        return new WindowSession(saved.Select(t => t.Document.Path!).ToList(), Math.Max(0, saved.IndexOf(Selected!)),
            Project?.Path, Placement?.Invoke());
    }

    /// <summary>Reopens a window of the last session: its files and its project, which is linked again when its file
    /// is still there. Returns the files that are gone (moved or deleted), for one message after every window
    /// (<see cref="TellMissingAsync"/>). A file that fails to open shows its error; the others still open.</summary>
    public async Task<IReadOnlyList<string>> RestoreWindowAsync(WindowSession session)
    {
        var missing = new List<string>();
        LoadDocument? onTop = null;
        for (var i = 0; i < session.Paths.Count; i++)
        {
            if (!File.Exists(session.Paths[i]))
            {
                missing.Add(session.Paths[i]);
                continue;
            }
            LoadDocument? doc;
            try { doc = await OpenFileAsync(session.Paths[i], remember: false); }
            catch (Exception e)   // one bad file must not end the start-up
            {
                await _dialogs.ShowErrorAsync(Strings.Format("Error_OpenFailed", session.Paths[i], e.Message));
                continue;
            }
            if (doc != null && _claimed.Contains(doc)) AddTab(doc);   // In order, the on-top tab selected below
            if (i == session.OnTop) onTop = doc;
        }
        if (onTop != null && Tabs.FirstOrDefault(t => t.Document == onTop) is { } tab) Selected = tab;
        else if (onTop != null && Owns(onTop)) _ws.SetOnTop(onTop);
        if (session.Project is { } project && File.Exists(project))
            try
            {
                Project = new ProjectLink(project, ProjectFile.Read(project).Items);
                // a project from an older session joins the list; the list's order stays as it is
                if (!RecentProjects.Any(r => string.Equals(r.Path, Path.GetFullPath(project), RecentFiles.PathComparison)))
                    Remember(project);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or System.Xml.XmlException)
            {
            }
        return missing;
    }

    /// <summary>App start in window 1: the last session's windows come back (null = the first start, which gets a new empty load),
    /// then the files given to the app open on top here, the last one selected, so a file argument does not cost the
    /// session. Window 1 is never left without a load.</summary>
    public async Task StartAsync(IReadOnlyList<WindowSession>? session, IReadOnlyList<string> files)
    {
        var missing = new List<string>();
        if (session != null)
        {
            missing.AddRange(await RestoreWindowAsync(session[0]));
            foreach (var w in session.Skip(1))
            {
                var m = Sibling();
                Group?.Show?.Invoke(m, w.Rect);
                missing.AddRange(await m.RestoreWindowAsync(w));
            }
            // a window whose files are all gone stays closed
            if (Group != null)
                foreach (var m in Group.All.Where(m => m != this && m.IsEmpty && m.Project == null).ToList()) Group.Close?.Invoke(m);
        }
        Group?.Activate(this);
        Group?.Front?.Invoke(this);
        await TellMissingAsync(missing);   // once, for every window
        await OpenPathsAsync(files);
        if (IsEmpty && Project == null) Adopt(_ws.New);
    }

    /// <summary>One message listing the session's loads that were not found; nothing when none are missing.</summary>
    public Task TellMissingAsync(IReadOnlyList<string> missing) => missing.Count == 0
        ? Task.CompletedTask
        : _dialogs.ShowInfoAsync(Strings.Format("Session_Missing", string.Join(Environment.NewLine, missing)));
}
