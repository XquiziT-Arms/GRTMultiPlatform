// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>GRT's ShotNoteEditWin "Edit Note": the note's text, "Insert pragma/placeholder", which puts the chosen
/// ~~Group.…~~ at the caret, and the box's options (font size, font, colors, border, opacity). OK answers the edited
/// note, Cancel null.</summary>
public partial class ShotNoteEditWindow : Window
{
    /// <summary>The note's colors.</summary>
    public enum Part { Fore, Back, Border }

    /// <summary>The note's font when none is chosen: the platform's own.</summary>
    public const string SystemFont = "System";

    readonly ShotNote? _note;
    // the options as first shown: one still showing it answers the note's own value (GRT's 11.5 pt is not rounded)
    decimal? _shownSize, _shownBorder, _shownOpacity;
    object? _shownFont;
    string _fore = "#ffffff", _back = ShotGroup.NoteColor, _border = "#ffffff";

    public ShotNoteEditWindow() => InitializeComponent();

    /// <summary>Without pragmas the pragma row is hidden: GRT's plain text editor (TextArea, kTextEditValue), which
    /// answers the text.</summary>
    public ShotNoteEditWindow(string text, IReadOnlyList<string> pragmas, string? title = null) : this()
    {
        if (title != null) Title = title;
        Pragmas.IsVisible = InsertButton.IsVisible = pragmas.Count > 0;
        Text.Text = text;
        Pragmas.ItemsSource = pragmas;
        Pragmas.SelectedIndex = pragmas.Count > 0 ? 0 : -1;
        Opened += (_, _) => Text.Focus();
    }

    /// <summary>The note editor with its options; answers the note.</summary>
    public ShotNoteEditWindow(ShotNote note, IReadOnlyList<string> pragmas) : this(note.Text, pragmas)
    {
        _note = note;
        Options.IsVisible = true;
        TextSize.Value = (decimal)Math.Clamp(Math.Round(Finite(note.TextSize, 12)), 1, 400);
        BorderWidth.Value = Math.Clamp(note.Border, 0, 100);
        NoteOpacity.Value = (decimal)Math.Round(Math.Clamp(Finite(note.Alpha, 1), 0, 1) * 100);
        var fonts = new List<string> { SystemFont };
        if (!string.IsNullOrEmpty(note.TextFont) && note.TextFont != SystemFont) fonts.Add(note.TextFont);
        try
        {
            fonts.AddRange(FontManager.Current.SystemFonts.Select(f => f.Name)
                .Where(n => !fonts.Contains(n)).Distinct().Order(StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception) { /* no font list: the note keeps its own font and System */ }
        TextFont.ItemsSource = fonts;
        TextFont.SelectedItem = string.IsNullOrEmpty(note.TextFont) ? SystemFont : note.TextFont;
        SetColour(Part.Fore, note.ForeColor);
        SetColour(Part.Back, note.BackColor);
        SetColour(Part.Border, note.BorderColor);
        (_shownSize, _shownBorder, _shownOpacity, _shownFont) = (TextSize.Value, BorderWidth.Value, NoteOpacity.Value, TextFont.SelectedItem);
    }

    static double Finite(double v, double fallback) => double.IsFinite(v) ? v : fallback;

    /// <summary>The note as edited (the box keeps its place and size). An option left as shown keeps the note's own
    /// value, so OK without changes answers the note unchanged.</summary>
    public ShotNote Result()
    {
        var n = _note ?? new ShotNote(0.05, 0.75, 0.3, 0.12);
        var kept = _note != null;
        return n with
        {
            Text = Text.Text ?? "",
            TextSize = kept && TextSize.Value == _shownSize ? n.TextSize : (double)(TextSize.Value ?? 12),
            TextFont = kept && Equals(TextFont.SelectedItem, _shownFont) ? n.TextFont : TextFont.SelectedItem as string ?? SystemFont,
            ForeColor = _fore,
            BackColor = _back,
            BorderColor = _border,
            Border = kept && BorderWidth.Value == _shownBorder ? n.Border : (int)(BorderWidth.Value ?? 0),
            Alpha = kept && NoteOpacity.Value == _shownOpacity ? n.Alpha : (double)(NoteOpacity.Value ?? 100) / 100,
        };
    }

    /// <summary>Sets one of the note's colors ("#rrggbb") and its swatch.</summary>
    public void SetColour(Part part, string hex)
    {
        var brush = Color.TryParse(hex, out var c) ? new SolidColorBrush(c) : null;
        switch (part)
        {
            case Part.Fore: _fore = hex; ForeSwatch.Background = brush; break;
            case Part.Back: _back = hex; BackSwatch.Background = brush; break;
            default: _border = hex; BorderSwatch.Background = brush; break;
        }
    }

    async void OnPickColour(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !Enum.TryParse<Part>(tag, out var part)) return;
        var hex = part switch { Part.Fore => _fore, Part.Back => _back, _ => _border };
        await HandlerGuard.RunAsync(this, async () =>
        {
            if (await new ColourPickerWindow(hex).ShowDialog<string?>(this) is { } picked) SetColour(part, picked);
        });
    }

    /// <summary>The chosen pragma at the caret (replacing a selection).</summary>
    public void Insert()
    {
        if (Pragmas.SelectedItem is not string p) return;
        var t = Text.Text ?? "";
        int a = Math.Min(Text.SelectionStart, Text.SelectionEnd), b = Math.Max(Text.SelectionStart, Text.SelectionEnd);
        a = Math.Clamp(a, 0, t.Length);
        b = Math.Clamp(b, a, t.Length);
        Text.Text = t[..a] + p + t[b..];
        Text.CaretIndex = a + p.Length;
    }

    void OnInsert(object? sender, RoutedEventArgs e) => Insert();

    void OnOk(object? sender, RoutedEventArgs e) => Close(_note is null ? Text.Text ?? "" : Result());

    void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
