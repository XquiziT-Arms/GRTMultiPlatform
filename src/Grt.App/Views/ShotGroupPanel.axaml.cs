// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>The shot group calculator's body (ShotGroupViewModel): the list on the left, the picture field on the
/// right. Extras ▸ Calculate shot groups' window and a load's Shot group tab both show it.</summary>
public partial class ShotGroupPanel : UserControl
{
    const double DefaultPanel = 330, MinPanel = 250, MaxPanel = 1200, MinPicture = 100;

    // the width the divider was left at; a narrower panel shows less of it until it is wide enough again
    double _wanted = DefaultPanel;

    public ShotGroupPanel()
    {
        InitializeComponent();
        PanelSplit.AddHandler(Thumb.DragCompletedEvent, (_, _) =>
        {
            _wanted = Columns.ColumnDefinitions[0].ActualWidth;
            if (DataContext is ShotGroupViewModel vm) vm.PanelWidth = _wanted;
        });
        SizeChanged += (_, _) => Fit();
        // here and not in the hosts, so the window and a load's tab both take a picture
        Field.AddHandler(DragDrop.DropEvent, OnDrop);
        Field.AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None);
    }

    /// <summary>A dropped shot group file is opened by the host that can (the window); null: pictures only.</summary>
    internal Action<ShotGroupViewModel, string>? OpenDroppedSheet { get; set; }

    void OnDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not ShotGroupViewModel vm) return;
        var path = e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault();
        if (path == null) return;
        e.Handled = true;
        if (path.EndsWith("." + Grt.Core.ShotGroupFile.Extension, StringComparison.OrdinalIgnoreCase))
            OpenDroppedSheet?.Invoke(vm, path);
        else if (ShotGroupImages.Read(path) is { } pic)
            vm.SetPicture(pic);
    }

    /// <summary>A picture from the clipboard: image data (PNG and the like) or a copied file.</summary>
    public async Task PasteAsync()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clip) return;
        (IReadOnlyList<string> Names, Func<string, Task<object?>> Read) data;
        try { data = await ClipboardReader.OpenAsync(clip); }
        catch (Exception) { return; }   // the platform could not read the clipboard: nothing to paste, as in GRT
        await PasteAsync(data.Names, data.Read);
    }

    internal async Task PasteAsync(IEnumerable<string> formats, Func<string, Task<object?>> getData)
    {
        if (DataContext is not ShotGroupViewModel vm) return;
        foreach (var format in ClipboardImages.Order(formats))
        {
            object? data;
            try { data = await getData(format); }
            catch (Exception) { continue; }   // a format the platform cannot deliver (seen on macOS and X11)
            var pic = data switch
            {
                byte[] => ClipboardImages.Bytes(format, data) is { } bytes
                    ? ShotGroupImages.FromBytes(Strings.Get("Sg_Clipboard") + ".png", bytes) : null,
                IEnumerable<IStorageItem> files => files.Select(f => f.TryGetLocalPath()).OfType<string>()
                    .Select(ShotGroupImages.Read).FirstOrDefault(p => p != null),
                _ => null,
            };
            if (pic == null) continue;
            vm.SetPicture(pic);
            return;
        }
    }

    /// <summary>The list column at the wanted width, but never so wide that the picture and the divider leave the
    /// panel (a width kept from a wider window).</summary>
    void Fit()
    {
        var room = Bounds.Width - Columns.ColumnDefinitions[1].Width.Value - MinPicture;
        var width = Bounds.Width > 0 ? Math.Max(MinPanel, Math.Min(_wanted, room)) : _wanted;
        if (Columns.ColumnDefinitions[0].Width.Value != width) Columns.ColumnDefinitions[0].Width = new GridLength(width);
    }

    /// <summary>The picture field.</summary>
    public ShotGroupView PictureField => Field;

    /// <summary>Delete / Backspace with <paramref name="focused"/> focused: the selected note in the Notes list; the
    /// selected shot from the picture, the Points list or outside the panel; nothing from the panel's other controls
    /// (the Groups box, a button). True when the key was used.</summary>
    internal bool DeleteKey(IInputElement? focused)
    {
        if (DataContext is not ShotGroupViewModel vm) return false;
        var at = focused as Visual;
        if (Within(at, NoteList))
        {
            vm.DeleteNoteCommand.Execute(null);
            return true;
        }
        if (!vm.HasPoint || at != null && this.IsVisualAncestorOf(at) && !Within(at, Field) && !Within(at, PointList))
            return false;
        vm.DeletePointCommand.Execute(null);
        return true;
    }

    static bool Within(Visual? v, Visual control) => v != null && (v == control || control.IsVisualAncestorOf(v));

    /// <summary>Opens with the width the divider was last left at (GRT's ShotGroupWinMoverH); a missing or unusable
    /// width gives the default.</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        var kept = (DataContext as ShotGroupViewModel)?.PanelWidth;
        _wanted = kept is double w && double.IsFinite(w) && w >= MinPanel ? Math.Min(w, MaxPanel) : DefaultPanel;
        Fit();
    }
}
