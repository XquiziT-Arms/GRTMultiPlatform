// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.PluginHost;
using Host = Grt.PluginHost.PluginHost;

namespace Grt.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        AppLook.Attach(this);   // View ▸ Text and Toolbar size / Colors, Appearance for every window
    }

    public override void OnFrameworkInitializationCompleted()
    {
        KeptWindowSize.Register();   // a resized window opens at that size next time; before ScreenFit, which fits it
        ScreenFit.Register();   // every window opens fully on its screen
        MenuFit.Register();   // no menu a pixel too short for its last item
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var appDir = AppArgs.DataDir(AppContext.BaseDirectory);
            var plan = AppArgs.Parse(desktop.Args ?? [], AppContext.BaseDirectory).UserDbDir == null
                ? PortableStart.Start(appDir, UserDb.DefaultFolder(), UserDb.DefaultFolder(UserDb.OldAppName))
                : new(PortableAsk.None);
            if (plan.Ask == PortableAsk.None) Compose(desktop);
            else AskThenCompose(desktop, plan, appDir);
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Portable mode's start-up question, shown before the main window: the answer
    /// decides the user folder Compose reads. The app stays open while no window is up.</summary>
    static async void AskThenCompose(IClassicDesktopStyleApplicationLifetime desktop, PortablePlan plan, string appDir)
    {
        var mode = desktop.ShutdownMode;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            // in the GUI language of that data (Compose sets it again for the folder chosen)
            var folder = PortableQuestions.SessionFolder(plan, UserDb.DefaultFolder());
            var chosen = LastOpen.Read(Path.Combine(folder, "session.json")).GuiLanguage;
            Strings.Translation = new GuiLanguages(GuiLanguages.DefaultFolder(), chosen, Path.Combine(folder, "locales"), Strings.English()).Start();
            var q = PortableQuestions.Question(plan);
            var button = await ShowAsync(new PromptWindow(q.Title, q.Message, q.Buttons));
            if (PortableQuestions.Apply(plan, button, appDir, UserDb.DefaultFolder()) is { } error)
                await ShowAsync(new PromptWindow(q.Title, Strings.Format("Portable_Failed", error), Strings.Get("Ok")));
        }
        finally
        {
            Compose(desktop);
            desktop.MainWindow?.Show();
            desktop.ShutdownMode = mode;
        }
    }

    static Task<int> ShowAsync(PromptWindow w)
    {
        var done = new TaskCompletionSource<int>();
        w.Closed += (_, _) => done.TrySetResult(w.Result);
        w.WindowStartupLocation = WindowStartupLocation.CenterScreen;   // no owner yet
        w.Show();
        return done.Task;
    }

    /// <summary>The macOS app menu's own items (the OS adds Services, Hide and Quit).</summary>
    internal static NativeMenu AppMenu(ICommand about) => [new NativeMenuItem(Strings.Get("Cmd_AboutNative")) { Command = about }];

    /// <summary>Workspace + read-only DB + plugin host + main window. Plugin commands run on the UI thread;
    /// plugin processes and the DB are released on exit.</summary>
    static void Compose(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var args = AppArgs.Parse(desktop.Args ?? [], AppContext.BaseDirectory);
        // Portable mode: a UserData folder next to the app holds every user file, so set it before any is read.
        UserDb.UsePortable(AppArgs.DataDir(AppContext.BaseDirectory));
        // The rename: GRTNextGen's folder (user files, session) becomes GRTMultiPlatform's.
        try { UserDb.MoveOldFolder(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        // An old import moves aside once, so a tester's shipped database opens (told in StartUpAsync)
        var oldImportMoved = args.MoveOldImport();
        // GRT's 100 MB database is decrypted off the UI thread while the rest is made; StartUpAsync waits for it
        var dbPath = args.DatabasePath();
        var noDatabase = args.NoDatabase();
        var dbTask = Task.Run(() => ReloadingDb.Open(dbPath));
        var lastOpen = LastOpen.DefaultFile();
        var session = LastOpen.Read(lastOpen);
        // View ▸ Change GUI language..: before any window or text is made
        var languages = new GuiLanguages(GuiLanguages.DefaultFolder(), session.GuiLanguage, GuiLanguages.DefaultUserFolder(), Strings.English());
        Strings.Translation = languages.Start();
        LoadDocument.NoName = Strings.Get("App_NoName");
        Bnp1BaseTable.Current = Bnp1BaseTable.Load(Bnp1BaseTable.DefaultFile());   // An imported check over the shipped bases
        var bnp1Store = Bnp1PowderStore.Load(Bnp1PowderStore.DefaultFile());
        var ws = new Workspace(Bnp1Startup.Settings(session, bnp1Store));
        var recovery = CrashRecovery.DefaultFolder();
        CrashRecovery.Install(() => ws.Documents, recovery);   // a crash keeps changed loads as recovery copies
        var user = new UserDb(args.UserFolder);
        // First run: start from a copy of GRT's user items; GRT's folder is never written.
        if (args.UserDbDir == null)
            try { user.SeedFrom(UserDb.DefaultFolder("GordonsReloadingTool")); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        // the active main window: dialogs are owned by it, plugins read its bounds (from their threads)
        MainWindow? window = null;
        var colors = ColorPresets.Default();
        var host = new Host(ws, colors, new PluginHostOptions
        {
            Invoke = a => Dispatcher.UIThread.InvokeAsync(a).GetTask(),
            WindowBounds = () => window?.PluginBounds ?? default,
        });
        void Post(Action a) => Dispatcher.UIThread.Post(a);
        var dialogs = new Dialogs(() => window!);
        Help.Install(dialogs);
        DatasheetViewer.Shared = new DatasheetViewer(dialogs, Datasheet.DefaultCacheRoot(),
            Path.Combine(AppArgs.DataDir(AppContext.BaseDirectory), "datasheet"));
        var group = new MainWindows();
        var vm = new MainWindowViewModel(ws, dbTask, user, dialogs, Post, host, group)
        {
            Datasheets = DatasheetViewer.Shared,
            ColorPresets = colors,
            LoadsFolder = Path.Combine(AppArgs.DataDir(AppContext.BaseDirectory), "Loads"),
            Languages = languages,
            Bnp1Store = bnp1Store,
            NoDatabase = noDatabase,
        };
        // every main window: one per view model of the group
        var windows = new Dictionary<MainWindowViewModel, MainWindow>();
        MainWindow Make(MainWindowViewModel m)
        {
            var w = windows[m] = new MainWindow(m, host);
            w.Activated += (_, _) => window = w;
            w.Closed += (_, _) =>
            {
                windows.Remove(m);
                if (window == w) window = group.Active is { } a && windows.TryGetValue(a, out var next) ? next : windows.Values.FirstOrDefault();
                if (!group.All.Contains(m)) m.Dispose();   // released: its files are closed
            };
            return w;
        }
        window = Make(vm);
        group.Show = (m, rect) =>
        {
            var from = window;
            var w = Make(m);
            if (!w.Place(rect) && from != null) w.CascadeFrom(from);
            w.Show();
        };
        group.Front = m =>
        {
            if (!windows.TryGetValue(m, out var w)) return;
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            w.Activate();
            window = w;   // Quit's questions for this window are owned by it now, not after Activated arrives
        };
        group.Close = m =>
        {
            if (!windows.TryGetValue(m, out var w)) return true;
            w.Close();
            return !windows.ContainsKey(m);   // Closed removes it; still there = the close was cancelled
        };
        // macOS: our About in the app menu, instead of Avalonia's default "About Avalonia".
        if (Current is { } app) NativeMenu.SetMenu(app, AppMenu(vm.AboutCommand));
        // a fire-and-forget task's failure is shown, not dropped; with no window left there is nothing to own it
        async void Run(Func<Task> work)
        {
            try { await work(); }
            catch (Exception e)
            {
                if (window == null) return;
                try { await dialogs.ShowErrorAsync(Strings.Format("Error_Unexpected", e.Message)); }
                catch { }   // the error dialog itself failed: nothing is left to show it with
            }
        }
        host.Error += message => Post(() =>
        {
            if (window != null) Run(() => dialogs.ShowErrorAsync(message));
        });
        desktop.MainWindow = window;
        var sessionWindows = session.WindowList();
        ws.SetUnits(session.UnitTable());
        vm.LoadRecent(session.Recent ?? [], session.RecentProjects);
        vm.LoadDrawingFlags(session);
        vm.LoadViewLook(session);
        group.ProjectFolder = session.ProjectFolder;
        group.LoadFolder = session.LoadFolder;
        if (sessionWindows.Count > 0) window.Place(sessionWindows[0].Rect);
        // the OS's quit (macOS app menu, log off) asks in every window like File ▸ Quit; the last window closing
        // also ends here, with nothing left to ask
        desktop.ShutdownRequested += (_, e) =>
        {
            if (group.Quitting || windows.Count == 0) return;
            e.Cancel = true;
            Run(group.QuitAsync);
        };
        // the session is also written when files open, close or are saved (after start-up), so a crash or a kill
        // keeps the open files; best effort: only next start's tabs are lost
        var started = false;
        void WriteSession()
        {
            try { LastOpen.Write(lastOpen, group.Session()); }
            catch (Exception) { }   // best effort (see above): a failed write loses only next start's tabs, never this run
        }
        group.SessionChanged = () => { if (started && !group.Quitting) WriteSession(); };
        // units and the text sizes/colors are no window's property: they are written at once too
        ws.UnitsChanged += () => group.SessionChanged?.Invoke();
        ws.UnitsChanged += dialogs.RefreshUnits;   // open modeless tools show the new units
        void LookChanged(object? s, System.ComponentModel.PropertyChangedEventArgs e) => group.SessionChanged?.Invoke();
        ViewLook.Current.PropertyChanged += LookChanged;
        // the database filters' Remember my settings, and the filters while it is ticked
        vm.DbFilters.Changed += () => group.SessionChanged?.Invoke();
        // the user's names for the round count and tuner setting, and their Results lines
        UserFields.Changed += () => group.SessionChanged?.Invoke();
        // a later start's files (SingleInstance) open on top in the active window, once start-up is done; a quitting
        // app or one with no window says no, so that start opens its own window instead of nothing
        var ready = new TaskCompletionSource();
        SingleInstance.Current?.Listen(files =>
        {
            var taken = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Post(() =>
            {
                var take = !group.Quitting && group.Active != null;
                taken.TrySetResult(take);
                if (take) Run(async () =>
                {
                    await ready.Task;
                    if (group.Quitting || group.Active is not { } target) return;
                    group.Front?.Invoke(target);
                    await target.OpenPathsAsync(files);
                });
            });
            return taken.Task;
        });
        desktop.Exit += (_, _) =>
        {
            // a start-up that failed before the session came back must not write an empty one over it
            if (started || ws.Documents.Any(d => d.Path != null)) WriteSession();
            ViewLook.Current.PropertyChanged -= LookChanged;
            host.Dispose();
            foreach (var m in group.All.ToList()) m.Dispose();
            ws.Dispose();
            // a quit while the start-up still opens the database does not wait for it
            if (dbTask.IsCompletedSuccessfully) dbTask.Result.Dispose();
            else _ = dbTask.ContinueWith(t => t.Result.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
            SingleInstance.Current?.Dispose();   // last: the session is written, a new start may read it
            if (group.Restarting) Relaunch.Start(desktop.Args ?? []);
        };
        var first = window;
        // a failure here is shown, not left to end the app
        first.Opened += async (_, _) =>
        {
            try { await CrashRecovery.GuardAsync(StartUpAsync, dialogs.ShowErrorAsync); }
            finally { ready.TrySetResult(); }   // a failed start-up still opens later starts' files
        };
        async Task StartUpAsync()
        {
            if (CrashRecovery.TakeNotice(recovery) is { Count: > 0 } recovered)
                await dialogs.ShowInfoAsync(Strings.Format("App_Recovered", string.Join(Environment.NewLine, recovered)));
            if (oldImportMoved != null) await dialogs.ShowInfoAsync(AppArgs.OldImportNotice(oldImportMoved));
            var db = await dbTask;
            if (AppArgs.TranslocationWarning(AppContext.BaseDirectory) is { } warning)
                await dialogs.ShowErrorAsync(warning);
            else if (AppArgs.DbWarning(db) is { } noDb)
                await dialogs.ShowErrorAsync(noDb);
            await vm.ChooseArrangementAtStartAsync();   // GRT asks in Event_Open, before files open
            host.Start(args.PluginsDir);
            vm.RefreshPlugins();
            // no session file yet: the first start, which opens GRT's template
            await vm.StartAsync(File.Exists(lastOpen) ? sessionWindows : null, args.Files);
            started = true;
            ready.TrySetResult();
            WriteSession();
            await vm.UpdateCheckAtStartAsync();   // GRT checks after start-up, once a day when turned on
        }
    }
}
