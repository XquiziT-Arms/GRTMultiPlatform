// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Fields;
using Grt.App.Services;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>One row of the Kolbe powders list. Ba is in Kolbe's book unit, 1/(s·bar), 5
/// decimals, as the propellant list's Ba box. A powder has its default's row and one row per User line: a User line's
/// name, Ba and base can be typed, the default's only with the Editor's password.</summary>
public sealed partial class Bnp1PowderRowViewModel : ObservableObject
{
    readonly Bnp1PowdersViewModel _owner;
    string _baText = "";

    internal Bnp1PowderRowViewModel(Bnp1PowdersViewModel owner, Bnp1ListRow row)
    {
        _owner = owner;
        Row = row;
        Update(row);
    }

    public Bnp1ListRow Row { get; private set; }

    public string Maker => Row.Powder.Maker;
    public string Name => Row.Powder.Name;
    public string Key => Row.Key;
    /// <summary>This row alone (a powder's default and each of its User lines have their own).</summary>
    public string RowKey => Row.RowKey;

    /// <summary>One of the user's own lines (the orange flag): Delete User line… removes it.</summary>
    public bool IsOwn => Row.Own is not null;

    /// <summary>The line's name: a User line's (typed in place), "Kolbe default" for the default, empty when the powder is
    /// seeded per load.</summary>
    public string LineText
    {
        get => _lineText;
        set
        {
            if (_lineText == value) return;
            SetProperty(ref _lineText, value);
            _owner.CommitName(this, value);
        }
    }

    string _lineText = "";

    /// <summary>One of the user's own propellants (a calibrated or fitted copy …): Delete propellant… removes it.</summary>
    public bool IsUserPropellant => Row.IsUserPropellant;

    /// <summary>A User line's own note, else the powder's: the base table's grain type ("Extruded type" …);
    /// empty without one.</summary>
    public string NoteText
    {
        get => _noteText;
        set
        {
            if (_noteText == value) return;
            SetProperty(ref _noteText, value);
            _owner.CommitNote(this, value);
        }
    }

    string _noteText = "";

    /// <summary>The note can be typed: a User line's always, a Kolbe default's with Extras ▸ Edit database… on.</summary>
    public bool CanEditNote => Row.Own is not null || Row.IsDefault && _owner.EditOn;

