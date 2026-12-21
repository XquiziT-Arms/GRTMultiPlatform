// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Framed menus: "can you also box these out". A choice box's drop-down list
/// and a button's popup panel had Fluent's faint frame, lost on the window below.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class PopupFrameTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Colours = PresetColours.DefaultDark;

    static double Luma(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;

    static void AssertStandsOut(Border border, bool light)
    {
        var frame = Assert.IsAssignableFrom<ISolidColorBrush>(border.BorderBrush).Color;
        var width = border.BorderThickness;
        Assert.True(width.Left >= 2 && width.Top >= 2, $"frame {width}");
        if (light) Assert.True(Luma(frame) < 0.4, $"light look: frame {frame} should be dark");
        else Assert.True(Luma(frame) > 0.6, $"dark look: frame {frame} should be light");
        if (border.Background is ISolidColorBrush back)
            Assert.True(Math.Abs(Luma(frame) - Luma(back.Color)) > 0.35, $"frame {frame} on {back.Color}");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChoiceListAndPopupPanel_HaveAFrameThatStandsOut(bool light)
    {
        ViewLook.Current.Colours = light ? PresetColours.Default : PresetColours.DefaultDark;
        var combo = new ComboBox { ItemsSource = new[] { "one", "two", "three" }, Width = 200 };
        var button = new Button { Content = "Open", Flyout = new Flyout { Content = new TextBlock { Text = "panel" } } };
        var w = new Window { Width = 600, Height = 400, Content = new StackPanel { Children = { combo, button } } };
        w.Show();
        try
        {
            combo.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();
            var popup = combo.GetVisualDescendants().OfType<Popup>().Single();
            Assert.True(popup.IsOpen);
            var list = Assert.IsAssignableFrom<Border>(popup.Child);
            Assert.Equal("PopupBorder", list.Name);
            AssertStandsOut(list, light);
            combo.IsDropDownOpen = false;

            button.Flyout!.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            var presenter = ((Flyout)button.Flyout).Content is TextBlock t
                ? t.FindAncestorOfType<FlyoutPresenter>() : null;
            Assert.NotNull(presenter);
            var border = presenter!.GetVisualDescendants().OfType<Border>().First();
            AssertStandsOut(border, light);
            button.Flyout.Hide();
        }
        finally { w.Close(); }
    }
}
