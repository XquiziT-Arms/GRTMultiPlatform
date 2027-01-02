// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Tests;

/// <summary>Scripted dialogs: queued answers, recorded errors.</summary>
public sealed class FakeDialogs : IDialogs
{
    public Queue<string?> OpenAnswers { get; } = new();
    public Queue<string?> SaveAnswers { get; } = new();
    public Queue<SaveChoice> SaveChanges { get; } = new();
    public DbItem? PickAnswer { get; set; }
    public List<string> Errors { get; } = new();
    public List<string> Asked { get; } = new();

    /// <summary>The Rename field dialog's answers (null: Cancel); the field names it was opened for, in order.</summary>
    public Queue<UserFieldSetting?> RenameAnswers { get; } = new();
    public List<string> Renamed { get; } = new();
    public Task<UserFieldSetting?> RenameFieldAsync(string name, UserFieldSetting current)
    {
        Renamed.Add(name);
        return Task.FromResult(RenameAnswers.Count > 0 ? RenameAnswers.Dequeue() : null);
    }

    /// <summary>The start folder of every Open/Save dialog, in order.</summary>
    public List<string?> StartFolders { get; } = new();

    public Task<string?> OpenLoadAsync(string? startFolder)
    {
        StartFolders.Add(startFolder);
        return Task.FromResult(OpenAnswers.Count > 0 ? OpenAnswers.Dequeue() : null);
    }
    /// <summary>File ▸ Open.. answers several files from OpenManyAnswers, else one from OpenAnswers.</summary>
    public Queue<string[]> OpenManyAnswers { get; } = new();
    public async Task<IReadOnlyList<string>> OpenLoadsAsync(string? startFolder)
    {
        if (OpenManyAnswers.Count > 0)
        {
            StartFolders.Add(startFolder);
            return OpenManyAnswers.Dequeue();
        }
        return await OpenLoadAsync(startFolder) is { } one ? [one] : [];
    }
    /// <summary>The suggested file name of every Save dialog, in order.</summary>
    public List<string> SuggestedNames { get; } = new();
    public Task<string?> SaveLoadAsync(string suggestedName, string? startFolder)
    {
        StartFolders.Add(startFolder);
        SuggestedNames.Add(suggestedName);
        return Task.FromResult(SaveAnswers.Count > 0 ? SaveAnswers.Dequeue() : null);
    }
    /// <summary>Open/Save Project share OpenAnswers / SaveAnswers, StartFolders and SuggestedNames.</summary>
    public Task<string?> OpenProjectAsync(string? startFolder) => OpenLoadAsync(startFolder);
    public Task<string?> SaveProjectAsync(string suggestedName, string? startFolder) => SaveLoadAsync(suggestedName, startFolder);
    /// <summary>When set, the next save-changes question waits on this instead of the SaveChanges queue.</summary>
    public TaskCompletionSource<SaveChoice>? SaveChangesPending { get; set; }
    public Task<SaveChoice> AskSaveChangesAsync(string caption)
    {
        Asked.Add(caption);
        if (SaveChangesPending is { } pending)
        {
            SaveChangesPending = null;
            return pending.Task;
        }
        return Task.FromResult(SaveChanges.Count > 0 ? SaveChanges.Dequeue() : SaveChoice.Cancel);
    }
    /// <summary>Answers to the page editor's unsaved-changes question (default Cancel); the page id goes to Asked.</summary>
    public Queue<SaveChoice> PageSaves { get; } = new();
    public Task<SaveChoice> AskSavePageAsync(string page)
    {
        Asked.Add(page);
        return Task.FromResult(PageSaves.Count > 0 ? PageSaves.Dequeue() : SaveChoice.Cancel);
    }
    public Queue<DuplicateChoice> Duplicates { get; } = new();
    public DbPickerViewModel? LastPicker { get; private set; }
    public Task<DbItem?> PickAsync(DbPickerViewModel picker)
    {
        LastPicker = picker;
        return Task.FromResult(PickAnswer);
    }
    public Task<DuplicateChoice> AskDuplicateAsync(string name)
    {
        Asked.Add(name);
        return Task.FromResult(Duplicates.Count > 0 ? Duplicates.Dequeue() : DuplicateChoice.Cancel);
    }
    /// <summary>Answers to the name field's "No exact match" question; the default, Show similar, opens the list.</summary>
    /// <summary>Answers to Powder Calibration's Update / Copy question (default Cancel); the name goes to Asked.</summary>
    public Queue<CalibrationSaveChoice> CalibrationSaves { get; } = new();
    public Task<CalibrationSaveChoice> AskCalibrationSaveAsync(string name)
    {
        Asked.Add(name);
        return Task.FromResult(CalibrationSaves.Count > 0 ? CalibrationSaves.Dequeue() : CalibrationSaveChoice.Cancel);
    }

