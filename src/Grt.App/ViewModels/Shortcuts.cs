// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;

namespace Grt.App.ViewModels;

/// <summary>One key of a shortcut in Avalonia's KeyGesture text ("Ctrl+Shift+N"); on macOS <see cref="Mac"/>, else
/// the same with Ctrl+ as Cmd+ (as <see cref="MenuEntry.MacGesture"/>).</summary>
public sealed record ShortcutKey(string Gesture, string? Mac = null)
{
    public string MacGesture => Mac ?? (Gesture.StartsWith("Ctrl+", StringComparison.Ordinal) ? "Cmd+" + Gesture[5..] : Gesture);

    public string On(bool mac) => mac ? MacGesture : Gesture;
}

/// <summary>One action and its keys. <see cref="Shared"/>: a key of it does something else in another row of the same
/// window, by where the focus is (Enter in a database window's search box searches, on a maker opens it).</summary>
public sealed record ShortcutRow(string Key, IReadOnlyList<ShortcutKey> Keys, bool Shared = false)
{
    public ShortcutRow(string key, params string[] gestures) : this(key, gestures.Select(g => new ShortcutKey(g)).ToList()) { }
}

/// <summary>Where a section's keys work: a main-window menu, one window or tab (shown "In this window: …") or any
/// list or value box.</summary>
public enum ShortcutScope { Menu, Window, Anywhere }

/// <summary>A group of the list. <see cref="Key"/> is the menu's or the window's Strings key; <see cref="Source"/>
/// names the file whose handlers the rows describe (the tests read its key bindings back).</summary>
public sealed record ShortcutSection(string Key, ShortcutScope Scope, IReadOnlyList<ShortcutRow> Rows)
{
    public string? Source { get; init; }
    /// <summary>Only while Kolbe's model is offered (the window opens from the Model panel only).</summary>
    public bool Bnp1 { get; init; }
}

/// <summary>Every keyboard shortcut of GMP in one table, for Help ▸ Keyboard shortcuts. The menu groups are made
/// from <see cref="MenuModel"/> (the menus' gestures, the toolbar's other HotKeys, <see cref="MenuModel.KeysOnly"/>);
/// the keys the main window handles in code without a menu gesture are <see cref="MainWindowExtras"/>, which the window
/// binds from here; the keys that only work in one window or tab are <see cref="Windows"/>, each checked against its
/// handlers by the tests (ShortcutsTests).</summary>
public static class Shortcuts
{
    /// <summary>The menu entry whose shortcut opens the list.</summary>
    public const string ListKey = "Cmd_KeyboardShortcuts";

    /// <summary>Main-window keys handled in code that are not a menu item's gesture: the menu item they belong to and
    /// the key. Ctrl+Y is GRT's other Redo (Ctrl, not Cmd, on macOS too).</summary>
    public static readonly IReadOnlyList<(string Key, ShortcutKey Shortcut)> MainWindowExtras =
    [
        ("Cmd_Redo", new ShortcutKey("Ctrl+Y", "Ctrl+Y")),
    ];

    /// <summary>The main window's code-handled keys of a menu item: its menu gesture, then its <see cref="MainWindowExtras"/>.</summary>
    public static IEnumerable<ShortcutKey> MainWindowKeys(string key)
    {
        if (MenuModel.Main.SelectMany(m => m.Flatten()).FirstOrDefault(e => e.Key == key && e.Gesture != null) is { } entry)
            yield return new ShortcutKey(entry.Gesture!, entry.Mac);
        foreach (var (k, s) in MainWindowExtras)
            if (k == key) yield return s;
    }

    static ShortcutRow Close => new("GunDb_Close", "Escape");

