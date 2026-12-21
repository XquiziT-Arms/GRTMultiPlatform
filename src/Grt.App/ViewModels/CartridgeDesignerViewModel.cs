// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Fields;
using Grt.App.Services;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>What Save writes to: the open load's caliber, a database entry, or a
/// .caliber file.</summary>
public enum CaliberDesignMode { Tab, Db, File }

/// <summary>A row of the designer's value list: a group title or a value. Values are shown in the display units and
/// stored as GRT stores them (mm, bar, J, mm², grain H2O, °).</summary>
public sealed partial class CaliberRowViewModel : ObservableObject
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    readonly CartridgeDesignerViewModel? _owner;

    CaliberRowViewModel(string label, CaliberField? field, CartridgeDesignerViewModel? owner)
    {
        _label = _baseLabel = label;
        Field = field;
        _owner = owner;
    }

    public static CaliberRowViewModel Group(string id) => new(Strings.Get("Cd_G_" + id), null, null);

    public static CaliberRowViewModel Value(CaliberField field, CartridgeDesignerViewModel owner) =>
        new(field.Tab == CaliberTab.General ? Strings.Get("Cd_F_" + field.Column) : field.Symbol, field, owner);

    readonly string _baseLabel;

    /// <summary>The row's label; a shot shell's row adds GRT's CIP letter (mInfo), so it follows the Type.</summary>
    [ObservableProperty] string _label;
    public CaliberField? Field { get; }
    public bool IsGroup => Field == null;
    /// <summary>GRT's importantValue: the name is emphasised; shot shells have their own list, so it follows the Type.</summary>
    [ObservableProperty] bool _important;

    [ObservableProperty] string _unit = "";

    /// <summary>Every row with a unit but an angle has GRT's ruler, which cycles that field's own unit
    /// (its column is its ValueUnits key, as GRT's per-key defaults c_L0, L1, Pmax, V, …); text rows have none.</summary>
    public bool HasRuler => Field is { } f && QuantityOf(f.Kind) != null;

    [RelayCommand]
    void ChangeUnit()
    {
        if (Field is { } f && _owner is { } o) o.CycleUnit(f);
    }

    /// <summary>The Datasheet URL and Description/Note can be long, so their rows open a larger text window.</summary>
    public bool HasEditor => Field?.Column is "cippdf" or "descr";

    [RelayCommand]
    async Task EditText()
    {
        if (Field is not { } f || _owner is not { } o) return;
        if (await o.AskText(Label, _text, f.Column == "descr") is { } text) Text = text;
    }
    /// <summary>The selected row, shown as a bar as in GRT's list.</summary>
    [ObservableProperty] bool _isSelected;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasIssue))] string? _issue;
    /// <summary>The issue's operands, e.g. "(L2 > L3)", shown in the message bar.</summary>
    public string Detail { get; private set; } = "";
    public bool HasIssue => Issue != null;

    string _text = "";

    /// <summary>The value as shown; setting it stores the value (converted to GRT's unit when it is a number of a
    /// quantity). Typing what is already shown changes nothing; a text that is no number is kept as typed and marked.</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (Field is not { } f || _owner is not { } o || value == _text) return;
            o.Store(f, value);
        }
    }

    internal void Show(CaliberDesign design, UnitSet units, CaliberIssue? issue)
    {
        if (Field is not { } f) return;
        var raw = design.Get(f.Column);
        var (unit, text) = Format(f, raw, units);
        Unit = unit;
        // GRT's mInfo, shot shells only: the CIP letter, and on M the piezo-hole note
        bool shell = ChamberDrawing.IsShotShell(c => GrtLoad.Val(design.Get(c)));
        Label = !shell ? _baseLabel
            : f.CipLetter is { } cip ? $"{_baseLabel} (CIP: '{cip}')"
            : f.Column == "M" ? $"{_baseLabel} ({Strings.Get("Cd_PiezoHole")})"
            : _baseLabel;
        Important = f.IsImportant(shell);
        SetProperty(ref _text, text, nameof(Text));
        Detail = issue?.Detail ?? "";
        Issue = issue == null ? null : Strings.Get("Cd_" + issue.Problem);
    }

    /// <summary>The quantity of a value kind; null for angles, numbers, text and dates.</summary>
    internal static Quantity? QuantityOf(CaliberValueKind kind) => kind switch
    {
        CaliberValueKind.Length => Quantity.Length,
        CaliberValueKind.Pressure => Quantity.Pressure,
        CaliberValueKind.Energy => Quantity.Energy,
        CaliberValueKind.Area => Quantity.Area,
        CaliberValueKind.Volume => Quantity.Volume,
        _ => null,
    };

    /// <summary>The display unit of a field (its own key's unit, which its ruler cycles), and GRT's unit it is
    /// stored in; null for angles, numbers, text.</summary>
    internal static (UnitDef Shown, UnitDef Stored)? Units(CaliberField f, UnitSet units) => QuantityOf(f.Kind) switch
    {
        Quantity.Length => (units[f.Column, Quantity.Length], UnitCatalog.Millimetre),
        Quantity.Pressure => (units[f.Column, Quantity.Pressure], UnitCatalog.Bar),
        Quantity.Energy => (units[f.Column, Quantity.Energy], UnitCatalog.Joule),
        Quantity.Area => (units[f.Column, Quantity.Area], UnitCatalog.SquareMillimetre),
        Quantity.Volume => (units[f.Column, Quantity.Volume], UnitCatalog.GrainH2O),
        _ => null,
    };

    /// <summary>The decimals a value shows in: the unit's own, but inches four ("4 decimal places on
    /// Imperial measurements"; in² and in³ already show four, psi and ft-lb stay whole numbers as bar and J).</summary>
    internal static int Decimals(UnitDef unit) => unit == UnitCatalog.Inch ? 4 : unit.Decimals;

    internal static (string Unit, string Text) Format(CaliberField f, string raw, UnitSet units)
    {
        var u = Units(f, units);
        var unit = u is var (s, _) ? FileUnits.Pretty(s.Symbol) : f.Kind == CaliberValueKind.Angle ? "°" : "";   // mm², gr H₂O
        if (f.Kind is CaliberValueKind.Text or CaliberValueKind.Date or CaliberValueKind.Number || raw.Trim().Length == 0
            || !FieldViewModel.TryParse(raw, out var v))
            return (unit, raw);
        if (u is var (shown, stored)) return (unit, shown.FromBase(stored.ToBase(v)).ToString("F" + Decimals(shown), Inv));
        return ($"° ({UnitConverter.ToDms(v, 2)})", v.ToString("F2", Inv));   // an angle: GRT adds d°m's" in brackets
    }
}

