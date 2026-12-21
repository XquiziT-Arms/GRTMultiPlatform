// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>GRT's SetTextAndToolbarSizeWin: GUI text, diagram text and toolbar size
/// in percent. Apply (and OK) clamps each to its range, writes the clamped value back into the field and hands the
/// sizes on; Cancel only closes, so what was applied stays.</summary>
public sealed partial class TextSizeViewModel : ObservableObject
{
    readonly Action<ViewSizes> _apply;

    public TextSizeViewModel(ViewSizes current, Action<ViewSizes> apply)
    {
        _apply = apply;
        Show(current);
    }

    [ObservableProperty] string _guiText = "";
    [ObservableProperty] string _diagramText = "";
    [ObservableProperty] string _toolbar = "";

    /// <summary>GRT's Format(x * 100, "#").</summary>
    public static string Percent(double f) =>
        Math.Round(f * 100, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

    void Show(ViewSizes s)
    {
        GuiText = Percent(s.Gui);
        DiagramText = Percent(s.Diagram);
        Toolbar = Percent(s.Toolbar);
    }

    /// <summary>The fields as factors, clamped (junk reads as 0, so it becomes the minimum, as GRT's Val).</summary>
    public ViewSizes Read() => new(ViewSizes.ClampText(UnitConverter.Val(GuiText) / 100),
        ViewSizes.ClampText(UnitConverter.Val(DiagramText) / 100), ViewSizes.ClampToolbar(UnitConverter.Val(Toolbar) / 100));

    public ViewSizes Apply()
    {
        var s = Read();
        Show(s);
        _apply(s);
        return s;
    }
}
