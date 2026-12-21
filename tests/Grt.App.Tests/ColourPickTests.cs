// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Appearance window's three switches and its pick mode: a spot clicked in another window
/// marks the colours it shows, in the preset in use.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class ColourPickTests : IDisposable
{
    readonly FakeDialogs _dialogs = new();

    public void Dispose() => ViewLook.Current.Colours = PresetColours.DefaultDark;

    AppearanceViewModel Editor(ColorPresets presets, List<int>? applied = null) =>
        new(presets, id => { applied?.Add(id); presets.Select(id); }, _dialogs);

    static ColorPresets WithMine()
    {
        var presets = ColorPresets.Default();
        var dark = presets.All[1];
        presets.Add("Mine", true, true, true, UserColorPresets.CleanValues(dark.Values), light: false);
        return presets;
    }

    [Fact]
    public void Switches_AreKept_ForAUserPreset_AndApplied_WhenInUse()
    {
        var presets = WithMine();
        presets.Select(2);
        var applied = new List<int>();
        var vm = Editor(presets, applied);
        vm.Preset = 2;
        Assert.True(vm.ColoredTabPanel);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.ColoredTabPanel = false;
        vm.ColoredScrollbars = false;
        Assert.False(presets.All[2].ColoredTabPanel);
        Assert.False(presets.All[2].ColoredScrollbars);
        Assert.True(presets.All[2].ColoredWindowBg);
        Assert.Equal([2, 2], applied);
        Assert.Contains(nameof(AppearanceViewModel.ColoredTabPanel), changed);
        Assert.Equal(presets.All[1].Values.Count, presets.All[2].Values.Count);   // colours untouched
    }

    [SampleFact]
    public void Switches_OfAShippedPreset_StayAsTheyAre()
    {
        var presets = ColorPresets.Default();
        var vm = Editor(presets);
        vm.Preset = 1;
        vm.ColoredWindowBg = false;
        Assert.True(presets.All[1].ColoredWindowBg);
        Assert.True(vm.ColoredWindowBg);
        vm.Preset = 0;
        Assert.False(vm.ColoredWindowBg);
    }

    [SampleFact]
    public void Pick_MarksTheRows_InThePresetInUse()
    {
        var presets = WithMine();
        presets.Select(2);
        var vm = Editor(presets);
        vm.Preset = 0;
        var first = vm.Pick([new("color_window_text", ChromePart.Window), new("color_bar_bg", ChromePart.Window)]);
        Assert.Equal(2, vm.Preset);
        Assert.Equal(["color_bar_bg", "color_window_text"], vm.Colours.Where(r => r.Marked).Select(r => r.Key).Order());
        Assert.Equal("color_window_text", first?.Key);
        Assert.Null(vm.Note);
        Assert.True(vm.SetColour("color_bar_bg", "#102030"));   // an edit keeps the marks
        Assert.True(vm.Colours.Single(r => r.Key == "color_bar_bg").Marked);
        vm.Preset = 1;   // another preset drops them
        Assert.DoesNotContain(vm.Colours, r => r.Marked);
    }

    [SampleFact]
    public void Pick_OfNothing_SaysSo()
    {
        var vm = Editor(ColorPresets.Default());
        Assert.Null(vm.Pick([]));
        Assert.Equal(Strings.Get("Look_PickNone"), vm.Note);
        Assert.DoesNotContain(vm.Colours, r => r.Marked);
    }

    [SampleFact]
    public void Pick_UnderASwitchThatIsOff_NamesTheSwitch()
    {
        var presets = ColorPresets.Default();
        presets.Select(0);   // Default: 0:0:0
        var vm = Editor(presets);
        Assert.NotNull(vm.Pick([new("color_window_bg", ChromePart.Window)]));
        Assert.Equal(Strings.Format("Look_PickOff", Strings.Get("Look_ColoredWindowBg")), vm.Note);
    }

    [SampleFact]
    public void Pick_OfAColourThePresetLacks_SaysSo()
    {
        var presets = ColorPresets.Default();
        presets.Add("Bare", false, false, false, [new("color_bar_bg", "#101010")], light: false);
        presets.Select(2);
        var vm = Editor(presets);
        Assert.Null(vm.Pick([new("color_window_text", ChromePart.Always)]));
        Assert.Equal(Strings.Get("Look_PickMissing"), vm.Note);
    }
}

