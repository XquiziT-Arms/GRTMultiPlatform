// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>A propellant's Picture and Detail picture (GRT's propellant window tabs, PropellantPhoto): the one of
/// the current tab, shown scaled to fit; a click opens it in the system viewer. In the editor, Set picture.. (a JPEG
/// file), Select picture.. (one of GRT's) and Delete picture change the current tab's picture; Apply puts the
/// changes into the saved entry.</summary>
public sealed partial class PropellantPhotosViewModel : ObservableObject, IDisposable
{
    public const int MaxDecodeWidth = 2560;

    readonly ReloadingDb? _db;
    readonly IDialogs? _dialogs;
    UserEntry _entry;
    bool _changed;

    public PropellantPhotosViewModel(UserEntry entry, ReloadingDb? db, IDialogs? dialogs)
    {
        _entry = entry;
        _db = db;
        _dialogs = dialogs;
    }

    /// <summary>0 the Picture, 1 the Detail picture.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Image), nameof(HasImage))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand), nameof(ShowCommand))]
    int _index;

    public string Tag => Index == 1 ? PropellantPhoto.Detail : PropellantPhoto.Picture;

    /// <summary>The current tab's JPEG, or null.</summary>
    public byte[]? Data => PropellantPhoto.Get(_entry, Tag, _db);

    /// <summary>The current tab's picture as shown and opened: a photo from GRT's database carries the GMP mark
    /// (<see cref="PowderWatermark"/>), the user's own picture is as stored.
    /// Kept per tab until the picture changes (it was one or two DB reads and a new mark on
    /// every read). GMP Web shows these bytes too.</summary>
    public byte[]? Shown
    {
        get
        {
            if (_shown.TryGetValue(Tag, out var shown)) return shown;
            var data = Data;
            return _shown[Tag] = data != null && _entry.Child(Tag) == null ? PowderWatermark.Mark(data) : data;
        }
    }

    readonly Dictionary<string, byte[]?> _shown = [];
    readonly Dictionary<string, Bitmap?> _bitmaps = [];

    public Bitmap? Image
    {
        get
        {
            if (!_bitmaps.TryGetValue(Tag, out var b)) _bitmaps[Tag] = b = Decode(Shown);
            return b;
        }
    }

    public bool HasImage => Image != null;

    /// <summary>Opens the picture in the system viewer, as GRT writes it to a temporary .jpg.</summary>
    internal Func<string, bool> Opener { get; set; } = SystemOpener.Open;

    [RelayCommand(CanExecute = nameof(HasImage))]
    async Task Show()
    {
        if (Shown is not { } data) return;
        var name = Name();
        string path;
        try
        {
            path = GalleryImages.WriteTemp(new GalleryItem(name, "jpg", 0, 0, data));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (_dialogs != null) await _dialogs.ShowErrorAsync(Strings.Format("Error_OpenFailed", name, e.Message));
            return;
        }
        if (!Opener(path) && _dialogs != null) await _dialogs.ShowErrorAsync(Strings.Format("Help_OpenFailed", path));
    }

    // The picture's name in GRT: the nested user picture's, else the propellant's maker and name.
    string Name()
    {
        var own = _entry.Child(Tag)?.Get("name");
        if (!string.IsNullOrWhiteSpace(own)) return own;
        return $"{_entry.Get("mname")} {_entry.Get("pname")} {(Index == 1 ? "D" : "S")}".Trim() + ".jpg";
    }

    /// <summary>Set picture..: a picture file becomes the current tab's picture, as JPEG (GRT's only type).</summary>
    [RelayCommand]
    async Task Set()
    {
        if (_dialogs == null || await _dialogs.OpenPictureAsync(null) is not { } path) return;
        var name = Path.GetFileName(path);
        byte[] data;
        try
        {
            data = BoundedFile.ReadAllBytes(path, GalleryImages.MaxFileBytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FileTooLargeException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_OpenFailed", name, e.Message));
            return;
        }
        if (GalleryImages.ToJpeg(data) is not { } jpeg)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Photo_NoPicture", name));
            return;
        }
        Change(PropellantPhoto.Set(_entry, Tag, Path.ChangeExtension(name, ".jpg"), jpeg, DateTime.Now, UserDb.UserName));
    }

    /// <summary>Select picture..: one of GRT's pictures.</summary>
    [RelayCommand]
    async Task Select()
    {
        if (_dialogs == null || _db == null) return;
        if (await _dialogs.SelectPictureAsync(new PictureSelectViewModel(_db)) is not { } uuid) return;
        Change(PropellantPhoto.Select(_entry, Tag, uuid));
    }

    [RelayCommand(CanExecute = nameof(HasPictureSet))]
    void Delete() => Change(PropellantPhoto.Delete(_entry, Tag));

    bool HasPictureSet() => _entry.Get(PropellantPhoto.UuidVar(Tag)).Length > 0 || _entry.Child(Tag) != null;

    void Change(UserEntry entry)
    {
        _entry = entry;
        _changed = true;
        _shown.Remove(Tag);
        _bitmaps.Remove(Tag, out var old);
        OnPropertyChanged(nameof(Image));   // the view takes the new picture first,
        OnPropertyChanged(nameof(HasImage));
        old?.Dispose();                      // then the old one's native memory goes
        DeleteCommand.NotifyCanExecuteChanged();
        ShowCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Frees the decoded pictures (arrowing through powders kept every one until the GC ran).
    /// Called once nothing shows this view any more.</summary>
    public void Dispose()
    {
        foreach (var b in _bitmaps.Values) b?.Dispose();
        _bitmaps.Clear();
        _shown.Clear();
    }

    /// <summary>The saved entry with this view's pictures: both uuid vars and nested pictures, when one changed.</summary>
    public UserEntry Apply(UserEntry result)
    {
        if (!_changed) return result;
        foreach (var tag in new[] { PropellantPhoto.Picture, PropellantPhoto.Detail })
            result = result.With(PropellantPhoto.UuidVar(tag), _entry.Get(PropellantPhoto.UuidVar(tag)))
                .WithChild(tag, _entry.Child(tag));
        return result;
    }

    internal static Bitmap? Decode(byte[]? data)
    {
        if (data == null || data.Length == 0 || GalleryImages.TooLarge(data)) return null;
        try
        {
            // the width from the header: a wide picture is decoded once, at the width shown
            int width;
            using (var codec = SkiaSharp.SKCodec.Create(new MemoryStream(data))) width = codec?.Info.Width ?? 0;
            using var s = new MemoryStream(data);
            return width > MaxDecodeWidth ? Bitmap.DecodeToWidth(s, MaxDecodeWidth) : new Bitmap(s);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
