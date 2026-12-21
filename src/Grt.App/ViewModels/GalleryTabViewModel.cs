// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.Xml.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>Gallery items cut or copied, as stored (GRT's JSON clipboard of {name, type, data}); one for the app, so
/// items go from one load to another.</summary>
public sealed class GalleryClipboard
{
    public static GalleryClipboard App { get; } = new();

    IReadOnlyList<XElement> _items = [];

    public IReadOnlyList<XElement> Items
    {
        get => _items.Select(i => new XElement(i)).ToList();
        set => _items = value.Select(i => new XElement(i)).ToList();
    }
}

/// <summary>GRT's gallery tab (rdiaGallery) and its context menu: cards to select, and Show..,
/// Change Name/Description.., Add as new shot group (calculator).., Rotate image left / right, Add.., Save as..,
/// Cut, Copy, Paste, Delete, Select all. Every edit is one undo step of the stored tab.</summary>
public sealed partial class GalleryTabViewModel : AppendixTabViewModel, IDisposable
{
    readonly LoadDocument _doc;
    readonly IDialogs _dialogs;
    readonly GalleryClipboard _clipboard;
    int _position;
    XElement? _shown;

    public GalleryTabViewModel(GalleryTab tab, LoadDocument doc, IDialogs dialogs, GalleryClipboard? clipboard = null)
        : base(tab, "IconGallery", doc)
    {
        _doc = doc;
        _dialogs = dialogs;
        _clipboard = clipboard ?? GalleryClipboard.App;
        _position = tab.Position;
        Rebuild(tab.Items, Live(), []);
    }

    public ObservableCollection<GalleryCardViewModel> Cards { get; } = [];

    /// <summary>GRT's kTextAddFileNote shows on an empty gallery.</summary>
    public bool IsEmpty => Cards.Count == 0;
    /// <summary>The pictures and files on the tab, shown after its title.</summary>
    public int ItemCount => Cards.Count;
    public int SelCount => Cards.Count(c => c.IsSelected);

    /// <summary>Opens a file in the system viewer; false when nothing could open it. Tests replace it.</summary>
    public Func<string, bool> Opener { get; set; } = SystemOpener.Open;
    /// <summary>The system clipboard's pictures or files as gallery items, or null when it holds none (the view sets
    /// it; GRT's paste takes a clipboard picture first).</summary>
    public Func<Task<IReadOnlyList<XElement>?>>? ReadSystemClipboard { get; set; }
    /// <summary>Puts the copied items on the system clipboard as well (best effort; the view sets it).</summary>
    public Func<IReadOnlyList<GalleryItem>, Task>? WriteSystemClipboard { get; set; }

    bool CanEdit => !_doc.Locked;
    GalleryCardViewModel? Single => SelCount == 1 ? Cards.First(c => c.IsSelected) : null;

    /// <summary>A click on a card: only it is selected, or with Ctrl/Cmd it is added to or taken out of the selection.</summary>
    public void Click(GalleryCardViewModel card, bool toggle)
    {
        if (!Cards.Contains(card)) return;
        if (toggle) card.IsSelected = !card.IsSelected;
        else foreach (var c in Cards) c.IsSelected = c == card;
        SelectionChanged();
    }

    /// <summary>A right-click: a card not selected becomes the only one selected; a selected card keeps the selection.</summary>
    public void SelectForMenu(GalleryCardViewModel? card)
    {
        if (card == null || card.IsSelected || !Cards.Contains(card)) return;
        Click(card, false);
    }

    /// <summary>The menu's items enabled for the selection and the lock as they are now.</summary>
    public void MenuOpening() => SelectionChanged();

    public override void Update(AppendixTab tab)
    {
        _position = tab.Position;
        Refresh(null);
    }

    // ---- the menu ----------------------------------------------------------------------------------------------

    bool OneSelected() => SelCount == 1;
    bool OnePicture() => Single is { Item.IsPicture: true } && CanEdit;
    bool OneEditable() => SelCount == 1 && CanEdit;
    bool AnySelected() => SelCount > 0;
    bool AnyEditable() => SelCount > 0 && CanEdit;
    bool Editable() => CanEdit;

