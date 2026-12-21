// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Cartridge Designer's window: tabs and rows, a typed value reaching the drawing, the message bar,
/// the unsaved-changes question on close.</summary>
public sealed class CartridgeDesignerWindowTests : IDisposable
{
    readonly FakeDialogs _dialogs = new();
    readonly CartridgeDesignerViewModel _vm;
    readonly CartridgeDesignerWindow _w;

    /// <summary>8 x 57 IS with its chamber (the drawing test's values, the chamber a little larger).</summary>
    static UserEntry Mauser()
    {
        var e = DbEntry.Blank("caliber");
        foreach (var (n, v) in new[]
                 {
                     ("cipname", "8 x 57 IS"), ("standard", "CIP"), ("L1", "46.2"), ("L2", "48.9"), ("L3", "57"), ("L6", "82"),
                     ("R", "1.3"), ("R1", "11.95"), ("E", "3.19"), ("E1", "10.5"), ("Emin", "0.9"), ("beta", "45"),
                     ("P1", "11.94"), ("P2", "10.95"), ("H1", "9.08"), ("H2", "9.08"), ("G1", "8.22"), ("f", "0.3"),
                     ("M", "25"), ("S", "62.01"), ("Pmax", "3900"), ("alpha", "40"),
                     ("c_L1", "46.3"), ("c_L2", "49.0"), ("c_L3", "57.1"), ("c_R1", "12.0"), ("c_P1", "12.0"),
                     ("c_P2", "11.0"), ("c_H1", "9.12"), ("c_H2", "9.12"), ("c_G1", "8.22"), ("c_alpha", "40"),
                 })
            e = e.With(n, v);
        return e;
    }

