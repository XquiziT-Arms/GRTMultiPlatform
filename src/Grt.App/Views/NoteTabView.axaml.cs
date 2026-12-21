// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Reactive;
using AvaloniaEdit.Rendering;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>GRT's note tab: title box, text editor with colored numbers and GRT's right-click menu, drop, and "Show
/// as doku page". The text is written when the editor is left, and at once after a change made while it isn't
/// focused (Find's Replace, a menu conversion, a drop).</summary>
public partial class NoteTabView : UserControl
{
    NoteTabViewModel? _vm;
    readonly AppendixTitleBox _title;
    readonly NoteNumberColorizer _numbers = new();

    public NoteTabView()
    {
        InitializeComponent();
        _title = new(TitleBox);
        TitleBox.TextChanged += (_, _) => UpdatePreview();
        Body.TextArea.LostFocus += (_, _) => CommitText();
        Body.TextChanged += (_, _) =>
        {
            // not typed: Find's Replace (its window has the focus), a menu conversion, a drop
            if (!Body.IsKeyboardFocusWithin || TopLevel.GetTopLevel(this) is Window { IsActive: false }) CommitText();
            UpdatePreview();
        };
        Body.Options.ConvertTabsToSpaces = false;   // Tab types a tab
        Body.Options.EnableTextDragDrop = false;    // drops are GRT's (OnDrop)
        Body.TextArea.TextView.LineTransformers.Add(_numbers);
        Follow("GrtNoteNumber", b => _numbers.Whole = b);
        Follow("GrtNoteDecimal", b => _numbers.Decimal = b);
        // A pasted URL in the theme's link color, as a help page's links; AvaloniaEdit's own is pure
        // blue, unreadable on the dark note
        Follow("GrtLink", b => { if (b != null) Body.TextArea.TextView.LinkTextForegroundBrush = b; });
        Body.ContextFlyout = Body.TextArea.ContextFlyout = null;   // GRT's menu only
        // A left click on a link opens it in the browser (AvaloniaEdit's own needs Ctrl, which on a
        // Mac is the right-click); a drag over it still selects. The menu offers it too.
        Body.TextArea.AddHandler(PointerReleasedEvent, OnBodyReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        Body.AddHandler(ContextRequestedEvent, (_, e) =>
            _menuLink = e.TryGetPosition(Body.TextArea.TextView, out var p) ? LinkAt(p) : null,
            RoutingStrategies.Tunnel, handledEventsToo: true);
        BodyMenu.Opening += (_, _) => BuildMenu();
        Body.AddHandler(DragDrop.DropEvent, OnDrop);
        Body.AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = e.DataTransfer.Contains(DataFormat.File) || e.DataTransfer.Contains(DataFormat.Text) ? DragDropEffects.Copy : DragDropEffects.None);
    }

    // the number colors follow the light/dark preset
    void Follow(string key, Action<IBrush?> set) =>
        this.GetResourceObservable(key).Subscribe(new AnonymousObserver<object?>(v =>
        {
            set(v as IBrush);
            Body.TextArea.TextView.Redraw();
        }));

