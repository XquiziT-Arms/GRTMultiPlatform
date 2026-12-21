// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The two models, Compare, Kolbe heat loss, Kolbe covolume and Kolbe Ba of every powder are no
/// longer in the Extras menu: the toolbar's Model button has them all. Their keys still work and are still listed.</summary>
[Collection("IconSet")]
public sealed class ExtrasMenuModelTests : IDisposable
{
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); }

    [AvaloniaFact]
    public void Extras_EndsWithPowderCalibration_AndHasNoModelItems()
    {
        var w = new MainWindow();
        try
        {
            var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
            Assert.Equal(Strings.Get("Cmd_PowderCalibration"), (extras.Items[^1] as MenuItem)?.Header);   // no separator left over
        }
        finally { w.Close(); }
        Assert.DoesNotContain(MenuModel.Main.SelectMany(m => m.Flatten()), e => e.Bnp1);
    }

    [AvaloniaFact]
    public void TheKeys_StillWork_WithoutTheMenuItems()
    {
        var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        _own.Add(ws);
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        _own.Add(vm);
        vm.ModelPerTab = false;   // All load tabs: the workspace's settings
        var w = new MainWindow(vm, host: null);
        w.Show();
        try
        {
            var mac = OperatingSystem.IsMacOS();
            void Press(string gesture, string macGesture)
            {
                var g = KeyGesture.Parse(mac ? macGesture : gesture);
                Assert.Single(w.KeyBindings, b => b.Gesture.Equals(g)).Command!.Execute(null);
                Dispatcher.UIThread.RunJobs();
            }
            Press("Ctrl+Shift+B", "Cmd+Shift+B");
            Press("Ctrl+Shift+V", "Cmd+Shift+V");
            Assert.False(vm.CompareGrt);   // nothing under Gordon's model, as before
            Assert.True(vm.Bnp1Covolume);
            Press("Ctrl+B", "Cmd+B");
            Press("Ctrl+Shift+B", "Cmd+Shift+B");
            Press("Ctrl+H", "Cmd+Shift+H");
            Press("Ctrl+Shift+V", "Cmd+Shift+V");
            Assert.Equal((InteriorModel.Bnp1, true, 0.75, false),
                (ws.Settings.Model, ws.Settings.CompareGrt, ws.Settings.Bnp1HeatLoss, ws.Settings.Bnp1Covolume));
        }
        finally { w.Close(); }
    }

    [Fact]
    public void KeyboardShortcuts_ListsTheKeys_UnderModel()
    {
        var model = Shortcuts.Menus(bnp1: true).Single(s => s.Key == "Model_Panel");
        Assert.Equal("Model", Shortcuts.Title(model));
        Assert.Equal(["Ctrl+B", "Ctrl+Shift+B", "Ctrl+H", "Ctrl+Shift+V"], model.Rows.Select(r => Shortcuts.KeysText(r, mac: false)));
    }

    public static TheoryData<string> Languages() => ModelPanelTests.Languages();

    /// <summary>Powder Calibration's two lines name the place where the setting is now, in the Model panel's own words.</summary>
    [Theory, MemberData(nameof(Languages))]
    public void PowderCalibration_PointsToTheModelPanel(string file)
    {
        var english = Strings.English();
        Func<string, string> text = k => english[k];
        if (file != "en")
        {
            var have = LocaleFile.Load(Path.Combine(Samples.Root, "src", "Grt.App", "Translations", file)).Texts();
            text = k => have[GmpTexts.Id(k)];
        }
        Assert.Contains($"{text("Model_Panel")} ▸ {text("Model_HeatLoss")}", text("Calibration_Bnp1HeatLoss"));
        Assert.Contains($"{text("Model_Panel")} ▸ {text("Chart_Bnp1Covolume")}", text("Calibration_Bnp1CovolumeOff"));
    }
}
