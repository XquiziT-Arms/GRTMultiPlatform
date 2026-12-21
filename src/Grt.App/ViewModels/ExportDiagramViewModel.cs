// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>What the results-diagram picture shows (GRT's kTextComplete / kTextDiagramOnly / kTextPropellantOnly).</summary>
public enum DiagramOutput { Complete, DiagramOnly, PropellantOnly }

/// <summary>The picture asked for: what, how many pixels, the light Default preset or the dark one, and whether to
/// open the file afterwards.</summary>
public sealed record ExportDiagramChoice(DiagramOutput Output, int Width, int Height, bool Light, bool ShowAfter);

/// <summary>GRT's ExportDiagramWinImageType / Width / Height prefs (0, 1400, 650), kept in the session.</summary>
public sealed class ExportDiagramPrefs
{
    public const int DefaultWidth = 1400, DefaultHeight = 650;

    public int Output { get; set; }
    public int Width { get; set; } = DefaultWidth;
    public int Height { get; set; } = DefaultHeight;

    /// <summary>From the session; a missing or bad value is GRT's default.</summary>
    public void Load(int? output, int? width, int? height)
    {
        Output = output is >= 0 and <= (int)DiagramOutput.PropellantOnly ? output.Value : 0;
        Width = width is { } w && ExportDiagramViewModel.InRange(w) ? w : DefaultWidth;
        Height = height is { } h && ExportDiagramViewModel.InRange(h) ? h : DefaultHeight;
    }
}

/// <summary>GRT's ExportDiagramWin: picture width and height in px, output, color
/// style and "Show exported file". The style list is "currently used preset" (View ▸ Colors, Appearance's choice)
/// and the two shipped presets.</summary>
public sealed partial class ExportDiagramViewModel : ObservableObject
{
    /// <summary>The largest side, as the drawing export's (a 4-byte-per-pixel surface; a wider one Skia may not make).</summary>
    public const int MaxSize = DrawingExport.MaxPx;

    /// <summary>At most 100 megapixels (400 MB of surface), as ShotGroupView's picture save.</summary>
    public const double MaxPixels = 100e6;

    /// <summary>A size the picture can be made at: 1 to <see cref="MaxSize"/> a side, at most <see cref="MaxPixels"/>.</summary>
    public static bool SizeOk(int width, int height) => InRange(width) && InRange(height) && (double)width * height <= MaxPixels;

    readonly ExportDiagramPrefs _prefs;

    public ExportDiagramViewModel(ExportDiagramPrefs prefs)
    {
        _prefs = prefs;
        _width = prefs.Width.ToString(CultureInfo.InvariantCulture);
        _height = prefs.Height.ToString(CultureInfo.InvariantCulture);
        _output = prefs.Output;
    }

    public IReadOnlyList<string> Outputs { get; } =
        [Strings.Get("ExpDia_Complete"), Strings.Get("ExpDia_DiagramOnly"), Strings.Get("ExpDia_PropellantOnly")];

    public IReadOnlyList<string> Styles { get; } = [Strings.Get("ExpDia_Current"), "Default", "DefaultDark"];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsValid), nameof(WidthInvalid), nameof(HeightInvalid))] string _width;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsValid), nameof(WidthInvalid), nameof(HeightInvalid))] string _height;
    [ObservableProperty] int _output;
    [ObservableProperty] int _style;
    [ObservableProperty] bool _showAfter;

    /// <summary>Both sizes good but too many pixels together: both fields show it.</summary>
    bool TooManyPixels => Px(Width) is { } w && Px(Height) is { } h && !SizeOk(w, h);
    public bool WidthInvalid => Px(Width) == null || TooManyPixels;
    public bool HeightInvalid => Px(Height) == null || TooManyPixels;
    public bool IsValid => !WidthInvalid && !HeightInvalid;

    internal static bool InRange(int px) => px is >= 1 and <= MaxSize;

    static int? Px(string text) =>
        int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && InRange(v) ? v : null;

    /// <summary>OK: the choice, the output and size kept for next time; null while a size is bad.</summary>
    public ExportDiagramChoice? Accept()
    {
        if (Px(Width) is not { } w || Px(Height) is not { } h || !SizeOk(w, h)) return null;
        var output = Output is >= 0 and <= (int)DiagramOutput.PropellantOnly ? (DiagramOutput)Output : DiagramOutput.Complete;
        (_prefs.Output, _prefs.Width, _prefs.Height) = ((int)output, w, h);
        return new ExportDiagramChoice(output, w, h, Light: Style == 1 || Style == 0 && ViewLook.Current.Light, ShowAfter);
    }
}
