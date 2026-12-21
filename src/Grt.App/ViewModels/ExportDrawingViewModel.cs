// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.App.Views;
using Grt.Core;
using Avalonia.Threading;

namespace Grt.App.ViewModels;

/// <summary>GRT's ExportDrawingWin prefs: one holder for the whole app (main windows and every Cartridge Designer),
/// kept in the session.</summary>
public sealed class ExportDrawingPrefs
{
    public static ExportDrawingPrefs Shared { get; } = new();

    public ExportDrawingConfig Config { get; set; } = new();
}

/// <summary>One entry of the page list: "DIN A4 - 210 mm x 297 mm", or Custom.</summary>
public sealed record PageFormatItem(PageFormat Format, string Caption)
{
    public override string ToString() => Caption;
}

/// <summary>GRT's ExportDrawingWin: the page format and direction, width and height
/// in the case-length unit, colors, 3D, glow, dimensioning, values table, pen size and "Show exported file"; Save
/// image writes the caliber's cartridge + chamber sheet at 300 dpi and leaves the window open.</summary>
public sealed partial class ExportDrawingViewModel : ObservableObject
{
    readonly ExportDrawingPrefs _prefs;
    readonly IDialogs _dialogs;
    readonly Func<string, string?> _column;
    readonly UnitSet? _units;
    readonly string _name;
    bool _setting;

    public ExportDrawingViewModel(ExportDrawingPrefs prefs, UnitDef unit, IDialogs dialogs, Func<string, string?> column,
        UnitSet? units, string name)
    {
        (_prefs, Unit, _dialogs, _column, _units, _name) = (prefs, unit, dialogs, column, units, name);
        Formats = DrawingExport.Formats.Where(f => !f.IsSeparator)
            .Select(f => new PageFormatItem(f, DrawingExport.Caption(f, unit, Strings.Get("ExpDrw_Custom")))).ToList();
        var c = prefs.Config;
        _setting = true;
        _format = Item(c.Format);
        _landscape = c.Landscape;
        _widthText = DrawingExport.Show(c.WidthMm, unit);
        _heightText = DrawingExport.Show(c.HeightMm, unit);
        _penText = DrawingExport.Show(c.PenMm, unit);
        (_colors, _effect3D, _shadow) = (c.Colors, c.Effect3D, c.Shadow);
        (_dimensioning, _dimensionsTable, _showAfter) = (c.Dimensioning, c.DimensionsTable, c.ShowAfter);
        _setting = false;
        SetFormat(fromFormat: true);   // the window's Open: GRT's mSetFormat(self)
    }

    /// <summary>The window for a load's caliberfile (the main drawing's or the designer's scratch load), in the case
    /// length's unit, named after the caliber (GRT's caliber.vt+0x14).</summary>
    public static ExportDrawingViewModel For(LoadDocument doc, UnitSet units, IDialogs dialogs, Func<string, bool>? opener = null)
    {
        string? Column(string n) => doc.GetVar("caliberfile", n);
        var name = Column("cipname") is { Length: > 0 } cip ? cip : "caliber";
        var vm = new ExportDrawingViewModel(ExportDrawingPrefs.Shared, units["caselen", Quantity.Length], dialogs, Column,
            units, name);
        if (opener is not null) vm.Opener = opener;
        return vm;
    }

    /// <summary>The window's length unit: the case length's display unit (GRT's GetUnit('caselen')).</summary>
    public UnitDef Unit { get; }

