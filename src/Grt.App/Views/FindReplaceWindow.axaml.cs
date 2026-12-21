// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's UniversalSyntaxFieldFindReplaceWin: modeless, opened by Dialogs.ShowFindReplace. Enter is Find next,
/// F3 too (Continue search), Escape closes.</summary>
public partial class FindReplaceWindow : Window
{
    public FindReplaceWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        Activated += (_, _) =>
        {
            if (FindBox.IsFocused || ReplaceBox.IsFocused) return;
            FindBox.Focus();
            FindBox.SelectAll();
        };
    }

    void OnClose(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.F3 or Key.Escape)
        {
            e.Handled = true;
            if (e.Key == Key.Escape) Close();
            else if (DataContext is FindReplaceViewModel vm) _ = vm.FindNextAsync();
            return;
        }
        base.OnKeyDown(e);
    }
}
