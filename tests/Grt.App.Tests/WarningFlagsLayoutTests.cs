// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The warning flags took a lot of room. The pressure picture is now about twice as tall as the
/// warning text's size (and grows with View ▸ Text size), and the text sits centred top to bottom beside it.</summary>
public sealed class WarningFlagsLayoutTests
{
    [AvaloniaTheory]
    [InlineData(PressureLevel.OverMax, "PressureHazard")]
    [InlineData(PressureLevel.NearMax, "PressureWarn")]
    [InlineData(PressureLevel.Ok, "OtherWarn")]
    public async Task WarningPicture_IsTwiceTheTextSize_TextCentredBesideIt(PressureLevel level, string picture)
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var win = new Window { Width = 1600, Height = 1000, DataContext = vm, Content = new DocumentView { DataContext = vm.Selected } };
        win.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            vm.Selected!.Messages = ["Working pressure close to the maximum permissible gas pressure!"];   // one line
            vm.Selected.PressureLevel = level;
            Dispatcher.UIThread.RunJobs();

            var block = win.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "WarningBlock");
            Assert.True(block.IsVisible);
            var icon = block.GetVisualDescendants().OfType<Control>().Single(c => c.Name == picture);
            Assert.True(icon.IsEffectivelyVisible);
            var text = block.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text?.StartsWith("Working pressure") == true);

            // about twice the warning font's size (was a fixed 40 px, ~2.9x the 14 text)
            Assert.InRange(icon.Bounds.Height, 1.9 * text.FontSize, 2.1 * text.FontSize);
            Assert.Equal(icon.Bounds.Height, icon.Bounds.Width, 3);

            // a bigger text gives a bigger picture
            var size = text.FontSize;
            text.FindAncestorOfType<ItemsControl>()!.FontSize = size + 6;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2 * (size + 6), icon.Bounds.Height, 1);
            text.FindAncestorOfType<ItemsControl>()!.ClearValue(TemplatedControl.FontSizeProperty);
            Dispatcher.UIThread.RunJobs();

            // the text's middle level with the picture's middle
            var iconMid = icon.TranslatePoint(new Avalonia.Point(0, icon.Bounds.Height / 2), block)!.Value.Y;
            var textMid = text.TranslatePoint(new Avalonia.Point(0, text.Bounds.Height / 2), block)!.Value.Y;
            Assert.True(Math.Abs(iconMid - textMid) < 1, $"picture middle {iconMid}, text middle {textMid}");

            // the banner is no taller than the picture plus its padding: the room it took is gone
            Assert.True(block.Bounds.Height <= icon.Bounds.Height + block.Padding.Top + block.Padding.Bottom + 1,
                $"banner {block.Bounds.Height} for a {icon.Bounds.Height} picture");
        }
        finally { win.Close(); }
    }
}