    public Queue<DuplicateChoice> NoMatch { get; } = new();
    public Task<DuplicateChoice> AskNoMatchAsync(string name)
    {
        Asked.Add(Strings.Format("Db_NoMatch", name));
        return Task.FromResult(NoMatch.Count > 0 ? NoMatch.Dequeue() : DuplicateChoice.ShowSimilar);
    }
    public Task ShowErrorAsync(string message) { Errors.Add(message); return Task.CompletedTask; }
    public List<(string Title, string Message, string Button)> Alerts { get; } = new();
    public Task ShowAlertAsync(string title, string message, string button)
    {
        Alerts.Add((title, message, button));
        if (AlertThrows is { } e)
        {
            AlertThrows = null;
            throw e;
        }
        return Task.CompletedTask;
    }
    /// <summary>When set, the next ShowAlertAsync throws it (an unexpected failure while a file opens).</summary>
    public Exception? AlertThrows { get; set; }
    /// <summary>Answers to two-button GRT alerts (default false: the second button), and what was asked.</summary>
    public Queue<bool> AlertAnswers { get; } = new();
    public List<(string Title, string Message, string Yes, string No)> AlertAsks { get; } = new();
    public Task<bool> AskAlertAsync(string title, string message, string yes, string no)
    {
        AlertAsks.Add((title, message, yes, no));
        return Task.FromResult(AlertAnswers.Count > 0 && AlertAnswers.Dequeue());
    }
    public List<string> Infos { get; } = new();
    public Task ShowInfoAsync(string message) { Infos.Add(message); return Task.CompletedTask; }
    public int AboutShown { get; private set; }
    /// <summary>The update check: answers to "check automatically?" (default No, not ticked), "up to date" (default OK,
    /// not Show Info) and the update window (default Close); what was shown.</summary>
    public Queue<(bool Yes, bool DontAsk)> AutoUpdateAnswers { get; } = new();
    public int AutoUpdateAsked { get; private set; }
    public Task<(bool Yes, bool DontAsk)> AskAutoUpdateCheckAsync()
    {
        AutoUpdateAsked++;
        return Task.FromResult(AutoUpdateAnswers.Count > 0 ? AutoUpdateAnswers.Dequeue() : (false, false));
    }
    public Queue<bool> UpToDateShowInfo { get; } = new();
    public List<string> UpToDateShown { get; } = new();
    public Task<bool> ShowUpToDateAsync(string version)
    {
        UpToDateShown.Add(version);
        return Task.FromResult(UpToDateShowInfo.Count > 0 && UpToDateShowInfo.Dequeue());
    }
    public Queue<UpdateChoice> UpdateChoices { get; } = new();
    public List<(string Heading, string Text)> UpdatesShown { get; } = new();
    public Task<UpdateChoice> ShowUpdateInfoAsync(string heading, string text)
    {
        UpdatesShown.Add((heading, text));
        return Task.FromResult(UpdateChoices.Count > 0 ? UpdateChoices.Dequeue() : UpdateChoice.Close);
    }
    public Task ShowAboutAsync() { AboutShown++; return Task.CompletedTask; }

    /// <summary>Plays the user in the entry editor: edit the fields, return true to save. Null: cancel.</summary>
    public Func<EntryEditorViewModel, bool>? OnEdit { get; set; }
    public Queue<bool> Confirms { get; } = new();
    public Queue<string?> UserFileOpens { get; } = new();
    public Queue<string?> UserFileSaves { get; } = new();

    public Queue<string?> ColourAnswers { get; } = new();
    public List<string> ColoursAsked { get; } = new();

    public Task<string?> PickColourAsync(string hex)
    {
        ColoursAsked.Add(hex);
        return Task.FromResult(ColourAnswers.Count > 0 ? ColourAnswers.Dequeue() : null);
    }

    public Task<bool> ConfirmAsync(string message, string yes)
    {
        Asked.Add(message);
        return Task.FromResult(Confirms.Count > 0 && Confirms.Dequeue());
    }

    /// <summary>Answers to the Gun Database's no-match question (default Cancel), and whether Select was offered.</summary>
    public Queue<GunNoMatchChoice> GunNoMatch { get; } = new();
    public List<bool> GunNoMatchCanSelect { get; } = new();
    public List<bool> GunNoMatchCanUpdate { get; } = new();

    public Task<GunNoMatchChoice> AskGunNoMatchAsync(string message, bool canSelect, bool canUpdate = false)
    {
        Asked.Add(message);
        GunNoMatchCanSelect.Add(canSelect);
        GunNoMatchCanUpdate.Add(canUpdate);
        return Task.FromResult(GunNoMatch.Count > 0 ? GunNoMatch.Dequeue() : GunNoMatchChoice.Cancel);
    }

    /// <summary>Runs inside AskCloseTabAsync before it answers: a change made while the dialog is open.</summary>
    public Action? OnAsk { get; set; }

    public Task<bool> AskCloseTabAsync(string title)
    {
        Asked.Add(title);
        OnAsk?.Invoke();
        return Task.FromResult(Confirms.Count > 0 && Confirms.Dequeue());
    }

    /// <summary>Answers to a main window X's Back / Quit program / Close window question (default Back), and how often asked.</summary>
    public Queue<CloseWindowChoice> CloseWindowAnswers { get; } = new();
    public int CloseWindowAsked { get; private set; }

