// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's colour list opens "Select Color…" on a double click
/// (ColorPresetListField.Event_DoubleClick).</summary>
[Collection("IconSet")]
public sealed class ColourDialogTests
{
    readonly FakeDialogs _dialogs = new();

    (ColorPresets Presets, AppearanceViewModel Vm) Mine()
    {
        var presets = ColorPresets.Default();
        presets.Add("Mine", false, false, false, [new(presets.All[1].Values[0].Key, "#010203")]);
        var vm = new AppearanceViewModel(presets, presets.Select, _dialogs) { Preset = 2 };
        return (presets, vm);
    }

    [Fact]
    public async Task PickColour_StoresTheChosenColour()
    {
        var (presets, vm) = Mine();
        _dialogs.ColourAnswers.Enqueue("#A0B0C0");
        await vm.PickColourCommand.ExecuteAsync(vm.Colours[0]);
        Assert.Equal("#a0b0c0", presets.All[2].Values[0].Value);
        Assert.Equal("#a0b0c0", vm.Colours[0].Hex);
        Assert.Equal([("#010203")], _dialogs.ColoursAsked);
    }

    [Fact]
    public async Task PickColour_Cancelled_KeepsTheColour()
    {
        var (presets, vm) = Mine();
        _dialogs.ColourAnswers.Enqueue(null);
        await vm.PickColourCommand.ExecuteAsync(vm.Colours[0]);
        Assert.Equal("#010203", presets.All[2].Values[0].Value);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task PickColour_ShippedPreset_AsksNothing()
    {
        var presets = ColorPresets.Default();
        var vm = new AppearanceViewModel(presets, presets.Select, _dialogs) { Preset = 1 };
        await vm.PickColourCommand.ExecuteAsync(vm.Colours[0]);
        Assert.Empty(_dialogs.ColoursAsked);
        Assert.NotNull(vm.Error);
    }

    [AvaloniaFact]
    public void DoubleClickingARow_OpensThePicker()
    {
        var (presets, vm) = Mine();
        _dialogs.ColourAnswers.Enqueue("#445566");
        var window = new AppearanceWindow { DataContext = vm };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var swatch = window.GetVisualDescendantsOf<Border>().First(b => b.Name == "Swatch");
            swatch.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("#445566", presets.All[2].Values[0].Value);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ColourList_BuildsOnlyTheRowsOnScreen()
    {
        // a window that builds all 341 rows of a full preset, each with a text box, lags
        var presets = ColorPresets.Default();
        var vm = new AppearanceViewModel(presets, presets.Select, _dialogs) { Preset = 1 };
        var window = new AppearanceWindow { DataContext = vm, Width = 600, Height = 700 };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.True(vm.Colours.Count > 300);
            var boxes = window.GetVisualDescendantsOf<TextBox>().Count();
            Assert.InRange(boxes, 1, 60);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void PickerWindow_StartsAtTheColour_AndAnswersTheNewOne()
    {
        var w = new ColourPickerWindow("#102030");
        Assert.Equal("Select Color…", w.Title);
        Assert.Equal(Color.Parse("#102030"), w.Picker.Color);
        w.Picker.Color = Color.Parse("#405060");
        Assert.Equal("#405060", w.Answer);
    }
}
