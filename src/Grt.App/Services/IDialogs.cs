// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Services;

/// <summary>What an import file dialog offers: *.csv; *.csv, *.xls and *.xlsx; PressureTrace II *.ptc; GRTrace *.grtrace;
/// either trace file (the results diagram overlay).</summary>
public enum ImportFileKind { Csv, Excel, PressureTrace, GRTrace, Trace, Load, ShotMarker }

public enum SaveChoice { Save, Discard, Cancel }

/// <summary>GRT's answer when "Add to DB" finds the name already there.</summary>
public enum DuplicateChoice { Add, ShowSimilar, ShowAll, Cancel }

/// <summary>Powder Calibration's Save to user DB when the powder is already the user's own entry.</summary>
public enum CalibrationSaveChoice { Update, Copy, Cancel }

/// <summary>The answer when the load's gun isn't in the Gun Database: add it, pick a saved gun, or nothing.</summary>
public enum GunNoMatchChoice { AddToDb, Select, Cancel, Update }

/// <summary>The update window's buttons.</summary>
public enum UpdateChoice { Close, Download, Discord }

/// <summary>GRT's question when a main window's X is clicked with other windows open: go back, quit the program (every
/// window closes and comes back at the next start) or close just this window.</summary>
public enum CloseWindowChoice { Back, Quit, CloseWindow }

/// <summary>"Save to the database?" after the UBCS chart's OK on a load: Yes saves the code to the database and
/// the load, No to the load only, Back returns to the chart.</summary>
public enum UbcsDbChoice { Yes, No, Back }

/// <summary>Everything the view-models ask the user. Avalonia implementation: Dialogs; tests: FakeDialogs.</summary>
public interface IDialogs
{
    /// <summary>A .grtload to open, or null when canceled.</summary>
    Task<string?> OpenLoadAsync(string? startFolder);
    /// <summary>File ▸ Open..: the .grtload/.grtproject files picked (several at once), empty when canceled.</summary>
    Task<IReadOnlyList<string>> OpenLoadsAsync(string? startFolder);
    /// <summary>A path to save to, or null when canceled.</summary>
    Task<string?> SaveLoadAsync(string suggestedName, string? startFolder);
    /// <summary>File ▸ Open Project..: a .grtproject, or null when canceled.</summary>
    Task<string?> OpenProjectAsync(string? startFolder);
    /// <summary>File ▸ Save this window as Project..: a .grtproject path, or null when canceled.</summary>
    Task<string?> SaveProjectAsync(string suggestedName, string? startFolder);
    Task<SaveChoice> AskSaveChangesAsync(string caption);
    /// <summary>Closing the report page editor with unsaved text: Save, Don't save or Cancel.</summary>
    Task<SaveChoice> AskSavePageAsync(string page);
    Task<DuplicateChoice> AskDuplicateAsync(string name);

