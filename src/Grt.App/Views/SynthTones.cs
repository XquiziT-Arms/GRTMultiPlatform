// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>The powder search result line's colors (color helper): a ✔ value by its deviation step
/// (the theme's GrtSynthBand0..5), a ✘ value in the error color, the rest in the list's text color.</summary>
public static class SynthTones
{
    public static readonly IValueConverter Brush = new FuncValueConverter<int, object?>(tone => tone switch
    {
        SynthCell.OutTone => Application.Current?.FindResource("GrtDanger") ?? AvaloniaProperty.UnsetValue,
        >= 0 and < 6 => Application.Current?.FindResource($"GrtSynthBand{tone}") ?? AvaloniaProperty.UnsetValue,
        _ => AvaloniaProperty.UnsetValue,
    });

    public static readonly IValueConverter Weight =
        new FuncValueConverter<bool, FontWeight>(bold => bold ? FontWeight.SemiBold : FontWeight.Normal);
}
