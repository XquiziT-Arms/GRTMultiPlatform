// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Editing;

namespace Grt.App.Views;

/// <summary>A text control the Edit menu and Find work on: a text box, or the note's text editor (whose text area
/// has the focus).</summary>
abstract class EditBox
{
    public static EditBox? Of(object? element) => element switch
    {
        TextBox box => new BoxEdit(box),
        TextEditor editor => new EditorEdit(editor),
        TextArea area when area.FindAncestorOfType<TextEditor>() is { } editor => new EditorEdit(editor),
        _ => null,
    };

    public abstract Control Control { get; }
    public abstract string Text { get; }
    public abstract int SelectionStart { get; }
    public abstract int SelectionEnd { get; }
    public abstract bool IsReadOnly { get; }
    public virtual bool CanCopy => true;
    public abstract void Select(int start, int end);
    public abstract void Cut();
    public abstract void Copy();
    public abstract void Paste();
    public abstract void SelectAll();
    public abstract void DeleteSelection();
    public abstract KeptSelectionTarget FindTarget(int start, int end);

    sealed class BoxEdit(TextBox b) : EditBox
    {
        public override Control Control => b;
        public override string Text => b.Text ?? "";
        public override int SelectionStart => b.SelectionStart;
        public override int SelectionEnd => b.SelectionEnd;
        public override bool IsReadOnly => b.IsReadOnly;
        public override bool CanCopy => b.PasswordChar == default;
        public override void Select(int start, int end) => (b.SelectionStart, b.SelectionEnd) = (start, end);
        public override void Cut() => b.Cut();
        public override void Copy() => b.Copy();
        public override void Paste() => b.Paste();
        public override void SelectAll() => b.SelectAll();
        public override KeptSelectionTarget FindTarget(int start, int end) => new TextBoxFindTarget(b, start, end);

        public override void DeleteSelection()
        {
            if (b.IsReadOnly || b.Text is not { } text) return;
            var from = Math.Min(b.SelectionStart, b.SelectionEnd);
            var to = Math.Max(b.SelectionStart, b.SelectionEnd);
            if (from == to) return;
            b.Text = text.Remove(from, to - from);
            b.ClearSelection();
            b.CaretIndex = from;
        }
    }

    sealed class EditorEdit(TextEditor e) : EditBox
    {
        public override Control Control => e;
        public override string Text => e.Text ?? "";
        public override int SelectionStart => e.SelectionStart;
        public override int SelectionEnd => e.SelectionStart + e.SelectionLength;
        public override bool IsReadOnly => e.IsReadOnly;
        public override void Select(int start, int end) => e.Select(Math.Min(start, end), Math.Abs(end - start));
        public override void Cut() => e.Cut();
        public override void Copy() => e.Copy();
        public override void Paste() => e.Paste();
        public override void SelectAll() => e.SelectAll();
        public override KeptSelectionTarget FindTarget(int start, int end) => new TextEditorFindTarget(e, start, end);

        public override void DeleteSelection()
        {
            if (!e.IsReadOnly && e.SelectionLength > 0) e.SelectedText = "";
        }
    }
}
