// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Media;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>The application brushes taken from the color preset: ours
/// (Grt*) and Fluent's own control keys, each with the GRT key it shows and the switch it follows. A brush whose switch
/// is off, or whose key the preset (and its standard) lacks, keeps the theme's value.</summary>
public static class PresetChrome
{
    public static readonly (string Key, string Preset, ChromePart Part)[] Keys =
    [
        // GRT's list colors as its Measurement table draws them (a charge row alternates folder_bg_alt /
        // folder_bg, shots bg / bg_alt, stats folder1_bg / folder1_bg_alt) and its shot marks (included / excluded)
        ("GrtListTitleBg", "color_listbox_title_bg", ChromePart.Always),
        ("GrtListChargeBg", "color_listbox_folder_bg_alt", ChromePart.Always),
        ("GrtListChargeBgAlt", "color_listbox_folder_bg", ChromePart.Always),
        ("GrtListBg", "color_listbox_bg", ChromePart.Always), ("GrtListBgAlt", "color_listbox_bg_alt", ChromePart.Always),
        ("GrtListStatBg", "color_listbox_folder1_bg", ChromePart.Always),
        ("GrtListStatBgAlt", "color_listbox_folder1_bg_alt", ChromePart.Always),
        // GRT's selected line: with the focus, and while a cell of it is open for editing
        ("GrtListSelectedFocus", "color_listbox_selected_focus", ChromePart.Always),
        ("GrtListSelected", "color_listbox_selected_bg", ChromePart.Always),
        ("GrtShotIncluded","color_shotgroup_group_default", ChromePart.Always),
        ("GrtShotExcluded", "color_shotgroup_group_flyer", ChromePart.Always),
        ("GrtDrawingBg", "color_drawing_bg", ChromePart.Always),   // the drawing itself always paints it


        ("GrtWindowBg", "color_window_bg", ChromePart.Window),
        ("GrtText", "color_window_text", ChromePart.Window),
        ("GrtPanelBg", "color_bar_bg", ChromePart.Window),
        ("GrtPaperBg", "color_doku_bg", ChromePart.Window),   // a report page's text is GrtText, so the two go together
        ("MenuFlyoutPresenterBackground", "color_bar_bg", ChromePart.Window),
        ("TextControlBackground", "color_window_edit_bg", ChromePart.Window),
        ("TextControlBackgroundPointerOver", "color_window_edit_bg", ChromePart.Window),
        ("TextControlBackgroundFocused", "color_window_edit_bg", ChromePart.Window),
        ("TextControlForeground", "color_window_text", ChromePart.Window),
        ("TextControlForegroundPointerOver", "color_window_text", ChromePart.Window),
        ("TextControlForegroundFocused", "color_window_text", ChromePart.Window),
        ("TextControlForegroundDisabled", "color_window_text_disabled", ChromePart.Window),
        ("ComboBoxBackground", "color_window_edit_bg", ChromePart.Window),
        ("ComboBoxBackgroundPointerOver", "color_window_edit_bg", ChromePart.Window),
        ("ComboBoxForeground", "color_window_text", ChromePart.Window),
        ("ButtonBackground", "color_button_bg_light", ChromePart.Window),
        ("ButtonBackgroundPointerOver", "color_button_bg_light_focus", ChromePart.Window),
        ("ButtonBackgroundPressed", "color_button_bg_dark_focus", ChromePart.Window),
        ("ButtonForeground", "color_button_text", ChromePart.Window),
        ("ButtonForegroundPointerOver", "color_button_text_focus", ChromePart.Window),
        ("ButtonForegroundPressed", "color_button_text_focus", ChromePart.Window),
        ("ButtonForegroundDisabled", "color_button_text_disabled", ChromePart.Window),
        ("ButtonBorderBrush", "color_button_border", ChromePart.Window),
        ("ButtonBorderBrushPointerOver", "color_button_border_focus", ChromePart.Window),
        ("ToggleButtonBackground", "color_button_bg_light", ChromePart.Window),
        ("ToggleButtonBackgroundPointerOver", "color_button_bg_light_focus", ChromePart.Window),
        ("ToggleButtonForeground", "color_button_text", ChromePart.Window),
        ("ToggleButtonForegroundPointerOver", "color_button_text_focus", ChromePart.Window),

        ("GrtTabBg", "color_tabpanel_bg", ChromePart.Tabs),
        ("TabItemHeaderBackgroundSelected", "color_tabpanel_bg", ChromePart.Tabs),
        ("TabItemHeaderBackgroundSelectedPointerOver", "color_tabpanel_bg", ChromePart.Tabs),
        ("TabItemHeaderBackgroundSelectedPressed", "color_tabpanel_bg", ChromePart.Tabs),
        ("GrtTabBgInactive", "color_tabpanel_bg_inactive", ChromePart.Tabs),
        ("TabItemHeaderBackgroundUnselected", "color_tabpanel_bg_inactive", ChromePart.Tabs),
        ("TabItemHeaderBackgroundUnselectedPointerOver", "color_tabpanel_bg_inactive", ChromePart.Tabs),
        ("TabItemHeaderBackgroundUnselectedPressed", "color_tabpanel_bg_inactive", ChromePart.Tabs),
        ("TabItemHeaderForegroundSelected", "color_tabpanel_text", ChromePart.Tabs),
        ("TabItemHeaderForegroundSelectedPointerOver", "color_tabpanel_text", ChromePart.Tabs),
        ("TabItemHeaderForegroundSelectedPressed", "color_tabpanel_text", ChromePart.Tabs),
        ("TabItemHeaderForegroundUnselected", "color_tabpanel_text_inactive", ChromePart.Tabs),
        ("TabItemHeaderForegroundUnselectedPointerOver", "color_tabpanel_text_inactive", ChromePart.Tabs),
        ("TabItemHeaderForegroundUnselectedPressed", "color_tabpanel_text_inactive", ChromePart.Tabs),
        ("GrtTabBorder", "color_tabpanel_border_selected", ChromePart.Tabs),
        ("TabItemHeaderSelectedPipeFill", "color_tabpanel_border_selected", ChromePart.Tabs),
        ("GrtTabProjectBg", "color_tabpanel_project_bg", ChromePart.Tabs),
        ("GrtTabProjectBgInactive", "color_tabpanel_project_bg_inactive", ChromePart.Tabs),
        ("GrtTabProjectBorder", "color_tabpanel_project_border_selected", ChromePart.Tabs),

        ("ScrollBarBackground", "color_scroll_bg", ChromePart.Scrollbars),
        ("ScrollBarBackgroundPointerOver", "color_scroll_bg", ChromePart.Scrollbars),
        ("ScrollBarTrackFill", "color_scroll_bg", ChromePart.Scrollbars),
        ("ScrollBarTrackFillPointerOver", "color_scroll_bg", ChromePart.Scrollbars),
        ("ScrollBarTrackStroke", "color_scroll_border", ChromePart.Scrollbars),
        // ours: the thumb in GRT's selected button color, which reads on its scroll background
        ("ScrollBarPanningThumbBackground", "color_scroll_button_selected", ChromePart.Scrollbars),
        ("ScrollBarThumbFillPointerOver", "color_scroll_button_selected", ChromePart.Scrollbars),
        ("ScrollBarThumbFillPressed", "color_scroll_border_active", ChromePart.Scrollbars),
        ("ScrollBarButtonBackground", "color_scroll_button", ChromePart.Scrollbars),
        ("ScrollBarButtonBackgroundPointerOver", "color_scroll_button_active", ChromePart.Scrollbars),
        ("ScrollBarButtonBackgroundPressed", "color_scroll_button_selected", ChromePart.Scrollbars),
        ("ScrollBarButtonArrowForeground", "color_scroll_symbol", ChromePart.Scrollbars),
        ("ScrollBarButtonArrowForegroundPointerOver", "color_scroll_symbol_active", ChromePart.Scrollbars),
        ("ScrollBarButtonArrowForegroundPressed", "color_scroll_symbol_selected", ChromePart.Scrollbars),
    ];

