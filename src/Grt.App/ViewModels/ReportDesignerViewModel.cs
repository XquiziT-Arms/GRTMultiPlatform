// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Reports;
using Grt.App.Services;
using Grt.Core;
using Grt.Core.Report;

namespace Grt.App.ViewModels;

/// <summary>The Report Designer (GMP's own): the saved designs on the left, the open design's sections
/// and items in the middle, the values to add on the right. The built-in design is read-only (Duplicate it). Edits
/// stay in the window until Save; switching designs, Show and closing ask first when there are unsaved edits.
/// The built-ins (GMP standard and the two CIP legends) show as blue buttons, your own as orange.</summary>
public sealed partial class ReportDesignerViewModel : ObservableObject
{
    readonly ReportDesigns _store;
    readonly IDialogs _dialogs;
    readonly Func<LoadDocument?> _load;
    readonly ReportItemCatalog _catalog = new();
    bool _opening;
    bool _edited;   // sections or items changed since open/save (a pending name counts too: see IsDirty)

    [ObservableProperty] IReadOnlyList<string> _names = [];
    /// <summary>The design picked in the list; picking another opens it (after asking about unsaved edits).</summary>
    [ObservableProperty] string? _selectedName;
    [ObservableProperty] string _current = "";
    /// <summary>The name box; a name different from <see cref="Current"/> is a pending rename (Rename or Save).</summary>
    [ObservableProperty] string _nameText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEditable))] bool _isReadOnly;
    /// <summary>Unsaved edits: sections, items or a pending name.</summary>
    [ObservableProperty] bool _isDirty;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSection))] ReportSectionViewModel? _selectedSection;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasItem))] ReportItemViewModel? _selectedItem;
    [ObservableProperty] string _search = "";
    [ObservableProperty] IReadOnlyList<ReportPickerRow> _picker = [];
    [ObservableProperty] ReportPickerRow? _selectedPick;

    /// <param name="load">The load Show shows the report of (null: none).</param>
    /// <param name="initial">The design to open; the built-in when null or missing.</param>
    public ReportDesignerViewModel(ReportDesigns store, IDialogs dialogs, Func<LoadDocument?> load, string? initial = null)
    {
        _store = store;
        _dialogs = dialogs;
        _load = load;
        Names = store.List();
        Open(initial != null && store.Load(initial) != null ? initial : ReportDesigns.BuiltInName);
        RefreshPicker();
    }

    public ObservableCollection<ReportSectionViewModel> Sections { get; } = [];
    public bool IsEditable => !IsReadOnly;
    public bool HasSection => SelectedSection != null;
    public bool HasItem => SelectedItem != null;
    public string Title => Strings.Get("Rd_Title");

    /// <summary>Shows a design in the report window; set by the main window.</summary>
    public Action<string>? ShowReport { get; set; }
    /// <summary>The saved designs changed (saved, made, renamed, deleted); set by the main window.</summary>
    public Action? Changed { get; set; }
    /// <summary>A design was renamed (old, new) or deleted (name, null); set by the main window.</summary>
    public Action<string, string?>? Moved { get; set; }
    /// <summary>The values the picker lists.</summary>
    internal ReportItemCatalog Catalog => _catalog;

    partial void OnSelectedNameChanged(string? value)
    {
        if (!_opening && value != null && !string.Equals(value, Current, StringComparison.Ordinal)) _ = SelectAsync(value);
    }

    partial void OnSearchChanged(string value) => RefreshPicker();
    partial void OnNameTextChanged(string value) => UpdateDirty();
    partial void OnCurrentChanged(string value) => UpdateDirty();
    partial void OnIsReadOnlyChanged(bool value) => UpdateDirty();

    string PendingName => NameText.Trim() is { Length: > 0 } n && n != Current ? n : "";

    void UpdateDirty()
    {
        if (!_opening) IsDirty = !IsReadOnly && (_edited || PendingName.Length > 0);
    }

    /// <summary>Opens another design, asking first about unsaved edits. False when the user canceled or the save failed.</summary>
    public async Task<bool> SelectAsync(string name)
    {
        if (!await SettleAsync()) { Reselect(); return false; }
        Open(name);
        return true;
    }

    /// <summary>Unsaved edits: Save / Don't save / Cancel. True when it may go on (saved or thrown away).</summary>
    public async Task<bool> SettleAsync()
    {
        if (!IsDirty) return true;
        return await _dialogs.AskSavePageAsync(Current) switch
        {
            SaveChoice.Save => await SaveAsync(),
            SaveChoice.Discard => true,
            _ => false,
        };
    }

    /// <summary>Closing the window: as <see cref="SettleAsync"/>.</summary>
    public Task<bool> CanCloseAsync() => SettleAsync();

    void Open(string name)
    {
        var design = _store.Load(name) ?? _store.Load(ReportDesigns.BuiltInName)!;
        _opening = true;
        Current = design.Name;
        NameText = design.Name;
        SelectedName = Names.FirstOrDefault(n => string.Equals(n, design.Name, StringComparison.OrdinalIgnoreCase));
        IsReadOnly = _store.IsBuiltIn(design.Name);
        Sections.Clear();
        foreach (var s in design.Sections) Sections.Add(new ReportSectionViewModel(s, _catalog, Touch));
        SelectedSection = Sections.FirstOrDefault();
        SelectedItem = null;
        _edited = false;
        _opening = false;
        UpdateDirty();
    }

    void Reselect()
    {
        _opening = true;
        SelectedName = Names.FirstOrDefault(n => string.Equals(n, Current, StringComparison.OrdinalIgnoreCase));
        _opening = false;
    }

    void Touch()
    {
        if (_opening || IsReadOnly) return;
        _edited = true;
        UpdateDirty();
    }

    void Relist()
    {
        Names = _store.List();
        Reselect();
        Changed?.Invoke();
    }

    /// <summary>The open design as edited.</summary>
    public ReportDesign Design() => new() { Name = Current, Sections = Sections.Select(s => s.ToSection()).ToList() };

    /// <summary>Writes the open design (renamed first when the name box has a new name). False (the reason shown)
    /// when it could not be written.</summary>
    [RelayCommand]
    public async Task<bool> SaveAsync()
    {
        if (IsReadOnly) return false;
        if (PendingName.Length > 0 && !await RenameToAsync(PendingName)) return false;
        if (!await TryAsync(() => _store.Save(Design()))) return false;
        _edited = false;
        UpdateDirty();
        Relist();
        return true;
    }

    [RelayCommand]
    async Task NewAsync()
    {
        if (!await SettleAsync()) return;
        string? made = null;
        if (await TryAsync(() => made = _store.Create(Strings.Get("Rd_NewName"), Strings.Get("Rd_NewSection"))) && made != null)
        {
            Relist();
            Open(made);
        }
    }

    [RelayCommand]
    async Task DuplicateAsync()
    {
        if (!await SettleAsync()) return;
        string? copy = null;
        if (await TryAsync(() => copy = _store.Duplicate(Current)) && copy != null)
        {
            Relist();
            Open(copy);
        }
    }

    /// <summary>Renames the open design to <see cref="NameText"/>; unsaved edits stay unsaved.</summary>
    [RelayCommand]
    async Task RenameAsync()
    {
        if (IsReadOnly || PendingName.Length == 0) { NameText = Current; return; }
        if (!await RenameToAsync(PendingName)) NameText = Current;
    }

    async Task<bool> RenameToAsync(string name)
    {
        var old = Current;
        // the usual naming mistakes in the GUI's language; the store still refuses them (in English) as a guard
        var safe = ReportDesigns.SafeName(name);
        var why = safe.Length == 0 ? Strings.Get("Rd_NeedsName")
            : ReportDesigns.IsReserved(safe) ? Strings.Format("Rd_Reserved", safe)
            : !string.Equals(safe, old, StringComparison.OrdinalIgnoreCase) && (_store.IsBuiltIn(safe) || _store.Exists(safe))
                ? Strings.Format("Cd_Duplicate", safe) : null;
        if (why != null)
        {
            await _dialogs.ShowErrorAsync(why);
            return false;
        }
        string? renamed = null;
        if (!await TryAsync(() => renamed = _store.Rename(old, name)) || renamed == null) return false;
        Current = NameText = renamed;
        Moved?.Invoke(old, renamed);
        Relist();
        return true;
    }

    [RelayCommand]
    async Task DeleteAsync()
    {
        if (IsReadOnly || !await _dialogs.ConfirmAsync(Strings.Format("Rd_DeleteAsk", Current), Strings.Get("Rd_Delete"))) return;
        var name = Current;
        if (!await TryAsync(() => _store.Delete(name))) return;
        _edited = false;
        Moved?.Invoke(name, null);
        Relist();
        Open(ReportDesigns.BuiltInName);
    }

    /// <summary>Shows the design in the report window; unsaved edits ask first.</summary>
    [RelayCommand]
    async Task ShowAsync()
    {
        if (_load() == null)
        {
            await _dialogs.ShowErrorAsync(Strings.Get("Rd_NoLoad"));
            return;
        }
        if (!await SettleAsync()) return;
        if (IsDirty) Open(Current);   // thrown away: the saved design is what shows
        ShowReport?.Invoke(Current);
    }

    [RelayCommand]
    void AddSection()
    {
        if (IsReadOnly) return;
        var s = new ReportSectionViewModel(new ReportSection { Heading = Strings.Get("Rd_NewSection") }, _catalog, Touch);
        Sections.Insert(SelectedSection is { } at ? Sections.IndexOf(at) + 1 : Sections.Count, s);
        SelectedSection = s;
        Touch();
    }

    [RelayCommand]
    void RemoveSection()
    {
        if (IsReadOnly || SelectedSection is not { } s) return;
        int i = Sections.IndexOf(s);
        Sections.Remove(s);
        SelectedSection = Sections.Count == 0 ? null : Sections[Math.Min(i, Sections.Count - 1)];
        Touch();
    }

    [RelayCommand]
    void SectionUp() => MoveSection(-1);

    [RelayCommand]
    void SectionDown() => MoveSection(1);

    void MoveSection(int by)
    {
        if (IsReadOnly || SelectedSection is not { } s) return;
        int i = Sections.IndexOf(s), to = i + by;
        if (to < 0 || to >= Sections.Count) return;
        Sections.Move(i, to);
        // a list may drop its selection when its row moves: set it again
        SelectedSection = null;
        SelectedSection = s;
        Touch();
    }

    [RelayCommand]
    void ItemUp() => MoveItem(-1);

    [RelayCommand]
    void ItemDown() => MoveItem(1);

    void MoveItem(int by)
    {
        if (IsReadOnly || SelectedSection is not { } s || SelectedItem is not { } item) return;
        int i = s.Items.IndexOf(item), to = i + by;
        if (i < 0 || to < 0 || to >= s.Items.Count) return;
        s.Items.Move(i, to);
        SelectedItem = null;
        SelectedItem = item;
        Touch();
    }

    [RelayCommand]
    void RemoveItem()
    {
        if (IsReadOnly || SelectedSection is not { } s || SelectedItem is not { } item) return;
        int i = s.Items.IndexOf(item);
        s.Items.Remove(item);
        SelectedItem = s.Items.Count == 0 ? null : s.Items[Math.Min(i, s.Items.Count - 1)];
        Touch();
    }

    /// <summary>Adds the picked value (or <paramref name="row"/>) to the selected section, after the selected item;
    /// a new section when there is none.</summary>
    [RelayCommand]
    public void Add(ReportPickerRow? row = null)
    {
        if (IsReadOnly || (row ?? SelectedPick)?.Def is not { } def) return;
        if (SelectedSection == null) AddSection();
        var s = SelectedSection!;
        var item = new ReportItemViewModel(new ReportItem { Key = def.Key }, _catalog, Touch);
        int at = SelectedItem is { } after && s.Items.IndexOf(after) is var i and >= 0 ? i + 1 : s.Items.Count;
        s.Items.Insert(at, item);
        SelectedItem = item;
        Touch();
    }

    partial void OnSelectedSectionChanged(ReportSectionViewModel? value) => SelectedItem = null;

    // a group heading isn't something to print
    partial void OnSelectedPickChanged(ReportPickerRow? value)
    {
        if (value?.IsGroup == true) SelectedPick = null;
    }

    /// <summary>The values to add, under their group headings, those matching <see cref="Search"/> (label, group or key).</summary>
    public void RefreshPicker()
    {
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = new List<ReportPickerRow>();
        foreach (var g in _catalog.Items.Where(i => words.All(w => Matches(i, w))).GroupBy(i => i.Group))
        {
            rows.Add(new ReportPickerRow(g.Key, null));
            rows.AddRange(g.Select(i => new ReportPickerRow(i.Label, i)));
        }
        Picker = rows;
    }

    static bool Matches(ReportItemDef i, string word) =>
        i.Label.Contains(word, StringComparison.CurrentCultureIgnoreCase) || i.Group.Contains(word, StringComparison.CurrentCultureIgnoreCase)
        || i.Key.Contains(word, StringComparison.OrdinalIgnoreCase);

    async Task<bool> TryAsync(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Rd_Failed", Current, e.Message));
            return false;
        }
    }
}

