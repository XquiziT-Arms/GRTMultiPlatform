// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Help ▸ Keyboard shortcuts cut the Keys column off on the right ("Ctrl+", "Delet", "Es").</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class ShortcutsWindowColumnTests : IDisposable
{
    public void Dispose()
    {
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        ViewLook.Current.Sizes = ViewSizes.Standard;
    }

    [Fact]
    public void KeyParts_SplitBetweenKeys_NeverInsideOne()
    {
        var i = new ShortcutItem("Redo", "Ctrl+Y, Ctrl+Shift+Z", "Edit");
        Assert.Equal(["Ctrl+Y,", "Ctrl+Shift+Z"], i.KeyParts);
        Assert.Equal(["Num +"], new ShortcutItem("Zoom in", "Num +", "x").KeyParts);
        Assert.Equal(["⇧⌘N"], new ShortcutItem("New", "⇧⌘N", "x").KeyParts);
    }

    /// <summary>At the window's minimum width and its default size, at text size 100 and 150 %, in both themes, every
    /// shown key lies inside the list, left of its vertical scroll bar, and none is cut or broken inside a key.</summary>
    [AvaloniaFact]
    public void EveryKey_ShowsInFull_LeftOfTheScrollBar()
    {
        var problems = new List<string>();
        var seen = new HashSet<string>();
        foreach (var light in new[] { false, true })
            foreach (var size in new[] { 1.0, 1.25, 1.5 })
                foreach (var narrow in new[] { true, false })
                {
                    ViewLook.Current.Colours = light ? PresetColours.Default : PresetColours.DefaultDark;
                    ViewLook.Current.Sizes = new ViewSizes(size, 1, size);
                    var w = new KeyboardShortcutsWindow { DataContext = new KeyboardShortcutsViewModel(true, false) };
                    if (narrow) w.Width = w.MinWidth;
                    w.Show();
                    try
                    {
                        Dispatcher.UIThread.RunJobs();
                        w.UpdateLayout();
                        var list = w.FindControl<ListBox>("List")!;
                        var sv = list.GetVisualDescendants().OfType<ScrollViewer>().First();
                        Assert.Equal(ScrollBarVisibility.Disabled, sv.HorizontalScrollBarVisibility);
                        var bar = sv.GetVisualDescendants().OfType<ScrollBar>().First(b => b.Orientation == Orientation.Vertical);
                        var count = list.ItemCount;
                        for (var n = 0; n < count; n += 6)
                        {
                            list.ScrollIntoView(n);
                            Dispatcher.UIThread.RunJobs();
                            w.UpdateLayout();
                            var barLeft = bar.TranslatePoint(new Point(0, 0), sv)!.Value.X;
                            var right = Math.Min(barLeft, sv.Viewport.Width);
                            foreach (var t in list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "KeysText" && t.IsEffectivelyVisible))
                            {
                                seen.Add(t.Text!);
                                var at = t.TranslatePoint(new Point(t.Bounds.Width, 0), sv)!.Value.X;
                                var tag = $"{(light ? "light" : "dark")} {size:P0} {(narrow ? "min" : "default")} '{t.Text}'";
                                if (at > right + 0.5) problems.Add($"{tag}: ends at {at:0}, room to {right:0}");
                                var probe = new TextBlock { Text = t.Text, FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight };
                                probe.Measure(Size.Infinity);
                                if (t.TextWrapping != TextWrapping.NoWrap || t.Bounds.Width + 0.5 < probe.DesiredSize.Width)
                                    problems.Add($"{tag}: cut or wrapped ({t.Bounds.Width:0} of {probe.DesiredSize.Width:0})");
                            }
                        }
                    }
                    finally { w.Close(); }
                }
        Assert.True(problems.Count == 0, string.Join("\n", problems.Distinct().Take(40)));
        // the whole list was walked: the keys of the last windows came into view too
        Assert.Contains("Esc", seen);
        Assert.Contains("Ctrl+Shift+Z,", seen);   // Redo: "Ctrl+Shift+Z, Ctrl+Y" in two pieces
        Assert.True(seen.Count > 40, $"only {seen.Count} keys seen");
    }
}