    /// <summary>Show..: the item in the system viewer, a picture as a temporary .jpg.</summary>
    [RelayCommand(CanExecute = nameof(OneSelected))]
    async Task Show()
    {
        if (Single is not { } card) return;
        if (!GalleryImages.CanShow(card.Item))
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Gallery_ShowBlocked", card.Item.Name));
            return;
        }
        string path;
        try
        {
            path = GalleryImages.WriteTemp(card.Item);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_OpenFailed", card.Item.Name, e.Message));
            return;
        }
        if (!Opener(path)) await _dialogs.ShowErrorAsync(Strings.Format("Help_OpenFailed", path));
    }

    /// <summary>Change Name/Description..: the item's name in a one-line box.</summary>
    [RelayCommand(CanExecute = nameof(OneEditable))]
    async Task Rename()
    {
        if (Single is not { } card) return;
        var name = await _dialogs.AskTextAsync(Strings.Plain("Gallery_Rename"), card.Item.Name);
        if (name == null || name == card.Item.Name) return;
        Write(t => GalleryEdit.Rename(t, card.Index, name), [card.Index]);
    }

    /// <summary>Add as new shot group (calculator)..: a new Shot group tab holding the picture, then shown.</summary>
    [RelayCommand(CanExecute = nameof(OnePicture))]
    void AddShotGroup()
    {
        if (Single is not { } card || !CanEdit) return;
        var item = card.Item;
        var sheet = new ShotGroupSheet(Strings.Get("Sg_NewSheet") + ": " + item.Name)
        {
            HasFocus = false,
            Picture = new ShotGroupPicture(item.Name, item.Type, item.Width, item.Height, item.Data),
            Groups = [new ShotGroup(Strings.Format("Sg_GroupName", 1))],
        };
        long id;
        try
        {
            id = _doc.AddAppendixTab(ShotGroupFile.Element(sheet, 0));
        }
        catch (InvalidOperationException) when (_doc.Locked)
        {
            return;
        }
        ShotGroupAdded?.Invoke(id);
    }

    /// <summary>After Add as new shot group: the new tab's ID, for the load's view to switch to it.</summary>
    public Action<long>? ShotGroupAdded { get; set; }

    [RelayCommand(CanExecute = nameof(OnePicture))]
    void RotateLeft() => Rotate(false);

    [RelayCommand(CanExecute = nameof(OnePicture))]
    void RotateRight() => Rotate(true);

    void Rotate(bool right)
    {
        if (Single is not { } card || GalleryImages.Rotate(card.Item, right) is not { } turned) return;
        Write(t => GalleryEdit.Replace(t, card.Index, turned), [card.Index]);
    }

    /// <summary>Add..: files picked in "Add files..", added at the end, each a picture when it is one, else the file
    /// itself (GRT added pictures only; the user may want other files too).</summary>
    [RelayCommand(CanExecute = nameof(Editable))]
    async Task Add() => await AddFilesAsync(await _dialogs.OpenGalleryFilesAsync(), filesToo: true);

    /// <summary>Files dropped on the gallery: each a picture when it is one, else the file itself (GRT's AddFile).</summary>
    public Task AddDroppedAsync(IEnumerable<string> paths) => AddFilesAsync(paths.ToList(), filesToo: true);

    // Files are read and pictures decoded off the UI thread; a file or picture too large to take is refused by name.
    async Task AddFilesAsync(IReadOnlyList<string> paths, bool filesToo)
    {
        var (items, tooLarge, errors) = await Task.Run(() => Take(paths, filesToo));
        foreach (var e in errors) await _dialogs.ShowErrorAsync(e);
        if (tooLarge.Count > 0)
            await _dialogs.ShowErrorAsync(Strings.Format("Gallery_TooLarge", string.Join(", ", tooLarge.Select(n => $"\"{n}\""))));
        Append(items);
    }

    static (List<XElement> Items, List<string> TooLarge, List<string> Errors) Take(IReadOnlyList<string> paths, bool filesToo)
    {
        var items = new List<XElement>();
        var tooLarge = new List<string>();
        var errors = new List<string>();
        foreach (var p in paths)
        {
            var name = Path.GetFileName(p);
            try
            {
                var info = new FileInfo(p);
                if (filesToo && !info.Exists) continue;   // a drop of something that is no file
                if (info.Exists && info.Length > GalleryImages.MaxFileBytes) { tooLarge.Add(name); continue; }
                var data = File.ReadAllBytes(p);
                if (GalleryImages.TooLarge(data)) { tooLarge.Add(name); continue; }
                if ((filesToo ? GalleryImages.Item(name, data) : GalleryImages.Picture(name, data)) is { } e) items.Add(e);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                errors.Add(e.Message);
            }
        }
        return (items, tooLarge, errors);
    }

    /// <summary>Save as..: "Save file as", the item's name suggested; a picture as JPEG or PNG by the extension.</summary>
    [RelayCommand(CanExecute = nameof(OneSelected))]
    async Task SaveAs()
    {
        if (Single is not { } card) return;
        var path = await _dialogs.SaveGalleryFileAsync(Services.SafeFileName.Of(card.Item.Name, "Picture"), card.Item.IsPicture);
        if (path == null) return;
        try
        {
            GalleryImages.Save(card.Item, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message));
        }
    }

    /// <summary>Cut: Copy, then Delete.</summary>
    [RelayCommand(CanExecute = nameof(AnyEditable))]
    async Task Cut()
    {
        if (!CanEdit) return;
        var selected = Selected();
        if (selected.Count == 0) return;
        await CopyItems(selected);
        Write(t => GalleryEdit.Remove(t, selected), []);
    }

    /// <summary>Copy: the selected items as stored, for Paste in any gallery (and their pictures for other apps).</summary>
    [RelayCommand(CanExecute = nameof(AnySelected))]
    async Task Copy() => await CopyItems(Selected());

    async Task CopyItems(IReadOnlyList<int> selected)
    {
        if (selected.Count == 0 || Live() is not { } tab) return;
        _clipboard.Items = selected.Select(i => GalleryEdit.Item(tab, i)).ToList();
        if (WriteSystemClipboard != null) await WriteSystemClipboard(selected.Select(i => Cards[i].Item).ToList());
    }

    /// <summary>Paste: a picture or files on the system clipboard, else the items cut or copied in a gallery; added at
    /// the end and selected.</summary>
    [RelayCommand(CanExecute = nameof(Editable))]
    async Task Paste()
    {
        var items = ReadSystemClipboard == null ? null : await ReadSystemClipboard();
        Append(items is { Count: > 0 } ? items : _clipboard.Items);
    }

    /// <summary>Delete: the selected items out, without asking (as GRT).</summary>
    [RelayCommand(CanExecute = nameof(Editable))]
    void Delete()
    {
        var selected = Selected();
        if (selected.Count > 0) Write(t => GalleryEdit.Remove(t, selected), []);
    }

    [RelayCommand]
    void SelectAll()
    {
        foreach (var c in Cards) c.IsSelected = true;
        SelectionChanged();
    }

    // ---- storing -----------------------------------------------------------------------------------------------

    List<int> Selected() => Cards.Where(c => c.IsSelected).Select(c => c.Index).ToList();

    void Append(IReadOnlyList<XElement> items)
    {
        if (items.Count == 0 || Live() is not { } tab) return;
        var first = tab.Elements().Count();
        Write(t => GalleryEdit.Append(t, items), Enumerable.Range(first, items.Count).ToList());
    }

    XElement? Live()
    {
        if (LoadAppendix.Find(_doc, Id) is not { } live) return null;
        _position = live.Position;
        return live.Tab;
    }

    // One edit of the stored tab as one undo step; then the cards again, with `select` selected.
    void Write(Func<XElement, XElement> edit, IReadOnlyCollection<int> select)
    {
        if (!CanEdit || Live() is not { } tab) return;
        try
        {
            _doc.SetAppendixTab(_position, edit(tab));
        }
        catch (ArgumentOutOfRangeException)
        {
        }
        catch (InvalidOperationException) when (_doc.Locked)
        {
        }
        Refresh(select);
    }

    // The cards from the stored tab. Unchanged content keeps the cards and their selection; changed content rebuilds
    // them, selecting `select` (null: the same positions as before, as far as there are items).
    void Refresh(IReadOnlyCollection<int>? select)
    {
        var live = Live();
        if (live == null) return;
        SetTab(LoadAppendix.Parse(live) with { Position = _position, Id = Id });
        var same = _shown != null && XNode.DeepEquals(Content(_shown), Content(live));
        if (same && select == null) { SelectionChanged(); return; }
        Rebuild(((GalleryTab)LoadAppendix.Parse(live)).Items, live, select ?? Selected());
    }

    // A picture that is still there keeps its decoded image (a rename, rotate or delete of one item doesn't decode the others).
    void Rebuild(IReadOnlyList<GalleryItem> items, XElement? live, IReadOnlyCollection<int> select)
    {
        var old = Cards.ToList();
        Cards.Clear();
        _shown = live == null ? null : new XElement(live);
        for (var i = 0; i < items.Count; i++)
        {
            var card = new GalleryCardViewModel(items[i], i) { IsSelected = select.Contains(i) };
            foreach (var o in old)
                if (card.TakeImage(o)) break;
            Cards.Add(card);
        }
        foreach (var c in old) c.Dispose();
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ItemCount));
        SelectionChanged();
    }

    static XElement Content(XElement tab) => new("c", tab.Elements());

    void SelectionChanged()
    {
        OnPropertyChanged(nameof(SelCount));
        ShowCommand.NotifyCanExecuteChanged();
        RenameCommand.NotifyCanExecuteChanged();
        AddShotGroupCommand.NotifyCanExecuteChanged();
        RotateLeftCommand.NotifyCanExecuteChanged();
        RotateRightCommand.NotifyCanExecuteChanged();
        AddCommand.NotifyCanExecuteChanged();
        SaveAsCommand.NotifyCanExecuteChanged();
        CutCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
        PasteCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        foreach (var c in Cards) c.Dispose();
    }
}