/// <summary>GRT's Cartridge Designer (CaliberDesignWin): the caliber's values in three
/// tabs, checked as they are typed, beside a live drawing of the cartridge. Save writes to where the caliber came
/// from (<see cref="Mode"/>); New and Open work on .caliber files. Saving a built-in caliber adds a user entry
/// ("… Copy1" when the name is unchanged), as the Caliber Database's Copy does; only with Edit database on
/// (<see cref="ForGordons"/>) is it changed in place.</summary>
public sealed partial class CartridgeDesignerViewModel : ObservableObject
{
    readonly IDialogs _dialogs;
    readonly Func<UnitSet> _units;
    readonly Action<UnitSet>? _setUnits;
    /// <summary>Units picked with a row's ruler where the app's units can't be set from here (no setter, e.g. opened
    /// from the gun editor's caliber picker): kept for this window, over the app's.</summary>
    readonly Dictionary<string, UnitDef> _picked = new(StringComparer.OrdinalIgnoreCase);
    readonly UserDb? _user;
    readonly ReloadingDb? _db;
    DocumentViewModel? _tab;
    UserEntry? _userEntry;   // DB mode: the user entry edited; null for a built-in one
    string? _path;           // File mode: the .caliber, null until saved
    long? _gordonsId;        // DB mode with Edit database on: the row of Gordon's side Save writes to
    DbEditMode? _edit;

