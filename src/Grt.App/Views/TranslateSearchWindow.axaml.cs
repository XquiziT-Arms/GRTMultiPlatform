// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;

namespace Grt.App.Views;

/// <summary>GRT's EditTranslationSearchWin: modeless, owned by the translation editor (Dialogs.ShowTranslateSearch).
/// Enter in the find box is Search all, Escape closes; the size is not kept.</summary>
public partial class TranslateSearchWindow : Window
{
    public TranslateSearchWindow()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            FindBox.Focus();
            FindBox.SelectAll();
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.None && e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }
        base.OnKeyDown(e);
    }
}
