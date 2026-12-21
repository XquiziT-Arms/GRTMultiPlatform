// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Grt.App.ViewModels;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The window itself in the preset's colours: window, panels, text, edit boxes and buttons under
/// GRT's Colored Window Background, tabs under Colored Tabpanel, scroll bars under Colored Scrollbars.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class PresetChromeTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Colours = PresetColours.DefaultDark;

    static Color Res(string key) =>
        Application.Current!.Resources.TryGetResource(key, null, out var v) && v is ISolidColorBrush b ? b.Color : default;

    static Color Dark(string key) => Color.Parse(PresetColours.DefaultDark.Hex(key));

    static bool Has(string key) => Application.Current!.Resources.TryGetResource(key, null, out _);

    static PresetColours Mine(bool tabs, bool scroll, bool window)
    {
        var dark = ColorPresets.Default().All[1];
        return PresetColours.Of(dark with { Name = "Mine", ColoredTabPanel = tabs, ColoredScrollbars = scroll, ColoredWindowBg = window });
    }

    [Fact]
    public void PresetColours_KeepTheThreeFlags()
    {
        Assert.True(PresetColours.DefaultDark.ColoredWindowBg);
        Assert.True(PresetColours.DefaultDark.ColoredTabPanel);
        Assert.True(PresetColours.DefaultDark.ColoredScrollbars);
        Assert.False(PresetColours.Default.ColoredWindowBg);
        var mine = Mine(tabs: true, scroll: false, window: false);
        Assert.True(mine.ColoredTabPanel);
        Assert.False(mine.ColoredScrollbars);
        Assert.False(mine.ColoredWindowBg);
    }

    [AvaloniaFact]
    public void DefaultDark_ColoursTheWholeWindow()
    {
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        var window = new Window { Content = new TextBlock() };
        window.Show();
        try
        {
            Assert.Equal(Dark("color_window_bg"), ((ISolidColorBrush)window.Background!).Color);
            Assert.Equal(Dark("color_window_text"), ((ISolidColorBrush)window.Foreground!).Color);
            Assert.Equal(Dark("color_bar_bg"), Res("GrtPanelBg"));
            Assert.Equal(Dark("color_window_edit_bg"), Res("TextControlBackground"));
            Assert.Equal(Dark("color_button_bg_light"), Res("ButtonBackground"));
            Assert.Equal(Dark("color_button_bg_light_focus"), Res("ButtonBackgroundPointerOver"));
            Assert.Equal(Dark("color_button_text"), Res("ButtonForeground"));
            Assert.Equal(Dark("color_tabpanel_bg"), Res("GrtTabBg"));
            Assert.Equal(Dark("color_tabpanel_bg"), Res("TabItemHeaderBackgroundSelected"));
            Assert.Equal(Dark("color_tabpanel_text_inactive"), Res("TabItemHeaderForegroundUnselected"));
            Assert.Equal(Dark("color_scroll_bg"), Res("ScrollBarTrackFill"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Default_KeepsTheSystemLook()
    {
        ViewLook.Current.Colours = PresetColours.Default;   // 0:0:0
        Assert.False(Has("ButtonBackground"));
        Assert.False(Has("TabItemHeaderBackgroundSelected"));
        Assert.False(Has("ScrollBarTrackFill"));
        Assert.Equal(Colors.White, Res("GrtWindowBg"));
        Assert.Equal(Color.Parse(PresetColours.Default.Hex("color_bar_bg")), Res("GrtPanelBg"));
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        Assert.True(Has("ButtonBackground"));
    }

    [AvaloniaFact]
    public void EachFlag_GatesItsPart()
    {
        ViewLook.Current.Colours = Mine(tabs: false, scroll: true, window: false);
        Assert.False(Has("ButtonBackground"));
        Assert.False(Has("GrtWindowBg"));   // the theme's own dark value shows
        Assert.False(Has("TabItemHeaderBackgroundSelected"));
        Assert.Equal(Dark("color_scroll_bg"), Res("ScrollBarTrackFill"));
        Assert.True(Has("GrtListTitleBg"));   // the list colours always follow the preset
    }
}