/// <summary>A row of the designer's picker: a group heading (no <see cref="Def"/>) or a value to add.</summary>
public sealed record ReportPickerRow(string Text, ReportItemDef? Def)
{
    public bool IsGroup => Def == null;
}

/// <summary>A section of the open design: heading, pairs per row (1-3), label and value widths (percent of the page,
/// blank: automatic) and items.</summary>
public sealed partial class ReportSectionViewModel : ObservableObject
{
    readonly Action _touched;

    [ObservableProperty] string _heading;
    [ObservableProperty] int _columns;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LabelWidthInvalid))] string _labelWidth;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ValueWidthInvalid))] string _valueWidth;
    /// <summary>Start on a new page: the section begins a new printed (PDF) page.</summary>
    [ObservableProperty] bool _newPage;

    public ReportSectionViewModel(ReportSection section, ReportItemCatalog catalog, Action touched)
    {
        _touched = touched;
        _heading = section.Heading ?? "";
        _columns = section.Columns;
        _labelWidth = section.LabelWidth?.ToString(CultureInfo.InvariantCulture) ?? "";
        _valueWidth = section.ValueWidth?.ToString(CultureInfo.InvariantCulture) ?? "";
        _newPage = section.NewPage;
        foreach (var i in section.Items ?? []) Items.Add(new ReportItemViewModel(i, catalog, touched));
    }

    public ObservableCollection<ReportItemViewModel> Items { get; } = [];
    public static IReadOnlyList<int> ColumnChoices { get; } = Enumerable.Range(1, ReportSection.MaxColumns).ToList();
    public string Shown => (Heading ?? "").Trim().Length > 0 ? Heading! : "—";

    partial void OnHeadingChanged(string value)
    {
        OnPropertyChanged(nameof(Shown));
        _touched();
    }

    partial void OnColumnsChanged(int value)
    {
        var clamped = Math.Clamp(value, 1, ReportSection.MaxColumns);
        if (clamped != value) { Columns = clamped; return; }
        _touched();
    }

    partial void OnLabelWidthChanged(string value) => _touched();
    partial void OnValueWidthChanged(string value) => _touched();
    partial void OnNewPageChanged(bool value) => _touched();

    // a whole number above 0, else automatic (the section clamps it to 100)
    static int? Width(string text) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var w) && w > 0 ? w : null;

    /// <summary>The box holds text that is not a width (it is shown red instead of silently meaning automatic).</summary>
    public bool LabelWidthInvalid => LabelWidth.Trim().Length > 0 && Width(LabelWidth) == null;
    public bool ValueWidthInvalid => ValueWidth.Trim().Length > 0 && Width(ValueWidth) == null;

    public ReportSection ToSection() => new()
    {
        Heading = Heading, Columns = Columns, LabelWidth = Width(LabelWidth), ValueWidth = Width(ValueWidth), NewPage = NewPage,
        Items = Items.Select(i => i.ToItem()).ToList(),
    };
}

