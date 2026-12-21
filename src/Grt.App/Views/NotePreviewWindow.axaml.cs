// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Grt.Core.Report;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's "Show as doku page": the note drawn as a report page, its title as the heading the report gives it.
/// It follows the note it shows while that note is typed in.</summary>
public partial class NotePreviewWindow : Window
{
    public NotePreviewWindow() => InitializeComponent();

    protected override void OnKeyDown(Avalonia.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Avalonia.Input.Key.Escape && e.KeyModifiers == Avalonia.Input.KeyModifiers.None) { e.Handled = true; Close(); }
    }

    /// <summary>The note tab this window shows.</summary>
    internal NoteTabView? Source { get; set; }

    public IReadOnlyList<DokuBlock> Blocks { get; private set; } = [];

    /// <summary>The page text: the title as the report's level 3 heading, then the note.</summary>
    public static string DokuText(string title, string text) =>
        "====" + title + "====\n" + DokuParser.KeepLineBreaks(text);

    public void ShowNote(string title, string text)
    {
        Blocks = DokuParser.Parse(DokuText(title, text));
        Page.Scale = ViewLook.Current.Sizes.Gui;   // Follows View ▸ Text size
        Page.Show(Blocks);
    }
}