/// <summary>Pick mode's lookup: the preset colours a spot of a window shows, from the brushes there.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class ColourPickLookupTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Colours = PresetColours.DefaultDark;

    static (Avalonia.Controls.Window Window, Avalonia.Controls.Border Panel, Avalonia.Controls.Button Button) Show()
    {
        var button = new Avalonia.Controls.Button { Content = "OK", Width = 80, Height = 30 };
        var panel = new Avalonia.Controls.Border { Width = 200, Height = 100 };
        panel[!Avalonia.Controls.Border.BackgroundProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("GrtPanelBg");
        var stack = new Avalonia.Controls.StackPanel { Children = { panel, button } };
        var window = new Avalonia.Controls.Window { Content = stack, Width = 300, Height = 300 };
        window.Show();
        Render();
        return (window, panel, button);
    }

    static void Render()   // hit-testing reads the last rendered frame
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    static Avalonia.Point Middle(Avalonia.Controls.Window w, Avalonia.Controls.Control c) =>
        Avalonia.VisualExtensions.TranslatePoint(c, new Avalonia.Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void APanel_ShowsItsBackground()
    {
        var (window, panel, _) = Show();
        try
        {
            var keys = Grt.App.Views.ColourPick.At(window, Middle(window, panel));
            Assert.Contains(new PickedColour("color_bar_bg", ChromePart.Window), keys);
        }
        finally { window.Close(); }
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void AButton_ShowsItsColours_EvenWithItsSwitchOff()
    {
        var (window, _, button) = Show();
        try
        {
            Assert.Contains(new PickedColour("color_button_bg_light", ChromePart.Window), Grt.App.Views.ColourPick.At(window, Middle(window, button)));
            ViewLook.Current.Colours = PresetColours.Default;   // 0:0:0: the theme's button, still GRT's key
            Render();
            Assert.Contains(new PickedColour("color_button_bg_light", ChromePart.Window), Grt.App.Views.ColourPick.At(window, Middle(window, button)));
        }
        finally { window.Close(); }
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void TheMeasurementChart_ShowsItsKeys()
    {
        var chart = new Grt.App.Views.MeasurementChart { Width = 200, Height = 100 };
        var window = new Avalonia.Controls.Window { Content = chart, Width = 300, Height = 300 };
        window.Show();
        Render();
        try
        {
            var keys = Grt.App.Views.ColourPick.At(window, Middle(window, chart));
            Assert.Contains(new PickedColour("color_diagram_bg", ChromePart.Always), keys);
            Assert.Contains(new PickedColour("color_diagram_pressure", ChromePart.Always), keys);
        }
        finally { window.Close(); }
    }
}

/// <summary>The Appearance window's pick button: on, a left press in another window is caught and marks
/// what it shows; one pick turns it off.</summary>
[Collection("IconSet")]
public sealed class ColourPickWindowTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Colours = PresetColours.DefaultDark;

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void APress_InAnotherWindow_MarksItsColours_AndIsCaught()
    {
        var presets = ColorPresets.Default();
        var vm = new AppearanceViewModel(presets, presets.Select, new FakeDialogs());
        var panel = new Avalonia.Controls.Border { Width = 200, Height = 100 };
        panel[!Avalonia.Controls.Border.BackgroundProperty] =
            new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("GrtPanelBg");
        var pressed = 0;
        panel.PointerPressed += (_, _) => pressed++;
        var main = new Avalonia.Controls.Window { Content = panel, Width = 300, Height = 300 };
        var look = new Grt.App.Views.AppearanceWindow { DataContext = vm, PickTargets = () => [main] };
        main.Show();
        look.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        try
        {
            var pick = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Primitives.ToggleButton>(look, "PickButton")!;
            pick.IsChecked = true;
            var at = new Avalonia.Point(150, 150);   // the panel, centred
            Avalonia.Headless.HeadlessWindowExtensions.MouseDown(main, at, Avalonia.Input.MouseButton.Left);
            Avalonia.Headless.HeadlessWindowExtensions.MouseUp(main, at, Avalonia.Input.MouseButton.Left);
            Assert.Equal(0, pressed);   // caught: the window doesn't act on it
            Assert.Contains(vm.Colours, r => r.Key == "color_bar_bg" && r.Marked);
            Assert.False(pick.IsChecked);
            Avalonia.Headless.HeadlessWindowExtensions.MouseDown(main, at, Avalonia.Input.MouseButton.Left);
            Assert.Equal(1, pressed);   // off again: presses reach the window
        }
        finally
        {
            look.Close();
            main.Close();
        }
    }

    /// <summary>The list builds only the rows on screen, so a pick far down scrolls there before it focuses.</summary>
    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void APick_FarDownTheList_ScrollsThere_AndFocusesItsBox()
    {
        var presets = ColorPresets.Default();
        var vm = new AppearanceViewModel(presets, presets.Select, new FakeDialogs());
        var panel = new Avalonia.Controls.Border { Width = 200, Height = 100 };
        panel[!Avalonia.Controls.Border.BackgroundProperty] =
            new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("GrtWindowBg");
        var main = new Avalonia.Controls.Window { Content = panel, Width = 300, Height = 300 };
        var look = new Grt.App.Views.AppearanceWindow { DataContext = vm, PickTargets = () => [main] };
        main.Show();
        look.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        try
        {
            Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Primitives.ToggleButton>(look, "PickButton")!
                .IsChecked = true;
            var at = new Avalonia.Point(150, 150);
            Avalonia.Headless.HeadlessWindowExtensions.MouseDown(main, at, Avalonia.Input.MouseButton.Left);
            Avalonia.Headless.HeadlessWindowExtensions.MouseUp(main, at, Avalonia.Input.MouseButton.Left);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var row = vm.Colours.First(r => r.Marked);
            Assert.True(vm.Colours.IndexOf(row) > 100);   // well off the first screen
            var focused = look.FocusManager?.GetFocusedElement() as Avalonia.Controls.TextBox;
            Assert.Same(row, focused?.DataContext);
        }
        finally
        {
            look.Close();
            main.Close();
        }
    }

    /// <summary>Modeless so a pick can reach the main window, and single: a second open brings the same one back.</summary>
    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void Dialogs_OneModelessWindow()
    {
        var main = new Avalonia.Controls.Window();
        main.Show();
        var dialogs = new Grt.App.Services.Dialogs(() => main);
        var presets = ColorPresets.Default();
        var shown = dialogs.ShowAppearanceAsync(new AppearanceViewModel(presets, presets.Select, new FakeDialogs()));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var w = Assert.Single(main.OwnedWindows.OfType<Grt.App.Views.AppearanceWindow>());
        Assert.True(main.IsEnabled);   // not modal
        var again = dialogs.ShowAppearanceAsync(new AppearanceViewModel(presets, presets.Select, new FakeDialogs()));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(again.IsCompleted);
        Assert.Same(w, Assert.Single(main.OwnedWindows.OfType<Grt.App.Views.AppearanceWindow>()));
        Assert.False(shown.IsCompleted);
        w.Close();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(shown.IsCompleted);
        main.Close();
    }
}