    public CartridgeDesignerWindowTests()
    {
        _vm = new CartridgeDesignerViewModel(new CaliberDesign(Mauser()), _dialogs, () => UnitSet.Metric, null, null);
        _w = new CartridgeDesignerWindow { DataContext = _vm, Width = 1280, Height = 860 };
        _w.Show();
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose()
    {
        if (!_w.IsVisible) return;
        _dialogs.CaliberChanged.Enqueue(SaveChoice.Discard);
        _w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    T Get<T>(string name) where T : Control => _w.FindControl<T>(name)!;

    TextBox Box(string label) =>
        _w.GetVisualDescendants().OfType<Grid>().First(g => g.DataContext is CaliberRowViewModel { IsGroup: false } r && r.Label == label)
            .GetVisualDescendants().OfType<TextBox>().Single();

    void ShowTab(int i)
    {
        Get<TabControl>("Tabs").SelectedIndex = i;
        Dispatcher.UIThread.RunJobs();
    }

    [SampleAvaloniaFact]
    public void Opens_TitleTabsRowsAndDrawing()
    {
        Assert.Equal("Cartridge Designer - 8 x 57 IS", _w.Title);
        Assert.Equal(Strings.Get("Cd_InfoFile"), Get<TextBlock>("InfoText").Text);
        Assert.Equal(["General", "Cartridge", "Chamber"],
            Get<TabControl>("Tabs").Items.OfType<TabItem>().Select(t => (string?)t.Header));
        Assert.Equal("8 x 57 IS", Box(Strings.Get("Cd_F_cipname")).Text);
        Assert.Contains(_w.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Pressures, Energy");
        ShowTab(1);
        Assert.Equal("57.00", Box("L3").Text);
        Assert.Same(_vm.Document, Get<CartridgeDrawingView>("Drawing").Document);
        Assert.Equal("doku:cartridgedesigner", Help.Topic(_w));
    }

    [SampleAvaloniaFact]
    public void TypedValue_CommitsOnFocusLoss_MarksTitleAndDrawing()
    {
        ShowTab(1);
        var box = Box("L3");
        box.Focus();
        box.Text = "58";
        Box("L2").Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("58", _vm.Design.Get("L3"));
        Assert.Equal("58", Get<CartridgeDrawingView>("Drawing").Document!.GetVar("caliberfile", "L3"));
        Assert.EndsWith("*", _w.Title);
        Assert.True(Get<MenuItem>("UndoItem").Command!.CanExecute(null));
    }

    /// <summary>A text row with its … editor (Datasheet URL, Description) takes the free unit column as
    /// well, as Gordon's value runs to the pane's edge; the … button stays clear of the box.</summary>
    [SampleAvaloniaFact]
    public void EditorRows_TakeTheUnitColumn_AndTheButtonStaysClear()
    {
        var plain = Box(Strings.Get("Cd_F_cby"));
        foreach (var key in new[] { "Cd_F_cippdf", "Cd_F_descr" })
        {
            var box = Box(Strings.Get(key));
            Assert.True(box.Bounds.Width > plain.Bounds.Width + 50, key);
            var button = box.GetVisualParent<Grid>()!.Children.OfType<Button>().Single(b => b.IsVisible && (string?)b.Content == "…");
            Assert.True(box.Bounds.Right <= button.Bounds.Left, key);
        }
    }

    /// <summary>Save from the menu or its shortcut takes no focus: a value still being typed is stored first.</summary>
    [SampleAvaloniaFact]
    public async Task Save_WhileTyping_SavesTheTypedValue()
    {
        ShowTab(1);
        var box = Box("L3");
        box.Focus();
        box.Text = "58";
        var path = Path.Combine(Path.GetTempPath(), $"grt-cd-{Guid.NewGuid():N}.caliber");
        try
        {
            _dialogs.CaliberSaves.Enqueue(path);
            await _vm.SaveCommand.ExecuteAsync(null);
            Assert.Equal("58", _vm.Design.Get("L3"));
            Assert.Contains("58", File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }

    /// <summary>Closing while a value is still being typed asks about it like any other change.</summary>
    [SampleAvaloniaFact]
    public void Close_WhileTyping_Asks()
    {
        ShowTab(1);
        var box = Box("L3");
        box.Focus();
        box.Text = "58";
        _w.Close();   // default answer: Cancel
        Dispatcher.UIThread.RunJobs();
        Assert.True(_w.IsVisible);
        Assert.Single(_dialogs.Asked);
    }

    [SampleAvaloniaFact]
    public void FocusedMarkedRow_ShowsItsMessage()
    {
        ShowTab(1);
        var box = Box("L2");
        box.Focus();
        box.Text = "60";   // L2 > L3
        Box("L3").Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("L3: Invalid input value. (L2 > L3)", Get<TextBlock>("MessageText").Text);
    }

    /// <summary>A ruler after L3's unit, none after an angle's; a click stores the value still being
    /// typed and shows the field in its next unit.</summary>
    [AvaloniaFact]
    public void Ruler_ShownButOnAngles_ClickChangesThatFieldsUnit()
    {
        ShowTab(1);
        Button? Ruler(string column) =>
            _w.GetVisualDescendants().OfType<Grid>().First(g => g.DataContext is CaliberRowViewModel { Field.Column: var c } && c == column)
                .GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("ruler") && b.IsVisible);
        Assert.NotNull(Ruler("L3"));
        Assert.Null(Ruler("alpha"));
        Assert.False(Ruler("L3")!.IsTabStop);
        var box = Box("L3");
        box.Focus();
        box.Text = "58";
        Ruler("L3")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("58", _vm.Design.Get("L3"));
        Assert.Equal("2.2835", Box("L3").Text);   // 58 mm in inches, four decimals
        Assert.Equal("48.90", Box("L2").Text);    // the other fields keep their unit
    }

    [AvaloniaFact]
    public void Close_WithChanges_AsksAndCancelKeepsItOpen()
    {
        _vm.Design.Set("L3", "58");
        _w.Close();   // default answer: Cancel
        Dispatcher.UIThread.RunJobs();
        Assert.True(_w.IsVisible);
        Assert.Single(_dialogs.Asked);
        _dialogs.CaliberChanged.Enqueue(SaveChoice.Discard);
        _w.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(_w.IsVisible);
    }

    /// <summary>Visual check against GRT's cartridge-designer-tab2.png: with GRT_CAPTURE_DIR set, writes the window
    /// on the Cartridge tab as a PNG.</summary>
    [AvaloniaFact]
    public void Capture_CartridgeDesigner_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        ShowTab(1);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        _w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-cartridgedesigner.png"), PngBitmapEncoderOptions.Default);
    }

    CartridgeDrawingView Drawing => Get<CartridgeDrawingView>("Drawing");

    void Render()   // a tick first, so a redraw still pending from an earlier frame goes through before the capture
    {
        Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        _w.CaptureRenderedFrame();
    }

    [SampleAvaloniaFact]
    public void Picker_SwitchesTheDrawing_AndARowKeepsThePick()
    {
        var picker = Get<ComboBox>("DrawingPicker");
        Assert.Equal(["Cartridge", "Chamber", "Cartridge + Chamber"],
            picker.Items.OfType<ComboBoxItem>().Select(i => (string?)i.Content));
        Assert.Equal(DrawingKind.CartridgeChamber, Drawing.Kind);   // GRT's designer: both on the CAD sheet
        Assert.NotNull(Drawing.SheetPicture!.Chamber.Geometry);
        picker.SelectedIndex = 1;
        Render();
        Assert.Equal(DrawingKind.Chamber, Drawing.Kind);
        Assert.NotNull(Drawing.Picture!.Geometry);
        ShowTab(1);
        Box("L3").Focus();   // The Cartridge tab shows the cartridge; the picker waits for General
        Render();
        Assert.Equal(DrawingKind.Cartridge, Drawing.Kind);
        Assert.False(picker.IsEnabled);
        ShowTab(2);
        Render();
        Assert.Equal(DrawingKind.Chamber, Drawing.Kind);
        ShowTab(0);
        Render();
        Assert.Equal(DrawingKind.Chamber, Drawing.Kind);
        Assert.True(picker.IsEnabled);
    }

    /// <summary>The Datasheet URL and Description/Note rows have a button that opens the text window.</summary>
    [SampleAvaloniaFact]
    public void LongTextRows_HaveAnEditButton()
    {
        Button Edit(string label) =>
            _w.GetVisualDescendants().OfType<Grid>().First(g => g.DataContext is CaliberRowViewModel { IsGroup: false } r && r.Label == label)
                .GetVisualDescendants().OfType<Button>().Single(b => !b.Classes.Contains("ruler"));
        Assert.True(Edit("Description/Note").IsEffectivelyVisible);
        Assert.True(Edit("Datasheet URL").IsEffectivelyVisible);
        Assert.False(Edit("Name/Designation").IsVisible);
        _dialogs.TextAnswers.Enqueue("my notes");
        Edit("Description/Note").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("my notes", Box("Description/Note").Text);
    }

    [SampleAvaloniaFact]
    public void FocusedRow_FramesItsDimension()
    {
        ShowTab(1);
        Box("L3").Focus();
        Render();
        Assert.Equal("L3", Drawing.SelectedColumn);
        Assert.Equal(2, Drawing.LinkFrames.Count);
    }

    /// <summary>GRT shows the selected row as a bar; it stays when the focus moves on, and moves with the
    /// selection.</summary>
    [SampleAvaloniaFact]
    public void SelectedRow_IsMarked_UntilAnotherIsSelected()
    {
        ShowTab(1);
        Grid Row(string label) => (Grid)Box(label).Parent!;
        Box("L3").Focus();
        Render();
        Assert.Contains("selected", Row("L3").Classes);
        Get<ComboBox>("DrawingPicker").Focus();
        Render();
        Assert.Contains("selected", Row("L3").Classes);
        Box("L6").Focus();
        Render();
        Assert.DoesNotContain("selected", Row("L3").Classes);
        Assert.Contains("selected", Row("L6").Classes);
    }

    [SampleAvaloniaFact]
    public void FocusedAngleRow_FramesItsArc()
    {
        ShowTab(1);
        Box("alpha").Focus();
        Render();
        Assert.Equal("alpha", Drawing.SelectedColumn);
        var area = Drawing.Labels.First(l => l.Column == "alpha").Area;
        Assert.Equal([area, area.Inflate(1)], Drawing.LinkFrames.Select(f => f.Rect));
    }

    [SampleAvaloniaFact]
    public void ClickedAngleLabel_SelectsItsRow()
    {
        var label = Drawing.Labels.First(l => l.Column == "beta").Box;
        var at = Drawing.TranslatePoint(new Point(label.X + label.Width / 2, label.Y + label.Height / 2), _w)!.Value;
        _w.MouseDown(at, MouseButton.Left);
        _w.MouseUp(at, MouseButton.Left);
        Render();
        Assert.Equal("beta", _vm.SelectedRow?.Field?.Column);
        Assert.True(Box("beta").IsFocused);
        Assert.Equal((0, Box("beta").Text!.Length), Selection(Box("beta")));
    }

    [SampleAvaloniaFact]
    public void ClickedLabel_SelectsItsTabRowAndField()
    {
        Get<ComboBox>("DrawingPicker").SelectedIndex = 1;
        Render();
        var label = Drawing.Labels.First(l => l.Column == "c_H1").Box;
        var at = Drawing.TranslatePoint(new Point(label.X + label.Width / 2, label.Y + label.Height / 2), _w)!.Value;
        _w.MouseDown(at, MouseButton.Left);
        _w.MouseUp(at, MouseButton.Left);
        Render();
        Assert.Equal(2, Get<TabControl>("Tabs").SelectedIndex);
        Assert.Equal("c_H1", _vm.SelectedRow?.Field?.Column);
        Assert.True(Box("H1").IsFocused);
        Assert.Equal("c_H1", Drawing.SelectedColumn);
    }

    void PressEnter()
    {
        _w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        _w.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    static (int, int) Selection(TextBox box) =>
        (Math.Min(box.SelectionStart, box.SelectionEnd), Math.Max(box.SelectionStart, box.SelectionEnd));

    /// <summary>As in the main window's fields, a click selects the whole value, typing replaces it, Enter
    /// stores it and Enter again selects the whole field once more.</summary>
    [SampleAvaloniaFact]
    public void ClickSelectsAll_TypingReplaces_EnterCommits_EnterAgainReselects()
    {
        ShowTab(1);
        var box = Box("L3");
        Render();
        var at = box.TranslatePoint(new Point(box.Bounds.Width / 2, box.Bounds.Height / 2), _w)!.Value;
        _w.MouseDown(at, MouseButton.Left);
        _w.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(box.IsFocused);
        Assert.Equal((0, box.Text!.Length), Selection(box));
        _w.KeyTextInput("58");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("58", box.Text);
        PressEnter();
        Assert.False(box.IsFocused);
        Assert.Equal("58", _vm.Design.Get("L3"));
        PressEnter();
        Assert.True(box.IsFocused);
        Assert.StartsWith("58", box.Text);
        Assert.Equal((0, box.Text!.Length), Selection(box));
    }

    /// <summary>A text field (the name) selects all on a click too.</summary>
    [SampleAvaloniaFact]
    public void ClickOnNameField_SelectsAll()
    {
        var box = Box(Strings.Get("Cd_F_cipname"));
        Render();
        var at = box.TranslatePoint(new Point(box.Bounds.Width / 2, box.Bounds.Height / 2), _w)!.Value;
        _w.MouseDown(at, MouseButton.Left);
        _w.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(box.IsFocused);
        Assert.Equal((0, "8 x 57 IS".Length), Selection(box));
    }
    /// <summary>Escape closes as the X button does, so with changes it asks first.</summary>
    [AvaloniaFact]
    public void Escape_WithChanges_Asks_ThenCloses()
    {
        _vm.Design.Set("L3", "58");
        _w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);   // default answer: Cancel
        Dispatcher.UIThread.RunJobs();
        Assert.True(_w.IsVisible);
        Assert.Single(_dialogs.Asked);
        _dialogs.CaliberChanged.Enqueue(SaveChoice.Discard);
        _w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(_w.IsVisible);
    }
}
