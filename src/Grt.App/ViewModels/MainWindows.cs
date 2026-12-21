// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>GRT's main windows (every MainEditWin) over the one Workspace: each window has its own
/// tabs and project, the prefs, databases, units and plugins are shared. A new document goes to the window it was opened
/// in, or to the active one (a plugin's Load_File). The view side comes from the App: <see cref="Show"/>,
/// <see cref="Front"/> and <see cref="Close"/>.</summary>
public sealed class MainWindows
{
    readonly List<MainWindowViewModel> _all = new();

    /// <summary>GRT's WindowOffset (cfg 16): a new window sits this far right and down of the active one.</summary>
    public const int Offset = 16;

    public IReadOnlyList<MainWindowViewModel> All => _all;

    /// <summary>The window last activated: new unclaimed documents, dialogs and the session's prefs go by it.</summary>
    public MainWindowViewModel? Active { get; private set; }

    /// <summary>Quit was confirmed for every window: closing a window no longer asks or drops its files.</summary>
    public bool Quitting { get; private set; }

    /// <summary>GRT's LastProjectFolder, one for all windows.</summary>
    public string? ProjectFolder { get; set; }

    /// <summary>Shows the window of a new view model at the rectangle (null = cascaded from the active window).</summary>
    public Action<MainWindowViewModel, WindowRect?>? Show { get; set; }

    /// <summary>Brings the window to the front and activates it.</summary>
    public Action<MainWindowViewModel>? Front { get; set; }

    /// <summary>Closes the window (already confirmed); false when the close was canceled and the window is still open.</summary>
    public Func<MainWindowViewModel, bool>? Close { get; set; }

    /// <summary>Called when the open files change (a tab opened or closed, a file saved, a window closed), so App can
    /// write the session then and not only at a clean exit.</summary>
    public Action? SessionChanged { get; set; }

    /// <summary>Raised when a window is added or removed (Close / Change window need two).</summary>
    public event Action? CountChanged;

    internal void Register(MainWindowViewModel vm)
    {
        _all.Add(vm);
        Active ??= vm;
        vm.PropertyChanged += SyncPrefs;
        CountChanged?.Invoke();
    }

    /// <summary>The window becomes the active one; the workspace's on-top document (what the plugins see) is its tab.</summary>
    public void Activate(MainWindowViewModel vm)
    {
        if (!_all.Contains(vm)) return;
        Active = vm;
        if (vm.Selected is { } tab) vm.Workspace.SetOnTop(tab.Document);
    }

    /// <summary>Runs <paramref name="act"/> with <paramref name="vm"/> as the active window, so the documents it adds
    /// land there even when the workspace's events are handled at once.</summary>
    internal T As<T>(MainWindowViewModel vm, Func<T> act)
    {
        var was = Active;
        Active = vm;
        try { return act(); }
        finally { if (was != null && _all.Contains(was) && was != vm) Active = was; }
    }

    /// <summary>The window that has (or is about to get) a tab for the document.</summary>
    public MainWindowViewModel? OwnerOf(LoadDocument doc) => _all.FirstOrDefault(v => v.Owns(doc));

    /// <summary>The window showing the project file, if any.</summary>
    public MainWindowViewModel? WithProject(string path)
    {
        var full = Path.GetFullPath(path);
        return _all.FirstOrDefault(v => v.Project is { } p && string.Equals(Path.GetFullPath(p.Path), full, RecentFiles.PathComparison));
    }

    /// <summary>A window closed by the user (not by Quit): with others left its files are closed and it leaves the
    /// group; the last window stays for the session (closing it ends the program).</summary>
    public void Release(MainWindowViewModel vm)
    {
        if (Quitting || _all.Count <= 1 || !_all.Contains(vm)) return;
        foreach (var tab in vm.Tabs.ToList()) vm.Workspace.Close(tab.Document);
        _all.Remove(vm);
        vm.PropertyChanged -= SyncPrefs;
        if (Active == vm) Active = _all[^1];
        CountChanged?.Invoke();
        SessionChanged?.Invoke();
    }

    /// <summary>Change window (Ctrl+W): the next window after <paramref name="from"/>, in opening order, to the front.</summary>
    public void Next(MainWindowViewModel from)
    {
        if (_all.Count < 2) return;
        var next = _all[(_all.IndexOf(from) + 1) % _all.Count];
        Activate(next);
        Front?.Invoke(next);
    }

    /// <summary>Quit: asks for the changed loads and projects of every window (each brought to the front first); a
    /// Cancel stops it with everything still open. Then every window is closed. A Quit asked while one is still asking
    /// (Ctrl+Q in another window, the app menu, shutdown) joins it instead of asking again.</summary>
    public Task<bool> QuitAsync()
    {
        if (Quitting) return Task.FromResult(true);
        if (_quit is { IsCompleted: false } running) return running;
        return _quit = AskAndCloseAllAsync();
    }