    /// <summary>Powder Calibration: update the user's own entry <paramref name="name"/>, save a dated copy, or cancel.</summary>
    Task<CalibrationSaveChoice> AskCalibrationSaveAsync(string name);
    /// <summary>The chosen DB row, or null when canceled.</summary>
    Task<DbItem?> PickAsync(DbPickerViewModel picker);
    Task ShowErrorAsync(string message);
    Task ShowInfoAsync(string message);
    /// <summary>One of GRT's alerts: its own title and one button.</summary>
    Task ShowAlertAsync(string title, string message, string button);
    /// <summary>A two-button GRT alert: true for <paramref name="yes"/> (the default), false for <paramref name="no"/>
    /// or closing it.</summary>
    Task<bool> AskAlertAsync(string title, string message, string yes, string no);
    /// <summary>Help ▸ About GRTMultiPlatform (and the macOS app menu's About).</summary>
    Task ShowAboutAsync();
    /// <summary>GRT's first-start question "Do you want to automatically check for updates in the future?" with Yes / No
    /// and "Do not show this anymore". Answers (Yes, the check box).</summary>
    Task<(bool Yes, bool DontAsk)> AskAutoUpdateCheckAsync();
    /// <summary>GRT's "Newest Version: {v}" / "up to date" alert with OK and Show Info; true for Show Info.</summary>
    Task<bool> ShowUpToDateAsync(string version);
    /// <summary>GRT's "Update Check" window: the heading and the release's changes, with Download, Discord and Close.</summary>
    Task<UpdateChoice> ShowUpdateInfoAsync(string heading, string text);
    /// <summary>GRT's LayoutChooseWin: Expert (true), Compact (false) or Skip (null), and "don't show again".</summary>
    Task<(bool? Expert, bool DontShow)> ChooseArrangementAsync();
    /// <summary>GRT's "Select Color.." for one color of the Appearance window: the chosen "#rrggbb", or null when
    /// canceled.</summary>
    Task<string?> PickColourAsync(string hex);
    /// <summary>True when the user chose <paramref name="yes"/>.</summary>
    Task<bool> ConfirmAsync(string message, string yes);
    /// <summary>The Gun Database's no-match question; Select is offered only when <paramref name="canSelect"/>.</summary>
    Task<GunNoMatchChoice> AskGunNoMatchAsync(string message, bool canSelect, bool canUpdate = false);
    /// <summary>A name field's "No exact match" (GRT's OpenFind): Add to DB, Show similar, Show all or Cancel.</summary>
    Task<DuplicateChoice> AskNoMatchAsync(string name);
    /// <summary>GRT's "Close Tab?" with the tab's full title: true for Yes, false for Back.</summary>
    Task<bool> AskCloseTabAsync(string title);
    /// <summary>A main window's X with other windows open: Back, Quit program or Close window (closing it = Back).</summary>
    Task<CloseWindowChoice> AskCloseWindowAsync();
    /// <summary>Shows the entry editor; true when saved.</summary>
    Task<bool> EditEntryAsync(EntryEditorViewModel editor);
    /// <summary>GRT's Select picture..: the uuid of the DB picture chosen, or null when canceled.</summary>
    Task<string?> SelectPictureAsync(PictureSelectViewModel select);
    /// <summary>Shows the gun editor; true when saved.</summary>
    Task<bool> EditGunAsync(GunEditorViewModel editor);
    /// <summary>Shows the Gun Database; returns when it is closed.</summary>
    Task ShowGunDbAsync(GunDbViewModel gunDb);
    /// <summary>GRT's ★ "Assist - Propellant Mass" on the mc row.</summary>
    Task ShowPowderMassAsync(PowderMassViewModel vm);
    Task ShowInitialPressureAsync(InitialPressureViewModel vm);

    /// <summary>GRT's ◇ "Info - Projectile bore resistance / friction" on the Bullet resistance row.</summary>
    Task ShowInfoFrictionAsync();
    /// <summary>GRT's ◇ "Info - Projectile construction / material" on the Construction / Material row.</summary>
    Task ShowInfoMaterialAsync(InfoMaterialViewModel vm);
    /// <summary>The ★ UBCS chart on the Construction / Material row: true on OK.</summary>
    Task<bool> ShowUbcsAsync(UbcsViewModel vm);
    /// <summary>"Save to the database?": the database has no, or another, UBCS code.</summary>
    Task<UbcsDbChoice> AskUbcsToDbAsync();
    /// <summary>GRT's "Info - Projectile Jump" behind the locked Bullet jump: true when the user ticked
    /// "Read &amp; understood" and pressed Unlock.</summary>
    Task<bool> ShowInfoGjumpAsync();

    /// <summary>GRT's ★ "Assist - Projectile tail" on the Tail type row.</summary>
    Task ShowTailAsync(TailViewModel vm);

    /// <summary>GRT's ★ "Loading ladder steps" on the ladder gap row.</summary>
    Task ShowLadderStepsAsync(LadderStepsViewModel vm);

    /// <summary>GRT's ★ "Assist - eff. cross section" on the Aeff row; also Extras ▸ Ctrl+Shift+3.</summary>
    Task ShowAeffAsync(AeffViewModel vm);

