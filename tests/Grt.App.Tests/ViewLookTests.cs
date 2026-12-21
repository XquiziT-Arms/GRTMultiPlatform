// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's View ▸ Text and Toolbar size.. (SetTextAndToolbarSizeWin) and View ▸ Colors, Appearance..
/// (SetAppearanceWin).</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class ViewLookTests : IDisposable
{
    readonly FakeDialogs _dialogs = new();
    readonly string _tmp = Directory.CreateTempSubdirectory("grt-look-").FullName;

    public void Dispose()
    {
        Directory.Delete(_tmp, recursive: true);
        ViewLook.Current.Sizes = ViewSizes.Standard;
        ViewLook.Current.Light = false;
    }

    [Fact]
    public void Fields_ShowPercent()
    {
        var vm = new TextSizeViewModel(new ViewSizes(1, 1.5, 0.6), _ => { });
        Assert.Equal(("100", "150", "60"), (vm.GuiText, vm.DiagramText, vm.Toolbar));
        Assert.Equal("123", TextSizeViewModel.Percent(1.234));
        Assert.Equal("125", TextSizeViewModel.Percent(1.245));   // halves away from zero
    }

    [Theory]
    [InlineData("50", "300", "10", 0.8, 2.0, 0.6, "80", "200", "60")]
    [InlineData("120", "85", "150", 1.2, 0.85, 1.5, "120", "85", "150")]
    [InlineData("abc", "", "70", 0.8, 0.8, 0.7, "80", "80", "70")]   // junk is 0 → the minimum
    [InlineData("125.4", "95 %", "-5", 1.254, 0.95, 0.6, "125", "95", "60")]
    public void Apply_Clamps_AndRewritesTheFields(string gui, string dia, string tb, double g, double d, double t,
        string g2, string d2, string t2)
    {
        ViewSizes? applied = null;
        var vm = new TextSizeViewModel(ViewSizes.Standard, s => applied = s)
            { GuiText = gui, DiagramText = dia, Toolbar = tb };
        var s = vm.Apply();
        Assert.Equal(new ViewSizes(g, d, t), s);
        Assert.Equal(s, applied);
        Assert.Equal((g2, d2, t2), (vm.GuiText, vm.DiagramText, vm.Toolbar));
    }

    [Fact]
    public void Prefs_BadOrMissing_AreOne()
    {
        Assert.Equal(new ViewSizes(1.5, 0.8, 0.6), ViewSizes.Load(1.5, 0.8, 0.6));
        Assert.Equal(ViewSizes.Standard, ViewSizes.Load(null, null, null));
        Assert.Equal(ViewSizes.Standard, ViewSizes.Load(double.NaN, 0.7, 2.5));   // 0.7 is under the text minimum
        Assert.Equal(new ViewSizes(1, 1, 0.7), ViewSizes.Load(0, double.PositiveInfinity, 0.7));
    }

    MainWindowViewModel Main(Workspace ws, ReloadingDb db) => new(ws, db, TestUserDb.Unused(), _dialogs, a => a());

    [AvaloniaFact]
    public void Attach_ForANewApp_LeavesTheOldAppAlone()
    {
        // Each headless test sets up a new App; the look must follow only the newest one, or every change re-themes
        // all the earlier tests' apps and windows.
        var old = new Application { RequestedThemeVariant = ThemeVariant.Dark };
        AppLook.Attach(old);
        old.RequestedThemeVariant = ThemeVariant.Dark;
        AppLook.Attach(Application.Current!);
        ViewLook.Current.Light = true;
        Assert.Equal(ThemeVariant.Dark, old.RequestedThemeVariant);
        Assert.Equal(ThemeVariant.Light, Application.Current!.RequestedThemeVariant);
    }

    [AvaloniaFact]
    public async Task TextSize_ApplyAndOk_Apply_Cancel_KeepsWhatWasApplied()
    {
        using var ws = new Workspace(new Settings());
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        var main = Main(ws, db);
        _dialogs.OnTextSize = vm => { vm.GuiText = "150"; vm.Apply(); vm.GuiText = "180"; };   // Apply, then Cancel
        await main.OpenTextSizeCommand.ExecuteAsync(null);
        Assert.Equal(new ViewSizes(1.5, 1, 1), ViewLook.Current.Sizes);
        _dialogs.OnTextSize = vm => Assert.Equal("150", vm.GuiText);   // opens with the sizes in use
        await main.OpenTextSizeCommand.ExecuteAsync(null);
    }

    [AvaloniaFact]
    public async Task Sizes_AndPreset_SurviveTheSession()
    {
        using var ws = new Workspace(new Settings());
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        var main = Main(ws, db);
        ViewLook.Current.Sizes = new ViewSizes(1.25, 0.9, 1.5);
        _dialogs.OnAppearance = vm => { vm.Preset = 0; vm.Apply(); };
        await main.OpenAppearanceCommand.ExecuteAsync(null);
        var file = Path.Combine(Directory.CreateTempSubdirectory("grt-look-").FullName, "session.json");
        try
        {
            LastOpen.Write(file, main.LastOpen());
            var session = LastOpen.Read(file);
            Assert.Equal((1.25, 0.9, 1.5, 0), (session.ViewGuiTextSize, session.ViewDiagramTextSize, session.ViewToolbarSize,
                session.ColorPresetActive));
            ViewLook.Current.Sizes = ViewSizes.Standard;
            var back = Main(ws, db);
            back.LoadViewLook(session);
            Assert.Equal(new ViewSizes(1.25, 0.9, 1.5), ViewLook.Current.Sizes);
            Assert.Equal(0, back.ColorPresets.CurrentId);
            Assert.True(ViewLook.Current.Light);
            back.LoadViewLook(session with { ViewGuiTextSize = 9, ColorPresetActive = 7, ColorPresetActiveName = "Nope" });   // bad → 1 and DefaultDark
            Assert.Equal(new ViewSizes(1, 0.9, 1.5), ViewLook.Current.Sizes);
            Assert.Equal(1, back.ColorPresets.CurrentId);
            Assert.False(ViewLook.Current.Light);
            back.LoadViewLook(LastOpen.None);
            Assert.Equal(ViewSizes.Standard, ViewLook.Current.Sizes);
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, recursive: true); }
    }

    [Fact]
    public void Appearance_Picker_StandardApplyCancel()
    {
        var presets = ColorPresets.Default();
        var applied = new List<int>();
        var vm = new AppearanceViewModel(presets, applied.Add);
        Assert.Equal(["Default", "DefaultDark"], vm.Presets);
        Assert.Equal(1, vm.Preset);   // GRT's cfg: ColorPresetActive = 1
        vm.Preset = 0;
        Assert.Empty(applied);   // picking alone (then Cancel) changes nothing
        vm.Apply();
        Assert.Equal([0], applied);
        vm.Standard();
        Assert.Equal(1, vm.Preset);
        Assert.Equal([0], applied);   // Standard only picks
    }

    [AvaloniaFact]
    public async Task Appearance_Apply_TellsThePlugins()
    {
        using var ws = new Workspace(new Settings());
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        var main = Main(ws, db);
        var changed = new List<int>();
        main.ColorPresets.Changed += p => changed.Add(p.Id);   // PluginHost broadcasts ColorPresetChange from this
        _dialogs.OnAppearance = vm => { vm.Preset = 0; vm.Apply(); };
        await main.OpenAppearanceCommand.ExecuteAsync(null);
        Assert.Equal([0], changed);
        Assert.Equal(0, main.ColorPresets.CurrentId);
        Assert.True(ViewLook.Current.Light);
        var handler = new CommandHandler(ws, main.ColorPresets, a => { a(); return Task.CompletedTask; });
        var reply = System.Text.Encoding.UTF8.GetString(await handler.Handle("get_colorpreset", new System.Text.Json.Nodes.JsonObject { ["ColorPresetId"] = "-1" }));
        Assert.Contains("\"Default\"", reply);
    }

    [AvaloniaFact]
    public void Sizes_ReachAWindow()
    {
        var text = new TextBlock { Text = "x" };
        var box = new TextBox();
        var big = new TextBlock { Text = "big" };
        big[!TextBlock.FontSizeProperty] = (Avalonia.Data.BindingBase)new FontSizeExtension(20).ProvideValue(null!);
        var icon = new ToolbarIcon { Icon = "disk" };
        var button = new Button { Content = icon };
        var bar = new StackPanel { Classes = { "toolbar" }, Children = { button } };
        var window = new Window { Content = new StackPanel { Children = { text, box, big, bar } } };
        window.Show();
        try
        {
            Assert.Equal(14, text.FontSize);   // 13 before the UI review
            Assert.Equal(20, big.FontSize);
            Assert.Equal(32, button.Width);
            ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 2);
            Assert.Equal(21, text.FontSize);
            Assert.Equal(21, box.FontSize);   // controls inherit the window's text
            Assert.Equal(30, big.FontSize);
            Assert.Equal(64, button.Width);
            Assert.Equal(48, icon.Width);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Preset_ReachesAWindow()
    {
        var window = new Window { Content = new TextBlock() };
        window.Show();
        try
        {
            Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
            Assert.Equal(Color.Parse(PresetColours.DefaultDark.Hex("color_window_bg")), ((ISolidColorBrush)window.Background!).Color);
            ViewLook.Current.Light = true;
            Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
            Assert.Equal(Colors.White, ((ISolidColorBrush)window.Background!).Color);
            Assert.Equal(Color.Parse(PresetColours.Default.Hex("color_diagram_text")), ((ISolidColorBrush)window.Foreground!).Color);
            ViewLook.Current.Light = false;
            Assert.Equal(Color.Parse(PresetColours.DefaultDark.Hex("color_window_bg")), ((ISolidColorBrush)window.Background!).Color);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Chart_FollowsThePreset_AndTheDiagramTextSize()
    {
        var chart = new ChartView();
        var window = new Window { Content = chart, Width = 600, Height = 400 };
        window.Show();
        try
        {
            Assert.Equal(ChartPainter.Dark, chart.Painter.Colors);
            var tick = chart.Painter.TickFontSize;
            ViewLook.Current.Light = true;
            Assert.Equal(ChartPainter.Light, chart.Painter.Colors);
            ViewLook.Current.Sizes = new ViewSizes(1, 2, 1);
            Assert.Equal(tick * 2, chart.Painter.TickFontSize);
        }
        finally { window.Close(); }
    }

    // The entry editor's height is a binding, so the View ▸ Text size factor is applied in the view model
    // (an AvaloniaFact: setting the sizes updates the open windows' bindings, which only the UI thread may touch)
    [AvaloniaFact]
    public void EntryEditorHeight_FollowsTheGuiTextSize()
    {
        var vm = new EntryEditorViewModel("projectile", DbEntry.Blank("projectile"), () => UnitSet.Metric, "t");
        Assert.Equal(560, vm.WindowHeight);
        ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 1);
        Assert.Equal(840, vm.WindowHeight);
    }
}