    public Task<CloseWindowChoice> AskCloseWindowAsync()
    {
        CloseWindowAsked++;
        return Task.FromResult(CloseWindowAnswers.Count > 0 ? CloseWindowAnswers.Dequeue() : CloseWindowChoice.Back);
    }

    public Task<bool> EditEntryAsync(EntryEditorViewModel editor) => Task.FromResult(OnEdit?.Invoke(editor) ?? false);
    /// <summary>Select picture..'s answer (a uuid, default cancelled); the dialog's view-model goes to LastPictureSelect.</summary>
    public string? PictureSelectAnswer { get; set; }
    public PictureSelectViewModel? LastPictureSelect { get; private set; }
    public Task<string?> SelectPictureAsync(PictureSelectViewModel select)
    {
        LastPictureSelect = select;
        return Task.FromResult(PictureSelectAnswer);
    }
    /// <summary>Several files picked in one import dialog; when empty, UserFileOpens gives one file.</summary>
    public Queue<string[]> UserFilesOpens { get; } = new();
    public List<bool> UserFilesBulletLists { get; } = new();
    public List<bool> UserFilesCaliberLists { get; } = new();
    public Task<IReadOnlyList<string>> OpenUserFilesAsync(bool bulletLists = false, bool caliberLists = false)
    {
        UserFilesBulletLists.Add(bulletLists);
        UserFilesCaliberLists.Add(caliberLists);
        return Task.FromResult<IReadOnlyList<string>>(UserFilesOpens.Count > 0 ? UserFilesOpens.Dequeue()
            : UserFileOpens.Count > 0 && UserFileOpens.Dequeue() is { } one ? [one] : []);
    }
    /// <summary>The names the user-file export dialog suggested.</summary>
    public List<string> UserFileNames { get; } = new();
    /// <summary>The titles given to that dialog; null for its usual one.</summary>
    public List<string?> UserFileTitles { get; } = new();
    public Task<string?> SaveUserFileAsync(string table, string suggestedName, string? title = null)
    {
        UserFileTitles.Add(title);
        UserFileNames.Add(suggestedName);
        return Task.FromResult(UserFileSaves.Count > 0 ? UserFileSaves.Dequeue() : null);
    }

    /// <summary>Answers to the chart picture's save dialog, and the names it suggested.</summary>
    public Queue<string?> PictureSaves { get; } = new();
    public List<string> PictureNames { get; } = new();
    public Queue<string?> DataSaves { get; } = new();
    public List<string> DataNames { get; } = new();
    public Task<string?> SaveChartDataAsync(string suggestedName)
    {
        DataNames.Add(suggestedName);
        return Task.FromResult(DataSaves.Count > 0 ? DataSaves.Dequeue() : null);
    }
    public Queue<string?> PdfSaves { get; } = new();
    public List<string> PdfNames { get; } = new();
    public Task<string?> SavePdfAsync(string suggestedName)
    {
        PdfNames.Add(suggestedName);
        return Task.FromResult(PdfSaves.Count > 0 ? PdfSaves.Dequeue() : null);
    }
    /// <summary>Answers to File ▸ Export results-diagram as picture's dialog (none left: Cancel).</summary>
    public Queue<ExportDiagramChoice> ExportDiagrams { get; } = new();
    public Task<ExportDiagramChoice?> ShowExportDiagramAsync(ExportDiagramViewModel vm) =>
        Task.FromResult(ExportDiagrams.Count > 0 ? ExportDiagrams.Dequeue() : null);
    /// <summary>The drawing exports opened, and what the user does in each before it closes.</summary>
    public List<ExportDrawingViewModel> ExportDrawings { get; } = new();
    public Func<ExportDrawingViewModel, Task>? OnExportDrawing { get; set; }
    public Task ShowExportDrawingAsync(ExportDrawingViewModel vm)
    {
        ExportDrawings.Add(vm);
        return OnExportDrawing?.Invoke(vm) ?? Task.CompletedTask;
    }
    public Queue<(ExportResultsConfig, bool)> ExportResults { get; } = new();
    public Task<(ExportResultsConfig Config, bool ShowAfter)?> ShowExportResultsAsync(ExportResultsViewModel vm) =>
        Task.FromResult<(ExportResultsConfig, bool)?>(ExportResults.Count > 0 ? ExportResults.Dequeue() : null);
    public Queue<string?> ExportSaves { get; } = new();
    public List<(string, string)> ExportNames { get; } = new();
    public Task<string?> SaveExportAsync(string suggestedName, string format)
    {
        ExportNames.Add((suggestedName, format));
        return Task.FromResult(ExportSaves.Count > 0 ? ExportSaves.Dequeue() : null);
    }
    public List<bool> PictureTiff { get; } = new();
    public List<string> PictureTitles { get; } = new();
    public Task<string?> SavePictureAsync(string suggestedName, bool tiff = false, string? title = null)
    {
        PictureTitles.Add(title ?? Strings.Get("Meas_ExportChartPicture"));
        PictureNames.Add(suggestedName);
        PictureTiff.Add(tiff);
        return Task.FromResult(PictureSaves.Count > 0 ? PictureSaves.Dequeue() : null);
    }