    /// <summary>The ★ on the Bulk density (Pcd) row: works Pcd out from weighed cases (GMP's own, GRT has none).</summary>
    Task ShowPcdAsync(PcdViewModel vm);

    /// <summary>Extras ▸ Bring back changes…: true when Bring back was pressed.</summary>
    Task<bool> ShowBringBackAsync(BringBackViewModel vm);

    /// <summary>Kolbe powders ▸ Import… of a User lines file: the tick list; true when Import was pressed.</summary>
    Task<bool> ShowImportUserLinesAsync(ImportUserLinesViewModel vm);

    /// <summary>Projectile Database ▸ Import… of a QuickLOAD bullet list: the tick list; true when Import was pressed.</summary>
    Task<bool> ShowImportBulletListAsync(ImportBulletListViewModel vm);

    /// <summary>Import ▸ ShotMarker: the strings of the export, each with a tick; true when Import was pressed.</summary>
    Task<bool> ShowShotMarkerImportAsync(ShotMarkerImportViewModel vm);

    /// <summary>Extras ▸ Unit converter: modeless and single (a second call brings the open window back).</summary>
    void ShowUnitConverter(UnitConverterViewModel vm);

    /// <summary>Extras ▸ Black Powder Calculator: modeless and single (a second call brings the open window back).</summary>
    void ShowBlackPowder(BlackPowderViewModel vm);

    /// <summary>View ▸ Results &amp; diagram ▸ Configure view of the result values; one at a time.</summary>
    void ShowResultValues(ResultValuesViewModel vm);

    /// <summary>Load Data ▸ Report Designer..: modeless and single; a second call brings the open window back and
    /// opens <paramref name="design"/> there (asking first about unsaved edits).</summary>
    void ShowReportDesigner(Func<ReportDesignerViewModel> vm, string? design);

    /// <summary>Edit ▸ Find/Replace..: modeless and single, owned by the main window; a second call shows
    /// <paramref name="vm"/> in the open window and brings it up.</summary>
    void ShowFindReplace(FindReplaceViewModel vm);

    /// <summary>View ▸ Text and Toolbar size..: modal; Apply / OK act through the view model.</summary>
    Task ShowTextSizeAsync(TextSizeViewModel vm);
    /// <summary>View ▸ Colors, Appearance..: modeless and single, next to the main window, done when it closes; Apply /
    /// OK act through the view model.</summary>
    Task ShowAppearanceAsync(AppearanceViewModel vm);

    /// <summary>Extras ▸ Propellant burn rate chart: modeless and single; the view model is made only when no window is
    /// open (a second call brings the open one back; a different <paramref name="key"/>, the load, opens a fresh one).</summary>
    void ShowBurnRateChart(Func<BurnRateChartViewModel> vm);

    /// <summary>The Kolbe powders list (Extras, Model panel): modeless and single; the view model is made only when
    /// no window is open (a second call brings the open one back). <paramref name="at"/>: the powder it opens at.</summary>
    void ShowBnp1Powders(Func<Bnp1PowdersViewModel> vm, PowderName? at = null);

    /// <summary>A question over a scrolling list (Kolbe powders ▸ Import…'s preview): true for
    /// <paramref name="yes"/>, false for Cancel.</summary>
    Task<bool> ConfirmListAsync(string message, string list, string yes) => ConfirmAsync(message + "\n\n" + list, yes);

    /// <summary>A message with OK and a check box (GRT's "Do not show this note again"); answers the check box.</summary>
    Task<bool> ShowNoteAsync(string title, string message, string checkbox);

    /// <summary>Extras ▸ Optimal Barrel Time: modeless and single; the view model is made only when no window is open
    /// (a second call brings the open one back; a different <paramref name="key"/>, the load, opens a fresh one).</summary>
    void ShowObt(Func<ObtViewModel> vm, object? key = null);

    /// <summary>OBT ▸ Auto Fit…: the guided fit window, modal over the OBT window.</summary>
    Task ShowObtAutoFitAsync(ObtAutoFitViewModel vm);

