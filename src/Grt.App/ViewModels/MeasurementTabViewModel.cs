// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Windows.Input;
using System.Xml.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;
using Grt.Engine;
using Grt.Core.Import;

namespace Grt.App.ViewModels;

/// <summary>TrackHead: the "Velocity | Distance | Time" line above a shot's open tracking points, as their columns
/// reuse the table's Value, Pressure and Note columns.</summary>
public enum MeasurementRowKind { Header, Charge, Shot, Stat, Track, Diagram, TrackHead }

public enum MeasurementField { Name, Value, Pressure, Note }

/// <summary>Where an edit goes on: Enter down the column, Tab right, Shift+Tab left.</summary>
public enum MeasurementMove { Down, Right, Left }

/// <summary>A right-click menu item; IsChecked null = not a check item; Children make it a submenu (Command null).
/// Parameter is the row, or for Import ▸ the device (Browse…) or the <see cref="GalleryImport"/> (a gallery file).</summary>
public sealed record MeasurementMenuItem(string Header, ICommand? Command, object? Parameter, bool IsEnabled = true,
    bool? IsChecked = null, IReadOnlyList<MeasurementMenuItem>? Children = null)
{
    /// <summary>A separator line: Avalonia draws a MenuItem whose Header is "-" as one.</summary>
    public static readonly MeasurementMenuItem Separator = new("-", null, null);
}

/// <summary>One line of GRT's Property / Value / pressure / Note table. ChargeIndex and ShotIndex address the charge
/// and shot in the tab (−1 = none), TrackIndex a shot's tracking point; ValueEdit, PressureEdit and NoteEdit (track rows)
/// are the bare numbers an edit box starts with. Menu is a LabRadar series' velocity columns joined by ";", MenuValue the
/// one in use. A Diagram row is the series' tracking diagram (Diagram), drawn across the table.</summary>
public sealed record MeasurementRow(MeasurementRowKind Kind, string Property, string Value, string Pressure, string Note,
    int ChargeIndex = -1, bool IsExpanded = false)
{
    public int ShotIndex { get; init; } = -1;
    public bool IsExcluded { get; init; }
    /// <summary>A charge whose mass is 0: GRT outlines it red.</summary>
    public bool MassMissing { get; init; }
    public string ValueEdit { get; init; } = "";
    public string PressureEdit { get; init; } = "";
    public string NoteEdit { get; init; } = "";
    public int TrackIndex { get; init; } = -1;
    public string Menu { get; init; } = "";
    public string MenuValue { get; init; } = "";
    /// <summary>A shot with tracking points: its ▸ shows them.</summary>
    public bool HasTrack { get; init; }
    /// <summary>The shot's showtrackdiagraminreport (GRT's "Show diagram in report").</summary>
    public bool ShowDiagramInReport { get; init; }
    public TrackDiagramPicture? Diagram { get; init; }
    public IReadOnlyList<string> MenuItems => Menu.Split(';', StringSplitOptions.RemoveEmptyEntries);
    public bool HasMenu => Menu.Length > 0;
    /// <summary>A LabRadar series takes no new shots: their columns come from the device.</summary>
    public bool CanAddShot => IsCharge && !HasMenu;
    public bool HasToggle => IsCharge || HasTrack;
    /// <summary>A charge's shots and summary: the button left of its name cycles Both → Shots only → Summary only.</summary>
    public ChargeContent Content { get; init; }
    public bool ShowsBoth => Content == ChargeContent.Both;
    public bool ShowsShotsOnly => Content == ChargeContent.ShotsOnly;
    public bool ShowsSummaryOnly => Content == ChargeContent.SummaryOnly;
    public bool ShowsNeither => Content == ChargeContent.Neither;
    /// <summary>The content button's tooltip and accessible name: what the charge shows and what a click shows next.</summary>
    public string ContentTip => Strings.Get(Content switch
    {
        ChargeContent.ShotsOnly => "Meas_ContentShots",
        ChargeContent.SummaryOnly => "Meas_ContentSummary",
        ChargeContent.Neither => "Meas_ContentNeither",
        _ => "Meas_ContentBoth",
    });
    /// <summary>The twisty's tooltip and accessible name.</summary>
    public string ToggleTip => Strings.Get(IsExpanded ? "Meas_Collapse" : "Meas_Expand");
    public bool IsHeader => Kind == MeasurementRowKind.Header;
    public bool IsCharge => Kind == MeasurementRowKind.Charge;
    public bool IsShot => Kind == MeasurementRowKind.Shot;
    public bool IsStat => Kind == MeasurementRowKind.Stat;
    public bool IsTrack => Kind == MeasurementRowKind.Track;
    public bool IsDiagram => Kind == MeasurementRowKind.Diagram;
    public bool IsTrackHead => Kind == MeasurementRowKind.TrackHead;
    /// <summary>A track, track heading or diagram row: no cut, copy, paste or delete.</summary>
    public bool IsChargePart => IsTrack || IsTrackHead || IsDiagram;
    public bool IsChargeOrShot => IsCharge || IsShot;
    public bool IsShotOrTrack => IsShot || IsTrack;
    /// <summary>A charge's shot, tracking point or stats row: GRT indents it under the charge's twisty.</summary>
    public bool IsIndented => IsShot || IsTrack || IsTrackHead || IsStat;
    /// <summary>GRT's bands alternate per charge, per shot and per stats row.</summary>
    public bool IsOdd { get; init; }

    /// <summary>Whether the cell takes edits (GRT's "/" mark): charge name, mass and note; shot velocity, pressure and
    /// note; a tracking point's velocity, range and time.</summary>
    public bool IsEditable(MeasurementField field) => field switch
    {
        MeasurementField.Name => IsCharge,
        MeasurementField.Value or MeasurementField.Note => IsChargeOrShot || IsTrack,
        MeasurementField.Pressure => IsShot || IsTrack,
        _ => false,
    };

    public bool NameEditable => IsEditable(MeasurementField.Name);
    public bool ValueEditable => IsEditable(MeasurementField.Value);
    public bool PressureEditable => IsEditable(MeasurementField.Pressure);
    public bool NoteEditable => IsEditable(MeasurementField.Note);
    /// <summary>GRT's blue "..." at the end of a charge's and a shot's note.</summary>
    public bool HasNoteButton => IsChargeOrShot;
    /// <summary>GRT's ruler: a charge's mass, a shot's velocity.</summary>
    public bool HasValueRuler => IsChargeOrShot;
    /// <summary>GRT's ruler on a shot's pressure.</summary>
    public bool HasPressureRuler => IsShot;
}

/// <summary>What a charge row shows under it. Neither comes only from a file saved that way.</summary>
public enum ChargeContent { Both, ShotsOnly, SummaryOnly, Neither }

