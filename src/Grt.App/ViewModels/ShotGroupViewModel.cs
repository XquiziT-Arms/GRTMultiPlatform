// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>Extras ▸ Calculate shot groups' last folder and the list panel's width (GRT's ShotGroupWinMoverH), kept
/// in the session and shared with every load's Shot group tab.</summary>
public sealed class ShotGroupPrefs
{
    public string? Folder { get; set; }
    public double? PanelWidth { get; set; }
    /// <summary>The shoot distance's and the lengths' unit when clicked away from the app's: true yards /
    /// inches, false metres / mm; null follows the app's length unit.</summary>
    public bool? DistanceImperial { get; set; }
    public bool? LengthImperial { get; set; }
}

/// <summary>What a click on the picture does: place a shot of the selected group, set the two reference points, or
/// set the group's point of aim.</summary>
public enum ShotGroupMode { Shots, Reference, PointOfAim }

/// <summary>A shot in the list: its number among the group's points and its text.</summary>
public sealed record ShotGroupPointRow(int Index, string Text);

/// <summary>A row of the stats box: caption, mm (or inches), MOA, MIL.</summary>
public sealed record ShotGroupStatRow(string Caption, string Length, string Moa, string Mil);

/// <summary>GRT's ShotGroupWin: one .shotgroup file, its sheets (GRT's tabs, one shown at
/// a time), the picture and its scale, groups with shots, point of aim, flyers, scoring and notes; statistics from
/// Grt.Core.ShotGroupStats. Every change is undoable. Lengths show in mm and the shoot distance in m, or inches and
/// yards when the length unit is inches; a click on either unit switches it (kept in ShotGroupPrefs); the
/// file stays metric.</summary>
public sealed partial class ShotGroupViewModel : ObservableObject
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public const double Yard = Grt.Engine.Units.Yard;

    /// <summary>GRT's scoring popup: the stored score and its caption.</summary>
    public static readonly IReadOnlyList<string> Scores = ["", "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "10X"];
    public static IReadOnlyList<string> ScoreNames { get; } =
        Scores.Select(s => s switch { "" => Strings.Get("Sg_NoScoring"), "0" => Strings.Get("Sg_Miss"), _ => s }).ToList();

    /// <summary>GRT's "Darken image" popup, 0 % to 90 %.</summary>
    public static readonly IReadOnlyList<string> DarkenSteps = Enumerable.Range(0, 10).Select(i => $"{i * 10}%").ToList();

    readonly IDialogs _dialogs;
    readonly ShotGroupPrefs _prefs;
    readonly Stack<(IReadOnlyList<ShotGroupSheet> Sheets, int Sheet, int Group)> _undo = new();
    bool _refSecond;   // the next reference click sets point 2

    public ShotGroupViewModel(IDialogs dialogs, ShotGroupPrefs prefs, bool imperial)
    {
        (_dialogs, _prefs, _appImperial) = (dialogs, prefs, imperial);
        _sheets = [NewSheet()];
        ReadSheet();
    }

    readonly bool _appImperial;   // the app's length unit is inches

    /// <summary>Lengths (group sizes, the reference distance) in inches, else mm.</summary>
    public bool Imperial => _prefs.LengthImperial ?? _appImperial;

    /// <summary>The shoot distance in yards, else metres.</summary>
    public bool DistanceImperial => _prefs.DistanceImperial ?? _appImperial;

    /// <summary>A click on the shoot distance's unit: yards ↔ metres. Back at the app's unit it follows the app again.</summary>
    [RelayCommand]
    void ChangeDistanceUnit()
    {
        var to = !DistanceImperial;
        _prefs.DistanceImperial = to == _appImperial ? null : to;
        UnitsChanged();
    }

    /// <summary>A click on the reference distance's unit: inches ↔ mm, the statistics and notes with it.</summary>
    [RelayCommand]
    void ChangeLengthUnit()
    {
        var to = !Imperial;
        _prefs.LengthImperial = to == _appImperial ? null : to;
        UnitsChanged();
    }

    /// <summary>Only the display changes: the sheet stays metric and unmodified.</summary>
    void UnitsChanged()
    {
        OnPropertyChanged(nameof(Imperial));
        OnPropertyChanged(nameof(DistanceImperial));
        OnPropertyChanged(nameof(DistanceUnit));
        OnPropertyChanged(nameof(LengthUnit));
        ReadSheet();
    }

    /// <summary>The width the list panel was last dragged to (null: never).</summary>
    public double? PanelWidth { get => _prefs.PanelWidth; set => _prefs.PanelWidth = value; }

    public string DistanceUnit => DistanceImperial ? "yd" : "m";
    public string LengthUnit => Imperial ? "in" : "mm";

    /// <summary>A fresh sheet: 100 m, or 100 yd when imperial (the file stays metric).</summary>
    ShotGroupSheet NewSheet() => new(Strings.Get("Sg_NewSheet"))
        { Groups = [new ShotGroup(NewGroupName(1))], ShootDistanceM = DistanceImperial ? 100 * Yard : 100 };

    static string NewGroupName(int n) => Strings.Format("Sg_GroupName", n);

    // ---- state -----------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SheetNames), nameof(HasSheets))]
    IReadOnlyList<ShotGroupSheet> _sheets;

    [ObservableProperty]
    int _sheetIndex;

    [ObservableProperty]
    int _groupIndex;

    /// <summary>The selected point of the selected group, -1 for none.</summary>
    [ObservableProperty]
    int _pointIndex = -1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hint), nameof(IsShotsMode), nameof(IsReferenceMode), nameof(IsPoaMode))]
    ShotGroupMode _mode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    string? _path;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    bool _modified;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    bool _canUndo;

    public ShotGroupSheet Sheet => Sheets[Math.Clamp(SheetIndex, 0, Sheets.Count - 1)];
    public ShotGroup? Group => GroupIndex >= 0 && GroupIndex < Sheet.Groups.Count ? Sheet.Groups[GroupIndex] : null;
    public ShotPoint? Point => Group is { } g && PointIndex >= 0 && PointIndex < g.Points.Count ? g.Points[PointIndex] : null;
    public ShotGroupStats? Stats => Group is { } g ? ShotGroupStats.Of(Sheet, g) : null;

    /// <summary>The lists' selections: a list that is refilled briefly selects nothing, or re-selects the old item
    /// by name, which must not change the view model's selection.</summary>
    public int SheetSelection { get => SheetIndex; set { if (value >= 0 && !_reading) SheetIndex = value; } }
    public int GroupSelection { get => _hideGroup ? -1 : GroupIndex; set { if (value >= 0 && !_reading) GroupIndex = value; } }
    public int PointSelection { get => PointIndex; set { if (value >= 0 && !_reading) PointIndex = value; } }
    public int NoteSelection { get => NoteIndex; set { if (value >= 0 && !_reading) NoteIndex = value; } }

    bool _hideGroup;

    /// <summary>Selects the active group in a refilled Groups list. The list reselects its old item by name and its
    /// binding then takes the active group as already shown, so the selection is cleared and set again.</summary>
    void ShowGroupSelection()
    {
        _hideGroup = true;
        OnPropertyChanged(nameof(GroupSelection));
        _hideGroup = false;
        OnPropertyChanged(nameof(GroupSelection));
    }

    public IReadOnlyList<string> SheetNames => Sheets.Select(s => s.Title).ToList();
    public bool HasSheets => Sheets.Count > 1;
    public bool HasPicture => Sheet.Picture != null;
    public bool HasPoint => Point != null;

    /// <summary>GRT's SetTitle: " - [file]", " - *[file]" when changed.</summary>
    public string Title => Path is null && !Modified
        ? Strings.Get("Sg_Title")
        : $"{Strings.Get("Sg_Title")} - {(Modified ? "*" : "")}[{FileName}]";

    string FileName => Path is { } p ? System.IO.Path.GetFileName(p) : Sheet.Title + "." + ShotGroupFile.Extension;
    /// <summary>FileName as a save dialog may suggest it (a sheet title can hold characters the OS rejects).</summary>
    string SuggestedFileName => Path is { } p ? System.IO.Path.GetFileName(p) : Services.SafeFileName.Of(Sheet.Title, "Shot group") + "." + ShotGroupFile.Extension;

    public bool IsShotsMode { get => Mode == ShotGroupMode.Shots; set { if (value) SetMode(ShotGroupMode.Shots); } }
    public bool IsReferenceMode { get => Mode == ShotGroupMode.Reference; set { if (value) SetMode(ShotGroupMode.Reference); } }
    public bool IsPoaMode { get => Mode == ShotGroupMode.PointOfAim; set { if (value) SetMode(ShotGroupMode.PointOfAim); } }

    void SetMode(ShotGroupMode m)
    {
        _refSecond = false;
        Mode = m;
    }

    /// <summary>GRT's one-line instruction at the top of the field.</summary>
    public string Hint => !HasPicture ? Strings.Get("Sg_HintPicture") : Mode switch
    {
        ShotGroupMode.Reference => Strings.Get(_refSecond ? "Sg_HintRef2" : "Sg_HintRef1"),
        ShotGroupMode.PointOfAim => Strings.Get("Sg_HintPoa"),
        _ => Strings.Get("Sg_HintShots"),
    };

    // ---- list values -------------------------------------------------------------------------------------------------

    [ObservableProperty]
    string _shootDistanceText = "";

    [ObservableProperty]
    string _refDistanceText = "";

    [ObservableProperty]
    int _darkenIndex;

    [ObservableProperty]
    string _groupName = "";

    [ObservableProperty]
    IReadOnlyList<string> _groupNames = [];

    [ObservableProperty]
    IReadOnlyList<ShotGroupPointRow> _pointRows = [];

    [ObservableProperty]
    IReadOnlyList<string> _noteRows = [];

    [ObservableProperty]
    int _noteIndex = -1;

    [ObservableProperty]
    IReadOnlyList<ShotGroupStatRow> _statRows = [];

    [ObservableProperty]
    string _scoreText = "";

    bool _reading;   // ReadSheet is filling the list values: no edits back

    /// <summary>Fills the list values from the sheet and its selected group.</summary>
    /// <summary>The distance boxes from the sheet (also after an entry that is no distance).</summary>
    void ShowDistances()
    {
        var was = _reading;
        _reading = true;
        try
        {
            var s = Sheet;
            ShootDistanceText = (DistanceImperial ? s.ShootDistanceM / Yard : s.ShootDistanceM).ToString("0.##", Inv);
            var refMm = s.ReferenceOf(Group).DistanceMm;
            RefDistanceText = refMm > 0 ? (Imperial ? refMm / 25.4 : refMm).ToString("0.###", Inv) : "";
        }
        finally { _reading = was; }
    }

    void ReadSheet()
    {
        var was = _reading;
        _reading = true;
        try
        {
            var s = Sheet;
            GroupIndex = Math.Clamp(GroupIndex, s.Groups.Count == 0 ? -1 : 0, s.Groups.Count - 1);
            ShowDistances();
            DarkenIndex = Math.Clamp((int)Math.Round(s.DarkenImageAlpha * 10), 0, 9);
            GroupNames = s.Groups.Select(g => g.Name).ToList();
            var g = Group;
            GroupName = g?.Name ?? "";
            PointRows = g?.Points.Select((p, i) => new ShotGroupPointRow(i, PointText(g, p, i))).ToList() ?? [];
            if (PointIndex >= PointRows.Count) PointIndex = -1;
            NoteRows = g?.Notes.Select((n, i) => $"#{i + 1} {n.Text.Split('\n')[0].Trim()}").ToList() ?? [];
            if (NoteIndex >= NoteRows.Count) NoteIndex = -1;
            var score = g is null ? null : ShotGroupScore.Of(g);
            ScoreText = score is { Any: true } ? Strings.Format("Sg_ScoreText", score.Total, score.Max, score.X) : "-";
            StatRows = Rows(Stats);
            foreach (var name in new[]
                     {
                         nameof(Sheet), nameof(Group), nameof(Point), nameof(Stats), nameof(HasPicture), nameof(HasPoint),
                         nameof(Hint), nameof(Title), nameof(ShowPoa), nameof(ShowSd1), nameof(ShowSd2), nameof(ShowSd3),
                         nameof(ShowEs), nameof(ShowSizeRect), nameof(ShowFlyerTendency), nameof(ShowStatsText),
                         nameof(ShowPointCaption), nameof(PointFlyer), nameof(PointScore), nameof(PointScoreIndex),
                         nameof(SheetSelection), nameof(PointSelection), nameof(NoteSelection),
                     })
                OnPropertyChanged(name);
            ShowGroupSelection();
        }
        finally { _reading = was; }
    }

    /// <summary>The list row of a point: a shot is numbered as its caption on the picture (the point of aim
    /// takes no number, wherever it sits in the list); without a caption, by its place among the shots.</summary>
    static string PointText(ShotGroup g, ShotPoint p, int i) =>
        p.PointOfAim ? Strings.Get("Sg_Poa")
        : $"#{ShotNumber(g, p, i)}{(p.Flyer ? " " + Strings.Get("Sg_FlyerMark") : "")}{(p.Score.Length > 0 ? " [" + p.Score + "]" : "")}";

    static string ShotNumber(ShotGroup g, ShotPoint p, int i) =>
        p.Caption.Length > 0 ? p.Caption : g.Points.Take(i + 1).Count(q => !q.PointOfAim).ToString(Inv);

    /// <summary>The stats box rows (Render_Points_GroupTable): Distance, ES, SD, Minimum, Mean, Width, Height, POA.</summary>
    public IReadOnlyList<ShotGroupStatRow> RowsOf(ShotGroup g) => Rows(ShotGroupStats.Of(Sheet, g));

    IReadOnlyList<ShotGroupStatRow> Rows(ShotGroupStats? st)
    {
        if (st is null) return [];
        var d = Sheet.ShootDistanceM;
        var mm = st.MmPerPixel > 0;
        ShotGroupStatRow Row(string key, double v) =>
            new(Strings.Get(key), Length(v), ShotGroupUnits.MoaText(v, d), ShotGroupUnits.MilText(v, d));
        var rows = new List<ShotGroupStatRow>
        {
            new(Strings.Get("Sg_Distance"), (DistanceImperial ? d / Yard : d).ToString("0.#", Inv) + " " + DistanceUnit, "", ""),
        };
        if (!mm)
        {
            rows.Add(new(Strings.Get("Sg_Es"), st.EsPx.ToString("0.0", Inv) + " px", "", ""));
            rows.Add(new(Strings.Get("Sg_NoReference"), "", "", ""));
            return rows;
        }
        rows.Add(Row("Sg_Es", st.EsMm));
        rows.Add(Row("Sg_Sd", st.SdMm));
        rows.Add(Row("Sg_Minimum", st.MinMm));
        rows.Add(Row("Sg_Mean", st.MeanMm));
        rows.Add(Row("Sg_Width", st.WidthMm));
        rows.Add(Row("Sg_Height", st.HeightMm));
        if (st.PoaHorizontalMm is { } h && st.PoaVerticalMm is { } v)
        {
            rows.Add(Row("Sg_PoaH", h));
            rows.Add(Row("Sg_PoaV", v));
        }
        return rows;
    }

    public string Length(double mm) => Imperial
        ? (mm / 25.4).ToString("0.000", Inv) + " in"
        : mm.ToString("0.00", Inv) + " mm";

    partial void OnSheetIndexChanged(int value)
    {
        _refSecond = false;   // a reference is set on one group
        if (_reading) return;
        GroupIndex = 0;
        PointIndex = -1;
        ReadSheet();
    }

    partial void OnGroupIndexChanged(int value)
    {
        _refSecond = false;   // a reference is set on one group
        if (_reading) return;
        PointIndex = -1;
        ReadSheet();
    }

    partial void OnNoteIndexChanged(int value) => OnPropertyChanged(nameof(NoteSelection));

    partial void OnPointIndexChanged(int value)
    {
        OnPropertyChanged(nameof(PointSelection));
        OnPropertyChanged(nameof(PointScoreIndex));
        OnPropertyChanged(nameof(Point));
        OnPropertyChanged(nameof(HasPoint));
        OnPropertyChanged(nameof(PointFlyer));
        OnPropertyChanged(nameof(PointScore));
    }

    partial void OnShootDistanceTextChanged(string value)
    {
        if (_reading) return;
        if (!FieldViewModel.TryParse(value, out var d) || d <= 0) { ShowDistances(); return; }   // "1,000" or "abc": back to the sheet's
        var m = DistanceImperial ? d * Yard : d;
        if (Math.Abs(m - Sheet.ShootDistanceM) > 1e-9) Edit(s => s with { ShootDistanceM = m }, read: false);
    }

    partial void OnRefDistanceTextChanged(string value)
    {
        if (_reading) return;
        if (!FieldViewModel.TryParse(value, out var d) || d < 0) { ShowDistances(); return; }
        var mm = Imperial ? d * 25.4 : d;
        if (Math.Abs(mm - Sheet.ReferenceOf(Group).DistanceMm) > 1e-9) EditReference(r => r with { DistanceMm = mm }, read: false);
    }

    partial void OnDarkenIndexChanged(int value)
    {
        if (_reading || value < 0) return;
        Edit(s => s with { DarkenImageAlpha = value / 10.0 }, read: false);
    }

    partial void OnGroupNameChanged(string value)
    {
        if (_reading || Group is null || value == Group.Name) return;
        EditGroup(g => g with { Name = value }, read: false);
        var was = _reading;
        _reading = true;
        try { GroupNames = GroupNames.Select((n, i) => i == GroupIndex ? value : n).ToList(); }
        finally { _reading = was; }
        ShowGroupSelection();
    }

    // ---- group options -----------------------------------------------------------------------------------------------

    bool Flag(Func<ShotGroup, bool> f) => Group is { } g && f(g);

    void SetFlag(Func<ShotGroup, ShotGroup> f)
    {
        if (!_reading && Group != null) EditGroup(f);
    }

    public bool ShowPoa { get => Flag(g => g.ShowPoa); set => SetFlag(g => g with { ShowPoa = value }); }
    public bool ShowSd1 { get => Flag(g => g.ShowSd1); set => SetFlag(g => g with { ShowSd1 = value }); }
    public bool ShowSd2 { get => Flag(g => g.ShowSd2); set => SetFlag(g => g with { ShowSd2 = value }); }
    public bool ShowSd3 { get => Flag(g => g.ShowSd3); set => SetFlag(g => g with { ShowSd3 = value }); }
    public bool ShowEs { get => Flag(g => g.ShowEs); set => SetFlag(g => g with { ShowEs = value }); }
    public bool ShowSizeRect { get => Flag(g => g.ShowSizeRect); set => SetFlag(g => g with { ShowSizeRect = value }); }
    public bool ShowFlyerTendency { get => Flag(g => g.ShowFlyerTendency); set => SetFlag(g => g with { ShowFlyerTendency = value }); }
    public bool ShowStatsText { get => Flag(g => g.ShowStatsText); set => SetFlag(g => g with { ShowStatsText = value }); }
    public bool ShowPointCaption { get => Flag(g => g.ShowPointCaption); set => SetFlag(g => g with { ShowPointCaption = value }); }

    /// <summary>"Flyer (exclude from group analysis)" of the selected point.</summary>
    public bool PointFlyer
    {
        get => Point?.Flyer ?? false;
        set
        {
            if (!_reading && Point is { } p && p.Flyer != value) EditPoint(PointIndex, p with { Flyer = value });
        }
    }

    /// <summary>The selected point's scoring ("" = no scoring).</summary>
    public string PointScore
    {
        get => Point?.Score ?? "";
        set
        {
            if (!_reading && Point is { } p && p.Score != (value ?? "")) EditPoint(PointIndex, p with { Score = value ?? "" });
        }
    }

    /// <summary>The selected point's scoring as an index into ScoreNames.</summary>
    public int PointScoreIndex
    {
        get => Point is { } p ? Math.Max(0, Scores.ToList().IndexOf(p.Score)) : -1;
        set { if (value >= 0 && value < Scores.Count) PointScore = Scores[value]; }
    }

    // ---- edits -------------------------------------------------------------------------------------------------------

    /// <summary>Every change goes through here: the old sheets on the undo stack, the file marked changed.</summary>
    void Edit(Func<ShotGroupSheet, ShotGroupSheet> change, bool read = true)
    {
        PushUndo();
        Apply(change, read);
    }

    void Apply(Func<ShotGroupSheet, ShotGroupSheet> change, bool read = true)
    {
        var list = Sheets.ToList();
        list[SheetIndex] = change(Sheet);
        var was = _reading;
        _reading = true;
        try { Sheets = list; }
        finally { _reading = was; }
        Modified = true;
        if (read) ReadSheet();
        else
        {
            StatRows = Rows(Stats);
            OnPropertyChanged(nameof(Sheet));
            OnPropertyChanged(nameof(Group));
            OnPropertyChanged(nameof(Stats));
        }
        if (!_dragging) Edited?.Invoke();
    }

    bool _dragging;   // between BeginDrag and EndDrag: one edit when the drag ends

    /// <summary>After every edit, undo, and whole drag: a load's Shot group tab writes the sheet then.</summary>
    public event Action? Edited;

    /// <summary>Shows <paramref name="sheet"/> as the only sheet (a load's Shot group tab as stored): no undo step,
    /// not a change; the selection stays where it still fits.</summary>
    public void Show(ShotGroupSheet sheet)
    {
        var was = _reading;
        _reading = true;
        try
        {
            Sheets = [sheet];
            SheetIndex = 0;
        }
        finally { _reading = was; }
        _undo.Clear();
        CanUndo = false;
        _dragging = false;   // a new sheet: no drag carries over
        ReadSheet();
    }

    void PushUndo()
    {
        _undo.Push((Sheets, SheetIndex, GroupIndex));
        CanUndo = true;
    }

    void EditGroup(Func<ShotGroup, ShotGroup> change, bool read = true)
    {
        var i = GroupIndex;
        Edit(s => s with { Groups = Replace(s.Groups, i, change(s.Groups[i])) }, read);
    }

    void EditPoint(int index, ShotPoint p) => EditGroup(g => g with { Points = Replace(g.Points, index, p) });

    static IReadOnlyList<T> Replace<T>(IReadOnlyList<T> list, int i, T item)
    {
        var l = list.ToList();
        l[i] = item;
        return l;
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    void Undo()
    {
        if (!_undo.TryPop(out var u)) return;
        var was = _reading;
        _reading = true;
        try
        {
            Sheets = u.Sheets;
            SheetIndex = u.Sheet;
            GroupIndex = u.Group;
        }
        finally { _reading = was; }
        CanUndo = _undo.Count > 0;
        Modified = true;
        ReadSheet();
        Edited?.Invoke();
    }

    /// <summary>The active group's reference changed by f. The first group, and a group sharing the sheet's, change
    /// the shared one; a group with its own keeps it to itself. <paramref name="newPoints"/>: points clicked
    /// (or dragged, MoveReferencePoint), which give a later group its own once the shared scale is complete.</summary>
    void EditReference(Func<ShotReference, ShotReference> f, bool read = true, bool newPoints = false)
    {
        var (i, r) = (GroupIndex, f(Sheet.ReferenceOf(Group)));
        var own = newPoints && Sheet.Reference.IsComplete;
        Edit(s => WithEdited(s, i, r, own), read);
    }

    static ShotGroupSheet WithEdited(ShotGroupSheet s, int i, ShotReference r, bool own = false) =>
        i <= 0 || i >= s.Groups.Count || !own && s.SharesReference(s.Groups[i])
            ? s.WithSharedReference(i, r)
            : s.WithReference(i, r);

    /// <summary>A click on the picture at normalized (x, y), as the mode says.</summary>
    public void Click(double x, double y)
    {
        if (!HasPicture) return;
        switch (Mode)
        {
            case ShotGroupMode.Reference:
                var second = _refSecond;
                EditReference(r => second ? r with { X2 = x, Y2 = y } : r with { X1 = x, Y1 = y, X2 = x, Y2 = y },
                    newPoints: true);
                _refSecond = !second;
                if (second) Mode = ShotGroupMode.Shots;
                OnPropertyChanged(nameof(Hint));
                break;
            case ShotGroupMode.PointOfAim:
                SetPoa(x, y);
                break;
            default:
                AddShot(x, y);
                break;
        }
    }

    /// <summary>A shot of the selected group (a new group when there is none), numbered on.</summary>
    public void AddShot(double x, double y)
    {
        if (Group is null) AddGroup();
        var hits = Group!.Points.Count(p => !p.PointOfAim);
        EditGroup(g => g with { Points = [.. g.Points, new ShotPoint(x, y) { ForeColor = g.Color, Caption = (hits + 1).ToString(Inv) }] });
        PointIndex = Group!.Points.Count - 1;
    }

    /// <summary>The group's point of aim moves here (GRT keeps one per group).</summary>
    public void SetPoa(double x, double y)
    {
        if (Group is null) AddGroup();
        EditGroup(g =>
        {
            var poa = new ShotPoint(x, y) { PointOfAim = true, ForeColor = ShotGroup.PoaColor };
            var i = g.Points.ToList().FindIndex(p => p.PointOfAim);
            return g with { Points = i >= 0 ? Replace(g.Points, i, poa) : [.. g.Points, poa] };
        });
        Mode = ShotGroupMode.Shots;
    }

    /// <summary>Starts a drag of a point, the stats box or a note: one undo step for the whole drag.</summary>
    public void BeginDrag()
    {
        PushUndo();
        _dragging = true;
    }

    /// <summary>A dragged point of the selected group; the undo step was taken by BeginDrag.</summary>
    public void MovePoint(int index, double x, double y) =>
        Apply(s => s with
        {
            Groups = Replace(s.Groups, GroupIndex, Group! with { Points = Replace(Group!.Points, index, Group.Points[index] with { X = x, Y = y }) }),
        }, read: false);

    /// <summary>A dragged end point of the active group's reference distance: <paramref name="which"/> 0 is
    /// the first point, 1 the second; the distance stays, so the scale follows. The undo step was taken by
    /// BeginDrag.</summary>
    public void MoveReferencePoint(int which, double x, double y)
    {
        var i = GroupIndex;
        Apply(s =>
        {
            var r = s.ReferenceOf(i >= 0 && i < s.Groups.Count ? s.Groups[i] : null);
            return WithEdited(s, i, which == 0 ? r with { X1 = x, Y1 = y } : r with { X2 = x, Y2 = y }, s.Reference.IsComplete);
        }, read: false);
    }

    public void MoveStatsBox(double x, double y) =>
        Apply(s => s with { Groups = Replace(s.Groups, GroupIndex, Group! with { StatsTextLeft = x, StatsTextTop = y }) }, read: false);

    /// <summary>The stats text's size factor (the sheet's statisticSize, as in GRT's files): 0.5 to 20.</summary>
    public const double MinStatisticSize = 0.5, MaxStatisticSize = 20;

    /// <summary>A stats box corner dragged: the sheet's stats text size becomes <paramref name="size"/> (0.5 to
    /// 20, so the text scales with the box) and the selected group's box moves to (<paramref name="x"/>,
    /// <paramref name="y"/>). The undo step was taken by BeginDrag.</summary>
    public void ResizeStatsBox(double size, double x, double y) =>
        Apply(s => s with
        {
            StatisticSize = Math.Clamp(size, MinStatisticSize, MaxStatisticSize),
            Groups = Replace(s.Groups, GroupIndex, Group! with { StatsTextLeft = x, StatsTextTop = y }),
        }, read: false);

    public void MoveNote(int index, double x, double y) =>
        Apply(s => s with
        {
            Groups = Replace(s.Groups, GroupIndex, Group! with { Notes = Replace(Group!.Notes, index, Group.Notes[index] with { X = x, Y = y }) }),
        }, read: false);

    /// <summary>The smallest note box, as a share of the picture.</summary>
    public const double MinNoteSize = 0.01;

    /// <summary>A note's corner dragged to (<paramref name="x"/>, <paramref name="y"/>): 0 top-left, 1 top-right,
    /// 2 bottom-right, 3 bottom-left. The opposite corner stays; the undo step was taken by BeginDrag.</summary>
    public void ResizeNote(int index, int corner, double x, double y)
    {
        var n = Group!.Notes[index];
        double left = n.X, top = n.Y, right = n.X + n.W, bottom = n.Y + n.H;
        if (corner is 0 or 3) left = Math.Min(x, right - MinNoteSize); else right = Math.Max(x, left + MinNoteSize);
        if (corner is 0 or 1) top = Math.Min(y, bottom - MinNoteSize); else bottom = Math.Max(y, top + MinNoteSize);
        Apply(s => s with
        {
            Groups = Replace(s.Groups, GroupIndex, Group! with
            {
                Notes = Replace(Group!.Notes, index, n with { X = left, Y = top, W = right - left, H = bottom - top }),
            }),
        }, read: false);
    }

    /// <summary>Ctrl+wheel: the point diameter grows or shrinks by <paramref name="factor"/> (0.5 to 100 mm).</summary>
    public void ScalePointSize(double factor) =>
        Edit(s => s with { PointSize = Math.Clamp(s.PointSize * factor, 0.5, 100) }, read: false);

    /// <summary>Selects a point of any group (a click on it in the picture).</summary>
    public void Select(int group, int point)
    {
        if (group != GroupIndex) GroupIndex = group;
        PointIndex = point;
    }

    /// <summary>A drag ended: the lists catch up.</summary>
    public void EndDrag()
    {
        ReadSheet();
        if (!_dragging) return;
        _dragging = false;
        Edited?.Invoke();
    }

    /// <summary>The shot marker's diameter in mm (the Shot group tab's "Set shot marker size to bullet diameter").</summary>
    public void SetPointSize(double mm) => Edit(s => s with { PointSize = Math.Clamp(mm, 0.5, 100) }, read: false);

    /// <summary>The Shot group tab's Delete: the picture goes with everything that belongs to it (reference, groups,
    /// shots, notes); the title stays.</summary>
    public void ClearPicture()
    {
        Edit(s => NewSheet() with { Title = s.Title, HasFocus = s.HasFocus });
        SetMode(ShotGroupMode.Shots);
        OnPropertyChanged(nameof(Hint));
    }

    [RelayCommand]
    void DeletePoint()
    {
        if (Point is null) return;
        var i = PointIndex;
        EditGroup(g => g with { Points = g.Points.Where((_, k) => k != i).ToList() });
        PointIndex = -1;
    }

    [RelayCommand]
    void ToggleFlyer() => PointFlyer = !PointFlyer;

    /// <summary>GRT's "(+) Group": named on, the default color.</summary>
    [RelayCommand]
    void AddGroup()
    {
        var n = Sheet.Groups.Count + 1;
        while (Sheet.Groups.Any(g => g.Name == NewGroupName(n))) n++;
        var name = NewGroupName(n);
        var r = Sheet.ReferenceOf(Group);
        Edit(s => s with { Groups = [.. s.Groups, new ShotGroup(name) { Reference = r }] });
        GroupIndex = Sheet.Groups.Count - 1;
    }

    [RelayCommand]
    void DeleteGroup()
    {
        if (Group is null) return;
        var i = GroupIndex;
        Edit(s => s with { Groups = s.Groups.Where((_, k) => k != i).ToList() });
        GroupIndex = Math.Min(i, Sheet.Groups.Count - 1);
        ReadSheet();
    }

    [RelayCommand]
    void StartShots() => SetMode(ShotGroupMode.Shots);

    [RelayCommand]
    void StartReference() => SetMode(ShotGroupMode.Reference);

    [RelayCommand]
    void StartPoa() => SetMode(ShotGroupMode.PointOfAim);

    // ---- notes -------------------------------------------------------------------------------------------------------

    /// <summary>GRT's "(+) note": a note box with the ES pragma, edited at once.</summary>
    [RelayCommand]
    async Task AddNoteAsync()
    {
        if (Group is null) return;
        var note = await _dialogs.EditShotNoteAsync(new ShotNote(0.05, 0.75, 0.3, 0.12) { Text = "~~Group.Name~~: ES ~~Group.ES~~" },
            ShotGroupStats.PragmaNames);
        if (note is null) return;
        EditGroup(g => g with { Notes = [.. g.Notes, note] });
        NoteIndex = Group!.Notes.Count - 1;
    }

    [RelayCommand]
    async Task EditNoteAsync()
    {
        if (Group is not { } g || NoteIndex < 0 || NoteIndex >= g.Notes.Count) return;
        var i = NoteIndex;
        var note = await _dialogs.EditShotNoteAsync(g.Notes[i], ShotGroupStats.PragmaNames);
        if (note is null || note == g.Notes[i]) return;
        EditGroup(gr => gr with { Notes = Replace(gr.Notes, i, note) });
        NoteIndex = i;
    }

    /// <summary>Opens the note editor on note <paramref name="index"/> (a double-click on the picture).</summary>
    public Task EditNoteAtAsync(int index)
    {
        NoteIndex = index;
        return EditNoteAsync();
    }

    [RelayCommand]
    void DeleteNote()
    {
        if (Group is not { } g || NoteIndex < 0 || NoteIndex >= g.Notes.Count) return;
        var i = NoteIndex;
        EditGroup(gr => gr with { Notes = gr.Notes.Where((_, k) => k != i).ToList() });
        NoteIndex = -1;
    }

    /// <summary>The note's text with the group's values in.</summary>
    public string NoteText(ShotGroup g, ShotNote n) => ShotGroupStats.Pragmas(n.Text, Sheet, g, ShotGroupStats.Of(Sheet, g), Imperial);

    // ---- picture -----------------------------------------------------------------------------------------------------

    [RelayCommand]
    async Task LoadPictureAsync()
    {
        var path = await _dialogs.OpenPictureAsync(_prefs.Folder);
        if (path is null) return;
        _prefs.Folder = System.IO.Path.GetDirectoryName(path);
        if (ShotGroupImages.Read(path) is not { } pic)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Sg_PictureError", System.IO.Path.GetFileName(path)));
            return;
        }
        SetPicture(pic);
    }

    /// <summary>A new picture: the reference points reset (they belong to the old one's scale).</summary>
    public void SetPicture(ShotGroupPicture pic)
    {
        Edit(s => s with
        {
            Picture = pic, Ref1X = 0, Ref1Y = 0, Ref2X = 0, Ref2Y = 0,
            Groups = s.Groups.Select(g => g with { Reference = g.Reference is { } r ? r with { X1 = 0, Y1 = 0, X2 = 0, Y2 = 0 } : null }).ToList(),
        });
        SetMode(ShotGroupMode.Reference);
        OnPropertyChanged(nameof(Hint));
    }

    /// <summary>GRT's Rotate left / right: the picture, the shots, reference points, stats boxes and notes turn with it.</summary>
    [RelayCommand]
    void RotateLeft() => Rotate(false);

    [RelayCommand]
    void RotateRight() => Rotate(true);

    void Rotate(bool right)
    {
        if (Sheet.Picture is not { } pic || ShotGroupImages.Rotate(pic, right) is not { } turned) return;
        (double, double) T(double x, double y) => right ? (1 - y, x) : (y, 1 - x);
        double sw = (double)pic.Width / pic.Height, sh = (double)pic.Height / pic.Width;
        Edit(s =>
        {
            var (r1x, r1y) = T(s.Ref1X, s.Ref1Y);
            var (r2x, r2y) = T(s.Ref2X, s.Ref2Y);
            return s with
            {
                Picture = turned,
                Ref1X = r1x, Ref1Y = r1y, Ref2X = r2x, Ref2Y = r2y,
                Groups = s.Groups.Select(g =>
                {
                    var (sx, sy) = T(g.StatsTextLeft, g.StatsTextTop);
                    ShotReference? gr = null;
                    if (g.Reference is { } r)
                    {
                        var ((x1, y1), (x2, y2)) = (T(r.X1, r.Y1), T(r.X2, r.Y2));
                        gr = r with { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2 };
                    }
                    return g with
                    {
                        Reference = gr,
                        StatsTextLeft = Math.Clamp(sx, 0, 0.9), StatsTextTop = Math.Clamp(sy, 0, 0.9),
                        Points = g.Points.Select(p => { var (x, y) = T(p.X, p.Y); return p with { X = x, Y = y }; }).ToList(),
                        Notes = g.Notes.Select(n =>
                        {
                            var (cx, cy) = T(n.X + n.W / 2, n.Y + n.H / 2);
                            double w = n.W * sw, h = n.H * sh;
                            return n with { X = cx - w / 2, Y = cy - h / 2, W = w, H = h };
                        }).ToList(),
                    };
                }).ToList(),
            };
        });
    }

    /// <summary>Writes the picture with everything drawn on it; set by the window.</summary>
    public Action<string>? PictureWriter { get; set; }

    [RelayCommand]
    async Task SavePictureAsync()
    {
        if (!HasPicture || PictureWriter is null) return;
        var name = (Path is { } p ? System.IO.Path.GetFileNameWithoutExtension(p) : Services.SafeFileName.Of(Sheet.Title, "Shot group")) + ".png";
        var path = await _dialogs.SaveShotGroupPictureAsync(name);
        if (path is null) return;
        try { PictureWriter(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Sg_WriteError", path, e.Message));
        }
    }

    // ---- file --------------------------------------------------------------------------------------------------------

    [RelayCommand]
    async Task NewAsync()
    {
        if (!await CanCloseAsync()) return;
        Reset([NewSheet()], null);
    }

    [RelayCommand]
    async Task OpenAsync()
    {
        if (!await CanCloseAsync()) return;
        var path = await _dialogs.OpenShotGroupAsync(_prefs.Folder);
        if (path is null) return;
        await OpenFileAsync(path);
    }

    /// <summary>Reads a .shotgroup; a bad file shows GRT's load error and leaves the window as it was.</summary>
    public async Task<bool> OpenFileAsync(string path)
    {
        _prefs.Folder = System.IO.Path.GetDirectoryName(path);
        var r = ShotGroupFile.Load(path);
        if (r.Error != null)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Sg_LoadError", r.Error, System.IO.Path.GetFileName(path)));
            return false;
        }
        Reset(r.Sheets, path);
        return true;
    }

    void Reset(IReadOnlyList<ShotGroupSheet> sheets, string? path)
    {
        _undo.Clear();
        CanUndo = false;
        var was = _reading;
        _reading = true;
        try
        {
            Sheets = sheets;
            SheetIndex = Math.Max(0, sheets.ToList().FindIndex(s => s.HasFocus));
            GroupIndex = 0;
            PointIndex = -1;
            NoteIndex = -1;
        }
        finally { _reading = was; }
        Path = path;
        Modified = false;
        SetMode(ShotGroupMode.Shots);
        ReadSheet();
    }

    [RelayCommand]
    async Task<bool> SaveAsync() => Path is { } p ? await WriteAsync(p) : await SaveAsAsync();

    [RelayCommand]
    async Task<bool> SaveAsAsync()
    {
        var path = await _dialogs.SaveShotGroupAsync(SuggestedFileName, _prefs.Folder);
        if (path is null) return false;
        _prefs.Folder = System.IO.Path.GetDirectoryName(path);
        return await WriteAsync(path);
    }

    async Task<bool> WriteAsync(string path)
    {
        var sheets = Sheets.Select((s, i) => s with { HasFocus = i == SheetIndex }).ToList();
        try { ShotGroupFile.Save(path, sheets); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Sg_WriteError", path, e.Message));
            return false;
        }
        Path = path;
        Modified = false;
        return true;
    }

    /// <summary>GRT's kAlertContentOfFileChanged when the file has unsaved changes: Yes saves, Discard drops them,
    /// Back stays.</summary>
    public async Task<bool> CanCloseAsync()
    {
        if (!Modified) return true;
        return await _dialogs.AskShotGroupChangedAsync(FileName) switch
        {
            SaveChoice.Save => await SaveAsync(),
            SaveChoice.Discard => true,
            _ => false,
        };
    }
}
