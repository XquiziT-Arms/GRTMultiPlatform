// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Fields;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

public enum GunEditMode { Import, New, Edit }

/// <summary>GRT's gun editor: the gun's data in a scratch load, edited in the load's grid rows and units. The open
/// load's projectile (when one is open) is copied in so eff. case volume and projectile path can be worked out; Result saves only the
/// gun's sections (GunData.FromLoad), on top of the gun's old data so what GRT put there survives.</summary>
public sealed partial class GunEditorViewModel : ObservableObject
{
    readonly UserEntry _entry;
    readonly ReloadingDb _db;
    readonly UserDb _user;
    readonly IDialogs _dialogs;
    readonly Func<UnitSet> _units;
    readonly IReadOnlyList<FieldViewModel> _shown;

    public GunEditorViewModel(GunEditMode mode, UserEntry entry, LoadDocument? load, ReloadingDb db, UserDb user, IDialogs dialogs, Func<UnitSet> units)
    {
        _entry = entry;
        _db = db;
        _user = user;
        _dialogs = dialogs;
        _units = units;
        Title = Strings.Get("GunDb_Editor_" + mode);
        _name = entry.Get("name");
        _description = entry.Get("descr");
        Scratch = GunData.Read(entry.Get("data"))?.Data ?? LoadDocument.CreateEmpty();
        if (load?.Snapshot().Root!.Element("InnerBallistikInput")!.Element("projectile") is { } projectile)
            Scratch.ReplaceSection(projectile);
        var groups = FieldCatalog.Groups
            .Select(g => new FieldGroupViewModel(g, g.Fields.Select(f => new FieldViewModel(Scratch, f, _units, blankWhenMissing: true)).ToList()))
            .ToList();
        PickCaliberCommand = new AsyncRelayCommand<FieldGroupViewModel>(PickCaliberAsync);
        var all = groups.SelectMany(g => g.Fields).ToList();
        FieldViewModel F(string section, string name) => all.Single(f => f.Def.Section == section && f.Def.Name == name);
        LeakageCommand = new AsyncRelayCommand(() => _dialogs.ShowLeakageAsync(
            new LeakageViewModel(Scratch, F("gun", "xe").DisplayUnit!, F("caliber", "Aeff").DisplayUnit!, _dialogs)));
        LeftRows = GridRows.GunLeft(groups, new SearchActions(PickCaliberCommand));
        RightRows = GridRows.GunRight(groups, LeakageCommand);
        var shown = LeftRows.Concat(RightRows).OfType<FieldViewModel>().ToList();
        foreach (var f in shown)
            f.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(FieldViewModel.IsInvalid)) OnPropertyChanged(nameof(CanSave)); };
        _shown = shown;
        Scratch.ValueChanged += (_, _, name) =>   // a picked caliber: show its values
        {
            foreach (var f in all)
                if (string.Equals(f.Def.Name, name, StringComparison.OrdinalIgnoreCase)) f.Refresh();
        };
    }

    public string Title { get; }
    public LoadDocument Scratch { get; }
    public IReadOnlyList<object> LeftRows { get; }
    public IReadOnlyList<object> RightRows { get; }
    public IAsyncRelayCommand<FieldGroupViewModel> PickCaliberCommand { get; }
    /// <summary>The ★ on the gun's "Gas-Leakage (gas losses)" row: the editor over Scratch, so saving the gun keeps it.</summary>
    public IAsyncRelayCommand LeakageCommand { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    string _name;

    /// <summary>The database filters kept for the run (the caliber picker's); null: it starts at All.</summary>
    public DbFilterPrefs? DbFilters { get; init; }

    [ObservableProperty] string _description;

    public bool CanSave => Name.Trim().Length > 0 && _shown.All(f => !f.IsInvalid);

    public UserEntry Result()
    {
        var name = Name.Trim();
        var old = _entry.Get("data");
        return _entry.With("name", name).With("descr", Description)
            .With("data", GunData.FromLoad(Scratch, name, old.Length > 0 ? old : null));
    }

    /// <summary>The picked caliber's inputs and caliberfile, so the gun never keeps the previous caliber's file.
    /// New and Edit open the Cartridge Designer, as in every caliber picker.</summary>
    async Task PickCaliberAsync(FieldGroupViewModel? _)   // the group is always the caliber
    {
        var picker = DbPickerViewModel.Create(_db, _user, "caliber", _dialogs, _units, filterPrefs: DbFilters);
        if (await _dialogs.PickAsync(picker) is { } item)
            await DbPickerViewModel.ApplyAsync(_db, _dialogs, "caliber", item, Scratch);
    }
}