/// <summary>An item of the open design: what it shows, with the design's label and decimals (blank: as the panel).
/// A key this version doesn't know is kept as it is.</summary>
public sealed partial class ReportItemViewModel : ObservableObject
{
    readonly ReportItem _item;
    readonly Action _touched;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Shown))] string _label;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DecimalsInvalid))] string _decimals;
    /// <summary>A text line's text (<see cref="IsText"/>).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Shown))] string _text;
    /// <summary>Start on a new page: a new printed (PDF) page starts at this item.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Shown))] bool _newPage;
    /// <summary>Start each tab on a new page (<see cref="IsMarkedTabs"/>).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Shown))] bool _eachTabNewPage;

    public ReportItemViewModel(ReportItem item, ReportItemCatalog catalog, Action touched)
    {
        _item = item.Clone();
        _touched = touched;
        Def = catalog.Find(item.Key ?? "");
        _label = item.Label ?? "";
        _decimals = item.Decimals?.ToString(CultureInfo.InvariantCulture) ?? "";
        _text = item.Text ?? "";
        _newPage = item.NewPage;
        _eachTabNewPage = item.EachTabNewPage;
    }

    public ReportItemDef? Def { get; }
    public string Key => _item.Key ?? "";
    public bool IsKnown => Def != null;
    public bool HasDecimals => Def?.HasDecimals == true;
    /// <summary>A line of fixed text: the label and the text are what it prints.</summary>
    public bool IsText => Def?.Kind == ReportItemKind.Text;
    /// <summary>The marked tabs: they can each start a new printed page.</summary>
    public bool IsMarkedTabs => Def?.Key == ReportItemCatalog.MarkedTabsKey;
    /// <summary>The value's own name (the label the report uses when the design has none).</summary>
    public string Name => Def?.Label ?? Strings.Format("Rd_Unknown", Key);
    public string Group => Def?.Group ?? "";
    public string Shown => (IsText
        ? (Label.Trim() + "  " + Text.Replace("**//", "").Replace("//**", "")).Trim() is { Length: > 0 } t ? t : Name
        : (Label.Trim().Length > 0 ? Label.Trim() : Name) + (Group.Length > 0 ? "  (" + Group + ")" : ""))
        + (NewPage ? "  · " + Strings.Get("Rd_NewPage") : "")   // The break shows in the list
        + (IsMarkedTabs && EachTabNewPage ? "  · " + Strings.Get("Rd_EachTabNewPage") : "");

    partial void OnLabelChanged(string value) => _touched();
    partial void OnTextChanged(string value) => _touched();
    partial void OnDecimalsChanged(string value) => _touched();
    partial void OnNewPageChanged(bool value) => _touched();
    partial void OnEachTabNewPageChanged(bool value) => _touched();

    /// <summary>The decimals box holds text that is not a digit 0-9 (shown red; the item keeps its old value).</summary>
    public bool DecimalsInvalid => HasDecimals && Decimals.Trim().Length > 0 && ParsedDecimals == null;

    int? ParsedDecimals =>
        int.TryParse(Decimals.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var d) ? Math.Clamp(d, 0, 9) : null;

    public ReportItem ToItem() => new()
    {
        Key = Key,
        Label = Label.Trim().Length > 0 ? Label.Trim() : null,
        Decimals = HasDecimals && ParsedDecimals is { } d ? d : Def == null ? _item.Decimals : null,
        Text = IsText ? Text : Def == null ? _item.Text : null,
        NewPage = NewPage,
        EachTabNewPage = IsMarkedTabs ? EachTabNewPage : Def == null && _item.EachTabNewPage,
    };
}
