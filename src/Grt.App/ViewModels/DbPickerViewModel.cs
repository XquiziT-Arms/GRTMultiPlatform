// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>Search one DB table (caliber, projectile or propellant) by maker, name or caliber text. The list is
/// rolled up by maker: one row per maker, opened and closed by <see cref="Toggle"/>. With no search text every maker starts closed;
/// while searching every maker with a hit is open. Makers that differ only in case ("WildCat", "Wildcat") are one maker.
/// Tab 0 lists GRT's DB with the user's own entries (UserDb), as GRT does; Tab 1 the user's only. Calibers are not
/// rolled up: one flat list by name with GRT's Caliber Database columns.</summary>
/// <remarks>The same view model drives GRT's Caliber / Projectile / Propellant Database windows (Extras): <see
/// cref="IsStandalone"/> then, with the database's title, a Close button instead of Apply, and the list follows writes made
/// elsewhere (UserDb.Changed, e.g. a caliber saved in the Cartridge Designer).</remarks>
public sealed partial class DbPickerViewModel : ObservableObject
{
    readonly Func<string, IReadOnlyList<DbItem>> _grt;
    readonly UserDb? _user;
    readonly string _table;
    readonly IDialogs? _dialogs;
    readonly Func<UnitSet>? _units;
    readonly ReloadingDb? _db;
    readonly HashSet<string> _open = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The whole table: a rolled-up list has to show every maker, not only those in the first rows.
    /// Without dialogs the user's entries are listed but can't be changed.</summary>
    public DbPickerViewModel(ReloadingDb db, UserDb user, string table, IDialogs? dialogs = null, Func<UnitSet>? units = null,
        DbFilterPrefs? filterPrefs = null)
        : this(t => db.Search(table, t, int.MaxValue), user, table, TitleFor(table), dialogs, units, db, filterPrefs) { }

    public DbPickerViewModel(Func<string, IReadOnlyList<DbItem>> search, string title) : this(search, null, "", title) { }

    public DbPickerViewModel(Func<string, IReadOnlyList<DbItem>> grt, UserDb? user, string table, string title,
        IDialogs? dialogs = null, Func<UnitSet>? units = null, ReloadingDb? db = null, DbFilterPrefs? filterPrefs = null)
    {
        FilterPrefs = filterPrefs;
        _grt = grt;
        _user = user;
        _table = table;
        _dialogs = dialogs;
        _units = units;
        _db = db;
        _title = title;
        if (_user != null && _table.Length > 0) _user.Changed += OnUserChanged;
        Refresh();
    }

    /// <summary>The Caliber / Projectile / Propellant picker or database window; the caliber one offers the Cartridge
    /// Designer for New, Edit and "Edit in Cartridge-Designer.." (a new caliber, or one designer per entry). With Edit
    /// database on, the first tab's designer changes Gordon's own entry (its own window, apart from one that makes a
    /// copy).</summary>
    public static DbPickerViewModel Create(ReloadingDb db, UserDb user, string table, IDialogs dialogs, Func<UnitSet> units,
        bool standalone = false, DbEditMode? edit = null, Action<UnitSet>? setUnits = null, KolbeCurve? kolbe = null,
        DbFilterPrefs? filterPrefs = null)
    {
        DbPickerViewModel? self = null;
        return self = new(db, user, table, dialogs, units, filterPrefs)
        {
            IsStandalone = standalone,
            Edit = edit,
            Kolbe = table == "propellant" ? kolbe : null,
            DesignCaliber = table != "caliber" ? null : item =>
            {
                var gordons = item is { User: null } && self!.OnGrtTab;
                dialogs.ShowCartridgeDesigner(
                    item == null ? new object()
                        : gordons ? "gordons:" + item.Id
                        : "db:" + DbEntry.RowKey("caliber", item.User ?? db.Entry("caliber", item.Id)),
                    () =>
                    {
                        var d = item == null ? CartridgeDesignerViewModel.ForNewDb(db, user, dialogs, units, setUnits)
                            : gordons ? CartridgeDesignerViewModel.ForGordons(item, db, user, dialogs, units, edit!, setUnits)
                            : CartridgeDesignerViewModel.ForDb(item, db, user, dialogs, units, setUnits);
                        if (self!.DrawingKind != DrawingKind.Cartridge) d.OpenOnChamber();   // GRT: cdiaTabs.Value = 1
                        return d;
                    });
            },
        };
    }

    /// <summary>A write to the user's file from anywhere (this window, another one, the designer) re-reads this
    /// table's list, keeping the selected entry when it is still there.</summary>
    void OnUserChanged(string table)
    {
        if (table != _table) return;
        _total = null;
        Refresh(Selected?.User);
    }

    /// <summary>The window closed: stop following the user's file.</summary>
    public void Detach()
    {
        if (_user != null) _user.Changed -= OnUserChanged;
        if (_edit != null)
        {
            _edit.PropertyChanged -= OnEditModeChanged;
            _edit.Edited -= OnGordonsEdited;
        }
        if (_kolbe != null)
        {
            _kolbe.Changed -= RefreshChartPowder;
            _kolbe.Dispose();
        }
        ChartPowder = null;
        Details = null;   // the window is gone: its pictures too
    }

    static string TitleFor(string table) => table is "caliber" or "projectile" or "propellant"
        ? Strings.Get("Picker_Title_" + table)
        : throw new ArgumentException($"no DB picker for '{table}'", nameof(table));

    readonly string _title;

    /// <summary>GRT's database title ("Caliber Database") when standalone; the picker's "Choose a caliber" otherwise.
    /// "(editing)" added while Edit database is on.</summary>
    public string Title => (IsStandalone ? Strings.Get("Db_Title_" + _table) : _title) + EditingSuffix;

    /// <summary>The first tab's header, with "(editing)" while Edit database is on (never on unnoticed).</summary>
    public string GrtTabText => Strings.Get("Picker_Tab_Grt") + EditingSuffix;

    string EditingSuffix => IsEditing ? " " + Strings.Get("DbEdit_Editing") : "";

    /// <summary>Opened from Extras (a database window, nothing to apply to) rather than from a load's picker.</summary>
    public bool IsStandalone { get; init; }
    public bool IsPicker => !IsStandalone;

    /// <summary>GRT's count line under the list ("568 Calibers"): every entry of the table, GRT's and the user's,
    /// whatever is searched, filtered or on the tab, as GRT's Update_ItemCount (count of the rows not deleted, hidden
    /// powders left out). Counted once, again only after a write to the user's file.</summary>
    public string CountText => _table.Length == 0 ? "" : Strings.Format("Db_Count_" + _table, _total ??= CountAll());

    int? _total;

    int CountAll() => _grt("").Count + (_user == null ? 0 : _user.Search(_table, "").Count);

    /// <summary>The display units of the details pane and the caliber drawing.</summary>
    public UnitSet Units => _units?.Invoke() ?? UnitSet.Metric;

    /// <summary>The selected entry as a scratch load (the caliber drawing, the propellant chart read it) with its
    /// values as GRT's input fields; null without a selection or when the entry can't be read.</summary>
    [ObservableProperty] EntryEditorViewModel? _details;

    // Each selection builds a new details panel; the old one's pictures are freed once the view has the new one
    partial void OnDetailsChanged(EntryEditorViewModel? oldValue, EntryEditorViewModel? newValue) => oldValue?.Dispose();
    [ObservableProperty] IReadOnlyList<DetailRow> _detailRows = [];

    /// <summary>The selected caliber as the Cartridge Designer's scratch load (its caliberfile section), for GRT's
    /// cartridge drawing in the details; null for the other tables.</summary>
    [ObservableProperty] LoadDocument? _drawing;

    /// <summary>The selected entry's description (GRT's descr), "" without one.</summary>
    [ObservableProperty] string _description = "";

    public bool IsPropellant => _table == "propellant";

    /// <summary>The details pane has a picture above the values: the caliber drawing, the propellant's burn rate chart.</summary>
    public bool HasPicture => IsCaliber || IsPropellant;

    /// <summary>GRT's view pane tabs (cdiaTabs): 0 the cartridge, 1 the chamber. It stays as the
    /// selection changes; New, Edit and the designer follow it.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DrawingKind))] int _drawingIndex;

    public DrawingKind DrawingKind => DrawingIndex == 1 ? DrawingKind.ChamberPanel : DrawingKind.Cartridge;

    /// <summary>The selected value row; a chamber row's dimension is framed in the drawing.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SelectedColumn))] DetailRow? _selectedDetail;

    public string? SelectedColumn => SelectedDetail?.Column;

    /// <summary>A clicked dimension: its value row, or null when the pane lists none for it.</summary>
    public DetailRow? SelectColumn(string column) =>
        SelectedDetail = DetailRows.FirstOrDefault(r => r.Column == column);

    IReadOnlyList<DetailRow> _cartridgeDetails = [], _chamberDetails = [];

    partial void OnDrawingIndexChanged(int value) => ShowDetails();

    /// <summary>GRT's propellant view tabs: 0 the vivacity chart, 1 the Picture, 2 the Detail picture. It stays as
    /// the selection changes.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsChart), nameof(ShowsPhoto), nameof(ShowsNoKolbeBa))] int _propellantTab;