    public CartridgeDesignerViewModel(CaliberDesign design, IDialogs dialogs, Func<UnitSet> units, UserDb? user, ReloadingDb? db,
        Action<UnitSet>? setUnits = null)
    {
        _dialogs = dialogs;
        _units = units;
        _setUnits = setUnits;
        _user = user;
        _db = db;
        _design = design;
        Mode = CaliberDesignMode.File;
        Attach();
    }

    /// <summary>The load's caliber (Extras ▸ Cartridge Designer on a tab); a load without one opens a new caliber.</summary>
    public static CartridgeDesignerViewModel ForLoad(DocumentViewModel tab, IDialogs dialogs, Func<UnitSet> units, UserDb? user, ReloadingDb? db,
        Action<UnitSet>? setUnits = null)
    {
        if (CaliberDesign.FromLoad(tab.Document) is not { } design) return New(dialogs, units, user, db, setUnits);
        var vm = new CartridgeDesignerViewModel(design, dialogs, units, user, db, setUnits) { _tab = tab };
        vm.SetMode(CaliberDesignMode.Tab);
        return vm;
    }

    /// <summary>A Caliber Database row (its "Edit in Cartridge-Designer.."): a user entry, or a built-in one.</summary>
    public static CartridgeDesignerViewModel ForDb(DbItem item, ReloadingDb db, UserDb user, IDialogs dialogs, Func<UnitSet> units,
        Action<UnitSet>? setUnits = null)
    {
        var entry = item.User ?? db.Entry("caliber", item.Id);
        var vm = new CartridgeDesignerViewModel(new CaliberDesign(entry), dialogs, units, user, db, setUnits) { _userEntry = item.User };
        vm.SetMode(CaliberDesignMode.Db);
        return vm;
    }

    /// <summary>With Edit database on, one of Gordon's calibers opened from the first tab is saved back to
    /// Gordon's side under its own name: no user entry, no Copy1. "Undo last change on Gordon's side" takes it back.</summary>
    public static CartridgeDesignerViewModel ForGordons(DbItem item, ReloadingDb db, UserDb user, IDialogs dialogs, Func<UnitSet> units,
        DbEditMode edit, Action<UnitSet>? setUnits = null)
    {
        var vm = new CartridgeDesignerViewModel(new CaliberDesign(db.Entry("caliber", item.Id)), dialogs, units, user, db, setUnits)
        {
            _gordonsId = item.Id,
            _edit = edit,
        };
        vm.SetMode(CaliberDesignMode.Db);
        return vm;
    }

    /// <summary>The Caliber Database's New: a new caliber saved as a user entry.</summary>
    public static CartridgeDesignerViewModel ForNewDb(ReloadingDb db, UserDb user, IDialogs dialogs, Func<UnitSet> units,
        Action<UnitSet>? setUnits = null)
    {
        var vm = New(dialogs, units, user, db, setUnits);
        vm.SetMode(CaliberDesignMode.Db);
        return vm;
    }

    /// <summary>GRT's CaliberNew: "Noname", saved to a .caliber file.</summary>
    public static CartridgeDesignerViewModel New(IDialogs dialogs, Func<UnitSet> units, UserDb? user, ReloadingDb? db,
        Action<UnitSet>? setUnits = null) =>
        new(CaliberDesign.New(), dialogs, units, user, db, setUnits);

