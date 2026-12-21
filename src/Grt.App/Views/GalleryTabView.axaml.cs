// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Input;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>GRT's gallery: picture/file cards, one per row, each picture as large as fits on screen. A click selects a
/// card (Ctrl/Cmd adds to the selection), right-click opens GRT's gallery menu, files dropped are added, and the
/// system clipboard is read on Paste and written on Copy as far as Avalonia reaches it.</summary>
public partial class GalleryTabView : UserControl
{
    /// <summary>The card header, borders and margins, which share the visible height with the picture.</summary>
    const double CardChrome = 40;
    /// <summary>Marks our own copy on the system clipboard: Paste then takes the gallery items as stored (names,
    /// files) instead of the plain picture.</summary>
    public const string MarkerFormat = "GRTMultiPlatform.gallery";
    static readonly string[] PngFormats = ["PNG", "public.png", "image/png"];

    static KeyModifiers CommandKey => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
    public static KeyGesture CutGesture { get; } = new(Key.X, CommandKey);
    public static KeyGesture CopyGesture { get; } = new(Key.C, CommandKey);
    public static KeyGesture PasteGesture { get; } = new(Key.V, CommandKey);
    public static KeyGesture SelectAllGesture { get; } = new(Key.A, CommandKey);

    public static readonly StyledProperty<double> PictureMaxHeightProperty =
        AvaloniaProperty.Register<GalleryTabView, double>(nameof(PictureMaxHeight), 360);

    /// <summary>The tallest a picture may be so it fits in the visible pane without scrolling.</summary>
    public double PictureMaxHeight
    {
        get => GetValue(PictureMaxHeightProperty);
        set => SetValue(PictureMaxHeightProperty, value);
    }

    public GalleryTabView()
    {
        InitializeComponent();
        Pictures.SizeChanged += (_, e) => PictureMaxHeight = Math.Max(100, e.NewSize.Height - CardChrome);
        Pictures.AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        Pictures.AddHandler(DragDrop.DropEvent, OnDrop);
        Pictures.AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None);
        Menu.Opening += (_, _) => Vm?.MenuOpening();
        _title = new(TitleBox);
    }

    readonly AppendixTitleBox _title;

    GalleryTabViewModel? Vm => DataContext as GalleryTabViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _title.Tab = Vm;
        if (Vm is not { } vm) return;
        vm.ReadSystemClipboard = ReadClipboardAsync;
        vm.WriteSystemClipboard = WriteClipboardAsync;
    }

    void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm is not { } vm) return;
        Focus();
        var card = (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Control>()
            .Select(c => c.DataContext).OfType<GalleryCardViewModel>().FirstOrDefault();
        var point = e.GetCurrentPoint(this).Properties;
        if (point.IsRightButtonPressed) vm.SelectForMenu(card);
        else if (point.IsLeftButtonPressed && card != null)
        {
            vm.Click(card, e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta));
            if (e.ClickCount == 2 && vm.ShowCommand.CanExecute(null)) vm.ShowCommand.Execute(null);   // likely: a double-click shows
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Source is TextBox || Vm is not { } vm) return;   // keys typed in the title box stay there
        var command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        ICommand? c = e.Key switch
        {
            Key.Delete or Key.Back => vm.DeleteCommand,
            Key.X when command => vm.CutCommand,
            Key.C when command => vm.CopyCommand,
            Key.V when command => vm.PasteCommand,
            Key.A when command => vm.SelectAllCommand,
            _ => null,
        };
        if (c == null) return;
        if (c.CanExecute(null)) c.Execute(null);
        e.Handled = true;
    }

    void OnDrop(object? sender, DragEventArgs e)
    {
        var paths = e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths is { Count: > 0 } && Vm is { } vm) _ = vm.AddDroppedAsync(paths);
    }

    IClipboard? SystemClipboard => TopLevel.GetTopLevel(this)?.Clipboard;

    // GRT's paste: a clipboard picture as "noname.jpg", else files copied in a file manager; null when the clipboard
    // holds our own copy (the stored items are pasted then) or nothing usable.
    async Task<IReadOnlyList<XElement>?> ReadClipboardAsync()
    {
        if (SystemClipboard is not { } clip) return null;
        (IReadOnlyList<string> Names, Func<string, Task<object?>> Read) data;
        try { data = await ClipboardReader.OpenAsync(clip); }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or ExternalException)   // Windows: clipboard busy
        {
            return null;
        }
        return await ReadClipboardAsync(data.Names, data.Read);
    }

    internal static async Task<IReadOnlyList<XElement>?> ReadClipboardAsync(IEnumerable<string> formats, Func<string, Task<object?>> getData)
    {
        var list = formats.ToList();
        if (list.Contains(MarkerFormat)) return null;
        foreach (var format in ClipboardImages.Order(list))
        {
            object? data;
            try { data = await getData(format); }
            catch (Exception) { continue; }   // a format the platform cannot deliver: try the next one
            if (ClipboardImages.Bytes(format, data) is { } bytes
                && GalleryImages.Picture(Strings.Get("Gallery_Noname") + ".jpg", bytes) is { } picture)
                return [picture];
            if (data is IEnumerable<IStorageItem> files)
            {
                try
                {
                    var items = files.Select(f => f.TryGetLocalPath()).OfType<string>().Where(File.Exists)
                        .Select(p => GalleryImages.Item(Path.GetFileName(p), File.ReadAllBytes(p))).ToList();
                    if (items.Count > 0) return items;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        return null;
    }

    // Copy also offers the first picture as PNG to other apps; whether a platform passes it on is up to Avalonia.
    async Task WriteClipboardAsync(IReadOnlyList<GalleryItem> items)
    {
        if (SystemClipboard is not { } clip) return;
        try
        {
            var item = new DataTransferItem();
            item.Set(DataFormat.CreateBytesPlatformFormat(MarkerFormat), Encoding.UTF8.GetBytes(items.Count.ToString(CultureInfo.InvariantCulture)));
            if (items.Select(GalleryImages.Png).FirstOrDefault(p => p != null) is { } png)
                foreach (var f in PngFormats) item.Set(DataFormat.CreateBytesPlatformFormat(f), png);
            var data = new DataTransfer();
            data.Add(item);
            await clip.SetDataAsync(data);
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or IOException
                                      or ExternalException)   // Windows: clipboard busy
        {
        }
    }
}
