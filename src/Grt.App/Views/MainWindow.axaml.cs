// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Report;
using Host = Grt.PluginHost.PluginHost;

namespace Grt.App.Views;

/// <summary>Quit prompt for unsaved documents; forwards window state to plugins (Window* events) and
/// keeps the bounds Get_WindowSize reads, guarded for the plugin threads.</summary>
public partial class MainWindow : Window
{
    readonly Host? _host;
    readonly object _gate = new();
    (int Left, int Top, int Width, int Height) _bounds;
    bool _confirmed;   // the questions were answered: this close goes through
    bool _closed;

    public MainWindow()   // designer / empty-window use
    {
        InitializeComponent();
        // The menu bar, toolbar, key bindings and tab menu are data (ViewModels/MenuModel.cs)
        var menus = new MenuBuilder.Context(this, Clicks(), _parts);
        MenuBuilder.FillMenu(MainMenu, menus);
        MenuBarClicks.Attach(MainMenu);
        MenuBuilder.FillToolbar(Toolbar, menus);
        MenuBuilder.AddKeyBindings(this);
        EditMenu.SubmenuOpened += OnEditMenuOpened;
        AddHandler(KeyDownEvent, OnUndoKey, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, OnGotFocus);
        AddHandler(PointerPressedEvent, NoteEditTarget, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, NoteEditTarget, RoutingStrategies.Tunnel, handledEventsToo: true);
        HookFind();
        HookTabDrag();
        HookTabScroll();
        AddHandler(DragDrop.DragOverEvent, OnFileDragOver);
        AddHandler(DragDrop.DropEvent, OnFileDrop);
        AddHandler(KeyDownEvent, OnPicturePasteKey);
        // GRT: File ▸ Quit Ctrl+Q (the menu item's gesture is only shown, so bind it here)
        foreach (var g in MenuBuilder.MainWindowGestures("Cmd_Exit")) KeyBindings.Add(new KeyBinding { Gesture = g, Command = new RelayCommand(Quit) });
        // Help ▸ Keyboard shortcuts, Ctrl+/ (Cmd+/ on macOS)
        foreach (var g in MenuBuilder.MainWindowGestures(Shortcuts.ListKey))
            KeyBindings.Add(new KeyBinding { Gesture = g, Command = new RelayCommand(OpenKeyboardShortcuts) });
        // the first-run size follows View ▸ Text size, once (a live binding would undo the user's own size); a restored
        // session or project sets its own size later
        var gui = ViewLook.Current.Sizes.Gui;
        (Width, Height) = (Width * gui, Height * gui);
        if ((Screens.ScreenFromWindow(this) ?? Screens.Primary) is { } screen)
        {
            var fit = FitToScreen(new Size(Width, Height), screen.WorkingArea.Size.ToSize(screen.Scaling));
            (Width, Height) = (fit.Width, fit.Height);
        }
    }

    readonly Dictionary<string, Control> _parts = new(StringComparer.Ordinal);

    /// <summary>A named control of the menus or the toolbar (MenuEntry.Name): they are made in code, after the
    /// window's name scope is complete, so FindControl does not know them.</summary>
    public T Part<T>(string name) where T : Control => (T)_parts[name];

    /// <summary>The handlers a menu entry's Click names (MenuEntry.Click).</summary>
    Dictionary<string, EventHandler<RoutedEventArgs>> Clicks() => new(StringComparer.Ordinal)
    {
        [nameof(OnExit)] = OnExit,
        [nameof(OnCut)] = OnCut,
        [nameof(OnCopy)] = OnCopy,
        [nameof(OnPaste)] = OnPaste,
        [nameof(OnDeleteSelection)] = OnDeleteSelection,
        [nameof(OnSelectAll)] = OnSelectAll,
        [nameof(OnFindReplace)] = OnFindReplace,
        [nameof(OnContinueSearch)] = OnContinueSearch,
        [nameof(OnResetWindows)] = OnResetWindows,
        [nameof(OnCartridgeDrawing)] = OnCartridgeDrawing,
        [nameof(OnReport)] = OnReport,
        [nameof(OnReportDesigner)] = OnReportDesigner,
        [nameof(OnDocumentation)] = OnDocumentation,
        [nameof(OnDokuSyntax)] = OnDokuSyntax,
        [nameof(OnCharlieTribute)] = OnCharlieTribute,
        [nameof(OnKeyboardShortcuts)] = OnKeyboardShortcuts,
    };

