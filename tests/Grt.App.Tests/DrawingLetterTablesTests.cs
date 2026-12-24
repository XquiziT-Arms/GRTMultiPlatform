// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Views;
using Grt.Core.Report;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The drawing-letter pages (cartridge and chamber drawing) lost the end of some rows on screen: a row ending
/// in a bold-italic letter (**//L3//**) measured a fraction wider than its Auto column gave it with the app's Inter
/// font, so its last word wrapped onto a second line the one-line row hid. Each cell now asks for a pixel more.</summary>
public sealed class DrawingLetterTablesTests
{
    static readonly FontFamily Inter = new("fonts:Inter#Inter");

    static void UseInter()
    {
        // the app starts WithInterFont(); the test app does not, and its default font hid the cut
        try { FontManager.Current.AddFontCollection(new Avalonia.Fonts.Inter.InterFontCollection()); }
        catch (ArgumentException) { }   // already added in this test run
    }

    /// <summary>Every table cell whose plain text the layout did not lay out in full.</summary>
    static IEnumerable<string> CutCells(Control page)
    {
        foreach (var border in page.GetVisualDescendants().OfType<DokuTableGrid>().SelectMany(g => g.Children.OfType<Border>()))
            if (border.Child is TextBlock t && t.Inlines is { } inlines && inlines.All(i => i is Run))
            {
                var text = string.Concat(inlines.OfType<Run>().Select(r => r.Text));
                int laid = t.TextLayout.TextLines.Sum(l => l.Length);
                var visible = t.TextLayout.TextLines.Count > 1 && t.TextLayout.Height > t.Bounds.Height + 0.01;
                if (laid < text.Length || visible) yield return $"'{text}' ({t.TextLayout.TextLines.Count} lines, {t.Bounds.Width:0.##} wide)";
            }
    }

    [AvaloniaTheory]
    [InlineData("cartridge_drawing")]
    [InlineData("chamber_drawing")]
    public void DrawingLetterRows_AreNeverCut(string page)
    {
        UseInter();
        var blocks = DokuParser.Parse(File.ReadAllText(Path.Combine(Samples.Root, "reports", "en", "report", page + ".txt")));
        var bad = new List<string>();
        foreach (var (width, scale) in new[] { (500, 1.0), (700, 1.0), (948, 1.0), (948, 1.25), (948, 1.5), (1400, 1.5) })
        {
            var view = new DokuPageView { Scale = scale, Margin = new Thickness(16) };
            var w = new Window
            {
                Width = width, Height = 4000, FontFamily = Inter,
                Content = new ScrollViewer { Content = view, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
            };
            view.Show(blocks);
            w.Show();
            Dispatcher.UIThread.RunJobs();
            bad.AddRange(CutCells(view).Select(c => $"{width} px at {scale}: {c}"));
            w.Close();
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
