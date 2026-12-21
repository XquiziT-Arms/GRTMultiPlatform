// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>GRT's SpCalcWin: the window, live recalculation, the session.</summary>
public class BlackPowderWindowTests
{
    static readonly BlackPowderState Screenshot = new("Cartridge", "Goex FFg", "RoundNose", 32, 493, 65);

    sealed class Fx : IDisposable
    {
        public readonly BlackPowderViewModel Vm;
        public readonly BlackPowderWindow W;

        public Fx(BlackPowderState? state = null)
        {
            Vm = new BlackPowderViewModel(state);
            W = new BlackPowderWindow { DataContext = Vm };
            W.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T Get<T>(string name) where T : Control => W.FindControl<T>(name)!;

        public string Result => Get<TextBlock>("Result").Text ?? "";

        public void Type(string box, string text)
        {
            var tb = Get<TextBox>(box);
            tb.Focus();
            tb.SelectAll();
            W.KeyTextInput(text);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>Waits for the pending Kolbe run (it runs off the UI thread after a short pause).</summary>
        public void WaitKolbe()
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (!Vm.KolbeTask.IsCompleted && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
            Assert.True(Vm.KolbeTask.IsCompleted);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            if (W.IsVisible) W.Close();
        }
    }

    /// <summary>With GRT_CAPTURE_DIR set, writes the window as a PNG (cartridge, round nose).</summary>
    [AvaloniaFact]
    public void Capture_BlackPowderWindow_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        using var fx = new Fx(Screenshot);
        fx.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-blackpowder.png"), PngBitmapEncoderOptions.Default);
    }

    [AvaloniaFact]
    public void Opens_GrtsCaptionsAndItems_AndTheResult()
    {
        using var fx = new Fx(Screenshot);
        Assert.Equal("Black Powder Calculator", fx.W.Title);
        Assert.False(fx.W.CanResize);
        Assert.Equal(["Muzzle loader", "Black Powder Cartridge"], fx.Get<ComboBox>("FormulaBox").Items.Cast<string>());
        Assert.Equal("Black Powder Cartridge", fx.Get<ComboBox>("FormulaBox").SelectedItem);
        Assert.Equal("Goex FFg", fx.Get<ComboBox>("PowderBox").SelectedItem);
        Assert.Equal(3, fx.Get<ComboBox>("PowderBox").ItemCount);
        Assert.Equal(["Round ball", "Round nose", "Minié ball"], fx.Get<ComboBox>("BulletTypeBox").Items.Cast<string>());
        Assert.Equal("Round nose", fx.Get<ComboBox>("BulletTypeBox").SelectedItem);
        Assert.Equal(("32", "493", "65"), (fx.Get<TextBox>("BarrelBox").Text, fx.Get<TextBox>("BulletBox").Text, fx.Get<TextBox>("ChargeBox").Text));
        Assert.Equal("380 m/s (1248 ft/s)", fx.Result);
        Assert.Equal("doku:bpcalculator", Help.Topic(fx.W));
        var texts = fx.W.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        foreach (var caption in new[] { "Formula", "Powder type", "Barrel length", "Bullet weight", "Bullet type", "Powder charge", "in", "gr", "Result" })
            Assert.Contains(caption, texts);
        Assert.Contains(texts, t => t?.StartsWith("Estimates how fast a bullet leaves the muzzle for black powder guns") == true);
    }

    [AvaloniaFact]
    public void TypingAndPicking_UpdatesTheVelocity()
    {
        using var fx = new Fx(Screenshot);
        fx.Type("ChargeBox", "70");
        Assert.Equal("393 m/s (1290 ft/s)", fx.Result);
        fx.Get<ComboBox>("BulletTypeBox").SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(BlackPowderBullet.RoundBall, fx.Vm.State.BulletValue);
        fx.Get<ComboBox>("FormulaBox").SelectedIndex = 0;
        fx.Get<ComboBox>("PowderBox").SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        var (mps, fps) = BlackPowderCalculator.Rounded(
            BlackPowderCalculator.Velocity(BlackPowderFormula.MuzzleLoader, 1463, 32, 493, BlackPowderBullet.RoundBall, 70)!.Value);
        Assert.Equal($"{mps} m/s ({fps} ft/s)", fx.Result);
        fx.Type("BarrelBox", "0");
        Assert.Equal("", fx.Result);
        Assert.Contains("invalid", fx.Get<TextBox>("BarrelBox").Classes);
    }