    /// <summary>The open Keyboard shortcuts window, one for the app.</summary>
    internal static KeyboardShortcutsWindow? KeyboardShortcuts { get; private set; }

    void OnKeyboardShortcuts(object? sender, RoutedEventArgs e) => OpenKeyboardShortcuts();

    /// <summary>Help ▸ Keyboard shortcuts and Ctrl+/: the list of every shortcut, brought to the front when open.</summary>
    public void OpenKeyboardShortcuts()
    {
        if (KeyboardShortcuts is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var w = KeyboardShortcuts = new KeyboardShortcutsWindow
        {
            DataContext = new KeyboardShortcutsViewModel(Services.Bnp1Startup.Available, OperatingSystem.IsMacOS()),
            Dialogs = (DataContext as MainWindowViewModel)?.Dialogs,
        };
        w.Closed += (_, _) => KeyboardShortcuts = null;
        w.Show(this);
    }

    MenuItem EditMenu => Part<MenuItem>(nameof(EditMenu));
    MenuItem CutItem => Part<MenuItem>(nameof(CutItem));
    MenuItem CopyItem => Part<MenuItem>(nameof(CopyItem));
    MenuItem PasteItem => Part<MenuItem>(nameof(PasteItem));
    MenuItem DeleteItem => Part<MenuItem>(nameof(DeleteItem));
    MenuItem SelectAllItem => Part<MenuItem>(nameof(SelectAllItem));
    MenuItem FindItem => Part<MenuItem>(nameof(FindItem));
    MenuItem ContinueItem => Part<MenuItem>(nameof(ContinueItem));

    /// <summary>The default size, shrunk to the screen's work area (in DIPs) on small screens.</summary>
    public static Size FitToScreen(Size wanted, Size workArea) =>
        new(Math.Min(wanted.Width, workArea.Width), Math.Min(wanted.Height, workArea.Height - TitleBar));

    const double TitleBar = 40;   // Height excludes the OS title bar

    /// <summary>The open large cartridge drawing, if any (one per main window).</summary>
    public CartridgeDrawingWindow? CartridgeDrawing { get; private set; }

    // the large view's bounds, for this session only
    PixelPoint? _drawingAt;
    Size _drawingSize = new(600 * ViewLook.Current.Sizes.Gui, 800 * ViewLook.Current.Sizes.Gui);

    /// <summary>View → Cartridge drawing and the panel's zoom icon: the large view of the selected tab's caliber,
    /// brought to the front when already open. It follows the selected tab and closes with the last one.</summary>
    public void OpenCartridgeDrawing()
    {
        if (DataContext is not MainWindowViewModel vm || vm.Selected is not { } tab) return;
        if (CartridgeDrawing is { } open)
        {
            open.Activate();
            return;
        }
        var w = CartridgeDrawing = new CartridgeDrawingWindow { Width = _drawingSize.Width, Height = _drawingSize.Height };
        if (_drawingAt is { } at)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Position = at;
        }
        w.Document = tab.Document;
        w.View.Bind(CartridgeDrawingView.DimensioningProperty, new Binding(nameof(vm.Dimensioning)) { Source = vm });
        w.View.Bind(CartridgeDrawingView.ValuesTableProperty, new Binding(nameof(vm.ValuesTable)) { Source = vm });
        w.View.Bind(CartridgeDrawingView.Effect3DProperty, new Binding(nameof(vm.Effect3D)) { Source = vm });
        w.View.Bind(CartridgeDrawingView.GlowProperty, new Binding(nameof(vm.Glow)) { Source = vm });
        w.View.Bind(CartridgeDrawingView.UnitsProperty, new Binding("Selected.Units") { Source = vm });
        w.View.Bind(CartridgeDrawingView.KindProperty, new Binding(nameof(vm.ZoomDrawingKind)) { Source = vm });
        w.Closed += (_, _) =>
        {
            _drawingAt = w.Position;
            _drawingSize = new Size(w.Width, w.Height);
            CartridgeDrawing = null;
        };
        w.Show(this);
    }

    /// <summary>The open report window, if any (one per main window).</summary>
    public ReportWindow? Report { get; private set; }

