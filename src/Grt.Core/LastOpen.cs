// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Text.Json;

namespace Grt.Core;

/// <summary>GRTMultiPlatform's session: the files open when it last closed, in tab order, and which one was on top (GRT
/// keeps the same in its cfg as LastOpen lines); the unit table (GRT's ValueUnits text); the Last opened list; File ▸ Recently used projects (ours: GRT puts projects in Last opened; missing → none, and projects still in Recent move there); the cartridge drawing's View → Dimensioning and Values table and View → Propellant graph (missing → on); View → Mono icons (GRT's ViewMonoIcons, off); the print preview's text size and zoom (GRT's PrinterTextSize /
/// PrinterPreviewZoom; missing → 85 / 10, see Report.PrintPreviewLayout); Extras ▸ Unit converter's units, values and
/// decimals (GRT's UnitConv* prefs; missing → UnitConverterState.Default); Extras ▸ OBT's chronograph distance (m) and
/// "include half-nodes" (missing → empty / on); Extras ▸ Propellant burn rate chart's "Do not show this note again" (GRT's
/// BurnRateChartWinHideNotification; missing → the note shows) and whether it opens as Gordon's table by maker (BurnRateByMaker; missing → the ranked list); Extras ▸ Calculate shot groups' list panel width (GRT's ShotGroupWinMoverH; missing → 330) and last folder (missing →
/// the picker's own start); Extras ▸ Black Powder Calculator's inputs (GRT's SpCalc*
/// prefs; missing → BlackPowderState.Default); the database windows' remembered answers to "use the stored case
/// volume / projectile length?" (GRT's DontAskApplyCaseVolumeFromDatabase / DontAskApplyProjectileLengthFromDatabase;
/// missing → ask); View ▸ Results &amp; diagram ▸ p/l or p/t (GRT's ViewDiagramMode: 0 = pressure over bullet path, 1 = over
/// time; missing → 0); View ▸ Results &amp; diagram ▸ Configure view of the result values: the summary heading and the
/// lists of the result values (GRT's ViewResultsTitleSummaryConfig / ViewResultsValueConfig; missing → GRT's default);
/// Extras ▸ Parametric powder search's settings without the shot list (GRT's FindPropellantViaData* /
/// FindPropellantViaSynthesis* prefs; missing → PowderSearchConfig.Default) and Live diagram (GRT's
/// FindPropellantLiveDia; missing → off); File ▸ Export results-diagram as picture's output, width and height (GRT's
/// ExportDiagramWinImageType / Width / Height; missing → 0, 1400, 650); File ▸ Export simulation results as..'s settings
/// (GRT's ExportResultsWinConfig; missing → ExportResultsConfig.Default) and the drawing image export window's
/// settings (GRT's ExportDrawingWin prefs; missing → ExportDrawingConfig's defaults); the caliber and projectile lists'
/// column widths (GRT's WinListColumnWidths, per table; missing or bad → the window's defaults); the main windows (GRT's LastOpen line per
/// window: rect, tabs, project; missing → one window from Paths/OnTop, which also hold the first
/// window for older builds) and the project dialog's last folder (GRT's LastProjectFolder); View ▸ Text and Toolbar size's factors and
/// View ▸ Colors, Appearance's preset (GRT's ViewGUITextSize / ViewDiagramTextSize / ViewToolbarSize and
/// ColorPresetActive, with its name kept too so a dropped user line can't shift it; missing or bad → 1 and
/// DefaultDark) and the user's own presets (GRT's ColorPreset cfg lines after
/// its two shipped ones; a bad line or color is dropped on load); Edit ▸ Find/Replace's texts and switches (GRT's
/// FindText / ReplaceText / FindRegEx / FindFromCursor / ReplaceAll; missing → empty / off); View ▸ Expert mode (GRT's
/// ViewExpertMode; missing → on) and View ▸ Show Arrangement Selection Window at Startup (GRT's
/// ViewExpertModeFirstChoose; missing → on); View ▸ Show property fields ▸'s panels per mode (GRT's
/// ViewFieldArrangement / ViewFieldArrangementCompact; App's Panels bits, missing → GRT's layouts); View ▸ Change GUI
/// language..'s choice (a GRT language code; missing → English); View ▸ Cartridge Drawing ▸ 3D-effect and Glow/Shadow
/// effect (GRT's ViewDrawingEffect3D / ViewDrawingEffectGlow; missing → off); Help ▸ Check for new version/update..'s
/// automatic check, "Do not show this anymore" and last check in Unix seconds (GRT's AutoCheckUpdate /
/// DontAskAutoCheckUpdate / LastUpdateCheck; missing → off, ask, never); Help ▸ Translate Application..'s source,
/// destination and selected entry (GRT's TranslateSource / TranslateDestination / TranslateItem; missing → English, none,
/// none) and its search window's texts and switches (GRT's EditTranslationSearchFindText / …ReplaceText / …FindRegEx /
/// …CaseSensitive; missing → empty / off); the main window Drawing pane's Cartridge | Chamber tab (GRT's
/// ViewDrawingActive, 0..1; missing → 0, the cartridge); the Results ladder strip's ▤▲/▼ order (ours: GRT keeps it
/// nowhere; missing → ▲, lowest charge first); the main window's pane splits per mode (GRT's ViewFieldArrangement /
/// ViewFieldArrangementCompact; missing or bad → the default widths); the results diagram's trace Hermite filter and
/// rise-time calibration (GRT's DiagramCurvePtcHermite / DiagramCurvePtcTimeCalibration; missing → off); Extras ▸ Ballistic
/// calculator's rifle, scope and conditions (ours, GRT has none; missing → BallisticCalcState.Default) and the boxes clicked
/// to another unit (BallisticUnits, box key → unit symbol; missing → all follow the app's units) and the table columns
/// unticked under Columns (BallisticHiddenColumns; missing → all shown); Extras ▸ Calculate shot groups' distance and
/// length units clicked away from the app's (ShotGroupDistanceImperial / ShotGroupLengthImperial, ours;
/// missing → they follow the app's length unit); Extras ▸ Powder
/// Calibration's load files (ours: Gordon's Specialist window keeps none; missing → none); Extras ▸ BNP1 model (ours: the optional second model; missing → off); View ▸ Inspector / Tool Tips (ours; missing → on); Extras ▸ Edit database… (ours: unlocked by its password, and on; missing → neither); View ▸ Explain the "user verified" boxes (ours; missing → on); the database windows' "Remember my settings" and their
/// filters' unticked groups per window and filter (ours; the filters only while it is ticked, or
/// through GMP's own restart; missing → off and every filter at All); Extras ▸ Powder Calibration's "Remember my settings"
/// and its lock boxes, Fit with ticks and pressure weight (ours; kept only while it is ticked;
/// missing → off and the window's own first settings); the folder the last load was opened from or saved to (ours: where
/// File ▸ Open and Save start when no load is open, for all windows; missing → the Loads folder); the print preview's
/// page margins in points (ours; missing → 56 pt on every side, see Report.PageMargins); the user's own names and Results
/// formulas for the load's barrel round count and tuner setting (UserFields, keyed roundcount / tuner, a tester;
/// missing → the default names, no formula). Kept
/// in GRTMultiPlatform's own folder so GRT's cfg is never touched. Imperial is the old format's unit switch, only read.</summary>
public sealed record LastOpen(IReadOnlyList<string> Paths, int OnTop, string? Units = null,
    IReadOnlyList<string>? Recent = null, bool Imperial = false, bool? Dimensioning = null, bool? ValuesTable = null,
    bool? PropellantGraph = null, bool MonoIcons = false, int? PrintTextSize = null, int? PrintZoom = null,
    UnitConverterState? UnitConverter = null, double? ObtChronoDistance = null, bool? ObtHalfNodes = null,
    bool? BurnRateHideNote = null, string? ShotGroupFolder = null, double? ShotGroupPanelWidth = null,
    BlackPowderState? BlackPowder = null, bool? DbCaseVolume = null, bool? DbProjectileLength = null,
    int? DiagramMode = null, string? ResultsSummary = null, string? ResultsLists = null,
    PowderSearchConfig? PowderSearch = null, bool? PowderSearchLive = null,
    int? ExportDiagramType = null, int? ExportDiagramWidth = null, int? ExportDiagramHeight = null,
    ExportResultsConfig? ExportResults = null,
    IReadOnlyList<WindowSession>? Windows = null, string? ProjectFolder = null,
    double? ViewGuiTextSize = null, double? ViewDiagramTextSize = null, double? ViewToolbarSize = null,
    int? ColorPresetActive = null, IReadOnlyList<string?>? ColorPresetsUser = null,
    string? FindText = null, string? FindReplaceText = null, bool? FindRegEx = null, bool? FindFromCursor = null,
    bool? FindDoReplace = null, bool? ExpertMode = null, bool? ArrangementAtStartup = null,
    int? ExpertPanels = null, int? CompactPanels = null, string? GuiLanguage = null, bool? Effect3D = null,
    bool? Glow = null, string? ColorPresetActiveName = null, bool? UpdateAuto = null, bool? UpdateDontAsk = null,
    long? UpdateLastCheck = null, string? TranslateSource = null, string? TranslateDestination = null,
    string? TranslateItem = null, string? TranslateFindText = null, string? TranslateReplaceText = null,
    bool? TranslateFindRegEx = null, bool? TranslateFindCaseSensitive = null, int? DrawingActive = null,
    bool? LadderDescending = null, ExportDrawingConfig? ExportDrawing = null,
    IReadOnlyDictionary<string, string>? DbColumns = null, PaneSplits? ExpertSplits = null, PaneSplits? CompactSplits = null,
    bool? TraceHermite = null, bool? TraceCalibrate = null, BallisticCalcState? Ballistic = null,
    IReadOnlyList<string>? CalibrationFiles = null, bool? Bnp1Model = null, bool? CompareGrt = null,
    bool? Inspector = null, bool? DbEditOn = null, double? Bnp1HeatLoss = null,
    bool? Bnp1Covolume = null, bool? ModelPerTab = null, IReadOnlyList<string>? RecentProjects = null,
    bool? VerifyNotice = null, bool? BurnRateByMaker = null, bool? DbFiltersRemember = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? DbFilters = null,
    string? UpdateShown = null, IReadOnlyDictionary<string, string>? BallisticUnits = null,
    IReadOnlyList<string>? BallisticHiddenColumns = null, bool? ShotGroupDistanceImperial = null,
    bool? ShotGroupLengthImperial = null, bool? CalibrationRemember = null, CalibrationSettings? Calibration = null,
    string? LoadFolder = null, Report.PageMargins? PrintMargins = null,
    IReadOnlyDictionary<string, UserFieldSetting>? UserFields = null)
{
    public static readonly LastOpen None = new([], 0);

    /// <summary>The windows to restore: Windows, or for an older file (or an empty Windows list) one window from
    /// Paths/OnTop.</summary>
    public IReadOnlyList<WindowSession> WindowList() =>
        Windows is { Count: > 0 } ws ? ws : [new WindowSession(Paths, OnTop)];

    public UnitSet UnitTable() => Units != null ? UnitSet.Parse(Units) : Imperial ? UnitSet.Imperial : UnitSet.Metric;

    /// <summary>session.json in GRTMultiPlatform's user folder (the portable folder in portable mode).</summary>
    public static string DefaultFile() => Path.Combine(UserDb.DefaultFolder(), "session.json");

    /// <summary>None when the file is missing or can't be read: a lost session only means starting empty. A wrongly
    /// typed field (a hand edit, another build) loses only that setting.</summary>
    public static LastOpen Read(string file)
    {
        try
        {
            var read = Parse(BoundedFile.ReadAllText(file));
            if (read == null) return None;
            var paths = read.Paths ?? [];   // a bad Paths opens no loads; the other settings stay
            return read with
            {
                Paths = paths,
                OnTop = read.OnTop >= 0 && read.OnTop < paths.Count ? read.OnTop : 0,
                Recent = read.Recent?.Where(p => !string.IsNullOrWhiteSpace(p)).ToList(),
                RecentProjects = read.RecentProjects?.Where(p => !string.IsNullOrWhiteSpace(p)).ToList(),
                CalibrationFiles = read.CalibrationFiles?.Where(p => !string.IsNullOrWhiteSpace(p)).ToList(),
                Windows = read.Windows?.Where(w => w?.Paths != null)
                    .Select(w => w with { OnTop = w.OnTop >= 0 && w.OnTop < w.Paths.Count ? w.OnTop : 0 }).ToList()
                    is { Count: > 0 } ws ? ws : null,
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // a damaged file is kept as ".bad": the next exit writes a new session.json over it
            if (e is JsonException)
                try { File.Copy(file, file + ".bad", overwrite: true); }
                catch (Exception c) when (c is IOException or UnauthorizedAccessException) { }
            return None;
        }
    }

    /// <summary>The whole file, or when one of its fields can't be read, the file without the fields that fail.</summary>
    static LastOpen? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<LastOpen>(json);
        }
        catch (JsonException)
        {
            if (System.Text.Json.Nodes.JsonNode.Parse(json) is not System.Text.Json.Nodes.JsonObject all) throw;
            var kept = new System.Text.Json.Nodes.JsonObject();
            foreach (var (name, value) in all)
            {
                var one = new System.Text.Json.Nodes.JsonObject { [name] = value?.DeepClone() };
                try { JsonSerializer.Deserialize<LastOpen>(one.ToJsonString()); }
                catch (JsonException) { continue; }
                kept[name] = value?.DeepClone();
            }
            return JsonSerializer.Deserialize<LastOpen>(kept.ToJsonString());
        }
    }

    public static void Write(string file, LastOpen session)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        AtomicFile.WriteAllText(file, JsonSerializer.Serialize(session), new UTF8Encoding(false));
    }
}

/// <summary>One main window of the session: its tabs in order, the one on top, the project it shows (null = none) and
/// its rectangle (null = the default place).</summary>
public sealed record WindowSession(IReadOnlyList<string> Paths, int OnTop, string? Project = null, WindowRect? Rect = null);

/// <summary>Extras ▸ Powder Calibration's settings kept by its "Remember my settings": the values
/// whose lock box is ticked, the Fit with ticks (Gordon's, Kolbe's) and the pressure weight. A missing field keeps the
/// window's own first setting.</summary>
public sealed record CalibrationSettings(IReadOnlyList<string>? Locked = null, bool? FitGordons = null,
    bool? FitKolbe = null, double? PressureWeight = null);

/// <summary>A user's own setup of one of the load's two free fields (barrel round count, tuner setting): the field's name (null:
/// the default), and an optional Results line worked out from it and a Cartridge length: <c>field Op Other</c>, Op "-" or "+",
/// Other a length input as "section/name" (projectile/cbto), named ResultName (null: "field − CBTO" and the like). Only the setup
/// is kept, never a value: the values stay in each load.</summary>
public sealed record UserFieldSetting(string? Name = null, string? ResultName = null, string? Op = null, string? Other = null);
