// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Model panel's segments read "Gor" and "Kol", the segment that is on
/// was dim text on a darker box (it read as disabled), and the segments floated apart. The card opens from a toolbar
/// button, so the toolbar's button looks reached into it: a toolbar button's width and height and its checked fill. The
/// card is measured here where it really opens, below a toolbar button.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class ModelPanelSegmentTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Colours = PresetColours.DefaultDark;

    static double Lum(Color c)
    {
        static double L(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }

    static double Contrast(Color a, Color b)
    {
        var (x, y) = (Lum(a), Lum(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    static Color Over(Color top, Color below, double alpha)
    {
        byte M(byte t, byte b) => (byte)Math.Round(b + (t - b) * alpha);
        return Color.FromRgb(M(top.R, below.R), M(top.G, below.G), M(top.B, below.B));
    }

    static IBrush? BackgroundOf(Visual v) => v switch
    {
        Border b => b.Background,
        Panel p => p.Background,
        ContentPresenter c => c.Background,
        TemplatedControl t => t.Background,
        _ => null,
    };

    /// <summary>The colour drawn behind <paramref name="v"/>: its own background, else the first one below it.</summary>
    static Color BackOf(Visual v)
    {
        for (Visual? at = v; at != null; at = at.GetVisualParent())
            if (BackgroundOf(at) is ISolidColorBrush { Color.A: > 0 } s)
            {
                var a = s.Color.A / 255.0 * s.Opacity;
                return a >= 0.999 ? s.Color : Over(s.Color, at.GetVisualParent() is { } up ? BackOf(up) : Colors.Black, a);
            }
        return Colors.Black;
    }

    static ContentPresenter Presenter(SegmentButton b) =>
        b.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");

    static (Color Text, Color Back) Look(SegmentButton b)
    {
        var p = Presenter(b);
        return (Assert.IsAssignableFrom<ISolidColorBrush>(p.Foreground).Color, BackOf(p));
    }

    static (Window W, Button Button, ModelPanel Panel) InToolbar(Func<string, string>? text = null)
    {
        var panel = new ModelPanel(text) { Name = "ModelPanel" };
        var button = new Button { Classes = { "label" }, Content = "Model", Flyout = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedLeft } };
        var bar = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Classes = { "toolbar" } };
        bar.Children.Add(button);
        var w = new Window { Content = new DockPanel { Children = { bar } }, Width = 1200, Height = 1400 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        button.Flyout.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        return (w, button, panel);
    }

    /// <summary>Each row is one joined group filling the card's width: equal segments, each touching the next; and every
    /// segment shows its whole label: no word wider than the segment's room, and the text as tall as it needs.</summary>
    static void AssertJoinedAndWhole(ModelPanel panel, string what)
    {
        var card = (Control)panel.Scroller.Content!;
        foreach (var (row, count) in new[] { ("ModelRow", 2), ("ScopeRow", 2), ("HeatLossRow", 5), ("CovolumeRow", 2), ("CompareRow", 2) })
        {
            var segs = panel.SegmentsOf(row);
            Assert.Equal(count, segs.Count);
            var boxes = segs.Select(s => new Rect(s.TranslatePoint(default, card)!.Value, s.Bounds.Size)).ToList();
            Assert.Equal(0, boxes[0].X, 1);
            Assert.True(Math.Abs(boxes[^1].Right - ModelPanel.CardWidth) <= 1, $"{what} {row}: ends at {boxes[^1].Right}, the card is {ModelPanel.CardWidth}");
            for (var i = 1; i < count; i++)
            {
                Assert.True(Math.Abs(boxes[i].Width - boxes[0].Width) <= 1.5, $"{what} {row}: segment {i} is {boxes[i].Width} wide, the first {boxes[0].Width}");
                var gap = boxes[i].X - boxes[i - 1].Right;
                Assert.True(gap <= 0.5 && gap >= -1.5, $"{what} {row}: {gap} between segments {i - 1} and {i}");
            }
            foreach (var s in segs)
            {
                var label = Assert.IsType<TextBlock>(s.Content);
                var room = s.Bounds.Width - s.Padding.Left - s.Padding.Right - s.BorderThickness.Left - s.BorderThickness.Right;
                foreach (var word in label.Text!.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !w.Any(c => c >= 0x2E80)))
                {
                    var probe = new TextBlock { Text = word, FontFamily = label.FontFamily, FontSize = label.FontSize, FontWeight = label.FontWeight };
                    probe.Measure(Size.Infinity);
                    Assert.True(probe.DesiredSize.Width <= room + 0.5, $"{what} {row}: \"{word}\" needs {probe.DesiredSize.Width}, the segment has {room}");
                }
                var whole = new TextBlock { Text = label.Text, FontFamily = label.FontFamily, FontSize = label.FontSize, FontWeight = label.FontWeight, TextWrapping = TextWrapping.Wrap };
                whole.Measure(new Size(room, double.PositiveInfinity));
                Assert.True(whole.DesiredSize.Width <= room + 0.5, $"{what} {row}: \"{label.Text}\" needs {whole.DesiredSize.Width}, has {room}");
                Assert.True(label.Bounds.Height + 0.5 >= whole.DesiredSize.Height, $"{what} {row}: \"{label.Text}\" needs {whole.DesiredSize.Height} high, shows {label.Bounds.Height}");
                Assert.True(s.Bounds.Height + 0.5 >= whole.DesiredSize.Height + s.Padding.Top + s.Padding.Bottom, $"{what} {row}: \"{label.Text}\" cut at the bottom");
            }
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Segments_AreJoined_FillTheRow_AndShowTheirWholeLabel(bool light)
    {
        ViewLook.Current.Colours = light ? PresetColours.Default : PresetColours.DefaultDark;
        var (w, _, panel) = InToolbar();
        try
        {
            Assert.Equal(["Gordon's model", "Kolbe's model"], panel.SegmentsOf("ModelRow").Select(s => ((TextBlock)s.Content!).Text));
            AssertJoinedAndWhole(panel, light ? "light" : "dark");
        }
        finally { w.Close(); }
    }

    /// <summary>The segment that is on is the most visible: the accent filled, its text at least 4.5:1 on it and more than
    /// a segment that is off. Off: the text colour on the card. Kolbe's options show under Kolbe's model only.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectedSegment_IsTheMostVisible_UnderEitherModel(bool light)
    {
        ViewLook.Current.Colours = light ? PresetColours.Default : PresetColours.DefaultDark;
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Width = 1600, Height = 900 };
        w.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var button = w.Part<Button>("ModelButton");
            button.IsVisible = true;
            Dispatcher.UIThread.RunJobs();
            var panel = Assert.IsType<ModelPanel>(Assert.IsType<Flyout>(button.Flyout).Content);
            button.Flyout.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            var what = light ? "light" : "dark";

            var accent = ((ISolidColorBrush)w.FindResource("GrtSelectedBg")!).Color;
            var (onText, onBack) = Look(panel.SegmentsOf("ModelRow")[0]);    // Gordon's, on
            var (offText, offBack) = Look(panel.SegmentsOf("ModelRow")[1]);  // Kolbe's, off
            Assert.Equal(accent, onBack);
            var on = Contrast(onText, onBack);
            var off = Contrast(offText, offBack);
            Assert.True(on >= 4.5, $"{what}: the segment that is on is {on:F2}:1 ({onText} on {onBack})");
            Assert.True(off >= 4.5, $"{what}: the segment that is off is {off:F2}:1 ({offText} on {offBack})");
            Assert.Equal(((ISolidColorBrush)w.FindResource("GrtText")!).Color, offText);
            // the one that is on stands out from the card (3:1, as any control's shape should); one that is off is the card
            var cardBack = BackOf(panel);
            var onStands = Contrast(onBack, cardBack);
            var offStands = Contrast(offBack, cardBack);
            Assert.True(onStands >= 3, $"{what}: the segment that is on is {onStands:F2}:1 on the card {cardBack}");
            Assert.True(onStands > offStands, $"{what}: on {onStands:F2}:1 should stand out more than off {offStands:F2}:1");

            Assert.False(panel.KolbeOptions.IsVisible);   // hidden under Gordon's model
            vm.Bnp1Model = true;   // Kolbe's options shown: their segment that is on is the accent too
            Dispatcher.UIThread.RunJobs();
            Assert.True(panel.KolbeOptions.IsVisible);
            AssertJoinedAndWhole(panel, what);   // in the real window, below the real Model button
            Assert.Equal(accent, Look(panel.SegmentsOf("HeatLossRow")[0]).Back);
            Assert.Equal(accent, Look(panel.SegmentsOf("ModelRow")[1]).Back);
        }
        finally { w.Close(); }
    }

    static readonly string Dir = Path.Combine(Samples.Root, "src", "Grt.App", "Translations");

    public static TheoryData<string> Languages()
    {
        var d = new TheoryData<string>();
        foreach (var f in Directory.GetFiles(Dir, "gmp.*.locale").Order(StringComparer.Ordinal)) d.Add(Path.GetFileName(f));
        return d;
    }

    /// <summary>Every language, the card below a toolbar button: whole labels, joined rows.</summary>
    [AvaloniaTheory, MemberData(nameof(Languages))]
    public void EveryLanguage_SegmentsShowTheirWholeLabel_BelowTheToolbar(string file)
    {
        var english = Strings.English();
        var have = LocaleFile.Load(Path.Combine(Dir, file)).Texts();
        var target = english.Keys.Where(k => have.ContainsKey(GmpTexts.Id(k))).ToDictionary(k => k, k => have[GmpTexts.Id(k)], StringComparer.Ordinal);
        var tr = GuiTranslation.Build(english, target);
        var (w, _, panel) = InToolbar(k => tr.Translate(k, english[k]));
        try { AssertJoinedAndWhole(panel, file); }
        finally { w.Close(); }
    }
}