    /// <summary>Extras ▸ Ballistic calculator: modeless and single like OBT (its inputs are saved as they change).</summary>
    void ShowBallistic(Func<BallisticViewModel> vm, object? key = null);

    /// <summary>Ballistic calculator ▸ True the BC…: modal over the calculator; true when Keep in load was clicked. A host
    /// without the window keeps nothing.</summary>
    Task<bool> ShowBcTruingAsync(BcTruingViewModel vm) => Task.FromResult(false);
    /// <summary>Right-click ▸ Rename.. on the round count or tuner setting: the field's name and its optional Results
    /// line (a sign and a Cartridge length). The setup as edited, or null on Cancel. A host without the window keeps
    /// the names as they are.</summary>
    Task<UserFieldSetting?> RenameFieldAsync(string name, UserFieldSetting current) => Task.FromResult<UserFieldSetting?>(null);
    /// <summary>Extras ▸ Powder Calibration.. (Gordon's Specialist window): modeless and single.</summary>
    void ShowPowderCalibration(Func<PowderCalibrationViewModel> vm, object? key = null);

    /// <summary>Extras ▸ Parametric powder search: modeless, a new window each call (as GRT).</summary>
    void ShowPowderSynthesis(PowderSynthesisViewModel vm);

    /// <summary>Measurement ▸ Chrono vs Sim.., modeless.</summary>
    void ShowChronoVsSim(ChronoVsSimViewModel vm);

    /// <summary>Extras ▸ Calculate shot groups: modeless and single; the view model is made only when no window is
    /// open (a second call brings the open one back; a different <paramref name="key"/>, the load, opens a fresh one).</summary>
    void ShowShotGroups(Func<ShotGroupViewModel> vm);
    /// <summary>GRT's "Load GRT Shot Group File..": a .shotgroup, or null when canceled.</summary>
    Task<string?> OpenShotGroupAsync(string? startFolder);
    /// <summary>GRT's "Save GRT Shot Group as..": where to save, or null when canceled.</summary>
    Task<string?> SaveShotGroupAsync(string suggestedName, string? startFolder);
    /// <summary>The Appearance window's Import..: a .colortheme, or null when canceled.</summary>
    Task<string?> OpenColorThemeAsync(string? startFolder);
    /// <summary>The Appearance window's Export..: where to save the .colortheme, or null when canceled.</summary>
    Task<string?> SaveColorThemeAsync(string suggestedName, string? startFolder);
    /// <summary>A target picture (PNG, JPEG, …) for the shot groups, or null when canceled.</summary>
    Task<string?> OpenPictureAsync(string? startFolder);
    /// <summary>Where to save the shot group picture (.png, or JPEG for .jpg/.jpe/.jpeg), or null when canceled.</summary>
    Task<string?> SaveShotGroupPictureAsync(string suggestedName);
    /// <summary>GRT's kAlertContentOfFileChanged: Yes (Save), Discard or Back (Cancel).</summary>
    Task<SaveChoice> AskShotGroupChangedAsync(string file);
    /// <summary>GRT's ShotNoteEditWin "Edit Note" with its pragma list and options (font size, font, colors, border,
    /// opacity): the edited note, or null when canceled.</summary>
    Task<ShotNote?> EditShotNoteAsync(ShotNote note, IReadOnlyList<string> pragmas);
    /// <summary>GRT's multi-line text editor (the Measurement tab's "..."): the new text, or null when canceled.</summary>
    Task<string?> EditTextAsync(string title, string text);

