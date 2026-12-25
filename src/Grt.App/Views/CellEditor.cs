// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>A Measurement table cell. As GRT's: a first left click selects the line (blue), a click on an editable
/// cell of the selected line opens a box with the bare value (<see cref="MeasurementTabViewModel.EditText"/>; the line
/// turns gray). Ctrl/Cmd+click adds or removes a line, Shift+click selects a range.
/// Enter commits and opens the cell below, Tab the next editable cell to the right (Shift+Tab back); past
/// the last one the box closes and its line stays selected. Losing focus commits, Esc cancels; text the view model
/// refuses keeps the box open with the red outline. A new row under an open box (undo, another edit) closes it
/// unwritten.</summary>
public sealed class CellEditor : Panel
{
    // Immutable: the type initializer may first run off the UI thread
    static readonly IImmutableSolidColorBrush MissingBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xE0, 0x40, 0x40));

    public static readonly StyledProperty<MeasurementField> FieldProperty = AvaloniaProperty.Register<CellEditor, MeasurementField>(nameof(Field));
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<CellEditor, string?>(nameof(Text));
    public static readonly StyledProperty<bool> IsMissingProperty = AvaloniaProperty.Register<CellEditor, bool>(nameof(IsMissing));
    public static readonly StyledProperty<bool> ShowsTipProperty = AvaloniaProperty.Register<CellEditor, bool>(nameof(ShowsTip));

    readonly TextBlock _show = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly Border _frame = new() { Padding = new Thickness(2, 0) };
    readonly TextBox _box = new() { IsVisible = false, MinHeight = 0, Padding = new Thickness(2, 0), VerticalContentAlignment = VerticalAlignment.Center };
    bool _committing;

    public CellEditor()
    {
        Background = Brushes.Transparent;
        _frame.Child = _show;
        Children.Add(_frame);
        Children.Add(_box);
        _box.AddHandler(KeyDownEvent, OnBoxKeyDown, RoutingStrategies.Tunnel);
        _box.LostFocus += (_, _) => Commit();
        // No text box menu: a right click on an open box shows the row's menu, as everywhere else in the table
        _box.ContextFlyout = null;
    }

    public MeasurementField Field { get => GetValue(FieldProperty); set => SetValue(FieldProperty, value); }
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    /// <summary>A required value that is missing (a charge mass of 0): a red outline.</summary>
    public bool IsMissing { get => GetValue(IsMissingProperty); set => SetValue(IsMissingProperty, value); }
    /// <summary>Shows the full text as a tooltip (notes, which are cut with an ellipsis).</summary>
    public bool ShowsTip { get => GetValue(ShowsTipProperty); set => SetValue(ShowsTipProperty, value); }

    MeasurementTabViewModel? Vm => this.FindAncestorOfType<MeasurementTabView>()?.DataContext as MeasurementTabViewModel;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty || change.Property == ShowsTipProperty)
        {
            _show.Text = Text;
            ToolTip.SetTip(_show, ShowsTip && !string.IsNullOrEmpty(Text) ? Text : null);
        }
        else if (change.Property == IsMissingProperty)
        {
            _frame.BorderBrush = IsMissing ? MissingBrush : null;
            _frame.BorderThickness = new Thickness(IsMissing ? 1 : 0);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_box.IsVisible || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (DataContext is not MeasurementRow row || Vm is not { } vm) return;
        // Ctrl/Cmd+click: the charge or shot goes into the selection, or out of it; nothing opens
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            if (!vm.CanSelect(row)) return;
            TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
            vm.ToggleInSelection(row);
            e.Handled = true;
            return;
        }
        // Shift+click: the charges or shots from the line last clicked to this one; without one, a plain click
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && vm.SelectRange(row))
        {
            TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
            e.Handled = true;
            return;
        }
        if (!vm.IsSelected(row))
        {
            // a stats or title line selects nothing
            if (!vm.CanSelect(row))
            {
                vm.SelectOnly(null);
                return;
            }
            // first click: the whole line turns blue (alone); a box open elsewhere commits (it loses the focus)
            var key = MeasurementTabViewModel.Key(row);
            TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
            vm.SelectOnly(key);
            e.Handled = true;
            return;
        }
        if (!vm.CanEditCell(row, Field)) return;
        vm.PendingOpen = (row.Kind, row.ChargeIndex, row.ShotIndex, row.TrackIndex, Field);
        Open(row);
        e.Handled = true;
    }

    void Open(MeasurementRow row)
    {
        _box.Text = MeasurementTabViewModel.EditText(row, Field);
        _box.Classes.Set("invalid", false);
        _frame.IsVisible = false;
        _box.IsVisible = true;
        if (Vm is { } vm)
        {
            vm.SelectedRow = MeasurementTabViewModel.Key(row);
            vm.IsEditing = true;
        }
        _box.Focus();
        _box.SelectAll();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Close();
        ReopenIfPending();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ReopenIfPending();
    }

    // Clicking this cell took the focus from another open box, which committed and rebuilt the rows, and the editor
    // that was clicked went with them. The view model kept the cell (see PendingOpen): the editor now showing it
    // opens its box.
    void ReopenIfPending() => Dispatcher.UIThread.Post(OpenIfPending);

    /// <summary>Opens the box when this is the cell the view model has pending (a rebuild, or Enter / Tab moved here).</summary>
    internal void OpenIfPending()
    {
        if (_box.IsVisible || DataContext is not MeasurementRow row || Vm is not { PendingOpen: var p } vm) return;
        if (p != null && vm.IsPendingOpen(row, Field) && vm.CanEditCell(row, Field)) Open(row);
    }

    void OnBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) MoveOn(MeasurementMove.Down);
        else if (e.Key == Key.Tab) MoveOn(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? MeasurementMove.Left : MeasurementMove.Right);
        else if (e.Key == Key.Escape) CloseForGood();
        else return;
        e.Handled = true;
    }

    // Enter / Tab: commit, then open the next editable cell; after the last one the line stays selected (blue)
    void MoveOn(MeasurementMove move)
    {
        if (DataContext is not MeasurementRow row || Vm is not { } vm || this.FindAncestorOfType<MeasurementTabView>() is not { } view)
        {
            Commit();
            return;
        }
        // the commit's rebuild may replace this editor and its row: keep the place
        var key = MeasurementTabViewModel.Key(row);
        var field = Field;
        if (!Commit()) return;
        if (vm.NextCell(key, field, move) is { } next)
        {
            vm.SelectedRow = (next.Kind, next.Charge, next.Shot, next.Track);
            vm.PendingOpen = next;
            view.OpenPending();
        }
        else vm.SelectedRow = key;
    }

    bool Commit()
    {
        if (_committing || !_box.IsVisible) return false;
        if (DataContext is not MeasurementRow row || Vm is not { } vm)
        {
            Close();
            return false;
        }
        _committing = true;
        try
        {
            // the commit's rebuild may replace this editor, so decide now whether the pending cell is this one
            var own = vm.IsPendingOpen(row, Field);
            if (vm.Commit(row, Field, _box.Text ?? ""))
            {
                if (own) vm.PendingOpen = null;
                Close();
                return true;
            }
            _box.Classes.Set("invalid", true);
            return false;
        }
        finally
        {
            _committing = false;
        }
    }

    // The user is done with the box: nothing to reopen after a rebuild
    void CloseForGood()
    {
        // only its own cell: a box closing after another cell's click must not forget that cell
        if (Vm is { } vm && DataContext is MeasurementRow row && vm.IsPendingOpen(row, Field)) vm.PendingOpen = null;
        Close();
    }

    /// <summary>Closes an open box without writing it (an undo or redo changed the table's lines).</summary>
    internal void CloseUnwritten() => Close();

    void Close()
    {
        if (_box.IsVisible && Vm is { } vm) vm.IsEditing = false;
        _box.IsVisible = false;
        _frame.IsVisible = true;
    }
}
