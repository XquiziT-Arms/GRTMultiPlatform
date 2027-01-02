// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;

namespace Grt.App.Services;

/// <summary>IDialogs on Avalonia: storage provider file pickers and modal windows owned by the main window.</summary>
public sealed class Dialogs : IDialogs
{
    /// <summary>"*.grtload", "*.gmpload": a load opens and saves under either name.</summary>
    static readonly string[] LoadPatterns = [.. GrtLoadFile.Extensions.Select(e => "*" + e)];
    internal static readonly FilePickerFileType GrtLoad = new(Strings.Get("FileType_GrtLoad")) { Patterns = LoadPatterns };
    static readonly FilePickerFileType GrtProject = new(Strings.Get("FileType_GrtProject")) { Patterns = ["*.grtproject"] };
    /// <summary>GRT's Open filter "Compatible Formats": a load or a project.</summary>
    static readonly FilePickerFileType Compatible = new(Strings.Get("FileType_Compatible")) { Patterns = [.. LoadPatterns, "*.grtproject", "*.dat", "*.DAT"] };
    /// <summary>A QuickLOAD load, opened as a new load.</summary>
    static readonly FilePickerFileType QuickLoadLoad = new(Strings.Get("FileType_QuickLoadLoad")) { Patterns = ["*.dat", "*.DAT"] };
    /// <summary>Both cases: Linux pickers match case-sensitively and MagnetoSpeed writes ".CSV".</summary>
    internal static readonly IReadOnlyList<FilePickerFileType> ImportFilter =
    [
        new(Strings.Get("FileType_Csv")) { Patterns = ["*.csv", "*.CSV"] },
        new(Strings.Get("FileType_All")) { Patterns = ["*"] },
    ];
    /// <summary>Garmin Xero: the C1 also writes .xls, the C2 .xlsx.</summary>
    internal static readonly IReadOnlyList<FilePickerFileType> XlsxImportFilter =
    [
        new(Strings.Get("FileType_CsvXlsx")) { Patterns = ["*.csv", "*.CSV", "*.xls", "*.XLS", "*.xlsx", "*.XLSX"] },
        new(Strings.Get("FileType_All")) { Patterns = ["*"] },
    ];
    /// <summary>GRT's "PressureTrace II File" (.ptc).</summary>
    static readonly IReadOnlyList<FilePickerFileType> PtcImportFilter =
    [
        new(Strings.Get("FileType_Ptc")) { Patterns = ["*.ptc", "*.PTC"] },
        new(Strings.Get("FileType_All")) { Patterns = ["*"] },
    ];
    /// <summary>GRT's "GRTrace File" (.grtrace).</summary>
    static readonly IReadOnlyList<FilePickerFileType> GrtraceImportFilter =
    [
        new(Strings.Get("FileType_Grtrace")) { Patterns = ["*.grtrace", "*.GRTRACE"] },
        new(Strings.Get("FileType_All")) { Patterns = ["*"] },
    ];
    /// <summary>The results diagram overlay's trace files: .ptc and .grtrace together.</summary>
    static readonly IReadOnlyList<FilePickerFileType> TraceImportFilter =
    [
        new(Strings.Get("FileType_Trace")) { Patterns = ["*.ptc", "*.PTC", "*.grtrace", "*.GRTRACE"] },
        new(Strings.Get("FileType_All")) { Patterns = ["*"] },
    ];
    /// <summary>ShotMarker's exports: the shots log (.csv) and the backup archive (.tar).</summary>
    static readonly IReadOnlyList<FilePickerFileType> ShotMarkerImportFilter =
    [
        new(Strings.Get("FileType_ShotMarker")) { Patterns = ["*.csv", "*.CSV", "*.tar", "*.TAR"] },
        new(Strings.Get("FileType_All")) { Patterns = ["*"] },
    ];
    internal static IReadOnlyList<FilePickerFileType> ImportFilters(ImportFileKind kind) => kind switch
    {
        ImportFileKind.ShotMarker => ShotMarkerImportFilter,
        ImportFileKind.Excel => XlsxImportFilter,
        ImportFileKind.PressureTrace => PtcImportFilter,
        ImportFileKind.GRTrace => GrtraceImportFilter,
        ImportFileKind.Trace => TraceImportFilter,
        ImportFileKind.Load => [GrtLoad],
        _ => ImportFilter,
    };
    static readonly FilePickerFileType Png = new("PNG") { Patterns = ["*.png"] };
    static readonly FilePickerFileType Jpeg = new("JPEG") { Patterns = ["*.jpg", "*.jpe", "*.jpeg"] };
    static readonly FilePickerFileType Tiff = new("TIFF") { Patterns = ["*.tif", "*.tiff"] };
    static readonly FilePickerFileType Pdf = new("PDF") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] };
    static readonly FilePickerFileType Json = new("JSON") { Patterns = ["*.json"] };
    static readonly FilePickerFileType ShotGroupFiles = new(Strings.Get("FileType_ShotGroup")) { Patterns = ["*.shotgroup"] };
    static readonly FilePickerFileType ColorThemeFiles = new(Strings.Get("FileType_ColorTheme")) { Patterns = ["*" + UserColorPresets.ThemeExtension] };
    static readonly FilePickerFileType Pictures = new(Strings.Get("FileType_Picture"))
    {
        Patterns = ["*.png", "*.jpg", "*.jpe", "*.jpeg", "*.bmp", "*.gif", "*.webp", "*.PNG", "*.JPG", "*.JPEG"],
    };
    static readonly FilePickerFileType UserFiles = new(Strings.Get("FileType_UserDb"))
    {
        Patterns = ["*.projectile", "*.propellant", "*.caliber", "*.gun", "*.xml"],
    };

    /// <summary>The Projectile Database's import also takes QuickLOAD bullet lists.</summary>
    static readonly FilePickerFileType UserFilesOrBulletLists = new(Strings.Get("FileType_UserDbOrBulletList"))
    {
        Patterns = ["*.projectile", "*.xml", "*.bul", "*.BUL"],
    };

    /// <summary>The Caliber Database's import also takes QuickLOAD caliber lists.</summary>
    static readonly FilePickerFileType UserFilesOrCaliberLists = new(Strings.Get("FileType_UserDbOrCaliberList"))
    {
        Patterns = ["*.caliber", "*.xml", "*.vol", "*.VOL"],
    };

    readonly Func<Window> _owner;
    string? _importFolder;   // the last import folder of this session

    /// <summary>The window a dialog belongs on: the main window or one it owns that was active last (the picker, so a
    /// dialog opened from it sits on it; a tool window, for its own dialogs). It was the topmost visible
    /// owned window, so with the Powder Calibration window open (even behind or minimized) a dialog from the main
    /// window's picker was owned by it; closing that dialog activated the calibration window, and Ctrl+S then ran its
    /// "Save to user database" instead of saving the load. With none of them active yet, the topmost visible owned
    /// window that is not minimized, as before.</summary>
    internal Window Top()
    {
        var main = _owner();
        if (ActiveWindows.Last(w => w == main || OwnedBy(w, main)) is { } active) return active;
        var top = main;
        while (top.OwnedWindows.LastOrDefault(o => o.IsVisible && o.WindowState != WindowState.Minimized) is { } child)
            top = child;
        return top;
    }

    static bool OwnedBy(Window w, Window main)
    {
        for (var o = w.Owner as Window; o != null; o = o.Owner as Window)
            if (o == main) return true;
        return false;
    }

    public Dialogs(Func<Window> owner)
    {
        _owner = owner;
        ActiveWindows.Install();
    }

    public Task<bool> RunWithProgressAsync(string title, string text, Func<IProgress<double>, CancellationToken, Task> work) =>
        new ProgressWindow(title, text).RunAsync(Top(), work);

    public async Task<IReadOnlyList<string>> OpenImportFilesAsync(string title, ImportFileKind kind = ImportFileKind.Csv)
    {
        var storage = Top().StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            FileTypeFilter = ImportFilters(kind),
            AllowMultiple = true,
            SuggestedStartLocation = await Folder(storage, _importFolder),
        });
        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) _importFolder = Path.GetDirectoryName(paths[0]);
        return paths;
    }

    public async Task<string?> OpenFolderAsync(string title)
    {
        var storage = Top().StorageProvider;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            SuggestedStartLocation = await Folder(storage, _importFolder),
        });
        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (path != null) _importFolder = path;
        return path;
    }

    public async Task<bool?> AskImportUnitsAsync() =>
        await new PromptWindow(Strings.Get("Import_UnitsTitle"), Strings.Get("Import_UnitsQuestion"),
            Strings.Get("Import_Metric"), Strings.Get("Import_Imperial")).ShowDialog<int?>(Top()) switch
        {
            0 => true,
            1 => false,
            _ => null,
        };

    public async Task<bool?> AskGarminUnitsAsync()
    {
        var w = new PromptWindow(Strings.Get("Import_UnitsTitle"), Strings.Get("Import_GarminUnitsQuestion"), Strings.Get("Ok"), Strings.Get("Cancel"));
        w.AddRadioButton(Strings.Get("Import_GarminAsFile"), isChecked: true);
        var ms = w.AddRadioButton(Strings.Get("Import_GarminMs"));
        return await w.ShowDialog<int?>(Top()) == 0 ? ms.IsChecked == true : null;
    }

    public async Task<string?> OpenLoadAsync(string? startFolder) =>
        (await PickLoadsAsync(startFolder, many: false)).FirstOrDefault();

    public Task<IReadOnlyList<string>> OpenLoadsAsync(string? startFolder) => PickLoadsAsync(startFolder, many: true);

    async Task<IReadOnlyList<string>> PickLoadsAsync(string? startFolder, bool many)
    {
        var storage = _owner().StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Plain("Cmd_Open"),
            // All files: a load saved with no extension can still be found and opened
            FileTypeFilter = [Compatible, GrtLoad, GrtProject, QuickLoadLoad, new(Strings.Get("FileType_All")) { Patterns = ["*"] }],
            SuggestedStartLocation = await Folder(storage, startFolder),
            AllowMultiple = many,
        });
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }

    public async Task<string?> SaveLoadAsync(string suggestedName, string? startFolder)
    {
        var storage = _owner().StorageProvider;
        var (choices, defaultExtension) = LoadSaveChoices(suggestedName);
        return await SavePathAsync(storage, new FilePickerSaveOptions
        {
            Title = Strings.Plain("Cmd_SaveAs"),
            SuggestedStartLocation = await Folder(storage, startFolder),
            SuggestedFileName = suggestedName,
            DefaultExtension = defaultExtension,
            FileTypeChoices = choices,
        });
    }

    /// <summary>Save as's file types: one per load extension (.grtload, .gmpload), so the Mac's File format menu can
    /// switch between them; one type holding both kept every Mac save .grtload. The suggested name's own extension
    /// comes first and is the default (.grtload for a name without one).</summary>
    internal static (FilePickerFileType[] Choices, string DefaultExtension) LoadSaveChoices(string suggestedName)
    {
        var own = GrtLoadFile.ExtensionOf(suggestedName);
        var first = GrtLoadFile.Extensions.First(e => e.Equals(own, StringComparison.OrdinalIgnoreCase));
        FilePickerFileType[] choices = [.. GrtLoadFile.Extensions.OrderBy(e => e == first ? 0 : 1)
            .Select(e => new FilePickerFileType(Strings.Format("FileType_LoadAs", e)) { Patterns = ["*" + e] })];
        return (choices, first.TrimStart('.'));
    }

    public async Task<string?> OpenProjectAsync(string? startFolder)
    {
        var storage = _owner().StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Plain("Cmd_OpenProject"),
            FileTypeFilter = [GrtProject],
            SuggestedStartLocation = await Folder(storage, startFolder),
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SaveProjectAsync(string suggestedName, string? startFolder)
    {
        var storage = _owner().StorageProvider;
        return await SavePathAsync(storage, new FilePickerSaveOptions
        {
            Title = Strings.Plain("Cmd_SaveAsProject"),
            SuggestedStartLocation = await Folder(storage, startFolder),
            SuggestedFileName = suggestedName,
            DefaultExtension = "grtproject",
            FileTypeChoices = [GrtProject],
        });
    }

    /// <summary>A save picker's path, with its file type's extension added when the picker left it off: the
    /// type chosen in the picker when it says which, else the default. The picker asked "Replace?" only for the name
    /// as typed, so when the added extension lands on a file that is already there, ask here; No = nothing saved.</summary>
    async Task<string?> SavePathAsync(IStorageProvider storage, FilePickerSaveOptions options)
    {
        var picked = await storage.SaveFilePickerWithResultAsync(options);
        if (picked.File?.TryGetLocalPath() is not { } path) return null;
        var full = WithExtension(path, ChosenExtension(picked.SelectedFileType) ?? options.DefaultExtension,
            options.FileTypeChoices);
        if (AddedOverExisting(path, full)
            && !await ConfirmAsync(Strings.Format("SaveAs_Replace", Path.GetFileName(full)),
                Strings.Get("ExpRes_CsvReplaceYes")))
            return null;
        return full;
    }

    /// <summary>The extension of a file type chosen in a save picker ("*.gmpload" → "gmpload"); null for none or a
    /// wildcard type.</summary>
    internal static string? ChosenExtension(FilePickerFileType? type) =>
        type?.Patterns?.FirstOrDefault(p => p.Length > 2 && p.StartsWith("*.", StringComparison.Ordinal)
            && p.IndexOfAny(['*', '?'], 2) < 0)?[2..];

    /// <summary>True when an extension was added to the picked path and that file already exists, so saving
    /// would replace it without the picker having asked.</summary>
    internal static bool AddedOverExisting(string picked, string full) =>
        !string.Equals(picked, full, StringComparison.Ordinal) && File.Exists(full);

    /// <summary>The Linux pickers (GTK, the desktop portal) ignore DefaultExtension, so "308 Win" was saved
    /// with no extension and the Open dialog, which shows only *.grtload, could not find it again.
    /// A name that matches none of the file types' patterns gets the default extension; one that already
    /// matches is kept. A name with a period ("42.5gr") is not taken as having an extension. "*" matches
    /// a name that has any extension.</summary>
    internal static string WithExtension(string path, string? defaultExtension, IEnumerable<FilePickerFileType>? choices)
    {
        var ext = defaultExtension?.Trim().TrimStart('.');
        if (string.IsNullOrEmpty(ext)) return path;
        var name = Path.GetFileName(path);
        var patterns = choices?.SelectMany(c => c.Patterns ?? []).ToList() ?? [];
        if (patterns.Count == 0) patterns = ["*." + ext];
        bool Matches(string p) =>
            p is "*" or "*.*" ? Path.HasExtension(name)
            : p.StartsWith("*.", StringComparison.Ordinal) && name.Length > p.Length - 1
              && name.EndsWith(p[1..], StringComparison.OrdinalIgnoreCase);
        return patterns.Any(Matches) ? path : path + "." + ext;
    }

    static async Task<IStorageFolder?> Folder(IStorageProvider storage, string? path) =>
        path == null ? null : await storage.TryGetFolderFromPathAsync(path);

    public async Task<SaveChoice> AskSaveChangesAsync(string caption)
    {
        var w = new PromptWindow(Strings.Get("AppTitle"), Strings.Format("Prompt_SaveChanges", caption),
            Strings.Get("Prompt_Save"), Strings.Get("Prompt_DontSave"), Strings.Get("Cancel"));
        return await w.ShowDialog<int?>(_owner()) switch
        {
            0 => SaveChoice.Save,
            1 => SaveChoice.Discard,
            _ => SaveChoice.Cancel,
        };
    }

    public async Task<SaveChoice> AskSavePageAsync(string page) =>
        await new PromptWindow(Strings.Get("AppTitle"), Strings.Format("PageEdit_SaveChanges", page),
            Strings.Get("Prompt_Save"), Strings.Get("Prompt_DontSave"), Strings.Get("Cancel")).ShowDialog<int?>(Top()) switch
        {
            0 => SaveChoice.Save,
            1 => SaveChoice.Discard,
            _ => SaveChoice.Cancel,
        };

    public Task<DbItem?> PickAsync(DbPickerViewModel picker) =>
        new DbWindow { DataContext = picker }.ShowDialog<DbItem?>(_owner());

    public Task ShowErrorAsync(string message) =>
        new PromptWindow(Strings.Get("AppTitle"), message, Strings.Get("Ok")).ShowDialog<int?>(Top());

    public Task ShowInfoAsync(string message) =>
        new PromptWindow(Strings.Get("AppTitle"), message, Strings.Get("Ok")).ShowDialog<int?>(Top());

    public Task ShowAlertAsync(string title, string message, string button) =>
        new PromptWindow(title, message, button).ShowDialog<int?>(Top());

    public async Task<bool> AskAlertAsync(string title, string message, string yes, string no) =>
        await new PromptWindow(title, message, yes, no).ShowDialog<int?>(Top()) == 0;

    public async Task<(bool? Expert, bool DontShow)> ChooseArrangementAsync()
    {
        var w = new ArrangementWindow();
        await w.ShowDialog(Top());
        return (w.Expert, w.DontShow);
    }

    public Task ShowAboutAsync() =>
        new AboutWindow { DataContext = new AboutViewModel() }.ShowDialog(Top());

    public async Task<(bool Yes, bool DontAsk)> AskAutoUpdateCheckAsync()
    {
        var w = new PromptWindow(Strings.Get("Update_Title"), Strings.Get("Update_Ask"), Strings.Get("Db_Yes"), Strings.Get("Db_No"));
        var box = w.AddCheckBox(Strings.Get("Update_DontAsk"));
        var yes = await w.ShowDialog<int?>(Top()) == 0;
        return (yes, box.IsChecked == true);
    }

    public async Task<bool> ShowUpToDateAsync(string version) =>
        await new PromptWindow(Strings.Get("Update_Title"),
            Strings.Format("Update_Newest", version) + "\n\n" + Strings.Get("Update_UpToDate"),
            Strings.Get("Ok"), Strings.Get("Update_ShowInfo")).ShowDialog<int?>(Top()) == 1;

    public async Task<UpdateChoice> ShowUpdateInfoAsync(string heading, string text)
    {
        var w = new PromptWindow(Strings.Get("Update_Title"), heading,
            Strings.Get("Update_Download"), Strings.Get("Update_Discord"), Strings.Get("Update_Close"));
        w.AddReadOnlyText(text);
        return await w.ShowDialog<int?>(Top()) switch
        {
            0 => UpdateChoice.Download,
            1 => UpdateChoice.Discord,
            _ => UpdateChoice.Close,
        };
    }

    public async Task<bool> ConfirmAsync(string message, string yes) =>
        await PromptWindow.Confirm(Strings.Get("AppTitle"), message, yes, Strings.Get("Cancel")).ShowDialog<int?>(Top()) == 0;

    public async Task<bool> ConfirmListAsync(string message, string list, string yes)
    {
        var w = PromptWindow.Confirm(Strings.Get("AppTitle"), message, yes, Strings.Get("Cancel"));
        w.AddReadOnlyText(list);
        return await w.ShowDialog<int?>(Top()) == 0;
    }

    public async Task<GunNoMatchChoice> AskGunNoMatchAsync(string message, bool canSelect, bool canUpdate = false)
    {
        GunNoMatchChoice[] choices = [.. GunNoMatchChoices(canSelect, canUpdate)];
        var labels = choices.Select(c => c switch
        {
            GunNoMatchChoice.Update => Strings.Get("GunDb_UpdateSaved"),
            GunNoMatchChoice.AddToDb => Strings.Get("Cmd_AddToDb"),
            GunNoMatchChoice.Select => Strings.Get("GunDb_SelectFromDb"),
            _ => Strings.Get("Cancel"),
        }).ToArray();
        var i = await new PromptWindow(Strings.Get("AppTitle"), message, labels).ShowDialog<int?>(Top());
        return i is { } n ? choices[n] : GunNoMatchChoice.Cancel;
    }

    /// <summary>The no-match question's buttons in order: Update the saved gun (a saved gun has the load's name),
    /// Add to database, Choose from database… (guns are saved), Cancel.</summary>
    internal static IEnumerable<GunNoMatchChoice> GunNoMatchChoices(bool canSelect, bool canUpdate)
    {
        if (canUpdate) yield return GunNoMatchChoice.Update;
        yield return GunNoMatchChoice.AddToDb;
        if (canSelect) yield return GunNoMatchChoice.Select;
        yield return GunNoMatchChoice.Cancel;
    }

    public async Task<string?> PickColourAsync(string hex) =>
        await new ColourPickerWindow(hex).ShowDialog<string?>(Top());

    public async Task<bool> AskCloseTabAsync(string title) =>
        await PromptWindow.Confirm(Strings.Get("Tab_CloseTitle"), Strings.Format("Tab_CloseQuestion", title),
            Strings.Get("Tab_CloseYes"), Strings.Get("Tab_CloseBack")).ShowDialog<int?>(Top()) == 0;

    /// <summary>Enter closes the window (what the X asked for; its changed loads are still asked), Escape is Back.</summary>
    public async Task<CloseWindowChoice> AskCloseWindowAsync()
    {
        var w = new PromptWindow(Strings.Get("Win_CloseTitle"), Strings.Get("Win_CloseQuestion"),
            Strings.Get("Win_CloseBack"), Strings.Get("Win_CloseQuit"), Strings.Get("Win_CloseOne"));
        var buttons = w.Buttons.Children.OfType<Button>().ToList();
        (buttons[0].IsDefault, buttons[0].IsCancel) = (false, true);
        (buttons[2].IsDefault, buttons[2].IsCancel) = (true, false);
        w.Opened += (_, _) => buttons[2].Focus();
        return await w.ShowDialog<int?>(Top()) switch
        {
            1 => CloseWindowChoice.Quit,
            2 => CloseWindowChoice.CloseWindow,
            _ => CloseWindowChoice.Back,
        };
    }

    public async Task<DuplicateChoice> AskNoMatchAsync(string name) =>
        await new PromptWindow(Strings.Get("AppTitle"), Strings.Format("Db_NoMatch", name),
                Strings.Get("Cmd_AddToDb"), Strings.Get("Duplicate_ShowSimilar"), Strings.Get("Duplicate_ShowAll"),
                Strings.Get("Cancel")).ShowDialog<int?>(Top()) switch
        {
            0 => DuplicateChoice.Add,
            1 => DuplicateChoice.ShowSimilar,
            2 => DuplicateChoice.ShowAll,
            _ => DuplicateChoice.Cancel,
        };

    public async Task<DuplicateChoice> AskDuplicateAsync(string name) =>
        await new PromptWindow(Strings.Get("AppTitle"), Strings.Format("UserDb_Duplicate", name),
                Strings.Get("Duplicate_Add"), Strings.Get("Duplicate_ShowSimilar"), Strings.Get("Cancel")).ShowDialog<int?>(Top()) switch
        {
            0 => DuplicateChoice.Add,
            1 => DuplicateChoice.ShowSimilar,
            _ => DuplicateChoice.Cancel,
        };

    public async Task<CalibrationSaveChoice> AskCalibrationSaveAsync(string name) =>
        await new PromptWindow(Strings.Get("AppTitle"), Strings.Format("Calibration_SaveAsk", name),
                Strings.Get("Calibration_Update"), Strings.Get("Calibration_Copy"), Strings.Get("Cancel")).ShowDialog<int?>(Top()) switch
        {
            0 => CalibrationSaveChoice.Update,
            1 => CalibrationSaveChoice.Copy,
            _ => CalibrationSaveChoice.Cancel,
        };

    public Task<bool> EditEntryAsync(EntryEditorViewModel editor) =>
        new EntryEditorWindow { DataContext = editor }.ShowDialog<bool>(Top());

    public Task<string?> SelectPictureAsync(PictureSelectViewModel select) =>
        new PictureSelectWindow { DataContext = select }.ShowDialog<string?>(Top());

    public Task<bool> EditGunAsync(GunEditorViewModel editor) =>
        new GunEditorWindow { DataContext = editor }.ShowDialog<bool>(Top());

    public Task ShowGunDbAsync(GunDbViewModel gunDb) =>
        new GunDbWindow { DataContext = gunDb }.ShowDialog<bool>(Top());

    public Task ShowPowderMassAsync(PowderMassViewModel vm) =>
        new PowderMassWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task ShowInitialPressureAsync(InitialPressureViewModel vm) =>
        new InitialPressureWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task<bool> ShowBcTruingAsync(BcTruingViewModel vm) =>
        new BcTruingWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task ShowInfoFrictionAsync() => new InfoFrictionWindow().ShowDialog<bool>(Top());
    public Task<bool> ShowInfoGjumpAsync() => new InfoGjumpWindow().ShowDialog<bool>(Top());

    public Task ShowInfoMaterialAsync(InfoMaterialViewModel vm) =>
        new InfoMaterialWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task<bool> ShowUbcsAsync(UbcsViewModel vm) =>
        new UbcsWindow { DataContext = vm }.ShowDialog<bool>(Top());

    /// <summary>Yes is the default (GRT's focus in a screenshot of GRT), Escape is Back.</summary>
    public async Task<UbcsDbChoice> AskUbcsToDbAsync() =>
        await new PromptWindow(Strings.Get("Ubcs_DbTitle"), Strings.Get("Ubcs_DbQuestion"),
            Strings.Get("Db_Yes"), Strings.Get("Db_No"), Strings.Get("Win_CloseBack")).ShowDialog<int?>(Top()) switch
        {
            0 => UbcsDbChoice.Yes,
            1 => UbcsDbChoice.No,
            _ => UbcsDbChoice.Back,
        };

    public Task<UserFieldSetting?> RenameFieldAsync(string name, UserFieldSetting current) =>
        new RenameFieldWindow { DataContext = new RenameFieldViewModel(name, current) }.ShowDialog<UserFieldSetting?>(Top());

    public Task ShowTailAsync(TailViewModel vm) =>
        new TailWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task ShowLadderStepsAsync(LadderStepsViewModel vm) =>
        new LadderStepsWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task ShowAeffAsync(AeffViewModel vm) =>
        new AeffWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task ShowPcdAsync(PcdViewModel vm) =>
        new PcdWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task<bool> ShowBringBackAsync(BringBackViewModel vm) =>
        new BringBackWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task<bool> ShowImportUserLinesAsync(ImportUserLinesViewModel vm) =>
        new ImportUserLinesWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task<bool> ShowImportBulletListAsync(ImportBulletListViewModel vm) =>
        new ImportBulletListWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task<bool> ShowShotMarkerImportAsync(ShotMarkerImportViewModel vm) =>
        new ShotMarkerImportWindow { DataContext = vm }.ShowDialog<bool>(Top());

    UnitConverterWindow? _unitConverter;

    /// <summary>Owned by the main window, so it stays in front of it like GRT's "floating" window, on every OS.</summary>
    public void ShowUnitConverter(UnitConverterViewModel vm)
    {
        if (_unitConverter is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var w = _unitConverter = new UnitConverterWindow { DataContext = vm };
        w.Closed += (_, _) => _unitConverter = null;
        w.Show(_owner());
    }

    BurnRateChartWindow? _burnRate;

    public void ShowBurnRateChart(Func<BurnRateChartViewModel> vm)
    {
        if (_burnRate is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var w = _burnRate = new BurnRateChartWindow { DataContext = vm() };
        w.Closed += (_, _) => _burnRate = null;
        w.Show(_owner());
    }

    Bnp1PowdersWindow? _bnp1Powders;

    public void ShowBnp1Powders(Func<Bnp1PowdersViewModel> vm, PowderName? at = null)
    {
        if (_bnp1Powders is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            if (at is not null) (open.DataContext as Bnp1PowdersViewModel)?.GoTo(at);
            return;
        }
        var model = vm();
        if (at is not null) model.GoTo(at);
        var w = _bnp1Powders = new Bnp1PowdersWindow { DataContext = model };
        w.Closed += (_, _) => { _bnp1Powders = null; model.Detach(); };
        w.Show(_owner());
    }

    public async Task<bool> ShowNoteAsync(string title, string message, string checkbox)
    {
        var w = new PromptWindow(title, message, Strings.Get("Ok"));
        var box = w.AddCheckBox(checkbox);
        await w.ShowDialog<int?>(Top());
        return box.IsChecked == true;
    }

    ObtWindow? _obt;
    object? _obtKey;

    public void ShowObt(Func<ObtViewModel> vm, object? key = null)
    {
        if (_obt is { } open)
        {
            // opened for another load: close it so this one shows that load (a closing question may keep it open)
            if (!Equals(_obtKey, key)) open.Close();
            if (_obt is { } still)
            {
                if (still.WindowState == WindowState.Minimized) still.WindowState = WindowState.Normal;
                still.Activate();
                return;
            }
        }
        _obtKey = key;
        var w = _obt = new ObtWindow { DataContext = vm() };
        w.Closed += (_, _) => _obt = null;
        w.Show(_owner());
    }

    BallisticWindow? _ballistic;
    object? _ballisticKey;

    public void ShowBallistic(Func<BallisticViewModel> vm, object? key = null)
    {
        if (_ballistic is { } open)
        {
            // opened for another load: close it so this one shows that load (a closing question may keep it open)
            if (!Equals(_ballisticKey, key)) open.Close();
            if (_ballistic is { } still)
            {
                if (still.WindowState == WindowState.Minimized) still.WindowState = WindowState.Normal;
                still.Activate();
                return;
            }
        }
        _ballisticKey = key;
        var w = _ballistic = new BallisticWindow { DataContext = vm() };
        w.Closed += (_, _) => _ballistic = null;
        w.Show(_owner());
    }

    PowderCalibrationWindow? _calibration;
    object? _calibrationKey;

    public void ShowPowderCalibration(Func<PowderCalibrationViewModel> vm, object? key = null)
    {
        if (_calibration is { } open)
        {
            // opened for another load: close it so this one shows that load (a closing question may keep it open)
            if (!Equals(_calibrationKey, key)) open.Close();
            if (_calibration is { } still)
            {
                if (still.WindowState == WindowState.Minimized) still.WindowState = WindowState.Normal;
                still.Activate();
                return;
            }
        }
        _calibrationKey = key;
        var w = _calibration = new PowderCalibrationWindow { DataContext = vm() };
        w.Closed += (_, _) => _calibration = null;
        w.Show(_owner());
    }

    /// <summary>The open Powder synthesis and Chrono vs Sim windows, for RefreshUnits only: neither keeps anything
    /// unsaved, so ConfirmToolWindowsAsync does not ask about them.</summary>
    readonly List<Window> _unitFollowers = [];

    void ShowUnitFollower(Window w)
    {
        _unitFollowers.Add(w);
        w.Closed += (_, _) => _unitFollowers.Remove(w);
        w.Show(_owner());
    }

    public void ShowPowderSynthesis(PowderSynthesisViewModel vm) =>
        ShowUnitFollower(new PowderSynthesisWindow { DataContext = vm });

    public void ShowChronoVsSim(ChronoVsSimViewModel vm) =>
        ShowUnitFollower(new ChronoVsSimWindow { DataContext = vm });

    ShotGroupWindow? _shotGroups;

    public void ShowShotGroups(Func<ShotGroupViewModel> vm)
    {
        if (_shotGroups is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var w = _shotGroups = new ShotGroupWindow { DataContext = vm() };
        w.Closed += (_, _) => _shotGroups = null;
        w.Show(_owner());
    }

    readonly Dictionary<string, DbWindow> _dbWindows = [];

    /// <summary>One modeless database window per table; an open one is brought to front.</summary>
    public void ShowDbWindow(string table, Func<DbPickerViewModel> vm)
    {
        if (_dbWindows.TryGetValue(table, out var open))
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            open.FocusSearch();   // Brought back by any route, the cursor is in the search field
            return;
        }
        var w = _dbWindows[table] = new DbWindow { DataContext = vm() };
        w.Closed += (_, _) => _dbWindows.Remove(table);
        w.Show(_owner());
    }

    public async Task<(bool Yes, bool DontAsk)> AskImportantNoteAsync(string note, string question)
    {
        var w = new PromptWindow(Strings.Get("Db_NoteTitle"), note + "\n\n" + question, Strings.Get("Db_Yes"), Strings.Get("Db_No"));
        var box = w.AddCheckBox(Strings.Get("Db_DontShowWarning"));
        var yes = await w.ShowDialog<int?>(Top()) == 0;
        return (yes, box.IsChecked == true);
    }

    readonly Dictionary<object, CartridgeDesignerWindow> _designers = [];

    /// <summary>The workspace changed its units: every open Cartridge Designer and Powder Calibration follows.</summary>
    public void RefreshUnits()
    {
        foreach (var w in _designers.Values) (w.DataContext as CartridgeDesignerViewModel)?.RefreshUnits();
        (_calibration?.DataContext as PowderCalibrationViewModel)?.RefreshUnits();
        (_obt?.DataContext as ObtViewModel)?.RefreshUnits();
        (_ballistic?.DataContext as BallisticViewModel)?.RefreshUnits();
        foreach (var w in _unitFollowers.ToList())
        {
            (w.DataContext as PowderSynthesisViewModel)?.RefreshUnits();
            (w.DataContext as ChronoVsSimViewModel)?.RefreshUnits();
        }
    }

    /// <summary>One modeless designer per key (a tab, a database entry); an open one is brought to front.</summary>
    public void ShowCartridgeDesigner(object key, Func<CartridgeDesignerViewModel> vm)
    {
        if (_designers.TryGetValue(key, out var open))
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var w = _designers[key] = new CartridgeDesignerWindow { DataContext = vm() };
        w.Closed += (_, _) => _designers.Remove(key);
        w.Show(_owner());
    }

    static readonly FilePickerFileType CaliberFiles = new(Strings.Get("FileType_Caliber")) { Patterns = ["*.caliber"] };

    public async Task<string?> OpenCaliberFileAsync()
    {
        var storage = Top().StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Get("Cd_OpenTitle"),
            FileTypeFilter = [CaliberFiles, UserFiles],
            SuggestedStartLocation = await Folder(storage, _importFolder),
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SaveCaliberFileAsync(string suggestedName)
    {
        return await SavePathAsync(Top().StorageProvider, new FilePickerSaveOptions
        {
            Title = Strings.Get("Cd_SaveTitle"),
            SuggestedFileName = suggestedName,
            DefaultExtension = "caliber",
            FileTypeChoices = [CaliberFiles],
        });
    }

    static readonly FilePickerFileType SearchConfigFiles = new(Strings.Get("FileType_SearchConfig")) { Patterns = ["*.xml"] };

    public async Task<string?> OpenSearchConfigAsync()
    {
        var storage = Top().StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Plain("Synth_OpenConfig"),
            FileTypeFilter = [SearchConfigFiles],
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SaveSearchConfigAsync(string suggestedName)
    {
        return await SavePathAsync(Top().StorageProvider, new FilePickerSaveOptions
        {
            Title = Strings.Plain("Synth_SaveConfig"),
            SuggestedFileName = suggestedName,
            DefaultExtension = "xml",
            FileTypeChoices = [SearchConfigFiles],
        });
    }

    static readonly FilePickerFileType TextFiles = new(Strings.Get("FileType_Text")) { Patterns = ["*.txt"] };
    static readonly FilePickerFileType HtmlFiles = new(Strings.Get("FileType_Html")) { Patterns = ["*.html", "*.htm"] };

    public async Task<string?> SaveResultsAsync(string suggestedName, bool html)
    {
        return await SavePathAsync(Top().StorageProvider, new FilePickerSaveOptions
        {
            Title = Strings.Plain(html ? "Synth_ExportHtml" : "Synth_ExportText"),
            SuggestedFileName = suggestedName,
            DefaultExtension = html ? "html" : "txt",
            FileTypeChoices = [html ? HtmlFiles : TextFiles],
        });
    }

    public async Task<SaveChoice> AskCaliberChangedAsync(string name) =>
        await new PromptWindow(Strings.Get("AppTitle"), Strings.Format("Prompt_SaveChanges", name),
            Strings.Get("Prompt_Save"), Strings.Get("Prompt_DontSave"), Strings.Get("Cancel")).ShowDialog<int?>(Top()) switch
        {
            0 => SaveChoice.Save,
            1 => SaveChoice.Discard,
            _ => SaveChoice.Cancel,
        };

    BlackPowderWindow? _blackPowder;

    /// <summary>Owned by the main window like the unit converter; one at a time.</summary>
    public void ShowBlackPowder(BlackPowderViewModel vm)
    {
        if (_blackPowder is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var w = _blackPowder = new BlackPowderWindow { DataContext = vm };
        w.Closed += (_, _) => _blackPowder = null;
        w.Show(_owner());
    }

    ResultValuesWindow? _resultValues;

    /// <summary>Owned by the main window; one at a time (opening it again brings it up as it is).</summary>
    public void ShowResultValues(ResultValuesViewModel vm)
    {
        if (_resultValues is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var w = _resultValues = new ResultValuesWindow { DataContext = vm };
        w.Closed += (_, _) => _resultValues = null;
        w.Show(_owner());
    }

    ReportDesignerWindow? _reportDesigner;

    /// <summary>Owned by the main window; one at a time (opening it again brings it up as it is).</summary>
    public void ShowReportDesigner(Func<ReportDesignerViewModel> vm, string? design)
    {
        if (_reportDesigner is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            if (design != null && open.DataContext is ReportDesignerViewModel shown) _ = shown.SelectAsync(design);
            return;
        }
        var w = _reportDesigner = new ReportDesignerWindow { DataContext = vm() };
        w.Closed += (_, _) => _reportDesigner = null;
        w.Show(_owner());
    }

    FindReplaceWindow? _findReplace;

    public void ShowFindReplace(FindReplaceViewModel vm)
    {
        // owned by the main window that is active now: closing another one must not close Find
        if (_findReplace is { } old && old.Owner != _owner())
        {
            old.Close();
            _findReplace = null;
        }
        if (_findReplace is { } open)
        {
            open.DataContext = vm;
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var w = _findReplace = new FindReplaceWindow { DataContext = vm };
        w.Closed += (_, _) => { if (_findReplace == w) _findReplace = null; };
        w.Show(_owner());
    }

    public Task ShowTextSizeAsync(TextSizeViewModel vm) => new TextSizeWindow { DataContext = vm }.ShowDialog(Top());

    public Task ShowObtAutoFitAsync(ObtAutoFitViewModel vm) => new ObtAutoFitWindow { DataContext = vm }.ShowDialog(Top());

    AppearanceWindow? _appearance;

    /// <summary>GRT opens it beside the main window (Left = main Left + Width). Modeless, so its pick can
    /// reach the main window; a second open brings the open one back.</summary>
    public Task ShowAppearanceAsync(AppearanceViewModel vm)
    {
        if (_appearance is { } open)
        {
            vm.Dispose();
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return Task.CompletedTask;
        }
        var owner = Top();
        var w = _appearance = new AppearanceWindow { DataContext = vm };
        var closed = new TaskCompletionSource();
        w.Closed += (_, _) =>
        {
            _appearance = null;
            closed.TrySetResult();
        };
        if (owner.WindowState == WindowState.Normal)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Position = new Avalonia.PixelPoint(owner.Position.X + (int)(owner.Bounds.Width * owner.RenderScaling), owner.Position.Y);
        }
        w.Show(owner);
        return closed.Task;
    }

    public async Task<string?> OpenShotGroupAsync(string? startFolder)
    {
        var storage = Top().StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Get("Sg_OpenTitle"),
            FileTypeFilter = [ShotGroupFiles],
            SuggestedStartLocation = await Folder(storage, startFolder),
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SaveShotGroupAsync(string suggestedName, string? startFolder)
    {
        var storage = Top().StorageProvider;
        return await SavePathAsync(storage, new FilePickerSaveOptions
        {
            Title = Strings.Get("Sg_SaveTitle"),
            SuggestedStartLocation = await Folder(storage, startFolder),
            SuggestedFileName = suggestedName,
            DefaultExtension = ShotGroupFile.Extension,
            FileTypeChoices = [ShotGroupFiles],
        });
    }

    public async Task<string?> OpenColorThemeAsync(string? startFolder)
    {
        var storage = Top().StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Get("Look_ImportTitle"),
            FileTypeFilter = [ColorThemeFiles],
            SuggestedStartLocation = await Folder(storage, startFolder),
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SaveColorThemeAsync(string suggestedName, string? startFolder)
    {
        var storage = Top().StorageProvider;
        return await SavePathAsync(storage, new FilePickerSaveOptions
        {
            Title = Strings.Get("Look_ExportTitle"),
            SuggestedStartLocation = await Folder(storage, startFolder),
            SuggestedFileName = suggestedName,
            DefaultExtension = UserColorPresets.ThemeExtension,
            FileTypeChoices = [ColorThemeFiles],
        });
    }

    public async Task<string?> OpenPictureAsync(string? startFolder)
    {
        var storage = Top().StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Plain("Sg_LoadPicture"),
            FileTypeFilter = [Pictures, new(Strings.Get("FileType_All")) { Patterns = ["*"] }],
            SuggestedStartLocation = await Folder(storage, startFolder),
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SaveShotGroupPictureAsync(string suggestedName)
    {
        return await SavePathAsync(Top().StorageProvider, new FilePickerSaveOptions
        {
            Title = Strings.Plain("Sg_SavePicture"),
            SuggestedFileName = suggestedName,
            DefaultExtension = "png",
            FileTypeChoices = [Png, Jpeg],
        });
    }

    public async Task<SaveChoice> AskShotGroupChangedAsync(string file) =>
        await new PromptWindow(Strings.Get("Sg_ChangedTitle"), Strings.Format("Sg_ChangedMessage", file),
            Strings.Get("Sg_Yes"), Strings.Get("Sg_Discard"), Strings.Get("Sg_Back")).ShowDialog<int?>(Top()) switch
        {
            0 => SaveChoice.Save,
            1 => SaveChoice.Discard,
            _ => SaveChoice.Cancel,
        };

    TranslateWindow? _translate;

    /// <summary>Help ▸ Translate Application..: one window; an open one is brought to front.</summary>
    public void ShowTranslate(Func<TranslateViewModel> vm)
    {
        if (_translate is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var w = _translate = new TranslateWindow { DataContext = vm() };
        w.Closed += (_, _) => _translate = null;
        w.Show(_owner());
    }

    TranslateSearchWindow? _translateSearch;

    public void ShowTranslateSearch(TranslateSearchViewModel vm)
    {
        if (_translateSearch is { } open && open.DataContext == vm)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        _translateSearch?.Close();
        var w = _translateSearch = new TranslateSearchWindow { DataContext = vm };
        w.Closed += (_, _) => { if (_translateSearch == w) _translateSearch = null; };
        w.Show(_translate is { DataContext: var editor } t && editor == vm.Editor ? t : _owner());
    }

    static readonly FilePickerFileType LocaleFiles = new(Strings.Get("FileType_Locale")) { Patterns = ["*.locale"] };

    public async Task<string?> OpenLocaleAsync(string? startFolder)
    {
        var storage = Top().StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Get("Tr_OpenTitle"),
            FileTypeFilter = [LocaleFiles],
            SuggestedStartLocation = await Folder(storage, startFolder),
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SaveLocaleAsync(string suggestedName, string? startFolder, bool export)
    {
        var storage = Top().StorageProvider;
        return await SavePathAsync(storage, new FilePickerSaveOptions
        {
            Title = Strings.Get(export ? "Tr_ExportTitle" : "Tr_SaveTitle"),
            SuggestedStartLocation = await Folder(storage, startFolder),
            SuggestedFileName = suggestedName,
            DefaultExtension = "locale",
            FileTypeChoices = [LocaleFiles],
        });
    }

    public async Task<bool> ConfirmToolWindowsAsync(object owner)
    {
        // the page editor is a dialog, so maybe on a window the main one owns (the report window)
        if (_pageEditor is { DataContext: PageEditViewModel { IsDirty: true } p } pw && Owners(pw).Any(o => o.DataContext == owner))
        {
            pw.Activate();
            if (!await p.CanCloseAsync()) return false;
        }
        if (_translate is { DataContext: TranslateViewModel { HasChanges: true } t } tw && tw.Owner?.DataContext == owner)
        {
            tw.Activate();
            if (!await t.CanCloseAsync()) return false;
        }
        if (_shotGroups is { DataContext: ShotGroupViewModel { Modified: true } s } sw && sw.Owner?.DataContext == owner)
        {
            sw.Activate();
            if (!await s.CanCloseAsync()) return false;
        }
        if (_reportDesigner is { DataContext: ReportDesignerViewModel { IsDirty: true } r } rw && rw.Owner?.DataContext == owner)
        {
            if (rw.WindowState == WindowState.Minimized) rw.WindowState = WindowState.Normal;
            rw.Activate();
            if (!await r.CanCloseAsync()) return false;
        }
        if (_calibration is { DataContext: PowderCalibrationViewModel { HasUnsavedFit: true } c } cw && cw.Owner?.DataContext == owner)
        {
            if (cw.WindowState == WindowState.Minimized) cw.WindowState = WindowState.Normal;
            cw.Activate();
            if (!await c.CanCloseAsync()) return false;
        }
        foreach (var dw in _designers.Values.ToList())
            if (dw.Owner?.DataContext == owner && !await ConfirmDesignerAsync(dw)) return false;
        return true;
    }

    static IEnumerable<Window> Owners(Window w)
    {
        for (var o = w.Owner as Window; o != null; o = o.Owner as Window) yield return o;
    }

    static async Task<bool> ConfirmDesignerAsync(CartridgeDesignerWindow w)
    {
        if (w.DataContext is not CartridgeDesignerViewModel d) return true;
        d.CommitPendingEdit?.Invoke();   // a value still being typed is a change too
        if (!d.Changed) return true;
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
        return await d.CanCloseAsync();
    }

    /// <summary>The designer opened for this tab, unless New or Open has moved it off the tab's load since.</summary>
    CartridgeDesignerWindow? DesignerOfTab(DocumentViewModel tab) =>
        _designers.TryGetValue(tab, out var w) && w.DataContext is CartridgeDesignerViewModel d && d.Edits(tab) ? w : null;

    public Task<bool> ConfirmTabDesignerAsync(DocumentViewModel tab) =>
        DesignerOfTab(tab) is { } w ? ConfirmDesignerAsync(w) : Task.FromResult(true);

    public void CloseTabDesigner(DocumentViewModel tab) => DesignerOfTab(tab)?.CloseDecided();

    /// <summary>GRT's kAlertContentOfFileChanged, as the shot group window asks it.</summary>
    public Task<SaveChoice> AskLocaleChangedAsync(string file) => AskShotGroupChangedAsync(file);

    public Task<ShotNote?> EditShotNoteAsync(ShotNote note, IReadOnlyList<string> pragmas) =>
        new ShotNoteEditWindow(note, pragmas).ShowDialog<ShotNote?>(Top());

    public Task<string?> EditTextAsync(string title, string text) =>
        new ShotNoteEditWindow(text, [], title).ShowDialog<string?>(Top());

    public Task ShowLeakageAsync(LeakageViewModel vm) =>
        new LeakageWindow { DataContext = vm }.ShowDialog<bool>(Top());

    public Task ShowPtAsync(PtViewModel vm) =>
        new PtWindow { DataContext = vm }.ShowDialog<bool>(Top());

    PageEditWindow? _pageEditor;

    public Task EditPageAsync(PageEditViewModel editor)
    {
        var w = _pageEditor = new PageEditWindow { DataContext = editor };
        w.Closed += (_, _) => { if (_pageEditor == w) _pageEditor = null; };
        return w.ShowDialog<bool>(Top());
    }

    public async Task<IReadOnlyList<string>> OpenUserFilesAsync(bool bulletLists = false, bool caliberLists = false)
    {
        var files = await Top().StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Plain("Picker_Import"),
            FileTypeFilter = bulletLists ? [UserFilesOrBulletLists, UserFiles]
                : caliberLists ? [UserFilesOrCaliberLists, UserFiles] : [UserFiles],
            AllowMultiple = true,   // Ctrl/Shift-click (Cmd on macOS) picks several files at once
        });
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }

    /// <summary>The export's suggested file name with its table's extension already on it ("Hodgdon Varget.propellant"):
    /// a powder named "... lot 2.1" would otherwise look to the system dialog as if it had the extension ".1" and be
    /// saved without ".propellant", so Import would not list it.</summary>
    internal static string UserFileName(string table, string suggestedName) =>
        suggestedName.EndsWith("." + table, StringComparison.OrdinalIgnoreCase) ? suggestedName : suggestedName + "." + table;

    public async Task<string?> SaveUserFileAsync(string table, string suggestedName, string? title = null)
    {
        return await SavePathAsync(Top().StorageProvider, new FilePickerSaveOptions
        {
            Title = title ?? Strings.Plain("Picker_ExportAll"),
            SuggestedFileName = UserFileName(table, suggestedName),
            DefaultExtension = table,
            FileTypeChoices = [UserFiles],
        });
    }

    public Task<ExportDiagramChoice?> ShowExportDiagramAsync(ExportDiagramViewModel vm) =>
        new ExportDiagramWindow { DataContext = vm }.ShowDialog<ExportDiagramChoice?>(Top());

    public Task ShowExportDrawingAsync(ExportDrawingViewModel vm) =>
        new ExportDrawingWindow { DataContext = vm }.ShowDialog(Top());

    public Task<(ExportResultsConfig Config, bool ShowAfter)?> ShowExportResultsAsync(ExportResultsViewModel vm) =>
        new ExportResultsWindow { DataContext = vm }.ShowDialog<(ExportResultsConfig, bool)?>(Top());

    public async Task<string?> SaveExportAsync(string suggestedName, string format)
    {
        return await SavePathAsync(Top().StorageProvider, new FilePickerSaveOptions
        {
            Title = Strings.Get("ExpRes_Title"),
            SuggestedFileName = suggestedName,
            DefaultExtension = format,
            FileTypeChoices = [new FilePickerFileType(format.ToUpperInvariant()) { Patterns = ["*." + format] }],
        });
    }

    public async Task<string?> SavePictureAsync(string suggestedName, bool tiff = false, string? title = null)
    {
        return await SavePathAsync(Top().StorageProvider, new FilePickerSaveOptions
        {
            Title = title ?? Strings.Plain("Meas_ExportChartPicture"),
            SuggestedFileName = suggestedName,
            DefaultExtension = "png",
            FileTypeChoices = tiff ? [Png, Jpeg, Tiff] : [Png, Jpeg],
        });
    }

    public async Task<string?> SaveChartDataAsync(string suggestedName)
    {
        return await SavePathAsync(Top().StorageProvider, new FilePickerSaveOptions
        {
            Title = Strings.Plain("Meas_ExportChartData"),
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
            FileTypeChoices = [Json],
        });
    }

    public async Task<string?> SavePdfAsync(string suggestedName)
    {
        return await SavePathAsync(Top().StorageProvider, new FilePickerSaveOptions
        {
            Title = Strings.Get("Report_SavePdfTitle"),
            SuggestedFileName = suggestedName,
            DefaultExtension = "pdf",
            FileTypeChoices = [Pdf],
        });
    }

    public async Task<string?> AskTextAsync(string title, string text)
    {
        var w = new PromptWindow(title, "", Strings.Get("Ok"), Strings.Get("Cancel"));
        var box = w.AddTextBox(text);
        return await w.ShowDialog<int?>(Top()) == 0 ? box.Text ?? "" : null;
    }

    public async Task<string?> AskPasswordAsync(string title, string message)
    {
        var w = new PromptWindow(title, message, Strings.Get("Ok"), Strings.Get("Cancel"));
        var box = w.AddTextBox("");
        box.PasswordChar = '•';
        return await w.ShowDialog<int?>(Top()) == 0 ? box.Text ?? "" : null;
    }

    public async Task<string?> EditTextAsync(string title, string text, bool lines)
    {
        var w = new PromptWindow(title, "", Strings.Get("Ok"), Strings.Get("Cancel"));
        var box = w.AddTextEditor(text, lines);
        return await w.ShowDialog<int?>(Top()) == 0 ? box.Text ?? "" : null;
    }

    /// <summary>Pictures/Files ▸ Add: "All files" first, so the picker opens on every type, not pictures only.</summary>
    internal static readonly IReadOnlyList<FilePickerFileType> GalleryAddFilter =
        [new(Strings.Get("FileType_All")) { Patterns = ["*"] }, Pictures];

    public async Task<IReadOnlyList<string>> OpenGalleryFilesAsync()
    {
        var files = await Top().StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Get("Gallery_AddTitle"),
            FileTypeFilter = GalleryAddFilter,
            AllowMultiple = true,
        });
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }

    public async Task<string?> SaveGalleryFileAsync(string suggestedName, bool picture)
    {
        var ext = Path.GetExtension(suggestedName).TrimStart('.');
        return await SavePathAsync(Top().StorageProvider, new FilePickerSaveOptions
        {
            Title = Strings.Get("Gallery_SaveTitle"),
            SuggestedFileName = suggestedName,
            DefaultExtension = picture ? "jpg" : ext.Length > 0 ? ext : null,
            FileTypeChoices = picture ? [Jpeg, Png] : [new(Strings.Get("FileType_All")) { Patterns = ["*"] }],
        });
    }
}