    /// <summary>Plays the user in the gun editor: edit, return true for OK. Null: cancel.</summary>
    public Func<GunEditorViewModel, bool>? OnEditGun { get; set; }
    public Task<bool> EditGunAsync(GunEditorViewModel editor) => Task.FromResult(OnEditGun?.Invoke(editor) ?? false);

    public List<GunDbViewModel> GunDbs { get; } = new();
    public Task ShowGunDbAsync(GunDbViewModel gunDb) { GunDbs.Add(gunDb); return Task.CompletedTask; }
    public List<PowderMassViewModel> PowderMasses { get; } = new();
    public Task ShowPowderMassAsync(PowderMassViewModel vm) { PowderMasses.Add(vm); return Task.CompletedTask; }
    public List<InitialPressureViewModel> InitialPressures { get; } = new();
    public Task ShowInitialPressureAsync(InitialPressureViewModel vm) { InitialPressures.Add(vm); return Task.CompletedTask; }

    /// <summary>The truing windows shown; <see cref="OnBcTruing"/> fills one in (and returns Keep in load) as a user would.</summary>
    public List<BcTruingViewModel> BcTruingWindows { get; } = new();
    public Func<BcTruingViewModel, Task<bool>>? OnBcTruing { get; set; }
    public Task<bool> ShowBcTruingAsync(BcTruingViewModel vm)
    {
        BcTruingWindows.Add(vm);
        return OnBcTruing?.Invoke(vm) ?? Task.FromResult(false);
    }
    public List<string> InfoWindows { get; } = new();
    public Task ShowInfoFrictionAsync() { InfoWindows.Add("friction"); return Task.CompletedTask; }
    /// <summary>What the user does in "Info - Projectile Jump": true ticks Read &amp; understood and unlocks.</summary>
    public bool GjumpUnlock { get; set; }
    public Task<bool> ShowInfoGjumpAsync() { InfoWindows.Add("gjump"); return Task.FromResult(GjumpUnlock); }
    public Task ShowInfoMaterialAsync(InfoMaterialViewModel vm) { InfoWindows.Add("material"); return Task.CompletedTask; }
    public List<ObtAutoFitViewModel> ObtAutoFits { get; } = new();
    /// <summary>What the Auto Fit window does before it closes (fits, uses); null closes it untouched.</summary>
    public Func<ObtAutoFitViewModel, Task>? ObtAutoFitDoes { get; set; }
    public async Task ShowObtAutoFitAsync(ObtAutoFitViewModel vm) { ObtAutoFits.Add(vm); if (ObtAutoFitDoes != null) await ObtAutoFitDoes(vm); }
    public List<UbcsViewModel> UbcsCharts { get; } = new();
    /// <summary>What the UBCS chart does before it closes (picks boxes); null closes it untouched.</summary>
    public Action<UbcsViewModel>? UbcsPicks { get; set; }
    public bool UbcsOk { get; set; } = true;
    public Task<bool> ShowUbcsAsync(UbcsViewModel vm) { UbcsCharts.Add(vm); UbcsPicks?.Invoke(vm); return Task.FromResult(UbcsOk); }
    /// <summary>"Apply value to DB?" answers in turn (Back when none are left); UbcsDbAsked counts the questions.</summary>
    public Queue<UbcsDbChoice> UbcsDbAnswers { get; } = new();
    public int UbcsDbAsked { get; private set; }
    public Task<UbcsDbChoice> AskUbcsToDbAsync()
    {
        UbcsDbAsked++;
        return Task.FromResult(UbcsDbAnswers.Count > 0 ? UbcsDbAnswers.Dequeue() : UbcsDbChoice.Back);
    }
    public List<TailViewModel> Tails { get; } = new();
    public Task ShowTailAsync(TailViewModel vm) { Tails.Add(vm); return Task.CompletedTask; }
    public List<LadderStepsViewModel> LadderSteps { get; } = new();
    public Task ShowLadderStepsAsync(LadderStepsViewModel vm) { LadderSteps.Add(vm); return Task.CompletedTask; }
    public List<AeffViewModel> Aeffs { get; } = new();
    public Task ShowAeffAsync(AeffViewModel vm) { Aeffs.Add(vm); return Task.CompletedTask; }
    public List<PcdViewModel> Pcds { get; } = new();
    public Task ShowPcdAsync(PcdViewModel vm) { Pcds.Add(vm); return Task.CompletedTask; }
    public List<BringBackViewModel> BringBacks { get; } = new();
    /// <summary>Bring back changes: what the window does before it closes (untick rows); true = Bring back.</summary>
    public Func<BringBackViewModel, bool> BringBackAnswer { get; set; } = _ => true;
    public Task<bool> ShowBringBackAsync(BringBackViewModel vm) { BringBacks.Add(vm); return Task.FromResult(BringBackAnswer(vm)); }
    public List<ImportUserLinesViewModel> UserLineImports { get; } = new();
    /// <summary>Kolbe powders' User line import: what the window does before it closes (untick rows); true = Import.</summary>
    public Func<ImportUserLinesViewModel, bool> UserLineAnswer { get; set; } = _ => true;
    public Task<bool> ShowImportUserLinesAsync(ImportUserLinesViewModel vm) { UserLineImports.Add(vm); return Task.FromResult(UserLineAnswer(vm)); }
    public List<ImportBulletListViewModel> BulletListImports { get; } = new();
    public Func<ImportBulletListViewModel, bool> BulletListAnswer { get; set; } = _ => true;
    public Task<bool> ShowImportBulletListAsync(ImportBulletListViewModel vm) { BulletListImports.Add(vm); return Task.FromResult(BulletListAnswer(vm)); }
    public List<ShotMarkerImportViewModel> ShotMarkerImports { get; } = new();
    /// <summary>The answer to the ShotMarker string list (it may change the ticks first); Import by default.</summary>
    public Func<ShotMarkerImportViewModel, bool> ShotMarkerAnswer { get; set; } = _ => true;
    public Task<bool> ShowShotMarkerImportAsync(ShotMarkerImportViewModel vm) { ShotMarkerImports.Add(vm); return Task.FromResult(ShotMarkerAnswer(vm)); }
    public List<UnitConverterViewModel> UnitConverters { get; } = new();
    public void ShowUnitConverter(UnitConverterViewModel vm) => UnitConverters.Add(vm);
    public List<BurnRateChartViewModel> BurnRateCharts { get; } = new();
    public void ShowBurnRateChart(Func<BurnRateChartViewModel> vm) => BurnRateCharts.Add(vm());
    public List<Bnp1PowdersViewModel> Bnp1Powders { get; } = new();
    public void ShowBnp1Powders(Func<Bnp1PowdersViewModel> vm, PowderName? at = null)
    {
        var model = vm();
        if (at is not null) model.GoTo(at);
        Bnp1Powders.Add(model);
    }
    public List<(string Title, string Message, string Checkbox)> Notes { get; } = new();
    /// <summary>The check box state ShowNoteAsync answers with.</summary>
    public bool NoteChecked { get; set; }
    /// <summary>Set: ShowNoteAsync fails with it (a dialog that could not be shown).</summary>
    public Exception? NoteFails { get; set; }
    public Task<bool> ShowNoteAsync(string title, string message, string checkbox)
    {
        if (NoteFails is { } fail) return Task.FromException<bool>(fail);
        Notes.Add((title, message, checkbox));
        return Task.FromResult(NoteChecked);
    }
    /// <summary>ChooseArrangementAsync's answers: Expert (null = Skip) and the "don't show again" box.</summary>
    public Queue<(bool? Expert, bool DontShow)> Arrangements { get; } = new();
    public int ArrangementsShown { get; private set; }
    public Task<(bool? Expert, bool DontShow)> ChooseArrangementAsync()
    {
        ArrangementsShown++;
        return Task.FromResult(Arrangements.Count > 0 ? Arrangements.Dequeue() : ((bool?)null, false));
    }
    public List<BlackPowderViewModel> BlackPowders { get; } = new();
    public void ShowBlackPowder(BlackPowderViewModel vm) => BlackPowders.Add(vm);
    public List<FindReplaceViewModel> FindReplaces { get; } = new();
    public void ShowFindReplace(FindReplaceViewModel vm) => FindReplaces.Add(vm);
    public List<ResultValuesViewModel> ResultValues { get; } = new();
    public void ShowResultValues(ResultValuesViewModel vm) => ResultValues.Add(vm);
    public List<ReportDesignerViewModel> ReportDesigners { get; } = new();
    public void ShowReportDesigner(Func<ReportDesignerViewModel> vm, string? design) => ReportDesigners.Add(vm());
    /// <summary>What the user does in View ▸ Text and Toolbar size.. / Colors, Appearance.. (none: Cancel).</summary>
    public Action<TextSizeViewModel>? OnTextSize { get; set; }
    public Task ShowTextSizeAsync(TextSizeViewModel vm) { OnTextSize?.Invoke(vm); return Task.CompletedTask; }
    public Action<AppearanceViewModel>? OnAppearance { get; set; }
    public Task ShowAppearanceAsync(AppearanceViewModel vm) { OnAppearance?.Invoke(vm); return Task.CompletedTask; }
    public List<ObtViewModel> Obts { get; } = new();
    public void ShowObt(Func<ObtViewModel> vm, object? key = null) => Obts.Add(vm());
    public List<BallisticViewModel> Ballistics { get; } = new();
    public void ShowBallistic(Func<BallisticViewModel> vm, object? key = null) => Ballistics.Add(vm());
    public List<PowderCalibrationViewModel> PowderCalibrations { get; } = new();
    public void ShowPowderCalibration(Func<PowderCalibrationViewModel> vm, object? key = null) => PowderCalibrations.Add(vm());
    public List<PowderSynthesisViewModel> PowderSyntheses { get; } = new();
    public void ShowPowderSynthesis(PowderSynthesisViewModel vm) => PowderSyntheses.Add(vm);
    public List<ChronoVsSimViewModel> ChronoVsSims { get; } = new();
    public void ShowChronoVsSim(ChronoVsSimViewModel vm) => ChronoVsSims.Add(vm);
    public List<ShotGroupViewModel> ShotGroups { get; } = new();
    public void ShowShotGroups(Func<ShotGroupViewModel> vm) => ShotGroups.Add(vm());
    /// <summary>Answers to the .shotgroup open / save dialogs, the picture open / save dialogs and the
    /// content-changed question (default Back), with what they were asked.</summary>
    public Queue<string?> ShotGroupOpens { get; } = new();
    public Queue<string?> ShotGroupSaves { get; } = new();
    public Queue<string?> PictureOpens { get; } = new();
    public Queue<SaveChoice> ShotGroupChanged { get; } = new();
    public Task<string?> OpenShotGroupAsync(string? startFolder)
    {
        StartFolders.Add(startFolder);
        return Task.FromResult(ShotGroupOpens.Count > 0 ? ShotGroupOpens.Dequeue() : null);
    }
    public Task<string?> SaveShotGroupAsync(string suggestedName, string? startFolder)
    {
        StartFolders.Add(startFolder);
        SuggestedNames.Add(suggestedName);
        return Task.FromResult(ShotGroupSaves.Count > 0 ? ShotGroupSaves.Dequeue() : null);
    }
    /// <summary>Answers to the Appearance window's .colortheme open / save dialogs.</summary>
    public Queue<string?> ColorThemeOpens { get; } = new();
    public Queue<string?> ColorThemeSaves { get; } = new();
    public Task<string?> OpenColorThemeAsync(string? startFolder)
    {
        StartFolders.Add(startFolder);
        return Task.FromResult(ColorThemeOpens.Count > 0 ? ColorThemeOpens.Dequeue() : null);
    }
    public Task<string?> SaveColorThemeAsync(string suggestedName, string? startFolder)
    {
        StartFolders.Add(startFolder);
        SuggestedNames.Add(suggestedName);
        return Task.FromResult(ColorThemeSaves.Count > 0 ? ColorThemeSaves.Dequeue() : null);
    }
    public Task<string?> OpenPictureAsync(string? startFolder)
    {
        StartFolders.Add(startFolder);
        return Task.FromResult(PictureOpens.Count > 0 ? PictureOpens.Dequeue() : null);
    }
    public Task<string?> SaveShotGroupPictureAsync(string suggestedName) => SavePictureAsync(suggestedName);
    public Task<SaveChoice> AskShotGroupChangedAsync(string file)
    {
        Asked.Add(file);
        return Task.FromResult(ShotGroupChanged.Count > 0 ? ShotGroupChanged.Dequeue() : SaveChoice.Cancel);
    }
    /// <summary>Plays the user in the note editor: the text in, the saved text out (null: cancel).</summary>
    public Func<string, string?>? OnEditNote { get; set; }
    /// <summary>Plays the user in the note editor with its options: the note in, the saved note out (null: cancel).</summary>
    public Func<ShotNote, ShotNote?>? OnEditNoteStyle { get; set; }
    public List<IReadOnlyList<string>> NotePragmas { get; } = new();
    public Task<ShotNote?> EditShotNoteAsync(ShotNote note, IReadOnlyList<string> pragmas)
    {
        NotePragmas.Add(pragmas);
        if (OnEditNoteStyle is { } s) return Task.FromResult(s(note));
        return Task.FromResult(OnEditNote?.Invoke(note.Text) is { } t ? note with { Text = t } : null);
    }
    /// <summary>Plays the user in the multi-line text editor (null: cancel).</summary>
    public Func<string, string?>? OnEditText { get; set; }
    public List<(string Title, string Text)> TextEdits { get; } = new();
    public Task<string?> EditTextAsync(string title, string text)
    {
        TextEdits.Add((title, text));
        return Task.FromResult(OnEditText is { } f ? f(text) : null);
    }
    public List<LeakageViewModel> Leakages { get; } = new();
    public Task ShowLeakageAsync(LeakageViewModel vm) { Leakages.Add(vm); return Task.CompletedTask; }
    public List<PtViewModel> Pts { get; } = new();
    public Task ShowPtAsync(PtViewModel vm) { Pts.Add(vm); return Task.CompletedTask; }
    public List<PageEditViewModel> PageEditors { get; } = new();
    public Task EditPageAsync(PageEditViewModel editor) { PageEditors.Add(editor); return Task.CompletedTask; }

