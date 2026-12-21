// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A new preset, then a colour changed in the Appearance window, and the program died.</summary>
[Collection("IconSet")]
public sealed class ColourCrashTests : IDisposable
{
    readonly FakeDialogs _dialogs = new();

    public void Dispose() => ViewLook.Current.Colours = PresetColours.DefaultDark;

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task NewPreset_ThenEditAColourInTheWindow(bool applied, bool enter)
    {
        var presets = ColorPresets.Default();
        var vm = new AppearanceViewModel(presets, id =>
        {
            presets.Select(id);
            ViewLook.Current.Colours = PresetColours.Of(presets.Current);
        }, _dialogs);
        var window = new AppearanceWindow { DataContext = vm };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            _dialogs.TextAnswers.Enqueue("Mine");
            await vm.NewCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            if (applied) { vm.Apply(); Dispatcher.UIThread.RunJobs(); }
            var boxes = window.GetVisualDescendantsOf<TextBox>().Where(t => t.Text?.StartsWith('#') == true && !t.IsReadOnly).ToList();
            Assert.True(boxes.Count > 2);
            var key = presets.All[2].Values[1].Key;
            var box = boxes[1];
            box.Focus(); Dispatcher.UIThread.RunJobs();
            box.SetCurrentValue(TextBox.TextProperty, "#A0B0C0");   // as typing does
            if (enter) box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            boxes[2].Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("#a0b0c0", presets.All[2].Values.First(kv => kv.Key == key).Value);
            Assert.Equal("#a0b0c0", box.Text);   // the box shows the kept value
            box.SetCurrentValue(TextBox.TextProperty, "nope"); box.Focus(); boxes[2].Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("#a0b0c0", box.Text);   // a refused value goes back
            // a second edit in the rebuilt rows
            var again = window.GetVisualDescendantsOf<TextBox>().Where(t => t.Text?.StartsWith('#') == true && !t.IsReadOnly).ToList();
            again[3].Focus(); again[3].SetCurrentValue(TextBox.TextProperty, "#0a0b0c"); again[4].Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("#0a0b0c", presets.All[2].Values[3].Value);
        }
        finally { window.Close(); }
    }
}
