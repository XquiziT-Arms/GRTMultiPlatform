// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>View ▸ Colors, Appearance..'s colour editor: the user's own presets,
/// made, renamed, deleted and edited, and kept in session.json.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class ColourEditorTests : IDisposable
{
    readonly FakeDialogs _dialogs = new();
    readonly string _tmp = Directory.CreateTempSubdirectory("grt-colours-").FullName;

    public void Dispose()
    {
        Directory.Delete(_tmp, recursive: true);
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        ViewLook.Current.Sizes = ViewSizes.Standard;
    }

    MainWindowViewModel Main(Workspace ws, ReloadingDb db) => new(ws, db, TestUserDb.Unused(), _dialogs, a => a());

    AppearanceViewModel Editor(ColorPresets presets, List<int>? applied = null) =>
        new(presets, id => { applied?.Add(id); presets.Select(id); }, _dialogs);

    static string FirstKey(ColorPreset p) => p.Values[0].Key;

    [Fact]
    public async Task New_CopiesTheStandard_NewWithCopy_CopiesThePicked()
    {
        var presets = ColorPresets.Default();
        var vm = Editor(presets);
        vm.Preset = 0;
        _dialogs.TextAnswers.Enqueue("Mine");
        await vm.NewCommand.ExecuteAsync(null);
        Assert.Equal(["Default", "DefaultDark", "Mine"], vm.Presets);
        Assert.Equal(2, vm.Preset);
        Assert.True(vm.IsUserPreset);
        var standard = presets.All[1];
        Assert.Equal(UserColorPresets.CleanValues(standard.Values), presets.All[2].Values);
        Assert.Equal(presets.All[2].Values.Select(kv => kv.Key), vm.Colours.Select(r => r.Key));

        vm.Preset = 0;
        _dialogs.TextAnswers.Enqueue("  Light copy ");   // trimmed
        await vm.NewWithCopyCommand.ExecuteAsync(null);
        Assert.Equal("Light copy", presets.All[3].Name);
        Assert.Equal(UserColorPresets.CleanValues(presets.All[0].Values), presets.All[3].Values);
        Assert.Equal(presets.All[0].ColoredWindowBg, presets.All[3].ColoredWindowBg);
        Assert.Equal(1, presets.CurrentId);   // nothing applied yet: still DefaultDark
    }

    [Theory]
    [InlineData("")]
    [InlineData("Default")]
    [InlineData("defaultdark")]
    [InlineData("Mine")]
    [InlineData("a:b")]
    [InlineData("a;b")]
    [InlineData("a=b")]
    public async Task BadNames_AreRefused(string name)
    {
        var presets = ColorPresets.Default();
        presets.Add("Mine", false, false, false, []);
        var vm = Editor(presets);
        _dialogs.TextAnswers.Enqueue(name);
        await vm.NewCommand.ExecuteAsync(null);
        Assert.Equal(3, presets.All.Count);
        if (name != "") Assert.NotNull(vm.Error);
        _dialogs.TextAnswers.Enqueue(null);   // Cancel
        await vm.NewCommand.ExecuteAsync(null);
        Assert.Equal(3, presets.All.Count);
    }

    [Fact]
    public async Task ShippedPresets_AreReadOnly()
    {
        var presets = ColorPresets.Default();
        var vm = Editor(presets);
        var before = presets.All[1];
        Assert.False(vm.IsUserPreset);
        Assert.False(vm.RenameCommand.CanExecute(null));
        Assert.False(vm.DeleteCommand.CanExecute(null));
        Assert.False(vm.ResetColoursCommand.CanExecute(null));
        Assert.False(vm.AppendStandardCommand.CanExecute(null));
        Assert.False(vm.SetColour(FirstKey(before), "#123456"));
        Assert.NotNull(vm.Error);
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Same(before, presets.All[1]);
        Assert.Throws<InvalidOperationException>(() => presets.Replace(before with { Name = "X" }));
    }

    [Fact]
    public async Task SetColour_TakesRrggbbOnly()
    {
        var presets = ColorPresets.Default();
        var vm = Editor(presets);
        _dialogs.TextAnswers.Enqueue("Mine");
        await vm.NewCommand.ExecuteAsync(null);
        var key = FirstKey(presets.All[2]);
        var old = presets.All[2].Values[0].Value;
        foreach (var bad in new[] { "red", "#12345", "#1234567", "123456", "#12345g", "" })
        {
            Assert.False(vm.SetColour(key, bad));
            Assert.NotNull(vm.Error);
            Assert.Equal(old, presets.All[2].Values[0].Value);
        }
        Assert.True(vm.SetColour(key, " #ABCDEF "));
        Assert.Null(vm.Error);
        Assert.Equal("#abcdef", presets.All[2].Values[0].Value);
        Assert.Equal("#abcdef", vm.Colours[0].Hex);
        Assert.False(vm.SetColour("NoSuchKey", "#000000"));
        Assert.DoesNotContain(presets.All[2].Values, kv => kv.Key == "NoSuchKey");
    }

    [Fact]
    public async Task Rename_Delete_Reset_AppendStandard()
    {
        var presets = ColorPresets.Default();
        var applied = new List<int>();
        var vm = Editor(presets, applied);
        var standard = presets.All[1];
        presets.Add("Mine", false, false, false,
            [new(standard.Values[0].Key, "#010203"), new(standard.Values[1].Key, "#040506")]);
        Assert.Equal(["Default", "DefaultDark", "Mine"], vm.Presets);   // the editor follows the list
        vm.Preset = 2;

        _dialogs.TextAnswers.Enqueue("Yours");
        await vm.RenameCommand.ExecuteAsync(null);
        Assert.Equal("Yours", presets.All[2].Name);
        Assert.Equal("Yours", vm.Presets[2]);

        _dialogs.Confirms.Enqueue(false);
        await vm.ResetColoursCommand.ExecuteAsync(null);
        Assert.Equal("#010203", presets.All[2].Values[0].Value);
        _dialogs.Confirms.Enqueue(true);
        await vm.ResetColoursCommand.ExecuteAsync(null);
        Assert.Equal(PresetColours.DefaultDark.Hex(standard.Values[0].Key), presets.All[2].Values[0].Value);
        Assert.Equal(2, presets.All[2].Values.Count);

        vm.AppendStandardCommand.Execute(null);
        Assert.Equal(UserColorPresets.CleanValues(standard.Values).Select(kv => kv.Key), presets.All[2].Values.Select(kv => kv.Key));
        Assert.Equal(presets.All[2].Values.Count, vm.Colours.Count);

        vm.Apply();
        _dialogs.Confirms.Enqueue(false);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(3, presets.All.Count);
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteCommand.ExecuteAsync(null);   // the preset in use: the standard is applied first
        Assert.Equal([2, 1], applied);
        Assert.Equal(2, presets.All.Count);
        Assert.Equal(["Default", "DefaultDark"], vm.Presets);
        Assert.Equal(1, vm.Preset);
        Assert.Equal(1, presets.CurrentId);
    }

    [Fact]
    public void Load_DropsBadLinesNamesAndColours()
    {
        var presets = UserColorPresets.Load([
            "Mine:1:0:1;MainWinBg::#AABBCC;Bad::red;MainWinBg::#000000;bad key::#000000",
            null, "", "mine:0:0:0", "Default:0:0:0", "a=b:0:0:0", "Two\nlines:0:0:0", "Second:0:1:0",
        ]);
        Assert.Equal(["Mine", "Second"], presets.Select(p => p.Name));
        Assert.Equal([new KeyValuePair<string, string>("MainWinBg", "#aabbcc")], presets[0].Values);
        Assert.True(presets[0].ColoredTabPanel);
        Assert.True(presets[1].ColoredScrollbars);
        Assert.Equal(UserColorPresets.MaxCount,
            UserColorPresets.Load(Enumerable.Range(0, 150).Select(i => (string?)$"P{i}:0:0:0").ToList()).Count);
        Assert.Null(UserColorPresets.Save(ColorPresets.Default()));
    }

    [AvaloniaFact]
    public async Task UserPresets_SurviveTheSession_AndReachTheCharts()
    {
        using var ws = new Workspace(new Settings());
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        var main = Main(ws, db);
        var key = FirstKey(main.ColorPresets.All[1]);
        _dialogs.OnAppearance = vm =>
        {
            _dialogs.TextAnswers.Enqueue("Mine");
            vm.NewCommand.Execute(null);   // FakeDialogs answers at once
            Assert.True(vm.SetColour(key, "#123456"));
            vm.Apply();
        };
        await main.OpenAppearanceCommand.ExecuteAsync(null);
        Assert.Equal(2, main.ColorPresets.CurrentId);
        Assert.Equal("#123456", ViewLook.Current.Colours.Hex(key));

        var file = Path.Combine(_tmp, "session.json");
        LastOpen.Write(file, main.LastOpen());
        var session = LastOpen.Read(file);
        Assert.Equal(2, session.ColorPresetActive);
        var back = Main(ws, db);
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        back.LoadViewLook(session);
        Assert.Equal(["Default", "DefaultDark", "Mine"], back.ColorPresets.All.Select(p => p.Name));
        Assert.Equal(2, back.ColorPresets.CurrentId);
        Assert.Equal("#123456", ViewLook.Current.Colours.Hex(key));

        back.LoadViewLook(session with { ColorPresetsUser = ["Mine:0:0:0;" + key + "::nope"] });
        Assert.Equal("Mine", back.ColorPresets.Current.Name);
        Assert.Equal(PresetColours.DefaultDark.Hex(key), ViewLook.Current.Colours.Hex(key));   // bad colour → standard
        back.LoadViewLook(session with { ColorPresetsUser = null });   // the preset is gone → DefaultDark
        Assert.Equal(1, back.ColorPresets.CurrentId);
        Assert.Equal(2, back.ColorPresets.All.Count);
    }

    /// <summary>Two Appearance windows (from sibling main windows) on one preset list keep in step; a delete
    /// in one doesn't leave the other removing the wrong row.</summary>
    [Fact]
    public async Task TwoEditors_OnOnePresetList_StayInStep()
    {
        var presets = ColorPresets.Default();
        var a = Editor(presets);
        var b = Editor(presets);
        _dialogs.TextAnswers.Enqueue("One");
        await a.NewCommand.ExecuteAsync(null);
        _dialogs.TextAnswers.Enqueue("Two");
        await a.NewCommand.ExecuteAsync(null);
        Assert.Equal(["Default", "DefaultDark", "One", "Two"], b.Presets);
        b.Preset = 3;
        a.Preset = 2;
        _dialogs.Confirms.Enqueue(true);
        await a.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(["Default", "DefaultDark", "Two"], b.Presets);
        Assert.Equal("Two", b.Presets[b.Preset]);   // still the same preset, at its new id
        _dialogs.Confirms.Enqueue(true);
        await b.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(["Default", "DefaultDark"], presets.All.Select(p => p.Name));
        Assert.Equal(["Default", "DefaultDark"], a.Presets);
    }

    /// <summary>An edit to the preset in use reaches the charts at once, as it reaches the plugins; Cancel
    /// keeps it, like the dialog's other steps.</summary>
    [AvaloniaFact]
    public async Task EditToThePresetInUse_GoesLive()
    {
        using var ws = new Workspace(new Settings());
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        var main = Main(ws, db);
        var key = FirstKey(main.ColorPresets.All[1]);
        _dialogs.OnAppearance = vm =>
        {
            _dialogs.TextAnswers.Enqueue("Mine");
            vm.NewCommand.Execute(null);
            vm.Apply();
            Assert.True(vm.SetColour(key, "#123456"));   // then Cancel: nothing more
        };
        await main.OpenAppearanceCommand.ExecuteAsync(null);
        Assert.Equal("#123456", main.ColorPresets.Current.Values.First(kv => kv.Key == key).Value);
        Assert.Equal("#123456", ViewLook.Current.Colours.Hex(key));
    }

    /// <summary>A rename that only changes the case is the preset's own name, not a taken one.</summary>
    [Fact]
    public async Task Rename_CaseOnly_IsTaken()
    {
        var presets = ColorPresets.Default();
        presets.Add("mine", false, false, false, []);
        presets.Add("Other", false, false, false, []);
        var vm = Editor(presets);
        vm.Preset = 2;
        _dialogs.TextAnswers.Enqueue("Mine");
        await vm.RenameCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal("Mine", presets.All[2].Name);
        _dialogs.TextAnswers.Enqueue("OTHER");   // another preset's name still is refused
        await vm.RenameCommand.ExecuteAsync(null);
        Assert.NotNull(vm.Error);
        Assert.Equal("Mine", presets.All[2].Name);
    }

    /// <summary>The preset in use is kept by name, so a dropped session line before it doesn't pick
    /// another; an older session (id only) maps its id to the line's name before the bad lines go.</summary>
    [AvaloniaFact]
    public void ActivePreset_SurvivesADroppedLine()
    {
        using var ws = new Workspace(new Settings());
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        var main = Main(ws, db);
        main.LoadViewLook(LastOpen.None with { ColorPresetsUser = ["A:0:0:0", "B:0:0:0"], ColorPresetActive = 3 });
        Assert.Equal("B", main.ColorPresets.Current.Name);
        var session = main.LastOpen();
        Assert.Equal("B", session.ColorPresetActiveName);

        var back = Main(ws, db);
        back.LoadViewLook(session with { ColorPresetsUser = ["Bad=name:0:0:0", "A:0:0:0", "B:0:0:0"] });
        Assert.Equal("B", back.ColorPresets.Current.Name);
        back.LoadViewLook(session with { ColorPresetsUser = ["Bad=name:0:0:0", "A:0:0:0", "B:0:0:0"],
            ColorPresetActiveName = null, ColorPresetActive = 4 });   // an older session
        Assert.Equal("B", back.ColorPresets.Current.Name);
        back.LoadViewLook(session with { ColorPresetsUser = ["Bad=name:0:0:0", "A:0:0:0", "B:0:0:0"],
            ColorPresetActiveName = null, ColorPresetActive = 2 });   // its own line was the bad one → the standard
        Assert.Equal(1, back.ColorPresets.CurrentId);
        back.LoadViewLook(session with { ColorPresetActiveName = "Default", ColorPresetActive = 3 });
        Assert.Equal(0, back.ColorPresets.CurrentId);
    }

    /// <summary>A preset made from DefaultDark stays DefaultDark-based when its diagram turns white; an
    /// older session line (no standard) has it worked out once, on load.</summary>
    [Fact]
    public async Task UserPreset_KeepsItsStandard()
    {
        var presets = ColorPresets.Default();
        var vm = Editor(presets);
        _dialogs.TextAnswers.Enqueue("Mine");
        await vm.NewCommand.ExecuteAsync(null);
        Assert.False(presets.All[2].Light);
        Assert.True(vm.SetColour("color_diagram_bg", "#ffffff"));
        var colours = PresetColours.Of(presets.All[2]);
        Assert.False(colours.Light);
        Assert.False(colours.IsEdited("color_listbox_bg"));
        Assert.Equal(ChartPainter.Dark.Fg, ChartPainter.PaletteFor(colours).Fg);
        Assert.StartsWith("Mine:1:1:1:0;", UserColorPresets.Save(presets)![0]);

        vm.Preset = 0;
        _dialogs.TextAnswers.Enqueue("Paper");
        await vm.NewWithCopyCommand.ExecuteAsync(null);
        Assert.True(presets.All[3].Light);

        var old = UserColorPresets.Load(["Paper:0:0:0;color_diagram_bg::#ffffff", "Night:0:0:0;color_diagram_bg::#000000"]);
        Assert.Equal([true, false], old.Select(p => p.Light));
    }

    [AvaloniaFact]
    public void Window_ShowsTheColours_AndEditsThem()
    {
        var presets = ColorPresets.Default();
        presets.Add("Mine", false, false, false, [new(FirstKey(presets.All[1]), "#010203")]);
        var vm = Editor(presets);
        vm.Preset = 2;
        var window = new AppearanceWindow { DataContext = vm };
        window.Show(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        try
        {
            var box = window.GetVisualDescendantsOf<TextBox>().First(t => t.Text == "#010203");
            Assert.False(box.IsReadOnly);
            box.Text = "#a0b0c0";
            box.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Input.InputElement.LostFocusEvent));
            Assert.Equal("#a0b0c0", presets.All[2].Values[0].Value);
            vm.Preset = 1; Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.All(window.GetVisualDescendantsOf<TextBox>().Where(t => t.Text?.StartsWith('#') == true),
                t => Assert.True(t.IsReadOnly));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Window_Rename_KeepsThePresetPicked()
    {
        var presets = ColorPresets.Default();
        presets.Add("Mine", false, false, false, [new(FirstKey(presets.All[1]), "#010203")]);
        var vm = Editor(presets);
        vm.Preset = 2;
        var window = new AppearanceWindow { DataContext = vm };
        window.Show(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        try
        {
            _dialogs.TextAnswers.Enqueue("Yours");
            await vm.RenameCommand.ExecuteAsync(null);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, vm.Preset);
            Assert.Equal(2, window.GetVisualDescendantsOf<ComboBox>().First().SelectedIndex);
            Assert.NotEmpty(vm.Colours);
            Assert.True(vm.RenameCommand.CanExecute(null));
        }
        finally { window.Close(); }
    }
}

static class VisualFind
{
    public static IEnumerable<T> GetVisualDescendantsOf<T>(this Avalonia.Visual v) where T : Avalonia.Visual =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(v).OfType<T>();
}
