// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Text.Json;

namespace Grt.App.ViewModels;

/// <summary>What a <see cref="MenuEntry"/> is: a menu item (or a toolbar button), a separator, or one of the toolbar's
/// special parts.</summary>
public enum MenuKind { Item, Separator, Units, Update, ModelPanel, PluginButtons }

/// <summary>A menu item's tick: none, a check box or a radio button.</summary>
public enum MenuToggle { None, CheckBox, Radio }

/// <summary>One entry of the main window's menu, toolbar or tab menu. Plain data, no UI types: the desktop
/// builds Avalonia controls from it (Views/MenuBuilder.cs), GMP Web renders it from JSON (<see cref="MenuModel.ToJson"/>)
/// and tools/parity/parity-manifest.py reads this file's source, so the entries in <see cref="MenuModel"/> keep to
/// object initializers of literals.
/// Paths (<see cref="Command"/>, <see cref="ParameterPath"/>, <see cref="List"/>, <see cref="TextPath"/>,
/// <see cref="TipPath"/>) are property paths on <see cref="MainWindowViewModel"/> ("Selected." for the selected tab).
/// A condition (<see cref="Checked"/>, <see cref="Enabled"/>, <see cref="Visible"/>) is "Path" (a bool),
/// "Path != null", "Path has Flag" (a <see cref="Panels"/> flag) or "Path == Number".</summary>
public sealed record MenuEntry
{
    public MenuEntry(string? key = null) => Key = key;

    /// <summary>The Strings key of the header (a toolbar button's tip); null for a separator.</summary>
    public string? Key { get; init; }
    public MenuKind Kind { get; init; }
    /// <summary>The desktop control's name, for the window's code and the tests (MainWindow.Part).</summary>
    public string? Name { get; init; }
    /// <summary>The command's path ("NewCommand", "Selected.PickCommand").</summary>
    public string? Command { get; init; }
    /// <summary>A fixed command parameter (a <see cref="Panels"/> flag, a number as text, a link).</summary>
    public object? Parameter { get; init; }
    /// <summary>The command parameter's path ("Selected.Groups[0]"; "." is the tab itself in the tab menu).</summary>
    public string? ParameterPath { get; init; }
    /// <summary>A view action instead of a command: the main window's handler of that name ("OnExit").</summary>
    public string? Click { get; init; }
    /// <summary>The shortcut shown in the menu (a toolbar button's HotKey) in Avalonia's KeyGesture text.</summary>
    public string? Gesture { get; init; }
    /// <summary>macOS's shortcut when it is not <see cref="Gesture"/> with Ctrl as Cmd (see <see cref="MacGesture"/>).</summary>
    public string? Mac { get; init; }
    /// <summary>The window binds <see cref="Gesture"/> (a menu item's gesture is only shown otherwise).</summary>
    public bool Binds { get; init; }
    public MenuToggle Toggle { get; init; }
    /// <summary>The radio group (data only: the desktop leaves its radio items ungrouped, as before).</summary>
    public string? Group { get; init; }
    public string? Checked { get; init; }
    public string? Enabled { get; init; }
    public string? Visible { get; init; }
    /// <summary>The Strings key of a tooltip.</summary>
    public string? Tip { get; init; }
    /// <summary>A tooltip's path (the units button's tip names the set in use).</summary>
    public string? TipPath { get; init; }
    /// <summary>A button's text path (the update button's caption).</summary>
    public string? TextPath { get; init; }
    /// <summary>A button's fixed text (not translated).</summary>
    public string? Text { get; init; }
    /// <summary>A toolbar picture: a ToolbarIcon name, or a geometry resource for <see cref="MenuKind.Units"/>.</summary>
    public string? Icon { get; init; }
    /// <summary>The path of a list the items are made from (the recent files, the languages, the plugins).</summary>
    public string? List { get; init; }
    /// <summary>Desktop only: a browser has no such window, quit or local plugins.</summary>
    public bool DesktopOnly { get; init; }
    /// <summary>Shown while BNP1 is offered (Services.Bnp1Startup.Available; on the toolbar ToolbarShown).</summary>
    public bool Bnp1 { get; init; }
    public IReadOnlyList<MenuEntry> Items { get; init; } = [];

