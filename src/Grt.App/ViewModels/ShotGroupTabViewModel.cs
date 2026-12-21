// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>GRT's Shot group appendix tab (InnerBallistikDataAppendixShotGroup): the shot group
/// calculator (Extras ▸ Calculate shot groups' ShotGroupViewModel) on the tab's stored &lt;shotgroup&gt;. Every edit,
/// and every whole drag, is written back as one undo step of the load; the tab's own attributes, its element name and
/// children it does not know stay. Lengths show in inches when the length unit is inches when the tab is made.</summary>
public sealed partial class ShotGroupTabViewModel : AppendixTabViewModel
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    readonly LoadDocument _doc;
    readonly IDialogs _dialogs;
    XElement? _shown;   // the stored element the calculator shows
    bool _writing;      // this tab is writing: the appendix change it causes is its own

    public ShotGroupTabViewModel(ShotGroupTab tab, LoadDocument doc, Func<UnitSet> units, IDialogs dialogs,
        ShotGroupPrefs? prefs = null)
        : base(tab, "IconShotGroup", doc)
    {
        (_doc, _dialogs) = (doc, dialogs);
        Calc = new ShotGroupViewModel(dialogs, prefs ?? new ShotGroupPrefs(), units()[Quantity.Length] == UnitCatalog.Inch);
        _shown = LoadAppendix.Find(doc, Id)?.Tab;
        Calc.Show(SheetOf(_shown, tab.Title));
        Calc.Edited += Write;
        MenuOpening(0, 0, 1);
    }

    /// <summary>The calculator; its own undo is not used here (the load's Undo is).</summary>
    public ShotGroupViewModel Calc { get; }

    /// <summary>A stored sheet, with GRT's first group when it has none (a new tab's).</summary>
    static ShotGroupSheet SheetOf(XElement? e, string title)
    {
        var s = e is null ? new ShotGroupSheet(title) : ShotGroupFile.Sheet(e);
        return s.Groups.Count > 0 ? s : s with { Groups = [new ShotGroup(Strings.Format("Sg_GroupName", 1))] };
    }

    public override void Update(AppendixTab tab)
    {
        SetTab(tab);
        if (_writing || LoadAppendix.Find(_doc, Id) is not { } live || _shown != null && XNode.DeepEquals(live.Tab, _shown)) return;
        _shown = live.Tab;
        Calc.Show(SheetOf(live.Tab, tab.Title));
        Refresh();
    }

    /// <summary>The calculator's sheet into the tab; refused (locked, tab gone) the calculator shows the stored one again.</summary>
    void Write()
    {
        if (_writing) return;
        if (LoadAppendix.Find(_doc, Id) is not { } live) return;
        var e = ElementOf(Calc.Sheet, live.Tab);
        _writing = true;
        try
        {
            if (!_doc.Locked) _doc.SetAppendixTab(live.Position, e);
        }
        catch (InvalidOperationException) when (_doc.Locked)
        {
        }
        finally { _writing = false; }
        if (LoadAppendix.Find(_doc, Id) is not { } now) return;
        _shown = now.Tab;
        if (!XNode.DeepEquals(now.Tab, e)) Calc.Show(SheetOf(now.Tab, Title));
        SetTab(LoadAppendix.Parse(now.Tab) with { Position = now.Position, Id = Id });
        Refresh();
    }

    /// <summary>GRT's &lt;shotgroup&gt; for the sheet, in the stored tab's name, with the stored tab's index and the
    /// attributes and children the sheet does not hold (showinreport, ones a later GRT writes).</summary>
    static XElement ElementOf(ShotGroupSheet sheet, XElement live)
    {
        var e = ShotGroupFile.Element(sheet, 0);
        e.Name = live.Name;
        e.SetAttributeValue("index", (string?)live.Attribute("index"));
        foreach (var a in live.Attributes())
            if (e.Attribute(a.Name) is null) e.Add(new XAttribute(a));
        foreach (var c in live.Elements())
            if (c.Name.LocalName is not ("picture" or "group")) e.Add(new XElement(c));
        return e;
    }

    // ---- the picture's context menu ------------------------------------------------------------------

    bool CanEdit => !_doc.Locked && LoadAppendix.Exists(_doc, Id);
    bool CanEditPicture => CanEdit && Calc.HasPicture;
    bool HasPicture => Calc.HasPicture;

    [ObservableProperty]
    string _saveViewHeader = "";

    [ObservableProperty]
    string _saveZoomHeader = "";

    /// <summary>Write the field as shown (cropped to the view) / the whole picture at the view's zoom; set by the view.</summary>
    public Action<string>? ViewWriter { get; set; }
    public Action<string>? ZoomWriter { get; set; }

    /// <summary>Before the menu shows: what is enabled, and the save items' size and zoom.</summary>
    public void MenuOpening(double viewWidth, double viewHeight, double zoom)
    {
        SaveViewHeader = Strings.Format("SgTab_SaveView", (int)Math.Round(viewWidth), (int)Math.Round(viewHeight));
        SaveZoomHeader = Strings.Format("SgTab_SaveZoom", Math.Round(zoom * 100).ToString("0", Inv));
        Refresh();
    }

    public void MenuOpening() => Refresh();

    void Refresh()
    {
        PointSizeToBulletCommand.NotifyCanExecuteChanged();
        OpenFromGalleryCommand.NotifyCanExecuteChanged();
        OpenImageCommand.NotifyCanExecuteChanged();
        SaveOriginalCommand.NotifyCanExecuteChanged();
        SaveViewCommand.NotifyCanExecuteChanged();
        SaveZoomCommand.NotifyCanExecuteChanged();
        RotateLeftCommand.NotifyCanExecuteChanged();
        RotateRightCommand.NotifyCanExecuteChanged();
        DeletePictureCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The load's bullet diameter (projectile Dbul) in mm; 0 when it has none.</summary>
    double BulletMm() => _doc.GetNumber("projectile", "Dbul");   // mm whatever the unit attribute says, as GRT reads it

    bool CanPointSizeToBullet() => CanEdit && BulletMm() > 0;

    [RelayCommand(CanExecute = nameof(CanPointSizeToBullet))]
    void PointSizeToBullet()
    {
        if (CanPointSizeToBullet()) Calc.SetPointSize(BulletMm());
    }

    /// <summary>"Open image from gallery ▸": the pictures of the load's gallery tabs.</summary>
    public IReadOnlyList<GalleryItem> GalleryPictures() =>
        LoadAppendix.Read(_doc).OfType<GalleryTab>().SelectMany(g => g.Items).Where(i => i.IsPicture).ToList();

    bool CanOpenFromGallery(GalleryItem? item) => CanEdit;

    [RelayCommand(CanExecute = nameof(CanOpenFromGallery))]
    void OpenFromGallery(GalleryItem? item)
    {
        if (item is null || !CanEdit) return;
        Calc.SetPicture(new ShotGroupPicture(item.Name, item.Type, item.Width, item.Height, item.Data));
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    async Task OpenImage()
    {
        if (CanEdit) await Calc.LoadPictureCommand.ExecuteAsync(null);
    }

    /// <summary>The stored picture as it is; another extension converts (JPEG / PNG) as the gallery's Save as.. does.</summary>
    [RelayCommand(CanExecute = nameof(HasPicture))]
    async Task SaveOriginal()
    {
        if (Calc.Sheet.Picture is not { } p) return;
        var path = await _dialogs.SaveGalleryFileAsync(p.Name, true);
        if (path is null) return;
        try
        {
            var item = new GalleryItem(p.Name, p.Type, p.Width, p.Height, p.Data);
            if (SameType(path, p.Type)) AtomicFile.WriteAllBytes(path, p.Data);
            else GalleryImages.Save(item, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Sg_WriteError", path, e.Message));
        }
    }

    static bool SameType(string path, string type)
    {
        static string Norm(string t) => t.TrimStart('.').ToLowerInvariant() switch { "jpg" or "jpe" => "jpeg", var x => x };
        return Norm(Path.GetExtension(path)) == Norm(type);
    }

    [RelayCommand(CanExecute = nameof(HasPicture))]
    Task SaveView() => SavePicture(ViewWriter);

    [RelayCommand(CanExecute = nameof(HasPicture))]
    Task SaveZoom() => SavePicture(ZoomWriter);

    /// <summary>The save dialog's suggested name: the sheet's title (it holds ':') with the characters the OS rejects
    /// replaced by '-'; spaces, periods and brackets stay as written.</summary>
    public static string PictureFileName(string title)
    {
        return Services.SafeFileName.Of(title, "Shot group") + ".png";
    }

    async Task SavePicture(Action<string>? writer)
    {
        if (!HasPicture || writer is null) return;
        var path = await _dialogs.SaveShotGroupPictureAsync(PictureFileName(Calc.Sheet.Title));
        if (path is null) return;
        try { writer(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Sg_WriteError", path, e.Message));
        }
    }

    [RelayCommand(CanExecute = nameof(CanEditPicture))]
    void RotateLeft()
    {
        if (CanEditPicture) Calc.RotateLeftCommand.Execute(null);
    }

    [RelayCommand(CanExecute = nameof(CanEditPicture))]
    void RotateRight()
    {
        if (CanEditPicture) Calc.RotateRightCommand.Execute(null);
    }

    /// <summary>GRT's Delete: asks (kAlertShotGroupDeleteImageAsk), then the picture and everything on it go.</summary>
    [RelayCommand(CanExecute = nameof(CanEditPicture))]
    async Task DeletePicture()
    {
        if (!CanEditPicture || !await _dialogs.ConfirmAsync(Strings.Get("SgTab_DeleteAsk"), Strings.Get("SgTab_DeleteYes"))) return;
        if (CanEditPicture) Calc.ClearPicture();
    }
}
