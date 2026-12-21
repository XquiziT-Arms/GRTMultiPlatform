// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>The Kolbe powders list, modeless and single (Dialogs.ShowBnp1Powders). Esc closes; a double-click or Enter on a
/// row is Use in the load, Delete is Delete User line…; Enter in a Ba, name or note box saves it.</summary>
public partial class Bnp1PowdersWindow : Window
{
    public Bnp1PowdersWindow()
    {
        InitializeComponent();
        List.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Bubble);
    }

    Bnp1PowdersViewModel? Vm => DataContext as Bnp1PowdersViewModel;
    Bnp1PowdersViewModel? _vm;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) { _vm.Used -= Close; _vm.PropertyChanged -= OnVmChanged; }
        _vm = Vm;
        if (_vm is not null) { _vm.Used += Close; _vm.PropertyChanged += OnVmChanged; }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ShowAt();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_vm is not null) { _vm.Used -= Close; _vm.PropertyChanged -= OnVmChanged; }
        base.OnClosed(e);
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Bnp1PowdersViewModel.At)) ShowAt();
    }

    /// <summary>Selects the row the list opens at and scrolls to it.</summary>
    void ShowAt()
    {
        if (_vm?.At is not { } row) return;
        List.SelectedItem = row;
        List.ScrollIntoView(row);
    }

    static bool InBox(object? source) => source is Visual v && (v.FindAncestorOfType<TextBox>(true) is { } || v.FindAncestorOfType<ComboBox>(true) is { });

    void OnListDoubleTapped(object? sender, TappedEventArgs e)
    {
        // a double-click selects a word in a box the user can type in; on a locked one it picks the row
        if (e.Source is not Visual v || v.FindAncestorOfType<ListBoxItem>(true) is null) return;
        if (v.FindAncestorOfType<TextBox>(true) is { IsReadOnly: false } || v.FindAncestorOfType<ComboBox>(true) is { IsHitTestVisible: true }) return;
        Use(e);
    }

    void Use(RoutedEventArgs e)
    {
        if (Vm is not { } vm || !vm.UseInLoadCommand.CanExecute(null)) return;
        e.Handled = true;
        vm.UseInLoadCommand.Execute(null);
    }

    void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (Vm is { } vm) vm.Selected = List.SelectedItems?.OfType<Bnp1PowderRowViewModel>().ToList() ?? [];
    }

    void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || InBox(e.Source)) return;
        if (e.Key == Key.Enter) Use(e);
        else if (e.Key == Key.Delete && Vm is { } vm && vm.DeleteLinesCommand.CanExecute(null))
        {
            e.Handled = true;
            vm.DeleteLinesCommand.Execute(null);
        }
    }

    /// <summary>Enter saves the Ba box as leaving it does; Esc puts the shown value back.</summary>
    void OnBaKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateSource();
        }
        else if (e.Key == Key.Escape && box.DataContext is Bnp1PowderRowViewModel row)
        {
            e.Handled = true;
            box.Text = row.BaText;
        }
    }

    /// <summary>Enter saves a User line's name as leaving it does; Esc puts the shown name back.</summary>
    void OnLineKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateSource();
        }
        else if (e.Key == Key.Escape && box.DataContext is Bnp1PowderRowViewModel row)
        {
            e.Handled = true;
            box.Text = row.LineText;
        }
    }

    /// <summary>Enter saves the note box as leaving it does; Esc puts the shown note back.</summary>
    void OnNoteKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateSource();
        }
        else if (e.Key == Key.Escape && box.DataContext is Bnp1PowderRowViewModel row)
        {
            e.Handled = true;
            box.Text = row.NoteText;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) { e.Handled = true; Close(); }
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();
}
