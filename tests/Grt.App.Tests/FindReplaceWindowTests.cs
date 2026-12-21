// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Edit ▸ Find/Replace.. and Continue search.. in the main window: Ctrl+F / F3 work
/// on the text box that had the focus; a replace in a load field is one step of the load's undo.</summary>
public sealed class FindReplaceWindowTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtfind-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db;
    readonly FakeDialogs _dialogs = new();
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public FindReplaceWindowTests()
    {
        _db = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), _dialogs, a => Dispatcher.UIThread.Post(a));
        _w = new MainWindow(_vm, host: null);
        _w.Show();
        var path = Path.Combine(_dir, "x.grtload");
        File.Copy(Samples.Load(Samples.Ladder), path);
        _ws.Open(path);
        Pump(() => (_vm.Selected?.Summary.Count ?? 0) > 0);
    }

    public void Dispose()
    {
        _w.Close();
        _vm.Dispose();
        _db.Dispose();
        _ws.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    static void Pump(Func<bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!until() && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
    }

    static RawInputModifiers Cmd => OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    void CtrlF() { _w.KeyPress(Key.F, Cmd, PhysicalKey.F, "f"); Dispatcher.UIThread.RunJobs(); }
    void F3() { _w.KeyPress(Key.F3, RawInputModifiers.None, PhysicalKey.F3, null); Dispatcher.UIThread.RunJobs(); }

    TextBox Field() => _w.GetVisualDescendants<TextBox>()
        .First(t => t.DataContext is FieldViewModel && !t.IsReadOnly && t.IsEffectivelyVisible);

    MenuItem Edit => _w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Edit"));

    bool FindEnabledOnOpen()
    {
        var at = Edit.TranslatePoint(new Point(4, 4), _w)!.Value;
        _w.MouseDown(at, MouseButton.Left);
        _w.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        var item = Edit.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_FindReplace"));
        var cont = Edit.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_ContinueSearch"));
        Assert.Equal(item.IsEffectivelyEnabled, cont.IsEffectivelyEnabled);
        var enabled = item.IsEffectivelyEnabled;
        Edit.Close();
        return enabled;
    }

    [SampleAvaloniaFact]
    public void Menu_DisabledWithoutATextBox_EnabledWithOne()
    {
        _w.FocusManager!.Focus(null);
        Assert.False(FindEnabledOnOpen());
        Field().Focus();
        Assert.True(FindEnabledOnOpen());
    }

    [SampleAvaloniaFact]
    public async Task CtrlF_OnAField_ReplaceAll_IsOneUndoStepOfTheLoad()
    {
        var box = Field();
        box.Focus();
        var before = box.Text!;
        Assert.False(string.IsNullOrEmpty(before));
        CtrlF();
        var find = Assert.Single(_dialogs.FindReplaces);
        Assert.Same(_vm.Find, find);
        Assert.NotNull(find.Target);
        Assert.False(find.Target!.IsReadOnly);

        _w.FocusManager!.Focus(null);   // the Find window has the focus
        find.FindText = before[..1];
        find.DoReplace = true;
        find.ReplaceText = "9" + before[..1];
        await find.ReplaceAllAsync();
        Pump(() => Field().Text != before);
        Assert.StartsWith("9", Field().Text);
        Assert.True(_vm.Selected!.Document.CanUndo);

        _vm.UndoCommand.Execute(null);
        Pump(() => Field().Text == before);
        Assert.Equal(before, Field().Text);
    }

    [SampleAvaloniaFact]
    public async Task F3_WithoutASearch_OpensTheWindow_ThenFindsNextInTheBox()
    {
        var box = Field();
        box.Focus();
        box.CaretIndex = 0;
        F3();
        var find = Assert.Single(_dialogs.FindReplaces);
        var text = box.Text!;
        find.FindText = text[^1..];
        box.Focus();
        box.CaretIndex = 0;
        F3();
        Pump(() => _dialogs.Infos.Count > 0 || find.Target!.SelectionEnd > 0);
        Assert.Single(_dialogs.FindReplaces);   // no second window
        Assert.Equal(text.Length, find.Target!.SelectionEnd);
        await Task.CompletedTask;
    }

    [SampleAvaloniaFact]
    public void Prefs_GoToTheSession_AndBack()
    {
        _vm.Find.FindText = "seat";
        _vm.Find.UseRegex = true;
        var s = _vm.LastOpen();
        Assert.Equal(("seat", true, false), (s.FindText, s.FindRegEx, s.FindDoReplace));
        var p = new FindPrefs();
        p.Load(s);
        Assert.Equal(("seat", true), (p.FindText, p.Regex));
    }

    [SampleAvaloniaFact]
    public async Task OtherTextBox_ReplaceUsesTheBoxsOwnUndo()
    {
        var box = new TextBox { Text = "ab ab" };
        var w = new Window { Content = box };
        w.Show();
        box.Focus();
        var t = new TextBoxFindTarget(box, 0, 0);
        var vm = new FindReplaceViewModel(_dialogs, new FindPrefs()) { FindText = "ab", DoReplace = true, ReplaceText = "x" };
        vm.SetTarget(t);
        await vm.ReplaceAllAsync();
        Assert.Equal("x x", box.Text);
        box.Undo();
        Assert.Equal("ab ab", box.Text);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void TextBoxTarget_FollowsTheCaret_AfterTheFocusLeft()
    {
        var box = new TextBox { Text = "ab ab ab" };
        var other = new TextBox();
        var w = new Window { Content = new StackPanel { Children = { box, other } } };
        w.Show();
        box.Focus();
        box.SelectionStart = 0;
        box.SelectionEnd = 2;
        var t = new TextBoxFindTarget(box, 0, 2);
        other.Focus();   // the Find window has the focus; the box dropped its selection, the kept one stands
        Assert.Equal((0, 2), (t.SelectionStart, t.SelectionEnd));
        box.CaretIndex = 6;   // the user clicked in the box before, so the caret moved
        Assert.Equal((6, 6), (t.SelectionStart, t.SelectionEnd));
    }

    [SampleAvaloniaFact]
    public void TextEditorTarget_FollowsANewSelection_AfterTheFocusLeft()
    {
        var editor = new AvaloniaEdit.TextEditor { Text = "beta x beta y beta" };
        var other = new TextBox();
        var w = new Window { Content = new StackPanel { Children = { editor, other } } };
        w.Show();
        editor.Focus();
        var t = new TextEditorFindTarget(editor, 0, 0);
        t.Select(0, 4);
        other.Focus();
        Assert.Equal((0, 4), (t.SelectionStart, t.SelectionEnd));
        editor.Select(14, 4);   // the user selected the last "beta" without the editor keeping the focus
        Assert.Equal((14, 18), (t.SelectionStart, t.SelectionEnd));
        w.Close();
    }

    [SampleAvaloniaFact]
    public void FindWindow_IsReownedToTheActiveMainWindow()
    {
        var a = new Window();
        var b = new Window();
        a.Show();
        b.Show();
        var owner = a;
        var d = new Grt.App.Services.Dialogs(() => owner);
        var vm = new FindReplaceViewModel(_dialogs, new FindPrefs());
        d.ShowFindReplace(vm);
        var first = Assert.Single(a.OwnedWindows);
        owner = b;
        d.ShowFindReplace(vm);
        Assert.DoesNotContain(a.OwnedWindows, o => o.IsVisible);
        Assert.Single(b.OwnedWindows, o => o.IsVisible);
        a.Close();   // closing the old owner leaves Find open
        Assert.True(b.OwnedWindows.Single(o => o.IsVisible).IsVisible);
        b.Close();
    }
}