    public bool ShowsChart => IsPropellant && PropellantTab == 0;
    public bool ShowsPhoto => IsPropellant && PropellantTab > 0;

    partial void OnPropellantTabChanged(int value) => ShowPhoto();

    /// <summary>The model in use and Kolbe's powder values, for the vivacity chart; null (tests, the other tables) always
    /// draws Gordon's curve.</summary>
    public KolbeCurve? Kolbe
    {
        get => _kolbe;
        init
        {
            _kolbe = value;
            if (value == null) return;
            value.Changed += RefreshChartPowder;
            RefreshChartPowder();
        }
    }
    readonly KolbeCurve? _kolbe;

    /// <summary>The selected powder's Kolbe values while Kolbe's model is in use: the vivacity chart then draws Kolbe's
    /// curve, as the results' chart does. Null in Gordon's model.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowsNoKolbeBa))] Bnp1PowderViewModel? _chartPowder;

    /// <summary>Kolbe's model is in use and the powder has no Ba yet (the first calculation sets it): no curve, and a
    /// line says why.</summary>
    public bool ShowsNoKolbeBa => ShowsChart && ChartPowder is { ChartBa: null };

    void RefreshChartPowder()
    {
        ChartPowder = _kolbe is { IsOn: true } kolbe && Details is { } details ? kolbe.For(details.Document) : null;
        ShowValues();
    }

    /// <summary>The selected entry's values. In Kolbe's model a propellant shows Kolbe's (base, Ba, γ and
    /// n, force and the matching Qex) in place of the ones only Gordon's model reads; with Compare on, both.</summary>
    void ShowValues()
    {
        if (Details is not { } details) return;
        if (ChartPowder is not { } kolbe) _cartridgeDetails = details.Fields.Select(DetailRow.From).ToList();
        else
        {
            var rows = new List<DetailRow>();
            int at = -1;
            foreach (var f in details.Fields)
            {
                bool gordons = GridRows.GordonsPowderValues.Contains(f.Def.Name);
                if (gordons && at < 0) at = rows.Count;
                if (!gordons || _kolbe!.Compares) rows.Add(DetailRow.From(f));
            }
            rows.InsertRange(at < 0 ? rows.Count : at, DetailRow.Kolbe(kolbe));
            _cartridgeDetails = rows;
        }
        ShowDetails();
    }

    // the load's own panel follows the load: its first Ba can come while the window is open
    partial void OnChartPowderChanged(Bnp1PowderViewModel? oldValue, Bnp1PowderViewModel? newValue)
    {
        if (oldValue != null) oldValue.PropertyChanged -= OnChartPowderValue;
        if (newValue != null) newValue.PropertyChanged += OnChartPowderValue;
    }