    /// <summary>The brushes the preset sets: their keys and GRT keys.</summary>
    public static IEnumerable<(string Key, string Preset)> Active(PresetColours c) =>
        Keys.Where(k => c.Shows(k.Part) && c.Has(k.Preset)).Select(k => (k.Key, k.Preset));

    /// <summary>Ours, for keys GRT's presets lack (Risky: User presets): the first
    /// preset color moved the given share of the way to the second, so a user preset's chrome still matches. They
    /// follow the switch of the colors they come from.</summary>
    public static readonly (string Key, string From, string Toward, double Share, ChromePart Part)[] Mixed =
    [
        ("GrtBorder", "color_bar_bg", "color_window_text", 0.12, ChromePart.Window),
        // 10 % toward the edit color: more and the dark preset's danger red drops below 4.5:1 in the well
        ("GrtInputBg", "color_bar_bg", "color_window_edit_bg", 0.10, ChromePart.Window),
        // A menu's frame most of the way to the text, light on a dark preset and dark on a light one
        ("MenuFlyoutPresenterBorderBrush", "color_bar_bg", "color_window_text", 0.75, ChromePart.Window),
    ];

    /// <summary>The mixed brushes the preset sets: their keys and colors.</summary>
    public static IEnumerable<(string Key, Color Colour)> MixedActive(PresetColours c) =>
        Mixed.Where(m => c.Shows(m.Part) && c.Has(m.From) && c.Has(m.Toward))
            .Select(m => (m.Key, Mix(Color.Parse(c.Hex(m.From)), Color.Parse(c.Hex(m.Toward)), m.Share)));

    /// <summary><paramref name="a"/> moved <paramref name="share"/> (0..1) of the way to <paramref name="b"/>.</summary>
    public static Color Mix(Color a, Color b, double share)
    {
        static byte C(byte x, byte y, double t) => (byte)Math.Round(x + (y - x) * t);
        return Color.FromRgb(C(a.R, b.R, share), C(a.G, b.G, share), C(a.B, b.B, share));
    }
}
