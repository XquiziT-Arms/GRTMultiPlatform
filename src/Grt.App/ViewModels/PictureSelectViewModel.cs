// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>One of GRT's pictures in the Select picture.. list.</summary>
public sealed record PictureChoice(string Uuid, string Name)
{
    public override string ToString() => Name;
}

/// <summary>GRT's Select picture..: the DB's pictures by name (select uuid,name from image where geloescht=0 order by
/// name), narrowed by the filter text, with the selected one shown beside the list.</summary>
public sealed partial class PictureSelectViewModel : ObservableObject
{
    readonly ReloadingDb _db;
    readonly IReadOnlyList<PictureChoice> _all;

    public PictureSelectViewModel(ReloadingDb db)
    {
        _db = db;
        _all = db.Images().Select(i => new PictureChoice(i.Uuid, i.Name)).ToList();
        _items = _all;
    }

    [ObservableProperty]
    IReadOnlyList<PictureChoice> _items;

    [ObservableProperty]
    string _filter = "";

    partial void OnFilterChanged(string value)
    {
        var words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Items = words.Length == 0 ? _all
            : _all.Where(c => words.All(w => c.Name.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(CanSelect))]
    PictureChoice? _selected;

    public bool CanSelect => Selected != null;

    public Bitmap? Preview =>
        Selected == null || _db.Image(Selected.Uuid) is not { } data ? null : PropellantPhotosViewModel.Decode(PowderWatermark.Mark(data));
}