    public bool IsSeparator => Kind == MenuKind.Separator;

    /// <summary>macOS's shortcut: <see cref="Mac"/>, else <see cref="Gesture"/> with Ctrl+ as Cmd+, else the same.</summary>
    public string? MacGesture => Mac ?? (Gesture is { } g && g.StartsWith("Ctrl+", StringComparison.Ordinal) ? "Cmd+" + g[5..] : Gesture);

    /// <summary>This entry and every entry below it, in menu order.</summary>
    public IEnumerable<MenuEntry> Flatten() => Items.SelectMany(i => i.Flatten()).Prepend(this);
}

/// <summary>The main window's menu bar, toolbar and tab menu as data, in the order shown. GRT's menus; the comments
/// name where an item came from.</summary>
public static class MenuModel
{
    static MenuEntry Sep => new() { Kind = MenuKind.Separator };

    /// <summary>The menu bar.</summary>
    public static readonly IReadOnlyList<MenuEntry> Main =
    [
        new("Menu_File")
        {
            Items =
            [
                new("Cmd_New") { Command = "NewCommand", Gesture = "Ctrl+N" },
                new("Cmd_NewWindow") { Command = "NewWindowCommand", Gesture = "Ctrl+Shift+N", Binds = true, DesktopOnly = true },
                Sep,
                new("Cmd_Open") { Command = "OpenCommand", Gesture = "Ctrl+O" },
                new("Cmd_OpenToNewWindow") { Command = "OpenToNewWindowCommand", Gesture = "Ctrl+Shift+O" },
                new("Menu_LastOpened") { Name = "RecentMenu", List = "Recent", Enabled = "HasRecent" },
                new("Cmd_Save") { Command = "SaveCommand", Gesture = "Ctrl+S" },
                new("Cmd_SaveAs") { Command = "SaveAsCommand", Gesture = "Ctrl+Shift+S" },
                // F5 stays on the toolbar button
                new("Cmd_Refresh") { Command = "RefreshCommand", Gesture = "Ctrl+R", Binds = true },
                Sep,
                // windows and projects; Alt+O/S/Shift+Alt+S and Redo are in OnUndoKey
                new("Cmd_OpenProject") { Command = "OpenProjectCommand", Gesture = "Alt+O" },
                // The projects opened or saved, as Last opened lists the files
                new("Menu_RecentProjects") { Name = "RecentProjectsMenu", List = "RecentProjects", Enabled = "HasRecentProjects" },
                new("Cmd_SaveProject") { Command = "SaveProjectCommand", Gesture = "Alt+S" },
                new("Cmd_SaveAsProject") { Command = "SaveAsProjectCommand", Gesture = "Shift+Alt+S" },
                new("Cmd_ShowProjectOnDisk") { Command = "ShowProjectOnDiskCommand" },
                new("Cmd_CloseProject") { Command = "CloseProjectCommand" },
                Sep,
                new("Cmd_ExportResults") { Command = "ExportResultsCommand" },
                new("Cmd_ExportResultsDiagram") { Command = "ExportResultsDiagramCommand" },
                Sep,
                new("Cmd_CloseWindow") { Command = "CloseWindowCommand", DesktopOnly = true },
                // Cmd+` on macOS (Cmd+W closes there), GRT's Ctrl+W elsewhere
                new("Cmd_ChangeWindow") { Command = "ChangeWindowCommand", Gesture = "Ctrl+W", Mac = "Cmd+OemTilde", Binds = true, DesktopOnly = true },
                Sep,
                // the window binds Ctrl+Q in code (MainWindow.axaml.cs)
                new("Cmd_Exit") { Click = "OnExit", Gesture = "Ctrl+Q", DesktopOnly = true },
            ],
        },
        new("Menu_Edit")
        {
            Name = "EditMenu",
            Items =
            [
                new("Cmd_Undo") { Command = "UndoCommand", Gesture = "Ctrl+Z" },
                new("Cmd_Redo") { Command = "RedoCommand", Gesture = "Ctrl+Shift+Z" },
                Sep,
                new("Cmd_Cut") { Name = "CutItem", Click = "OnCut", Gesture = "Ctrl+X" },
                new("Cmd_Copy") { Name = "CopyItem", Click = "OnCopy", Gesture = "Ctrl+C" },
                new("Cmd_Paste") { Name = "PasteItem", Click = "OnPaste", Gesture = "Ctrl+V" },
                new("Cmd_EditDelete") { Name = "DeleteItem", Click = "OnDeleteSelection", Gesture = "Delete" },
                Sep,
                new("Cmd_SelectAll") { Name = "SelectAllItem", Click = "OnSelectAll", Gesture = "Ctrl+A" },
                Sep,
                // Find/Replace.. and Continue search.. (MainWindow.Find.cs)
                new("Cmd_FindReplace") { Name = "FindItem", Click = "OnFindReplace", Gesture = "Ctrl+F" },
                new("Cmd_ContinueSearch") { Name = "ContinueItem", Click = "OnContinueSearch", Gesture = "F3" },
            ],
        },
        new("Menu_View")
        {
            Items =
            [
                new("Units_Metric") { Command = "UseMetricCommand", Toggle = MenuToggle.Radio, Group = "Units", Checked = "Selected.IsMetric" },
                new("Units_Imperial") { Command = "UseImperialCommand", Toggle = MenuToggle.Radio, Group = "Units", Checked = "Selected.IsImperial" },
                new("Units_Default") { Command = "UseDefaultUnitsCommand", Toggle = MenuToggle.Radio, Group = "Units", Checked = "Selected.IsDefaultUnits" },
                new("Cmd_ChangeLanguage") { Name = "LanguageMenu", List = "Languages.Items" },
                Sep,
                new("Cmd_Dimensioning") { Command = "ToggleDimensioningCommand", Toggle = MenuToggle.CheckBox, Checked = "Dimensioning" },
                new("Cmd_ValuesTable") { Command = "ToggleValuesTableCommand", Toggle = MenuToggle.CheckBox, Checked = "ValuesTable" },
                new("Cmd_Effect3D") { Command = "ToggleEffect3DCommand", Toggle = MenuToggle.CheckBox, Checked = "Effect3D" },
                new("Cmd_EffectGlow") { Command = "ToggleGlowCommand", Toggle = MenuToggle.CheckBox, Checked = "Glow" },
                Sep,
                new("Menu_ResultsDiagram")
                {
                    Items =
                    [
                        new("Cmd_ResultValues") { Name = "ResultValuesItem", Command = "OpenResultValuesCommand" },
                        Sep,
                        new("Cmd_DiagramTravel") { Command = "UseTravelAxisCommand", Toggle = MenuToggle.Radio, Group = "Axis", Checked = "IsTravelAxis" },
                        new("Cmd_DiagramTime") { Command = "UseTimeAxisCommand", Toggle = MenuToggle.Radio, Group = "Axis", Checked = "IsTimeAxis" },
                        Sep,
                        // ours: where the results column sits (Gordon's Window mode let panels be dragged around); each
                        // column keeps its width, View ▸ Reset Window Positions puts it back on the right
                        new("Cmd_ResultsLeft") { Command = "PlaceResultsCommand", Parameter = Grt.Core.PaneSplits.ResultsLeft, Toggle = MenuToggle.Radio, Group = "ResultsAt", Checked = "IsResultsLeft" },
                        new("Cmd_ResultsMiddle") { Command = "PlaceResultsCommand", Parameter = Grt.Core.PaneSplits.ResultsMiddle, Toggle = MenuToggle.Radio, Group = "ResultsAt", Checked = "IsResultsMiddle" },
                        new("Cmd_ResultsRight") { Command = "PlaceResultsCommand", Parameter = Grt.Core.PaneSplits.ResultsRight, Toggle = MenuToggle.Radio, Group = "ResultsAt", Checked = "IsResultsRight" },
                    ],
                },
                new("Cmd_PropellantGraph") { Command = "TogglePropellantGraphCommand", Toggle = MenuToggle.CheckBox, Checked = "PropellantGraph" },
                // The info line above the panels, on by default; off gives its room to the panels
                new("Cmd_Inspector") { Command = "ToggleInspectorCommand", Toggle = MenuToggle.CheckBox, Checked = "Inspector" },
                Sep,
                new("Cmd_Appearance") { Command = "OpenAppearanceCommand" },
                new("Cmd_MonoIcons") { Command = "ToggleMonoIconsCommand", Toggle = MenuToggle.CheckBox, Checked = "MonoIcons" },
                new("Cmd_TextSize") { Command = "OpenTextSizeCommand" },
                new("Cmd_ResetWindows") { Click = "OnResetWindows" },
                Sep,
                // ours: the note about the red/orange/green boxes; "Don't show this again" unticks it
                new("Cmd_VerifyNotice") { Command = "ToggleVerifyNoticeCommand", Toggle = MenuToggle.CheckBox, Checked = "VerifyNotice" },
                new("Cmd_ArrangementAtStartup") { Command = "ToggleArrangementAtStartupCommand", Toggle = MenuToggle.CheckBox, Checked = "ArrangementAtStartup" },
                new("Cmd_ExpertMode") { Command = "ToggleExpertModeCommand", Toggle = MenuToggle.CheckBox, Checked = "ExpertMode" },
                new("Menu_PropertyFields")
                {
                    Items =
                    [
                        new("Panel_Caliber") { Command = "TogglePanelCommand", Parameter = Panels.Caliber, Toggle = MenuToggle.CheckBox, Checked = "ShownPanels has Caliber" },
                        new("Panel_Projectile") { Command = "TogglePanelCommand", Parameter = Panels.Projectile, Toggle = MenuToggle.CheckBox, Checked = "ShownPanels has Projectile" },
                        new("Panel_Propellant") { Command = "TogglePanelCommand", Parameter = Panels.Propellant, Toggle = MenuToggle.CheckBox, Checked = "ShownPanels has Propellant" },
                        new("Panel_CartridgeDrawing") { Command = "TogglePanelCommand", Parameter = Panels.Drawing, Toggle = MenuToggle.CheckBox, Checked = "ShownPanels has Drawing" },
                        new("Panel_ResultsDiagram") { Command = "TogglePanelCommand", Parameter = Panels.Results, Toggle = MenuToggle.CheckBox, Checked = "ShownPanels has Results" },
                        new("Panel_Compact") { Command = "TogglePanelCommand", Parameter = Panels.Compact, Toggle = MenuToggle.CheckBox, Checked = "ShownPanels has Compact" },
                    ],
                },
            ],
        },
        new("Menu_LoadData")
        {
            Items =
            [
                // Select caliber / projectile / propellant
                new("Cmd_PickCaliber") { Command = "Selected.PickCommand", ParameterPath = "Selected.Groups[0]", Gesture = "Ctrl+Shift+K", Binds = true, Enabled = "Selected != null" },
                new("Cmd_PickProjectile") { Command = "Selected.PickCommand", ParameterPath = "Selected.Groups[2]", Gesture = "Ctrl+Shift+G", Binds = true, Enabled = "Selected != null" },
                new("Cmd_PickPropellant") { Command = "Selected.PickCommand", ParameterPath = "Selected.Groups[3]", Gesture = "Ctrl+Shift+P", Binds = true, Enabled = "Selected != null" },
                Sep,
                new("Cmd_ShowDatasheet") { Name = "ShowDatasheetItem", Command = "ShowDatasheetCommand", Gesture = "Ctrl+Shift+D" },
                new("Cmd_CartridgeDrawing") { Click = "OnCartridgeDrawing", Gesture = "Ctrl+Shift+C", Enabled = "Selected != null" },
                new("Cmd_Report") { Click = "OnReport", Gesture = "Ctrl+Shift+R", Enabled = "Selected != null" },
                new("Cmd_ReportDesigner") { Name = "ReportDesignerItem", Click = "OnReportDesigner" },
                new("Cmd_GasLeakageEdit") { Command = "Selected.LeakageCommand", Enabled = "Selected != null" },
            ],
        },
        new("Menu_Extras")
        {
            Items =
            [
                // Opens with no load too (stand-alone, Close only). macOS: Cmd+F5 is VoiceOver and the F-keys need
                // Fn, so the five database and units shortcuts are Cmd+Alt+G/C/B/P/U there (gun, caliber, bullet, powder, units)
                new("Cmd_GunDb") { Command = "OpenGunDbCommand", Gesture = "Ctrl+F4", Mac = "Cmd+Alt+G", Binds = true },
                // bare F5 is Refresh
                new("Cmd_CaliberDb") { Command = "OpenCaliberDbCommand", Gesture = "Ctrl+F5", Mac = "Cmd+Alt+C", Binds = true },
                new("Cmd_ProjectileDb") { Command = "OpenProjectileDbCommand", Gesture = "Ctrl+F6", Mac = "Cmd+Alt+B", Binds = true },
                new("Cmd_PropellantDb") { Command = "OpenPropellantDbCommand", Gesture = "Ctrl+F7", Mac = "Cmd+Alt+P", Binds = true },
                // Edit Gordon's side of the database, behind a password
                new("Cmd_DbEdit") { Name = "DbEditItem", Command = "ToggleDbEditCommand", Toggle = MenuToggle.CheckBox, Checked = "DbEdit.KolbeOn",
                    TextPath = "DbEdit.MenuText" },   // Says so while BNP1's password unlocks only the Kolbe powders
                Sep,
                // back from the range: a USB copy's changes into this copy
                new("Cmd_BringBack") { Command = "BringBackCommand" },
                Sep,
                new("Cmd_UnitConverter") { Command = "OpenUnitConverterCommand", Gesture = "Ctrl+F8", Mac = "Cmd+Alt+U", Binds = true },
                new("Cmd_BurnRateChart") { Command = "OpenBurnRateChartCommand", Gesture = "Ctrl+Shift+D1", Binds = true },
                new("Cmd_PowderSearch") { Command = "OpenPowderSearchCommand", Gesture = "Ctrl+Shift+D2", Binds = true, Enabled = "Selected != null" },
                new("Cmd_AeffCalculator") { Command = "Selected.AeffCommand", Gesture = "Ctrl+Shift+D3", Mac = "Cmd+Alt+D3", Binds = true, Enabled = "Selected != null" },
                new("Cmd_BlackPowder") { Command = "OpenBlackPowderCommand", Gesture = "Ctrl+Shift+D4", Mac = "Cmd+Alt+D4", Binds = true },
                new("Cmd_ShotGroups") { Command = "OpenShotGroupsCommand", Gesture = "Ctrl+Shift+D5", Mac = "Cmd+Alt+D5", Binds = true },
                new("Cmd_Obt") { Command = "OpenObtCommand", Gesture = "Ctrl+Shift+D6", Binds = true, Enabled = "Selected != null" },
                new("Cmd_CartridgeDesigner") { Command = "OpenCartridgeDesignerCommand", Gesture = "Ctrl+Shift+D7", Binds = true },
                new("Cmd_BallisticCalculator") { Command = "OpenBallisticCalculatorCommand", Gesture = "Ctrl+Shift+D8", Binds = true, Enabled = "Selected != null" },
                new("Cmd_PowderCalibration") { Command = "OpenPowderCalibrationCommand", Gesture = "Ctrl+Shift+D9", Binds = true },   // A shortcut as the tools above
                // The two models, Kolbe's options and the Kolbe powders list are in the toolbar's Model panel
                // only (Views/ModelPanel.cs); their keys are in KeysOnly
            ],
        },
        // plugins run local programs: desktop only
        new("Menu_Plugins") { Name = "PluginsMenu", List = "PluginItems", DesktopOnly = true },
        new("Menu_Help")
        {
            Items =
            [
                new("Cmd_Documentation") { Click = "OnDocumentation", Gesture = "F1" },
                new("Cmd_DocumentationPdf") { Command = "OpenManualCommand", Gesture = "Shift+F1", Binds = true, Visible = "HasManualFolder" },
                new("Cmd_DokuSyntax") { Click = "OnDokuSyntax" },
                new("Cmd_Translate") { Name = "TranslateItem", Command = "OpenTranslateCommand" },
                // Every shortcut in one window (ViewModels/Shortcuts.cs); the window binds the key in code
                new("Cmd_KeyboardShortcuts") { Name = "KeyboardShortcutsItem", Click = "OnKeyboardShortcuts", Gesture = "Ctrl+OemQuestion", DesktopOnly = true },
                Sep,
                new("Cmd_Discord") { Command = "OpenLinkCommand", Parameter = MainWindowViewModel.DiscordUrl },
                // His tribute to Gordon, a help page (English only), just above Gordon's memorial site
                new("Cmd_CharlieTribute") { Click = "OnCharlieTribute" },
                new("Cmd_GordonMemorial") { Command = "OpenLinkCommand", Parameter = MainWindowViewModel.GordonMemorialUrl },
                new("Cmd_CheckUpdate") { Command = "CheckForUpdateCommand" },
                Sep,
                new("Cmd_About") { Command = "AboutCommand" },
            ],
        },
    ];

