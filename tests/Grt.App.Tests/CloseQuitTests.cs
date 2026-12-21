// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Closing a main window and quitting with tool windows open (review3 I1): a changed Cartridge Designer is
/// asked with the window's other questions, a Cancel anywhere keeps everything open, and a cancelled close or quit
/// never leaves the next one skipping its questions.</summary>
public sealed class CloseQuitTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly MainWindows _group = new();
    readonly List<Window> _windows = [];
    readonly string _dir = Directory.CreateTempSubdirectory("grtcq-").FullName;

    public void Dispose()
    {
        foreach (var vm in _group.All.ToList()) vm.Dispose();
        foreach (var w in _windows) w.Close();
        _ws.Dispose();
        _db.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    static void Pump()
    {
        for (var i = 0; i < 20; i++) Dispatcher.UIThread.RunJobs();
    }

    /// <summary>A main window with the group's Close wired as App does (false when the close was cancelled).</summary>
    (MainWindowViewModel Vm, MainWindow W) Main(IDialogs? dialogs = null)
    {
        var vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), dialogs ?? _dialogs, a => Dispatcher.UIThread.Post(a), group: _group);
        var w = new MainWindow(vm, host: null);
        _windows.Add(w);
        _group.Close = m =>
        {
            w.Close();
            return !w.IsVisible;
        };
        w.Show();
        Pump();
        return (vm, w);
    }

    /// <summary>A changed 8 x 57 IS design, its questions answered by the fake dialogs.</summary>
    static UserEntry Caliber()
    {
        var e = DbEntry.Blank("caliber");
        foreach (var (n, v) in new[] { ("cipname", "8 x 57 IS"), ("L1", "46.2"), ("L2", "48.9"), ("L3", "57"), ("R1", "11.95") })
            e = e.With(n, v);
        return e;
    }

    CartridgeDesignerViewModel ChangedDesign()
    {
        var vm = new CartridgeDesignerViewModel(new CaliberDesign(Caliber()), _dialogs, () => UnitSet.Metric, null, null);
        vm.Design.Set("L3", "58");
        Assert.True(vm.Changed);
        return vm;
    }

    /// <summary>An owned window that cancels its owner's close on the given Closing calls (counted from 1). Avalonia
    /// asks the owned windows before the owner's own Closing, so a main window's close asks them twice: before its
    /// questions and again when it closes after them.</summary>
    Window Blocker(Window owner, Func<int, bool> block)
    {
        var b = new Window();
        _windows.Add(b);
        var calls = 0;
        b.Closing += (_, e) => { if (block(++calls)) e.Cancel = true; };
        b.Show(owner);
        Pump();
        return b;
    }

    /// <summary>A load file with the test caliber, opened in a tab of <paramref name="vm"/>.</summary>
    async Task OpenLoad(MainWindowViewModel vm, string name)
    {
        var scratch = LoadDocument.CreateEmpty();
        DbEntry.Apply("caliber", Caliber().Get, scratch);
        var path = Path.Combine(_dir, name + ".grtload");
        scratch.Snapshot().Save(path);
        await vm.OpenPathAsync(path);
        Pump();
    }

    async Task WithChangedLoad(MainWindowViewModel vm)
    {
        await OpenLoad(vm, "a");
        vm.Tabs[0].Document.Set("gun", "GunName", "Test");
        Assert.True(vm.Tabs[0].Document.Changed);
    }

    [AvaloniaFact]
    public async Task Dialogs_ConfirmToolWindows_AsksAChangedDesigner_CancelStops()
    {
        var main = new Window { DataContext = new object() };
        _windows.Add(main);
        main.Show();
        var dialogs = new Dialogs(() => main);
        dialogs.ShowCartridgeDesigner(new object(), ChangedDesign);
        Pump();
        Assert.False(await dialogs.ConfirmToolWindowsAsync(main.DataContext));   // Cancel (the default)
        Assert.Single(_dialogs.Asked);
        Assert.True(await dialogs.ConfirmToolWindowsAsync(new object()));   // another window's: not asked
        Assert.Single(_dialogs.Asked);
        _dialogs.CaliberChanged.Enqueue(SaveChoice.Discard);
        Assert.True(await dialogs.ConfirmToolWindowsAsync(main.DataContext));
        Assert.Equal(2, _dialogs.Asked.Count);
    }

    /// <summary>A value still being typed in a designer counts as a change when quitting: it is committed first, then
    /// asked about (review final I3).</summary>
    [AvaloniaFact]
    public async Task Dialogs_ConfirmToolWindows_CommitsAValueBeingTyped_ThenAsks()
    {
        var main = new Window { DataContext = new object() };
        _windows.Add(main);
        main.Show();
        var dialogs = new Dialogs(() => main);
        CartridgeDesignerViewModel? vm = null;
        dialogs.ShowCartridgeDesigner(new object(), () =>
        {
            vm = new CartridgeDesignerViewModel(new CaliberDesign(Caliber()), _dialogs, () => UnitSet.Metric, null, null);
            return vm;
        });
        Pump();
        Assert.False(vm!.Changed);
        vm.CommitPendingEdit = () => vm.Design.Set("L3", "58");   // the text box's value lands when it loses focus
        Assert.False(await dialogs.ConfirmToolWindowsAsync(main.DataContext));   // asked; Cancel (the default)
        Assert.Single(_dialogs.Asked);
    }

    /// <summary>The designer's owner closing (or the app quitting) closes it without asking: the main window asked.</summary>
    [AvaloniaFact]
    public void Designer_OwnerClosing_ClosesIt_WithoutAsking()
    {
        var owner = new Window();
        _windows.Add(owner);
        owner.Show();
        var w = new CartridgeDesignerWindow { DataContext = ChangedDesign() };
        _windows.Add(w);
        w.Show(owner);
        Pump();
        owner.Close();
        Pump();
        Assert.False(owner.IsVisible);
        Assert.False(w.IsVisible);
        Assert.Empty(_dialogs.Asked);
    }

    /// <summary>The window's X with a changed designer: the designer is asked first; Cancel keeps both open, and the
    /// next X asks again.</summary>
    [AvaloniaFact]
    public void MainWindowClose_AsksTheDesigner_CancelKeepsBothOpen_NextCloseAsksAgain()
    {
        Window? top = null;
        var dialogs = new Dialogs(() => top!);
        var (_, w) = Main(dialogs);
        top = w;
        dialogs.ShowCartridgeDesigner(new object(), ChangedDesign);
        Pump();
        var designer = w.OwnedWindows.OfType<CartridgeDesignerWindow>().Single();

        w.Close();   // the designer: Cancel
        Pump();
        Assert.True(w.IsVisible);
        Assert.True(designer.IsVisible);
        Assert.Single(_dialogs.Asked);

        _dialogs.CaliberChanged.Enqueue(SaveChoice.Discard);
        w.Close();
        Pump();
        Assert.Equal(2, _dialogs.Asked.Count);
        Assert.False(designer.IsVisible);
        Assert.False(w.IsVisible);
    }

    /// <summary>A close cancelled after the questions (an owned window refused it): the window stays as it was, and its
    /// next close asks again instead of closing with unsaved loads.</summary>
    [AvaloniaFact]
    public async Task CancelledClose_NextCloseAsksAgain()
    {
        var (vm, w) = Main();
        await WithChangedLoad(vm);
        Blocker(w, n => n == 2);   // the close after the questions

        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        w.Close();
        Pump();
        Assert.True(w.IsVisible);
        Assert.Single(_dialogs.Asked);

        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        w.Close();
        Pump();
        Assert.Equal(2, _dialogs.Asked.Count);
        Assert.False(w.IsVisible);
    }

    /// <summary>Two windows, one close cancelled by an owned window: its files stay open and it stays in the group.</summary>
    [AvaloniaFact]
    public async Task CancelledClose_WithOtherWindows_KeepsItsFiles()
    {
        var (vm, w) = Main();
        var (other, _) = Main();
        await WithChangedLoad(vm);
        var docs = _ws.Documents.Count;
        Blocker(w, n => n == 2);
        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        w.Close();
        Pump();
        Assert.True(w.IsVisible);
        Assert.Contains(vm, _group.All);
        Assert.Single(vm.Tabs);
        Assert.Equal(docs, _ws.Documents.Count);

        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        w.Close();
        Pump();
        Assert.False(w.IsVisible);
        Assert.Equal([other], _group.All);
    }

    /// <summary>Quit (Ctrl+Q) with a changed designer: Cancel at the designer stops it with everything open and not
    /// quitting; the next Ctrl+Q asks again and closes everything.</summary>
    [AvaloniaFact]
    public async Task Quit_AsksTheDesigner_CancelStops_CtrlQAgainAsks()
    {
        Window? top = null;
        var dialogs = new Dialogs(() => top!);
        var (_, w) = Main(dialogs);
        top = w;
        dialogs.ShowCartridgeDesigner(new object(), ChangedDesign);
        Pump();
        var designer = w.OwnedWindows.OfType<CartridgeDesignerWindow>().Single();

        Assert.False(await _group.QuitAsync());   // the designer: Cancel
        Pump();
        Assert.False(_group.Quitting);
        Assert.True(w.IsVisible);
        Assert.True(designer.IsVisible);
        Assert.Single(_dialogs.Asked);

        _dialogs.CaliberChanged.Enqueue(SaveChoice.Discard);
        Assert.True(await _group.QuitAsync());
        Pump();
        Assert.Equal(2, _dialogs.Asked.Count);
        Assert.False(w.IsVisible);
        Assert.False(designer.IsVisible);
    }

    /// <summary>A quit whose window close was cancelled (an owned window refused it): not quitting, and the next Ctrl+Q
    /// asks again instead of returning at once.</summary>
    [AvaloniaFact]
    public async Task CancelledQuit_ResetsQuitting_CtrlQAgainAsks()
    {
        var (vm, w) = Main();
        await WithChangedLoad(vm);
        Blocker(w, n => n == 1);   // quitting: the window does not ask again

        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        Assert.False(await _group.QuitAsync());
        Pump();
        Assert.False(_group.Quitting);
        Assert.True(w.IsVisible);
        Assert.Single(_dialogs.Asked);

        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        Assert.True(await _group.QuitAsync());
        Pump();
        Assert.Equal(2, _dialogs.Asked.Count);
        Assert.True(_group.Quitting);
        Assert.False(w.IsVisible);
    }

    /// <summary>A load's designer answered Save on Quit writes the design into the load first, so the load is then asked
    /// (and saved or discarded) instead of closing with the design lost.</summary>
    [AvaloniaFact]
    public async Task Quit_DesignerSavedIntoTheLoad_TheLoadIsAskedAfter()
    {
        var (vm, _) = Main();
        await OpenLoad(vm, "a");
        vm.Tabs[0].OpenCartridgeDesigner();
        var designer = _dialogs.CartridgeDesigners.Single().Vm;
        designer.Design.Set("L3", "58");
        Assert.False(vm.Tabs[0].Document.Changed);

        _dialogs.CaliberChanged.Enqueue(SaveChoice.Save);
        _dialogs.SaveChanges.Enqueue(SaveChoice.Cancel);
        Assert.False(await _group.QuitAsync());
        Assert.True(vm.Tabs[0].Document.Changed);
        Assert.Equal(2, _dialogs.Asked.Count);   // the designer, then the load it changed
        Assert.False(_group.Quitting);
    }

    /// <summary>The OS's close request, as the title bar's X sends it (not a programmatic Close()).</summary>
    static void ClickX(Window w)
    {
        var impl = typeof(TopLevel).GetProperty("PlatformImpl")!.GetValue(w)!;
        var closing = (Func<WindowCloseReason, bool>)impl.GetType().GetProperty("Closing")!.GetValue(impl)!;
        closing(WindowCloseReason.WindowClosing);
        Pump();
    }

    /// <summary>Two main windows with the group's Close wired per window, as App does.</summary>
    (MainWindowViewModel A, MainWindow WA, MainWindowViewModel B, MainWindow WB) TwoWindows()
    {
        var (a, wa) = Main();
        var (b, wb) = Main();
        var map = new Dictionary<MainWindowViewModel, MainWindow> { [a] = wa, [b] = wb };
        _group.Close = m =>
        {
            map[m].Close();
            return !map[m].IsVisible;
        };
        return (a, wa, b, wb);
    }

    /// <summary>With several windows open the X asks Back / Quit program / Close window. Back keeps everything;
    /// Close window closes that one only (the session keeps the other); Quit program closes every window and the
    /// session keeps them all, so the next start opens them all again.</summary>
    [AvaloniaFact]
    public async Task TitleBarX_WithOtherWindows_AsksBackQuitOrClose()
    {
        var (a, wa, b, wb) = TwoWindows();
        await OpenLoad(a, "a");
        await OpenLoad(b, "b");

        ClickX(wa);   // Back (the default answer)
        Assert.Equal(1, _dialogs.CloseWindowAsked);
        Assert.True(wa.IsVisible);
        Assert.Equal(2, _group.All.Count);

        _dialogs.CloseWindowAnswers.Enqueue(CloseWindowChoice.Quit);
        ClickX(wa);
        Assert.Equal(2, _dialogs.CloseWindowAsked);
        Assert.True(_group.Quitting);
        Assert.False(wa.IsVisible);
        Assert.False(wb.IsVisible);
        var session = _group.Session();
        Assert.Equal(2, session.Windows!.Count);
        Assert.EndsWith("a.grtload", session.Windows[0].Paths.Single());
        Assert.EndsWith("b.grtload", session.Windows[1].Paths.Single());
    }

    [AvaloniaFact]
    public async Task TitleBarX_CloseWindow_ClosesOnlyThatOne_LastWindowClosesWithoutAsking()
    {
        var (a, wa, b, wb) = TwoWindows();
        await OpenLoad(a, "a");
        await OpenLoad(b, "b");

        _dialogs.CloseWindowAnswers.Enqueue(CloseWindowChoice.CloseWindow);
        ClickX(wa);
        Assert.False(wa.IsVisible);
        Assert.True(wb.IsVisible);
        Assert.False(_group.Quitting);
        Assert.Equal([b], _group.All);
        Assert.EndsWith("b.grtload", _group.Session().Windows!.Single().Paths.Single());

        ClickX(wb);   // the last window: nothing to choose, it closes
        Assert.Equal(1, _dialogs.CloseWindowAsked);
        Assert.False(wb.IsVisible);
    }

    /// <summary>File ▸ Close (and any Close() from code) closes the window without the X's question.</summary>
    [AvaloniaFact]
    public void FileClose_DoesNotAskBackQuitOrClose()
    {
        var (a, wa, _, wb) = TwoWindows();
        a.CloseWindowCommand.Execute(null);
        Pump();
        Assert.Equal(0, _dialogs.CloseWindowAsked);
        Assert.False(wa.IsVisible);
        Assert.True(wb.IsVisible);
    }

    /// <summary>Quit while the window's close is still asking: one question for the load, and its answer serves both.</summary>
    [AvaloniaFact]
    public async Task Quit_WhileTheCloseIsAsking_AsksOnce()
    {
        var (vm, w) = Main();
        await WithChangedLoad(vm);
        var pending = new TaskCompletionSource<SaveChoice>();
        _dialogs.SaveChangesPending = pending;
        w.Close();
        Pump();
        Assert.Single(_dialogs.Asked);

        var quit = _group.QuitAsync();
        Pump();
        Assert.Single(_dialogs.Asked);

        pending.SetResult(SaveChoice.Discard);
        Pump();
        Assert.True(await quit);
        Assert.Single(_dialogs.Asked);
        Assert.False(w.IsVisible);
    }
}
