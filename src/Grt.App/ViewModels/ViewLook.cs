// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using Grt.PluginHost;

namespace Grt.App.ViewModels;

/// <summary>GRT's View ▸ Text and Toolbar size factors (prefs ViewGUITextSize, ViewDiagramTextSize, ViewToolbarSize;
/// 1 = 100 %)..</summary>
public sealed record ViewSizes(double Gui, double Diagram, double Toolbar)
{
    public const double Max = 2.0, MinText = 0.8, MinToolbar = 0.6;

    public static readonly ViewSizes Standard = new(1, 1, 1);

    /// <summary>GRT's ApplyChanges clamp: text 0.8..2.0, toolbar 0.6..2.0.</summary>
    public static double ClampText(double f) => Math.Clamp(f, MinText, Max);
    public static double ClampToolbar(double f) => Math.Clamp(f, MinToolbar, Max);

    /// <summary>From the session; a missing or bad value (not a number, out of range) is 1.</summary>
    public static ViewSizes Load(double? gui, double? diagram, double? toolbar)
    {
        static double Ok(double? v, double min) => v is { } f && double.IsFinite(f) && f >= min && f <= Max ? f : 1;
        return new(Ok(gui, MinText), Ok(diagram, MinText), Ok(toolbar, MinToolbar));
    }
}

/// <summary>The app-wide look every window follows: the text and toolbar sizes and the color preset's colors (light
/// like Default or dark like DefaultDark, plus a user preset's own colors). Set from the View menu's two
/// windows; Views/AppLook writes it into the application's resources and every chart reads its colors from it.</summary>
public sealed partial class ViewLook : ObservableObject
{
    public static ViewLook Current { get; } = new();

    [ObservableProperty] ViewSizes _sizes = ViewSizes.Standard;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Light))]
    PresetColours _colours = PresetColours.DefaultDark;

    /// <summary>The preset draws on white (Default); setting it picks Default or DefaultDark.</summary>
    public bool Light
    {
        get => Colours.Light;
        set { if (value != Light) Colours = value ? PresetColours.Default : PresetColours.DefaultDark; }
    }

    /// <summary>GRT's cfg default ColorPresetActive (1 = DefaultDark).</summary>
    public const int StandardPreset = 1;

    public static bool IsLight(ColorPreset p) => PresetColours.IsLight(p);
}