    void OnChartPowderValue(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Bnp1PowderViewModel.ChartBa)) OnPropertyChanged(nameof(ShowsNoKolbeBa));
        if (e.PropertyName is nameof(Bnp1PowderViewModel.ChartBa) or nameof(Bnp1PowderViewModel.BaText)
            or nameof(Bnp1PowderViewModel.BaseIndex) or nameof(Bnp1PowderViewModel.SourceNote)) ShowValues();
    }

    void ShowPhoto()
    {
        if (Details?.Photos is { } p && PropellantTab > 0) p.Index = PropellantTab - 1;
    }

    Dictionary<string, string>? _imageNames;

    /// <summary>The name of a propellant's Picture for GRT's picture icon in the list ("Hodgdon H4831 S.jpg"):
    /// the user's own nested picture, else GRT's DB picture its imageUuid names; null when it has none (or the uuid
    /// points at a picture missing from the DB).</summary>
    string? PictureName(DbItem item)
    {
        if (item.Image.Length == 0) return null;
        if (item.User?.Child(PropellantPhoto.Picture) is { } own)
            return own.Get("name") is { Length: > 0 } n ? n : $"{item.Maker} {item.Name} S.jpg".Trim();
        if (_imageNames == null)
        {
            _imageNames = new(StringComparer.Ordinal);
            foreach (var (uuid, name) in _db?.Images() ?? []) _imageNames.TryAdd(uuid, name);
        }
        return _imageNames.TryGetValue(item.Image, out var found) ? found : null;
    }

    /// <summary>Opens a propellant row's Picture in the system viewer (PropellantPhotosViewModel.Show).</summary>
    internal Func<string, bool>? PictureOpener { get; set; }

    /// <summary>A click on a propellant row's picture icon opens its Picture, as GRT's
    /// list icons link to the .jpg's.</summary>
    public async Task OpenPictureAsync(PickerRow row)
    {
        if (row.Picture == null || row.Item is not { } item) return;
        UserEntry entry;
        try
        {
            if ((item.User ?? _db?.Entry(_table, item.Id)) is not { } e) return;
            entry = e;
        }
        catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return;   // an unreadable row has no picture to open
        }
        using var photos = new PropellantPhotosViewModel(entry, _db, _dialogs);
        if (PictureOpener != null) photos.Opener = PictureOpener;
        await photos.ShowCommand.ExecuteAsync(null);
    }

    void ShowDetails()
    {
        SelectedDetail = null;
        DetailRows = DrawingKind != DrawingKind.Cartridge ? _chamberDetails : _cartridgeDetails;
    }

    partial void OnSelectedChanged(DbItem? value)
    {
        Details = null;
        ChartPowder = null;
        _cartridgeDetails = _chamberDetails = [];
        ShowDetails();
        Drawing = null;
        Description = "";
        if (value == null || _table.Length == 0) return;
        try
        {
            if ((value.User ?? _db?.Entry(_table, value.Id)) is not { } entry) return;
            var details = new EntryEditorViewModel(_table, entry, () => Units, "", _db, _dialogs);
            Details = details;
            RefreshChartPowder();
            ShowPhoto();
            if (IsCaliber)
            {
                var design = new CaliberDesign(entry);
                Drawing = design.Document;
                _chamberDetails = DetailRow.Chamber(design, Units);
            }
            ShowDetails();
            Description = entry.Get("descr").Trim();
        }
        catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or FormatException)
        {
            // an unreadable row has no details; it can still be listed and picked
        }
    }

    /// <summary>The caliber list: flat, by name, with the CaliberInfo columns.</summary>
    public bool IsCaliber => _table == "caliber";

    /// <summary>The GRT DB table shown ("caliber", "projectile", "propellant"; "" for a plain search list).</summary>
    public string Table => _table;

    /// <summary>0: GRT Database (the main DB and the user's entries together, as GRT lists them); 1: User Database only.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewCommand), nameof(EditCommand), nameof(DeleteCommand))]
    int _tab;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChoose), nameof(CanDesign))]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand), nameof(EditCommand), nameof(DeleteCommand), nameof(ExportSelectedCommand))]
    DbItem? _selected;

    /// <summary>Why the user file can't be read (its entries are then not listed and can't be changed), or null.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewCommand), nameof(CopyCommand), nameof(EditCommand), nameof(DeleteCommand),
        nameof(ImportCommand), nameof(ExportAllCommand), nameof(ExportSelectedCommand))]
    string? _userError;

    [ObservableProperty] string _searchText = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText), nameof(ListedText))]
    [NotifyCanExecuteChangedFor(nameof(SetLinkCommand), nameof(RemoveSuffixCommand), nameof(MoveListedToGordonsCommand))]
    IReadOnlyList<DbItem> _results = [];
    [ObservableProperty] IReadOnlyList<PickerRow> _rows = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChoose), nameof(CanDesign))]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand), nameof(EditCommand), nameof(DeleteCommand), nameof(ExportSelectedCommand))]
    PickerRow? _selectedRow;

    /// <summary>Every row selected in the window (Ctrl+click, Shift+click, Shift+Up/Down);
    /// <see cref="SelectedRow"/> is the one of them the details show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChoose), nameof(CanDesign))]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand), nameof(EditCommand), nameof(DeleteCommand))]
    IReadOnlyList<PickerRow> _selectedRows = [];

    partial void OnSelectedRowsChanged(IReadOnlyList<PickerRow> value) => NotifyEditCommands();

    /// <summary>More than one row is selected: Copy, Delete, Export selected and Move / Copy to Gordon's side take them
    /// all; what needs one entry (Edit, the designer, Use in the load) is off. Rows of a list since rebuilt don't count.</summary>
    public bool IsMulti => SelectedRows.Count > 1 && SelectedRow is { } row && SelectedRows.Any(r => ReferenceEquals(r, row));

    /// <summary>The group row selected on its own, or null.</summary>
    PickerRow? SelectedGroup => !IsMulti && SelectedRow is { IsMaker: true } g ? g : null;

    public bool CanChoose => Selected != null && !IsMulti;

    /// <summary>Opens a caliber in the Cartridge Designer (null: a new caliber); set for the caliber picker and window.
    /// The window runs it on <see cref="DesignRequested"/>, after closing itself when it is a modal picker.</summary>
    public Action<DbItem?>? DesignCaliber { get; init; }

    public bool CanDesign => IsCaliber && DesignCaliber != null && Selected != null && !IsMulti;

    /// <summary>New / Edit / "Edit in Cartridge-Designer.." of a caliber: the designer is to open on this entry
    /// (null: a new caliber). Calibers are edited only there (no second caliber editor).</summary>
    public event Action<DbItem?>? DesignRequested;

    bool DesignsCalibers => IsCaliber && DesignCaliber != null;

    /// <summary>Whether Edit is offered: a caliber is edited only in the Cartridge Designer.</summary>
    public bool HasEdit => !DesignsCalibers;

    [RelayCommand]
    void Design()
    {
        if (CanDesign) DesignRequested?.Invoke(Selected);
    }

    /// <summary>A double click in the database window: edit a user entry, open a built-in caliber in the designer.</summary>
    public void Open()
    {
        if (EditCommand.CanExecute(null)) EditCommand.Execute(null);
        else if (CanDesign) DesignRequested?.Invoke(Selected);
    }

    partial void OnSearchTextChanged(string value)
    {
        _open.Clear();
        Refresh(null, filters: false);
    }

    partial void OnTabChanged(int value)
    {
        Refresh();
        NotifyEditCommands();
    }

    partial void OnUserErrorChanged(string? value) => NotifyEditCommands();

    /// <summary>Re-reads the user file and rebuilds the list. <paramref name="select"/>: a user entry to open
    /// its maker for and select.</summary>
    public void Refresh(UserEntry? select = null) => Refresh(select, filters: true);

    /// <summary><paramref name="filters"/>: the entries may have changed, so the column filters list their groups again;
    /// not while only the search or a filter changes.</summary>
    void Refresh(UserEntry? select, bool filters)
    {
        var whole = filters ? LoadFilters(0) : null;
        UserError = _user == null || _table.Length == 0 || _user.Error(_table) is not { } err
            ? null : Strings.Format("UserDb_Failed", err);
        Results = Find(SearchText, whole);
        if (SearchText.Trim().Length > 0) foreach (var r in Results) OpenTo(r);
        var hit = select == null ? null : Results.FirstOrDefault(r => r.User?.SameAs(select) == true);
        if (hit != null) OpenTo(hit);
        BuildRows();
        if (hit != null) SelectedRow = Rows.FirstOrDefault(r => r.Item == hit);
    }

    /// <summary>Opens the maker of the entry with this identity (the load's current one) and selects it, so the
    /// picker opens where the load is; nothing changes when it isn't listed.
    /// When several entries share it (a user entry and GRT's), the first one <paramref name="prefer"/> accepts wins.</summary>
    public void SelectCurrent(string maker, string name, string lot, Func<DbItem, bool>? prefer = null)
    {
        var key = DbEntry.Key(_table, maker, name, lot);
        var hits = Results.Where(r => DbEntry.Key(_table, r.Maker, r.Name, r.LotId) == key).ToList();
        var hit = (prefer == null ? null : hits.FirstOrDefault(prefer)) ?? hits.FirstOrDefault();
        if (hit == null) return;
        OpenTo(hit);
        BuildRows();
        SelectedRow = Rows.FirstOrDefault(r => r.Item == hit);
        OpensAtMatch = true;
    }

    /// <summary>The load's "Show similar": the list searched on its name; a near match when anything is listed.</summary>
    public void SearchSimilar(string text)
    {
        SearchText = text;
        OpensAtMatch = Results.Count > 0;
    }

    /// <summary>The picker was opened from a filled load section and found its entry
    /// (<see cref="SelectCurrent"/>) or similar ones (<see cref="SearchSimilar"/>), so the window focuses the list
    /// as before; otherwise the cursor goes to the search field.</summary>
    public bool OpensAtMatch { get; private set; }

    /// <param name="whole">The empty search's list when already in hand (the table is read once).</param>
    IReadOnlyList<DbItem> Find(string text, IReadOnlyList<DbItem>? whole = null)
    {
        var all = whole != null && DbSearch.Words(text).Length == 0 ? whole : FindAll(text);
        if (ColumnFilters.Any(f => f.IsActive)) all = all.Where(i => ColumnFilters.All(f => f.Accepts(i))).ToList();
        return HasDiameterFilter && OnlyDiameter
            ? all.Where(i => i.Bullet is { } b && Math.Abs(b.Diameter - DiameterFilter) <= DiameterTolerance + 1e-9).ToList()
            : all;
    }

    IReadOnlyList<DbItem> FindAll(string text)
    {
        IReadOnlyList<DbItem> user = _user == null || _table.Length == 0 ? [] : _user.Search(_table, text);
        IReadOnlyList<DbItem> grt = Tab == 1 ? [] : _grt(text);
        // the whole table is in hand: GRT's count line needs no second query
        if (Tab == 0 && DbSearch.Words(text).Length == 0) _total = grt.Count + user.Count;
        if (IsCaliber)
            return (Tab == 1 ? user : grt.Concat(user))
                .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Maker, StringComparer.OrdinalIgnoreCase)
                .ToList();
        if (Tab == 1) return user;
        if (user.Count == 0) return grt;
        return grt.Concat(user)
            .OrderBy(i => i.Maker, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.LotId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Selecting a maker row only selects it (arrowing through the list opens nothing), and it
    /// can't be chosen; selecting an item makes it the choice.</summary>
    partial void OnSelectedRowChanged(PickerRow? value)
    {
        Selected = value?.Item;
        NotifyEditCommands();
    }

    /// <summary>Opens a closed maker or closes an open one; the maker's row stays selected.</summary>
    public void Toggle(PickerRow row)
    {
        if (!row.IsMaker) return;
        var key = row.Level == 0 ? row.Maker : GroupKey(row.Maker, row.Group);
        if (!_open.Remove(key)) _open.Add(key);
        BuildRows();
        SelectedRow = Rows.FirstOrDefault(r => r.IsMaker && r.Level == row.Level
            && string.Equals(r.Maker, row.Maker, StringComparison.OrdinalIgnoreCase) && r.Group == row.Group);
    }

    /// <summary>Opens the maker (and for a projectile its caliber) an entry is listed under.</summary>
    void OpenTo(DbItem item)
    {
        _open.Add(item.Maker);
        if (IsProjectile) _open.Add(GroupKey(item.Maker, CaliberGroup(item)));
    }

    static string GroupKey(string maker, string group) => maker + "\u001f" + group;

    /// <summary>A projectile's caliber level: its ∅ Caliber in inch as GRT shows it (#.000), else its diameter in inch.</summary>
    static string CaliberGroup(DbItem item)
    {
        var inch = GrtLoad.Val(item.Caliber.Trim());
        if (inch <= 0 && item.Bullet is { Diameter: > 0 } b) inch = b.Diameter / 25.4;
        return inch > 0 ? inch.ToString("0.000", CultureInfo.InvariantCulture) : "?";
    }

    public bool IsProjectile => _table == "projectile";

    // GRT's header sort (Event_HeaderPressed / mOrderBy): a column's first click sorts ▲, the next ▼.

    /// <summary>The columns each table sorts by, with their header text.</summary>
    static readonly Dictionary<string, (string Header, Func<DbItem, object> Key)> SortColumns = new()
    {
        ["maker"] = ("Db_Col_Maker", i => i.Maker),
        ["name"] = ("Db_Col_Product", i => i.Info?.Label ?? i.Name),
        ["caliber"] = ("Db_Col_Caliber", i => GrtLoad.Val(i.Caliber.Trim())),
        ["dia"] = ("Db_Col_Diameter", i => i.Bullet?.Diameter ?? 0),
        ["grain"] = ("Db_Col_Grain", i => i.Bullet?.Grain ?? 0),
        ["g1"] = ("Db_Col_G1", i => i.Bullet?.G1 ?? 0),
        ["g7"] = ("Db_Col_G7", i => i.Bullet?.G7 ?? 0),
        ["ubcs"] = ("Db_Col_Ubcs", i => i.Bullet?.Ubcs ?? ""),
        ["lot"] = ("Db_Col_Lot", i => i.LotId),
        ["created"] = ("Db_Col_Created", i => i.Bullet?.Created ?? i.Info?.Date ?? ""),
        ["changed"] = ("Db_Col_Changed", i => i.Bullet?.Changed ?? i.Info?.Changed ?? ""),
        ["org"] = ("Picker_Col_Org", i => i.Info?.Org ?? ""),
        ["type"] = ("Picker_Col_Type", i => i.Info?.Type ?? ""),
        ["origin"] = ("Picker_Col_Origin", i => i.Info?.Origin ?? ""),
    };

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Headers))] string? _sortColumn;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Headers))] bool _sortDescending;

    /// <summary>Each sortable column's header text, with ▲ / ▼ on the sorted one.</summary>
    public IReadOnlyDictionary<string, string> Headers => SortColumns.ToDictionary(c => c.Key,
        c => Strings.Get((IsCaliber ? CaliberHeaders : IsPropellant ? PropellantHeaders : null)?.GetValueOrDefault(c.Key)
                         ?? c.Value.Header)
             + (c.Key != SortColumn ? "" : SortDescending ? " ▼" : " ▲"));

    static readonly Dictionary<string, string> CaliberHeaders = new()
    {
        ["name"] = "Picker_Col_Name", ["created"] = "Picker_Col_Date", ["changed"] = "Picker_Col_Changed",
    };

    /// <summary>GRT's propellant field name over the lot column.</summary>
    static readonly Dictionary<string, string> PropellantHeaders = new() { ["lot"] = "Field_propellant_lotid" };

    [RelayCommand]
    void Sort(string column)
    {
        if (!SortColumns.ContainsKey(column)) return;
        SortDescending = column == SortColumn && !SortDescending;
        SortColumn = column;
        var selected = Selected;
        BuildRows();
        if (selected != null) SelectedRow = Rows.FirstOrDefault(r => r.Item == selected);
    }

    /// <summary>The entries of one group in the header's order; unsorted, projectiles keep GRT's "order by mname,
    /// gdia, gmass" and the others the list's own order.</summary>
    IEnumerable<DbItem> Sorted(IEnumerable<DbItem> items)
    {
        if (SortColumn is { } c && SortColumns.TryGetValue(c, out var col))
            return SortDescending ? items.OrderByDescending(col.Key, KeyComparer.Instance) : items.OrderBy(col.Key, KeyComparer.Instance);
        return IsProjectile
            ? items.OrderBy(i => i.Bullet?.Diameter ?? 0).ThenBy(i => i.Bullet?.Grain ?? 0)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            : items;
    }

    /// <summary>Numbers by value, text case-insensitively.</summary>
    sealed class KeyComparer : IComparer<object>
    {
        public static readonly KeyComparer Instance = new();
        public int Compare(object? x, object? y) => x is double a && y is double b
            ? a.CompareTo(b)
            : StringComparer.OrdinalIgnoreCase.Compare(Convert.ToString(x, CultureInfo.InvariantCulture),
                Convert.ToString(y, CultureInfo.InvariantCulture));
    }

    // GRT's diameter pre-filter: a projectile picked for a load lists the bullets of the load's diameter first.

    /// <summary>The tolerance: ±0.03 mm keeps one nominal bullet diameter (.308 = 7.82 mm, .311 = 7.90 mm apart).</summary>
    public const double DiameterTolerance = 0.03;

    /// <summary>The load's projectile diameter in mm (0: no pre-filter, as in the standalone window).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDiameterFilter), nameof(DiameterFilterText))]
    double _diameterFilter;

    [ObservableProperty] bool _onlyDiameter;

    public bool HasDiameterFilter => IsProjectile && DiameterFilter > 0;

    /// <summary>In the load's diameter unit: "∅ 0.3380 in (±0.0012 in)" on an inch load, as its panel.</summary>
    public string DiameterFilterText
    {
        get
        {
            var unit = Units["Dbul", Quantity.Length];
            int places = CaliberRowViewModel.Decimals(unit);
            string Show(double mm) => unit.FromBase(mm / 1000).ToString(places == 0 ? "0" : "0." + new string('0', places),
                CultureInfo.InvariantCulture) + " " + global::Grt.App.Fields.FileUnits.Pretty(unit.Symbol);
            return Strings.Format("Db_OnlyDiameter", Show(DiameterFilter), Show(DiameterTolerance));
        }
    }

    partial void OnDiameterFilterChanged(double value)
    {
        if (OnlyDiameter != value > 0) OnlyDiameter = value > 0;
        else Refresh();
    }

    partial void OnOnlyDiameterChanged(bool value) => Refresh();

    // The caliber list filtered by its Org., Type and Origin columns.

    IReadOnlyList<ColumnFilterViewModel<DbItem>>? _columnFilters;

    /// <summary>The filters over the caliber list; the projectile list's
    /// Manufacturer, ∅ Caliber and Bullet weight, the propellant list's Manufacturer; none for other tables.</summary>
    public IReadOnlyList<ColumnFilterViewModel<DbItem>> ColumnFilters => _columnFilters ??=
        IsCaliber ?
        [
            Filter(0, "Picker_Col_Org", i => i.Info?.Org), Filter(1, "Picker_Col_Type", i => i.Info?.Type),
            Filter(2, "Picker_Col_Origin", i => i.Info?.Origin),
        ]
        : IsProjectile ?
        [
            Filter(0, "Db_Col_Maker", i => i.Maker),
            Filter(1, "Db_Col_Caliber", i => CaliberGroup(i) is var c && c != "?" ? c : "", CaliberText, GrtLoad.Val),
            Filter(2, "Ballistic_Weight", WeightKey, WeightText, GrtLoad.Val),
        ]
        : IsPropellant ? [Filter(0, "Db_Col_Maker", i => i.Maker)] : [];

    public bool HasColumnFilters => ColumnFilters.Count > 0;

    /// <summary>The app's kept filters (null: none kept, every opening starts at All). The filters
    /// are kept per table, so the same database opened from another place starts as it was left.</summary>
    public DbFilterPrefs? FilterPrefs { get; }

    /// <summary>The "Remember my settings" tick next to the filters, where the filters are kept.</summary>
    public bool HasRememberFilters => FilterPrefs != null && HasColumnFilters;

    ColumnFilterViewModel<DbItem> Filter(int index, string header, Func<DbItem, string?> value,
        Func<string, string>? name = null, Func<string, double>? order = null)
    {
        var filter = new ColumnFilterViewModel<DbItem>(header, i => value(i) ?? "", () =>
        {
            if (IsProjectile) LoadFilters(index + 1);
            Refresh(null, filters: false);
        }, name, order);
        if (FilterPrefs != null) filter.Keep(FilterPrefs, _table + "." + header);
        return filter;
    }

    /// <summary>The filters' groups, from <paramref name="from"/> on. A projectile's filters narrow each other in turn:
    /// the calibers offered are those of the ticked makers, the weights those of the ticked makers and calibers. Returns
    /// the whole list it read (null without filters), so the list needs no second query.</summary>
    IReadOnlyList<DbItem>? LoadFilters(int from)
    {
        if (ColumnFilters.Count == 0) return null;
        var whole = FindAll("");
        var all = whole;
        for (var i = 0; i < ColumnFilters.Count; i++)
        {
            if (i >= from) ColumnFilters[i].Load(all);
            if (IsProjectile && ColumnFilters[i].IsActive) all = all.Where(ColumnFilters[i].Accepts).ToList();
        }
        return whole;
    }

    /// <summary>A projectile's weight group: its grain to 0.1 gr, as the list shows it; blank without a weight.</summary>
    static string WeightKey(DbItem item) => item.Bullet is { Grain: > 0 } b ? b.GrainText : "";

    /// <summary>A weight group in the load's projectile mass unit: "168 gr", or "10.89 g" in Metric.</summary>
    string WeightText(string grain)
    {
        var unit = Units["mp", Quantity.Mass];
        var kg = GrtLoad.Val(grain) * UnitCatalog.Grain.Factor;
        return unit.FromBase(kg).ToString(unit == UnitCatalog.Grain ? "0.#" : "0.00", CultureInfo.InvariantCulture)
               + " " + unit.Label;
    }

    /// <summary>A caliber group (inch, #.000 as the tree) in the load's caliber unit: ".308 in" or "7.82 mm".</summary>
    string CaliberText(string inch)
    {
        var unit = Units["caliber", Quantity.Length];
        var m = GrtLoad.Val(inch) * UnitCatalog.Inch.Factor;
        return unit.FromBase(m).ToString(unit == UnitCatalog.Inch ? "0.000" : "0.00", CultureInfo.InvariantCulture)
               + " " + global::Grt.App.Fields.FileUnits.Pretty(unit.Symbol);
    }

    /// <summary>How many entries the search and the filters leave.</summary>
    public string ListedText => Strings.Format("Db_Listed", Results.Count);

    bool CanWrite() => _user != null && _dialogs != null && _units != null && _table.Length > 0 && UserError == null;
    /// <summary>New works on both tabs (the new entry shows on the user tab); Edit and Delete on any user entry.</summary>
    bool CanNew() => CanWrite() || (DesignsCalibers && _dialogs != null);
    bool CanEditSelected() => CanWrite() && Selected?.User != null && !IsMulti;
    /// <summary>One entry or several rows; a group on its own is not copied.</summary>
    bool CanCopy() => CanWrite() && SelectedGroup == null && Picks() is { Count: > 0 } p && (_db != null || p.All(i => i.User != null));
    bool CanExportSelected() => CanDelete() || CanWrite() && CanDeleteGordons();
    bool CanDelete() => CanWrite() && UserPicks().Count > 0;

    /// <summary>The listed entries the selection stands for: the selected entry, every listed entry under the selected
    /// group row (a maker, or a projectile maker's caliber; GRT deletes and exports a whole group), or those of all the
    /// selected rows, each once. With several rows selected an open group's own row stands for nothing: its entries are
    /// rows of their own, so Shift+Down across it never takes one that isn't highlighted.</summary>
    IReadOnlyList<DbItem> Picks()
    {
        if (!IsMulti && Selected is { } one) return [one];
        IEnumerable<PickerRow> rows = IsMulti ? SelectedRows.Where(r => !r.IsExpanded) : SelectedRow is { } row ? [row] : [];
        var items = new HashSet<DbItem>(ReferenceEqualityComparer.Instance);
        var groups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in rows)
            if (r.Item is { } item) items.Add(item);
            else groups.Add(r.Level == 0 ? r.Maker : GroupKey(r.Maker, r.Group));
        if (items.Count + groups.Count == 0) return [];
        return Results.Where(i => items.Contains(i) || groups.Count > 0
            && (groups.Contains(i.Maker) || IsProjectile && groups.Contains(GroupKey(i.Maker, CaliberGroup(i))))).ToList();
    }

    /// <summary>The question with the entries' names under it, the first ten.</summary>
    static string WithNames(string question, IReadOnlyList<string> names) =>
        question + "\n\n" + string.Join("\n", names.Take(10)) + (names.Count > 10 ? "\n…" : "");

    string GroupName(PickerRow g) => g.Level == 0 ? g.Maker : g.Maker + " " + g.Group;

    [RelayCommand(CanExecute = nameof(CanNew))]
    Task NewAsync() => Guard(async () =>
    {
        if (DesignsCalibers)
        {
            DesignRequested?.Invoke(null);
            return null;
        }
        if (await EditUniqueAsync(DbEntry.Blank(_table), Strings.Plain("Picker_New"), null) is not { } entry) return null;
        var added = _user!.Add(_table, entry);
        Tab = 1;   // only once added: a cancelled New stays where it was
        return added;
    });

    /// <summary>The editor's entry, asked again with the edits kept until its maker + name + lot is no other
    /// entry's, GRT's or the user's own (a user N550 with GRT's maker, name and date could never be
    /// picked, the list always opened on GRT's). Null when canceled.</summary>
    async Task<UserEntry?> EditUniqueAsync(UserEntry entry, string title, UserEntry? old)
    {
        while (true)
        {
            using var editor = new EntryEditorViewModel(_table, entry, _units!, title, _db, _dialogs);
            if (!await _dialogs!.EditEntryAsync(editor)) return null;
            entry = editor.Result();
            var name = entry.Get(DbEntry.NameColumn(_table));
            var key = DbEntry.RowKey(_table, entry);
            var taken = _user!.Entries(_table).Where(e => old == null || !e.SameAs(old)).Select(e => DbEntry.RowKey(_table, e))
                .Concat(_grt(name).Select(i => DbEntry.RowKey(_table, i.Maker, i.Name, i.LotId)));
            if (!taken.Contains(key)) return entry;
            await _dialogs.ShowErrorAsync(Strings.Format("Db_DuplicateEntry", name));
        }
    }

    /// <summary>Any entry, GRT's included, into the user's database as "… Copy1"; several selected ones in one write.
    /// A cartridge copied from Gordon's side leaves its Description/Note behind (users keep their own notes
    /// there and had to delete the database's first).</summary>
    [RelayCommand(CanExecute = nameof(CanCopy))]
    Task CopyAsync() => Guard(() =>
    {
        var added = _user!.AddCopies(_table, Picks().Select(i => i.User ?? WithoutNote(_db!.Entry(_table, i.Id))).ToList());
        Tab = 1;
        return Task.FromResult<UserEntry?>(added[0]);
    });

    UserEntry WithoutNote(UserEntry entry) => _table == "caliber" ? entry.With("descr", "") : entry;

    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    Task EditAsync() => Guard(async () =>
    {
        if (DesignsCalibers)
        {
            DesignRequested?.Invoke(Selected);
            return null;
        }
        var old = Selected!.User!;
        if (await EditUniqueAsync(old, Strings.Plain("Picker_Edit"), old) is not { } edited) return null;
        try
        {
            return _user!.Update(_table, old, edited);
        }
        catch (UserEntryGoneException)
        {
            return await _dialogs!.ConfirmAsync(Strings.Get("UserDb_Gone"), Strings.Get("Editor_Save"))
                ? _user!.Add(_table, edited)
                : null;
        }
    });

    [RelayCommand(CanExecute = nameof(CanDelete))]
    Task DeleteAsync() => Guard(async () =>
    {
        var entries = UserPicks();
        if (SelectedGroup is { } group)
        {
            if (await _dialogs!.ConfirmAsync(Strings.Format("Db_ConfirmDeleteGroup", GroupName(group), entries.Count), Strings.Get("Picker_Delete")))
                _user!.DeleteMany(_table, entries);   // one write, so the backup holds the whole group
            return null;
        }
        var names = Names(entries);
        if (await _dialogs!.ConfirmAsync(names is [var name] ? Strings.Format("UserDb_ConfirmDelete", name)
                : WithNames(Strings.Format("Db_ConfirmDeleteSelected", names.Count), names), Strings.Get("Picker_Delete")))
            _user!.DeleteMany(_table, entries);
        return null;
    });

    // Edit database. With Extras ▸ Edit database… on and GMP running from the plain
    // files in the user folder, the first tab moves or copies user entries to Gordon's side and edits or deletes
    // Gordon's entries (GordonsSide); after each write the DB is reloaded in place, so every window lists the change.

    DbEditMode? _edit;

    /// <summary>The app's Edit database switch (the Database windows and a load's pickers); null in tests and the gun editor.</summary>
    public DbEditMode? Edit
    {
        get => _edit;
        init
        {
            _edit = value;
            if (value == null) return;
            value.PropertyChanged += OnEditModeChanged;
            value.Edited += OnGordonsEdited;
            if (value.On && Gordons() == null) value.On = false;   // an encrypted .db: the mode can't be on
            EditModeChanged();
        }
    }

    void OnEditModeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DbEditMode.On)) EditModeChanged();
    }

    void EditModeChanged()
    {
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(GrtTabText));
        NotifyEditCommands();
    }

    /// <summary>Another window wrote Gordon's side: re-read the list, the selected entry staying selected (the
    /// designer saves while its database window is open).</summary>
    void OnGordonsEdited(string table)
    {
        UndoGordonsCommand.NotifyCanExecuteChanged();   // the history is shared by every table
        if (table != _table) return;
        _total = null;
        _imageNames = null;
        var selected = Selected;
        Refresh(selected?.User);
        if (selected is { User: null }) SelectGordons(selected.Id);
    }

    void SelectGordons(long id)
    {
        if (Results.FirstOrDefault(r => r.User == null && r.Id == id) is not { } hit) return;
        OpenTo(hit);
        BuildRows();
        SelectedRow = Rows.FirstOrDefault(r => r.Item == hit);
    }

    /// <summary>Gordon's side as files, or null when the DB is not the plain files in the user folder.</summary>
    GordonsSide? Gordons() =>
        _db != null && _user != null && _table.Length > 0 && GordonsSide.CanEdit(_db, _user.Folder) ? new GordonsSide(_db.Folder!) : null;

    /// <summary>Edit database is on (and this DB can be edited): the Gordon's side commands show.</summary>
    public bool IsEditing => _edit?.On == true && _dialogs != null && _units != null && Gordons() != null;

    bool OnGrtTab => IsEditing && Tab == 0;

    void NotifyEditCommands()
    {
        MoveToGordonsCommand.NotifyCanExecuteChanged();
        MoveListedToGordonsCommand.NotifyCanExecuteChanged();
        CopyToGordonsCommand.NotifyCanExecuteChanged();
        EditGordonsCommand.NotifyCanExecuteChanged();
        DeleteGordonsCommand.NotifyCanExecuteChanged();
        UndoGordonsCommand.NotifyCanExecuteChanged();
        ExportGordonsCommand.NotifyCanExecuteChanged();
        ExportSelectedCommand.NotifyCanExecuteChanged();
        SetLinkCommand.NotifyCanExecuteChanged();
        RemoveSuffixCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The user's own entries of the selection: what Delete and Move / Copy to Gordon's side take.</summary>
    IReadOnlyList<UserEntry> UserPicks() => Picks().Where(i => i.User != null).Select(i => i.User!).ToList();

    /// <summary>Gordon's entries of the selection.</summary>
    IReadOnlyList<DbItem> GordonsPicks() => Picks().Where(i => i.User == null).ToList();

    IReadOnlyList<string> Names(IEnumerable<UserEntry> entries) => entries.Select(e => e.Get(DbEntry.NameColumn(_table))).ToList();

    bool CanToGordons() => OnGrtTab && UserError == null && UserPicks().Count > 0;
    bool CanEditGordons() => OnGrtTab && Selected is { User: null } && !IsMulti;
    bool CanDeleteGordons() => OnGrtTab && GordonsPicks().Count > 0;

    /// <summary>Move to Gordon's side: the user entry (or group) is added to Gordon's side with new ids, then
    /// deleted from the user's file.</summary>
    [RelayCommand(CanExecute = nameof(CanToGordons))]
    Task MoveToGordonsAsync() => ToGordons(move: true);

    /// <summary>Copy to Gordon's side: as Move, the user's entries stay.</summary>
    [RelayCommand(CanExecute = nameof(CanToGordons))]
    Task CopyToGordonsAsync() => ToGordons(move: false);

    Task ToGordons(bool move) => GordonsGuard(() =>
    {
        var entries = UserPicks();
        var added = PutOnGordons(entries, move, UndoText(move ? "DbEdit_Move" : "DbEdit_Copy", Names(entries)));
        return Task.FromResult(added.Count == 1 ? Id(added[0]) : (long?)null);
    });

    /// <summary>Adds these user entries to Gordon's side and, for a move, takes them from the user's file: one step of
    /// Undo last change, named <paramref name="what"/>.</summary>
    IReadOnlyList<UserEntry> PutOnGordons(IReadOnlyList<UserEntry> entries, bool move, string what)
    {
        var side = Gordons()!;
        using var step = side.Begin(what, _table);
        try
        {
            var added = side.Add(_table, entries);
            if (move)
            {
                step.Keep(_user!.PathOf(_table));   // Undo puts the moved entries back in the user file too
                _user.DeleteMany(_table, entries);   // only once Gordon's side holds them
            }
            return added;
        }
        finally { step.Commit(); }
    }

    /// <summary>The user entries the first tab lists (after the search and the filters).</summary>
    List<DbItem> ListedOwn() => OnGrtTab && UserError == null ? Results.Where(i => i.User != null).ToList() : [];

    bool CanMoveListed() => ListedOwn().Count > 0;

    /// <summary>Move all listed to Gordon's side… (299 calibers of their own, no database yet): as
    /// Move for every user entry listed, after a confirm with the counts, as one step of Undo last change.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveListed))]
    async Task MoveListedToGordonsAsync()
    {
        var items = ListedOwn();
        var gordons = _grt("").Select(i => DbEntry.RowKey(_table, i.Maker, i.Name, i.LotId)).ToHashSet();
        var command = Strings.Plain("DbEdit_MoveListed").TrimEnd('…');
        var question = Strings.Format("DbEdit_MoveListedConfirm", items.Count);
        if (items.Count(i => gordons.Contains(DbEntry.RowKey(_table, i.Maker, i.Name, i.LotId))) is > 0 and var taken)
            question += "\n\n" + Strings.Format("DbEdit_MoveListedTaken", taken);
        if (!await _dialogs!.ConfirmAsync(question, command)) return;
        await GordonsGuard(() =>
        {
            PutOnGordons(items.Select(i => i.User!).ToList(), move: true, $"{command} ({items.Count})");
            return Task.FromResult<long?>(null);
        });
    }

    /// <summary>What an undo step was: the command, then the entry, or the selected group or the first of several
    /// entries with the count.</summary>
    string UndoText(string command, IReadOnlyList<string> names) => Strings.Plain(command) + ": "
        + (SelectedGroup is { } g ? $"{GroupName(g)} ({names.Count})" : names is [var one] ? one : $"{names[0]}, … ({names.Count})");

    /// <summary>Edit Gordon's entry: the same editor as the user's entries; Save writes it to Gordon's side.</summary>
    [RelayCommand(CanExecute = nameof(CanEditGordons))]
    Task EditGordonsAsync() => GordonsGuard(async () =>
    {
        var id = Selected!.Id;
        using var editor = new EntryEditorViewModel(_table, _db!.Entry(_table, id), _units!, Strings.Plain("DbEdit_Edit"), _db, _dialogs);
        if (!await _dialogs!.EditEntryAsync(editor)) return null;
        var side = Gordons()!;
        using var step = side.Begin(UndoText("DbEdit_Edit", [Selected?.Name ?? ""]), _table);
        try { side.Update(_table, id, editor.Result()); }
        finally { step.Commit(); }
        return id;
    });

    /// <summary>Delete from Gordon's side: the entry (or the group's Gordon's entries), with the usual confirm.</summary>
    [RelayCommand(CanExecute = nameof(CanDeleteGordons))]
    Task DeleteGordonsAsync() => GordonsGuard(async () =>
    {
        var picks = GordonsPicks();
        var names = picks.Select(p => p.Name).ToList();
        var question = SelectedGroup is { } group ? Strings.Format("Db_ConfirmDeleteGroup", GroupName(group), picks.Count)
            : names is [var name] ? Strings.Format("UserDb_ConfirmDelete", name)
            : WithNames(Strings.Format("Db_ConfirmDeleteSelectedGordons", names.Count), names);
        if (await _dialogs!.ConfirmAsync(question, Strings.Get("DbEdit_Delete")))
        {
            var side = Gordons()!;
            using var step = side.Begin(UndoText("DbEdit_Delete", names), _table);
            try { side.Delete(_table, picks.Select(p => p.Id)); }   // one write, so the .bak holds the whole group
            finally { step.Commit(); }
        }
        return null;
    });

    // SAAMI keeps its drawings in one booklet per type, so one link belongs to many cartridges. The
    // two commands change every caliber listed (after the search and the filters): the user's own, and with Edit database
    // on, on the first tab, Gordon's too.

    /// <summary>The listed calibers that can be changed here.</summary>
    IEnumerable<DbItem> Changeable() => !IsCaliber || !CanWrite() ? [] : Results.Where(i => i.User != null || OnGrtTab);

    bool CanChangeListed() => Changeable().Any();

    /// <summary>Set datasheet link for all listed…: asks for the link, then says how many get it and how many lose another.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeListed))]
    async Task SetLinkAsync()
    {
        var items = Changeable().ToList();
        if ((await _dialogs!.AskTextAsync(Strings.Format("Db_SetLinkAsk", items.Count), ""))?.Trim() is not { } link) return;
        // a web address without its https:// would be kept as a file name
        if (Datasheet.Resolve(link) is not { } source || source.Url == null && link.AsSpan().ContainsAny('/', '\\'))
        {
            await _dialogs.ShowErrorAsync(Strings.Get("Db_SetLinkBad"));
            return;
        }
        items.RemoveAll(i => i.Info!.Pdf == link);
        var question = Strings.Format("Db_SetLinkConfirm", items.Count, link);
        if (items.Count(i => i.Info!.Pdf.Length > 0) is > 0 and var replaced) question += "\n\n" + Strings.Format("Db_SetLinkReplaces", replaced);
        await ChangeListed("Db_SetLink", items, question, e => e.With("cippdf", link));
    }

    /// <summary>Remove (SAAMI) from all listed names…: the Org. column says it already. A name another SAAMI cartridge
    /// has is left as it is.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeListed))]
    async Task RemoveSuffixAsync()
    {
        var taken = _grt("").Concat(_user!.Search(_table, "")).Select(i => DbEntry.RowKey(_table, i.Maker, i.Name, i.LotId)).ToHashSet();
        var items = new List<DbItem>();
        int clashes = 0;
        foreach (var i in Changeable())
            if (DbEntry.WithoutSaami(i.Maker, i.Name) is { } bare)
                if (taken.Add(DbEntry.RowKey(_table, i.Maker, bare, i.LotId))) items.Add(i);
                else clashes++;
        var question = Strings.Format("Db_RemoveSuffixConfirm", items.Count);
        if (clashes > 0) question += "\n\n" + Strings.Format("Db_RemoveSuffixTaken", clashes);
        await ChangeListed("Db_RemoveSuffix", items, question,
            e => DbEntry.WithoutSaami(e.Get("standard"), e.Get("cipname")) is { } bare ? e.With("cipname", bare) : e);
    }

    /// <summary>Asks, then changes these calibers: Gordon's in one write and the user's in one write, one step of Undo
    /// last change while Edit database is on.</summary>
    async Task ChangeListed(string command, IReadOnlyList<DbItem> items, string question, Func<UserEntry, UserEntry> change)
    {
        if (items.Count == 0)
        {
            await _dialogs!.ShowInfoAsync(Strings.Get("Db_NothingToChange"));
            return;
        }
        if (!await _dialogs!.ConfirmAsync(question, Strings.Plain(command).TrimEnd('…'))) return;
        var own = items.Where(i => i.User != null).Select(i => i.User!).ToList();
        if (!IsEditing)
        {
            await Guard(() =>
            {
                _user!.UpdateMany(_table, own, change);
                return Task.FromResult<UserEntry?>(null);
            });
            return;
        }
        await GordonsGuard(() =>
        {
            var side = Gordons()!;
            using var step = side.Begin($"{Strings.Plain(command).TrimEnd('…')} ({items.Count})", _table);
            try
            {
                var ids = items.Where(i => i.User == null).Select(i => i.Id).ToList();
                if (ids.Count > 0) side.Change(_table, ids, change);
                if (own.Count > 0)
                {
                    step.Keep(_user!.PathOf(_table));
                    _user.UpdateMany(_table, own, change);
                }
            }
            finally { step.Commit(); }
            return Task.FromResult<long?>(null);
        });
    }

    bool CanUndoGordons() => IsEditing && Gordons()?.History.Last != null;

    /// <summary>An oops reversal. Undo last change on Gordon's side puts back the files of the last Move,
    /// Copy, Edit or Delete on Gordon's side (in any table, also after a restart), after a confirm that names it and
    /// any of its files changed since.</summary>
    [RelayCommand(CanExecute = nameof(CanUndoGordons))]
    Task UndoGordonsAsync() => GordonsGuard(async () =>
    {
        var history = Gordons()!.History;
        if (history.Last is not { } last) return null;
        var question = Strings.Format("DbEdit_UndoAsk", last.What, last.When.ToString("g", CultureInfo.CurrentCulture));
        if (history.ChangedSince() is { Count: > 0 } changed)
            question += "\n\n" + Strings.Format("DbEdit_UndoChanged", string.Join(", ", changed));
        if (!await _dialogs!.ConfirmAsync(question, Strings.Get("DbEdit_Undo"))) return null;
        history.Undo(_user);
        if (last.Table != _table) _edit?.NotifyEdited(last.Table);   // the windows of that table re-read
        return null;
    });

    static long Id(UserEntry row) => long.TryParse(row.Get("id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0;

    /// <summary>Runs a Gordon's side change, shows a file error instead of throwing, reloads the DB in place, tells
    /// the other windows, and re-reads the list with Gordon's row <paramref name="change"/> returns selected.</summary>
    async Task GordonsGuard(Func<Task<long?>> change)
    {
        long? id = null;
        try
        {
            id = await change();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException
                                      or KeyNotFoundException or InvalidOperationException)
        {
            await _dialogs!.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
        }
        _db?.ReloadFolder();
        _total = null;
        _imageNames = null;
        _edit?.NotifyEdited(_table);   // this window too: it re-reads its list
        if (id is { } shown) SelectGordons(shown);
    }

    /// <summary>GRT's keys (maker + name + lot) for a name, so an import never stores an entry under one.</summary>
    IEnumerable<string> GrtKeys(string table, string name) =>
        _db == null || table == "gun" ? [] : _db.Search(table, name, int.MaxValue).Select(i => DbEntry.RowKey(table, i.Maker, i.Name, i.LotId));

    [RelayCommand(CanExecute = nameof(CanWrite))]
    Task ImportAsync() => Guard(async () =>
    {
        bool bullets = _table == "projectile", calibers = _table == "caliber";
        var paths = await _dialogs!.OpenUserFilesAsync(bullets, calibers);
        var lists = bullets ? paths.Where(QuickLoadBullets.IsBulletList).ToList()
            : calibers ? paths.Where(QuickLoadCalibers.IsCaliberList).ToList() : [];
        await ImportFiles(_dialogs!, paths.Except(lists).ToList(), path => _user!.Import(path, takenKeys: GrtKeys));
        if (lists.Count > 0)   // The note on imported data comes first, as in Gordon's
            await _dialogs!.ShowAlertAsync(Strings.Get("QlImport_Title"),
                Strings.Get("QlImport_Intro") + "\n\n" + Strings.Get("QlImport_Units"), Strings.Get("Ok"));
        foreach (var path in lists)
            if (!await (bullets ? ImportBulletList(path) : ImportCaliberList(path))) break;   // Cancel ends the import
        return null;
    });

    /// <summary>A QuickLOAD caliber list: its calibers in a tick list, then the ticked ones into the user's
    /// entries. One the GMP Database already has by name is shown but not ticked. False when the user cancelled.</summary>
    async Task<bool> ImportCaliberList(string path)
    {
        var items = (_db?.SearchCalibers("", int.MaxValue) ?? []).Where(i => !i.IsUser).ToList();
        static bool Is(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        string? InGmp(string name) => items.FirstOrDefault(i => Is(i.Name, name) || Is(i.LotId, name))?.Name;
        var taken = items.Select(i => DbEntry.Key("caliber", "", i.Name, "")).ToHashSet();
        var list = QuickLoadCalibers.Read(path, taken.Contains);
        var file = Path.GetFileName(path);
        if (list.Calibers.Count == 0)
        {
            await _dialogs!.ShowErrorAsync(Strings.Format("CaliberList_Empty", file));
            return true;
        }
        var vm = new ImportBulletListViewModel(file, list, _user!.Entries("caliber"), InGmp);
        if (!await _dialogs!.ShowImportBulletListAsync(vm)) return false;
        var s = _user.Import(vm.Chosen.Select(e => ("caliber", _user.Created(e))).ToList(), "caliber", takenKeys: GrtKeys);
        await _dialogs.ShowInfoAsync(Strings.Format("UserDb_Imported", s.Added, s.Skipped, s.Renamed));
        return true;
    }

    /// <summary>A QuickLOAD bullet list: its bullets in a tick list, then the ticked ones into the user's
    /// entries, named with the maker's own product code (no "… CopyN"). False when the user cancelled.</summary>
    async Task<bool> ImportBulletList(string path)
    {
        var items = _db?.SearchProjectiles("", null, int.MaxValue) ?? [];
        var known = items.Where(i => i.Bullet != null).Select(i => new QuickLoadBullets.KnownBullet(i.Maker, i.Name,
            i.Bullet!.Diameter, i.Bullet.Grain, () => QuickLoadBullets.Number(_db!.Entry("projectile", i.Id).Get("glen")) ?? 0)).ToList();
        var keys = items.Select(i => DbEntry.RowKey("projectile", i.Maker, i.Name, i.LotId)).ToHashSet();
        var list = QuickLoadBullets.Read(path, known.Select(k => k.Maker), keys.Contains);
        var file = Path.GetFileName(path);
        if (list.Bullets.Count == 0)
        {
            await _dialogs!.ShowErrorAsync(Strings.Format("BulletList_Empty", file));
            return true;
        }
        var vm = new ImportBulletListViewModel(file, list, _user!.Entries("projectile"), known);
        if (!await _dialogs!.ShowImportBulletListAsync(vm)) return false;
        var s = _user.Import(vm.Chosen.Select(e => ("projectile", _user.Created(e))).ToList(), "projectile", takenKeys: GrtKeys);
        await _dialogs.ShowInfoAsync(Strings.Format("UserDb_Imported", s.Added, s.Skipped, s.Renamed));
        return true;
    }

    /// <summary>Imports each picked user file in turn (several at once) and shows one summary of them all.
    /// A file failing stops the rest; what the earlier files brought in stays and is summed up before the error.</summary>
    internal static async Task ImportFiles(IDialogs dialogs, IReadOnlyList<string> paths, Func<string, ImportSummary> import)
    {
        if (paths.Count == 0) return;
        int added = 0, skipped = 0, renamed = 0, done = 0;
        try
        {
            foreach (var path in paths)
            {
                var s = import(path);
                added += s.Added;
                skipped += s.Skipped;
                renamed += s.Renamed;
                done++;
            }
        }
        catch (GordonsSideFileException e)
        {
            // Gordon's side is never copied into the user's own entries
            if (done > 0) await dialogs.ShowInfoAsync(Strings.Format("UserDb_Imported", added, skipped, renamed));
            await dialogs.ShowErrorAsync(Strings.Format("UserDb_GordonsSideFile", Path.GetFileName(e.File)));
            return;
        }
        catch when (done > 0)
        {
            await dialogs.ShowInfoAsync(Strings.Format("UserDb_Imported", added, skipped, renamed));
            throw;
        }
        await dialogs.ShowInfoAsync(Strings.Format("UserDb_Imported", added, skipped, renamed));
    }

    [RelayCommand(CanExecute = nameof(CanWrite))]
    Task ExportAllAsync() => Export(() => _user!.Entries(_table), ExportAllName());

    /// <summary>Export All's suggested name: the entry's own name when the user has only one (no more
    /// "propellant.propellant" for a lone user powder); the table's name for several, as one file holds them all.</summary>
    string ExportAllName() => _user!.Entries(_table) is [var only] ? ExportName(only) : _table;

    /// <summary>Export all… takes only the user's entries, so in Edit database mode this exports the whole of
    /// Gordon's side of the table (every row its list shows, as Copy takes one) to a user file, from either tab.</summary>
    [RelayCommand(CanExecute = nameof(IsEditing))]
    Task ExportGordonsAsync() => Export(GordonsEntries, SafeFileName.Of($"Gordon's {_table}", _table),
        Strings.Plain("DbEdit_ExportAll"));   // its own title: a tester took the two exports' save windows for one

    IReadOnlyList<UserEntry> GordonsEntries() =>
        _db!.Search(_table, "", int.MaxValue).Select(i => _db.Entry(_table, i.Id)).ToList();

    /// <summary>The selected entry, or every listed entry of the selected group. In Edit database
    /// mode Gordon's entries too, so one manufacturer, one of its calibers or one entry can be sent on its own.</summary>
    [RelayCommand(CanExecute = nameof(CanExportSelected))]
    Task ExportSelectedAsync()
    {
        var gordons = OnGrtTab ? GordonsPicks().Select(i => _db!.Entry(_table, i.Id)) : [];
        UserEntry[] picks = [.. gordons, .. UserPicks()];
        return Export(() => picks, SelectedGroup is { } g ? SafeFileName.Of(GroupName(g), _table)
            : picks is [var one] ? ExportName(one) : _table);   // several: the table's name, as Export all
    }

    /// <summary>The name an exported entry's file is suggested under: its own name (a caliber's name; maker and name
    /// for a bullet or powder), not the table's, so exports no longer all come out as "caliber.caliber".</summary>
    internal string ExportName(UserEntry e) => SafeFileName.Of(_table is "caliber" or "gun"
        ? e.Get(DbEntry.NameColumn(_table))
        : $"{e.Get("mname")} {e.Get(DbEntry.NameColumn(_table))}", _table);

    Task Export(Func<IReadOnlyList<UserEntry>> entries, string suggestedName, string? title = null) => Guard(async () =>
    {
        // nothing to write is said, not saved: a tester sent a file without an entry in it, all the changes being on
        // Gordon's side, which has its own export
        if (entries().Count == 0)
        {
            await _dialogs!.ShowInfoAsync(ExportNoneText(IsEditing));
            return null;
        }
        if (await _dialogs!.SaveUserFileAsync(_table, suggestedName, title) is not { } path) return null;
        try
        {
            // never over Gordon's side's own files either (the plain folder Edit database changes)
            if (Gordons() is { } side && side.IsLiveFile(path)) throw new UserDbLiveFileException(path);
            _user!.Export(_table, entries(), path);
        }
        catch (UserDbLiveFileException e) { await _dialogs.ShowErrorAsync(ExportLiveText(e)); }   // Never over a live table
        return null;
    });

    /// <summary>Why nothing was exported; in Edit database mode also where the changes on Gordon's side are saved.</summary>
    internal static string ExportNoneText(bool editing) => Strings.Get("Db_ExportNone") + (editing
        ? "\n\n" + Strings.Format("Db_ExportNoneGordons", $"{Strings.Plain("Picker_File")} ▸ {Strings.Plain("DbEdit_ExportAll")}")
        : "");

    /// <summary>The refusal of an export onto one of the user database's own files (any table's).</summary>
    internal static string ExportLiveText(UserDbLiveFileException e) => Strings.Format("Db_ExportLive", Path.GetFileName(e.LiveFile));

    /// <summary>Runs a change, shows a file error instead of throwing, then re-reads the list and selects the
    /// changed entry.</summary>
    async Task Guard(Func<Task<UserEntry?>> change)
    {
        UserEntry? changed = null;
        try
        {
            changed = await change();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException
                                      or KeyNotFoundException or InvalidOperationException)
        {
            await _dialogs!.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
        }
        _total = null;
        Refresh(changed);
    }

    void BuildRows()
    {
        var rows = new List<PickerRow>();
        if (IsCaliber) rows.AddRange(Sorted(Results).Select(i => new PickerRow(i.Maker, 0, false, i)));
        else foreach (var g in Results.GroupBy(r => r.Maker, StringComparer.OrdinalIgnoreCase)
                     .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var maker = g.GroupBy(i => i.Maker).MaxBy(s => s.Count())!.Key;   // the commoner spelling
            var open = _open.Contains(maker);
            var items = g.ToList();
            rows.Add(new(maker, items.Count, open, null));
            if (!open) continue;
            if (!IsProjectile)
            {
                rows.AddRange(Sorted(items).Select(i => IsPropellant
                    ? new PickerRow(maker, 0, false, i, HasPictureColumn: true, Picture: PictureName(i))
                    : new PickerRow(maker, 0, false, i)));
                continue;
            }
            // GRT's projectile tree: the maker's calibers (#.000), then its products
            foreach (var c in items.GroupBy(CaliberGroup).OrderBy(c => GrtLoad.Val(c.Key)).ThenBy(c => c.Key, StringComparer.Ordinal))
            {
                var caliber = new PickerRow(maker, c.Count(), _open.Contains(GroupKey(maker, c.Key)), null, 1, c.Key);
                rows.Add(caliber);
                if (caliber.IsExpanded) rows.AddRange(Sorted(c).Select(i => new PickerRow(maker, 0, false, i, 2, c.Key)));
            }
        }
        Rows = rows;
        SelectedRow = null;
    }

    /// <summary>Puts the chosen entry into <paramref name="doc"/>: a user entry's columns, or GRT's DB row. A failure
    /// is shown, not thrown. A stored case volume (caliber) or projectile length is an average value: GRT asks before
    /// using it ("[Important Note] … Do you want to use the stored case volume?" with "Do not show this warning
    /// again", which keeps the answer in <paramref name="prefs"/>); No leaves the load's own value. The writes, and
    /// <paramref name="after"/> (run with them), are one Undo step, opened only after the questions so a write landing
    /// while they are open is not merged into it.</summary>
    public static async Task<bool> ApplyAsync(ReloadingDb db, IDialogs dialogs, string table, DbItem item, LoadDocument doc,
        DbApplyPrefs? prefs = null, Action? after = null)
    {
        try
        {
            Func<string, bool>? only = null;
            if (Warned(table) is { } column
                && double.TryParse((item.User ?? db.Entry(table, item.Id)).Get(column), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var stored) && stored > 0
                && !await UseStoredAsync(dialogs, table, prefs ?? new DbApplyPrefs()))
                only = c => c != column;
            // GRT's kAlertNote: a propellant's description is shown before it is applied
            if (table == "propellant" && (item.User ?? db.Entry(table, item.Id)).Get("descr").Trim() is { Length: > 0 } note)
                await dialogs.ShowInfoAsync(note);
            using var step = doc.UndoStep();
            if (item.User is { } entry) DbEntry.Apply(table, entry.Get, doc, only);
            else db.Apply(table, item.Id, doc, only);
            after?.Invoke();
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException)
        {
            await dialogs.ShowErrorAsync(Strings.Format("Db_ApplyFailed", e.Message));
            return false;
        }
    }

    /// <summary>The column GRT warns about before applying it: the case volume, the projectile length.</summary>
    static string? Warned(string table) => table switch { "caliber" => "V", "projectile" => "glen", _ => null };

    static async Task<bool> UseStoredAsync(IDialogs dialogs, string table, DbApplyPrefs prefs)
    {
        var kept = table == "caliber" ? prefs.CaseVolume : prefs.ProjectileLength;
        if (kept is { } answer) return answer;
        var (yes, dontAsk) = await dialogs.AskImportantNoteAsync(
            Strings.Get(table == "caliber" ? "Db_NoteCaseVolume" : "Db_NoteProjectileLength"),
            Strings.Get(table == "caliber" ? "Db_AskCaseVolume" : "Db_AskProjectileLength"));
        if (dontAsk)
        {
            if (table == "caliber") prefs.CaseVolume = yes;
            else prefs.ProjectileLength = yes;
        }
        return yes;
    }
}

/// <summary>The answers kept from GRT's apply warnings' "Do not show this warning again" (null: ask), for the session.</summary>
public sealed class DbApplyPrefs
{
    public bool? CaseVolume { get; set; }
    public bool? ProjectileLength { get; set; }
}

/// <summary>One value of the details pane: GRT's input field label and the value with its display unit; or, in the
/// chamber view, a group title (<see cref="IsGroup"/>) or a chamber value with its caliber column.</summary>
public sealed record DetailRow(string Label, string Value, string? Column = null, bool IsGroup = false)
{
    /// <summary>Greyed like the editor's muted rows: a flatbase bullet's tail sizes.</summary>
    public bool IsMuted { get; init; }

    /// <summary>The chamber values set, under GRT's CaliberEditWin Chamber tab groups (a group only when it has one);
    /// empty when the caliber has no chamber data.</summary>
    public static IReadOnlyList<DetailRow> Chamber(CaliberDesign design, UnitSet units)
    {
        var rows = new List<DetailRow>();
        string? group = null;
        foreach (var f in CaliberFields.Of(CaliberTab.Chamber))
        {
            var raw = design.Get(f.Column);
            if (raw.Trim().Length == 0) continue;
            if (f.Group != group) rows.Add(new(Strings.Get("Cd_G_" + (group = f.Group)), "", IsGroup: true));
            var (unit, text) = CaliberRowViewModel.Format(f, raw, units);
            rows.Add(new(f.Symbol, unit.Length > 0 ? $"{text} {unit}" : text, f.Column));
        }
        return rows;
    }

    /// <summary>A propellant's values in Kolbe's model, as the propellant pane shows them.</summary>
    public static IEnumerable<DetailRow> Kolbe(Bnp1PowderViewModel p) =>
    [
        new(p.BaseLabel, p.BaseChoices[p.BaseIndex]),
        new(p.BaLabel, p.BaText.Length > 0 ? $"{p.BaText} {p.SourceNote}".Trim() : "–"),
        new(p.GasLabel, p.GasText),
        new(p.ForceLabel, p.ForceText),
        new(p.QexLabel, p.QexText),
    ];

    public static DetailRow From(FieldViewModel f) => new(f.Label,
        f.IsChoice ? (f.ChoiceIndex >= 0 && f.ChoiceIndex < f.Choices!.Count ? f.Choices[f.ChoiceIndex] : "")
        : f.IsFlag ? (f.IsChecked ? "✓" : "")
        // The unit as the input field shows it (°C, kg/m³), also a fixed one (kJ/kg, as GRT's
        // propellant list); the unit's raw symbol showed "Cel", "kg/m3", and nothing without a unit choice.
        : f.Text.Length > 0 && f.UnitLabel.Length > 0 ? $"{f.Text} {f.UnitLabel}" : f.Text) { IsMuted = f.IsMuted };
}

/// <summary>One line of the picker: a maker (<see cref="Item"/> null) with its item count, or one item.</summary>
/// <remarks>A propellant row has GRT's picture column (<paramref name="HasPictureColumn"/>); the icon shows
/// when it has a <paramref name="Picture"/> (its .jpg name, the icon's tip).</remarks>
public sealed record PickerRow(string Maker, int Count, bool IsExpanded, DbItem? Item, int Level = 0, string Group = "",
    bool HasPictureColumn = false, string? Picture = null)
{
    public bool HasPicture => Picture != null;
    /// <summary>A group row: a maker (level 0) or a projectile maker's caliber (level 1).</summary>
    public bool IsMaker => Item == null;
    public string Glyph => IsMaker ? (IsExpanded ? "▾" : "▸") : "";
    public string MakerText => IsMaker ? $"{(Level == 0 ? Maker : Group)} ({Count})" : "";
    /// <summary>The tree's indent before a group row's glyph.</summary>
    public double Indent => IsMaker ? Level * 16 : 0;
    public bool IsBullet => Item?.Bullet != null;
    /// <summary>Calibers show GRT's caliber columns; projectiles and propellants keep the plain columns.</summary>
    public bool IsCaliber => Item?.Info != null;
    public bool IsPlain => Item != null && Item.Info == null && Item.Bullet == null;
}
