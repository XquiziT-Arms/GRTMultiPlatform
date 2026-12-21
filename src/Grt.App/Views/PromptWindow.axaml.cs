// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>A message with buttons; closes with the index of the button pressed (-1 when closed otherwise).</summary>
public partial class PromptWindow : Window
{
    public PromptWindow() => InitializeComponent();

    /// <summary>The button pressed, -1 when closed otherwise; for a window shown without an owner (before the main window).</summary>
    public int Result { get; private set; } = -1;

    public PromptWindow(string title, string message, params string[] buttons) : this()
    {
        Title = title;
        Message.Text = message;
        Message.IsVisible = message.Length > 0;
        buttons = WithAccessKeys(buttons);
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            var b = new Button { Content = buttons[i], IsDefault = i == 0, IsCancel = i == buttons.Length - 1 };
            b.Click += (_, _) => { Result = index; Close(index); };
            Buttons.Children.Add(b);
        }
    }

    /// <summary>Every button gets an Alt letter of its own. A button's own letter ("_Save") stays unless an
    /// earlier button has it; a button without one (a database question's "Overwrite") or with a taken one gets its
    /// first free letter, a word's first letter before others. A text with no free letter (Japanese without a
    /// "(_X)") or with other underscores is shown as it is.</summary>
    internal static string[] WithAccessKeys(IReadOnlyList<string> buttons)
    {
        var used = new HashSet<char>();
        var result = new string?[buttons.Count];
        for (int i = 0; i < buttons.Count; i++)
            if (Strings.AccessKey(buttons[i]) is { } key && used.Add(key)) result[i] = buttons[i];
        for (int i = 0; i < buttons.Count; i++)
        {
            if (result[i] != null) continue;
            var text = Strings.WithoutAccessKey(buttons[i]);
            result[i] = text;
            if (text.Contains('_')) continue;
            int at = -1;
            for (int pass = 0; pass < 2 && at < 0; pass++)
                for (int j = 0; j < text.Length && at < 0; j++)
                    if (IsKeyLetter(text[j]) && (pass == 1 || j == 0 || !char.IsLetterOrDigit(text[j - 1]))
                        && !used.Contains(char.ToUpperInvariant(text[j])))
                        at = j;
            if (at < 0) continue;
            used.Add(char.ToUpperInvariant(text[at]));
            result[i] = text.Insert(at, "_");
        }
        return result!;
    }

    /// <summary>A letter with an upper and a lower case (Latin, Greek, Cyrillic) or a digit: one a keyboard types.</summary>
    static bool IsKeyLetter(char c) => char.IsAsciiDigit(c) || char.IsLetter(c) && char.ToUpperInvariant(c) != char.ToLowerInvariant(c);

    /// <summary>A yes/no question about an action that changes or removes something: Enter and Escape both give
    /// <paramref name="no"/>, so the action needs a click (or Tab to it).</summary>
    public static PromptWindow Confirm(string title, string message, string yes, string no)
    {
        var w = new PromptWindow(title, message, yes, no);
        var buttons = w.Buttons.Children.OfType<Button>().ToList();
        buttons[0].IsDefault = false;
        buttons[1].IsDefault = true;
        w.Opened += (_, _) => buttons[1].Focus();
        return w;
    }

    /// <summary>A wrapping text in a size-to-content window can be arranged narrower than it measured (macOS
    /// cut the last character of "Newest Version: 0.1.52"), so the message asks for its longest line's whole width,
    /// rounded up, up to what MaxWidth leaves; longer texts still wrap.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Message.IsVisible && Message.Text is { Length: > 0 } text)
        {
            var natural = new TextLayout(text, new Typeface(Message.FontFamily, Message.FontStyle, Message.FontWeight),
                Message.FontSize, null).WidthIncludingTrailingWhitespace;
            var room = double.IsFinite(MaxWidth) ? MaxWidth - Padding.Left - Padding.Right - 32 : double.PositiveInfinity;   // the panel's 16 margins
            Message.MinWidth = Math.Min(Math.Ceiling(natural) + 1, room);
        }
        return base.MeasureOverride(availableSize);
    }

    /// <summary>A check box under the message, read after the window closes.</summary>
    public CheckBox AddCheckBox(string text)
    {
        var box = new CheckBox { Content = text };
        Extras.Children.Add(box);
        Extras.IsVisible = true;
        return box;
    }

    /// <summary>One choice under the message (all in one group), read after the window closes.</summary>
    public RadioButton AddRadioButton(string text, bool isChecked = false)
    {
        var button = new RadioButton { Content = text, GroupName = "choice", IsChecked = isChecked };
        Extras.Children.Add(button);
        Extras.IsVisible = true;
        return button;
    }

    /// <summary>A text field under the message holding <paramref name="text"/>, selected and focused; read after the
    /// window closes.</summary>
    public TextBox AddTextBox(string text)
    {
        var box = new TextBox { Text = text, MinWidth = Gui(360) };
        Extras.Children.Add(box);
        Extras.IsVisible = true;
        Opened += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return box;
    }

    /// <summary>A larger, wrapping text field holding <paramref name="text"/>, focused; with <paramref name="lines"/>
    /// Enter starts a new line (OK is then a click). Read after the window closes.</summary>
    public TextBox AddTextEditor(string text, bool lines)
    {
        var box = new TextBox
        {
            Text = text, AcceptsReturn = lines, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Width = Gui(500), Height = Gui(lines ? 260 : 90),
        };
        Extras.Children.Add(box);
        Extras.IsVisible = true;
        Opened += (_, _) => box.Focus();
        return box;
    }

    /// <summary>A scrolling, read-only text under the message (the update window's changes).</summary>
    public TextBox AddReadOnlyText(string text)
    {
        var box = new TextBox
        {
            Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            MinWidth = Gui(480), MaxHeight = ReadOnlyMaxHeight(ViewLook.Current.Sizes.Gui, Screens.Primary is { } s ? s.WorkingArea.Height / s.Scaling : null),
        };
        Extras.Children.Add(box);
        Extras.IsVisible = true;
        return box;
    }

    /// <summary>The read-only box is 320 at 100 % text, but never over 40 % of the screen's work area
    /// (DIPs), so a large text size on a short screen still shows the buttons under it.</summary>
    internal static double ReadOnlyMaxHeight(double gui, double? workHeight) =>
        workHeight is > 0 and { } h ? Math.Min(320 * gui, 0.4 * h) : 320 * gui;

    /// <summary>A size cut for 100 % text at View ▸ Text size's GUI factor (the window is not resizable).</summary>
    static double Gui(double size) => size * ViewLook.Current.Sizes.Gui;
}