    public Queue<IReadOnlyList<string>> ImportFiles { get; } = new();
    public Queue<string?> Folders { get; } = new();
    public Queue<bool?> Units { get; } = new();
    /// <summary>The title of every import file / folder dialog, in order.</summary>
    public List<string> ImportTitles { get; } = new();
    /// <summary>The files each import file dialog offered, in order.</summary>
    public List<ImportFileKind> ImportKinds { get; } = new();
    /// <summary>Runs while the import file dialog is "open".</summary>
    public Action? OnImportFiles { get; set; }

    public Task<IReadOnlyList<string>> OpenImportFilesAsync(string title, ImportFileKind kind = ImportFileKind.Csv)
    {
        ImportTitles.Add(title);
        ImportKinds.Add(kind);
        OnImportFiles?.Invoke();
        return Task.FromResult(ImportFiles.Count > 0 ? ImportFiles.Dequeue() : (IReadOnlyList<string>)[]);
    }
    public Task<string?> OpenFolderAsync(string title)
    {
        ImportTitles.Add(title);
        return Task.FromResult(Folders.Count > 0 ? Folders.Dequeue() : null);
    }
    public Task<bool?> AskImportUnitsAsync() => Task.FromResult(Units.Count > 0 ? Units.Dequeue() : null);
    /// <summary>The answers to the Garmin Xero FPS question (default: cancel, as AskImportUnitsAsync) and how often it was asked.</summary>
    public Queue<bool?> GarminUnits { get; } = new();
    public int GarminUnitsAsked { get; private set; }
    public Task<bool?> AskGarminUnitsAsync()
    {
        GarminUnitsAsked++;
        return Task.FromResult(GarminUnits.Count > 0 ? GarminUnits.Dequeue() : null);
    }

