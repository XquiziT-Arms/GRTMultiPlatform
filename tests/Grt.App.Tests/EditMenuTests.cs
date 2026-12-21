// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;
using Avalonia.Input.Platform;

namespace Grt.App.Tests;

/// <summary>Edit ▸ Cut / Copy / Paste / Delete / Select all: routed to the text box that has the
/// focus, disabled when no text box has it.</summary>
public sealed class EditMenuTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtedit-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db;
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;
    readonly MenuItem _edit;

    public EditMenuTests()
    {
        _db = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        _w = new MainWindow(_vm, host: null);
        _w.Show();
        var path = Path.Combine(_dir, "x.grtload");
        File.Copy(Samples.Load(Samples.Ladder), path);
        var doc = _ws.Open(path);
        Pump(() => (_vm.Selected?.Summary.Count ?? 0) > 0);
        _edit = _w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Edit"));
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

    MenuItem Item(string key) => _edit.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get(key));

    static readonly string[] Keys = ["Cmd_Cut", "Cmd_Copy", "Cmd_Paste", "Cmd_EditDelete", "Cmd_SelectAll"];

    /// <summary>Opens Edit as a click does (the press takes the focus from the text box).</summary>
    void OpenEdit()
    {
        var at = _edit.TranslatePoint(new Point(4, 4), _w)!.Value;
        _w.MouseDown(at, MouseButton.Left);
        _w.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(_edit.IsSubMenuOpen);
    }

    Dictionary<string, bool> EnabledOnOpen()
    {
        OpenEdit();
        var enabled = Keys.ToDictionary(k => k, k => Item(k).IsEffectivelyEnabled);
        _edit.Close();
        return enabled;
    }

    void Click(string key)
    {
        OpenEdit();
        Item(key).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        _edit.Close();
        Dispatcher.UIThread.RunJobs();
    }

    (TextBox A, TextBox B) Fields()
    {
        var boxes = _w.GetVisualDescendants<TextBox>().Where(t => t.DataContext is FieldViewModel && !t.IsReadOnly && t.IsEffectivelyVisible).ToList();
        return (boxes[0], boxes[1]);
    }

    [SampleAvaloniaFact]
    public void Menu_HasGrtsItems_InOrder()
    {
        Assert.Equal(new[] { "Cmd_Undo", "Cmd_Redo" }.Concat(Keys).Concat(["Cmd_FindReplace", "Cmd_ContinueSearch"]).Select(Strings.Get),
            _edit.Items.OfType<MenuItem>().Select(m => (string?)m.Header));
    }

    [SampleAvaloniaFact]
    public void NoTextBoxFocused_AllDisabled_AlsoAfterTheFocusLeftOne()
    {
        _w.FocusManager!.Focus(null);
        Assert.All(EnabledOnOpen(), kv => Assert.False(kv.Value, kv.Key));
        var (a, _) = Fields();
        a.Text = "12";
        a.Focus();
        a.SelectAll();
        Assert.True(EnabledOnOpen()["Cmd_Copy"]);
        var tab = (TabItem)_w.FindControl<TabControl>("Tabs")!.ContainerFromIndex(0)!;
        Assert.True(tab.Focus());
        Assert.All(EnabledOnOpen(), kv => Assert.False(kv.Value, kv.Key));
    }

    [SampleAvaloniaFact]
    public void SelectAll_Copy_Paste_GoToTheFocusedBox()
    {
        var (a, b) = Fields();
        a.Text = "12.34";
        a.Focus();
        a.CaretIndex = 0;
        a.ClearSelection();
        var enabled = EnabledOnOpen();
        Assert.False(enabled["Cmd_Cut"]);
        Assert.False(enabled["Cmd_Copy"]);
        Assert.False(enabled["Cmd_EditDelete"]);
        Assert.True(enabled["Cmd_SelectAll"]);

        Click("Cmd_SelectAll");
        Assert.Equal("12.34", a.SelectedText);
        enabled = EnabledOnOpen();
        Assert.True(enabled["Cmd_Cut"]);
        Assert.True(enabled["Cmd_Copy"]);
        Assert.True(enabled["Cmd_EditDelete"]);

        Click("Cmd_Copy");
        Pump(() => _w.Clipboard!.TryGetTextAsync().Result == "12.34");
        Assert.Equal("12.34", _w.Clipboard!.TryGetTextAsync().Result);

        b.Focus();
        b.Text = "";
        Assert.True(EnabledOnOpen()["Cmd_Paste"]);
        Click("Cmd_Paste");
        Pump(() => b.Text == "12.34");
        Assert.Equal("12.34", b.Text);
        Assert.Equal("12.34", a.Text);
        Assert.True(b.IsFocused);
    }

    [SampleAvaloniaFact]
    public void Cut_And_Delete_TakeOutTheSelection()
    {
        var (a, _) = Fields();
        a.Text = "123456";
        a.Focus();
        a.SelectionStart = 1;
        a.SelectionEnd = 3;
        Click("Cmd_Cut");
        Pump(() => a.Text == "1456");
        Assert.Equal("1456", a.Text);
        Assert.Equal("23", _w.Clipboard!.TryGetTextAsync().Result);

        a.SelectionStart = 3;
        a.SelectionEnd = 1;
        Click("Cmd_EditDelete");
        Assert.Equal("16", a.Text);
        Assert.Equal(1, a.CaretIndex);
        Assert.Equal("23", _w.Clipboard!.TryGetTextAsync().Result);
    }

    [SampleAvaloniaFact]
    public void ReadOnlyBox_OnlyCopyAndSelectAll()
    {
        var (ro, _) = Fields();
        ro.Text = "42";
        ro.IsReadOnly = true;
        ro.Focus();
        ro.SelectAll();
        var enabled = EnabledOnOpen();
        Assert.False(enabled["Cmd_Cut"]);
        Assert.True(enabled["Cmd_Copy"]);
        Assert.False(enabled["Cmd_Paste"]);
        Assert.False(enabled["Cmd_EditDelete"]);
        Assert.True(enabled["Cmd_SelectAll"]);
    }
}