    /// <summary>Ours: a bore diameter shows Kolbe's model under GRT's result; no bore, no line.</summary>
    [AvaloniaFact]
    public void BoreDiameter_ShowsKolbesModel()
    {
        using var fx = new Fx(Screenshot);
        var line = fx.Get<TextBlock>("KolbeResult");
        Assert.False(line.IsVisible);
        Assert.Contains("Bore diameter", fx.W.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
        fx.Type("BoreBox", "0.45");
        fx.WaitKolbe();
        Assert.True(line.IsVisible);
        Assert.StartsWith("Kolbe model: ", line.Text);
        Assert.Equal(fx.Vm.KolbeText, line.Text);
        Assert.Equal("380 m/s (1248 ft/s)", fx.Result);
        fx.Type("BoreBox", "x");
        Assert.False(line.IsVisible);
        Assert.Contains("invalid", fx.Get<TextBox>("BoreBox").Classes);
    }

    /// <summary>Without a bore the Kolbe model was hidden with nothing saying how to run it; a hint in
    /// the Result box says so until a bore is filled in.</summary>
    [AvaloniaFact]
    public void NoBore_HintSaysHowToRunKolbesModel()
    {
        using var fx = new Fx(Screenshot);
        var hint = fx.Get<TextBlock>("KolbeHint");
        Assert.True(hint.IsVisible);
        Assert.Equal("Kolbe model: fill in the bore diameter to run it", hint.Text);
        fx.Type("BoreBox", "0.45");
        fx.WaitKolbe();
        Assert.False(hint.IsVisible);
        Assert.True(fx.Get<TextBlock>("KolbeResult").IsVisible);
        fx.Type("BoreBox", "x");
        Assert.True(hint.IsVisible);
        fx.Vm.BoreDiameterText = "";
        Dispatcher.UIThread.RunJobs();
        Assert.True(hint.IsVisible);
    }

    /// <summary>The inputs go to the session file and come back in a new window.</summary>
    [AvaloniaFact]
    public void Settings_RoundTripThroughTheSession()
    {
        var file = Path.Combine(Path.GetTempPath(), $"grt-bpwin-{Guid.NewGuid():N}.json");
        try
        {
            BlackPowderState saved;
            using (var fx = new Fx())
            {
                Assert.Equal("", fx.Result);
                fx.Get<ComboBox>("FormulaBox").SelectedIndex = 1;
                fx.Get<ComboBox>("PowderBox").SelectedIndex = 2;
                fx.Get<ComboBox>("BulletTypeBox").SelectedIndex = 2;
                fx.Type("BarrelBox", "30,5");
                fx.Type("BulletBox", "405");
                fx.Type("ChargeBox", "70");
                fx.Type("BoreBox", "0.54");
                saved = fx.Vm.State;
            }
            Assert.Equal(new BlackPowderState("Cartridge", "Goex FFFg", "Minie", 30.5, 405, 70, 0.54), saved);
            LastOpen.Write(file, new LastOpen([], 0, BlackPowder: saved));

            using var again = new Fx(LastOpen.Read(file).BlackPowder);
            Assert.Equal(("Black Powder Cartridge", "Goex FFFg", "Minié ball"), ((string?)again.Get<ComboBox>("FormulaBox").SelectedItem,
                (string?)again.Get<ComboBox>("PowderBox").SelectedItem, (string?)again.Get<ComboBox>("BulletTypeBox").SelectedItem));
            Assert.Equal(("30.5", "405", "70"), (again.Get<TextBox>("BarrelBox").Text, again.Get<TextBox>("BulletBox").Text, again.Get<TextBox>("ChargeBox").Text));
            Assert.Equal("0.54", again.Get<TextBox>("BoreBox").Text);
            var (mps, fps) = BlackPowderCalculator.Rounded(
                BlackPowderCalculator.Velocity(BlackPowderFormula.Cartridge, 1742, 30.5, 405, BlackPowderBullet.Minie, 70)!.Value);
            Assert.Equal($"{mps} m/s ({fps} ft/s)", again.Result);
        }
        finally { File.Delete(file); }
    }

    [AvaloniaFact]
    public void Close_ClosesTheWindow()
    {
        using var fx = new Fx();
        fx.Get<Button>("CloseButton").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.False(fx.W.IsVisible);
    }

    /// <summary>Modeless, owned by the main window, one at a time: a second open brings it back.</summary>
    [AvaloniaFact]
    public void Dialogs_OneOwnedWindow_ASecondOpenBringsItBack()
    {
        var main = new Window();
        main.Show();
        var dialogs = new Grt.App.Services.Dialogs(() => main);
        var vm = new BlackPowderViewModel(null);
        dialogs.ShowBlackPowder(vm);
        Dispatcher.UIThread.RunJobs();
        var w = Assert.Single(main.OwnedWindows.OfType<BlackPowderWindow>());
        Assert.Same(vm, w.DataContext);
        Assert.True(main.IsEnabled);

        w.WindowState = WindowState.Minimized;
        dialogs.ShowBlackPowder(vm);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(w, Assert.Single(main.OwnedWindows.OfType<BlackPowderWindow>()));
        Assert.Equal(WindowState.Normal, w.WindowState);

        w.Close();
        dialogs.ShowBlackPowder(vm);
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame(w, Assert.Single(main.OwnedWindows.OfType<BlackPowderWindow>()));
        main.Close();
    }

    /// <summary>BNP1: Kolbe's model in its own window with pressure-time, pressure-travel and velocity-travel graphs.
    /// The button needs the Kolbe line; one window, following the inputs.</summary>
    [AvaloniaFact]
    public void Graphs_OpenOnce_AndFollowTheInputs()
    {
        using var fx = new Fx(Screenshot);
        var button = fx.Get<Button>("GraphsButton");
        Assert.False(button.IsEnabled);
        fx.Type("BoreBox", "0.45");
        fx.WaitKolbe();
        Assert.True(button.IsEnabled);

        void Click() { button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs(); }
        Click();
        var g = Assert.Single(fx.W.OwnedWindows.OfType<BlackPowderGraphsWindow>());
        Assert.Equal(fx.Vm.KolbeText, g.FindControl<TextBlock>("KolbeResult")!.Text);
        Assert.Equal(fx.Vm.KolbeTrace!.Count, g.Graphs!.TimeMs.Length);
        double first = g.Graphs.Velocity[^1];
        Click();
        Assert.Same(g, Assert.Single(fx.W.OwnedWindows.OfType<BlackPowderGraphsWindow>()));

        fx.Type("ChargeBox", "70");
        fx.WaitKolbe();
        Assert.True(g.Graphs!.Velocity[^1] > first);
        fx.Vm.BoreDiameterText = "";
        Dispatcher.UIThread.RunJobs();
        Assert.Null(g.Graphs);
        g.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(fx.W.OwnedWindows.OfType<BlackPowderGraphsWindow>());
    }
}