    /// <summary>Keys that work in one window or tab, or in any list or value box. Only keys a handler there really
    /// takes; a window's buttons' Alt letters are not listed.</summary>
    public static readonly IReadOnlyList<ShortcutSection> Windows =
    [
        // Avalonia's own list keys (ListBox, TreeView, the database lists)
        new("Keys_Lists", ShortcutScope.Anywhere,
        [
            new("Keys_MoveSelection", "Up", "Down"),
            new("Keys_Page", "PageUp", "PageDown"),
            new("Keys_FirstLast", "Home", "End"),
        ]),
        // Views/FieldKeys.cs
        new("Keys_ValueBoxes", ShortcutScope.Anywhere, [new("Keys_EnterCommits", "Enter")]) { Source = "FieldKeys.cs" },
        new("Find_Title", ShortcutScope.Window, [new("Find_Next", "F3"), Close]) { Source = "FindReplaceWindow.axaml" },
        new("Keys_Databases", ShortcutScope.Window,
        [
            new("Picker_New", "Ctrl+N"),
            new("Picker_Copy", "Ctrl+Shift+N"),
            new("Picker_Edit", "Ctrl+Shift+E"),
            new("Picker_Import", "Ctrl+I"),
            new("Picker_ExportSelected", "Ctrl+E"),
            new("Rd_Search", [new ShortcutKey("Enter")], Shared: true),
            new("Keys_OpenCloseMaker", [new ShortcutKey("Enter"), new ShortcutKey("Space"), new ShortcutKey("Right"), new ShortcutKey("Left")], Shared: true),
            Close,
        ]) { Source = "DbWindow.axaml" },
        new("GunDb_Title", ShortcutScope.Window,
        [
            new("GunDb_New", "Ctrl+N"),
            new("GunDb_Copy", "Ctrl+Shift+N"),
            new("GunDb_Edit", "Ctrl+Shift+E"),
            new("GunDb_Import", "Ctrl+I"),
            new("GunDb_Export", "Ctrl+E"),
            new("GunDb_Save", "Ctrl+S"),
            Close,
        ]) { Source = "GunDbWindow.axaml" },
        new("Cmd_CartridgeDesigner", ShortcutScope.Window,
        [
            new("Cmd_Undo", "Ctrl+Z"),
            new("Cmd_Save", "Ctrl+S"),
            new("Cmd_Open", "Ctrl+O"),
            new("ExpDrw_ExportAs", "Ctrl+Shift+E"),
            Close,
        ]) { Source = "CartridgeDesignerWindow.axaml" },
        // Views/DrawingZoom.cs; Esc closes the window once the whole drawing shows
        new("Cmd_CartridgeDrawing", ShortcutScope.Window,
        [
            new("Keys_ZoomInOut", "OemPlus", "OemMinus", "Add", "Subtract"),
            new("Keys_Scroll", "Up", "Down", "Left", "Right"),
            new("Keys_Page", "PageUp", "PageDown"),
            new("Keys_ZoomReset", "Home", "Escape"),
        ]) { Source = "CartridgeDrawingWindow.axaml" },
        new("Cmd_ShotGroups", ShortcutScope.Window,
        [
            new("Cmd_Undo", "Ctrl+Z"),
            new("Cmd_Save", "Ctrl+S"),
            new("Cmd_Open", "Ctrl+O"),
            new("Sg_PastePicture", "Ctrl+V"),
            new("Sg_DeletePoint", "Delete", "Back"),
            Close,
        ]) { Source = "ShotGroupWindow.axaml" },
        new("Calibration_Title", ShortcutScope.Window,
        [
            new("Calibration_Fit", "Ctrl+F"),
            new("Calibration_Abort", "Ctrl+B"),
            new("Calibration_Reset", "Ctrl+R"),
            new("Calibration_SaveUserDb", "Ctrl+S"),
            new("Calibration_Remove", "Delete"),
            Close,
        ]) { Source = "PowderCalibrationWindow.axaml" },
        new("Cmd_Report", ShortcutScope.Window, [new("Report_Print", "Ctrl+P"), Close]) { Source = "ReportWindow.axaml" },
        new("Preview_Title", ShortcutScope.Window, [new("Preview_Print", "Ctrl+P"), Close]) { Source = "PrintPreviewWindow.axaml" },
        new("Cmd_Documentation", ShortcutScope.Window, [new("Report_Print", "Ctrl+P"), Close]) { Source = "HelpWindow.axaml" },
        new("Cmd_Translate", ShortcutScope.Window,
        [
            new("Cmd_Save", "Ctrl+S"),
            new("Cmd_Open", "Ctrl+O"),
            new("Cmd_FindReplace", "Ctrl+F"),
            new("Tr_Confirm", "Ctrl+Enter"),
            Close,
        ]) { Source = "TranslateWindow.axaml" },
        new("Tr_SearchTitle", ShortcutScope.Window, [new("Tr_SearchAll", "Enter"), Close]) { Source = "TranslateSearchWindow.axaml" },
        new("Bnp1List_Title", ShortcutScope.Window, [new("Bnp1List_DeleteLines", "Delete"), Close]) { Source = "Bnp1PowdersWindow.axaml", Bnp1 = true },
        // Views/CellEditor.cs
        new("Keys_Measurements", ShortcutScope.Window,
        [
            new("Keys_CellBelow", "Enter"),
            new("Keys_CellNext", "Tab"),
            new("Keys_CellPrevious", "Shift+Tab"),
            new("Cancel", "Escape"),
        ]) { Source = "CellEditor.cs" },
        new("Keys_Pictures", ShortcutScope.Window,
        [
            new("Cmd_Cut", "Ctrl+X"),
            new("Cmd_Copy", "Ctrl+C"),
            new("Cmd_Paste", "Ctrl+V"),
            new("Cmd_SelectAll", "Ctrl+A"),
            new("Cmd_EditDelete", "Delete", "Back"),
        ]) { Source = "GalleryTabView.axaml" },
        new("Keys_Title", ShortcutScope.Window,
        [
            new("Keys_Filter", "Ctrl+F"),
            new("Preview_Print", "Ctrl+P"),
            Close,
        ]) { Source = "KeyboardShortcutsWindow.axaml" },
    ];