    /// <summary>The toolbar, left to right. A button's key is its tip; its gesture is its HotKey.</summary>
    public static readonly IReadOnlyList<MenuEntry> Toolbar =
    [
        // Shown while Bnp1Startup.ToolbarShown says so. The button names the model in use ("Model: Gordon's" / "Model:
        // Kolbe's") and opens the Model panel (Views/ModelPanel.cs): the two models and Kolbe's options as
        // segment buttons, the only place for them. The model isn't an Extra, so it stands first, in its own group before
        // New
        new() { Kind = MenuKind.ModelPanel, Name = "ModelButton", TextPath = "ModelButtonText", TipPath = "ModelTip", Bnp1 = true },
        new() { Kind = MenuKind.Separator, Bnp1 = true },
        new("Cmd_New") { Command = "NewCommand", Icon = "document_empty", Gesture = "Ctrl+N" },
        new("Cmd_Open") { Command = "OpenCommand", Icon = "folder_page", Gesture = "Ctrl+O" },
        new("Cmd_OpenToNewWindow") { Command = "OpenToNewWindowCommand", Icon = "folder_win", Gesture = "Ctrl+Shift+O" },
        new("Cmd_Save") { Command = "SaveCommand", Icon = "disk", Gesture = "Ctrl+S" },
        new("Cmd_SaveAs") { Command = "SaveAsCommand", Icon = "disk_go", Gesture = "Ctrl+Shift+S" },
        new("Cmd_Refresh") { Command = "RefreshCommand", Icon = "refresh", Gesture = "F5" },
        Sep,
        new("Cmd_ShowDatasheet") { Name = "DatasheetButton", Command = "ShowDatasheetCommand", Icon = "file_pdf", Gesture = "Ctrl+Shift+D" },
        new("Cmd_CartridgeDrawing") { Click = "OnCartridgeDrawing", Icon = "cartridge_drawing", TipPath = "DrawingTip", Gesture = "Ctrl+Shift+C", Enabled = "Selected != null" },
        new("Cmd_Report") { Click = "OnReport", Icon = "textdoc_dia", Gesture = "Ctrl+Shift+R", Enabled = "Selected != null" },
        Sep,
        new("Cmd_GunDb") { Command = "OpenGunDbCommand", Icon = "gun_stg" },
        new("Cmd_CaliberDb") { Command = "OpenCaliberDbCommand", Icon = "caliber_db" },
        new("Cmd_ProjectileDb") { Command = "OpenProjectileDbCommand", Icon = "projectile_db" },
        new("Cmd_PropellantDb") { Command = "OpenPropellantDbCommand", Icon = "propellant_db" },
        Sep,
        new("Cmd_UnitConverter") { Command = "OpenUnitConverterCommand", Icon = "converter" },
        new("Cmd_BurnRateChart") { Command = "OpenBurnRateChartCommand", Icon = "table_heatmap" },
        new("Cmd_AeffCalculator") { Command = "Selected.AeffCommand", Icon = "laufprofil", Enabled = "Selected != null" },
        new("Cmd_BlackPowder") { Command = "OpenBlackPowderCommand", Icon = "cannon" },
        new("Cmd_ShotGroups") { Command = "OpenShotGroupsCommand", Icon = "target_holes" },
        new("Cmd_Obt") { Command = "OpenObtCommand", Icon = "obt", Enabled = "Selected != null" },
        new("Cmd_PowderSearch") { Command = "OpenPowderSearchCommand", Icon = "chart_propellant", Enabled = "Selected != null" },
        new("Cmd_CartridgeDesigner") { Command = "OpenCartridgeDesignerCommand", Icon = "cartridge_draft" },
        Sep,
        // Metric <-> Imperial (Default -> Imperial); the tip names the set in use
        new() { Kind = MenuKind.Units, Name = "UnitsButton", Command = "Selected.CycleUnitsCommand", TipPath = "Selected.UnitsTip", Icon = "IconUnits", Enabled = "Selected != null" },
        Sep,
        // GRT's tbUpdateAvailable: shown once a newer version is read
        new() { Kind = MenuKind.Update, Name = "UpdateButton", Command = "ShowUpdateCommand", TextPath = "Updates.Caption", Visible = "Updates.IsAvailable" },
        // Many users never open the menus, so Extras > Ballistic calculator is here too
        new("Cmd_BallisticCalculator") { Name = "BallisticButton", Command = "OpenBallisticCalculatorCommand", Icon = "ballistic", Enabled = "Selected != null" },
        new("Cmd_PowderCalibration") { Name = "PowderCalibrationButton", Command = "OpenPowderCalibrationCommand", Icon = "powder_calibration" },
        new() { Kind = MenuKind.PluginButtons, List = "PluginButtons", DesktopOnly = true },
    ];

