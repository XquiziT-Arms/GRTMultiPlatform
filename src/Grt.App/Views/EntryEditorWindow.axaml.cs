// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>Edits one user entry; closes with true when saved. Save is refused while a field is invalid
/// (the field shows why, as in the load grid).</summary>
public partial class EntryEditorWindow : Window
{
    public EntryEditorWindow() => InitializeComponent();

    void OnSave(object? sender, RoutedEventArgs e)
    {
        if (DataContext is EntryEditorViewModel { CanSave: true }) Close(true);
    }

    void OnPhotoTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is EntryEditorViewModel { Photos: { } p } && p.ShowCommand.CanExecute(null)) p.ShowCommand.Execute(null);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