    [ObservableProperty] CaliberDesign _design;
    [ObservableProperty] CaliberDesignMode _mode;
    [ObservableProperty] IReadOnlyList<CaliberRowViewModel> _generalRows = [];
    [ObservableProperty] IReadOnlyList<CaliberRowViewModel> _cartridgeRows = [];
    [ObservableProperty] IReadOnlyList<CaliberRowViewModel> _chamberRows = [];
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Message), nameof(SelectedColumn))] CaliberRowViewModel? _selectedRow;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Drawing), nameof(CanPickDrawing))] int _tabIndex;

    partial void OnSelectedRowChanged(CaliberRowViewModel? oldValue, CaliberRowViewModel? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue != null) newValue.IsSelected = true;
    }
    /// <summary>The drawing picker: 0 the cartridge, 1 the chamber, 2 (the default) GRT's cartridge + chamber CAD
    /// sheet. It counts on the General tab only; the Cartridge and Chamber tabs show their own
    /// drawing, and the pick comes back on General.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Drawing))] int _drawingIndex = 2;

    public DrawingKind Drawing => (TabIndex is 1 or 2 ? TabIndex - 1 : DrawingIndex) switch
    {
        0 => DrawingKind.Cartridge, 1 => DrawingKind.Chamber, _ => DrawingKind.CartridgeChamber,
    };

    public bool CanPickDrawing => TabIndex == 0;

    internal Task<string?> AskText(string title, string text, bool lines) => _dialogs.EditTextAsync(title, text, lines);

    /// <summary>GRT's onOpenSwitchToChamber: opened from the Caliber Database's chamber view,
    /// the designer starts on the Chamber tab, so with the chamber drawing.</summary>
    public void OpenOnChamber() => TabIndex = 2;

    /// <summary>The selected row's column: its dimension is framed in the drawing.</summary>
    public string? SelectedColumn => SelectedRow?.Field?.Column;

    /// <summary>A clicked dimension (GRT's mSelectEntryList): its row's tab and the row; null when no row has it.</summary>
    public CaliberRowViewModel? SelectColumn(string column)
    {
        var tabs = new[] { GeneralRows, CartridgeRows, ChamberRows };
        for (int i = 0; i < tabs.Length; i++)
            if (tabs[i].FirstOrDefault(r => r.Field?.Column == column) is { } row)
            {
                TabIndex = i;
                return SelectedRow = row;
            }
        return null;
    }

    /// <summary>The display units (for the rows and the drawing's dimensions): the app's, with any unit picked here.</summary>
    public UnitSet Units
    {
        get
        {
            var u = _units();
            foreach (var (key, unit) in _picked) u = u.With(key, unit);
            return u;
        }
    }

    /// <summary>A row's ruler: that field's unit goes to the next of its quantity (mm → in, bar → psi, …), as a
    /// ruler in the main window does; the app's unit for that key changes, so it is the same in every window.</summary>
    internal void CycleUnit(CaliberField f)
    {
        if (CaliberRowViewModel.QuantityOf(f.Kind) is not { } q) return;
        CommitPendingEdit?.Invoke();
        var next = UnitCatalog.Next(Units[f.Column, q]);
        if (_setUnits != null)
        {
            _picked.Remove(f.Column);
            _setUnits(_units().With(f.Column, next));
        }
        else _picked[f.Column] = next;
        RefreshUnits();
    }

    /// <summary>The design's load (its caliberfile section) for the drawing.</summary>
    public LoadDocument Document => Design.Document;

    public bool Changed => Design.Changed;

    /// <summary>GRT's status line: "Edit caliber (load path)", "Edit caliber (Database): name", or the file.</summary>
    public string Status => Mode switch
    {
        CaliberDesignMode.Tab => Strings.Format("Cd_StatusTab", _tab!.Document.Path ?? _tab.Document.Caption),
        CaliberDesignMode.Db => Strings.Format(_gordonsId != null ? "Cd_StatusGordons" : "Cd_StatusDb", Design.Get("cipname")),
        _ => _path ?? Design.Get("cipname"),
    };

    public string Title => Strings.Get("Cd_Title") + " - " + Status + (Changed ? "*" : "");

    /// <summary>GRT's lbl_info: what Save writes to.</summary>
    public string Info => Strings.Get(_gordonsId != null ? "Cd_InfoGordons" : "Cd_Info" + Mode);

    /// <summary>The selected row's check message (GRT shows it when hovering a marked row).</summary>
    public string Message => SelectedRow is { Issue: { } issue } r
        ? $"{r.Label}: {issue}" + (r.Detail.Length > 0 ? " " + r.Detail : "")
        : "";

    void SetMode(CaliberDesignMode mode)
    {
        Mode = mode;
        OnPropertyChanged(nameof(Info));
        OnHeaderChanged();
    }

    void OnHeaderChanged()
    {
        OnPropertyChanged(nameof(Changed));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Title));
    }

    partial void OnDesignChanging(CaliberDesign value) => Design.Document.ValueChanged -= OnValueChanged;

    partial void OnDesignChanged(CaliberDesign value)
    {
        Attach();
        OnPropertyChanged(nameof(Document));
    }

    void Attach()
    {
        Design.Document.ValueChanged += OnValueChanged;
        List<CaliberRowViewModel> Rows(CaliberTab tab)
        {
            var rows = new List<CaliberRowViewModel>();
            string? group = null;
            foreach (var f in CaliberFields.Of(tab))
            {
                if (f.Group != group) rows.Add(CaliberRowViewModel.Group(group = f.Group));
                rows.Add(CaliberRowViewModel.Value(f, this));
            }
            return rows;
        }
        GeneralRows = Rows(CaliberTab.General);
        CartridgeRows = Rows(CaliberTab.Cartridge);
        ChamberRows = Rows(CaliberTab.Chamber);
        SelectedRow = null;
        Refresh();
    }

    void OnValueChanged(LoadDocument d, string section, string name) => Refresh();

    /// <summary>Shows every value and its check again (an edit can mark or clear other rows).</summary>
    void Refresh()
    {
        var units = Units;
        var issues = CaliberCheck.ByColumn(CaliberCheck.Check(Design.Get));
        foreach (var r in GeneralRows.Concat(CartridgeRows).Concat(ChamberRows))
            if (r.Field is { } f) r.Show(Design, units, issues.GetValueOrDefault(f.Column));
        OnPropertyChanged(nameof(Message));
        OnHeaderChanged();
        UndoCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The main window changed its units (View ▸ Units, a grid unit label): rows and drawing show them; the
    /// stored values are untouched.</summary>
    public void RefreshUnits()
    {
        Refresh();
        OnPropertyChanged(nameof(Units));
    }

    internal void Store(CaliberField f, string text)
    {
        var t = text.Trim();
        if (t.Length == 0 || f.Kind is CaliberValueKind.Text or CaliberValueKind.Date || !FieldViewModel.TryParse(t, out var v))
            Design.Set(f.Column, f.Kind is CaliberValueKind.Text or CaliberValueKind.Date ? text : t);
        else if (CaliberRowViewModel.Units(f, Units) is var (shown, stored))
            Design.SetNumber(f.Column, stored.FromBase(shown.ToBase(v)));
        else Design.SetNumber(f.Column, v);
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    void Undo() => Design.Document.Undo();
    bool CanUndo() => Design.Document.CanUndo;

    // ---- files and saving ------------------------------------------------------------------------------------------

    /// <summary>Values are stored when their box loses focus; menu items and shortcuts take none, so the window drops
    /// the focus here first (set by the window).</summary>
    public Action? CommitPendingEdit { get; set; }

    /// <summary>The name the unsaved-changes question and Save As suggest: the file's, else the caliber's.</summary>
    string FileName => _path is { } p ? Path.GetFileName(p) : Design.Get("cipname");

    [RelayCommand]
    async Task NewAsync()
    {
        if (!await CanCloseAsync()) return;
        Replace(CaliberDesign.New(), null);
    }

    [RelayCommand]
    async Task OpenAsync()
    {
        if (!await CanCloseAsync()) return;
        if (await _dialogs.OpenCaliberFileAsync() is not { } path) return;
        UserEntry? entry;
        try { entry = CaliberDesign.ReadFile(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
            return;
        }
        if (entry == null)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Cd_NoCaliber", path));
            return;
        }
        Replace(new CaliberDesign(entry), path);
    }

    void Replace(CaliberDesign design, string? path)
    {
        _tab = null;
        _userEntry = null;
        _gordonsId = null;
        _path = path;
        Design = design;
        SetMode(CaliberDesignMode.File);
    }

    /// <summary>Saves to where the caliber came from; false when nothing was saved.</summary>
    [RelayCommand]
    public async Task<bool> SaveAsync()
    {
        CommitPendingEdit?.Invoke();
        if (!await NumbersReadAsync()) return false;
        var saved = Mode switch
        {
            CaliberDesignMode.Tab => await SaveToLoadAsync(),
            CaliberDesignMode.Db => _gordonsId is { } id ? await SaveToGordonsAsync(id) : await SaveToDbAsync(),
            _ => _path is { } p ? await WriteAsync(p) : await SaveAsAsync(),
        };
        if (saved) OnHeaderChanged();
        return saved;
    }

    /// <summary>File ▸ Export as.. (GRT's CaliberExportAs): the drawing image export window for the caliber being
    /// designed.</summary>
    [RelayCommand]
    Task ExportAs()
    {
        CommitPendingEdit?.Invoke();
        return _dialogs.ShowExportDrawingAsync(ExportDrawingViewModel.For(Design.Document, Units, _dialogs));
    }

    /// <summary>File mode: saves to another file, which is the file from now on. Tab and DB mode: exports a copy as a
    /// .caliber and stays on the load or entry.</summary>
    [RelayCommand]
    async Task<bool> SaveAsAsync()
    {
        CommitPendingEdit?.Invoke();
        if (!await NumbersReadAsync()) return false;
        if (await _dialogs.SaveCaliberFileAsync(Design.Get("cipname")) is not { } path) return false;
        if (Mode != CaliberDesignMode.File) return await WriteFileAsync(path);
        if (!await WriteAsync(path)) return false;
        OnHeaderChanged();
        return true;
    }

    /// <summary>A number box may hold text that is no number (shown marked, as typed); that is not saved. False, with a
    /// message naming the first such row, when there is one.</summary>
    async Task<bool> NumbersReadAsync()
    {
        foreach (var r in GeneralRows.Concat(CartridgeRows).Concat(ChamberRows))
        {
            if (r.Field is not { Kind: not (CaliberValueKind.Text or CaliberValueKind.Date) } f) continue;
            var t = Design.Get(f.Column).Trim();
            if (t.Length == 0 || double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) continue;
            await _dialogs.ShowErrorAsync(Strings.Format("Cd_NotANumber", r.Label, t));
            return false;
        }
        return true;
    }

    /// <summary>Writes the caliber as a .caliber file; never over one of the user database's own files (caliber.xml
    /// opened as a file, or picked in Save as): that would replace every user caliber with this one.</summary>
    async Task<bool> WriteFileAsync(string path)
    {
        try { CaliberDesign.WriteFile(Design.Entry, path, _user); }
        catch (UserDbLiveFileException e)
        {
            await _dialogs.ShowErrorAsync(DbPickerViewModel.ExportLiveText(e));
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
            return false;
        }
        return true;
    }

    async Task<bool> WriteAsync(string path)
    {
        if (!await WriteFileAsync(path)) return false;
        _path = path;
        Design.Rebase(Design.Entry);
        return true;
    }

    /// <summary>Tab mode (GRT's CaliberSaveTab): the caliber goes into the load as one undo step and the tab shows
    /// it changed; the .grtload is saved by the user as usual.</summary>
    async Task<bool> SaveToLoadAsync()
    {
        if (_tab is not { IsClosed: false } tab)
        {
            await _dialogs.ShowErrorAsync(Strings.Get("Cd_TabClosed"));
            return false;
        }
        Design.ApplyTo(tab.Document);
        return true;
    }

    /// <summary>DB mode (GRT's CaliberSaveDB): a user entry is updated; a built-in one is added as a user entry
    /// ("… Copy1" while its name is unchanged), which the window edits from then on. A new name that is already
    /// taken in either database is refused and the changes stay.</summary>
    async Task<bool> SaveToDbAsync()
    {
        const string T = "caliber";
        var entry = Design.Entry;
        var name = entry.Get("cipname");
        var key = DbEntry.RowKey(T, entry);
        try
        {
            var renamed = key != DbEntry.RowKey(T, Design.Original);
            var builtIn = _db!.Search(T, name, int.MaxValue).Select(i => DbEntry.RowKey(T, i.Maker, i.Name, i.LotId)).ToHashSet();
            var user = _user!.Entries(T).Where(e => _userEntry == null || !e.SameAs(_userEntry)).Select(e => DbEntry.RowKey(T, e));
            if (renamed && (builtIn.Contains(key) || user.Contains(key)))
            {
                await _dialogs.ShowErrorAsync(Strings.Format("Cd_Duplicate", name));
                return false;
            }
            UserEntry saved;
            if (_userEntry == null) saved = _user.Add(T, entry, builtIn);
            else
            {
                try { saved = _user.Update(T, _userEntry, entry); }
                catch (UserEntryGoneException)
                {
                    if (!await _dialogs.ConfirmAsync(Strings.Get("UserDb_Gone"), Strings.Get("Editor_Save"))) return false;
                    saved = _user.Add(T, entry, builtIn);
                }
            }
            _userEntry = saved;
            Design.Rebase(saved);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
            return false;
        }
    }

    /// <summary>Edit database: row <paramref name="id"/> of Gordon's side is replaced in place, one step of Undo last
    /// change on Gordon's side. Refused once the mode is off again, and for a new name either side has; asks first when
    /// the row is no longer what was opened here (an undo, another window).</summary>
    async Task<bool> SaveToGordonsAsync(long id)
    {
        const string T = "caliber";
        if (_edit?.On != true || !GordonsSide.CanEdit(_db!, _user!.Folder))
        {
            await _dialogs.ShowErrorAsync(Strings.Get("DbEdit_Off"));
            return false;
        }
        var entry = Design.Entry;
        var name = entry.Get("cipname");
        bool saved = false, wrote = false;
        try
        {
            var changedSince = !_db!.Entry(T, id).SameAs(Design.Original);
            if (!changedSince && !Changed) return true;
            var key = DbEntry.RowKey(T, entry);
            if (key != DbEntry.RowKey(T, Design.Original)
                && (_db.Search(T, name, int.MaxValue).Any(i => i.Id != id && DbEntry.RowKey(T, i.Maker, i.Name, i.LotId) == key)
                    || _user!.Entries(T).Any(e => DbEntry.RowKey(T, e) == key)))
            {
                await _dialogs.ShowErrorAsync(Strings.Format("Cd_Duplicate", name));
                return false;
            }
            if (changedSince && !await _dialogs.ConfirmAsync(Strings.Format("Cd_GordonsChanged", name), Strings.Get("Editor_Save")))
                return false;
            wrote = true;
            var side = new GordonsSide(_db.Folder!);
            using var step = side.Begin(Strings.Plain("DbEdit_Edit") + ": " + name, T);
            try { side.Update(T, id, entry); }
            finally { step.Commit(); }
            saved = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException
                                      or KeyNotFoundException or InvalidOperationException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
        }
        if (!wrote) return false;
        _db!.ReloadFolder();
        if (saved) Design.Rebase(_db.Entry(T, id));
        _edit.NotifyEdited(T);   // the database windows re-read their lists
        return saved;
    }

    /// <summary>GRT's CheckSaveChanges (close, New, Open): Save, Don't save or Cancel when there are unsaved changes.</summary>
    public async Task<bool> CanCloseAsync()
    {
        CommitPendingEdit?.Invoke();
        if (!Changed) return true;
        return await _dialogs.AskCaliberChangedAsync(FileName) switch
        {
            SaveChoice.Save => await SaveAsync(),
            SaveChoice.Discard => true,
            _ => false,
        };
    }
}
