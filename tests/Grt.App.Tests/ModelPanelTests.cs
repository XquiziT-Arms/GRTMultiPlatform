// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The toolbar's Model button opens a Model panel instead of a menu:
/// a card with the two interior-ballistics models and Kolbe's options (heat loss, covolume, compare) as segment buttons,
/// Kolbe's options greyed out while Gordon's model runs, and a footnote. Every segment runs the existing setting.</summary>
[Collection("IconSet")]
public sealed class ModelPanelTests : IDisposable
{
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); }

    Workspace Ws() { var w = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20)); _own.Add(w); return w; }

    (MainWindowViewModel Vm, MainWindow W, Button Button, ModelPanel Panel) Window(Workspace ws, double height = 900)
    {
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        _own.Add(vm);
        var w = new MainWindow(vm, host: null) { Width = 1600, Height = height };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var button = w.Part<Button>("ModelButton");
        button.IsVisible = true;   // shown for a tester (Bnp1Startup.ToolbarShown)
        Dispatcher.UIThread.RunJobs();
        return (vm, w, button, Assert.IsType<ModelPanel>(Assert.IsType<Flyout>(button.Flyout).Content));
    }

    static void Open(Button button)
    {
        button.Flyout!.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>A mouse click on the segment, in the card's own top level.</summary>
    static void Click(SegmentButton b)
    {
        var top = TopLevel.GetTopLevel(b)!;
        var at = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), top)!.Value;
        top.MouseDown(at, MouseButton.Left);
        top.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    static string Label(SegmentButton b) => ((TextBlock)b.Content!).Text!;

    static KeyModifiers Ctrl => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    [Fact]
    public void Texts_AsTheDesign_AndSayGordonsReloadingTool()
    {
        Assert.Equal("Model", Strings.Get("Model_Panel"));
        Assert.Equal("Interior ballistics model", Strings.Get("Model_Interior"));
        Assert.Equal("Gordon's model", Strings.Get("Model_Gordons"));   // As "Kolbe's model"
        Assert.Equal("The model Gordon's Reloading Tool runs.", Strings.Get("Model_NoteGordons"));
        Assert.Equal("GMP's other interior-ballistics model, from Geoffrey Kolbe.", Strings.Get("Model_NoteKolbe"));
        Assert.Equal("Heat loss", Strings.Get("Model_HeatLoss"));
        Assert.Equal("How much of the model's heat loss to the barrel is counted.", Strings.Get("Model_HeatLossNote"));
        Assert.Equal("The room the powder gas itself takes up. On is the model as written.", Strings.Get("Model_CovolumeNote"));
        Assert.Equal("Draws the same load in the model of Gordon's Reloading Tool as a dotted curve, beside Kolbe's.", Strings.Get("Model_CompareNote"));
        Assert.Equal("Either way this is a simulation, not load data.", Strings.Get("Model_Footnote"));
        var ours = Strings.English().Keys.Where(k => k.StartsWith("Model_", StringComparison.Ordinal)).ToList();
        Assert.All(ours, k => Assert.DoesNotContain("GRT", Strings.Get(k)));
        Assert.All(ours, k => Assert.DoesNotContain("Classic", Strings.Get(k), StringComparison.OrdinalIgnoreCase));
    }

    [AvaloniaFact]
    public void Card_TopToBottom_AsTheDesign()
    {
        var (vm, w, button, panel) = Window(Ws());
        try
        {
            Open(button);
            Assert.Equal("Model", AutomationProperties.GetName(panel));
            Assert.Equal(Strings.Get("Model_ButtonGordons"), button.Content);   // label and tip stay
            Assert.Equal(Strings.Get("Model_TipGordons"), ToolTip.GetTip(button));
            Assert.Equal(ModelPanel.CardWidth, panel.Scroller.Content is Control c ? c.Width : 0);

            Assert.Equal(["Gordon's model", "Kolbe's model"], panel.SegmentsOf("ModelRow").Select(Label));
            Assert.Equal(["100%", "75%", "50%", "25%", "0%"], panel.SegmentsOf("HeatLossRow").Select(Label));
            Assert.Equal(["On", "Off"], panel.SegmentsOf("CovolumeRow").Select(Label));
            Assert.Equal(["On", "Off"], panel.SegmentsOf("CompareRow").Select(Label));
            var texts = panel.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            Assert.Contains("INTERIOR BALLISTICS MODEL", texts);
            Assert.DoesNotContain("Kolbe's model options", texts);   // only under Kolbe's model
            Assert.DoesNotContain("HEAT LOSS", texts);
            Assert.DoesNotContain("COVOLUME", texts);
            Assert.DoesNotContain("COMPARE WITH GORDON'S RELOADING TOOL", texts);
            Assert.Contains("The model Gordon's Reloading Tool runs.", texts);
            Assert.DoesNotContain("GMP's other interior-ballistics model, from Geoffrey Kolbe.", texts);
            Assert.Equal("Either way this is a simulation, not load data.", texts[^1]);
            Assert.Single(panel.GetLogicalDescendants().OfType<PathIcon>());   // the footnote's shield

            Assert.True(panel.SegmentsOf("ModelRow")[0].IsChecked);
            Assert.False(panel.SegmentsOf("ModelRow")[1].IsChecked);
            Assert.True(panel.SegmentsOf("HeatLossRow")[0].IsChecked);   // defaults: 100 %, covolume on, compare off
            Assert.True(panel.SegmentsOf("CovolumeRow")[0].IsChecked);
            Assert.True(panel.SegmentsOf("CompareRow")[1].IsChecked);

            vm.Bnp1Model = true;
            Dispatcher.UIThread.RunJobs();
            texts = panel.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            Assert.Contains("GMP's other interior-ballistics model, from Geoffrey Kolbe.", texts);
            Assert.DoesNotContain("The model Gordon's Reloading Tool runs.", texts);
            Assert.Contains("Kolbe's model options", texts);
            Assert.Contains("HEAT LOSS", texts);
            Assert.Contains("COVOLUME", texts);
            Assert.Contains("COMPARE WITH GORDON'S RELOADING TOOL", texts);
            Assert.Equal("Either way this is a simulation, not load data.", texts[^1]);
        }
        finally { w.Close(); }
    }

    [AvaloniaFact]
    public void Button_OpensAndClosesTheCard_ByMouseAndKeyboard()
    {
        var (_, w, button, panel) = Window(Ws());
        try
        {
            // mouse: a click on the button opens it, a click outside closes it
            var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), w)!.Value;
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.True(button.Flyout!.IsOpen);
            Assert.True(panel.IsEffectivelyVisible);
            var outside = new Point(w.Bounds.Width - 20, w.Bounds.Height - 20);
            w.MouseDown(outside, MouseButton.Left);
            w.MouseUp(outside, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.False(button.Flyout.IsOpen);

            // keyboard: Enter and Space open it with focus in the card; Esc closes it and gives focus back to the button
            foreach (var (key, physical, text) in new[] { (Key.Enter, PhysicalKey.Enter, "\r"), (Key.Space, PhysicalKey.Space, " ") })
            {
                button.Focus(NavigationMethod.Tab);
                w.KeyPress(key, RawInputModifiers.None, physical, text);
                w.KeyRelease(key, RawInputModifiers.None, physical, text);
                Dispatcher.UIThread.RunJobs();
                Assert.True(button.Flyout.IsOpen, $"{key} opens the card");
                var focused = TopLevel.GetTopLevel(panel)!.FocusManager!.GetFocusedElement();
                Assert.Same(panel.SegmentsOf("ModelRow")[0], focused);   // the running model's segment

                var esc = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = (Interactive)focused! };
                ((Interactive)focused!).RaiseEvent(esc);
                Dispatcher.UIThread.RunJobs();
                Assert.True(esc.Handled);
                Assert.False(button.Flyout.IsOpen, $"Esc closes the card opened by {key}");
                Assert.True(button.IsFocused);
            }
        }
        finally { w.Close(); }
    }

    [AvaloniaFact]
    public void Card_ScrollsInAShortWindow()
    {
        var (_, w, button, panel) = Window(Ws(), height: 300);
        try
        {
            Open(button);
            Assert.True(panel.Scroller.MaxHeight < 300, $"max height {panel.Scroller.MaxHeight}");
            Assert.True(panel.Scroller.Extent.Height > panel.Scroller.Viewport.Height, "the card scrolls");
        }
        finally { w.Close(); }
    }

    [AvaloniaFact]
    public void EachSegment_ChangesItsSetting_AndRecalculates()
    {
        var ws = Ws();
        var (vm, w, button, panel) = Window(ws);
        vm.ModelPerTab = false;   // All load tabs: the workspace's settings
        try
        {
            Open(button);
            var model = panel.SegmentsOf("ModelRow");
            var settings = ws.Settings;
            Click(model[1]);
            Assert.True(vm.Bnp1Model);
            Assert.Equal(InteriorModel.Bnp1, ws.Settings.Model);
            Assert.NotSame(settings, ws.Settings);   // new engine settings: every open load recomputes
            Assert.True(model[1].IsChecked);
            Assert.False(model[0].IsChecked);
            Assert.Equal(Strings.Get("Model_ButtonKolbe"), button.Content);
            Click(model[1]);   // the segment that is on stays on
            Assert.True(vm.Bnp1Model);
            Assert.True(model[1].IsChecked);

            double[] steps = [1, 0.75, 0.5, 0.25, 0];
            var heat = panel.SegmentsOf("HeatLossRow");
            for (var i = heat.Count - 1; i >= 0; i--)
            {
                settings = ws.Settings;
                Click(heat[i]);
                Assert.Equal(steps[i], vm.Bnp1HeatLoss);
                Assert.Equal(steps[i], ws.Settings.Bnp1HeatLoss);
                Assert.NotSame(settings, ws.Settings);
                Assert.Equal(i, heat.ToList().FindIndex(b => b.IsChecked == true));
                Assert.Single(heat, b => b.IsChecked == true);
            }

            var covolume = panel.SegmentsOf("CovolumeRow");
            settings = ws.Settings;
            Click(covolume[1]);
            Assert.False(vm.Bnp1Covolume);
            Assert.False(ws.Settings.Bnp1Covolume);
            Assert.NotSame(settings, ws.Settings);
            Assert.True(covolume[1].IsChecked);
            Assert.False(covolume[0].IsChecked);
            Click(covolume[1]);
            Assert.False(vm.Bnp1Covolume);   // Off again keeps it off (not a toggle)
            Click(covolume[0]);
            Assert.True(ws.Settings.Bnp1Covolume);
            Assert.True(covolume[0].IsChecked);

            var compare = panel.SegmentsOf("CompareRow");
            settings = ws.Settings;
            Click(compare[0]);
            Assert.True(vm.CompareGrt);
            Assert.True(ws.Settings.CompareGrt);
            Assert.NotSame(settings, ws.Settings);
            Assert.True(compare[0].IsChecked);
            Click(compare[1]);
            Assert.False(ws.Settings.CompareGrt);

            settings = ws.Settings;
            Click(model[0]);
            Assert.False(vm.Bnp1Model);
            Assert.Equal(InteriorModel.Grt, ws.Settings.Model);
            Assert.NotSame(settings, ws.Settings);
            Assert.True(model[0].IsChecked);
            Assert.True(button.Flyout!.IsOpen);   // the card stays open while the user picks
        }
        finally { w.Close(); }
    }

    [AvaloniaFact]
    public void KolbesOptions_AreShown_OnlyUnderKolbesModel()
    {
        var ws = Ws();
        var (vm, w, button, panel) = Window(ws);
        try
        {
            Open(button);
            var options = panel.SegmentsOf("HeatLossRow").Concat(panel.SegmentsOf("CovolumeRow")).Concat(panel.SegmentsOf("CompareRow")).ToList();
            Assert.False(panel.KolbeOptions.IsVisible);   // hidden, not greyed out
            Assert.All(options, b => Assert.False(b.IsEffectivelyVisible));
            Assert.All(panel.SegmentsOf("ModelRow"), b => Assert.True(b.IsEffectivelyVisible));
            var shortCard = panel.Bounds.Height;
            // even run by hand, the options do nothing outside Kolbe's model (as Ctrl+Shift+B and Ctrl+Shift+V)
            vm.UseCompareGrtCommand.Execute("1");
            vm.UseBnp1CovolumeCommand.Execute("0");
            Assert.False(vm.CompareGrt);
            Assert.True(vm.Bnp1Covolume);

            vm.Bnp1Model = true;
            Dispatcher.UIThread.RunJobs();
            Assert.All(options, b => Assert.True(b.IsEffectivelyVisible && b.IsEffectivelyEnabled));
            Assert.True(panel.Bounds.Height > shortCard + 100, $"{shortCard} px under Gordon's, {panel.Bounds.Height} px under Kolbe's");

            vm.Bnp1Model = false;   // and gone again, the card as short as before
            Dispatcher.UIThread.RunJobs();
            Assert.All(options, b => Assert.False(b.IsEffectivelyVisible));
            Assert.Equal(shortCard, panel.Bounds.Height, 1);
            Assert.True(button.Flyout!.IsOpen);
        }
        finally { w.Close(); }
    }

    /// <summary>The option with the focus goes when Ctrl+B picks Gordon's: the focus stays in the card.</summary>
    [AvaloniaFact]
    public void FocusMovesToGordonsSegment_WhenItsOptionIsHidden()
    {
        var (vm, w, button, panel) = Window(Ws());
        try
        {
            vm.Bnp1Model = true;
            Open(button);
            var heat = panel.SegmentsOf("HeatLossRow")[2];
            heat.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Assert.True(heat.IsFocused);
            vm.Bnp1Model = false;
            Dispatcher.UIThread.RunJobs();
            Assert.True(button.Flyout!.IsOpen);
            Assert.Same(panel.SegmentsOf("ModelRow")[0], TopLevel.GetTopLevel(panel)!.FocusManager!.GetFocusedElement());
        }
        finally { w.Close(); }
    }

    [AvaloniaFact]
    public void Card_FollowsCtrlB_AndCtrlH_WhileOpen()
    {
        var ws = Ws();
        var (vm, w, button, panel) = Window(ws);
        try
        {
            Open(button);
            var model = panel.SegmentsOf("ModelRow");
            var heat = panel.SegmentsOf("HeatLossRow");
            var inCard = model[0];
            void Press(Key key, KeyModifiers mods)   // pressed while focus is in the card
            {
                var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = mods, Source = inCard };
                inCard.RaiseEvent(e);
                Dispatcher.UIThread.RunJobs();
                Assert.True(e.Handled);
            }

            Press(Key.B, Ctrl);
            Assert.True(vm.Bnp1Model);
            Assert.True(model[1].IsChecked);
            Assert.False(model[0].IsChecked);
            Assert.True(panel.KolbeOptions.IsVisible);
            Assert.True(button.Flyout!.IsOpen);   // the heat loss choices are in the card: it stays open

            var heatKey = OperatingSystem.IsMacOS() ? (Key.H, KeyModifiers.Meta | KeyModifiers.Shift) : (Key.H, KeyModifiers.Control);
            Press(heatKey.Item1, heatKey.Item2);
            Assert.Equal(0.75, vm.Bnp1HeatLoss);
            Assert.True(heat[1].IsChecked);
            Assert.False(heat[0].IsChecked);

            // the window's own keys (focus outside the card) are followed too
            var ctrlB = w.KeyBindings.Single(k => k.Gesture.Equals(new KeyGesture(Key.B, Ctrl)));
            ctrlB.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.Bnp1Model);
            Assert.True(model[0].IsChecked);
            Assert.False(panel.KolbeOptions.IsVisible);
            Assert.True(heat[1].IsChecked);   // the heat loss is kept for the next time
        }
        finally { w.Close(); }
    }

    /// <summary>The card's segments make the engine settings the menu and the keys made, so no result changes.</summary>
    [AvaloniaFact]
    public void NoResultChange_TheCardMakesTheSettingsTheKeysMade()
    {
        Settings ViaKeys()
        {
            var ws = Ws();
            var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
            _own.Add(vm);
            vm.ModelPerTab = false;   // All load tabs: the workspace's settings
            vm.ToggleBnp1ModelCommand.Execute(null);
            vm.NextBnp1HeatLossCommand.Execute(null);
            vm.NextBnp1HeatLossCommand.Execute(null);
            vm.ToggleBnp1CovolumeCommand.Execute(null);
            vm.ToggleCompareGrtCommand.Execute(null);
            return ws.Settings;
        }
        var keys = ViaKeys();

        var cardWs = Ws();
        var (_, w, button, panel) = Window(cardWs);
        try
        {
            Open(button);
            Click(panel.SegmentsOf("ScopeRow")[0]);   // All load tabs: the workspace's settings
            Click(panel.SegmentsOf("ModelRow")[1]);
            Click(panel.SegmentsOf("HeatLossRow")[2]);
            Click(panel.SegmentsOf("CovolumeRow")[1]);
            Click(panel.SegmentsOf("CompareRow")[0]);
            var card = cardWs.Settings;
            Assert.Equal((keys.Model, keys.Bnp1HeatLoss, keys.Bnp1Covolume, keys.CompareGrt),
                (card.Model, card.Bnp1HeatLoss, card.Bnp1Covolume, card.CompareGrt));
            Assert.Equal((InteriorModel.Bnp1, 0.5, false, true), (card.Model, card.Bnp1HeatLoss, card.Bnp1Covolume, card.CompareGrt));

            Click(panel.SegmentsOf("ModelRow")[0]);
            Assert.Equal(InteriorModel.Grt, cardWs.Settings.Model);
        }
        finally { w.Close(); }
    }

    static readonly string Dir = Path.Combine(Samples.Root, "src", "Grt.App", "Translations");

    public static TheoryData<string> Languages()
    {
        var d = new TheoryData<string> { "en" };
        foreach (var f in Directory.GetFiles(Dir, "gmp.*.locale").Order(StringComparer.Ordinal)) d.Add(Path.GetFileName(f));
        return d;
    }

    /// <summary>The card in every language: each text wraps inside the card, and no word (a segment's label, a heading)
    /// is wider than the room it has, so nothing is cut off.</summary>
    [AvaloniaTheory, MemberData(nameof(Languages))]
    public void EveryLanguage_FitsTheCard(string file)
    {
        var english = Strings.English();
        Func<string, string> text = k => english[k];
        if (file != "en")
        {
            var have = LocaleFile.Load(Path.Combine(Dir, file)).Texts();
            var target = english.Keys.Where(k => have.ContainsKey(GmpTexts.Id(k))).ToDictionary(k => k, k => have[GmpTexts.Id(k)], StringComparer.Ordinal);
            var tr = GuiTranslation.Build(english, target);
            text = k => tr.Translate(k, english[k]);
            Assert.NotEqual(english["Model_HeatLossNote"], text("Model_HeatLossNote"));   // translated
        }
        var panel = new ModelPanel(text);
        var host = new Window { Content = panel, Width = 600, Height = 1400 };
        host.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            host.UpdateLayout();
            var card = (Control)panel.Scroller.Content!;
            Assert.Equal(ModelPanel.CardWidth, card.Bounds.Width, 1);
            foreach (var t in panel.GetVisualDescendants().OfType<TextBlock>().Where(t => !string.IsNullOrEmpty(t.Text)))
            {
                var box = t.TranslatePoint(new Point(t.Bounds.Width, 0), card)!.Value;
                Assert.True(box.X <= ModelPanel.CardWidth + 0.5, $"{file}: \"{t.Text}\" ends at {box.X}");
                foreach (var word in t.Text!.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(s => !s.Any(c => c >= 0x2E80)))
                {
                    var probe = new TextBlock { Text = word, FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight, LetterSpacing = t.LetterSpacing };
                    probe.Measure(Size.Infinity);
                    Assert.True(probe.DesiredSize.Width <= t.Bounds.Width + 0.5, $"{file}: \"{word}\" needs {probe.DesiredSize.Width}, has {t.Bounds.Width}");
                }
            }
        }
        finally { host.Close(); }
    }
}
