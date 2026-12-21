// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class ThemeTests
{
    public static Color Brush(string key)
    {
        Assert.True(Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var r), key);
        return Assert.IsAssignableFrom<ISolidColorBrush>(r).Color;
    }

    [AvaloniaFact]
    public void App_IsDark()
    {
        Assert.Equal(ThemeVariant.Dark, Application.Current!.RequestedThemeVariant);
    }

    [AvaloniaTheory]
    [InlineData("GrtWindowBg", "#16191E")]   // DefaultDark's color_window_bg
    [InlineData("GrtPanelBg", "#232830")]    // color_bar_bg
    [InlineData("GrtHeaderBg", "#353C47")]   // lifted
    [InlineData("GrtText", "#E6E6E6")]       // color_window_text
    [InlineData("GrtDerived", "#9AA3AE")]   // lightened for contrast
    [InlineData("GrtAccent", "#4FA3E0")]
    [InlineData("GrtDanger", "#F07272")]
    [InlineData("GrtGood", "#6CC070")]
    [InlineData("GrtPressure", "#E87C7C")]
    [InlineData("GrtVelocity", "#8C8CF0")]
    [InlineData("GrtGas", "#50C0C0")]
    public void Tokens_HaveGrtColors(string key, string hex)
    {
        Assert.Equal(Color.Parse(hex), Brush(key));
    }

    /// <summary>The dark theme's copies of DefaultDark's colours match the preset.</summary>
    [AvaloniaTheory]
    [InlineData("GrtWindowBg", "color_window_bg")]
    [InlineData("GrtPanelBg", "color_bar_bg")]
    [InlineData("GrtText", "color_window_text")]
    [InlineData("GrtPaperBg", "color_doku_bg")]
    [InlineData("GrtDrawingBg", "color_drawing_bg")]
    [InlineData("GrtNoteNumber", "color_doku_code_number")]
    [InlineData("GrtNoteDecimal", "color_doku_code_float")]
    [InlineData("GrtTabProjectBg", "color_tabpanel_project_bg")]
    [InlineData("GrtTabProjectBgInactive", "color_tabpanel_project_bg_inactive")]
    [InlineData("GrtTabProjectBorder", "color_tabpanel_project_border_selected")]
    [InlineData("GrtSynthBand0", "color_deviation_00")]
    [InlineData("GrtSynthBand1", "color_deviation_01")]
    [InlineData("GrtSynthBand2", "color_deviation_03")]
    [InlineData("GrtSynthBand3", "color_deviation_05")]
    [InlineData("GrtSynthBand4", "color_deviation_10")]
    [InlineData("GrtSynthBand5", "color_deviation_20")]
    public void DarkTheme_CopiesTheDarkPreset(string key, string presetKey)
    {
        Assert.True(Application.Current!.Styles.TryGetResource(key, ThemeVariant.Dark, out var r), key);
        Assert.Equal(Color.Parse(PresetColours.DefaultDark.Hex(presetKey)), Assert.IsAssignableFrom<ISolidColorBrush>(r).Color);
    }

    [Fact]
    public void ShotGroupDefaults_AreTheDarkPresets()
    {
        var d = PresetColours.DefaultDark;
        Assert.Equal(
            [d.Hex("color_shotgroup_group_default"), d.Hex("color_shotgroup_poa_default"), d.Hex("color_shotgroup_group_flyer"),
             d.Hex("color_shotgroup_es"), d.Hex("color_shotgroup_sd1"), d.Hex("color_shotgroup_oscillation"),
             d.Hex("color_shotgroup_note_bg"), d.Hex("color_shotgroup_bg")],
            new[] { ShotGroup.DefaultColor, ShotGroup.PoaColor, ShotGroup.FlyerColor, ShotGroup.EsColor, ShotGroup.SdColor,
                ShotGroup.OscillationColor, ShotGroup.NoteColor, ShotGroup.FieldColor });
    }

    /// <summary>An icon-only button outside the toolbars (class "icon") is named by its tooltip for screen readers.</summary>
    [AvaloniaFact]
    public void IconButton_IsNamedByItsTooltip()
    {
        var b = new Avalonia.Controls.Button { Classes = { "icon" } };
        Avalonia.Controls.ToolTip.SetTip(b, "Change unit");
        var w = new Avalonia.Controls.Window { Content = b };
        w.Show();
        Assert.Equal("Change unit", Avalonia.Automation.AutomationProperties.GetName(b));
        w.Close();
    }

    [AvaloniaFact]
    public void MainWindow_UsesWindowBackground()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Assert.Equal(Color.Parse(PresetColours.DefaultDark.Hex("color_window_bg")), Assert.IsAssignableFrom<ISolidColorBrush>(w.Background).Color);
        Assert.Equal(14, w.FontSize);   // the 100 % body text, 13 before the UI review
        w.Close();
    }

    [AvaloniaTheory]
    [InlineData("IconUnits")] [InlineData("IconPlugin")] [InlineData("IconSearch")] [InlineData("IconWarning")]
    [InlineData("IconFile")]
    public void Icons_AreGeometries(string key)
    {
        Assert.True(Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var r), key);
        Assert.IsAssignableFrom<Avalonia.Media.Geometry>(r);
    }
}