    /// <summary>A tab's right-click menu; "." is the tab.</summary>
    public static readonly IReadOnlyList<MenuEntry> Tab =
    [
        new("Cmd_NewTab") { Command = "NewCommand" },
        new("Cmd_CreateCopy") { Command = "CreateCopyCommand", ParameterPath = "." },
        new("Cmd_CreateCopyWithAttachments") { Command = "CreateCopyWithAttachmentsCommand", ParameterPath = "." },
        new("Cmd_ShowFileOnDisk") { Command = "ShowOnDiskCommand", ParameterPath = "." },
        Sep,
        new("Cmd_CloseTab") { Command = "CloseTabCommand", ParameterPath = "." },
    ];

    /// <summary>Keys the window binds with no menu item of their own (tools/parity/parity-manifest.py reads them too).
    /// They are the Model panel's (no longer in Extras), and Help ▸ Keyboard shortcuts lists them as the group Model.
    /// Ctrl+B the other model, Ctrl+Shift+B compare (Ctrl+C is Copy), Ctrl+H the next heat loss choice
    /// down; macOS keeps Cmd+H (Hide) and Cmd+Alt+H (Hide Others). Ctrl+Shift+V the covolume.</summary>
    public static readonly IReadOnlyList<MenuEntry> KeysOnly =
    [
        new("Cmd_Bnp1Model") { Command = "ToggleBnp1ModelCommand", Gesture = "Ctrl+B", Binds = true, Bnp1 = true },
        new("Cmd_CompareGrt") { Command = "ToggleCompareGrtCommand", Gesture = "Ctrl+Shift+B", Binds = true, Bnp1 = true },
        new("Menu_Bnp1HeatLoss") { Command = "NextBnp1HeatLossCommand", Gesture = "Ctrl+H", Mac = "Cmd+Shift+H", Binds = true, Bnp1 = true },
        new("Cmd_Bnp1Covolume") { Command = "ToggleBnp1CovolumeCommand", Gesture = "Ctrl+Shift+V", Binds = true, Bnp1 = true },
    ];

