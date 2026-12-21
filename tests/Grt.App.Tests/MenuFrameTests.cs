// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Avalonia.VisualTree;
using Grt.Core;
using Grt.Engine;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>"add a light colored border around the Main Menu dropdowns, and any of the submenus …
/// The Default theme would need a dark border." The menus' popups had Fluent's faint frame, lost on the window.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class MenuFrameTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Colours = PresetColours.DefaultDark;

    static double Luma(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;

    /// <summary>The frame of <paramref name="item"/>'s open popup, and the popup's background.</summary>
    static (Color Frame, Thickness Width, Color Back) Frame(MenuItem item)
    {
        var popup = item.GetVisualDescendants().OfType<Popup>().Single(p => p.Name == "PART_Popup");
        Assert.True(popup.IsOpen);
        var border = Assert.IsAssignableFrom<Border>(popup.Child);
        return (Assert.IsAssignableFrom<ISolidColorBrush>(border.BorderBrush).Color, border.BorderThickness,
            Assert.IsAssignableFrom<ISolidColorBrush>(border.Background).Color);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void MainMenuAndSubmenu_HaveAFrameThatStandsOut(bool light)
    {
        ViewLook.Current.Colours = light ? PresetColours.Default : PresetColours.DefaultDark;
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Width = 1600 };
        w.Show();
        try
        {
            var view = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_View"));
            view.IsSubMenuOpen = true;
            Dispatcher.UIThread.RunJobs();
            var language = view.GetLogicalDescendants().OfType<MenuItem>().Single(m => m.Name == "LanguageMenu");
            language.IsSubMenuOpen = true;
            Dispatcher.UIThread.RunJobs();

            foreach (var item in new[] { view, language })
            {
                var (frame, width, back) = Frame(item);
                Assert.True(width.Left >= 2 && width.Top >= 2, $"frame {width}");
                if (light) Assert.True(Luma(frame) < 0.4, $"light look: frame {frame} should be dark");
                else Assert.True(Luma(frame) > 0.6, $"dark look: frame {frame} should be light");
                Assert.True(Math.Abs(Luma(frame) - Luma(back)) > 0.35, $"frame {frame} on {back}");
            }
        }
        finally { w.Close(); }
    }
}
