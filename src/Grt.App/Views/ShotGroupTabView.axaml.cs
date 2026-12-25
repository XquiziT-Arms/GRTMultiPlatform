// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>A load's Shot group tab: the calculator's panel on the tab's sheet, and GRT's picture menu:
/// Set shot marker size to bullet diameter, Open image from gallery ▸, Open image.., Save original picture as..,
/// Save shot group picture as.. ▸ (current view &amp; zoom (cropped) / current zoom), Rotate left / right, Delete.</summary>
public partial class ShotGroupTabView : UserControl
{
    readonly MenuItem _gallery = new(), _save = new(), _saveView = new(), _saveZoom = new();

    public ShotGroupTabView()
    {
        InitializeComponent();
        _gallery.Header = Strings.Get("SgTab_OpenFromGallery");
        _save.Header = Strings.Get("SgTab_SavePicture");
        _save.ItemsSource = new[] { _saveView, _saveZoom };
        FieldMenu = new ContextMenu();
        FieldMenu.Opening += (_, _) => RefreshMenu();
        Body.PictureField.ContextMenu = FieldMenu;
        _title = new(TitleBox);
    }

    readonly AppendixTitleBox _title;

    ShotGroupTabViewModel? Vm => DataContext as ShotGroupTabViewModel;

    /// <summary>The picture field's context menu.</summary>
    public ContextMenu FieldMenu { get; }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _title.Tab = Vm;
        if (Vm is not { } vm) return;
        var field = Body.PictureField;
        vm.ViewWriter = field.WriteView;
        vm.ZoomWriter = field.WriteZoomed;
        static MenuItem Item(string key, System.Windows.Input.ICommand command) => new() { Header = Strings.Get(key), Command = command };
        _saveView.Command = vm.SaveViewCommand;
        _saveZoom.Command = vm.SaveZoomCommand;
        FieldMenu.ItemsSource = new Control[]
        {
            Item("SgTab_PointSizeToBullet", vm.PointSizeToBulletCommand), new Separator(),
            _gallery, Item("SgTab_OpenImage", vm.OpenImageCommand), new Separator(),
            Item("SgTab_SaveOriginal", vm.SaveOriginalCommand), _save, new Separator(),
            Item("Sg_RotateLeft", vm.RotateLeftCommand), Item("Sg_RotateRight", vm.RotateRightCommand), new Separator(),
            Item("Sg_Delete", vm.DeletePictureCommand),
        };
    }

    /// <summary>Before the menu shows: the gallery's pictures, the save items' size and zoom, what is enabled.</summary>
    public void RefreshMenu()
    {
        if (Vm is not { } vm) return;
        var field = Body.PictureField;
        vm.MenuOpening(field.Bounds.Width, field.Bounds.Height, field.Zoom);
        _saveView.Header = vm.SaveViewHeader;
        _saveZoom.Header = vm.SaveZoomHeader;
        _save.IsEnabled = vm.Calc.HasPicture;
        var pictures = vm.GalleryPictures();
        _gallery.ItemsSource = pictures
            .Select(p => new MenuItem { Header = p.Name, Command = vm.OpenFromGalleryCommand, CommandParameter = p }).ToList();
        _gallery.IsEnabled = pictures.Count > 0 && vm.OpenFromGalleryCommand.CanExecute(null);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (e.Handled || Vm is null || focused is TextBox) return;
        if (e.Key is Key.Delete or Key.Back) e.Handled = Body.DeleteKey(focused);
    }
}