    /// <summary>The menu entries whose gesture the window binds (the rest are shown only, or bound elsewhere).</summary>
    public static IEnumerable<MenuEntry> KeyBindings => Main.SelectMany(m => m.Flatten()).Concat(KeysOnly).Where(e => e.Binds);

    /// <summary>The three lists as JSON for GMP Web: {"main":[..],"toolbar":[..],"tab":[..]}, each entry with its
    /// set fields only (camelCase; "macGesture" filled in; a parameter as text). <paramref name="text"/> adds each
    /// key's text ("text"; the menu's "_" Alt letter kept) and tip ("tipText").</summary>
    public static string ToJson(Func<string, string>? text = null)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            foreach (var (name, list) in new[] { ("main", Main), ("toolbar", Toolbar), ("tab", Tab) })
            {
                w.WritePropertyName(name);
                Write(w, list, text);
            }
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    static void Write(Utf8JsonWriter w, IReadOnlyList<MenuEntry> list, Func<string, string>? text)
    {
        w.WriteStartArray();
        foreach (var e in list)
        {
            w.WriteStartObject();
            if (e.Kind != MenuKind.Item) w.WriteString("kind", Camel(e.Kind.ToString()));
            Str(w, "key", e.Key);
            if (text != null && e.Key != null) w.WriteString("text", text(e.Key));
            Str(w, "name", e.Name);
            Str(w, "command", e.Command);
            if (e.Parameter != null) w.WriteString("parameter", Convert.ToString(e.Parameter, System.Globalization.CultureInfo.InvariantCulture));
            Str(w, "parameterPath", e.ParameterPath);
            Str(w, "click", e.Click);
            Str(w, "gesture", e.Gesture);
            Str(w, "macGesture", e.MacGesture);
            if (e.Binds) w.WriteBoolean("binds", true);
            if (e.Toggle != MenuToggle.None) w.WriteString("toggle", Camel(e.Toggle.ToString()));
            Str(w, "group", e.Group);
            Str(w, "checked", e.Checked);
            Str(w, "enabled", e.Enabled);
            Str(w, "visible", e.Visible);
            Str(w, "tip", e.Tip);
            if (text != null && e.Tip != null) w.WriteString("tipText", text(e.Tip));
            Str(w, "tipPath", e.TipPath);
            Str(w, "textPath", e.TextPath);
            Str(w, "fixedText", e.Text);
            Str(w, "icon", e.Icon);
            Str(w, "list", e.List);
            if (e.DesktopOnly) w.WriteBoolean("desktopOnly", true);
            if (e.Bnp1) w.WriteBoolean("bnp1", true);
            if (e.Items.Count > 0)
            {
                w.WritePropertyName("items");
                Write(w, e.Items, text);
            }
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    static void Str(Utf8JsonWriter w, string name, string? value)
    {
        if (value != null) w.WriteString(name, value);
    }

    static string Camel(string s) => char.ToLowerInvariant(s[0]) + s[1..];
}