    /// <summary>The Ba box's text: the Ba in use for a load without its own, empty when the powder is seeded per load.</summary>
    public string BaText
    {
        get => _baText;
        set
        {
            if (_baText == value && !IsInvalid) return;
            SetProperty(ref _baText, value);
            _owner.Commit(this, value);
        }
    }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(BaTip), nameof(BaBoxTip))] bool _isInvalid;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BaTip), nameof(BaBoxTip))] string? _problem;

    /// <summary>The Ba box's tip: a problem, else what the Ba is (and the default beside a User line's).</summary>
    public string BaTip => Problem ?? (Row.Shown is null ? Strings.Get("Bnp1List_SeededTip")
        : (StartingText.Length > 0 ? Strings.Get("Bnp1_UsedDefault") + ": " + StartingText + "\n" : "") + Strings.Get("Bnp1List_BaTip"));

    /// <summary>The default's Ba beside a User line's; empty on the other rows.</summary>
    public string StartingText { get; private set; } = "";

    /// <summary>The starting value's source, under the Starting Ba (the tip).</summary>
    public string? StartingTip { get; private set; }

    public string BaseText { get; private set; } = "";
    public string SourceText { get; private set; } = "";
    public string? SourceTip { get; private set; }

    /// <summary>The date of a User line or an edited default; empty for the defaults as issued.</summary>
    public string ChangedText { get; private set; } = "";

    /// <summary>A shipped row without an own entry (Kolbe defaults).</summary>
    public bool IsDefault => Row.IsDefault;

    /// <summary>A Kolbe default is read-only unless Extras ▸ Edit database… is on.</summary>
    public bool IsLocked => Row.IsDefault && !_owner.EditOn;

    /// <summary>The Ba box takes a value: not a locked Kolbe default.</summary>
    public bool CanEditBa => !IsLocked;

    /// <summary>The base box can change: a User line (saved in it) or, with Edit database on, a Kolbe default (the
    /// base table). A powder seeded per load that is not shipped has no entry to keep a base in.</summary>
    public bool CanEditBase => Row.Own is not null || Row.IsDefault && _owner.EditOn;

    /// <summary>The base box: 0 single, 1 double.</summary>
    public int BaseIndex
    {
        get => (int)Row.Base;
        set
        {
            if (value == (int)Row.Base || value is < 0 or > 1) return;
            _owner.CommitBase(this, (Bnp1Base)value);
        }
    }

    /// <summary>Where the base comes from, in words: Yours, Charlie, Kolbe's book, Lovex code, Unverified, Guessed …</summary>
    public string BaseFromText { get; private set; } = "";

    /// <summary>The base boxes' tip: the lock, else the base's source and note.</summary>
    public string BaseTip => IsLocked ? Strings.Get("Bnp1List_Locked") : BaseFromTip;

    string BaseFromTip { get; set; } = "";

    /// <summary>The Ba box's tip on a locked row.</summary>
    public string BaBoxTip => IsLocked ? Strings.Get("Bnp1List_Locked") : BaTip;

    /// <summary>The accessible name of the row: maker, powder, Ba, source.</summary>
    public string AccessibleName => string.Join(", ", new[] { Maker, Name, LineText, "Ba " + (BaText.Length > 0 ? BaText : SourceText), SourceText }
        .Where(s => s.Length > 0));

    /// <summary>The lock may have changed (Edit database turned on or off).</summary>
    internal void LockChanged()
    {
        foreach (var p in new[] { nameof(IsLocked), nameof(CanEditBa), nameof(CanEditBase), nameof(BaseTip), nameof(BaBoxTip), nameof(CanEditNote) })
            OnPropertyChanged(p);
    }

    internal void Update(Bnp1ListRow row)
    {
        Row = row;
        IsInvalid = false;
        Problem = null;
        SetProperty(ref _baText, row.Shown is { } e ? Bnp1PowdersViewModel.Show(e.Ba) : "", nameof(BaText));
        SetProperty(ref _lineText, Bnp1PowdersViewModel.LineWords(row), nameof(LineText));
        StartingText = row.Own is not null && row.Starting is { } s ? Bnp1PowdersViewModel.Show(s.Ba) : "";
        StartingTip = row.Own is null ? null : row.Starting is { } st ? Bnp1PowdersViewModel.SourceWords(st) : Strings.Get("Bnp1List_SeededTip");
        BaseText = Strings.Get(row.Base == Bnp1Base.Double ? "Label_Bnp1Double" : "Label_Bnp1Single");
        SourceText = row.Shown is { } shown ? Bnp1PowdersViewModel.SourceWords(shown)
            : Strings.Get(row.IsUserPropellant ? "Bnp1List_YourPropellant" : "Bnp1List_Seeded");   // Still seeded per load (the tip)
        SetProperty(ref _noteText, Bnp1PowdersViewModel.NoteOf(row), nameof(NoteText));
        SourceTip = row.Shown is null ? Strings.Get("Bnp1List_SeededTip") : row.Shown.FittedFrom is { Length: > 0 } from ? SourceText + ": " + from : SourceText;
        if (row.Own is null && row.Shown is { Source: not Bnp1Entry.EditedSource } && Bnp1Book.IsExtra(row.Powder)) SourceTip += "\n" + Strings.Get("Bnp1_NotInBookTip");
        if (row.Own is { HeatLoss: { } loss, Covolume: { } covolume }) SourceTip += "\n" + Bnp1PowderViewModel.SettingsText(loss, covolume);
        ChangedText = (row.Own ?? (row.Starting is { Source: Bnp1Entry.EditedSource } edited ? edited : null)) is { } own && own.Date > DateTime.MinValue
            ? own.Date.ToLocalTime().ToString("d", CultureInfo.CurrentCulture) : "";
        (BaseFromText, BaseFromTip) = Bnp1PowdersViewModel.BaseWords(row);
        foreach (var p in new[] { nameof(Row), nameof(IsOwn), nameof(IsUserPropellant), nameof(BaTip), nameof(StartingText), nameof(StartingTip), nameof(BaseText),
                     nameof(SourceText), nameof(SourceTip), nameof(ChangedText), nameof(AccessibleName), nameof(IsDefault),
                     nameof(BaseIndex), nameof(BaseFromText), nameof(BaseTip), nameof(BaBoxTip) })
            OnPropertyChanged(p);
        LockChanged();
    }

    internal void Reject(string why)
    {
        IsInvalid = true;
        Problem = why;
    }
}

/// <summary>("I do not see a list of default Kolbe Ba values at all"): every powder of Gordon's
/// Reloading Tool's database (and the user's own propellants) with the Ba Kolbe's model starts from, and where it comes from.
/// The place a load's Ba is picked from. Each powder's default is locked (the Editor's password
/// opens it) and the user's own values are lines beside it, each with a name; Use in the load puts the selected one into the
/// load on top. Editing or deleting a line never changes a load: a load keeps the Ba it was given. The old "seeded from GRT"
/// lines of an older version can be removed.</summary>
public sealed partial class Bnp1PowdersViewModel : ObservableObject
{
    readonly Func<IReadOnlyList<(PowderName Powder, double Qex)>> _powders;
    readonly Bnp1PowderStore _store;
    readonly IDialogs _dialogs;
    readonly Action<Action> _post;
    readonly Dictionary<string, Bnp1PowderRowViewModel> _byKey = new(StringComparer.Ordinal);
    List<Bnp1PowderRowViewModel> _all = [];
    IReadOnlyList<(PowderName Powder, double Qex)>? _powderList;
    IReadOnlyList<Bnp1PowderRowViewModel> _selected = [];

    /// <param name="powders">the database's and the user's propellants (read once)</param>
    /// <param name="post">runs on the UI thread (the store's Changed can come from a worker)</param>
    public Bnp1PowdersViewModel(Func<IReadOnlyList<(PowderName Powder, double Qex)>> powders, Bnp1PowderStore store, IDialogs dialogs,
        Action<Action>? post = null)
    {
        _powders = powders;
        _store = store;
        _dialogs = dialogs;
        _post = post ?? (a => a());
        _store.Changed += OnStoreChanged;
        Reload();
    }