    /// <summary>GRT's "Gas-Leakage (gas losses)" editor (GasLeakageWin): Load Data ▸ Gas-Leakage Edit.. and the ★ on
    /// the leakage row, in the load grid and the gun editor.</summary>
    Task ShowLeakageAsync(LeakageViewModel vm);
    /// <summary>GRT's ★ "Propellant Temperature Coefficients" on the Pt row.</summary>
    Task ShowPtAsync(PtViewModel vm);
    /// <summary>The report page editor, modal over the report window.</summary>
    Task EditPageAsync(PageEditViewModel editor);
    /// <summary>The GRT user files to import (several may be picked); empty when canceled.</summary>
    Task<IReadOnlyList<string>> OpenUserFilesAsync(bool bulletLists = false, bool caliberLists = false);
    /// <summary>Where to export the <paramref name="table"/> entries, or null when canceled; <paramref name="title"/> is
    /// the window's, "Export all your own entries…" when not given.</summary>
    Task<string?> SaveUserFileAsync(string table, string suggestedName, string? title = null);
    /// <summary>Where to save a chart picture (.png, or JPEG for .jpg/.jpe/.jpeg; TIFF too when <paramref name="tiff"/>,
    /// the drawing export), or null when canceled.</summary>
    Task<string?> SavePictureAsync(string suggestedName, bool tiff = false, string? title = null);

    /// <summary>File ▸ Export results-diagram as picture..: the picture's settings, null on Cancel.</summary>
    Task<ExportDiagramChoice?> ShowExportDiagramAsync(ExportDiagramViewModel vm);
    /// <summary>Cartridge Designer ▸ File ▸ Export as.. and the drawing's export icon (GRT's ExportDrawingWin): Save
    /// image writes the picture and leaves it open; done when it closes.</summary>
    Task ShowExportDrawingAsync(ExportDrawingViewModel vm);
    /// <summary>File ▸ Export simulation results as..: the settings and "Show exported file", null on Close.</summary>
    Task<(ExportResultsConfig Config, bool ShowAfter)?> ShowExportResultsAsync(ExportResultsViewModel vm);
    /// <summary>Where to export the results as <paramref name="format"/> (xml, json, csv, ods), or null when canceled.</summary>
    Task<string?> SaveExportAsync(string suggestedName, string format);
    /// <summary>Where to save a chart's data (.json), or null when canceled.</summary>
    Task<string?> SaveChartDataAsync(string suggestedName);
    /// <summary>Where to save the report as a PDF, or null when canceled.</summary>
    Task<string?> SavePdfAsync(string suggestedName);

    /// <summary>Measurement ▸ Import: several files of <paramref name="kind"/>, empty when canceled.</summary>
    Task<IReadOnlyList<string>> OpenImportFilesAsync(string title, ImportFileKind kind = ImportFileKind.Csv);
    /// <summary>One folder, or null when canceled.</summary>
    Task<string?> OpenFolderAsync(string title);
    /// <summary>ProChrono's "Which units is the data using?": true for Metric, false for Imperial, null when closed.</summary>
    Task<bool?> AskImportUnitsAsync();
    /// <summary>Garmin Xero, when a file labels its speeds FPS: true when they are really m/s (recorded with the Xero on m/s
    /// and Garmin's app on FPS), false to take them as the file says, null when canceled.</summary>
    Task<bool?> AskGarminUnitsAsync();