/// <summary>GRT's Measurement tab: charges, their shots and stats in the document's units. The tab is re-read from the
/// document on every change. Shots shown, summary shown and folded are view state per charge, kept in the file's expanded /
/// sourceoptions ShowSummary / folded.</summary>
public sealed partial class MeasurementTabViewModel : AppendixTabViewModel
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    readonly LoadDocument _doc;
    int _position;
    readonly Func<UnitSet> _units;
    readonly Action<UnitSet>? _setUnits;
    readonly Func<Settings>? _settings;
    readonly Func<bool>? _isOpen;   // false once the load is closed (null: always open)
    readonly IDialogs _dialogs;
    readonly MeasurementClipboard _clipboard;
    MeasurementTab? _tab;
    readonly List<bool> _shots = [];
    readonly List<bool> _summary = [];
    readonly List<bool> _folded = [];
    // shots whose tracking points are shown, in the order they were opened (the last one is the diagram's highlight)
    readonly List<(int Charge, int Shot)> _tracks = [];

    public MeasurementTabViewModel(LoadDocument doc, MeasurementTab tab, Func<UnitSet> units, IDialogs dialogs,
        MeasurementClipboard? clipboard = null, Action<UnitSet>? setUnits = null, Func<Settings>? settings = null,
        Func<bool>? isOpen = null)
        : base(tab, "IconMeasurement", doc)
    {
        _doc = doc;
        _settings = settings;
        _isOpen = isOpen;
        _position = tab.Position;
        _units = units;
        _setUnits = setUnits;
        _dialogs = dialogs;
        _clipboard = clipboard ?? new();
        _tab = tab;
        ResetViewState();
        _charges = Live() is { } live ? ChargeKeys(live) : [];
        Rows = new(_rows);
        Show(Build());
        Redraw();
    }

    readonly RowList _rows = new();

    /// <summary>The table's lines. A refresh changes only the lines that differ (an edited shot, its charge's stats), so
    /// the table keeps the controls of every other line, and an edit box open on one of them.</summary>
    public ReadOnlyObservableCollection<MeasurementRow> Rows { get; }

    /// <summary>A change this tab did not write (an undo, a redo) changed the lines: the view closes an open edit box
    /// unwritten, as the line it was on may now be another.</summary>
    public event Action? RowsChangedOutside;

    // Makes Rows read as rows: the common head and tail stay, the lines between are replaced one by one where they
    // differ, and the extra ones added or removed there. A change of most lines (units, a sort) is one reset.
    void Show(List<MeasurementRow> rows)
    {
        OnPropertyChanged(nameof(AllCollapsed));
        OnPropertyChanged(nameof(ToggleAllTip));
        var old = _rows;
        int head = 0, tail = 0;
        while (head < old.Count && head < rows.Count && old[head].Equals(rows[head])) head++;
        while (tail < old.Count - head && tail < rows.Count - head && old[^(tail + 1)].Equals(rows[^(tail + 1)])) tail++;
        int was = old.Count - head - tail, now = rows.Count - head - tail;
        if (was == 0 && now == 0) return;
        var same = Math.Min(was, now);
        var changed = Math.Abs(was - now);
        for (var i = head; i < head + same; i++)
            if (!old[i].Equals(rows[i])) changed++;
        if (changed > Math.Max(8, rows.Count / 2))
        {
            old.ResetTo(rows);
            return;
        }
        for (var i = head; i < head + same; i++)
            if (!old[i].Equals(rows[i])) old[i] = rows[i];
        for (var i = was; i > now; i--) old.RemoveAt(head + now);
        for (var i = same; i < now; i++) old.Insert(head + i, rows[head + i]);
    }

    /// <summary>The rows behind <see cref="Rows"/>; ResetTo swaps them all with one Reset.</summary>
    sealed class RowList : ObservableCollection<MeasurementRow>
    {
        public void ResetTo(List<MeasurementRow> rows)
        {
            CheckReentrancy();
            Items.Clear();
            foreach (var r in rows) Items.Add(r);
            OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }

    static readonly (ChartMode Mode, string Key)[] Modes =
        [(ChartMode.VP, "Meas_ModeVP"), (ChartMode.VSpreadP, "Meas_ModeVSpreadP"), (ChartMode.V, "Meas_ModeV"), (ChartMode.P, "Meas_ModeP")];

    [ObservableProperty] MeasurementChartPicture? _picture;
    /// <summary>Chart mode and focused charge (−1 none): view state, never saved. As GRT's one ChartFocusIdx, either a
    /// mode button or a charge button is selected: a charge shows that charge's own view.</summary>
    [ObservableProperty] ChartMode _mode = ChartMode.VP;
    [ObservableProperty] int _focus = -1;
    [ObservableProperty] IReadOnlyList<ChartButton> _modeButtons = [];
    [ObservableProperty] IReadOnlyList<ChartButton> _chargeButtons = [];

    [RelayCommand]
    void SetMode(ChartButton? button)
    {
        if (button == null) return;
        Mode = (ChartMode)button.Value;
        Focus = -1;
        Redraw();
    }

    /// <summary>Shows the charge's own view (its shots along the shot number); pressing it again keeps it.</summary>
    [RelayCommand]
    void FocusCharge(ChartButton? button)
    {
        if (button == null) return;
        Focus = button.Value;
        Redraw();
    }

    void Redraw()
    {
        var u = _units();
        var mass = u["charge", Quantity.Mass];
        var charges = _tab?.Charges ?? [];
        if (Focus >= charges.Count) Focus = -1;
        ModeButtons = Modes.Select(m => new ChartButton((int)m.Mode, Strings.Get(m.Key), Focus < 0 && m.Mode == Mode)).ToList();
        ChargeButtons = charges.Select((c, i) => new ChartButton(i, ResultView.ChargeNumber(c.MassKg, mass), i == Focus)).ToList();
        // GRT titles a charge's view "<name> - <note>"
        var title = Focus < 0 ? Title
            : charges[Focus].Note.Length == 0 ? charges[Focus].Name : $"{charges[Focus].Name} - {charges[Focus].Note}";
        Picture = new(title, charges.Select((c, i) => new ChartCharge(i, c.MassKg, c.ShotsInUse)).ToList(), Mode, Focus,
            u.Result(Quantity.Velocity), u.Result(Quantity.Pressure), mass);
    }

    /// <summary>The cell a click just opened an edit box on, by its place in the tab. A rebuild of the rows (the click
    /// took the focus from another box, which committed) discards the box; the view reopens it on the row now at that
    /// place. Cleared when the box is done, and here when a rebuild this tab did not write changes the rows (an undo).</summary>
    public (MeasurementRowKind Kind, int Charge, int Shot, int Track, MeasurementField Field)? PendingOpen { get; set; }

    /// <summary>Whether <see cref="PendingOpen"/> is this row's cell.</summary>
    public bool IsPendingOpen(MeasurementRow row, MeasurementField field) =>
        PendingOpen == (row.Kind, row.ChargeIndex, row.ShotIndex, row.TrackIndex, field);

    /// <summary>A row's place in the tab (kind, charge, shot, tracking point): it outlives the rebuild of the rows.</summary>
    public static (MeasurementRowKind Kind, int Charge, int Shot, int Track) Key(MeasurementRow row) =>
        (row.Kind, row.ChargeIndex, row.ShotIndex, row.TrackIndex);

    /// <summary>GRT's selected line, by its place: a first click on a line with editable cells selects it (blue),
    /// a click on a cell of the selected line opens that cell. Null: none. View state, never saved.</summary>
    [ObservableProperty] (MeasurementRowKind Kind, int Charge, int Shot, int Track)? _selectedRow;

    /// <summary>An edit box is open: GRT draws the selected line gray then, the box itself blue.</summary>
    [ObservableProperty] bool _isEditing;

    /// <summary>Every selected line: <see cref="SelectedRow"/> alone, or the charges or the shots picked with
    /// Ctrl/Cmd+click. Cut, Copy, Delete and Exclude on one of them act on them all. View state, never saved.</summary>
    [ObservableProperty] IReadOnlyList<(MeasurementRowKind Kind, int Charge, int Shot, int Track)> _selection = [];

    bool _extending;

    // A plain selection (a click, Enter / Tab, a rebuild) is that line alone
    partial void OnSelectedRowChanged((MeasurementRowKind Kind, int Charge, int Shot, int Track)? value)
    {
        if (_extending) return;
        Selection = value is { } k ? [k] : [];
        _anchor = value;
    }

    /// <summary>The line is the only one selected: a click on one of its cells opens that cell.</summary>
    public bool IsSelected(MeasurementRow row) => SelectedRow == Key(row) && Selection.Count <= 1;

    /// <summary>The line is one of the selected ones (drawn blue).</summary>
    public bool IsInSelection(MeasurementRow row) => Selection.Contains(Key(row));

    /// <summary>Only this line is selected (null: none).</summary>
    public void SelectOnly((MeasurementRowKind Kind, int Charge, int Shot, int Track)? key)
    {
        SelectedRow = key;
        Selection = key is { } k ? [k] : [];
        _anchor = key;
    }

    /// <summary>Ctrl/Cmd+click: a charge or a shot goes into the selection, or out of it when it was in. The
    /// selection holds one kind: a shot clicked while charges are selected (or the other way round), or any other line,
    /// starts a new selection with it alone.</summary>
    public void ToggleInSelection(MeasurementRow row)
    {
        if (!CanSelect(row)) return;
        var key = Key(row);
        if (!(row.IsCharge || row.IsShot) || Selection.Count == 0 || Selection[0].Kind != row.Kind)
        {
            SelectOnly(key);
            return;
        }
        List<(MeasurementRowKind Kind, int Charge, int Shot, int Track)> now =
            Selection.Contains(key) ? Selection.Where(k => k != key).ToList() : [.. Selection, key];
        _extending = true;
        try
        {
            Selection = now;
            SelectedRow = now.Count == 0 ? null : now.Contains(key) ? key : now[^1];
            _anchor = key;
        }
        finally
        {
            _extending = false;
        }
    }

    // Where a Shift+click range starts: the line last clicked (plain or Ctrl/Cmd)
    (MeasurementRowKind Kind, int Charge, int Shot, int Track)? _anchor;

    /// <summary>Shift+click: selects every charge, or every shot, from the line last clicked to this one, both included,
    /// in table order; that first line stays the start of the next Shift+click. False, changing nothing, when there is
    /// no such line of this row's kind in the table: the click is then a plain one.</summary>
    public bool SelectRange(MeasurementRow row)
    {
        if (!(row.IsCharge || row.IsShot) || !CanSelect(row) || _anchor is not { } anchor || anchor.Kind != row.Kind) return false;
        var lines = Rows.Where(r => r.Kind == row.Kind).Select(Key).ToList();
        int from = lines.IndexOf(anchor), to = lines.IndexOf(Key(row));
        if (from < 0 || to < 0) return false;
        _extending = true;
        try
        {
            Selection = lines.GetRange(Math.Min(from, to), Math.Abs(to - from) + 1);
            SelectedRow = Key(row);
        }
        finally
        {
            _extending = false;
        }
        return true;
    }

    // The lines a menu command acts on: every selected one when the row clicked is one of several selected, in
    // table order; otherwise the row alone.
    List<MeasurementRow> Targets(MeasurementRow row)
    {
        if (Selection.Count < 2 || !Selection.Contains(Key(row))) return [row];
        var picked = Rows.Where(r => Selection.Contains(Key(r))).ToList();
        return picked.Count > 0 ? picked : [row];
    }

    /// <summary>A line with a cell the user can edit (a charge, a shot, a tracking point): the lines a click selects.</summary>
    public bool CanSelect(MeasurementRow row) => Enum.GetValues<MeasurementField>().Any(f => CanEditCell(row, f));

    /// <summary>The cell an edit moves to: Enter the same column's next editable cell below, Tab the next editable
    /// cell to the right (on to the next line's first), Shift+Tab back. Null at the last (first) one: the edit ends there
    /// and its line stays selected.</summary>
    public (MeasurementRowKind Kind, int Charge, int Shot, int Track, MeasurementField Field)? NextCell(
        (MeasurementRowKind Kind, int Charge, int Shot, int Track) from, MeasurementField field, MeasurementMove move)
    {
        var rows = Rows;
        var i = -1;
        for (var k = 0; k < rows.Count && i < 0; k++)
            if (Key(rows[k]) == from) i = k;
        if (i < 0) return null;
        static (MeasurementRowKind, int, int, int, MeasurementField) Cell(MeasurementRow r, MeasurementField f) =>
            (r.Kind, r.ChargeIndex, r.ShotIndex, r.TrackIndex, f);
        if (move == MeasurementMove.Down)
        {
            for (var k = i + 1; k < rows.Count; k++)
                if (CanEditCell(rows[k], field)) return Cell(rows[k], field);
            return null;
        }
        var fields = Enum.GetValues<MeasurementField>();
        var step = move == MeasurementMove.Right ? 1 : -1;
        var f = Array.IndexOf(fields, field) + step;
        for (var k = i; k >= 0 && k < rows.Count; k += step, f = step > 0 ? 0 : fields.Length - 1)
            for (; f >= 0 && f < fields.Length; f += step)
                if (CanEditCell(rows[k], fields[f])) return Cell(rows[k], fields[f]);
        return null;
    }

    bool _writing;

    /// <summary>False while the document is locked or the tab no longer reads as a Measurement tab.</summary>
    public bool CanEdit => !_doc.Locked && _tab != null;

    /// <summary>GRT's chart menu "Export chart data.. (Picture)": asks where, suggesting "&lt;load&gt; - &lt;tab&gt;", and has
    /// <paramref name="write"/> (the view, which draws it) save the picture there; a failure is shown.</summary>
    public Task ExportPictureAsync(Func<string, Task> write) => ExportAsync(n => _dialogs.SavePictureAsync(n), write);

    /// <summary>GRT's chart menu "Export chart data.. (JSON)": as <see cref="ExportPictureAsync"/>, <paramref name="write"/>
    /// saving the chart's data.</summary>
    public Task ExportDataAsync(Func<string, Task> write) => ExportAsync(_dialogs.SaveChartDataAsync, write);

    async Task ExportAsync(Func<string, Task<string?>> ask, Func<string, Task> write)
    {
        if (await ask(Services.SafeFileName.Of($"{_doc.Caption} - {Title}", "Chart")) is not { } path) return;
        try
        {
            await write(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message));
        }
    }

    /// <summary>Re-reads the tab (an edit, undo, redo, units). After a change in the number of charges the view state
    /// starts again from the stored expanded / expandedstats / folded.</summary>
    public void Refresh()
    {
        var live = Live();
        _tab = live is { } e ? LoadAppendix.Parse(e) as MeasurementTab : null;
        if (_tab != null) SetTab(_tab with { Position = _position, Id = Tab.Id });
        if (_tab != null && _tab.Charges.Count != _shots.Count) ResetViewState();
        else if (_tab != null && !_writing) FollowCharges(ChargeKeys(live!));   // an undo/redo of a move or sort
        if (_tab != null && !_writing) FollowFlags();   // an undo/redo of Show Shots / Show Summary / fold
        _flags = _tab?.Charges.Select(c => (c.Expanded, c.ShowStats, c.Folded)).ToList() ?? [];
        _charges = live != null ? ChargeKeys(live) : [];
        OnPropertyChanged(nameof(CanEdit));
        var rows = Build();
        var outside = !_writing && !rows.SequenceEqual(Rows);
        if (outside)
        {
            PendingOpen = null;   // not this tab's own write: no reopening
            SelectOnly(null);   // nor a selection that may now be other lines
        }
        Show(rows);   // only the lines that differ change: the others keep their cells, and an open edit box
        if (outside) RowsChangedOutside?.Invoke();
        Redraw();
    }

    /// <summary>The tab moved (a tab before it closed or came back): edits address it at its new position.</summary>
    public override void Update(AppendixTab tab)
    {
        _position = tab.Position;
        Refresh();
    }

    /// <summary>The title box (Enter or leaving it): a changed title is written as one undo step. Empty is stored
    /// empty and shown as "Measurement".</summary>
    public override void CommitTitle(string text)
    {
        if (text == Title) return;
        Write(t => MeasurementEdit.SetTitle(t, text));
    }

    // The stored charges at the last refresh, as text: an outside change that only reorders them (undo/redo of a
    // move or sort) moves the view state with them.
    List<string> _charges = [];

    static List<string> ChargeKeys(XElement tab) =>
        tab.Elements().Where(c => c.Name.LocalName.Equals("charge", StringComparison.OrdinalIgnoreCase))
            .Select(c => c.ToString(SaveOptions.DisableFormatting)).ToList();

    void FollowCharges(List<string> now)
    {
        if (now.Count != _charges.Count || now.SequenceEqual(_charges)) return;
        var used = new bool[_charges.Count];
        var order = new int[now.Count];   // order[i]: the charge's place before
        for (int i = 0; i < now.Count; i++)
        {
            var j = Enumerable.Range(0, _charges.Count).FirstOrDefault(k => !used[k] && _charges[k] == now[i], -1);
            if (j < 0) return;   // not just a reordering: the view state stays by place
            used[j] = true;
            order[i] = j;
        }
        Permute(_shots, order);
        Permute(_summary, order);
        Permute(_folded, order);
        Permute(_flags, order);
        _tracks.Clear();
        if (Focus >= 0) Focus = Array.IndexOf(order, Focus);
    }

    // the stored Show Shots / Show Summary / folded flags at the last refresh, in the view's charge order
    List<(bool Expanded, bool ShowStats, bool Folded)> _flags = [];

    /// <summary>A charge whose stored flag changed outside this view's own write (an undo or redo) shows it.</summary>
    void FollowFlags()
    {
        if (_flags.Count != _tab!.Charges.Count) return;
        for (int i = 0; i < _flags.Count; i++)
        {
            var c = _tab.Charges[i];
            if (c.Expanded != _flags[i].Expanded) _shots[i] = c.Expanded;
            if (c.ShowStats != _flags[i].ShowStats) _summary[i] = c.ShowStats;
            if (c.Folded != _flags[i].Folded) _folded[i] = c.Folded;
        }
    }

    void ResetViewState()
    {
        _shots.Clear();
        _summary.Clear();
        _folded.Clear();
        _tracks.Clear();
        foreach (var c in _tab!.Charges)
        {
            _shots.Add(c.Expanded);
            _summary.Add(c.ShowStats);
            _folded.Add(c.Folded);
        }
    }

    /// <summary>The ▸/▾ button: a shot with tracking points shows or hides them, any other row of a charge folds or unfolds
    /// the charge.</summary>
    [RelayCommand]
    void Toggle(MeasurementRow? row)
    {
        if (row is { IsShot: true, HasTrack: true })
        {
            if (!_tracks.Remove((row.ChargeIndex, row.ShotIndex))) _tracks.Add((row.ChargeIndex, row.ShotIndex));
            Show(Build());
        }
        else ToggleFold(row);
    }

    // The charge down to its name line, or back to what Show Shots / Show Summary say; kept in the file as they are
    void ToggleFold(MeasurementRow? row)
    {
        if (row is not { ChargeIndex: >= 0 } || row.ChargeIndex >= _folded.Count) return;
        int c = row.ChargeIndex;
        bool fold = !_folded[c];
        if (!Write(t => MeasurementEdit.SetFolded(t, c, fold), () => _folded[c] = fold))
        {
            _folded[c] = fold;
            Show(Build());
        }
    }

    [RelayCommand] void CollapseAll() => SetAllFolded(true);
    [RelayCommand] void ExpandAll() => SetAllFolded(false);

    /// <summary>Every charge is collapsed: the one button next to "Show in report" then expands them all, otherwise it
    /// collapses them all, as each charge's own arrow does.</summary>
    public bool AllCollapsed => _folded.Count > 0 && _folded.All(f => f);
    public string ToggleAllTip => Strings.Get(AllCollapsed ? "Meas_ExpandAll" : "Meas_CollapseAll");
    [RelayCommand] void ToggleAll() => SetAllFolded(!AllCollapsed);

    // Every charge of the tab in one undo step; a locked file only changes the view
    void SetAllFolded(bool fold)
    {
        if (_folded.All(f => f == fold)) return;
        void Apply()
        {
            for (var i = 0; i < _folded.Count; i++) _folded[i] = fold;
        }
        XElement Edit(XElement tab)
        {
            for (int i = 0, n = MeasurementEdit.ChargeCount(tab); i < n; i++) tab = MeasurementEdit.SetFolded(tab, i, fold);
            return tab;
        }
        if (!Write(Edit, Apply))
        {
            Apply();
            Show(Build());
        }
    }

    /// <summary>Shows or hides a charge's shots ("Show Shots"); any row of the charge.</summary>
    [RelayCommand]
    void ToggleShots(MeasurementRow? row)
    {
        if (row is not { ChargeIndex: >= 0 } || row.ChargeIndex >= _shots.Count) return;
        int c = row.ChargeIndex;
        bool show = !_shots[c];
        // kept in the load file as one undo step; a locked file only changes the view
        if (!Write(t => MeasurementEdit.SetExpanded(t, c, show), () => _shots[c] = show))
        {
            _shots[c] = show;
            Show(Build());
        }
    }

    /// <summary>The charge's content button: Both → Shots only → Summary only → Both (Neither → Both), kept in the load
    /// file like Show Shots and Show Summary, as one undo step; any row of the charge.</summary>
    [RelayCommand]
    void CycleContent(MeasurementRow? row)
    {
        if (row is not { ChargeIndex: >= 0 } || row.ChargeIndex >= _shots.Count) return;
        int c = row.ChargeIndex;
        var (shots, summary) = Content(c) switch
        {
            ChargeContent.Both => (true, false),
            ChargeContent.ShotsOnly => (false, true),
            _ => (true, true),
        };
        void Set() { _shots[c] = shots; _summary[c] = summary; }
        if (!Write(t => MeasurementEdit.SetShowStats(MeasurementEdit.SetExpanded(t, c, shots), c, summary), Set))
        {
            Set();
            Show(Build());
        }
    }

    ChargeContent Content(int c) => (_shots[c], _summary[c]) switch
    {
        (true, true) => ChargeContent.Both,
        (true, false) => ChargeContent.ShotsOnly,
        (false, true) => ChargeContent.SummaryOnly,
        _ => ChargeContent.Neither,
    };

    /// <summary>GRT's "Show Tracking Diagram": flips the series' ShowTrackingDiagram source option, one undo step.</summary>
    [RelayCommand]
    void ToggleTrackingDiagram(MeasurementRow? row)
    {
        if (!CanEdit || row is not { ChargeIndex: >= 0 } || !Rows.Contains(row) || row.ChargeIndex >= _tab!.Charges.Count) return;
        int c = row.ChargeIndex;
        var shown = _tab.Charges[c].ShowTrackingDiagram;
        Write(t => MeasurementEdit.SetSourceOption(t, c, "ShowTrackingDiagram", !shown));
    }

    /// <summary>The picker on a LabRadar series: the column its shots, stats and chart use, written as one undo step.
    /// A column the series does not have writes nothing; the column in use leaves the document as it is.</summary>
    public void SetColumn(MeasurementRow row, string column)
    {
        if (!row.IsCharge || !row.MenuItems.Contains(column) || !Rows.Contains(row)) return;
        int c = row.ChargeIndex;
        Write(t => MeasurementEdit.SetMenuValue(t, c, column));
    }

    /// <summary>Whether a click on this cell opens an edit box: charge name, mass and note; shot velocity, pressure
    /// and note; a tracking point's velocity, range and time.</summary>
    public bool CanEditCell(MeasurementRow row, MeasurementField field) => CanEdit && row.IsEditable(field);

    /// <summary>Whether the cell has GRT's ruler: a charge's mass, a shot's velocity and pressure.</summary>
    public bool HasRuler(MeasurementRow row, MeasurementField field) => field switch
    {
        MeasurementField.Value => row.HasValueRuler,
        MeasurementField.Pressure => row.HasPressureRuler,
        _ => false,
    };

    /// <summary>GRT's ruler (CellMouseDown): the cell's unit key ("charge", "velocity", "pressure") to its next unit.
    /// The units are the app's, not the load's: no undo step; the units change refreshes the tab.</summary>
    public void CycleUnit(MeasurementRow row, MeasurementField field)
    {
        if (_setUnits == null || !HasRuler(row, field)) return;
        var u = _units();
        _setUnits(field == MeasurementField.Pressure ? u.CycleResult(Quantity.Pressure)
            : row.IsShot ? u.CycleResult(Quantity.Velocity)
            : u.Cycle("charge", Quantity.Mass));
    }

    /// <summary>GRT's blue "..." on a charge's or shot's note (rdiaMeasurementList_CellTextEdit): the note in a
    /// multi-line editor titled "Edit value: &lt;name&gt;"; OK writes it as one undo step.</summary>
    [RelayCommand]
    async Task EditNote(MeasurementRow? row)
    {
        if (row is not { HasNoteButton: true } || !CanEditCell(row, MeasurementField.Note) || !Rows.Contains(row)) return;
        if (await _dialogs.EditTextAsync(Strings.Format("Meas_EditValue", row.Property), row.Note) is not { } text) return;
        Commit(row, MeasurementField.Note, text);
    }

    /// <summary>The text an edit box starts with: the bare number in the shown unit, or the name / note.</summary>
    public static string EditText(MeasurementRow row, MeasurementField field) => field switch
    {
        MeasurementField.Name => row.Property,
        MeasurementField.Value => row.ValueEdit,
        MeasurementField.Pressure => row.PressureEdit,
        _ => row.IsTrack ? row.NoteEdit : row.Note,
    };

    /// <summary>Writes an edit box's text as one undo step. False, writing nothing, when a number is not a number, is
    /// negative or does not fit; empty is 0. The text that was shown and a row no longer in the table write nothing
    /// (true: the box closes).</summary>
    public bool Commit(MeasurementRow row, MeasurementField field, string text)
    {
        if (!CanEditCell(row, field) || !Rows.Contains(row) || text == EditText(row, field)) return true;
        int c = row.ChargeIndex, s = row.ShotIndex;
        if (row.IsTrack) return CommitTrack(row, field, text);
        if (field == MeasurementField.Name) return Write(t => MeasurementEdit.SetChargeName(t, c, text));
        if (field == MeasurementField.Note)
            return Write(t => row.IsShot ? MeasurementEdit.SetShotNote(t, c, s, text) : MeasurementEdit.SetChargeNote(t, c, text));
        double shown = 0;
        if (text.Trim().Length > 0 && (!FieldViewModel.TryParse(text, out shown) || shown < 0)) return false;
        var u = _units();
        var unit = field == MeasurementField.Pressure ? u.Result(Quantity.Pressure) : row.IsShot ? u.Result(Quantity.Velocity) : u["charge", Quantity.Mass];
        var v = unit.ToBase(shown);
        if (!double.IsFinite(v)) return false;
        // a LabRadar series: the shot's value in the column in use
        var column = row.IsShot && c < (_tab?.Charges.Count ?? 0) ? _tab!.Charges[c].MenuValue : "";
        return Write(t => field == MeasurementField.Pressure ? MeasurementEdit.SetShotPressure(t, c, s, v)
            : row.IsShot && column.Length > 0 ? MeasurementEdit.SetShotColumn(t, c, s, column, v)
            : row.IsShot ? MeasurementEdit.SetShotVelocity(t, c, s, v)
            : MeasurementEdit.SetChargeMass(t, c, v));
    }

    // A tracking point: velocity in the velocity unit, range in the series' distance unit, time in ms.
    bool CommitTrack(MeasurementRow row, MeasurementField field, string text)
    {
        double shown = 0;
        if (text.Trim().Length > 0 && (!FieldViewModel.TryParse(text, out shown) || shown < 0)) return false;
        if (row.ChargeIndex >= (_tab?.Charges.Count ?? 0)) return true;
        var (name, v) = field switch
        {
            MeasurementField.Value => ("velo", _units().Result(Quantity.Velocity).ToBase(shown)),
            MeasurementField.Pressure => ("dist", shown * Range(_tab!.Charges[row.ChargeIndex]).Metres),
            _ => ("time", shown),
        };
        if (!double.IsFinite(v)) return false;
        int c = row.ChargeIndex, s = row.ShotIndex, p = row.TrackIndex;
        return Write(t => MeasurementEdit.SetTrack(t, c, s, p, name, v));
    }

    // GRT's menuunit: the distance unit the series' tracks are shown in
    static (string Symbol, double Metres) Range(Charge c) => TrackDiagramPicture.RangeOf(c.MenuUnit);

    // This tab as stored now, found by its ID (tabs move when one before them closes or comes back), and its position;
    // null once it is gone, so a late write from a removed tab goes nowhere.
    XElement? Live()
    {
        if (LoadAppendix.Find(_doc, Tab.Id) is not { } live) return null;
        _position = live.Position;
        return live.Tab;
    }

    // One edit of the stored tab, one undo step, then the rows from the result. onWritten changes the view state and
    // runs only after the document took the edit, so a failed or throwing edit leaves the view state as it was. The
    // document's DataChanged posts another Refresh, which rebuilds the same rows.
    internal bool Write(Func<XElement, XElement> edit, Action? onWritten = null)
    {
        if (!CanEdit || Live() is not { } tab) return false;
        _writing = true;
        try
        {
            _doc.SetAppendixTab(_position, edit(tab));
            onWritten?.Invoke();
            Refresh();
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;   // the row is not in the document any more
        }
        catch (InvalidOperationException) when (_doc.Locked)
        {
            return false;   // the document was locked after the check
        }
        finally
        {
            _writing = false;
        }
    }

    [RelayCommand]
    void AddCharge()
    {
        if (!CanEdit) return;
        // the load's ladder charges, lowest first, then 0; without a ladder the load's charge
        var masses = ImportMass.Masses(_doc.Snapshot());
        Write(t => MeasurementEdit.AddCharge(t, ImportMass.ForNewCharge(masses, MeasurementEdit.ChargeCount(t))), () =>
        {
            _shots.Add(true);
            _summary.Add(true);
            _folded.Add(false);
        });
    }

    [RelayCommand]
    void AddShot(MeasurementRow? row)
    {
        if (!CanEdit || row is not { CanAddShot: true } || !Rows.Contains(row) || row.ChargeIndex >= _shots.Count) return;
        int c = row.ChargeIndex;
        // the charge unfolds and shows its shots, and the file keeps that
        Write(t => Opened(MeasurementEdit.AddShot(t, c), c), () => Opened(c));
    }

    // Charge c after it was given a shot: unfolded, with its shots shown
    static XElement Opened(XElement tab, int c) => MeasurementEdit.SetFolded(MeasurementEdit.SetExpanded(tab, c, true), c, false);

    void Opened(int c)
    {
        _shots[c] = true;
        _folded[c] = false;
    }

    // A pasted charge is unfolded and shows its shots and summary, and is stored that way: a charge copied from a file that had
    // them off would otherwise show them now and come back hidden after a save and reopen, or an undo.
    static XElement Shown(XElement charge)
    {
        var copy = new XElement(charge);
        copy.SetAttributeValue("expanded", "true");
        copy.SetAttributeValue("folded", null);
        MeasurementEdit.RemoveSourceOption(copy, "ShowSummary");
        return copy;
    }

    /// <summary>A shot row deletes the shot; a charge or stats row the charge, asking first when it has shots. On one of
    /// several selected lines all of them go, in one undo step, asked once.</summary>
    [RelayCommand]
    async Task Delete(MeasurementRow? row)
    {
        if (!CanEdit || row is not { ChargeIndex: >= 0, IsChargePart: false } || !Rows.Contains(row)) return;
        var rows = Targets(row);
        if (row.IsShot)
        {
            Write(t => DeleteRows(t, rows), () => AfterRemoving(rows));
            return;
        }
        var charges = rows.Select(r => _tab!.Charges[r.ChargeIndex]).ToList();
        var shots = charges.Sum(c => c.Shots.Count);
        var question = charges.Count == 1 ? Strings.Format("Meas_DeleteCharge", charges[0].Name, shots)
            : Strings.Format("Meas_DeleteCharges", charges.Count, shots);
        if (shots > 0 && !await _dialogs.ConfirmAsync(question, Strings.Get("Meas_Delete")))
            return;
        if (!CanEdit || !rows.All(Rows.Contains)) return;   // the document changed while the question was open
        Write(t => DeleteRows(t, rows), () => AfterRemoving(rows));
    }

    // The lines' shots or charges out of the tab, last first so the places of the others hold
    static XElement DeleteRows(XElement tab, IEnumerable<MeasurementRow> rows)
    {
        foreach (var r in rows.OrderByDescending(r => r.ChargeIndex).ThenByDescending(r => r.ShotIndex))
            tab = r.IsShot ? MeasurementEdit.DeleteShot(tab, r.ChargeIndex, r.ShotIndex) : MeasurementEdit.DeleteCharge(tab, r.ChargeIndex);
        return tab;
    }

    // The view state after the lines went: a removed charge takes its Show flags along; several lines leave no
    // selection behind (their places now hold other lines)
    void AfterRemoving(List<MeasurementRow> rows)
    {
        if (!rows[0].IsShot)
        {
            Focus = -1;
            foreach (var c in rows.Select(r => r.ChargeIndex).Distinct().OrderDescending())
            {
                _shots.RemoveAt(c);
                _summary.RemoveAt(c);
                _folded.RemoveAt(c);
            }
        }
        _tracks.Clear();
        if (rows.Count > 1) SelectOnly(null);
    }

    static List<XElement> Elements(XElement tab, IEnumerable<MeasurementRow> rows) =>
        rows.Select(r => r.IsShot ? MeasurementEdit.ShotElement(tab, r.ChargeIndex, r.ShotIndex)
            : MeasurementEdit.ChargeElement(tab, r.ChargeIndex)).ToList();

    /// <summary>Stores a copy of the row's shot, or of its charge (charge and stats rows); on one of several selected
    /// lines, of them all. Writes nothing.</summary>
    [RelayCommand]
    void Copy(MeasurementRow? row)
    {
        if (row is not { ChargeIndex: >= 0, IsChargePart: false } || !Rows.Contains(row) || Live() is not { } tab) return;
        try
        {
            _clipboard.Items = Elements(tab, Targets(row));
        }
        catch (ArgumentOutOfRangeException)
        {
            // the row is not in the document any more
        }
    }

    /// <summary>Copy and Delete in one undo step. A charge with shots is not asked about: Undo brings it back.</summary>
    [RelayCommand]
    void Cut(MeasurementRow? row)
    {
        if (!CanEdit || row is not { ChargeIndex: >= 0, IsChargePart: false } || !Rows.Contains(row)) return;
        var rows = Targets(row);
        if (!row.IsShot && rows.Any(r => r.ChargeIndex >= _shots.Count)) return;
        List<XElement> cut = [];
        Write(t =>
        {
            cut = Elements(t, rows);
            return DeleteRows(t, rows);
        }, () =>
        {
            _clipboard.Items = cut;
            AfterRemoving(rows);
        });
    }

    /// <summary>A stored charge goes after the row's charge; a stored shot after the row's shot, or after the last shot
    /// of the row's charge (charge and stats rows). The pasted charge, or the charge given a shot, shows its shots. On
    /// empty space or the header row, or in an empty tab, stored charges go after the last charge.</summary>
    [RelayCommand]
    void Paste(MeasurementRow? row)
    {
        if (!CanEdit || _clipboard.Items is not { Count: > 0 } items) return;
        var n = items.Count;
        // no charge under the pointer (an empty tab, empty space, the header): stored charges go at the end; a shot
        // has no charge to go in
        var end = _tab!.Charges.Count == 0 || row is null or { IsHeader: true };
        if (row != null && !Rows.Contains(row) && _tab.Charges.Count > 0) return;
        if (!end && (row is not { ChargeIndex: >= 0, IsChargePart: false } || row.ChargeIndex >= _shots.Count)) return;
        int c = end ? _tab.Charges.Count - 1 : row!.ChargeIndex;
        if (_clipboard.IsCharge)
            Write(t => InsertCharges(t, c, items), () =>
            {
                Focus = -1;
                _shots.InsertRange(c + 1, Enumerable.Repeat(true, n));
                _summary.InsertRange(c + 1, Enumerable.Repeat(true, n));
                _folded.InsertRange(c + 1, Enumerable.Repeat(false, n));
                _tracks.Clear();
            });
        else if (_clipboard.IsShot && !end && row != null)
            Write(t => Opened(InsertShots(t, c, row.IsShot ? row.ShotIndex : -1, items), c), () =>
            {
                Opened(c);
                _tracks.Clear();
            });
    }

    // The stored charges with the same charge mass as charge c: the ones "merge" takes
    List<(XElement Element, Charge Charge)> Mergeable(int c)
    {
        if (!_clipboard.IsCharge || _clipboard.Items is not { } items || c >= (_tab?.Charges.Count ?? 0)) return [];
        var mass = _tab!.Charges[c].MassKg;
        return items.Select(e => (Element: e, Charge: (LoadAppendix.Parse(new XElement("Measurement", new XElement(e))) as MeasurementTab)?.Charges[0]))
            .Where(x => x.Charge != null && MeasurementEdit.SameChargeMass(mass, x.Charge.MassKg))
            .Select(x => (x.Element, x.Charge!)).ToList();
    }

    // A LabRadar series shows one velocity column: a shot that has a velocity must still have one there, or it would
    // drop out of the summary unseen
    static bool KeepsVelocities(Charge into, IEnumerable<Charge> from) =>
        from.All(f => f.Shots.All(s => f.Velocity(s) == null || into.Velocity(s) != null));

    /// <summary>On a charge row: the shots of the stored charges with that row's charge mass go into the charge, after
    /// its own, in one undo step. Stored charges of another mass are not pasted.</summary>
    [RelayCommand]
    void PasteMerge(MeasurementRow? row)
    {
        if (!CanEdit || row is not { IsCharge: true } || !Rows.Contains(row) || row.ChargeIndex >= _shots.Count) return;
        int c = row.ChargeIndex;
        var from = Mergeable(c);
        if (from.Count == 0 || !KeepsVelocities(_tab!.Charges[c], from.Select(x => x.Charge))) return;
        Write(t => Opened(MeasurementEdit.AppendShots(t, c, from.Select(x => x.Element)), c), () =>
        {
            Opened(c);
            _tracks.Clear();
        });
    }

    // Whether these selected lines are charges that can become one
    bool CanMerge(List<MeasurementRow> rows)
    {
        if (rows.Count < 2 || !rows.All(r => r.IsCharge && r.ChargeIndex < (_tab?.Charges.Count ?? 0))) return false;
        var charges = rows.Select(r => _tab!.Charges[r.ChargeIndex]).ToList();
        return charges.Skip(1).All(x => MeasurementEdit.SameChargeMass(charges[0].MassKg, x.MassKg))
            && KeepsVelocities(charges[0], charges.Skip(1));
    }

    /// <summary>On one of several selected charges of the same charge mass: the first in the table takes the others'
    /// shots and the others go, in one undo step.</summary>
    [RelayCommand]
    void Merge(MeasurementRow? row)
    {
        if (!CanEdit || row is not { IsCharge: true } || !Rows.Contains(row)) return;
        var rows = Targets(row);
        if (!CanMerge(rows) || rows.Any(r => r.ChargeIndex >= _shots.Count)) return;
        var positions = rows.Select(r => r.ChargeIndex).Order().ToList();
        var first = positions[0];
        Write(t => Opened(MeasurementEdit.MergeCharges(t, positions), first), () =>
        {
            Focus = -1;
            foreach (var c in positions.Skip(1).Reverse())
            {
                _shots.RemoveAt(c);
                _summary.RemoveAt(c);
                _folded.RemoveAt(c);
            }
            Opened(first);
            _tracks.Clear();
            SelectOnly(null);
        });
    }

    // The stored charges, in their order, after charge `after` (−1: before the first, or into an empty tab)
    static XElement InsertCharges(XElement tab, int after, IEnumerable<XElement> charges)
    {
        foreach (var charge in charges) tab = MeasurementEdit.InsertCharge(tab, after++, Shown(charge));
        return tab;
    }

    // The stored shots, in their order, after shot `after` of charge c (−1: after its last)
    static XElement InsertShots(XElement tab, int c, int after, IEnumerable<XElement> shots)
    {
        foreach (var shot in shots)
        {
            tab = MeasurementEdit.InsertShot(tab, c, after, shot);
            if (after != -1) after++;
        }
        return tab;
    }

    [RelayCommand] void MoveUp(MeasurementRow? row) => Move(row, -1);
    [RelayCommand] void MoveDown(MeasurementRow? row) => Move(row, 1);

    void Move(MeasurementRow? row, int delta)
    {
        if (!CanEdit || row is not { ChargeIndex: >= 0 } || !Rows.Contains(row)) return;
        int from = row.ChargeIndex, to = from + delta;
        if (from >= _shots.Count || to < 0 || to >= _shots.Count) return;
        Write(t => MeasurementEdit.MoveCharge(t, from, delta), () =>
        {
            Focus = -1;
            (_shots[from], _shots[to]) = (_shots[to], _shots[from]);
            (_summary[from], _summary[to]) = (_summary[to], _summary[from]);
            (_folded[from], _folded[to]) = (_folded[to], _folded[from]);
            _tracks.Clear();
        });
    }

    [RelayCommand] void SortAscending() => Sort(true);
    [RelayCommand] void SortDescending() => Sort(false);

    void Sort(bool ascending)
    {
        // The order comes from the masses in the document, the ones MeasurementEdit.SortCharges sorts
        if (!CanEdit || Live() is not { } live) return;
        var masses = (LoadAppendix.Parse(live) as MeasurementTab)?.Charges.Select(c => c.MassKg).ToList() ?? [];
        var order = MeasurementEdit.SortOrder(masses, ascending);
        Write(t => MeasurementEdit.SortCharges(t, ascending), () =>
        {
            Focus = -1;
            Permute(_shots, order);
            Permute(_summary, order);
            Permute(_folded, order);
            _tracks.Clear();
        });
    }

    // A tab whose charge count differs from the view state is rebuilt by Refresh, so there is nothing to keep then.
    static void Permute<T>(List<T> flags, int[] order)
    {
        if (order.Length != flags.Count) return;
        var permuted = order.Select(i => flags[i]).ToList();
        flags.Clear();
        flags.AddRange(permuted);
    }

    [RelayCommand]
    void ToggleExcluded(MeasurementRow? row)
    {
        if (!CanEdit || row is not { IsShot: true } || !Rows.Contains(row)) return;
        // on one of several selected shots they all follow the one clicked
        var excluded = !row.IsExcluded;
        Write(t =>
        {
            foreach (var r in Targets(row)) t = MeasurementEdit.SetShotExcluded(t, r.ChargeIndex, r.ShotIndex, excluded);
            return t;
        });
    }

    /// <summary>GRT's "Show diagram in report" on a shot with tracking points: flips showtrackdiagraminreport, one undo step.</summary>
    [RelayCommand]
    void ToggleDiagramInReport(MeasurementRow? row)
    {
        if (!CanEdit || row is not { IsShot: true, HasTrack: true } || !Rows.Contains(row)) return;
        Write(t => MeasurementEdit.SetShotDiagramInReport(t, row.ChargeIndex, row.ShotIndex, !row.ShowDiagramInReport));
    }

    /// <summary>Shows or hides a charge's stats rows ("Show Summary"), kept in the load file like Show Shots.</summary>
    [RelayCommand]
    void ToggleSummary(MeasurementRow? row)
    {
        if (row is not { ChargeIndex: >= 0 } || row.ChargeIndex >= _summary.Count) return;
        int c = row.ChargeIndex;
        bool show = !_summary[c];
        if (!Write(t => MeasurementEdit.SetShowStats(t, c, show), () => _summary[c] = show))
        {
            _summary[c] = show;
            Show(Build());
        }
    }

    /// <summary>GRT's right-click menu for a row. Empty space (null) and the header row get sorting and Paste (charges). Import ▸ (adds into this tab) and Chrono vs Sim.. come last on every menu.</summary>
    public IReadOnlyList<MeasurementMenuItem> MenuFor(MeasurementRow? row)
    {
        List<MeasurementMenuItem> sort =
        [
            new(Strings.Get("Meas_SortAsc"), SortAscendingCommand, row, CanEdit),
            new(Strings.Get("Meas_SortDesc"), SortDescendingCommand, row, CanEdit),
        ];
        if (_tab is { Charges.Count: 0 } || _tab != null && row is null or { IsHeader: true })
            return [.. sort, new(Strings.Get("Meas_Paste"), PasteCommand, row, CanEdit && _clipboard.IsCharge), .. Tail()];
        if (_tab == null || row is not { ChargeIndex: >= 0 } || row.ChargeIndex >= _shots.Count) return [.. sort, .. Tail()];
        var c = row.ChargeIndex;
        var charge = _tab.Charges[c];
        var name = charge.Name;
        // Show shots / Show summary moved to the charge's content button; GMP Web's chips still use them
        List<MeasurementMenuItem> menu = [];
        // GRT offers it on a series with tracks
        if (charge.HasTrack)
            menu.Add(new(Strings.Format("Meas_ShowTrackingDiagram", name), ToggleTrackingDiagramCommand, row, CanEdit, charge.ShowTrackingDiagram));
        if (row.IsChargePart) return [.. menu, .. Tail()];
        if (row.IsShot)
        {
            menu.Add(new(Strings.Get("Meas_Exclude"), ToggleExcludedCommand, row, CanEdit, row.IsExcluded));
            // GRT offers it only on a shot with tracking points, between separators
            if (row.HasTrack)
                menu.AddRange([MeasurementMenuItem.Separator,
                    new(Strings.Get("Meas_ShowDiagramInReport"), ToggleDiagramInReportCommand, row, CanEdit, row.ShowDiagramInReport),
                    MeasurementMenuItem.Separator]);
        }
        else
        {
            // one charge moves at a time: not on one of several selected
            var one = Targets(row).Count == 1;
            menu.Add(new(Strings.Get("Meas_MoveUp"), MoveUpCommand, row, CanEdit && one && c > 0));
            menu.Add(new(Strings.Get("Meas_MoveDown"), MoveDownCommand, row, CanEdit && one && c < _tab.Charges.Count - 1));
            menu.AddRange(sort);
        }
        menu.Add(new(Strings.Get("Meas_Cut"), CutCommand, row, CanEdit));
        menu.Add(new(Strings.Get("Meas_Copy"), CopyCommand, row));
        menu.Add(new(Strings.Get("Meas_Paste"), PasteCommand, row, CanEdit && _clipboard.Item != null));
        if (row.IsCharge)
        {
            // Offered only where the stored charges have this charge's mass; Merge charges on several selected ones
            var from = Mergeable(c);
            if (from.Count > 0)
                menu.Add(new(Strings.Format("Meas_PasteMerge", name), PasteMergeCommand, row,
                    CanEdit && KeepsVelocities(charge, from.Select(x => x.Charge))));
            var picked = Targets(row);
            if (picked.Count > 1) menu.Add(new(Strings.Get("Meas_Merge"), MergeCommand, row, CanEdit && CanMerge(picked)));
        }
        menu.Add(new(Strings.Get("Meas_Delete"), DeleteCommand, row, CanEdit));
        menu.AddRange(Tail());
        return menu;
    }

    MeasurementMenuItem[] Tail() =>
    [
        ImportMenu(),
        new(Strings.Get("Meas_ChronoVsSim"), ChronoVsSimCommand, null,
            _settings != null && _tab != null && Grt.Core.ChronoVsSim.Usable(_tab.Charges)),
    ];

    /// <summary>The device imports in the "+" tab menu's order and wording; null is a separator.</summary>
    internal static readonly (string Key, ImportDevice Device)?[] ImportItems =
    [
        ("Tab_AddCaldwell", ImportDevice.Caldwell), ("Tab_AddLabradarFile", ImportDevice.LabradarFile),
        ("Tab_AddLabradarFolder", ImportDevice.LabradarFolder), ("Tab_AddMagnetoSpeed", ImportDevice.MagnetoSpeed),
        ("Tab_AddProChrono", ImportDevice.ProChrono), ("Import_GarminXero", ImportDevice.GarminXero),
        ("Import_FxConnect", ImportDevice.FxConnect), ("Import_Athlon", ImportDevice.Athlon),
        ("Import_ShotMarker", ImportDevice.ShotMarker), null,
        ("Tab_AddGRTrace", ImportDevice.GRTrace), ("Tab_AddPressureTrace", ImportDevice.PressureTrace),
    ];

    /// <summary>GRT's row-menu Import ▸: the "+" tab menu's device imports, adding
    /// below the charges already in this tab. Each device that reads files has Browse… and Open a file from the gallery ▸
    /// (the load's gallery files it reads; off when there are none), as on the "+" menu; LabRadar Folder is one item.</summary>
    MeasurementMenuItem ImportMenu()
    {
        var on = CanEdit;
        var gallery = DocumentViewModel.GalleryFiles(_doc);
        MeasurementMenuItem Device((string Key, ImportDevice Device)? item)
        {
            if (item is not var (key, device)) return MeasurementMenuItem.Separator;
            if (device == ImportDevice.LabradarFolder) return new(Strings.Get(key), ImportCommand, device, on);
            var files = DocumentViewModel.GalleryImportFiles(device, gallery);
            return new(Strings.Get(key), null, null, on, Children:
            [
                new(Strings.Get("Results_TraceBrowse"), ImportCommand, device, on),
                new(Strings.Get("Import_FromGallery"), null, null, on && files.Count > 0,
                    Children: [.. files.Select(f => new MeasurementMenuItem(f.Name, ImportFromGalleryCommand, new GalleryImport(device, f), on))]),
            ]);
        }
        return new(Strings.Get("Meas_Import"), null, null, on, Children: [.. ImportItems.Select(Device)]);
    }

    [RelayCommand] Task Import(ImportDevice device) => ImportAsync(device);

    [RelayCommand] Task ImportFromGallery(GalleryImport? pick) => pick == null ? Task.CompletedTask : ImportAsync(pick.Device, pick.Item);

    /// <summary>Measurement ▸ Chrono vs Sim..: the measured charges against the load run
    /// at each one, in a window of its own.</summary>
    [RelayCommand]
    void ChronoVsSim()
    {
        if (_settings == null || _tab == null || !Grt.Core.ChronoVsSim.Usable(_tab.Charges)) return;
        var name = _doc.Path is { } path ? System.IO.Path.GetFileName(path) : _doc.Caption + ".grtload";
        _dialogs.ShowChronoVsSim(new(_doc.Snapshot(), _settings(), _tab.Charges, _units, name, SaveChronoVsSim));
    }

    // Chrono vs Sim.. ▸ Save to Pictures/Files: each save in a new tab "Chrono vs Sim"; not into a load closed since
    // (its window stays open)
    bool SaveChronoVsSim(byte[] png) =>
        _isOpen?.Invoke() != false
        && Services.GalleryImages.Picture(Strings.Get("ChronoVsSim_Title") + ".jpg", png) is { } item
        && GalleryEdit.AddPicturesTab(_doc, Strings.Get("ChronoVsSim_TabTitle"), item);

    /// <summary>Adds an import to this tab (GRT's row-menu Import ▸): <see cref="ReadImportAsync"/>, then every charge
    /// appended in one edit, so one Undo takes the import back. The problems are listed in one message afterwards.</summary>
    internal async Task ImportAsync(ImportDevice device, GalleryItem? fromGallery = null)
    {
        if (!CanEdit) return;
        if (device == ImportDevice.ShotMarker)
        {
            // each string a Measurement tab and a Shot group tab of its own, as the "+" menu adds them
            var (_, smProblems) = await Services.ShotMarkerTabs.ImportAsync(_dialogs, _doc, fromGallery);
            if (smProblems.Count > 0) await _dialogs.ShowErrorAsync(string.Join("\n", smProblems));
            return;
        }
        if (await ReadImportAsync(_dialogs, _doc, device, fromGallery) is not var (charges, problems)) return;
        // the load may have been locked, or the tab closed, while a dialog was open
        if (!CanEdit) return;
        if (charges.Count > 0)
            Write(t => MeasurementEdit.AppendCharges(t, charges), () =>
            {
                foreach (var _ in charges)
                {
                    _shots.Add(true);
                    _summary.Add(true);
                    _folded.Add(false);
                }
            });
        if (problems.Count > 0) await _dialogs.ShowErrorAsync(string.Join("\n", problems));
    }

    /// <summary>The dialogs and reading behind every import (the tab's Import ▸ and the "+" menu's device items): asks
    /// for the files (LabRadar Folder: a folder, then its reports; ProChrono: then the units), reads them in order and
    /// gives Caldwell, MagnetoSpeed, ProChrono, Garmin Xero, FX Chronograph and Athlon series the ladder masses (the index restarts for each
    /// file). PressureTrace II files are one series each and the index goes on across them, as GRT's output shows. GRTrace groups carry their own powder charge and get no ladder mass. Garmin Xero: when a file labels its speeds FPS, asks once whether they are really m/s  and
    /// reads those files again if so. Files with nothing importable, a velocity unit that cannot be read or that cannot be read at all are problems; the others still read. Null when a dialog is canceled.</summary>
    /// <paramref name="fromGallery"/>: that file of the load's gallery instead of the file dialog.
    internal static async Task<(List<XElement> Charges, List<string> Problems)?> ReadImportAsync(IDialogs dialogs, LoadDocument doc, ImportDevice device,
        GalleryItem? fromGallery = null)
    {
        var problems = new List<string>();
        IReadOnlyList<string> files;
        if (fromGallery != null) files = [fromGallery.Name];
        else if (device == ImportDevice.LabradarFolder)
        {
            if (await dialogs.OpenFolderAsync(Strings.Get("Import_LabradarFolderTitle")) is not { } folder) return null;
            try
            {
                files = LabradarImport.FindReports(folder);
                if (files.Count == 0) problems.Add(Strings.Format("Import_NothingFound", folder));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                files = [];
                problems.Add(Strings.Format("Import_Failed", folder, e.Message));
            }
        }
        else if ((files = await dialogs.OpenImportFilesAsync(Strings.Get($"Import_{device}"), device switch
                 {
                     ImportDevice.GarminXero or ImportDevice.Athlon => ImportFileKind.Excel,
                     ImportDevice.PressureTrace => ImportFileKind.PressureTrace,
                     ImportDevice.GRTrace => ImportFileKind.GRTrace,
                     _ => ImportFileKind.Csv,
                 })).Count == 0) return null;

        var metric = false;
        if (device == ImportDevice.ProChrono)
        {
            if (await dialogs.AskImportUnitsAsync() is not { } m) return null;
            metric = m;
        }

        (string Name, ImportResult? Result, string? Error) Read(string file, bool ms) =>
            fromGallery != null ? ReadOne(fromGallery.Name, () => MeasurementImport.ReadData(device, fromGallery.Name, fromGallery.Data, metric, ms))
            : ReadOne(Path.GetFileName(file), () => MeasurementImport.ReadFile(device, file, metric, ms));
        var results = files.Select(f => Read(f, false)).ToList();
        if (device == ImportDevice.GarminXero && results.Any(r => r.Result?.LabelledFps == true))
        {
            if (await dialogs.AskGarminUnitsAsync() is not { } ms) return null;
            for (var i = 0; ms && i < results.Count; i++)
                if (results[i].Result?.LabelledFps == true) results[i] = Read(files[i], true);
        }

        var masses = ImportMass.Masses(doc.Snapshot());
        var charges = new List<XElement>();
        foreach (var (name, result, error) in results)
        {
            if (result == null)
            {
                problems.Add(Strings.Format("Import_Failed", name, error ?? ""));
                continue;
            }
            var read = result.Charges;
            if (result.UnknownUnit is { } unit) problems.Add(Strings.Format("Import_UnknownUnit", name, unit));
            else if (read.Count == 0) problems.Add(Strings.Format("Import_NothingFound", name));
            if (device is not (ImportDevice.LabradarFile or ImportDevice.LabradarFolder or ImportDevice.PressureTrace or ImportDevice.GRTrace)) ImportMass.Apply(read, masses);
            charges.AddRange(read);
        }
        if (device == ImportDevice.PressureTrace) ImportMass.Apply(charges, masses);
        return (charges, problems);
    }

    // One file, or the message of why it cannot be read.
    static (string Name, ImportResult? Result, string? Error) ReadOne(string name, Func<ImportResult> read)
    {
        try
        {
            return (name, read(), null);
        }
        // a damaged workbook, or a number in the file that won't parse; Core's message is not translated
        catch (Exception e) when (e is InvalidDataException or FormatException or OverflowException)
        {
            return (name, null, Strings.Get("Import_Damaged"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return (name, null, e.Message);
        }
    }

    List<MeasurementRow> Build()
    {
        var rows = new List<MeasurementRow> { new(MeasurementRowKind.Header, Strings.Get("Appendix_Results"), "", "", "") };
        if (_tab == null) return rows;
        var u = _units();
        var vel = u.Result(Quantity.Velocity);
        var pres = u.Result(Quantity.Pressure);
        var mass = u["charge", Quantity.Mass];
        for (var i = 0; i < _tab.Charges.Count; i++)
        {
            var c = _tab.Charges[i];
            rows.Add(new(MeasurementRowKind.Charge, c.Name, ResultView.Charge(c.MassKg, mass), "", c.Note, i, !_folded[i])
            {
                IsOdd = i % 2 == 1, MassMissing = c.MassKg <= 0, ValueEdit = ResultView.ChargeNumber(c.MassKg, mass),
                Menu = string.Join(";", c.Menu), MenuValue = c.MenuValue, Content = Content(i),
            });
            if (_folded[i]) continue;   // the name line alone
            // Show Shots and Show Summary are independent: hidden shots keep the summary
            var shots = _shots[i];
            var range = Range(c);
            for (var n = 0; shots && n < c.Shots.Count; n++)
            {
                var s = c.Shots[n];
                var v = c.Velocity(s);   // a LabRadar series: the column in use; blank when the shot has none
                var tracks = s.Track.Count > 0 && _tracks.Contains((i, n));
                rows.Add(new(MeasurementRowKind.Shot, s.Name.Length > 0 ? s.Name : Strings.Format("Appendix_Shot", n + 1),
                    v is { } x ? One(vel, x) : "", Whole(pres, s.PressureBar), s.Note, i, tracks)
                {
                    ShotIndex = n, IsOdd = n % 2 == 1, IsExcluded = s.Excluded, HasTrack = s.Track.Count > 0, ShowDiagramInReport = s.ShowTrackDiagramInReport,
                    ValueEdit = v is { } y ? OneNumber(vel, y) : "", PressureEdit = WholeNumber(pres, s.PressureBar),
                });
                if (!tracks) continue;
                // the tracking points' columns are velocity, distance and time, not the table's Value, Pressure, Note
                rows.Add(new(MeasurementRowKind.TrackHead, "", Strings.Get("Report_Velocity"), Strings.Get("Sg_Distance"),
                    Strings.Get("Chart_ByTime"), i) { ShotIndex = n });
                for (var p = 0; p < s.Track.Count; p++)
                {
                    var t = s.Track[p];
                    var dist = (t.DistM / range.Metres).ToString("0.00", Inv);
                    var time = t.TimeMs.ToString("0.0000", Inv);
                    rows.Add(new(MeasurementRowKind.Track, Strings.Format("Appendix_Track", p + 1), One(vel, t.VelocityMs),
                        dist + " " + range.Symbol, time + " ms", i)
                    {
                        ShotIndex = n, TrackIndex = p, IsOdd = p % 2 == 1,
                        ValueEdit = OneNumber(vel, t.VelocityMs), PressureEdit = dist, NoteEdit = time,
                    });
                }
            }
            // GRT's "trackdia" row: after the shots, before the summary
            if (shots && c.HasTrack && c.ShowTrackingDiagram)
            {
                var open = _tracks.LastOrDefault(t => t.Charge == i && t.Shot < c.Shots.Count && c.Shots[t.Shot].Track.Count > 0, (Charge: -1, Shot: -1));
                rows.Add(new(MeasurementRowKind.Diagram, "", "", "", "", i) { Diagram = TrackDiagramPicture.Of(c, open.Shot, vel) });
            }
            if (!_summary[i] || ChargeStats.For(c, i > 0 ? _tab.Charges[i - 1] : null) is not { } st) continue;
            // GRT shows "-" for the pressure stats when no shot has a pressure; delta always has a value
            var noPressure = c.Shots.Where(s => !s.Excluded).All(s => !(s.PressureBar > 0));
            var stat = 0;
            MeasurementRow Stat(string key, double? v, double? p, bool signed = false) => new(MeasurementRowKind.Stat, Strings.Get(key),
                v is { } x ? One(vel, x, signed) : "-", p is { } y && (signed || !noPressure) ? One(pres, y, signed) : "-", "", i)
                { IsOdd = stat++ % 2 == 1 };
            rows.Add(Stat("Appendix_Avg", st.Velocity.Avg, st.Pressure.Avg));
            rows.Add(Stat("Appendix_Sd", st.Velocity.Sd, st.Pressure.Sd));
            rows.Add(Stat("Appendix_Es", st.Velocity.Es, st.Pressure.Es));
            rows.Add(Stat("Appendix_Min", st.Velocity.Min, st.Pressure.Min));
            rows.Add(Stat("Appendix_Max", st.Velocity.Max, st.Pressure.Max));
            rows.Add(Stat("Appendix_Delta", st.Velocity.Delta, st.Pressure.Delta, signed: true));
        }
        return rows;
    }

    static double Rounded(UnitDef unit, double baseValue)
    {
        var v = Math.Round(unit.FromBase(baseValue), 1);
        return v == 0 ? 0 : v;   // no "-0.0"
    }

    /// <summary>One decimal, as GRT shows velocities and stats; signed adds "+" to positive values.</summary>
    internal static string One(UnitDef unit, double baseValue, bool signed = false)
    {
        var v = Rounded(unit, baseValue);
        return (signed && v > 0 ? "+" : "") + v.ToString("0.0", Inv) + " " + unit.Label;
    }

    static string OneNumber(UnitDef unit, double baseValue) => Rounded(unit, baseValue).ToString("0.0", Inv);

    /// <summary>The unit's own decimals, as GRT shows a shot's pressure ("0 psi").</summary>
    internal static string Whole(UnitDef unit, double baseValue) => WholeNumber(unit, baseValue) + " " + unit.Label;

    static string WholeNumber(UnitDef unit, double baseValue) => unit.FromBase(baseValue).ToString("F" + unit.Decimals, Inv);
}