    void OnStoreChanged() => _post(Reload);

    /// <summary>Stops following the store and Edit database (the window closed).</summary>
    public void Detach()
    {
        _store.Changed -= OnStoreChanged;
        if (_edit is not null) _edit.PropertyChanged -= OnEditChanged;
    }

    DbEditMode? _edit;
    Func<IReadOnlyList<(PowderName Powder, double Qex)>>? _dbPowders;
    IReadOnlySet<PowderName>? _dbSet;

    /// <summary>Extras ▸ Edit database… (its password, or the Kolbe-only one): on, the Kolbe defaults can be edited and a checked file
    /// imported. Null = never on.</summary>
    public DbEditMode? Edit
    {
        get => _edit;
        init
        {
            _edit = value;
            if (value is not null) value.PropertyChanged += OnEditChanged;
            EditChanged();
        }
    }

    /// <summary>The database's own propellants (not the user's), read once: Kolbe defaults even without a table row,
    /// and the rows of Export defaults…. Null = none known (only starting values and table rows are shipped).</summary>
    public Func<IReadOnlyList<(PowderName Powder, double Qex)>>? DbPowders
    {
        get => _dbPowders;
        init
        {
            _dbPowders = value;
            _dbSet = null;
            Reload();
        }
    }

    /// <summary>The user's own propellants (Delete propellant… removes them there). Null = none known.</summary>
    public UserDb? User
    {
        get => _user;
        init
        {
            _user = value;
            Reload();
        }
    }

    UserDb? _user;

    /// <summary>The load on top, for Use in the load, the place the list opens at and a new line's values. Null = none.</summary>
    public Func<DocumentViewModel?>? Load { get; init; }

    /// <summary>A line went into the load: the window closes, as the propellant list does.</summary>
    public event Action? Used;

    /// <summary>The row the window selects and scrolls to (<see cref="GoTo"/>); raised every time.</summary>
    public Bnp1PowderRowViewModel? At { get; private set; }

    /// <summary>Shows a powder: the line the load on top uses, else its default. A filter that hides it is cleared. Nothing
    /// for a powder the list does not have.</summary>
    public void GoTo(PowderName powder)
    {
        var rows = _all.Where(r => r.Row.Powder == powder).ToList();
        if (rows.Count == 0) return;
        var used = Load?.Invoke() is { } load && load.Bnp1Panel.Powder == powder ? Bnp1LoadBa.Read(load.Document.Snapshot()) : null;
        var row = used is null ? rows[0]
            : rows.FirstOrDefault(r => r.Row.Own is { } o && o.Ba == used.Ba && o.Base == used.Base && o.Name == used.Name)
                ?? rows.FirstOrDefault(r => r.Row.Own is { Name: { } n } && n == used.Name) ?? rows[0];
        if (!Rows.Contains(row)) { Filter = ""; OnlyMine = false; KolbeDefaults = false; }
        At = row;
        OnPropertyChanged(nameof(At));
    }

    /// <summary>The base table edits and imports go to: the store's.</summary>
    Bnp1BaseTable Table => _store.BaseTable;