/// <summary>A gallery card. The picture is decoded the first time the view asks for it, no wider than twice the
/// card (GRT keeps photos at full size); a non-image or an undecodable picture shows the file icon with its extension.
/// Dispose releases the picture when the cards are rebuilt or the document closes.</summary>
public sealed partial class GalleryCardViewModel(GalleryItem item, int index) : ObservableObject, IDisposable
{
    public const int DecodeWidth = 2560;   // a card as wide as a large pane at 2x scaling

    Bitmap? _image;
    bool _decoded;

    [ObservableProperty] bool _isSelected;

    public GalleryItem Item { get; } = item;
    /// <summary>The item's position among the tab's items.</summary>
    public int Index { get; } = index;
    public string Header { get; } = Strings.Format("Appendix_Card", item.Name, item.Width, item.Height, item.SizeKb);
    public string Extension { get; } = (item.Type.Length > 0 ? item.Type : Path.GetExtension(item.Name).TrimStart('.')).ToUpperInvariant();

    public Bitmap? Image
    {
        get
        {
            if (!_decoded)
            {
                _decoded = true;
                _image = Decode(Item);
            }
            return _image;
        }
    }

    public bool HasImage => Image != null;

    /// <summary>Takes <paramref name="old"/>'s decoded image when it shows the same picture; false (nothing moves) otherwise.</summary>
    internal bool TakeImage(GalleryCardViewModel old)
    {
        if (_decoded || !old._decoded || old._image == null || !Item.IsPicture || Item.Width != old.Item.Width
            || !Item.Data.AsSpan().SequenceEqual(old.Item.Data)) return false;
        (_image, _decoded) = (old._image, true);
        old._image = null;
        return true;
    }

    public void Dispose()
    {
        _decoded = true;
        _image?.Dispose();
        _image = null;
    }

    static Bitmap? Decode(GalleryItem item)
    {
        if (!item.IsPicture) return null;
        try
        {
            using var s = new MemoryStream(item.Data);
            return item.Width > DecodeWidth ? Bitmap.DecodeToWidth(s, DecodeWidth) : new Bitmap(s);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
