// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>One gun in the list. Settings is null when its data can't be read (it is still listed, deletable
/// and exportable). Date: last change, else creation, as stored (yyyy-MM-dd).</summary>
public sealed record GunRow(UserEntry Entry, GunSettings? Settings)
{
    public string Name => Entry.Get("name");
    public string Date => Entry.Get("mdate") is { Length: > 0 } m ? m : Entry.Get("cdate");
}

/// <summary>GRT's Gun Database window over the user's gun.xml. Every change is written at once
/// and the list re-read; an unreadable file is shown and never written. Without a load (Extras ▸ Gun Database, the
/// toolbar or Ctrl+F4 with no load open) it stands alone: Close instead of Cancel / Use in the load.</summary>
public sealed partial class GunDbViewModel : ObservableObject
{
    const string Table = "gun";
    readonly LoadDocument? _load;
    readonly ReloadingDb _db;
    readonly UserDb _user;
    readonly IDialogs _dialogs;
    readonly Func<UnitSet> _units;

    public GunDbViewModel(LoadDocument? load, ReloadingDb db, UserDb user, IDialogs dialogs, Func<UnitSet> units)
    {
        _units = units;
        _load = load;
        _db = db;
        _user = user;
        _dialogs = dialogs;
        Refresh();
    }

    /// <summary>The database filters kept for the run, for the gun editor's caliber picker; null: it starts at All.</summary>
    public DbFilterPrefs? DbFilters { get; init; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty))] IReadOnlyList<GunRow> _rows = [];

    /// <summary>No guns yet (and the file is readable): the list shows how to add one.</summary>
    public bool IsEmpty => Rows.Count == 0 && UserError == null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply), nameof(ApplyTip))]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand), nameof(EditCommand), nameof(DeleteCommand), nameof(ExportCommand))]
    GunRow? _selected;

    /// <summary>Why gun.xml can't be read, or null.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewCommand), nameof(CopyCommand), nameof(EditCommand), nameof(DeleteCommand),
        nameof(ImportCommand), nameof(ExportCommand))]
    string? _userError;

    /// <summary>Opened without a load: nothing to put a gun on, so the window shows Close only (GRT's stand-alone window).</summary>
    public bool IsStandalone => _load == null;

    public bool CanApply => _load != null && Selected != null && !_load.Locked;
    public string? ApplyTip => _load?.Locked == true ? Strings.Get("GunDb_Locked") : null;

    bool CanWrite() => UserError == null;
    bool HasSelected() => CanWrite() && Selected != null;

    /// <summary>Re-reads gun.xml; selects <paramref name="select"/>, else keeps the selected gun if it is still there.</summary>
    public void Refresh(UserEntry? select = null)
    {
        var keep = select ?? Selected?.Entry;
        UserError = _user.Error(Table) is { } err ? Strings.Format("UserDb_Failed", err) : null;
        Rows = UserError != null ? [] : _user.Entries(Table)
            .Select(e => new GunRow(e, GunData.Read(e.Get("data"))))
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        Selected = keep == null ? null : Rows.FirstOrDefault(r => r.Entry.SameAs(keep));
    }

    /// <summary>Selects the gun the load already has; false when there is none. First the gun with the load's name and
    /// values (GunData.Matches). Else a gun with the load's values under another name, the load's name without
    /// " CopyN" first (a load named "Krieger-1 Copy1" holds Krieger-1). Else, for a "… CopyN" load, the gun
    /// it is a copy of.</summary>
    public bool SelectMatch()
    {
        if (_load == null) return false;
        var name = _load.Get("gun", "GunName") ?? "";
        var original = OriginalName(name);
        Selected = Rows.FirstOrDefault(r => r.Settings is { } s && GunData.Matches(s, _load))
            ?? Rows.Where(r => r.Settings is { } s && GunData.SameValues(s, _load))
                .OrderBy(r => string.Equals(OriginalName(r.Name), original, StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault()
            ?? (original != name ? Rows.FirstOrDefault(r => string.Equals(r.Name, original, StringComparison.OrdinalIgnoreCase)) : null);
        return Selected != null;
    }

    /// <summary>The name without trailing " CopyN" parts (as FreeName adds them): "Krieger-1 Copy1" → "Krieger-1".</summary>
    internal static string OriginalName(string name) => CopySuffix().Replace(name.Trim(), "");

    [System.Text.RegularExpressions.GeneratedRegex(@"(\s+Copy\d+)+$")]
    private static partial System.Text.RegularExpressions.Regex CopySuffix();

    /// <summary>GRT's "Add to DB" from the no-match prompt: the load's gun in the editor ([Import..]), saved on OK
    /// (… CopyN when the name is taken) and selected.</summary>
    public Task ImportFromLoadAsync() => Guard(async () =>
    {
        if (_load == null) return null;
        var name = (_load.Get("gun", "GunName") ?? "").Trim() is { Length: > 0 } n ? n : "noname";
        name = FreeName(name);
        var entry = DbEntry.Blank(Table).With("name", name).With("data", GunData.FromLoad(_load, name));
        return await EditUniqueAsync(GunEditMode.Import, entry, null) is { } gun ? AddGun(gun) : null;
    });

    /// <summary>Puts the selected gun on the load; false (and why) when its data can't be read or nothing applies.</summary>
    public async Task<bool> ApplyAsync()
    {
        if (!CanApply) return false;
        if (Selected!.Settings is not { } gun)
        {
            await _dialogs.ShowErrorAsync(Strings.Get("GunDb_Unreadable"));
            return false;
        }
        try
        {
            GunData.ApplyTo(gun, _load!);
            return true;
        }
        catch (InvalidOperationException)   // locked by a plugin meanwhile
        {
            await _dialogs.ShowErrorAsync(Strings.Get("GunDb_Locked"));
            return false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanWrite))]
    Task NewAsync() => Guard(async () =>
    {
        var entry = DbEntry.Blank(Table).With("name", FreeName("noname"));
        return await EditUniqueAsync(GunEditMode.New, entry, null) is { } gun ? AddGun(gun) : null;
    });

    /// <summary>New with a copy: the selected gun in the editor under a free name (… CopyN), saved as a new gun.</summary>
    [RelayCommand(CanExecute = nameof(HasSelected))]
    Task CopyAsync() => Guard(async () =>
    {
        if (await Readable() is not { } row) return null;
        var entry = row.Entry.With("name", FreeName(row.Name));
        return await EditUniqueAsync(GunEditMode.New, entry, null) is { } gun ? AddGun(gun) : null;
    });

    [RelayCommand(CanExecute = nameof(HasSelected))]
    Task EditAsync() => Guard(async () =>
    {
        if (await Readable() is not { } row) return null;
        if (await EditUniqueAsync(GunEditMode.Edit, row.Entry, row.Entry) is not { } edited) return null;
        try
        {
            return _user.Update(Table, row.Entry, edited);
        }
        catch (UserEntryGoneException)
        {
            return await _dialogs.ConfirmAsync(Strings.Get("UserDb_Gone"), Strings.Get("Editor_Save"))
                ? AddGun(edited)
                : null;
        }
    });

    [RelayCommand(CanExecute = nameof(HasSelected))]
    Task DeleteAsync() => Guard(async () =>
    {
        var entry = Selected!.Entry;
        if (await _dialogs.ConfirmAsync(Strings.Format("UserDb_ConfirmDelete", entry.Get("name")), Strings.Get("GunDb_Delete")))
            _user.Delete(Table, entry);
        return null;
    });

    /// <summary>GRT's File ▸ Save changes (Ctrl+S). Every change is already in gun.xml when it is made, so nothing is
    /// lost on Close; this re-reads the file and shows what is saved.</summary>
    [RelayCommand]
    void Save() => Refresh();

    [RelayCommand(CanExecute = nameof(CanWrite))]
    Task ImportAsync() => Guard(async () =>
    {
        await DbPickerViewModel.ImportFiles(_dialogs, await _dialogs.OpenUserFilesAsync(), path => _user.Import(path, Table, NameInData));
        return null;
    });

    [RelayCommand(CanExecute = nameof(HasSelected))]
    Task ExportAsync() => Guard(async () =>
    {
        var entry = Selected!.Entry;
        if (await _dialogs.SaveUserFileAsync(Table, Services.SafeFileName.Of(entry.Get("name"), Table)) is not { } path) return null;
        try { _user.Export(Table, [entry], path); }
        catch (UserDbLiveFileException e) { await _dialogs.ShowErrorAsync(DbPickerViewModel.ExportLiveText(e)); }
        return null;
    });

    /// <summary>The editor's gun, asked again with the edits kept until its name is no other gun's (guns are found by
    /// name, so two of one name can't be told apart). <paramref name="old"/> is the gun being edited. Null when canceled.</summary>
    async Task<UserEntry?> EditUniqueAsync(GunEditMode mode, UserEntry entry, UserEntry? old)
    {
        while (true)
        {
            var editor = new GunEditorViewModel(mode, entry, _load, _db, _user, _dialogs, _units) { DbFilters = DbFilters };
            if (!await _dialogs.EditGunAsync(editor)) return null;
            entry = editor.Result();
            if (!Taken(old).Contains(DbEntry.Key(Table, entry))) return entry;
            await _dialogs.ShowErrorAsync(Strings.Format("GunDb_NameTaken", entry.Get("name")));
        }
    }

    HashSet<string> Taken(UserEntry? old) =>
        _user.Entries(Table).Where(e => old == null || !e.SameAs(old)).Select(e => DbEntry.Key(Table, e)).ToHashSet();

    /// <summary><paramref name="name"/>, or "… CopyN" when a gun has it, so the editor shows the name it will be saved as.</summary>
    string FreeName(string name)
    {
        var taken = Taken(null);
        if (!taken.Contains(DbEntry.Key(Table, "", name, ""))) return name;
        for (int n = 1; ; n++)
            if (!taken.Contains(DbEntry.Key(Table, "", $"{name} Copy{n}", ""))) return $"{name} Copy{n}";
    }

    /// <summary>Adds a gun; when the user DB renamed it ("… CopyN") its data's GunName is made to match.</summary>
    UserEntry AddGun(UserEntry entry, IReadOnlyCollection<string>? takenKeys = null) =>
        _user.Add(Table, entry, takenKeys, NameInData);

    /// <summary>A gun being added (by us or Import..) with its data's GunName set to its stored name, so Apply and
    /// GunData.Matches see the same name as the list. Unreadable data, or data already named so, is left as is.</summary>
    static UserEntry NameInData(UserEntry entry)
    {
        var name = entry.Get("name");
        var data = entry.Get("data");
        return GunData.Read(data) is not { } gun || gun.Name == name
            ? entry
            : entry.With("data", GunData.FromLoad(gun.Data, name, data));
    }

    /// <summary>The selected gun when its data can be read; else says so and gives null.</summary>
    async Task<GunRow?> Readable()
    {
        if (Selected is { Settings: not null } row) return row;
        await _dialogs.ShowErrorAsync(Strings.Get("GunDb_Unreadable"));
        return null;
    }

    /// <summary>Runs a change, shows a file error instead of throwing, then re-reads the list and selects the
    /// changed gun.</summary>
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
            await _dialogs.ShowErrorAsync(Strings.Format("UserDb_Failed", e.Message));
        }
        Refresh(changed);
    }
}
