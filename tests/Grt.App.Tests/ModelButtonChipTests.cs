// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The toolbar's Model button read as loose text among the picture buttons. It is now an
/// outlined chip with a down chevron: a 1.5 px line in the selection colour round a faint tint of it, semibold words;
/// a stronger tint under the pointer, filled like a segment that is on while its panel is open. Checked in the dark and
/// light presets at toolbar sizes 100/125/150 %.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class ModelButtonChipTests : IDisposable
{
    public void Dispose()
    {
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        ViewLook.Current.Sizes = ViewSizes.Standard;
    }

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

    static Color Over(Color top, Color below)
    {
        var a = top.A / 255.0;
        byte M(byte t, byte b) => (byte)Math.Round(b + (t - b) * a);
        return Color.FromRgb(M(top.R, below.R), M(top.G, below.G), M(top.B, below.B));
    }

    static Color ColourOf(IBrush? b) => Assert.IsAssignableFrom<ISolidColorBrush>(b).Color;

    public static TheoryData<bool, double> Looks()
    {
        var d = new TheoryData<bool, double>();
        foreach (var light in new[] { false, true })
            foreach (var size in new[] { 1.0, 1.25, 1.5 })
                d.Add(light, size);
        return d;
    }

    [AvaloniaTheory, MemberData(nameof(Looks))]
    public void ModelButton_IsAnOutlinedChipWithAChevron_ReadableInEveryState(bool light, double size)
    {
        ViewLook.Current.Colours = light ? PresetColours.Default : PresetColours.DefaultDark;
        ViewLook.Current.Sizes = new ViewSizes(size, 1, size);
        var what = $"{(light ? "light" : "dark")} {size:P0}";
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Width = 1600, Height = 900 };
        w.Show();
        try
        {
            var button = w.Part<Button>("ModelButton");
            button.IsVisible = true;
            Dispatcher.UIThread.RunJobs();
            w.UpdateLayout();

            // the class, the words as content and accessible name, the chevron after them
            Assert.Contains("model", button.Classes);
            Assert.Contains("label", button.Classes);
            Assert.Equal(Strings.Get("Model_ButtonGordons"), button.Content);
            Assert.Equal(Strings.Get("Model_ButtonGordons"), AutomationProperties.GetName(button));
            var words = button.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == Strings.Get("Model_ButtonGordons"));
            var chevron = button.GetVisualDescendants().OfType<Path>().Single(p => p.Classes.Contains("chevron"));
            Assert.True(chevron.TranslatePoint(default, button)!.Value.X > words.TranslatePoint(default, button)!.Value.X + words.Bounds.Width - 0.5,
                $"{what}: the chevron comes after the words");
            Assert.Equal(FontWeight.SemiBold, words.FontWeight);

            // outline and corners; height of the picture buttons, never narrower
            Assert.Equal(new Thickness(1.5), button.BorderThickness);
            Assert.Equal(new CornerRadius(4), button.CornerRadius);
            var picture = w.Part<Button>("PowderCalibrationButton");
            Assert.Equal(picture.Bounds.Height, button.Bounds.Height);
            Assert.True(button.Bounds.Width >= picture.Bounds.Width);
            Assert.True(words.Bounds.Width + chevron.Bounds.Width <= button.Bounds.Width, $"{what}: the words and chevron fit");

            var presenter = button.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
            var selected = ColourOf(w.FindResource("GrtSelectedBg") as IBrush);
            var bar = ColourOf(((Panel)button.Parent!).Background);
            Assert.Equal(selected, ColourOf(presenter.BorderBrush));
            var border = Contrast(selected, bar);
            Assert.True(border >= 3, $"{what}: the outline is {border:F2}:1 on the toolbar {bar}");

            // the tint: faint (12–15 %), the text at least 4.5:1 on it; the chevron in the text's colour
            var tint = ColourOf(presenter.Background);
            Assert.Equal(selected.ToUInt32() & 0xFFFFFF, tint.ToUInt32() & 0xFFFFFF);
            Assert.InRange(tint.A / 255.0, 0.12, 0.15);
            var text = ColourOf(presenter.Foreground);
            var read = Contrast(text, Over(tint, bar));
            Assert.True(read >= 4.5, $"{what}: the words are {read:F2}:1 on the tint");
            Assert.Equal(text, ColourOf(chevron.Stroke));

            // under the pointer a stronger tint, still readable
            var hover = ColourOf(w.FindResource("GrtSelectedTintHover") as IBrush);
            Assert.True(hover.A > tint.A, $"{what}: hover tint {hover.A} should be stronger than {tint.A}");
            var hoverRead = Contrast(text, Over(hover, bar));
            Assert.True(hoverRead >= 4.5, $"{what}: the words are {hoverRead:F2}:1 on the hover tint");

            // while the panel is open: filled with the selection colour, its text as a segment that is on
            button.Flyout!.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("open", button.Classes);
            Assert.Equal(selected, ColourOf(presenter.Background));
            var openText = ColourOf(presenter.Foreground);
            Assert.Equal(ColourOf(w.FindResource("GrtSelectedText") as IBrush), openText);
            var openRead = Contrast(openText, selected);
            Assert.True(openRead >= 4.5, $"{what}: the words are {openRead:F2}:1 on the open fill");
            Assert.Equal(openText, ColourOf(chevron.Stroke));
            button.Flyout.Hide();
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain("open", button.Classes);
            Assert.Equal(tint, ColourOf(presenter.Background));

            // disabled: dimmed
            button.IsEnabled = false;
            Dispatcher.UIThread.RunJobs();
            Assert.InRange(button.Opacity, 0.3, 0.7);
        }
        finally { w.Close(); }
    }

    /// <summary>Kolbe's model: the chevron follows the longer words too.</summary>
    [AvaloniaFact]
    public void ModelButton_KeepsItsChevron_WhenTheWordsChange()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Width = 1600 };
        w.Show();
        try
        {
            var button = w.Part<Button>("ModelButton");
            button.IsVisible = true;
            vm.Bnp1Model = true;
            Dispatcher.UIThread.RunJobs();
            w.UpdateLayout();
            Assert.Equal(Strings.Get("Model_ButtonKolbe"), AutomationProperties.GetName(button));
            Assert.Contains(button.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == Strings.Get("Model_ButtonKolbe"));
            Assert.Single(button.GetVisualDescendants().OfType<Path>(), p => p.Classes.Contains("chevron"));
        }
        finally { w.Close(); }
    }
}
