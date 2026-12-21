// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia;
using Grt.App.ViewModels;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

[Collection("IconSet")]   // one test sets ViewLook.Current.Sizes, app-wide
public sealed class PromptWindowTests
{
    static double Natural(TextBlock t, string text) =>
        new TextLayout(text, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight), t.FontSize, null).WidthIncludingTrailingWhitespace;

    /// <summary>The size-to-content window never gives a short message less than its one-line width (macOS cut
    /// "Newest Version: 0.1.52" after the window was sized); a long one still wraps at the window's MaxWidth.</summary>
    [AvaloniaFact]
    public void Message_GetsItsWholeWidth_LongOnesWrap()
    {
        var text = Strings.Format("Update_Newest", "0.1.52") + "\n\n" + Strings.Get("Update_UpToDate");
        var w = new PromptWindow(Strings.Get("Update_Title"), text, Strings.Get("Ok"), Strings.Get("Update_ShowInfo"));
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var message = w.FindControl<TextBlock>("Message")!;
        var natural = Natural(message, text);
        Assert.True(message.MinWidth >= natural, $"MinWidth {message.MinWidth} < {natural}");
        Assert.True(message.Bounds.Width >= natural, $"width {message.Bounds.Width} < {natural}");
        Assert.Equal(3, message.TextLayout.TextLines.Count);
        w.Close();

        var longText = string.Join(" ", Enumerable.Repeat("Your copy of GRTMultiPlatform is up to date.", 8));
        var l = new PromptWindow("t", longText, "OK");
        l.Show();
        Dispatcher.UIThread.RunJobs();
        var m = l.FindControl<TextBlock>("Message")!;
        Assert.True(l.Bounds.Width <= l.MaxWidth);
        Assert.True(m.TextLayout.TextLines.Count > 1);
        l.Close();
    }

    /// <summary>Four long buttons wrap inside the window instead of the last ones (Cancel) being
    /// cut off, and the message can be selected and copied (into a bug report).</summary>
    [AvaloniaFact]
    public void ManyLongButtons_AllFit_MessageCanBeCopied()
    {
        var w = new PromptWindow("t", "No match.", "Add to the database now", "Show similar entries in the list",
            "Show all entries in the list", "Cancel and go back to the load");
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<SelectableTextBlock>(w.FindControl<TextBlock>("Message"));
        foreach (var b in w.FindControl<Panel>("Buttons")!.Children.OfType<Button>())
        {
            var right = b.TranslatePoint(new Avalonia.Point(b.Bounds.Width, 0), w)!.Value.X;
            Assert.True(right <= w.Bounds.Width, $"{b.Content}: right edge {right} > window {w.Bounds.Width}");
        }
        w.Close();
    }

    /// <summary>A confirm (delete, reset, close a tab…) answers Enter with the safe button, not the action.</summary>
    [AvaloniaFact]
    public void Confirm_DefaultsToTheSafeButton()
    {
        var w = PromptWindow.Confirm("t", "Delete it?", "Delete", "Cancel");
        var buttons = w.FindControl<Panel>("Buttons")!.Children.OfType<Button>().ToList();
        Assert.Equal(["Delete", "Cancel"], buttons.Select(b => AltText.Plain(b.Content)));
        Assert.False(buttons[0].IsDefault);
        Assert.True(buttons[1].IsDefault);
        Assert.True(buttons[1].IsCancel);
    }

    /// <summary>The text editor under a prompt is cut for 100 % text; at a larger View ▸ Text size it grows with it.</summary>
    [AvaloniaFact]
    public void TextEditor_FollowsTheGuiTextSize()
    {
        try
        {
            ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 1);
            var w = new PromptWindow("t", "m", "OK");
            var box = w.AddTextEditor("x", lines: true);
            Assert.Equal(750d, box.Width);
            Assert.Equal(390d, box.Height);
        }
        finally { ViewLook.Current.Sizes = ViewSizes.Standard; }
    }

    /// <summary>The read-only changes box stays under 40 % of a short screen at a large text size.</summary>
    [Fact]
    public void ReadOnlyText_IsCappedByTheScreen()
    {
        Assert.Equal(320, PromptWindow.ReadOnlyMaxHeight(1, 1040));       // 100 %, 1080p: as before
        Assert.Equal(0.4 * 728, PromptWindow.ReadOnlyMaxHeight(2, 728));  // 200 %, 768p: 291 instead of 640
        Assert.Equal(640, PromptWindow.ReadOnlyMaxHeight(2, null));       // no screen known: as before
    }
}