    /// <summary>Every Cartridge Designer shown, with its key (one window per key), and the answers to its file
    /// dialogs and unsaved-changes question (default Cancel); the asked name goes to Asked.</summary>
    public List<(object Key, CartridgeDesignerViewModel Vm)> CartridgeDesigners { get; } = new();
    public Queue<string?> CaliberOpens { get; } = new();
    public Queue<string?> CaliberSaves { get; } = new();
    public List<string> CaliberSaveNames { get; } = new();
    public Queue<SaveChoice> CaliberChanged { get; } = new();
    public void ShowCartridgeDesigner(object key, Func<CartridgeDesignerViewModel> vm)
    {
        if (CartridgeDesigners.All(d => !d.Key.Equals(key))) CartridgeDesigners.Add((key, vm()));
    }
    /// <summary>Every database window shown (one per table), and the answers to GRT's "Important Note" apply warnings
    /// (default Yes, not ticked); the note goes to Asked.</summary>
    public List<(string Table, DbPickerViewModel Vm)> DbWindows { get; } = new();
    public Queue<(bool Yes, bool DontAsk)> ImportantNotes { get; } = new();
    public void ShowDbWindow(string table, Func<DbPickerViewModel> vm)
    {
        if (DbWindows.All(w => w.Table != table)) DbWindows.Add((table, vm()));
    }
    /// <summary>Runs while the "Important Note" question is open (another write landing meanwhile).</summary>
    public Action? OnImportantNote { get; set; }
    public Task<(bool Yes, bool DontAsk)> AskImportantNoteAsync(string note, string question)
    {
        Asked.Add(note);
        OnImportantNote?.Invoke();
        return Task.FromResult(ImportantNotes.Count > 0 ? ImportantNotes.Dequeue() : (true, false));
    }
    public Task<string?> OpenCaliberFileAsync() => Task.FromResult(CaliberOpens.Count > 0 ? CaliberOpens.Dequeue() : null);
    public Task<string?> SaveCaliberFileAsync(string suggestedName)
    {
        CaliberSaveNames.Add(suggestedName);
        return Task.FromResult(CaliberSaves.Count > 0 ? CaliberSaves.Dequeue() : null);
    }
    /// <summary>Answers to the powder search's configuration open/save dialogs (default cancelled); suggested names
    /// go to SearchConfigSaveNames.</summary>
    public Queue<string?> SearchConfigOpens { get; } = new();
    public Queue<string?> SearchConfigSaves { get; } = new();
    public List<string> SearchConfigSaveNames { get; } = new();
    public Task<string?> OpenSearchConfigAsync() =>
        Task.FromResult(SearchConfigOpens.Count > 0 ? SearchConfigOpens.Dequeue() : null);
    public Task<string?> SaveSearchConfigAsync(string suggestedName)
    {
        SearchConfigSaveNames.Add(suggestedName);
        return Task.FromResult(SearchConfigSaves.Count > 0 ? SearchConfigSaves.Dequeue() : null);
    }

