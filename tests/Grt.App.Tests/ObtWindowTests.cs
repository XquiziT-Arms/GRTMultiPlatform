// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Optimal Barrel Time's window on sample load 006: both pages, driven through the controls.</summary>
public class ObtWindowTests
{
    static readonly Settings S = new();

    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(S, TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly string Before;
        public readonly ObtViewModel Vm;
        public readonly ObtWindow W;

        public Fx()
        {
            Doc = Ws.Open(Samples.Load(Samples.Ladder));
            Ws.SetUnits(UnitSet.Metric);
            Before = Doc.Snapshot().ToString();
            Vm = new ObtViewModel(Doc, Ws.Units, S, null, new ObtPrefs(), new FakeDialogs());
            W = new ObtWindow { DataContext = Vm };
            W.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T Get<T>(string name) where T : Control => W.FindControl<T>(name)!;

        public void Type(string box, string text)
        {
            var tb = Get<TextBox>(box);
            tb.Focus();
            tb.SelectAll();
            W.KeyTextInput(text);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>Clicks a button and waits for its (engine) command to finish.</summary>
        public void Click(string button, Func<bool> done)
        {
            var b = Get<Button>(button);
            Assert.True(b.IsEffectivelyEnabled);
            b.Command!.Execute(null);
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (!done() && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
            Assert.True(done());
        }

        /// <summary>Page 1 filled with a velocity the engine gives with 2 % more powder, then Compute.</summary>
        public void Compute()
        {
            double v = ObtTool.Run(ObtTool.WithPowder(Doc.Snapshot(), 0.02), S).MuzzleVelocity;
            Type("VelocityBox", v.ToString("0.0", CultureInfo.InvariantCulture));
            Type("ChronoBox", "0");
            Click("ComputeButton", () => Vm.IsResults);
        }

        public void Dispose()
        {
            if (W.IsVisible) W.Close();
            Ws.Dispose();
        }
    }

    /// <summary>With GRT_CAPTURE_DIR set, writes both pages as PNGs (against GRT's obt_window_step1/2.png).</summary>
    [AvaloniaFact]
    public void Capture_ObtWindow_BothPages_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        using var fx = new Fx();
        fx.Type("ChronoBox", "4.5");
        fx.Type("VelocityBox", "860");
        fx.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-obt-page1.png"), PngBitmapEncoderOptions.Default);
        fx.Compute();
        fx.Click("ComputeChargeButton", () => fx.Vm.ChargeText != "-");
        fx.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-obt-page2.png"), PngBitmapEncoderOptions.Default);
    }

    [SampleAvaloniaFact]
    public void Opens_OnPage1_TitleFileAndHelp()
    {
        using var fx = new Fx();
        Assert.Equal("Optimal Barrel Time (OBT)", fx.W.Title);
        Assert.True(fx.Get<StackPanel>("InputsPage").IsVisible);
        Assert.False(fx.Get<StackPanel>("ResultsPage").IsVisible);
        Assert.False(fx.Get<Button>("BackButton").IsVisible);
        Assert.Equal("0.68", fx.Get<TextBox>("BcBox").Text);
        Assert.False(fx.Get<Button>("ComputeButton").IsEffectivelyEnabled);   // no velocity yet
        Assert.Contains("invalid", fx.Get<TextBox>("VelocityBox").Classes);
        Assert.Equal("doku:obtconcept", Help.Topic(fx.W));
        Assert.True(fx.Get<TextBox>("VelocityBox").IsFocused);   // type the reading at once; Tab: distance, BC, Compute
    }

    /// <summary>The keyboard path to page 2 (the controller drives the GUI this way): Tab, Tab, Tab, Tab, Space
    /// (the G7 BC box after the G1 one).</summary>
    [SampleAvaloniaFact]
    public void Keyboard_TabOrder_VelocityChronoBcCompute()
    {
        using var fx = new Fx();
        fx.W.KeyTextInput("860");
        foreach (var (next, text) in new[] { ("ChronoBox", "4.5"), ("BcBox", "0.5"), ("G7Box", "0.3") })
        {
            fx.W.KeyPress(Avalonia.Input.Key.Tab, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Tab, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(fx.Get<TextBox>(next).IsFocused, next);
            fx.Get<TextBox>(next).SelectAll();   // a Tab into a box does not select it in headless
            fx.W.KeyTextInput(text);
        }
        fx.W.KeyPress(Avalonia.Input.Key.Tab, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Tab, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(fx.Get<Button>("ComputeButton").IsFocused);
        Assert.Equal(("860", "4.5", "0.5"), (fx.Vm.VelocityText, fx.Vm.ChronoText, fx.Vm.BcText));
    }

    [SampleAvaloniaFact]
    public void TypingTheReading_UpdatesTheMuzzleVelocityLive()
    {
        using var fx = new Fx();
        fx.Type("VelocityBox", "800");
        fx.Type("ChronoBox", "0");
        Assert.Equal("800.0", fx.Get<TextBlock>("MuzzleVelocityText").Text);
        Assert.DoesNotContain("invalid", fx.Get<TextBox>("VelocityBox").Classes);
        fx.Type("ChronoBox", "10");
        Assert.Equal(fx.Vm.MuzzleVelocityText, fx.Get<TextBlock>("MuzzleVelocityText").Text);
        Assert.NotEqual("800.0", fx.Get<TextBlock>("MuzzleVelocityText").Text);
        Assert.True(fx.Get<Button>("ComputeButton").IsEffectivelyEnabled);
    }

    [SampleAvaloniaFact]
    public void Compute_FillsTheNodes_TheAdjustmentShowsACharge_TheLoadIsUnchanged()
    {
        using var fx = new Fx();
        fx.Compute();
        Assert.False(fx.Get<StackPanel>("InputsPage").IsVisible);
        Assert.True(fx.Get<StackPanel>("ResultsPage").IsVisible);
        var nodes = fx.Get<ComboBox>("NodesBox");
        Assert.InRange(nodes.ItemCount, 6, 11);   // 5 each side of the nearest, from node 1
        Assert.Same(fx.Vm.SelectedNode, nodes.SelectedItem);
        Assert.Equal("-", fx.Get<TextBlock>("ChargeText").Text);

        fx.Click("ComputeChargeButton", () => fx.Vm.ChargeText != "-");
        Assert.EndsWith(" g", fx.Get<TextBlock>("ChargeText").Text);
        Assert.Equal(fx.Before, fx.Doc.Snapshot().ToString());

        fx.Get<CheckBox>("HalfNodesBox").IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.InRange(nodes.ItemCount, 6, 11);
        Assert.DoesNotContain(fx.Vm.Nodes, n => n.Node.IsHalf);

        fx.Get<Button>("BackButton").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(fx.Get<StackPanel>("InputsPage").IsVisible);
    }

    /// <summary>Modeless, owned by the main window; a second open brings the same window back without a new view model.</summary>
    [SampleAvaloniaFact]
    public void Dialogs_OneOwnedWindow_ASecondOpenBringsItBack()
    {
        using var ws = new Workspace(S, TimeSpan.FromMilliseconds(20));
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        var main = new Window();
        main.Show();
        var dialogs = new Grt.App.Services.Dialogs(() => main);
        int made = 0;
        ObtViewModel Make() { made++; return new ObtViewModel(doc, ws.Units, S, null, new ObtPrefs(), new FakeDialogs()); }
        dialogs.ShowObt(Make);
        Dispatcher.UIThread.RunJobs();
        var w = Assert.Single(main.OwnedWindows.OfType<ObtWindow>());
        Assert.True(main.IsEnabled);   // not modal

        w.WindowState = WindowState.Minimized;
        dialogs.ShowObt(Make);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(w, Assert.Single(main.OwnedWindows.OfType<ObtWindow>()));
        Assert.Equal(WindowState.Normal, w.WindowState);
        Assert.Equal(1, made);

        w.Close();
        dialogs.ShowObt(Make);
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame(w, Assert.Single(main.OwnedWindows.OfType<ObtWindow>()));
        Assert.Equal(2, made);
        main.Close();
    }

    /// <summary>Reopening for another load must show that load, not the old window's snapshot.</summary>
    [SampleAvaloniaFact]
    public void Dialogs_ReopenForAnotherLoad_OpensFreshWindow()
    {
        using var ws = new Workspace(S, TimeSpan.FromMilliseconds(20));
        var a = ws.Open(Samples.Load(Samples.Ladder));
        var b = new object();
        var main = new Window();
        main.Show();
        var dialogs = new Grt.App.Services.Dialogs(() => main);
        int made = 0;
        ObtViewModel Make() { made++; return new ObtViewModel(a, ws.Units, S, null, new ObtPrefs(), new FakeDialogs()); }
        dialogs.ShowObt(Make, a);
        Dispatcher.UIThread.RunJobs();
        var w = Assert.Single(main.OwnedWindows.OfType<ObtWindow>());
        dialogs.ShowObt(Make, a);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, made);
        dialogs.ShowObt(Make, b);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, made);
        Assert.NotSame(w, Assert.Single(main.OwnedWindows.OfType<ObtWindow>()));
        main.Close();
    }
}
