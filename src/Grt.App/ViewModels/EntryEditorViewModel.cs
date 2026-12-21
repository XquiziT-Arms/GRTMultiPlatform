// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using Grt.App.Fields;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>One user entry in the field grid: the entry fills a scratch load (DbEntry.Apply), the grid edits it with
/// the load's units and validation, and Result writes back only the columns that changed (DbEntry.Merge), so GRT's
/// raw numbers and unknown fields survive.</summary>
public sealed class EntryEditorViewModel : ObservableObject, IDisposable
{
    readonly string _table;
    readonly UserEntry _entry;
    readonly IReadOnlyList<(string Column, string Value)> _before;

    public EntryEditorViewModel(string table, UserEntry entry, Func<UnitSet> units, string title,
        ReloadingDb? db = null, IDialogs? dialogs = null)
    {
        _table = table;
        _entry = entry;
        Title = title;
        Document = LoadDocument.CreateEmpty();
        DbEntry.Apply(table, entry.Get, Document);
        _before = DbEntry.FromLoad(table, Document);
        var inputs = DbEntry.LoadFields(table);
        Fields = FieldCatalog.Groups.Single(g => g.Section == table).Fields
            .Where(f => inputs.Contains(f.Name))
            .Select(f => new FieldViewModel(Document, f, units))
            .ToList();
        if (table == "projectile") Fields = WithTailAssist(Fields, dialogs);
        _name = Fields.FirstOrDefault(f => f.Def.Name == DbEntry.NameInput(table));
        foreach (var f in Fields)
            f.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(FieldViewModel.IsInvalid)
                    && !(f == _name && e.PropertyName == nameof(FieldViewModel.Text))) return;
                OnPropertyChanged(nameof(CanSave));
                OnPropertyChanged(nameof(SaveTip));
            };
        HasNotes = table is "projectile" or "propellant";
        _notes = entry.Get("descr");
        Notes = _notes;
        if (table == "propellant") Photos = new PropellantPhotosViewModel(entry, db, dialogs);
        // GRT's Edit Projectile has the UBCS chart (and the ◇) on Construction / Material
        if (table == "projectile" && dialogs != null && Fields.FirstOrDefault(f => f.Def.Name == "gUBCS") is { } ubcs)
        {
            ubcs.Edit = UbcsViewModel.Command(ubcs, dialogs);
            ubcs.InfoWindow = new CommunityToolkit.Mvvm.Input.AsyncRelayCommand(() => dialogs.ShowInfoMaterialAsync(new InfoMaterialViewModel()));
        }
    }

    /// <summary>As on the main screen, Tail type comes before the tail's sizes (three lines
    /// up), has GRT's ★ Assist - Projectile tail, and greys the sizes while it is flatbase.</summary>
    static IReadOnlyList<FieldViewModel> WithTailAssist(IReadOnlyList<FieldViewModel> fields, IDialogs? dialogs)
    {
        FieldViewModel? F(string name) => fields.FirstOrDefault(f => f.Def.Name == name);
        if (F("gTailType") is not { } tail || F("gtailh") is not { } l || F("gTailDiaA") is not { } a || F("gTailDiaB") is not { } b)
            return fields;
        var list = fields.Where(f => f != tail).ToList();
        list.Insert(list.IndexOf(l), tail);
        if (dialogs != null)
            tail.Assist = new CommunityToolkit.Mvvm.Input.AsyncRelayCommand(() => dialogs.ShowTailAsync(new TailViewModel(tail, l, a, b)));
        GridRows.MuteOnFlatBase(tail, [l, a, b]);
        // Changing the tail type to flatbase blanks the sizes (empty boxes, stored as 0 as
        // GRT reads an empty box); opening a flatbase entry that still has sizes keeps them.
        var was = tail.BaseValue;
        tail.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(FieldViewModel.BaseValue)) return;
            var now = tail.BaseValue;
            bool toFlat = now is null or 0 && was is not (null or 0);
            was = now;
            if (!toFlat) return;
            foreach (var size in new[] { l, a, b })
                if (size.Text.Length > 0) size.Text = "";
        };
        return list;
    }

    /// <summary>A powder's Picture and Detail picture (GRT's propellant tabs); null for other tables.</summary>
    public PropellantPhotosViewModel? Photos { get; }

    /// <summary>Frees the pictures' decoded bitmaps, once the editor or panel is gone.</summary>
    public void Dispose() => Photos?.Dispose();

    public bool HasPhotos => Photos != null;

    /// <summary>The editor is taller with the pictures below the values; both follow View ▸ Text size like {l:Scaled}.</summary>
    public double WindowHeight => (HasPhotos ? 800 : 560) * ViewLook.Current.Sizes.Gui;

    readonly string _notes;

    /// <summary>A bullet or powder has a notes box (GRT's descr); a caliber's notes are in the Cartridge
    /// Designer.</summary>
    public bool HasNotes { get; }

    public string Notes { get; set; } = "";

    public string Title { get; }

    /// <summary>The DB table the entry belongs to ("caliber", "projectile", "propellant").</summary>
    public string Table => _table;
    public LoadDocument Document { get; }
    public IReadOnlyList<FieldViewModel> Fields { get; }
    readonly FieldViewModel? _name;

    /// <summary>A blank entry got into the user database in testing, so Save also needs a name (the maker may stay
    /// empty).</summary>
    bool HasName => _name == null || _name.Text.Trim().Length > 0;

    public bool CanSave => HasName && Fields.All(f => !f.IsInvalid);

    /// <summary>Why Save is grayed out; null while it can save.</summary>
    public string? SaveTip => !Fields.All(f => !f.IsInvalid) ? Strings.Get("Editor_FixFields")
        : !HasName ? Strings.Get("Editor_NeedName") : null;

    public UserEntry Result()
    {
        var r = DbEntry.Merge(_entry, _before, DbEntry.FromLoad(_table, Document));
        r = HasNotes && Notes != _notes ? r.With("descr", Notes) : r;
        return Photos?.Apply(r) ?? r;
    }
}