    /// <summary>Paths the results-list save picker returns, in order (null or empty = cancelled); the suggested
    /// names and whether HTML was asked go to ResultsSaveNames.</summary>
    public Queue<string?> ResultsSaves { get; } = new();
    public List<(string Name, bool Html)> ResultsSaveNames { get; } = new();
    public Task<string?> SaveResultsAsync(string suggestedName, bool html)
    {
        ResultsSaveNames.Add((suggestedName, html));
        return Task.FromResult(ResultsSaves.Count > 0 ? ResultsSaves.Dequeue() : null);
    }
    public Task<SaveChoice> AskCaliberChangedAsync(string name)
    {
        Asked.Add(name);
        return Task.FromResult(CaliberChanged.Count > 0 ? CaliberChanged.Dequeue() : SaveChoice.Cancel);
    }
    /// <summary>Every progress dialog's title and text; the work runs at once. Cancel = true runs it already cancelled.</summary>
    public List<(string Title, string Text)> Progress { get; } = new();
    public bool CancelProgress { get; set; }
    public async Task<bool> RunWithProgressAsync(string title, string text, Func<IProgress<double>, CancellationToken, Task> work)
    {
        Progress.Add((title, text));
        using var cts = new CancellationTokenSource();
        if (CancelProgress) cts.Cancel();
        try
        {
            await work(new Progress<double>(), cts.Token);
            return true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>The gallery: AskTextAsync answers (null = Cancel) with each title and text asked, the Add.. picks and
    /// Save as.. paths with each suggested name.</summary>
    public Queue<string?> TextAnswers { get; } = new();
    public List<(string Title, string Text)> TextsAsked { get; } = new();
    public Task<string?> AskTextAsync(string title, string text)
    {
        TextsAsked.Add((title, text));
        return Task.FromResult(TextAnswers.Count > 0 ? TextAnswers.Dequeue() : null);
    }
    /// <summary>The password answers (null = Cancel) and how often it was asked.</summary>
    public Queue<string?> PasswordAnswers { get; } = new();
    public int PasswordAsked { get; private set; }
    public Task<string?> AskPasswordAsync(string title, string message)
    {
        PasswordAsked++;
        return Task.FromResult(PasswordAnswers.Count > 0 ? PasswordAnswers.Dequeue() : null);
    }
    /// <summary>EditTextAsync uses the same answers and asked list; each call's lines flag too.</summary>
    public List<bool> MultilineAsked { get; } = new();
    public Task<string?> EditTextAsync(string title, string text, bool lines)
    {
        MultilineAsked.Add(lines);
        return AskTextAsync(title, text);
    }
    public Queue<IReadOnlyList<string>> GalleryOpens { get; } = new();
    public Task<IReadOnlyList<string>> OpenGalleryFilesAsync() =>
        Task.FromResult(GalleryOpens.Count > 0 ? GalleryOpens.Dequeue() : (IReadOnlyList<string>)[]);
    public Queue<string?> GallerySaves { get; } = new();
    public List<(string Name, bool Picture)> GallerySaveNames { get; } = new();
    public Task<string?> SaveGalleryFileAsync(string suggestedName, bool picture)
    {
        GallerySaveNames.Add((suggestedName, picture));
        return Task.FromResult(GallerySaves.Count > 0 ? GallerySaves.Dequeue() : null);
    }
    /// <summary>Help ▸ Translate Application..: the windows shown, the locale file dialogs' answers (default cancel) and
    /// what they were asked, and the answers to the unsaved-changes question (default Back) with its file names.</summary>
    public List<TranslateViewModel> Translates { get; } = new();
    public void ShowTranslate(Func<TranslateViewModel> vm) => Translates.Add(vm());
    /// <summary>Every Find/Replace.. of an editor (the same view model again when it was open).</summary>
    public List<TranslateSearchViewModel> TranslateSearches { get; } = new();
    public void ShowTranslateSearch(TranslateSearchViewModel vm) => TranslateSearches.Add(vm);
    public Queue<string?> LocaleOpens { get; } = new();
    public List<string?> LocaleOpenFolders { get; } = new();
    public Task<string?> OpenLocaleAsync(string? startFolder)
    {
        LocaleOpenFolders.Add(startFolder);
        return Task.FromResult(LocaleOpens.Count > 0 ? LocaleOpens.Dequeue() : null);
    }
    public Queue<string?> LocaleSaves { get; } = new();
    public List<(string Name, string? Folder, bool Export)> LocaleSaveAsked { get; } = new();
    public Task<string?> SaveLocaleAsync(string suggestedName, string? startFolder, bool export)
    {
        LocaleSaveAsked.Add((suggestedName, startFolder, export));
        return Task.FromResult(LocaleSaves.Count > 0 ? LocaleSaves.Dequeue() : null);
    }
    public Queue<SaveChoice> LocaleChanged { get; } = new();
    public List<string> LocaleChangedAsked { get; } = new();
    public Task<SaveChoice> AskLocaleChangedAsync(string file)
    {
        LocaleChangedAsked.Add(file);
        return Task.FromResult(LocaleChanged.Count > 0 ? LocaleChanged.Dequeue() : SaveChoice.Cancel);
    }
    /// <summary>The owner's tool windows: every editor and shot group window shown asks, as its window would.</summary>
    public List<object> ToolsAsked { get; } = new();
    public async Task<bool> ConfirmTabDesignerAsync(DocumentViewModel tab)
    {
        foreach (var (key, d) in CartridgeDesigners)
            if (key.Equals(tab) && d.Edits(tab) && d.Changed && !await d.CanCloseAsync()) return false;
        return true;
    }
    public void CloseTabDesigner(DocumentViewModel tab) => CartridgeDesigners.RemoveAll(d => d.Key.Equals(tab) && d.Vm.Edits(tab));
    public async Task<bool> ConfirmToolWindowsAsync(object owner)
    {
        ToolsAsked.Add(owner);
        foreach (var t in Translates)
            if (t.HasChanges && !await t.CanCloseAsync()) return false;
        foreach (var s in ShotGroups)
            if (s.Modified && !await s.CanCloseAsync()) return false;
        foreach (var (_, d) in CartridgeDesigners)
            if (d.Changed && !await d.CanCloseAsync()) return false;
        return true;
    }
}