    // One view can show several notes in turn: what was typed goes to the note it was typed in.
    protected override void OnDataContextBeginUpdate()
    {
        CommitText();
        base.OnDataContextBeginUpdate();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null && _attached) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as NoteTabViewModel;
        if (_vm != null && _attached) _vm.PropertyChanged += OnVmChanged;
        _title.Tab = _vm;
        Body.Text = _vm?.Text ?? "";
    }

    // The note is followed only while the view is shown: one that outlives it (a re-templated tab, another project)
    // doesn't keep it alive.
    bool _attached;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        if (_vm == null) return;
        _vm.PropertyChanged += OnVmChanged;
        OnVmChanged(_vm, new PropertyChangedEventArgs(nameof(NoteTabViewModel.Text)));   // an undo while it was away
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        CommitText();   // typed and not yet written
        _attached = false;
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
    }

    // An undo or redo: the boxes show the stored values again. The editor isn't bound: text that differs only in
    // line breaks (Enter types CRLF on Windows) stays, so the caret and selection stay where they are.
    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NoteTabViewModel.Text))
        {
            if (NoteTabViewModel.Lines(Body.Text ?? "") != _vm!.Text) Body.Text = _vm.Text;
        }
    }

    // Off screen the editor no longer follows the note: its text may be stale, so it isn't written.
    void CommitText()
    {
        if (_attached) _vm?.CommitText(Body.Text ?? "");
    }

    void BuildMenu()
    {
        var selected = Body.SelectionLength > 0;
        var items = BodyMenu.Items;
        items.Clear();
        MenuItem Item(string key, Action act, bool enabled = true)
        {
            var m = new MenuItem { Header = Strings.Get(key), IsEnabled = enabled };
            m.Click += (_, _) => act();
            return m;
        }
        void Conversions(params (string Key, TextConversion Mode)[] group)
        {
            items.Add(new Separator());
            foreach (var (key, mode) in group) items.Add(Item(key, () => Convert(mode)));
        }
        // the editor's clipboard commands go to its text area: back in it first (the menu may have the focus)
        Action InArea(Action act) => () => { Body.TextArea.Focus(); act(); };
        // the link right-clicked, else the one at the caret or selection
        var link = _menuLink ?? LinkAtOffset(Body.SelectionLength > 0 ? Body.SelectionStart : Body.CaretOffset);
        _menuLink = null;
        if (link != null)
        {
            items.Add(Item("Note_OpenLink", () => Open(link)));
            items.Add(new Separator());
        }
        items.Add(Item("Cmd_Cut", InArea(Body.Cut), selected && !Body.IsReadOnly));
        items.Add(Item("Cmd_Copy", InArea(Body.Copy), selected));
        items.Add(Item("Cmd_Paste", InArea(Body.Paste), !Body.IsReadOnly));
        items.Add(Item("Cmd_EditDelete", () => Body.SelectedText = "", selected));
        items.Add(new Separator());
        items.Add(Item("Cmd_SelectAll", () => Body.Select(0, Body.Document.TextLength)));
        if (selected)
        {
            Conversions(("Note_UpperCase", TextConversion.UpperCase), ("Note_LowerCase", TextConversion.LowerCase),
                ("Note_TitleCase", TextConversion.TitleCase));
            Conversions(("Note_Base64Encode", TextConversion.Base64Encode), ("Note_Base64Decode", TextConversion.Base64Decode));
            Conversions(("Note_UrlEncode", TextConversion.UrlEncode), ("Note_UrlDecode", TextConversion.UrlDecode));
            Conversions(("Note_HexEncode", TextConversion.HexEncode), ("Note_HexDecode", TextConversion.HexDecode));
        }
        items.Add(new Separator());
        items.Add(Item("Cmd_FindReplace", () => (TopLevel.GetTopLevel(this) as MainWindow)?.FindReplace()));
    }

    Uri? _menuLink;

    /// <summary>Opens a note's link; the system's browser by default (a failure is shown over the window).</summary>
    internal Func<Uri, Task>? OpenLink { get; set; }

    void Open(Uri uri)
    {
        if (OpenLink != null) _ = OpenLink(uri);
        else if (TopLevel.GetTopLevel(this) is Window owner) _ = HandlerGuard.OpenLinkAsync(owner, uri);
    }

    // A plain left click, not a drag or a Shift-click that selects: the link under it opens.
    void OnBodyReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left || e.KeyModifiers != KeyModifiers.None || Body.SelectionLength > 0) return;
        if (LinkAt(e.GetPosition(Body.TextArea.TextView)) is { } uri) Open(uri);
    }

    /// <summary>The link AvaloniaEdit draws at <paramref name="point"/> (in the text view), or null.</summary>
    Uri? LinkAt(Point point)
    {
        var view = Body.TextArea.TextView;
        view.EnsureVisualLines();
        if (view.GetPositionFloor(point + view.ScrollOffset) is not { } pos) return null;
        var line = view.GetOrConstructVisualLine(Body.Document.GetLineByNumber(pos.Line));
        return line.Elements.OfType<VisualLineLinkText>()
            .FirstOrDefault(l => l.VisualColumn <= pos.VisualColumn && pos.VisualColumn < l.VisualColumn + l.VisualLength)?.NavigateUri;
    }

    /// <summary>The link around a caret at <paramref name="offset"/> (its end too: just pasted), or null.</summary>
    Uri? LinkAtOffset(int offset)
    {
        if (offset < 0 || offset > Body.Document.TextLength) return null;
        var docLine = Body.Document.GetLineByOffset(offset);
        var line = Body.TextArea.TextView.GetOrConstructVisualLine(docLine);
        var column = line.GetVisualColumn(offset - docLine.Offset);
        return line.Elements.OfType<VisualLineLinkText>()
            .FirstOrDefault(l => l.VisualColumn <= column && column <= l.VisualColumn + l.VisualLength)?.NavigateUri;
    }

    /// <summary>GRT's SelTextConversion: the selection is converted in place and stays selected, then the text is
    /// written. Text that can't be decoded stays as it is.</summary>
    public void Convert(TextConversion mode)
    {
        int start = Body.SelectionStart, length = Body.SelectionLength;
        if (length == 0 || TextConversions.Apply(mode, Body.Document.GetText(start, length)) is not { } converted) return;
        Body.Document.Replace(start, length, converted);
        Body.Select(start, converted.Length);
        CommitText();
    }

    void OnDrop(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().ToList() ?? [];
        Drop(e.DataTransfer.TryGetText(), files);
        e.Handled = true;
    }

    /// <summary>GRT's DropObject: dropped loads open as files; any other file's path, or dropped text, goes in at the
    /// cursor and is written.</summary>
    public void Drop(string? text, IReadOnlyList<string> files)
    {
        var loads = files.Where(GrtLoadFile.IsLoadPath).ToList();
        if (loads.Count > 0)
        {
            if (TopLevel.GetTopLevel(this)?.DataContext is MainWindowViewModel main)
                _ = main.OpenPathsAsync(loads);
            return;
        }
        var insert = files.Count > 0 ? string.Join("\n", files) : text;
        if (string.IsNullOrEmpty(insert)) return;
        var at = Math.Clamp(Body.CaretOffset, 0, Body.Document.TextLength);
        Body.Document.Insert(at, insert);
        Body.CaretOffset = at + insert.Length;
        CommitText();
    }

    NotePreviewWindow? Preview() =>
        (TopLevel.GetTopLevel(this) as Window)?.OwnedWindows.OfType<NotePreviewWindow>().FirstOrDefault();

    /// <summary>GRT's "Show as doku page": one preview per window, raised and pointed at this note.</summary>
    void OnShowAsDoku(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var preview = Preview();
        if (preview == null)
        {
            preview = new NotePreviewWindow();
            preview.Show(owner);
        }
        else preview.Activate();
        preview.Source = this;
        UpdatePreview();
    }

    void UpdatePreview()
    {
        if (Preview() is { } p && p.Source == this) p.ShowNote(TitleBox.Text ?? "", Body.Text ?? "");
    }
}