    /// <summary>Extras ▸ Cartridge Designer: modeless, one window per <paramref name="key"/> (a load's tab, a database
    /// entry); a second call with the same key brings that window back. The view model is made only for a new window.</summary>
    void ShowCartridgeDesigner(object key, Func<CartridgeDesignerViewModel> vm);
    /// <summary>Extras ▸ Caliber / Projectile / Propellant database: modeless, one window per table (a second call
    /// brings that window back). The view model is made only for a new window.</summary>
    void ShowDbWindow(string table, Func<DbPickerViewModel> vm);
    /// <summary>GRT's "[Important Note]" before a stored average value is applied: the note, the question, Yes / No and
    /// "Do not show this warning again". Answers (Yes, the check box).</summary>
    Task<(bool Yes, bool DontAsk)> AskImportantNoteAsync(string note, string question);
    /// <summary>A .caliber (or another GRT user file) to open in the designer, or null when canceled.</summary>
    Task<string?> OpenCaliberFileAsync();
    /// <summary>Where to save the designer's caliber as a .caliber file, or null when canceled.</summary>
    Task<string?> SaveCaliberFileAsync(string suggestedName);
    /// <summary>The designer's unsaved-changes question (GRT's kAlertContentOfFileChanged): Save, Don't save or Cancel.</summary>
    Task<SaveChoice> AskCaliberChangedAsync(string name);
    /// <summary>A parametric powder search configuration (.xml) to open, or null when canceled.</summary>
    Task<string?> OpenSearchConfigAsync();
    /// <summary>Where to save the parametric powder search configuration, or null when canceled.</summary>
    Task<string?> SaveSearchConfigAsync(string suggestedName);
    /// <summary>Where to save the powder search's results list as plain text or HTML, or null when canceled.</summary>
    Task<string?> SaveResultsAsync(string suggestedName, bool html);
    /// <summary>GRT's DownloadWin: a modal window with <paramref name="text"/>, a progress bar (0…1 from the work) and
    /// Cancel. True when the work finished, false when canceled; the work's own errors are thrown.</summary>
    Task<bool> RunWithProgressAsync(string title, string text, Func<IProgress<double>, CancellationToken, Task> work);

    /// <summary>GRT's one-field edit window (the gallery's Change Name/Description..): the edited text, or null when
    /// canceled.</summary>
    Task<string?> AskTextAsync(string title, string text);
    /// <summary>A one-field window whose text is hidden as typed (Extras ▸ Edit database…'s password); null when
    /// canceled.</summary>
    Task<string?> AskPasswordAsync(string title, string message);
    /// <summary>A larger, wrapping text window for a long value; <paramref name="lines"/> lets Enter start a
    /// new line. The edited text, or null when canceled.</summary>
    Task<string?> EditTextAsync(string title, string text, bool lines);
    /// <summary>The gallery's Add..: GRT's "Add files.." picker, several files; empty when canceled.</summary>
    Task<IReadOnlyList<string>> OpenGalleryFilesAsync();
    /// <summary>The gallery's Save as..: GRT's "Save file as" for the item (a picture offers JPEG and PNG), or null when
    /// canceled.</summary>
    Task<string?> SaveGalleryFileAsync(string suggestedName, bool picture);
    /// <summary>Help ▸ Translate Application..: modeless and single; the view model is made only when no window is open
    /// (a second call brings the open one back; a different <paramref name="key"/>, the load, opens a fresh one).</summary>
    void ShowTranslate(Func<TranslateViewModel> vm);
    /// <summary>The translation editor's Edit ▸ Find/Replace..: modeless, owned by the editor's window, one per editor (an
    /// open one is brought to front); it closes with the editor.</summary>
    void ShowTranslateSearch(TranslateSearchViewModel vm);
    /// <summary>GRT's "Load localization file..": a .locale, or null when canceled.</summary>
    Task<string?> OpenLocaleAsync(string? startFolder);
    /// <summary>GRT's "Save localization file.." (or "Export localization file.." when <paramref name="export"/>): a
    /// .locale path, or null when canceled.</summary>
    Task<string?> SaveLocaleAsync(string suggestedName, string? startFolder, bool export);
    /// <summary>The translation editor's unsaved-changes question (GRT's kAlertContentOfFileChanged): Yes (Save), Discard
    /// or Back (Cancel).</summary>
    Task<SaveChoice> AskLocaleChangedAsync(string file);

    /// <summary>Closing a main window or quitting: the translation editor and the shot group window it owns ask for
    /// their unsaved changes (their own close then asks nothing); false when one was canceled.</summary>
    Task<bool> ConfirmToolWindowsAsync(object owner);

    /// <summary>Before a load's tab closes: its Cartridge Designer, when changed, asks Save / Don't save / Cancel.
    /// False on Cancel.</summary>
    Task<bool> ConfirmTabDesignerAsync(DocumentViewModel tab);

    /// <summary>The tab closed: its Cartridge Designer goes too, without asking again.</summary>
    void CloseTabDesigner(DocumentViewModel tab);
}
