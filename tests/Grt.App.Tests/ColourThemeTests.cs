// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Appearance window's Export.. and Import.. of GRT's .colortheme files.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class ColourThemeTests : IDisposable
{
    readonly FakeDialogs _dialogs = new();
    readonly string _tmp = Directory.CreateTempSubdirectory("grt-themes-").FullName;

    public void Dispose()
    {
        Directory.Delete(_tmp, recursive: true);
        ViewLook.Current.Colours = PresetColours.DefaultDark;
    }

    static string Sample => Path.Combine(Samples.Root, "validation", "colortheme", "DefaultDark.colortheme");

    AppearanceViewModel Editor(ColorPresets presets) => new(presets, presets.Select, _dialogs, _tmp);

    [Fact]
    public void ParseTheme_ReadsGrtsFile()
    {
        var p = UserColorPresets.ParseTheme(File.ReadAllText(Sample))!;
        Assert.Equal("DefaultDark", p.Name);
        Assert.True(p.ColoredTabPanel && p.ColoredScrollbars && p.ColoredWindowBg);
        Assert.Equal(340, p.Values.Count);
        Assert.Equal(new KeyValuePair<string, string>("color_bar_bg", "#272f3a"), p.Values[0]);
        Assert.False(p.Light);
    }

    [Fact]
    public void ThemeText_IsGrtsFormat_WithTheLabels_AndReadsBack()
    {
        var cfg = File.ReadLines(Path.Combine(Samples.Root, "src", "Grt.PluginHost", "ColorPresets.cfg"))
            .Select(l => l.TrimEnd('\r')).First(l => l.StartsWith("ColorPreset = DefaultDark:", StringComparison.Ordinal));
        var parts = cfg["ColorPreset = ".Length..].Split(';');
        var withLabels = parts.Skip(1).Select(p => p.Split(':')).Select(f => $"{f[0]}:{ColorPresets.Description(f[0])}:{f[2]}");
        var dark = ColorPresets.Default().All[1];
        Assert.Equal(string.Join("\r\n", withLabels.Prepend(parts[0])), UserColorPresets.ThemeText(dark));   // as GRT writes it
        Assert.All(dark.Values, kv => Assert.NotEmpty(ColorPresets.Description(kv.Key)));

        var light = ColorPresets.Default().All[0];
        var back = UserColorPresets.ParseTheme(UserColorPresets.ThemeText(light))!;
        Assert.Equal("Default", back.Name);
        Assert.Equal(UserColorPresets.CleanValues(light.Values), back.Values);
        Assert.True(back.Light);
    }

    [Theory]
    [InlineData("")]
    [InlineData("just text")]
    [InlineData("Name:1:1:1\r\nkey::nothex")]
    [InlineData("Bad;Name:1:1:1\r\nkey::#000000")]
    public void ParseTheme_RefusesWhatIsNoTheme(string text) => Assert.Null(UserColorPresets.ParseTheme(text));

    [Fact]
    public void ParseTheme_TakesLfAndATrailingNewline()
    {
        var p = UserColorPresets.ParseTheme("Mine:0:1:0\nk1::#AABBCC\n\n")!;
        Assert.Equal("Mine", p.Name);
        Assert.Equal((false, true, false), (p.ColoredTabPanel, p.ColoredScrollbars, p.ColoredWindowBg));
        Assert.Equal(new KeyValuePair<string, string>("k1", "#aabbcc"), Assert.Single(p.Values));
    }

    [Fact]
    public async Task Export_WritesThePickedPreset_StartsInTheUserFolder()
    {
        var presets = ColorPresets.Default();
        var vm = Editor(presets);
        vm.Preset = 1;
        await vm.ExportCommand.ExecuteAsync(null);   // cancelled
        Assert.Equal("DefaultDark.colortheme", Assert.Single(_dialogs.SuggestedNames));
        Assert.Equal(_tmp, Assert.Single(_dialogs.StartFolders));

        var path = Path.Combine(_tmp, "out.colortheme");
        _dialogs.ColorThemeSaves.Enqueue(path);
        await vm.ExportCommand.ExecuteAsync(null);
        var text = File.ReadAllText(path);
        Assert.StartsWith("DefaultDark:1:1:1\r\n", text);
        Assert.Equal(UserColorPresets.ThemeText(presets.All[1]), text);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Export_AFailure_ShowsTheError()
    {
        var vm = Editor(ColorPresets.Default());
        _dialogs.ColorThemeSaves.Enqueue(Path.Combine(_tmp, "missing", "x.colortheme"));
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.NotNull(vm.Error);
    }

    [Fact]
    public async Task Import_AddsTheTheme_AndPicksIt_WithoutApplying()
    {
        var presets = ColorPresets.Default();
        var vm = Editor(presets);
        var path = Path.Combine(_tmp, "Night.colortheme");
        File.WriteAllText(path, "Night:1:0:1\r\ncolor_bar_bg::#101010");
        _dialogs.ColorThemeOpens.Enqueue(path);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(_tmp, Assert.Single(_dialogs.StartFolders));
        Assert.Equal(["Default", "DefaultDark", "Night"], vm.Presets);
        Assert.Equal(2, vm.Preset);
        Assert.True(vm.IsUserPreset);
        Assert.Equal("#101010", Assert.Single(presets.All[2].Values).Value);
        Assert.False(presets.All[2].Light);
        Assert.Equal(1, presets.CurrentId);
        Assert.Empty(_dialogs.TextsAsked);
    }

    [Fact]
    public async Task Import_ATakenName_AsksForAnother()
    {
        var presets = ColorPresets.Default();
        var vm = Editor(presets);
        _dialogs.ColorThemeOpens.Enqueue(Sample);   // "DefaultDark" is shipped
        _dialogs.TextAnswers.Enqueue("DefaultDark");   // still taken
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(2, presets.All.Count);   // nothing added
        Assert.Equal("DefaultDark", _dialogs.TextsAsked[0].Text);
        Assert.NotNull(vm.Error);

        _dialogs.ColorThemeOpens.Enqueue(Sample);
        _dialogs.TextAnswers.Enqueue("Dark 2");
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal("Dark 2", presets.All[2].Name);
        Assert.Equal(340, presets.All[2].Values.Count);
        Assert.Equal(2, vm.Preset);
    }

    [Fact]
    public async Task Import_NoTheme_ShowsTheError_AddsNothing()
    {
        var presets = ColorPresets.Default();
        var vm = Editor(presets);
        var path = Path.Combine(_tmp, "junk.colortheme");
        File.WriteAllText(path, "not a theme");
        _dialogs.ColorThemeOpens.Enqueue(path);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(2, presets.All.Count);
        Assert.NotNull(vm.Error);

        _dialogs.ColorThemeOpens.Enqueue(Path.Combine(_tmp, "gone.colortheme"));
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(2, presets.All.Count);
        Assert.NotNull(vm.Error);
    }
}