    void OnEditChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DbEditMode.KolbeOn)) _post(EditChanged);   // Either password
    }

    void EditChanged()
    {
        foreach (var r in _all) r.LockChanged();
        BackToStartingCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(EditOn));
    }

    /// <summary>Edit database is on; with either password.</summary>
    public bool EditOn => _edit?.KolbeOn == true;

    public string Title => Strings.Get("Bnp1List_Title");

    /// <summary>The rows the filter and Only mine let through, by maker then name.</summary>
    public ObservableCollection<Bnp1PowderRowViewModel> Rows { get; } = [];

    /// <summary>Every row (unfiltered).</summary>
    public IReadOnlyList<Bnp1PowderRowViewModel> AllRows => _all;

    public bool IsEmpty => Rows.Count == 0;

    /// <summary>Maker, powder or User line name: each word must be in one of them (any case).</summary>
    [ObservableProperty] string _filter = "";

    /// <summary>Only the User lines (yours and fitted) and your own propellants.</summary>
    [ObservableProperty] bool _onlyMine;

    /// <summary>Only the shipped values (book, maker load-data fits and the base table), no own entry. Ticking it
    /// clears Only mine, and the other way round.</summary>
    [ObservableProperty] bool _kolbeDefaults;

    partial void OnFilterChanged(string value) => ApplyFilter();
    partial void OnOnlyMineChanged(bool value)
    {
        if (value) KolbeDefaults = false;
        ApplyFilter();
    }
    partial void OnKolbeDefaultsChanged(bool value)
    {
        if (value) OnlyMine = false;
        ApplyFilter();
    }

    /// <summary>The old "seeded from GRT" entries the file holds.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasOldSeeded), nameof(RemoveSeededText))] int _oldSeeded;
    public bool HasOldSeeded => OldSeeded > 0;
    public string RemoveSeededText => Strings.Format("Bnp1List_RemoveSeeded", OldSeeded);

    /// <summary>The store could not be written (shown above the buttons).</summary>
    [ObservableProperty] string? _error;

    /// <summary>The rows selected in the list (the window sets it).</summary>
    public IReadOnlyList<Bnp1PowderRowViewModel> Selected
    {
        get => _selected;
        set
        {
            _selected = value ?? [];
            OnPropertyChanged();
            CommandsChanged();
        }
    }

    void CommandsChanged()
    {
        BackToStartingCommand.NotifyCanExecuteChanged();
        DeletePropellantCommand.NotifyCanExecuteChanged();
        DeleteLinesCommand.NotifyCanExecuteChanged();
        AddLineCommand.NotifyCanExecuteChanged();
        UseInLoadCommand.NotifyCanExecuteChanged();
        ExportUserCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Re-reads the store (and, the first time, the powders), keeping the rows that stay so an edit keeps its place.</summary>
    public void Reload()
    {
        _powderList ??= _powders();
        if (_dbPowders is not null) _dbSet ??= _dbPowders().Select(x => x.Powder).ToHashSet();
        var rows = Bnp1PowderList.Rows(_powderList, _store, _dbSet, Bnp1PowderList.UserPropellants(_user));
        var all = new List<Bnp1PowderRowViewModel>(rows.Count);
        var keep = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in rows)
        {
            if (_byKey.TryGetValue(r.RowKey, out var vm)) vm.Update(r);
            else _byKey[r.RowKey] = vm = new Bnp1PowderRowViewModel(this, r);
            keep.Add(r.RowKey);
            all.Add(vm);
        }
        foreach (var gone in _byKey.Keys.Where(k => !keep.Contains(k)).ToList()) _byKey.Remove(gone);
        _all = all;
        OldSeeded = _store.OldSeededCount();
        ApplyFilter();
        CommandsChanged();
    }

    void ApplyFilter()
    {
        var words = (Filter ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var shown = _all.Where(r => (!OnlyMine || r.IsOwn || r.IsUserPropellant) && (!KolbeDefaults || r.IsDefault)
            && words.All(w => r.Maker.Contains(w, StringComparison.CurrentCultureIgnoreCase) || r.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                || r.IsOwn && r.LineText.Contains(w, StringComparison.CurrentCultureIgnoreCase)))
            .ToList();
        if (!shown.SequenceEqual(Rows))
        {
            Rows.Clear();
            foreach (var r in shown) Rows.Add(r);
        }
        OnPropertyChanged(nameof(IsEmpty));
    }

    bool CanBackToStarting() => _selected.Any(IsEdited);

    static bool IsEdited(Bnp1PowderRowViewModel r) => r.Row is { Own: null, Starting.Source: Bnp1Entry.EditedSource };

    /// <summary>Puts the selected edited defaults back to the values as issued, after one question; no password, since it only
    /// brings back what GMP came with (an imported checked file edits them without one too). User lines and loads are left
    /// alone.</summary>
    [RelayCommand(CanExecute = nameof(CanBackToStarting))]
    async Task BackToStarting()
    {
        var edited = _selected.Where(IsEdited).ToList();
        if (edited.Count == 0) return;
        var ask = edited.Count == 1 ? Strings.Format("Bnp1List_ResetAskOne", edited[0].Row.Powder.ToString())
            : Strings.Format("Bnp1List_ResetAsk", edited.Count);
        if (!await _dialogs.ConfirmAsync(ask, Strings.Get("Bnp1List_Reset"))) return;
        Write(() => _store.SetDefaults(edited.Select(r => (r.Row.Powder, r.Row.Base, (double?)null))));
    }

    bool CanDeleteLines() => _selected.Any(r => r.IsOwn);

    /// <summary>Deletes the selected User lines after one question. Loads keep the Ba they were given.</summary>
    [RelayCommand(CanExecute = nameof(CanDeleteLines))]
    async Task DeleteLines()
    {
        var own = _selected.Where(r => r.IsOwn).ToList();
        if (own.Count == 0) return;
        var names = string.Join("\n", own.Select(r => r.Row.Powder + ": " + r.LineText));
        if (!(own.Count == 1 ? await _dialogs.ConfirmAsync(Strings.Format("Bnp1List_DeleteLinesAskOne", names), Strings.Get("Sg_Delete"))
            : await _dialogs.ConfirmListAsync(Strings.Format("Bnp1List_DeleteLinesAsk", own.Count), names, Strings.Get("Sg_Delete")))) return;
        Write(() => _store.RemoveLines(own.Select(r => (r.Row.Powder, r.Row.Own!.Id!))));
    }

    bool CanAddLine() => _selected.Count == 1;

    /// <summary>Adds a User line to the selected row's powder: its name and its Ba are asked, the Ba starting from the selected
    /// row's (or the load's own, when the load on top has this powder and the row has none).</summary>
    [RelayCommand(CanExecute = nameof(CanAddLine))]
    async Task AddLine()
    {
        if (_selected.Count != 1) return;
        Error = null;
        var row = _selected[0].Row;
        var load = Load?.Invoke() is { } l && l.Bnp1Panel.Powder == row.Powder ? l : null;
        var from = row.Shown ?? (load is null ? null : Bnp1LoadBa.Read(load.Document.Snapshot()));
        var title = Strings.Format("Bnp1List_AddLineTitle", row.Powder.ToString());
        var suggested = _store.FreeName(row.Powder, load?.Header is { Length: > 0 } t ? t : Strings.Get("Bnp1_LineUnnamed"));
        if ((await _dialogs.AskTextAsync(title + "\n" + Strings.Get("Bnp1List_AskLineName"), suggested))?.Trim() is not { Length: > 0 } name) return;
        var shown = from is null ? "" : Show(from.Ba);
        if (await _dialogs.AskTextAsync(title + "\n" + Strings.Get("Bnp1List_AskLineBa"), shown) is not { } text) return;
        if (!FieldViewModel.TryParse(text, out double bookBa)) { await _dialogs.ShowErrorAsync(Strings.Get("Field_NotANumber")); return; }
        if (!(bookBa > 0)) { await _dialogs.ShowErrorAsync(Strings.Get("Bnp1_BaPositive")); return; }
        // the shown value kept: the line is a copy (with what a calibration recorded); a typed one is the user's own
        var same = from is not null && text.Trim() == shown;
        var line = new Bnp1Entry(from?.Base ?? row.Base, same ? from!.Ba : Bnp1Book.FromBookBa(bookBa), same && from!.Source == "fitted" ? "fitted" : "user",
            same ? from!.FittedFrom : null, DateTime.UtcNow)
        {
            Name = _store.FreeName(row.Powder, name),
            Covolume = same ? from!.Covolume : null,
            HeatLoss = same ? from!.HeatLoss : null,
            Note = same ? from!.Note : null,
        };
        Bnp1Entry? saved = null;
        if (!Write(() => saved = _store.SetLine(row.Powder, line))) return;
        if (_all.FirstOrDefault(r => r.Row.Own?.Id == saved!.Id) is { } added)
        {
            if (!Rows.Contains(added)) { Filter = ""; KolbeDefaults = false; }
            At = added;
            OnPropertyChanged(nameof(At));
        }
    }

    bool CanUseInLoad() => Load is not null && _selected.Count == 1;

    /// <summary>Puts the selected row into the load on top: a User line's Ba and name, or the powder's default. Another powder
    /// than the load's comes in with it (<see cref="DocumentViewModel.UseKolbeAsync"/>).</summary>
    [RelayCommand(CanExecute = nameof(CanUseInLoad))]
    async Task UseInLoad()
    {
        if (_selected.Count != 1) return;
        Error = null;
        if (Load?.Invoke() is not { } load || load.Document.Locked) { Error = Strings.Get("Bnp1List_NoLoad"); return; }
        var row = _selected[0].Row;
        if (await load.UseKolbeAsync(row.Powder, row.Own)) Used?.Invoke();
    }

    /// <summary>A change of the store, then the rows again; a file that could not be written is shown. False then.</summary>
    bool Write(Action change)
    {
        Error = null;
        bool ok = true;
        try { change(); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Error = Strings.Format("UserDb_Failed", x.Message);
            ok = false;
        }
        Reload();
        return ok;
    }

    /// <summary>A User line's typed name: saved, with a number after it when the powder has one like it; empty puts the
    /// shown name back.</summary>
    internal void CommitName(Bnp1PowderRowViewModel row, string text)
    {
        if (row.Row.Own is not { } own || (text ?? "").Trim() is not { Length: > 0 } name || name == LineWords(row.Row)) { row.Update(row.Row); return; }
        Write(() => _store.SetLine(row.Row.Powder, own with { Name = _store.FreeName(row.Row.Powder, name, own.Id), NameDate = DateTime.UtcNow }));
    }

    /// <summary>A row's name: the User line's, "Kolbe default", or empty when the powder is seeded per load.</summary>
    internal static string LineWords(Bnp1ListRow row) => row.Own is { } own ? Bnp1PowderViewModel.LineName(own)
        : row.Starting is not null ? Strings.Get("Bnp1_UsedDefault") : "";

    bool CanDeletePropellant() => _user is not null && _selected.Any(r => r.IsUserPropellant);

    /// <summary>Delete propellant…: after one question listing them, removes the selected rows that are your
    /// own propellants from your propellants (every lot of that name; the Propellant list follows) and any Kolbe Ba saved
    /// for them. Database powders are never deleted; open loads keep their values. No password: it is the user's own data.</summary>
    [RelayCommand(CanExecute = nameof(CanDeletePropellant))]
    async Task DeletePropellant()
    {
        var mine = _selected.Where(r => r.IsUserPropellant).ToList();
        if (mine.Count == 0 || _user is not { } user) return;
        var names = string.Join("\n", mine.Select(r => r.Row.Powder.ToString()));
        if (!await _dialogs.ConfirmListAsync(Strings.Format("Bnp1List_DeleteAsk", mine.Count), names, Strings.Get("Sg_Delete")))
            return;
        Error = null;
        var powders = mine.Select(r => r.Row.Powder).ToList();
        try
        {
            user.DeleteMany("propellant", Bnp1PowderList.UserEntriesOf(user, powders));
            _store.Remove(powders);
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            Error = Strings.Format("UserDb_Failed", x.Message);
        }
        _powderList = null;   // read the propellants again: the deleted ones are gone
        Reload();
    }

    /// <summary>A row's typed note. A User line's is saved in the line, with or without the password; emptied, the
    /// line shows the powder's note again. A Kolbe default's (Edit database on) is saved in the base table's row (the
    /// user's copy), its base and source kept. Anything else puts the shown note back.</summary>
    internal void CommitNote(Bnp1PowderRowViewModel row, string text)
    {
        Error = null;
        var note = (text ?? "").Trim();
        if (!row.CanEditNote || note == NoteOf(row.Row)) { row.Update(row.Row); return; }
        if (row.Row.Own is { } own)
        {
            var mine = note.Length == 0 || note == PowderNote(row.Row) ? null : note;
            if (mine == own.Note) row.Update(row.Row);   // emptied while it showed the powder's note
            else Write(() => _store.SetLine(row.Row.Powder, own with { Note = mine, NameDate = DateTime.UtcNow }));
            return;
        }
        try
        {
            var old = row.Row.BaseChoice?.Row;
            Table.Save([new Bnp1BaseRow(row.Row.Powder, row.Row.Base, old?.Source is { Length: > 0 } s ? s : Bnp1BaseTable.EditedSource, note)]);
            _store.BaseTableChanged();
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Error = Strings.Format("UserDb_Failed", x.Message);
        }
        Reload();
    }

    /// <summary>The note a row shows: the User line's own, else the powder's.</summary>
    internal static string NoteOf(Bnp1ListRow row) => row.Own?.Note ?? PowderNote(row);

    /// <summary>The base table's note of a row (the grain type …); empty without one or for "unverified".</summary>
    static string PowderNote(Bnp1ListRow row) =>
        row.BaseChoice?.Row?.Note is { Length: > 0 } n && n != Bnp1BaseTable.UnverifiedNote ? n : "";

    /// <summary>Deletes the old "seeded from GRT" lines from the powder file (nothing used them).</summary>
    [RelayCommand]
    void RemoveOldSeeded()
    {
        Error = null;
        try { _store.RemoveOldSeeded(); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Error = Strings.Format("UserDb_Failed", x.Message); }
        Reload();
    }

    /// <summary>A row's typed Ba (book unit; kept in Gordon's Reloading Tool's per-at unit): saved in its User line, or, with
    /// the Editor's password on, as the powder's default (empty: the one as issued again). On a powder without either it
    /// becomes the powder's first User line. The shown value typed back changes nothing.</summary>
    internal void Commit(Bnp1PowderRowViewModel row, string text)
    {
        Error = null;
        if (row.IsLocked) { row.Update(row.Row); return; }   // A Kolbe default without Edit database
        if (string.IsNullOrWhiteSpace(text))
        {
            if (row.IsDefault && IsEdited(row)) Write(() => _store.SetDefault(row.Row.Powder, row.Row.Base, null));
            else row.Update(row.Row);   // a User line is deleted with Delete User line…
            return;
        }
        if (!FieldViewModel.TryParse(text, out double bookBa)) { row.Reject(Strings.Get("Field_NotANumber")); return; }
        if (!(bookBa > 0)) { row.Reject(Strings.Get("Bnp1_BaPositive")); return; }
        var old = row.Row.Shown;
        if (old != null && (Bnp1Book.ToBookBa(old.Ba) == bookBa
            || double.TryParse(Show(old.Ba), NumberStyles.Float, CultureInfo.InvariantCulture, out var back) && back == bookBa))
        {
            row.IsInvalid = false;
            row.Problem = null;
            return;
        }
        var e = new Bnp1Entry(row.Row.Base, Bnp1Book.FromBookBa(bookBa), "user", null, DateTime.UtcNow);
        try
        {
            if (row.IsDefault) _store.SetDefault(row.Row.Powder, e.Base, e.Ba);
            else _store.SetLine(row.Row.Powder, e with { Id = row.Row.Own?.Id, Name = row.Row.Own?.Name, Note = row.Row.Own?.Note });
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            row.Reject(Strings.Format("UserDb_Failed", x.Message));
            return;
        }
        Reload();
    }

    /// <summary>A row's base changed. A User line keeps its Ba with the new base; a Kolbe default
    /// (Edit database on) changes the base table, written to the user's copy; anything else changes nothing.</summary>
    internal void CommitBase(Bnp1PowderRowViewModel row, Bnp1Base value)
    {
        Error = null;
        try
        {
            if (row.Row.Own is { } own)
                _store.SetLine(row.Row.Powder, own with { Base = value, Source = "user", Covolume = null, HeatLoss = null, Date = DateTime.UtcNow });
            else if (row.Row.IsDefault && EditOn)
            {
                var old = row.Row.BaseChoice?.Row;
                Table.Save([new Bnp1BaseRow(row.Row.Powder, value, Bnp1BaseTable.EditedSource,
                    old is { Note: { } n } && n != Bnp1BaseTable.UnverifiedNote ? n : "")]);
                _store.BaseTableChanged();
            }
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Error = Strings.Format("UserDb_Failed", x.Message);
        }
        Reload();
    }

    /// <summary>The shipped powders the check file lists: the database's (every listed one without
    /// <see cref="DbPowders"/>), with their shipped base and starting Ba.</summary>
    IReadOnlyList<Bnp1CheckRow> CheckRows()
    {
        IEnumerable<Bnp1ListRow> rows;
        if (_dbPowders is null) rows = Bnp1PowderList.Rows(_powderList ?? _powders(), _store, (_powderList ?? _powders()).Select(x => x.Powder).ToHashSet());
        else
        {
            var db = _dbPowders();
            rows = Bnp1PowderList.Rows(db, _store, db.Select(x => x.Powder).ToHashSet());
        }
        return Bnp1BaseCheck.RowsOf(rows);
    }

    /// <summary>("an editable file (spreadsheet perhaps)"): Kolbe powders ▸ Export defaults…: every
    /// database powder's base, starting Ba, source and note as a UTF-8 CSV with a BOM, with empty Charlie's base and
    /// Charlie's note columns to fill.</summary>
    [RelayCommand]
    async Task Export()
    {
        Error = null;
        var name = "Kolbe powder bases " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (await _dialogs.SaveExportAsync(name, "csv") is not { } path) return;
        try { Bnp1BaseCheck.Write(path, CheckRows()); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Error = Strings.Format("UserDb_Failed", x.Message); }
    }

    bool CanExportUser() => _all.Any(r => r.IsOwn);

    /// <summary>Kolbe powders ▸ Export User lines…: every User line (whatever the list shows) in a file of
    /// its own, <see cref="Bnp1UserLinesFile"/>; for every user, no password.</summary>
    [RelayCommand(CanExecute = nameof(CanExportUser))]
    async Task ExportUser()
    {
        Error = null;
        var name = "User powder bases " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (await _dialogs.SaveExportAsync(name, "csv") is not { } path) return;
        try { Bnp1UserLinesFile.Write(path, _all.Where(r => r.IsOwn).Select(r => new Bnp1UserLine(r.Row.Powder, r.Row.Own!))); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Error = Strings.Format("UserDb_Failed", x.Message); }
    }

    /// <summary>Import… of a User lines file: a tick list of the lines that are new or differ, then only the ticked ones
    /// come in. Kolbe's defaults, the other User lines and the loads stay.</summary>
    async Task ImportUser(string file, string text)
    {
        IReadOnlyList<Bnp1UserLineChange> changes;
        try { changes = Bnp1UserLinesFile.Changes(Bnp1UserLinesFile.Read(text), _store); }
        catch (FormatException x) { await ImportBad(file, x); return; }
        if (changes.Count == 0) { await _dialogs.ShowInfoAsync(Strings.Get("Bnp1List_ImportNone")); return; }
        var vm = new ImportUserLinesViewModel(Path.GetFileName(file), changes);
        if (!await _dialogs.ShowImportUserLinesAsync(vm)) return;
        var chosen = vm.Chosen.ToList();
        if (chosen.Count > 0) Write(() => Bnp1UserLinesFile.Apply(_store, chosen));
    }

    Task ImportBad(string file, Exception x) =>
        _dialogs.ShowErrorAsync(Strings.Format("Bnp1List_ImportBad", Path.GetFileName(file)) + "\n" + x.Message);

    /// <summary>Kolbe powders ▸ Import…: a User lines file goes to <see cref="ImportUser"/>; reads a check file back, lists every change and applies them
    /// after one question: a filled Charlie's base (or a changed Base) goes into the base table (the user's copy), a changed
    /// Ba becomes the powder's default; nothing else changes (User lines stay). For every user, so a new Kolbe list can be sent without
    /// a release; without Edit database the question first says the defaults are replaced.</summary>
    [RelayCommand]
    async Task Import()
    {
        Error = null;
        var files = await _dialogs.OpenImportFilesAsync(Strings.Get("Bnp1List_Import"), ImportFileKind.Csv);
        if (files.Count == 0) return;
        IReadOnlyList<Bnp1CheckChange> changes;
        try
        {
            var text = BoundedFile.ReadAllText(files[0]);
            if (Bnp1UserLinesFile.Is(text)) { await ImportUser(files[0], text); return; }
            changes = Bnp1BaseCheck.Changes(text, CheckRows());
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or FormatException) { await ImportBad(files[0], x); return; }
        if (changes.Count == 0) { await _dialogs.ShowInfoAsync(Strings.Get("Bnp1List_ImportNone")); return; }
        static string Word(Bnp1Base b) => Strings.Get(b == Bnp1Base.Double ? "Label_Bnp1Double" : "Label_Bnp1Single");
        var list = string.Join("\n", changes.Select(c => Bnp1BaseCheck.Describe(c, Word)));
        var ask = Strings.Format("Bnp1List_ImportAsk", changes.Count);
        if (!EditOn) ask = Strings.Get("Bnp1List_ImportOverwrite") + "\n\n" + ask;
        if (!await _dialogs.ConfirmListAsync(ask, list, Strings.Get("Calibration_Apply")))
            return;
        Apply(changes);
    }

    /// <summary>An import's changes: the base rows in one save of the table, then the defaults' Ba.</summary>
    internal void Apply(IReadOnlyList<Bnp1CheckChange> changes)
    {
        try
        {
            var rows = changes.Where(c => c.Row is not null).Select(c => c.Row!).ToList();
            if (rows.Count > 0) Table.Save(rows);
            _store.SetDefaults(changes.Where(c => c.NewBa is not null)
                .Select(c => (c.Powder, c.Row?.Base ?? _store.Default(c.Powder)?.Base ?? c.OldBase, c.NewBa)).ToList());
            if (rows.Count > 0) _store.BaseTableChanged();
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Error = Strings.Format("UserDb_Failed", x.Message);
        }
        Reload();
    }

    /// <summary>Where a row's base comes from, in words, and the tip (with the table's note).</summary>
    internal static (string Text, string Tip) BaseWords(Bnp1ListRow row)
    {
        if (row.Own is not null) return (Strings.Get("Bnp1List_Yours"), Strings.Get("Bnp1List_Yours"));
        var c = row.BaseChoice;
        string text = c switch
        {
            null when row.Shown is not null => SourceWords(row.Shown),
            null or { From: Bnp1BaseFrom.Guess } => Strings.Get("Bnp1List_BaseGuessed"),
            { From: Bnp1BaseFrom.Unverified } => Strings.Get("Bnp1List_BaseUnverified"),
            { From: Bnp1BaseFrom.Parent, Parent: { } p } => Strings.Format("Bnp1List_BaseParent", p.Name),
            { Row: { Note: Bnp1BaseTable.UnverifiedNote } } => Strings.Get("Bnp1List_BaseUnverified"),
            { Row: { Source: Bnp1BaseTable.BookSource } } => Unbracket(Strings.Get("Label_Bnp1SourceBook")),
            { Row: { } r } => r.Source,
            _ => "",
        };
        var note = c?.Row?.Note is { Length: > 0 } n && n != Bnp1BaseTable.UnverifiedNote ? n : "";
        return (text, note.Length > 0 ? text + ": " + note : text);
    }

    /// <summary>A stored Ba (1/(s·at)) in the book's 1/(s·bar), 5 decimals, as the Ba box shows it.</summary>
    internal static string Show(double ba) => FieldCatalog.ShowConstant(Bnp1Book.ToBookBa(ba), CultureInfo.InvariantCulture);

    /// <summary>Where an entry comes from, in words: "Yours", "Fitted", "Hodgdon load data" … "Kolbe's book less 3%".</summary>
    public static string SourceWords(Bnp1Entry e) => e.Source switch
    {
        "user" => Strings.Get("Bnp1List_Yours"),
        "fitted" => Unbracket(Strings.Get("Label_Bnp1SourceFitted")),
        Bnp1Entry.EditedSource => Unbracket(Strings.Get("Label_Bnp1SourceEdited")),
        Bnp1Entry.BookSource => Unbracket(Strings.Get("Label_Bnp1SourceBook")),
        Bnp1Entry.BookLessSource => Unbracket(Strings.Get("Label_Bnp1SourceBookLess")),
        Bnp1Entry.HodgdonSource => Unbracket(Strings.Get("Label_Bnp1SourceHodgdon")),
        Bnp1Entry.VihtavuoriSource => Unbracket(Strings.Get("Label_Bnp1SourceVihtavuori")),
        Bnp1Entry.LymanSource => Unbracket(Strings.Get("Label_Bnp1SourceLyman")),
        Bnp1Entry.AlliantSource => Unbracket(Strings.Get("Label_Bnp1SourceAlliant")),
        Bnp1Entry.WesternSource => Unbracket(Strings.Get("Label_Bnp1SourceWestern")),
        Bnp1Entry.ExplosiaSource => Unbracket(Strings.Get("Label_Bnp1SourceExplosia")),
        Bnp1Entry.AdiSource => Unbracket(Strings.Get("Label_Bnp1SourceAdi")),
        Bnp1Entry.ReloadSwissSource => Unbracket(Strings.Get("Label_Bnp1SourceReloadSwiss")),
        Bnp1Entry.VectanSource => Unbracket(Strings.Get("Label_Bnp1SourceVectan")),
        Bnp1Entry.SomchemSource => Unbracket(Strings.Get("Label_Bnp1SourceSomchem")),
        Bnp1Entry.RwsSource => Unbracket(Strings.Get("Label_Bnp1SourceRws")),
        Bnp1Entry.ShootersWorldSource => Unbracket(Strings.Get("Label_Bnp1SourceShootersWorld")),
        _ => Strings.Get("Bnp1List_Yours"),   // any other own entry the user saved
    };

    /// <summary>The Ba box's "(fitted)" note as a word for the list: without its brackets, first letter capitalised.</summary>
    internal static string Unbracket(string note)
    {
        var t = note.Trim();
        if (t.Length >= 2 && t[0] is '(' or '（' && t[^1] is ')' or '）') t = t[1..^1].Trim();
        return t.Length == 0 ? t : char.ToUpper(t[0], CultureInfo.CurrentUICulture) + t[1..];
    }
}