    Task<bool>? _quit;

    /// <summary>Quitting to start again (a new GUI language): App starts GMP again once it has closed.</summary>
    public bool Restarting { get; private set; }

    /// <summary>Restart: Quit (asks for the changed loads; a Cancel keeps everything open), then App starts GMP again
    /// with the same session.</summary>
    public async Task<bool> RestartAsync()
    {
        Restarting = true;
        var quit = await QuitAsync();
        if (!quit) Restarting = false;
        return quit;
    }

    async Task<bool> AskAndCloseAllAsync()
    {
        foreach (var vm in _all.ToList())
        {
            if (vm.NeedsConfirm) Front?.Invoke(vm);
            if (!await vm.ConfirmCloseWindowAsync()) return false;
        }
        Quitting = true;
        var closed = new List<MainWindowViewModel>();
        foreach (var vm in _all.ToList())
        {
            if (Close?.Invoke(vm) == false) return QuitCancelled(closed);
            closed.Add(vm);
        }
        return true;
    }

    /// <summary>A window refused its close during Quit (an owned window canceled it): not quitting any more, so the
    /// next Quit or close asks again; the windows already closed leave the group like a closed window (their changes
    /// were asked) and are disposed, as App does for a released window.</summary>
    bool QuitCancelled(List<MainWindowViewModel> closed)
    {
        Quitting = false;
        foreach (var vm in closed)
        {
            Release(vm);
            if (!_all.Contains(vm)) vm.Dispose();
        }
        return false;
    }

    /// <summary>The session: the prefs of the active window, plus one record per window (the first also in
    /// Paths/OnTop for older builds).</summary>
    public LastOpen Session()
    {
        var prefs = Active ?? _all[0];
        var first = _all[0].LastOpen();
        return prefs.LastOpen() with
        {
            Paths = first.Paths,
            OnTop = first.OnTop,
            Windows = _all.Select(v => v.WindowSession()).ToList(),
            ProjectFolder = prefs.ProjectFolder,
        };
    }

    static readonly string[] SharedPrefs =
    [
        nameof(MainWindowViewModel.Dimensioning), nameof(MainWindowViewModel.ValuesTable),
        nameof(MainWindowViewModel.Effect3D), nameof(MainWindowViewModel.Glow),
        nameof(MainWindowViewModel.PropellantGraph), nameof(MainWindowViewModel.CautionLine), nameof(MainWindowViewModel.Inspector), nameof(MainWindowViewModel.MonoIcons),
        nameof(MainWindowViewModel.DiagramMode), nameof(MainWindowViewModel.DrawingActive),
        nameof(MainWindowViewModel.LadderDescending), nameof(MainWindowViewModel.ResultsSummary),
        nameof(MainWindowViewModel.TraceHermite), nameof(MainWindowViewModel.TraceCalibrate),
        nameof(MainWindowViewModel.ResultsLists), nameof(MainWindowViewModel.ExpertMode), nameof(MainWindowViewModel.ModelPerTab), nameof(MainWindowViewModel.Bnp1Model), nameof(MainWindowViewModel.CompareGrt), nameof(MainWindowViewModel.Bnp1HeatLoss), nameof(MainWindowViewModel.Bnp1Covolume),
        nameof(MainWindowViewModel.ArrangementAtStartup), nameof(MainWindowViewModel.VerifyNotice),
        nameof(MainWindowViewModel.ExpertPanels), nameof(MainWindowViewModel.CompactPanels),
        nameof(MainWindowViewModel.ExpertSplits), nameof(MainWindowViewModel.CompactSplits),
    ];

    /// <summary>The model and Kolbe's options, which stay in the window (its selected tab's) while "Model applies to:
    /// This tab only" is on.</summary>
    static readonly string[] ModelPrefs =
    [
        nameof(MainWindowViewModel.Bnp1Model), nameof(MainWindowViewModel.CompareGrt), nameof(MainWindowViewModel.Bnp1HeatLoss),
        nameof(MainWindowViewModel.Bnp1Covolume),
    ];

    bool _syncing;

    /// <summary>GRT has one prefs object for all windows: a View setting changed in one window changes all. The
    /// session is written at once (once per change), so a crash keeps it.</summary>
    void SyncPrefs(object? sender, PropertyChangedEventArgs e)
    {
        if (_syncing || sender is not MainWindowViewModel from || Array.IndexOf(SharedPrefs, e.PropertyName) < 0) return;
        if (from.ModelPerTab && Array.IndexOf(ModelPrefs, e.PropertyName) >= 0)
        {
            SessionChanged?.Invoke();   // This tab only: no other window's tabs change model
            return;
        }
        _syncing = true;
        try
        {
            foreach (var vm in _all.Where(v => v != from)) vm.CopyPref(from, e.PropertyName!);
        }
        finally { _syncing = false; }
        SessionChanged?.Invoke();
    }
}