    /// <summary>View → Show simulation report, the toolbar button and Ctrl+Shift+R: the report of the selected
    /// tab's load, brought to the front (and refreshed) when already open. It follows the selected tab.</summary>
    public void OpenReport()
    {
        if (DataContext is not MainWindowViewModel vm || vm.Selected is not { } tab) return;
        if (Report is { DataContext: ReportViewModel open } w)
        {
            open.Retarget(tab);
            w.Activate();
            return;
        }
        var report = new ReportViewModel(tab, ReportPages.Default(), Designs) { OpenDesigner = OpenReportDesigner };
        var win = Report = new ReportWindow { DataContext = report };
        win.Closed += (_, _) => Report = null;
        win.Show(this);
    }

    /// <summary>The saved report designs (in the user data folder).</summary>
    internal ReportDesigns Designs
    {
        get => _designs ??= ReportDesigns.Default(Strings.Get);
        set => _designs = value;
    }
    ReportDesigns? _designs;

    /// <summary>View → Report Designer.. and the report window's designer button: the designer on a design (null: the
    /// built-in), one at a time. Show opens the report on the design; changes refresh the open report.</summary>
    public void OpenReportDesigner(string? design)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.Dialogs.ShowReportDesigner(() => new ReportDesignerViewModel(Designs, vm.Dialogs, () => vm.Selected?.Document, design)
        {
            Changed = () => (Report?.DataContext as ReportViewModel)?.RefreshDesigns(),
            Moved = (from, to) => (Report?.DataContext as ReportViewModel)?.DesignMoved(from, to),
            ShowReport = name =>
            {
                OpenReport();
                (Report?.DataContext as ReportViewModel)?.ShowDesign(name);
            },
        }, design);
    }

    void OnReport(object? sender, RoutedEventArgs e) => OpenReport();
    void OnReportDesigner(object? sender, RoutedEventArgs e) => OpenReportDesigner(null);
    void OnDocumentation(object? sender, RoutedEventArgs e) => Help.Open(HelpViewModel.StartId);
    void OnDokuSyntax(object? sender, RoutedEventArgs e) => Help.Open(HelpViewModel.SyntaxId);
    void OnCharlieTribute(object? sender, RoutedEventArgs e) => Help.Open(HelpViewModel.TributeId);

    void FollowSelectedTab(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainWindowViewModel.Selected)) return;
        var selected = ((MainWindowViewModel)sender!).Selected;
        if (Report is { DataContext: ReportViewModel report } rw)
        {
            if (selected is { } t) report.Retarget(t);
            else rw.Close();
        }
        if (CartridgeDrawing is not { } w) return;
        if (selected is { } tab) w.Document = tab.Document;
        else w.Close();
    }

    void OnCartridgeDrawing(object? sender, RoutedEventArgs e) => OpenCartridgeDrawing();

    /// <summary>Turning Kolbe's model on (the Model panel or Ctrl+B) shows its heat loss choices, or
    /// users never see them. Only in the window the user is in; the model a session starts with opens nothing. They are in the
    /// toolbar's Model panel, so the panel opens; picked in the panel, it just stays open.</summary>
    public void ShowHeatLossChoices()
    {
        if (!_parts.TryGetValue("ModelButton", out var c) || c is not Button { Flyout: { } panel } button || !button.IsVisible) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!_closed && !panel.IsOpen) panel.ShowAt(button);
        }, DispatcherPriority.Background);
    }

    static readonly KeyGesture[] UndoGestures = MenuBuilder.MainWindowGestures("Cmd_Undo");

    /// <summary>Ctrl/Cmd+Z, GRT's Edit ▸ Undo. A value still being typed in a field is taken back first:
    /// undoing the load would undo its previous change and the box would then overwrite it. With nothing typed it
    /// undoes the load's last step. Other text boxes keep their own undo.</summary>
    void OnUndoKey(object? sender, KeyEventArgs e)
    {
        if (OnProjectOrRedoKey(e)) return;
        if (!UndoGestures.Any(g => g.Matches(e))) return;
        var focused = FocusManager?.GetFocusedElement();
        if (focused is TextBox { DataContext: not FieldViewModel } or TextArea) return;   // the box's own undo
        e.Handled = true;
        if (focused is TextBox { DataContext: FieldViewModel field } box && box.Text != field.Text)
        {
            box.Text = field.Text;
            box.SelectAll();
        }
        else if (DataContext is MainWindowViewModel vm && vm.UndoCommand.CanExecute(null)) vm.UndoCommand.Execute(null);
    }

    /// <summary>Ctrl/Cmd+Shift+Z and GRT's Ctrl+Y (from the shortcut table, as the Keyboard shortcuts list shows them).</summary>
    internal static readonly KeyGesture[] RedoGestures = MenuBuilder.MainWindowGestures("Cmd_Redo");

    static readonly (KeyGesture[] Keys, Func<MainWindowViewModel, System.Windows.Input.ICommand> Command)[] ProjectKeys =
    [
        (MenuBuilder.MainWindowGestures("Cmd_OpenProject"), vm => vm.OpenProjectCommand),
        (MenuBuilder.MainWindowGestures("Cmd_SaveProject"), vm => vm.SaveProjectCommand),
        (MenuBuilder.MainWindowGestures("Cmd_SaveAsProject"), vm => vm.SaveAsProjectCommand),
    ];

    /// <summary>Edit ▸ Redo and File ▸ Open/Save/Save as project (Alt+O, Alt+S, Shift+Alt+S). Window key bindings
    /// would run before the focused text box sees the key, so they are handled here: a text box that is not a load
    /// field keeps its own redo, and on macOS every text box keeps Option+O/S, which type "ø" / "ß" there.
    /// Returns true when the key was one of these.</summary>
    bool OnProjectOrRedoKey(KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return false;
        var focused = FocusManager?.GetFocusedElement();
        System.Windows.Input.ICommand? command;
        if (RedoGestures.Any(g => g.Matches(e)))
        {
            if (focused is TextBox { DataContext: not FieldViewModel } or TextArea) return true;
            command = vm.RedoCommand;
        }
        else
        {
            command = ProjectKeys.FirstOrDefault(p => p.Keys.Any(g => g.Matches(e))).Command?.Invoke(vm);
            if (command == null) return false;
            if (OperatingSystem.IsMacOS() && focused is TextBox or TextArea) return true;
        }
        e.Handled = true;
        if (command.CanExecute(null)) command.Execute(null);
        return true;
    }

    // Edit ▸ Cut/Copy/Paste/Delete/Select all (GRT's MenuEditEvent): the text box that had the focus when the menu
    // was opened, with its selection then. Opening the menu takes the keyboard focus and a text box clears its
    // selection when it loses the focus, so both are noted on every press and key before the menu sees it. The text
    // boxes keep their own Ctrl/Cmd+X/C/V/A and Delete keys.
    Control? _editTarget;
    (int Start, int End) _editSelection;

    void NoteEditTarget(object? sender, RoutedEventArgs e)
    {
        if (EditBox.Of(FocusManager?.GetFocusedElement()) is { } box) NoteEditTarget(box);
    }

    void NoteEditTarget(EditBox box) => (_editTarget, _editSelection) = (box.Control, (box.SelectionStart, box.SelectionEnd));

    void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (EditBox.Of(e.Source) is { } box) NoteEditTarget(box);
        else if (e.Source is not (MenuItem or Menu)) _editTarget = null;
    }

    EditBox? EditTarget() =>
        _editTarget is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } c && TopLevel.GetTopLevel(c) == this ? EditBox.Of(c) : null;

    void OnEditMenuOpened(object? sender, RoutedEventArgs e)
    {
        if (e.Source != EditMenu) return;
        if (EditBox.Of(FocusManager?.GetFocusedElement()) is { } focused) NoteEditTarget(focused);   // the menu left the focus
        var box = EditTarget();
        var selected = box != null && _editSelection.Start != _editSelection.End;
        var editable = box is { IsReadOnly: false };
        var copyable = selected && box!.CanCopy;
        CutItem.IsEnabled = copyable && editable;
        CopyItem.IsEnabled = copyable;
        PasteItem.IsEnabled = editable;
        DeleteItem.IsEnabled = selected && editable;
        SelectAllItem.IsEnabled = box != null && box.Text.Length > 0;
    }

    /// <summary>Back in the box with its selection (so a field still commits its value when the user leaves it),
    /// then <paramref name="act"/>.</summary>
    void OnEdit(Action<EditBox> act)
    {
        if (EditTarget() is not { } box) return;
        var (start, end) = _editSelection;
        box.Control.Focus();
        var length = box.Text.Length;
        box.Select(Math.Clamp(start, 0, length), Math.Clamp(end, 0, length));
        act(box);
        NoteEditTarget(box);
    }

    void OnCut(object? sender, RoutedEventArgs e) => OnEdit(b => b.Cut());
    void OnCopy(object? sender, RoutedEventArgs e) => OnEdit(b => b.Copy());
    void OnPaste(object? sender, RoutedEventArgs e) => OnEdit(b => b.Paste());
    void OnSelectAll(object? sender, RoutedEventArgs e) => OnEdit(b => b.SelectAll());
    void OnDeleteSelection(object? sender, RoutedEventArgs e) => OnEdit(b => b.DeleteSelection());

    /// <summary>Ctrl/Cmd+V on a load's Shot group tab pastes the picture. Here, not in the tab: just after the tab is
    /// added or selected the focus is still outside it. Text boxes and parts with their own paste keep the key.</summary>
    void OnPicturePasteKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.V
            || !(e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            || FocusManager?.GetFocusedElement() is TextBox or TextArea
            || this.GetVisualDescendants().OfType<ShotGroupTabView>().FirstOrDefault(v => v.IsEffectivelyVisible) is not { } tab)
            return;
        e.Handled = true;
        tab.Body.PasteAsync().Forget();
    }

    // .grtload / .grtproject files dragged from a file manager open like File ▸ Open; a part that takes drops itself
    // (a note, the gallery, a shot group's picture) keeps them
    static IReadOnlyList<string> DroppedFiles(DragEventArgs e) =>
        MainWindowViewModel.Openable(e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>() ?? []);

    // AllowDrop is inherited from the window, so only a part that sets it itself counts
    bool TakenByAPart(DragEventArgs e) => e.Handled
        || (e.Source as Visual)?.GetSelfAndVisualAncestors().TakeWhile(v => v != this).OfType<Control>()
            .Any(c => c.IsSet(DragDrop.AllowDropProperty)) == true;

    void OnFileDragOver(object? sender, DragEventArgs e)
    {
        if (TakenByAPart(e)) return;
        e.DragEffects = DroppedFiles(e).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
    }

    async void OnFileDrop(object? sender, DragEventArgs e)
    {
        if (TakenByAPart(e) || DataContext is not MainWindowViewModel vm) return;
        var files = DroppedFiles(e);
        if (files.Count == 0) return;
        e.Handled = true;
        Activate();
        await HandlerGuard.RunAsync(this, () => vm.OpenDroppedAsync(files));
    }

    public MainWindow(MainWindowViewModel vm, Host? host) : this()
    {
        DataContext = vm;
        vm.PropertyChanged += FollowSelectedTab;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.Bnp1Model) && vm.Bnp1Model && IsActive && !vm.Shell.ShowingTab)
                ShowHeatLossChoices();   // Not when only another tab's model is shown
        };
        // Field TextBoxes commit on LostFocus: drop focus so a pending edit reaches the document first.
        vm.CommitPendingEdit = () => FocusManager?.Focus(null);
        _host = host;
        PositionChanged += (_, _) => { Track(); Raise("WindowMoved", true); };
        Resized += (_, _) => { Track(); Raise("WindowResized", true); };
        Activated += (_, _) =>
        {
            vm.Group?.Activate(vm);   // new documents of plugins and dialogs go to this window
            Raise("WindowActivate", false);
        };
        vm.Placement = () => Rect;
        Deactivated += (_, _) => Raise("WindowDeactivate", false);
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty) return;
            Track();
            switch (WindowState)
            {
                case WindowState.Minimized: Raise("WindowMinimize", false); break;
                case WindowState.Maximized: Raise("WindowMaximize", true); break;
                default: Raise("WindowRestore", true); break;
            }
        };
        Closed += (_, _) =>
        {
            Raise("WindowClosed", false);
            // the last window (or Quit): unowned, help would keep the app running; a window released with others
            // left keeps it
            if (vm.Group == null || vm.Group.All.Contains(vm)) Help.Window?.Close();
        };
        Track();
    }

    /// <summary>For PluginHostOptions.WindowBounds (called from plugin threads).</summary>
    public (int Left, int Top, int Width, int Height) PluginBounds { get { lock (_gate) return _bounds; } }

    void Track()
    {
        (int, int, int, int) b;
        lock (_gate) b = _bounds = WindowGeometry.ToPhysical(Position.X, Position.Y, Width, Height, DesktopScaling);
        if (WindowState != WindowState.Normal || _closed) return;
        if (_normal.Width == 0) _normal = b;   // the first bounds, before the window shows
        // Kept a moment later, and only if the window is still normal then. Windows reports a maximize's new
        // place and size before its new state, which made the full-screen bounds the "normal" ones.
        Dispatcher.UIThread.Post(() =>
        {
            if (WindowState == WindowState.Normal && !_closed) _normal = b;
        }, DispatcherPriority.Background);
    }

    // the bounds before maximizing, for the project file and the session
    (int Left, int Top, int Width, int Height) _normal;

    // The state the window was last in while open. The session is written after the last window has closed,
    // when a closed window's own WindowState no longer says how it was left (it always reopened as a normal window).
    WindowState _state = WindowState.Normal;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty && !_closed && WindowState != WindowState.Minimized) _state = WindowState;
    }

    /// <summary>GRT's &lt;window&gt; of a project: the normal bounds (desktop pixels) and whether it is maximized
    /// (full screen counts as maximized for GRT's project file, and is kept as full screen for the session); a
    /// minimized window keeps the state it had before.</summary>
    public WindowRect Rect => new(_normal.Left, _normal.Top, _normal.Width, _normal.Height,
        _state is WindowState.Maximized or WindowState.FullScreen, _state == WindowState.FullScreen);

    /// <summary>Puts the window (before it is shown) at a project's or the session's rectangle; false when the
    /// rectangle is off every screen (a monitor removed since), then the caller places it.</summary>
    public bool Place(WindowRect? r)
    {
        if (r is not { Width: > 0, Height: > 0 } rect) return false;
        var corner = new PixelPoint(rect.X, rect.Y);
        var screen = Screens.All.FirstOrDefault(s => s.WorkingArea.Contains(corner + new PixelPoint(40, 10)));
        if (screen == null) return false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = corner;
        Width = rect.Width / screen.Scaling;
        Height = rect.Height / screen.Scaling;
        _normal = (rect.X, rect.Y, rect.Width, rect.Height);
        if (rect.FullScreen) WindowState = WindowState.FullScreen;
        else if (rect.Maximized) WindowState = WindowState.Maximized;
        return true;
    }

    /// <summary>GRT's WindowOffset: a new window cascades from <paramref name="from"/>, at its size.</summary>
    public void CascadeFrom(MainWindow from)
    {
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = from.Position + new PixelPoint(MainWindows.Offset, MainWindows.Offset);
        (Width, Height) = (from.Width, from.Height);
    }

    void Raise(string name, bool withBounds) => _host?.RaiseWindowEvent(name, withBounds ? PluginBounds : null);

    /// <summary>Closing one window asks for its changed loads and project; with other windows left its files close
    /// (GRT's File ▸ Close), the last one ends the program. Quit already asked in every window. The window's own X
    /// with other windows open first asks GRT's Back / Quit program / Close window: Quit closes every window,
    /// so the next start opens them all again; Close window closes this one only.</summary>
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_confirmed || DataContext is not MainWindowViewModel vm || vm.Group is { Quitting: true }) return;
        e.Cancel = true;
        var titleBar = !e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing;
        // async void: a failure is shown and the window stays open, it never ends the app
        await HandlerGuard.RunAsync(this, async () =>
        {
            if (titleBar)
                switch (await vm.AskTitleBarCloseAsync())
                {
                    case Services.CloseWindowChoice.Back:
                        return;
                    case Services.CloseWindowChoice.Quit:
                        if (vm.Group is { } group) await group.QuitAsync();
                        return;
                }
            if (!await vm.ConfirmCloseWindowAsync()) return;
            _confirmed = true;
            Close();
            // an owned window refused the close: still open as it was, and the next close asks again
            if (!_closed) _confirmed = false;
        });
    }

    /// <summary>Released from the group only once really closed (before the Closed handlers run, which look at the
    /// group), so a canceled close keeps the window's files.</summary>
    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        if (_confirmed && DataContext is MainWindowViewModel vm) vm.Group?.Release(vm);
        base.OnClosed(e);
    }

    /// <summary>File ▸ Quit (Ctrl+Q): every window, asking for each one's changes first.</summary>
    void Quit()
    {
        if (DataContext is MainWindowViewModel { Group: { } group }) _ = group.QuitAsync();
        else Close();
    }

    void OnExit(object? sender, RoutedEventArgs e) => Quit();

    /// <summary>View > Reset Window Positions: every open window back to the size and place it opened with.</summary>
    void OnResetWindows(object? sender, RoutedEventArgs e)
    {
        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            WindowHome.ResetAll(desktop.Windows);
        (DataContext as MainWindowViewModel)?.ResetSplits();   // shared: every window follows
    }
}
