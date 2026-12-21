// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.Media;
using AvaloniaEdit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using TestSupport;
using Xunit;
using Avalonia.Input.Platform;

namespace Grt.App.Tests;

/// <summary>GRT's note tab: editable title and text, its right-click menu, drop, Find and "Open as a help
/// page".</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class NoteTabTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _dir = Directory.CreateTempSubdirectory("grtnote-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public NoteTabTests()
    {
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), _dialogs, a => Dispatcher.UIThread.Post(a));
        _w = new MainWindow(_vm, host: null);
        _w.Show();
        _ws.Open(AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(_dir, "a.grtload")));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (_vm.Tabs.Count < 1 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Pump();
        ResultTabs.SelectedIndex = 1;   // My Note
        Pump();
    }

    public void Dispose() { _w.Close(); _vm.Dispose(); _ws.Dispose(); _db.Dispose(); Directory.Delete(_dir, true); }

    static void Pump()
    {
        for (var i = 0; i < 20; i++) Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Runs the dispatcher until <paramref name="until"/> holds (the headless clipboard works on the thread
    /// pool, so on a busy machine a few runs aren't enough); fails after 30 s.</summary>
    static void Pump(Func<bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!until())
        {
            Assert.True(DateTime.UtcNow < deadline, "timed out waiting");
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    void Key(PhysicalKey key)
    {
        _w.KeyPressQwerty(key, RawInputModifiers.None);
        _w.KeyReleaseQwerty(key, RawInputModifiers.None);
        Pump();
    }

    TabControl ResultTabs => _w.GetVisualDescendants<TabControl>().Single(t => t.Name == "ResultTabs");
    DocumentViewModel Doc => _vm.Selected!;
    NoteTabView View => _w.GetVisualDescendants<NoteTabView>().Single(v => v.IsEffectivelyVisible);
    TextEditor Body => View.Body;
    TextBox Title => View.TitleBox;
    NoteTab Stored => LoadAppendix.Read(Doc.Document).OfType<NoteTab>().First();
    string StoredText => Stored.Text.Replace("\r\n", "\n");

    void LeaveTheNote()
    {
        ResultTabs.SelectedIndex = 0;
        Pump();
        ResultTabs.SelectedIndex = 1;
        Pump();
    }

    [SampleAvaloniaFact]
    public void Text_IsEditable_AndShowsTheStoredText()
    {
        Assert.False(Body.IsReadOnly);
        Assert.True(Body.WordWrap);
        Assert.False(Body.Options.ConvertTabsToSpaces);   // Tab types a tab
        Assert.Equal(StoredText, Body.Text);
    }

    [SampleAvaloniaFact]
    public void Typing_ThenLeaving_WritesTheText_WithCrlf_AsOneUndoStep()
    {
        var old = Stored.Text;
        Body.Focus();
        Body.SelectAll();
        _w.KeyTextInput("line 1");
        Key(PhysicalKey.Enter);
        _w.KeyTextInput("line 2");
        Pump();
        Assert.Equal(old, Stored.Text);   // nothing written while typing
        LeaveTheNote();
        Assert.Equal("line 1\r\nline 2", Stored.Text);
        Doc.Document.Undo();
        Pump();
        Assert.Equal(old, Stored.Text);
        Assert.Equal(old.Replace("\r\n", "\n"), Body.Text);   // the box follows the undo
        Assert.False(Doc.Document.CanUndo);
    }

    [SampleAvaloniaFact]
    public void Typing_ThenGoingStraightToAnotherNote_WritesTheFirstNote()
    {
        Doc.AddMenuItems()[0]!.Command!.Execute(null);   // a second note, selected
        Pump();
        var second = ResultTabs.SelectedIndex;
        ResultTabs.SelectedIndex = 1;
        Pump();
        Body.Focus();
        Body.SelectAll();
        _w.KeyTextInput("first");
        Pump();
        ResultTabs.SelectedIndex = second;
        Pump();
        var notes = LoadAppendix.Read(Doc.Document).OfType<NoteTab>().ToList();
        Assert.Equal("first", notes[0].Text);
        Assert.Equal("", notes[^1].Text);
        Assert.Equal("", Body.Text);
    }

    [SampleAvaloniaFact]
    public void Leaving_WithoutAChange_WritesNothing()
    {
        Body.Focus();
        LeaveTheNote();
        Assert.False(Doc.Document.CanUndo);
    }

    [SampleAvaloniaFact]
    public void TitleBox_EnterRenames_TheTabLabelFollows_EscPutsItBack()
    {
        Title.Focus();
        Title.SelectAll();
        _w.KeyTextInput("Seating");
        Key(PhysicalKey.Enter);
        Assert.Equal("Seating", Stored.Title);
        Assert.Contains(ResultTabs.GetVisualDescendants<TextBlock>(), t => t.Text == "Seat..");
        Title.SelectAll();
        _w.KeyTextInput("Other");
        Key(PhysicalKey.Escape);
        Assert.Equal("Seating", Title.Text);
        Doc.Document.Undo();
        Pump();
        Assert.Equal("My Note", Title.Text);
    }

    [SampleAvaloniaFact]
    public void AddNote_IsEnabled_AddsANoteTitledNote_AndSelectsIt()
    {
        var add = Doc.AddMenuItems()[0]!;
        Assert.Equal("Add Note", add.Header);
        Assert.True(add.IsEnabled);
        add.Command!.Execute(null);
        Pump();
        var last = LoadAppendix.Read(Doc.Document).Last();
        var note = Assert.IsType<NoteTab>(last);
        Assert.Equal(("Note", ""), (note.Title, note.Text));
        Assert.Equal(Doc.AppendixTabs.Count, ResultTabs.SelectedIndex);
        Assert.Equal("", Body.Text);
        Assert.Equal("Note", Title.Text);
    }

    ContextMenu OpenMenu()
    {
        Body.RaiseEvent(new ContextRequestedEventArgs());   // what a right-click raises
        Pump();
        var menu = Body.ContextMenu!;
        Assert.True(menu.IsOpen);
        return menu;
    }

    static List<string> Headers(ContextMenu m) => m.Items.Select(i => i is MenuItem mi ? AltText.Plain(mi.Header) : "-").ToList();

    [SampleAvaloniaFact]
    public void Menu_WithoutASelection_IsEditAndFind()
    {
        Body.Focus();
        Body.Select(0, 0);
        var menu = OpenMenu();
        Assert.Equal(["Cut", "Copy", "Paste", "Delete", "-", "Select all", "-", "Find/Replace…"], Headers(menu));
        var items = menu.Items.OfType<MenuItem>().ToList();
        Assert.False(items[0].IsEnabled);   // Cut needs a selection
        Assert.False(items[1].IsEnabled);
        Assert.False(items[3].IsEnabled);
        Assert.True(items[4].IsEnabled);    // Select all
        menu.Close();
    }

    [SampleAvaloniaFact]
    public void Menu_WithASelection_AddsTheConversions_InGrtsGroups()
    {
        Body.Focus();
        Body.Select(0, 2);
        var menu = OpenMenu();
        Assert.Equal(["Cut", "Copy", "Paste", "Delete", "-", "Select all",
            "-", "All upper case", "All lower case", "All title case",
            "-", "Base64 encode", "Base64 decode", "-", "URL encode", "URL decode", "-", "Hex encode", "Hex decode",
            "-", "Find/Replace…"], Headers(menu));
        Assert.True(menu.Items.OfType<MenuItem>().First().IsEnabled);
        menu.Close();
    }

    [SampleAvaloniaFact]
    public void Conversion_ReplacesTheSelectionOnly_AndWritesIt()
    {
        Body.Focus();
        Body.Text = "seated 10 thou";
        Body.Select(0, 6);
        var menu = OpenMenu();
        menu.Items.OfType<MenuItem>().Single(i => (string)i.Header! == "All upper case").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Pump();
        Assert.Equal("SEATED 10 thou", Body.Text);
        Assert.Equal("SEATED", Body.SelectedText);
        Assert.Equal("SEATED 10 thou", StoredText);
        menu.Close();
    }

    [SampleAvaloniaFact]
    public void Menu_OnTextWithCrlf_StillConvertsTheSelection()
    {
        // Enter on Windows types CRLF. Opening the menu takes the focus, which writes the text: the selection must stay.
        Body.Focus();
        Body.Text = "aa\r\nbb\r\ncc dd";
        Body.Select(11, 2);
        var menu = OpenMenu();
        try
        {
            Title.Focus();   // the box is left with the menu open, and its text written
            Pump();
            Assert.False(Body.IsKeyboardFocusWithin);
            var upper = menu.Items.OfType<MenuItem>().Single(i => (string)i.Header! == "All upper case");
            upper.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Pump();
        }
        finally
        {
            menu.Close();
            Pump();
        }
        Assert.Equal("aa\nbb\ncc DD", StoredText);
    }

    [SampleAvaloniaFact]
    public void Menu_CutThenPaste_GoThroughTheClipboard()
    {
        Body.Focus();
        Body.Text = "seated 10 thou";
        Body.Select(7, 3);
        var menu = OpenMenu();
        Title.Focus();   // as if the menu had taken the focus
        Pump();
        menu.Items.OfType<MenuItem>().Single(i => AltText.Plain(i.Header) == "Cut").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Close();
        Pump();
        Assert.Equal("seated thou", Body.Text);
        // the headless clipboard sets and gets on the thread pool (and the editor's Cut doesn't wait for it)
        Pump(() => _w.Clipboard!.TryGetTextAsync().Result == "10 ");
        Assert.Equal("10 ", _w.Clipboard!.TryGetTextAsync().Result);
        Body.CaretOffset = 0;
        menu = OpenMenu();
        Title.Focus();
        Pump();
        menu.Items.OfType<MenuItem>().Single(i => AltText.Plain(i.Header) == "Paste").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Close();
        Pump(() => Body.Text != "seated thou");   // the editor's Paste awaits the clipboard
        Assert.Equal("10 seated thou", Body.Text);
        menu = OpenMenu();
        Title.Focus();
        Pump();
        menu.Items.OfType<MenuItem>().Single(i => AltText.Plain(i.Header) == "Select all").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Close();
        Pump();
        Assert.Equal("10 seated thou", Body.SelectedText);
    }

    [SampleAvaloniaFact]
    public void Base64Encode_OfALongSelection_LeavesTheEncodedTextSelected()
    {
        Body.Focus();
        Body.Text = new string('x', 60);
        Body.SelectAll();
        View.Convert(TextConversion.Base64Encode);
        Pump();
        Assert.Equal(TextConversions.Apply(TextConversion.Base64Encode, new string('x', 60)), Body.SelectedText);
    }

    [SampleAvaloniaFact]
    public void Conversion_OfBadInput_LeavesTheSelection()
    {
        Body.Focus();
        Body.Text = "zz";
        Body.SelectAll();
        View.Convert(TextConversion.HexDecode);
        Pump();
        Assert.Equal("zz", Body.Text);
    }

    [SampleAvaloniaFact]
    public void DroppedText_IsInsertedAtTheCursor_AndWritten()
    {
        Body.Text = "ab";
        Body.CaretOffset = 1;
        View.Drop(text: "X", files: []);
        Pump();
        Assert.Equal("aXb", Body.Text);
        Assert.Equal("aXb", StoredText);
    }

    [SampleAvaloniaFact]
    public void DroppedFile_ThatIsNotALoad_InsertsItsPath()
    {
        Body.Text = "";
        var path = Path.Combine(_dir, "target.png");
        View.Drop(text: null, files: [path]);
        Pump();
        Assert.Equal(path, StoredText);
    }

    [SampleAvaloniaFact]
    public void DroppedLoad_OpensIt_TheNoteStays()
    {
        var old = Stored.Text;
        var load = Path.Combine(_dir, "b.grtload");
        File.Copy(Samples.Load(Samples.Ladder), load);
        View.Drop(text: null, files: [load]);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (_vm.Tabs.Count < 2 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, _vm.Tabs.Count);
        Assert.Equal(old, LoadAppendix.Read(_vm.Tabs[0].Document).OfType<NoteTab>().First().Text);
    }

    [SampleAvaloniaFact]
    public async Task FindReplace_InTheNote_WritesIt()
    {
        Body.Text = "seated seated";
        Body.Focus();
        var t = new TextEditorFindTarget(Body, 0, 0);
        Assert.False(t.IsReadOnly);
        var find = new FindReplaceViewModel(_dialogs, new FindPrefs()) { FindText = "seated", DoReplace = true, ReplaceText = "x" };
        find.SetTarget(t);
        _w.FocusManager!.Focus(null);   // the Find window has the focus
        Pump();
        await find.ReplaceAllAsync();
        Pump();
        Assert.Equal("x x", StoredText);
    }

    [SampleAvaloniaFact]
    public void ShowAsDoku_OpensOnePreview_WithTheTitleAsHeading_AndFollowsTyping()
    {
        Assert.True(View.ShowAsDoku.IsEnabled);
        View.ShowAsDoku.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump();
        var preview = Assert.Single(_w.OwnedWindows.OfType<NotePreviewWindow>());
        var heading = Assert.IsType<DokuHeading>(preview.Blocks[0]);
        Assert.Equal("My Note", string.Concat(heading.Inlines.OfType<DokuText>().Select(t => t.Text)));
        Body.Focus();
        Body.Text = "**bold** text";
        Pump();
        Assert.Contains(preview.Blocks.OfType<DokuParagraph>().SelectMany(p => p.Inlines).OfType<DokuText>(),
            t => t.Text == "bold" && t.Style.HasFlag(InlineStyle.Bold));
        View.ShowAsDoku.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump();
        Assert.Same(preview, Assert.Single(_w.OwnedWindows.OfType<NotePreviewWindow>()));
        preview.Close();
    }

    static Color Dark(string key) => Color.Parse(PresetColours.DefaultDark.Hex(key));

    /// <summary>The foreground of the text at <paramref name="offset"/> in line 1, as the editor draws it.</summary>
    Color ColourAt(int offset)
    {
        var view = Body.TextArea.TextView;
        view.EnsureVisualLines();
        var line = view.GetVisualLine(1)!;
        var element = line.Elements.First(e => e.RelativeTextOffset <= offset && offset < e.RelativeTextOffset + e.DocumentLength);
        return Assert.IsAssignableFrom<ISolidColorBrush>(element.TextRunProperties.ForegroundBrush).Color;
    }

    [SampleAvaloniaFact]
    public void Numbers_AreColoured_WholeAndDecimalApart_InTheDokuCodeColours()
    {
        Body.Text = "load 42 at 2.65 in";
        Pump();
        Assert.Equal(Dark("color_doku_code_number"), ColourAt(5));    // 42
        Assert.Equal(Dark("color_doku_code_float"), ColourAt(11));   // 2.65
        Assert.Equal(ColourAt(12), ColourAt(14));             // the point and the digits after it
        Assert.NotEqual(ColourAt(5), ColourAt(0));            // words keep the text colour
    }

    [SampleAvaloniaFact]
    public void NumberColours_FollowTheLightPreset()
    {
        Body.Text = "42 2.65";
        try
        {
            ViewLook.Current.Light = true;
            Pump();
            Assert.Equal(Color.Parse(PresetColours.Default.Hex("color_doku_code_number")), ColourAt(0));
            Assert.Equal(Color.Parse(PresetColours.Default.Hex("color_doku_code_float")), ColourAt(3));
        }
        finally { ViewLook.Current.Light = false; }
        Pump();
        Assert.Equal(Dark("color_doku_code_number"), ColourAt(0));
    }

    /// <summary>A pasted URL was AvaloniaEdit's own pure blue, hard to read on the dark note. It is the
    /// theme's link colour (as a help page's links), in the light preset too, and its digits stay link coloured.</summary>
    [SampleAvaloniaFact]
    public void PastedUrl_IsDrawnInTheThemesLinkColour()
    {
        const string url = "https://www.youtube.com/watch?v=ab12cd34&t=120";
        Body.Text = "see " + url;
        Pump();
        Assert.Equal(ThemeTests.Brush("GrtLink"), ColourAt(4));
        Assert.Equal(ColourAt(4), ColourAt(4 + url.IndexOf("12", StringComparison.Ordinal)));   // not a number colour
        Assert.Equal(ColourAt(4), ColourAt(4 + url.IndexOf("120", StringComparison.Ordinal)));
        try
        {
            ViewLook.Current.Light = true;
            Pump();
            Assert.Equal(Color.Parse("#1A5FB4"), ColourAt(4));   // AppLook's light GrtLink
        }
        finally { ViewLook.Current.Light = false; }
        Pump();
        Assert.Equal(ThemeTests.Brush("GrtLink"), ColourAt(4));
    }

    /// <summary>The window point over the text at <paramref name="column"/> (0-based) of line 1.</summary>
    Point AtColumn(int column)
    {
        var view = Body.TextArea.TextView;
        view.EnsureVisualLines();
        var p = view.GetVisualPosition(new TextViewPosition(1, column + 1), AvaloniaEdit.Rendering.VisualYPosition.LineMiddle)
            - view.ScrollOffset + new Vector(2, 0);
        return view.TranslatePoint(p, _w)!.Value;
    }

    void Click(Point p, RawInputModifiers mods = RawInputModifiers.None)
    {
        _w.MouseDown(p, MouseButton.Left, mods);
        _w.MouseUp(p, MouseButton.Left, mods);
        Pump();
    }

    [SampleAvaloniaFact]
    public void LeftClickOnALink_OpensItInTheBrowser_AndTheMenuOffersIt()
    {
        const string url = "https://www.youtube.com/watch?v=ab12cd34&t=120";
        var opened = new List<Uri>();
        View.OpenLink = u => { opened.Add(u); return Task.CompletedTask; };
        Body.Text = "see " + url + " for the load";
        Pump();
        Click(AtColumn(1));   // "see": no link
        Assert.Empty(opened);
        Click(AtColumn(4 + 10));
        Assert.Equal([new Uri(url)], opened);
        Click(AtColumn(4 + 10), RawInputModifiers.Shift);   // Shift-click selects
        Assert.Single(opened);

        Body.Select(0, 0);
        Body.CaretOffset = 4 + url.Length;   // just after a pasted link
        var menu = OpenMenu();
        Assert.Equal(["Open link", "-", "Cut"], Headers(menu).Take(3));
        menu.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Pump();
        Assert.Equal(2, opened.Count);
        Assert.Equal(new Uri(url), opened[1]);
        menu.Close();
        Pump();

        Body.CaretOffset = 1;
        menu = OpenMenu();
        Assert.Equal("Cut", Headers(menu)[0]);   // no link at the caret: no Open link
        menu.Close();
    }

    [SampleAvaloniaFact]
    public void Typing_KeepsTheNumbersColoured()
    {
        Body.Text = "";
        Body.Focus();
        _w.KeyTextInput("at 1.5");
        Pump();
        Assert.Equal(Dark("color_doku_code_float"), ColourAt(3));
    }

    [SampleAvaloniaFact]
    public void CtrlZ_InTheNote_IsTheEditorsOwnUndo()
    {
        Body.Focus();
        _w.KeyTextInput("x");
        Pump();
        var typed = Body.Text;
        _w.KeyPressQwerty(PhysicalKey.Z, OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control);
        _w.KeyReleaseQwerty(PhysicalKey.Z, OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control);
        Pump();
        Assert.NotEqual(typed, Body.Text);
        Assert.False(Doc.Document.CanUndo);
    }

    [SampleAvaloniaFact]
    public void EditMenu_WorksOnTheNote()
    {
        Body.Text = "123456";
        Body.Focus();
        Body.Select(1, 2);
        var edit = _w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Edit"));
        MenuItem Item(string key) => edit.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get(key));
        var at = edit.TranslatePoint(new Point(4, 4), _w)!.Value;   // a click takes the focus from the note
        _w.MouseDown(at, MouseButton.Left);
        _w.MouseUp(at, MouseButton.Left);
        Pump();
        Assert.True(edit.IsSubMenuOpen);
        Assert.True(Item("Cmd_Cut").IsEffectivelyEnabled);
        Assert.True(Item("Cmd_FindReplace").IsEffectivelyEnabled);
        Item("Cmd_EditDelete").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        edit.Close();
        Pump();
        Assert.Equal("1456", Body.Text);
    }

    [SampleAvaloniaFact]
    public void PreviewText_IsTheTitleAsALevel3Heading_ThenTheText() =>
        Assert.Equal("====My Note====\nline", NotePreviewWindow.DokuText("My Note", "line"));

    /// <summary>A note view or results view taken off screen stops following its note or document (one that outlives
    /// it, a re-templated tab or another project, doesn't keep it alive); shown again, it catches up.</summary>
    [SampleAvaloniaFact]
    public void RemovedViews_StopFollowing_AndCatchUpWhenShownAgain()
    {
        var note = Doc.AppendixTabs.OfType<NoteTabViewModel>().First();
        var host = new Window { Width = 800, Height = 600 };
        host.Show();
        var noteView = new NoteTabView { DataContext = note };
        var results = new ResultsView { DataContext = Doc };
        var tabs = results.FindControl<TabControl>("ResultTabs")!;
        var panel = new StackPanel();
        host.Content = panel;
        panel.Children.Add(noteView);
        panel.Children.Add(results);
        Pump();
        var (text, title, count) = (noteView.Body.Text, noteView.TitleBox.Text, tabs.ItemCount);
        panel.Children.Clear();
        Pump();
        note.CommitText("changed away");
        Pump(() => note.Text == "changed away");
        note.CommitTitle("Away");
        Pump(() => note.Title == "Away");
        Doc.AddNoteTabCommand.Execute(null);
        Pump(() => Doc.AppendixTabs.Count + 2 > count);
        Pump();
        Assert.Equal("changed away", note.Text);
        Assert.Equal((text, title, count), (noteView.Body.Text, noteView.TitleBox.Text, tabs.ItemCount));
        panel.Children.Add(noteView);
        panel.Children.Add(results);
        Pump();
        Assert.Equal("changed away", note.Text);
        Assert.Same(note, noteView.DataContext);
        Assert.Equal("changed away", NoteTabViewModel.Lines(noteView.Body.Text ?? ""));
        Assert.Equal("Away", noteView.TitleBox.Text);
        Assert.Equal(Doc.AppendixTabs.Count + 2, tabs.ItemCount);
        Assert.Same(Doc.AppendixTabs[^1], ((TabItem)tabs.Items[^2]!).Content);
        host.Close();
    }
}
