// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>Writes <see cref="ViewLook.Current"/> into the application's resources, so every window follows it at
/// once: the text sizes (our Window text, Fluent's control and tooltip text, <see cref="FontSizeExtension"/>), the
/// toolbar's button and picture sizes, for a light preset the Light theme with the light preset's colors over the Grt*
/// brushes of Themes/GrtTheme.axaml (dark: those keys removed, so the theme's dark values show), and over both the
/// preset's own colors for the brushes of <see cref="PresetChrome"/> whose switch it has on.</summary>
public static class AppLook
{
    /// <summary>The 100 % sizes: Themes/GrtTheme.axaml's and Fluent's.</summary>
    /// <summary>The text size exported pictures and the report's PDF keep: 13, where the screen's is 14.</summary>
    public const double ExportFontSize = 13;

    static readonly (string Key, double Size, bool Toolbar)[] Sizes =
    [
        ("GrtFontSize", 14, false), ("GrtFontSizeSmall", 12.6, false), ("GrtFontSizeTitle", 18.2, false),
        ("GrtRowHeight", 20, false), ("GrtUnitColumnWidth", 88, false), ("GrtValueColumnWidth", 80, false), ("ControlContentThemeFontSize", 14, false), ("ToolTipContentThemeFontSize", 14, false),
        ("GrtToolbarButtonSize", 32, true), ("GrtToolbarIconSize", 24, true), ("GrtToolbarGlyphSize", 20, true),
        ("GrtToolbarSeparatorHeight", 22, true),
    ];

    static Application? _app;

    /// <summary>Follows <see cref="ViewLook.Current"/> in <paramref name="app"/>. One listener for the process, on the
    /// newest app: headless tests set up a new App per test.</summary>
    public static void Attach(Application app)
    {
        var first = _app is null;
        _app = app;
        Apply(app);
        if (first)
            ViewLook.Current.PropertyChanged += (_, _) =>
            {
                if (Dispatcher.UIThread.CheckAccess()) ApplyCurrent();
                else Dispatcher.UIThread.Post(ApplyCurrent);
            };
    }

    static void ApplyCurrent()
    {
        if (_app is { } app) Apply(app);
    }

    /// <summary>Each app's look dictionary, swapped as a whole: one resources-changed round for every window instead of
    /// one per key (a theme flip or a text size change re-read every DynamicResource some fifty times).</summary>
    static readonly ConditionalWeakTable<Application, ResourceDictionary> Looks = new();