    /// <summary>The main window's menus with a shortcut, in menu order: each item once, with its menu gesture, the
    /// toolbar button's other HotKey (Refresh's F5) and its code-only keys. Last the Model panel's keys
    /// (<see cref="MenuModel.KeysOnly"/>, not in a menu), only while Kolbe's model is offered.</summary>
    public static IReadOnlyList<ShortcutSection> Menus(bool bnp1)
    {
        var sections = new List<ShortcutSection>();
        foreach (var menu in MenuModel.Main)
        {
            var rows = new List<ShortcutRow>();
            foreach (var e in menu.Items.SelectMany(i => i.Flatten()))
            {
                if (e.Gesture == null || e.Key == null || (e.Bnp1 && !bnp1) || rows.Any(r => r.Key == e.Key)) continue;
                var keys = new List<ShortcutKey> { new(e.Gesture, e.Mac) };
                foreach (var other in MenuModel.Toolbar)
                    if (other.Key == e.Key && other.Gesture != null && keys.All(k => k.Gesture != other.Gesture))
                        keys.Add(new ShortcutKey(other.Gesture, other.Mac));
                foreach (var (k, s) in MainWindowExtras)
                    if (k == e.Key) keys.Add(s);
                rows.Add(new ShortcutRow(e.Key, keys));
            }
            if (rows.Count > 0) sections.Add(new ShortcutSection(menu.Key!, ShortcutScope.Menu, rows));
        }
        var model = MenuModel.KeysOnly.Where(e => !e.Bnp1 || bnp1).Select(e => new ShortcutRow(e.Key!, [new ShortcutKey(e.Gesture!, e.Mac)])).ToList();
        if (model.Count > 0) sections.Add(new ShortcutSection("Model_Panel", ShortcutScope.Menu, model));
        return sections;
    }

    /// <summary>Every group: the menus, then the windows and tabs.</summary>
    public static IReadOnlyList<ShortcutSection> All(bool bnp1) => [.. Menus(bnp1), .. Windows.Where(w => bnp1 || !w.Bnp1)];

    /// <summary>A key as the user reads it: "Ctrl+Shift+N", "Page Up"; on macOS the symbols, "⌘⇧N".</summary>
    public static string Format(string gesture, bool mac)
    {
        var parts = gesture.Split('+');
        var key = KeyName(parts[^1], mac);
        var mods = parts[..^1];
        if (!mac) return string.Join("+", mods.Select(m => m == "Cmd" ? "Ctrl" : m).Append(key));
        var sb = new StringBuilder();
        // macOS writes them in this order
        foreach (var (mod, symbol) in new[] { ("Ctrl", "⌃"), ("Alt", "⌥"), ("Shift", "⇧"), ("Cmd", "⌘") })
            if (mods.Contains(mod)) sb.Append(symbol);
        return sb.Append(key).ToString();
    }

    static string KeyName(string key, bool mac) => key switch
    {
        _ when key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1]) => key[1..],
        "OemTilde" => "`",
        "OemQuestion" => "/",
        "OemPlus" => "+",
        "OemMinus" => "-",
        "Add" => mac ? "+ (keypad)" : "Num +",
        "Subtract" => mac ? "- (keypad)" : "Num -",
        "PageUp" => "Page Up",
        "PageDown" => "Page Down",
        "Escape" => "Esc",
        "Up" => "↑",
        "Down" => "↓",
        "Left" => "←",
        "Right" => "→",
        "Return" or "Enter" => mac ? "↩" : "Enter",
        "Back" => mac ? "⌫" : "Backspace",
        "Delete" => mac ? "⌦" : "Delete",
        "Tab" => mac ? "⇥" : "Tab",
        _ => key,
    };

    /// <summary>A row's keys as shown: each key formatted, ", " between.</summary>
    public static string KeysText(ShortcutRow row, bool mac) => string.Join(", ", row.Keys.Select(k => Format(k.On(mac), mac)));

    /// <summary>A section's heading: the menu's name, "In this window: …" for a window (its menu text without the
    /// trailing "…"), else the group's name.</summary>
    public static string Title(ShortcutSection s)
    {
        var name = Strings.Plain(s.Key).TrimEnd('…', '.', ' ');
        return s.Scope == ShortcutScope.Window ? Strings.Format("Keys_InWindow", name) : name;
    }
}