    /// <summary>GRT's mformats without the separators.</summary>
    public IReadOnlyList<PageFormatItem> Formats { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(DirectionEnabled))] PageFormatItem _format;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Portrait))] bool _landscape;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSave)), NotifyCanExecuteChangedFor(nameof(SaveCommand))] string _widthText;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSave)), NotifyCanExecuteChangedFor(nameof(SaveCommand))] string _heightText;
    [ObservableProperty] string _penText;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Effect3DEnabled), nameof(ShadowEnabled))] bool _colors;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShadowEnabled))] bool _effect3D;
    [ObservableProperty] bool _shadow;
    [ObservableProperty] bool _dimensioning;
    [ObservableProperty] bool _dimensionsTable;
    [ObservableProperty] bool _showAfter;

    /// <summary>While the picture is made and written (GRT's wait cursor); the window shows the wait
    /// cursor.</summary>
    [ObservableProperty] bool _busy;

    public bool Portrait { get => !Landscape; set => Landscape = !value; }

    /// <summary>The radios: only for a format with a size (not Custom).</summary>
    public bool DirectionEnabled => Format.Format.HasSize;

    /// <summary>GRT's ButtonsEnable.</summary>
    public bool Effect3DEnabled => Colors;
    public bool ShadowEnabled => Effect3DEnabled && Effect3D;
    public bool CanSave => DrawingExport.ParseMm(WidthText, Unit) > 0 && DrawingExport.ParseMm(HeightText, Unit) > 0;

    /// <summary>Makes the picture (null: too big or invalid). Tests swap it.</summary>
    public Func<Func<string, string?>, UnitSet?, ExportDrawingConfig, byte[]?> Render { get; init; } = DrawingPicture.Png;

    /// <summary>Lets the window show the wait cursor before the picture is made on the UI thread.</summary>
    static Task Yield() => Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background).GetTask();

    /// <summary>Opens the written file (Show exported file). Tests swap it.</summary>
    public Func<string, bool> Opener { get; set; } = SystemOpener.Open;

    PageFormatItem Item(string? name) => Formats.FirstOrDefault(f => f.Format.Name == DrawingExport.Find(name).Name) ?? Formats[0];

    partial void OnFormatChanged(PageFormatItem value) => SetFormat(fromFormat: true);
    partial void OnLandscapeChanged(bool value) => SetFormat(fromFormat: true);
    partial void OnColorsChanged(bool value) => SetFormat(fromFormat: false);

    // a typed size is a custom page (GRT's TextChange; not while SetFormat writes the fields)
    partial void OnWidthTextChanged(string value) => ToCustom();
    partial void OnHeightTextChanged(string value) => ToCustom();

    void ToCustom()
    {
        if (_setting || !Format.Format.HasSize) return;
        _setting = true;
        Format = Formats[0];
        _setting = false;
    }

    /// <summary>The settings as they stand, in mm.</summary>
    ExportDrawingConfig Current() => new(Format.Format.Name, DrawingExport.ParseMm(WidthText, Unit),
        DrawingExport.ParseMm(HeightText, Unit), DrawingExport.ParseMm(PenText, Unit), Landscape, Colors, Effect3D, Shadow,
        Dimensioning, DimensionsTable, ShowAfter);

    /// <summary>GRT's mSetFormat: a picked format (or direction) sets the size, the sizes and pen are clamped and
    /// written back in the unit, and the prefs are saved.</summary>
    void SetFormat(bool fromFormat)
    {
        if (_setting) return;
        var c = DrawingExport.Normalise(Current(), Unit, fromFormat);
        _setting = true;
        Format = Item(c.Format);
        WidthText = DrawingExport.Show(c.WidthMm, Unit);
        HeightText = DrawingExport.Show(c.HeightMm, Unit);
        PenText = DrawingExport.Show(c.PenMm, Unit);
        _setting = false;
        _prefs.Config = c;
    }

    /// <summary>GRT's mSaveAs: where to save (the caliber's name), the sizes clamped and kept, the picture at 300 dpi
    /// (side by side when wider than high), written by its extension (JPEG at quality 100, else PNG), then the file
    /// opened when asked, with the wait cursor while it works. The window stays open.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    async Task SaveAsync()
    {
        if (await _dialogs.SavePictureAsync(_name + ".png", tiff: true, Strings.Get("ExpDrw_Title")) is not { } path) return;
        SetFormat(fromFormat: false);
        var c = _prefs.Config;
        if (!(c.WidthMm > 1 && c.HeightMm > 1)) return;
        string? error = null;
        Busy = true;
        try
        {
            await Yield();
            if (Render(_column, _units, c) is not { } png) error = Strings.Get("ExpDrw_Failed");
            else PictureFile.Write(path, png, jpegQuality: 100);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            error = e.Message;
        }
        finally
        {
            Busy = false;
        }
        if (error is not null)
        {
            await _dialogs.ShowErrorAsync(error);
            return;
        }
        if (c.ShowAfter) Opener(path);
    }
}