    public static void Apply(Application app)
    {
        var look = ViewLook.Current;
        var next = new ResourceDictionary();
        foreach (var (key, size, toolbar) in Sizes)
        {
            var scaled = size * (toolbar ? look.Sizes.Toolbar : look.Sizes.Gui);
            next[key] = key.EndsWith("ColumnWidth") ? new GridLength(scaled) : scaled;   // a grid column's width
        }
        if (look.Light)
            foreach (var (key, colour) in ScreenLightColours()) next[key] = new SolidColorBrush(colour);
        foreach (var (key, preset) in PresetChrome.Active(look.Colours)) next[key] = look.Colours.Brush(preset);
        foreach (var (key, colour) in PresetChrome.MixedActive(look.Colours)) next[key] = new SolidColorBrush(colour);
        // a key not in the dictionary (dark: the light colors) shows the theme's own value
        var merged = app.Resources.MergedDictionaries;
        if (Looks.TryGetValue(app, out var old) && merged.IndexOf(old) is var at && at >= 0) merged[at] = next;
        else merged.Add(next);
        Looks.AddOrUpdate(app, next);
        app.RequestedThemeVariant = look.Light ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    /// <summary>The theme's colors for paper and for the light preset: the chart's light palette, the light
    /// preset's.</summary>
    public static IEnumerable<(string Key, Color Colour)> LightColours()
    {
        var p = ChartPainter.Light;
        static Color C(ScottPlot.Color c) => Color.Parse(c.ToHex());
        yield return ("GrtWindowBg", C(p.FigureBg));
        yield return ("GrtPanelBg", C(p.FigureBg));
        yield return ("GrtHeaderBg", C(p.GridLine));
        yield return ("GrtText", C(p.Fg));
        yield return ("GrtDerived", C(p.Derived));
        yield return ("GrtDanger", C(p.Danger));
        yield return ("GrtPressure", C(p.PressureColor));
        yield return ("GrtVelocity", C(p.VelocityColor));
        yield return ("GrtGas", C(p.EnergyColor));
        yield return ("GrtTime", Light("color_diagram_range"));
    }

    /// <summary>On screen the panels are the light preset's bar gray, and the dark theme's bright accents get darker
    /// ones that read on white, the light preset's where it has the key.</summary>
    static IEnumerable<(string Key, Color Colour)> ScreenLightColours()
    {
        foreach (var (key, colour) in LightColours())
            yield return key switch
            {
                "GrtPanelBg" => (key, Light("color_bar_bg")),
                "GrtDerived" => (key, Color.Parse("#6B6B6B")),   // The paper grey #808080 is 3.5:1 on the bar grey
                _ => (key, colour),
            };
        yield return ("GrtUserFile", Color.Parse("#9A5200"));   // #B25F00 was 4.0:1 on the bar grey
        yield return ("GrtAccent", Light("color_bar_border"));
        yield return ("GrtInfo", Color.Parse("#8A6100"));
        yield return ("GrtMeasure", Color.Parse("#8F5200"));    // #B86E00 was 3.4:1
        yield return ("GrtGood", Color.Parse("#2E7D32"));
        yield return ("GrtNoteNumber", Light("color_doku_code_number"));
        yield return ("GrtNoteDecimal", Light("color_doku_code_float"));
        yield return ("GrtTabProjectBg", Light("color_tabpanel_project_bg"));
        yield return ("GrtTabProjectBgInactive", Light("color_tabpanel_project_bg_inactive"));
        yield return ("GrtTabProjectBorder", Light("color_tabpanel_project_border_selected"));
        yield return ("GrtTabBg", Light("color_tabpanel_bg"));
        yield return ("GrtTabBgInactive", Colors.White);
        yield return ("GrtTabBorder", Light("color_tabpanel_border_selected"));
        yield return ("GrtBorder", Light("color_window_border"));   // A step below the headers
        yield return ("MenuFlyoutPresenterBorderBrush", Color.Parse("#4A4F57"));   // A dark frame round a menu
        var accent = Light("color_bar_border");
        yield return ("GrtAccentSoft", Color.FromArgb(0x40, accent.R, accent.G, accent.B));   // The accent at 25 %
        // The segment that is on, the light preset's selection (white on the bar border's blue is only 4.4:1)
        yield return ("GrtSelectedBg", Light("color_diagram_ladder_sel_bg"));
        yield return ("GrtSelectedText", Light("color_diagram_ladder_sel_text"));
        // The Model chip's tint, that selection at 14 % (28 % under the pointer)
        var selected = Light("color_diagram_ladder_sel_bg");
        yield return ("GrtSelectedTint", Color.FromArgb(0x24, selected.R, selected.G, selected.B));
        yield return ("GrtSelectedTintHover", Color.FromArgb(0x47, selected.R, selected.G, selected.B));
        yield return ("GrtInputBg", Colors.White);   // ours: white edit fields on the bar grey
        yield return ("GrtPaperBg", Light("color_doku_bg"));
        yield return ("GrtDrawingBg", Light("color_drawing_bg"));
        yield return ("GrtLink", Color.Parse("#1A5FB4"));   // A page's links, readable on white
        yield return ("GrtDokuHeadingBg", Color.Parse("#40808080"));
        yield return ("GrtDokuTableBorder", Color.Parse("#808080"));
        // The powder search's steps, the light preset's (they read on the light list)
        string[] steps = ["00", "01", "03", "05", "10", "20"];
        for (int i = 0; i < steps.Length; i++)
            yield return ($"GrtSynthBand{i}", Light("color_deviation_" + steps[i]));
    }

    static Color Light(string key) => Color.Parse(PresetColours.Default.Hex(key));

    /// <summary>The dark theme's own brush (Themes/GrtTheme.axaml), for an off-screen picture that must stay dark
    /// while the app shows a light preset. The keys the 2026-10 refresh changed on screen
    /// keep the chart's dark palette there, so an exported picture looks as before.</summary>
    public static IEnumerable<(string Key, IBrush Brush)> DarkBrushes()
    {
        if (Application.Current is not { } app) yield break;
        var kept = ExportDark().ToDictionary(k => k.Key, k => k.Colour);
        foreach (var (key, _) in ScreenLightColours())
            if (kept.TryGetValue(key, out var colour)) yield return (key, new SolidColorBrush(colour));
            else if (app.Styles.TryGetResource(key, ThemeVariant.Dark, out var v) && v is IBrush b) yield return (key, b);
    }

    /// <summary>The pre-refresh dark values of the keys the refresh changed: the chart's dark palette.</summary>
    static IEnumerable<(string Key, Color Colour)> ExportDark()
    {
        var p = ChartPainter.Dark;
        static Color C(ScottPlot.Color c) => Color.Parse(c.ToHex());
        yield return ("GrtWindowBg", C(p.FigureBg));
        yield return ("GrtPanelBg", C(p.DataBg));
        yield return ("GrtHeaderBg", C(p.GridLine));
        yield return ("GrtDerived", C(p.Derived));
        yield return ("GrtDanger", C(p.Danger));
        yield return ("GrtPressure", C(p.PressureColor));
    }
}
