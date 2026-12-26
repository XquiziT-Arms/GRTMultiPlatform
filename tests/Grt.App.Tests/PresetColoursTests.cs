// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The active colour preset's colours, as every chart reads them.</summary>
public sealed class PresetColoursTests
{
    static ColorPreset User(string name, params (string Key, string Hex)[] values) =>
        new(9, name, false, false, false, values.Select(v => new KeyValuePair<string, string>(v.Key, v.Hex)).ToList());

    /// <summary>Appearance's three diagram area colors reach the results diagram's palette.</summary>
    [Fact]
    public void ChangedAreaColors_ReachTheChartPalette()
    {
        var p = ChartPainter.PaletteFor(PresetColours.Of(User("Mine", ("color_diagram_area_pmax", "#112233"),
            ("color_diagram_area_pmax15", "#445566"), ("color_diagram_area_pmax25", "#778899"))));
        Assert.Equal(("#112233", "#445566", "#778899"), (p.AreaPmax.ToHex(), p.AreaPmax15.ToHex(), p.AreaPmax25.ToHex()));
    }

    [Fact]
    public void Shipped_DefaultIsLight_DefaultDarkIsDark()
    {
        Assert.True(PresetColours.Default.Light);
        Assert.False(PresetColours.DefaultDark.Light);
        Assert.Equal(ColorPresets.Default().All[1].Values.Single(kv => kv.Key == "color_diagram_bg").Value,
            PresetColours.DefaultDark.Hex("color_diagram_bg"));
        Assert.Equal("#ffffff", PresetColours.Default.Hex("color_diagram_bg"));
    }

    [Fact]
    public void UserPreset_LightByItsDiagramBackground_MissingKeysFromItsStandard()
    {
        var dark = PresetColours.Of(User("Mine", ("color_diagram_bg", "#101010")));
        Assert.False(dark.Light);
        Assert.Equal("#101010", dark.Hex("color_diagram_bg"));
        Assert.Equal(PresetColours.DefaultDark.Hex("color_listbox_bg"), dark.Hex("color_listbox_bg"));
        var light = PresetColours.Of(User("Paper", ("color_diagram_bg", "#F0F0E0"), ("color_diagram_pressure", "junk")));
        Assert.True(light.Light);
        Assert.Equal(PresetColours.Default.Hex("color_diagram_pressure"), light.Hex("color_diagram_pressure"));   // bad value
        Assert.Equal("#808080", light.Hex("no_such_key"));
    }

    /// <summary>A user preset's kept standard wins over its brightness.</summary>
    [Fact]
    public void UserPreset_KeptStandard_WinsOverBrightness()
    {
        var p = User("Mine", ("color_diagram_bg", "#ffffff")) with { Light = false };
        Assert.False(PresetColours.IsLight(p));
        Assert.False(PresetColours.Of(p).Light);
        Assert.True(PresetColours.Of(User("Night", ("color_diagram_bg", "#000000")) with { Light = true }).Light);
    }

    [Fact]
    public void Edited_OnlyWhereTheColourDiffersFromTheStandard()
    {
        var copy = PresetColours.Of(User("Copy", ("color_diagram_bg", PresetColours.DefaultDark.Hex("color_diagram_bg").ToUpperInvariant()),
            ("color_diagram_pressure", "#00FF00")));
        Assert.False(copy.IsEdited("color_diagram_bg"));
        Assert.True(copy.IsEdited("color_diagram_pressure"));
        Assert.False(copy.IsEdited("color_listbox_bg"));
        Assert.False(PresetColours.DefaultDark.IsEdited("color_diagram_pressure"));
    }

    [Fact]
    public void ChartPalette_ShippedPresetsKeepTheirPalette_EditsOverride()
    {
        Assert.Equal(ChartPainter.Dark, ChartPainter.PaletteFor(PresetColours.DefaultDark));
        Assert.Equal(ChartPainter.Light, ChartPainter.PaletteFor(PresetColours.Default));
        var p = ChartPainter.PaletteFor(PresetColours.Of(User("Mine", ("color_diagram_bg", PresetColours.DefaultDark.Hex("color_diagram_bg")),
            ("color_diagram_pressure", "#00ff00"))));
        Assert.Equal(ScottPlot.Color.FromHex("#00FF00"), p.PressureColor);
        Assert.Equal(ChartPainter.Dark.FigureBg, p.FigureBg);
    }
}
