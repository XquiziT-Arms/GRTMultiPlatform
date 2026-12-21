// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit;
using CommunityToolkit.Mvvm.Input;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>Edit ▸ Find/Replace.. (Ctrl+F) and Continue search.. (F3) GRT finds in the text
/// editor that has the focus (its note editor); here the text box that had the focus (Edit menu's target), or the
/// note's text editor. Disabled without one.</summary>
public partial class MainWindow
{
    IFindTarget? _findTarget;

    void HookFind()
    {
        // the menu items' gestures (the shortcut table the Keyboard shortcuts list shows)
        foreach (var g in MenuBuilder.MainWindowGestures("Cmd_FindReplace"))
            KeyBindings.Add(new KeyBinding { Gesture = g, Command = new RelayCommand(FindReplace) });
        foreach (var g in MenuBuilder.MainWindowGestures("Cmd_ContinueSearch"))
            KeyBindings.Add(new KeyBinding { Gesture = g, Command = new AsyncRelayCommand(ContinueSearchAsync) });
        AddHandler(MenuItem.SubmenuOpenedEvent, (_, e) =>
        {
            if (e.Source != EditMenu) return;
            FindItem.IsEnabled = ContinueItem.IsEnabled = FindTarget() != null;
        });
    }

    /// <summary>The text Find works on now; the same object while it is the same control.</summary>
    IFindTarget? FindTarget()
    {
        if (EditBox.Of(FocusManager?.GetFocusedElement()) is { } focused) NoteEditTarget(focused);
        if (EditTarget() is { } box)
        {
            if (_findTarget is KeptSelectionTarget t && t.Control == box.Control) t.Reselect(_editSelection.Start, _editSelection.End);
            else _findTarget = box.FindTarget(_editSelection.Start, _editSelection.End);
            return _findTarget;
        }
        return null;
    }

    internal void FindReplace()
    {
        if (DataContext is MainWindowViewModel vm && FindTarget() is { } t) vm.FindReplace(t);
    }

    Task ContinueSearchAsync() =>
        DataContext is MainWindowViewModel vm && FindTarget() is { } t ? vm.ContinueSearchAsync(t) : Task.CompletedTask;

    void OnFindReplace(object? sender, RoutedEventArgs e) => FindReplace();
    void OnContinueSearch(object? sender, RoutedEventArgs e) => _ = ContinueSearchAsync();
}

/// <summary>Find's target with its selection kept here: a text box drops it when the focus goes to the Find
/// window.</summary>
abstract class KeptSelectionTarget(int start, int end) : IFindTarget
{
    int _start = start, _end = end;

    public abstract Control Control { get; }
    public abstract string Text { get; }
    protected abstract bool HasFocus { get; }
    protected abstract (int Start, int End) LiveSelection { get; }
    public int SelectionStart => Current().Start;
    public int SelectionEnd => Current().End;

    /// <summary>The live selection while the control has the focus. Without it a text box has collapsed its selection
    /// to a caret at one end, so the kept one stands; any other live state (the caret moved, or a new selection in the
    /// note's editor, which keeps it) is taken.</summary>
    (int Start, int End) Current()
    {
        var live = LiveSelection;
        if (HasFocus) return live;
        var collapsed = live.Start == live.End && (live.Start == _start || live.Start == _end);
        if (live != (_start, _end) && !collapsed) (_start, _end) = live;
        var len = Text.Length;
        return (Math.Min(_start, len), Math.Min(_end, len));
    }

    public abstract bool IsReadOnly { get; }
    public bool IsAlive => TopLevel.GetTopLevel(Control) != null && Control.IsEffectivelyVisible;

    public void Reselect(int start, int end) => (_start, _end) = (start, end);

    public void Select(int start, int length)
    {
        (_start, _end) = (start, start + length);
        Show(start, length);
    }

    protected abstract void Show(int start, int length);
    public abstract void Replace(int start, int length, string text);
}

/// <summary>A text box as Find's target. Replace in a load field writes the field (one step of the load's undo); in
/// other boxes it is typed over the selection (the box's own undo).</summary>
sealed class TextBoxFindTarget(TextBox box, int start, int end) : KeptSelectionTarget(start, end)
{
    public TextBox Box => box;
    public override Control Control => box;
    public override string Text => box.Text ?? "";
    protected override bool HasFocus => box.IsFocused;
    protected override (int Start, int End) LiveSelection => (box.SelectionStart, box.SelectionEnd);
    public override bool IsReadOnly => box.IsReadOnly;

    protected override void Show(int start, int length)
    {
        box.SelectionStart = start;
        box.SelectionEnd = start + length;
    }

    public override void Replace(int start, int length, string text)
    {
        if (box.DataContext is FieldViewModel)
        {
            box.Text = Text.Remove(start, length).Insert(start, text);
            BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateSource();
        }
        else
        {
            box.SelectionStart = start;
            box.SelectionEnd = start + length;
            box.SelectedText = text;
        }
        Select(start, text.Length);
    }
}

/// <summary>The note's text editor as Find's target. Replace is one step of the editor's own undo.</summary>
sealed class TextEditorFindTarget(TextEditor editor, int start, int end) : KeptSelectionTarget(start, end)
{
    public override Control Control => editor;
    public override string Text => editor.Text ?? "";
    protected override bool HasFocus => editor.IsKeyboardFocusWithin;
    protected override (int Start, int End) LiveSelection => (editor.SelectionStart, editor.SelectionStart + editor.SelectionLength);
    public override bool IsReadOnly => editor.IsReadOnly;

    protected override void Show(int start, int length)
    {
        editor.Select(start, length);
        var at = editor.Document.GetLocation(start);
        editor.ScrollTo(at.Line, at.Column);
    }

    public override void Replace(int start, int length, string text)
    {
        editor.Document.Replace(start, length, text);
        Select(start, text.Length);
    }
}
