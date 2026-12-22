// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using SkiaSharp;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Calculate shot groups' window: controls, mouse on the picture, the drawn field and the saved
/// picture.</summary>
public sealed class ShotGroupWindowTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "grt-sgw-" + Guid.NewGuid().ToString("N"));
    readonly FakeDialogs _dialogs = new();
    readonly ShotGroupPrefs _prefs = new();
    readonly ShotGroupViewModel _vm;
    readonly ShotGroupWindow _w;

    public ShotGroupWindowTests()
    {
        Directory.CreateDirectory(_dir);
        _vm = new ShotGroupViewModel(_dialogs, _prefs, imperial: false);
        _w = new ShotGroupWindow { DataContext = _vm, Width = 1200, Height = 800 };
        _w.Show();
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose()
    {
        if (_w.IsVisible)
        {
            _dialogs.ShotGroupChanged.Enqueue(SaveChoice.Discard);
            _w.Close();
            Dispatcher.UIThread.RunJobs();
        }
        Directory.Delete(_dir, true);
    }

    T Get<T>(string name) where T : Control =>
        _w.FindControl<T>(name) ?? _w.FindControl<ShotGroupPanel>("Body")!.FindControl<T>(name)!;

    ShotGroupView Field => Get<ShotGroupView>("Field");

    void LoadPicture(int w = 1000, int h = 800)
    {
        var path = Path.Combine(_dir, "target.png");
        File.WriteAllBytes(path, ShotGroupViewModelTests.Target(w, h));
        _dialogs.PictureOpens.Enqueue(path);
        _vm.LoadPictureCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    /// <summary>A click on the field at a picture point (0–1), through the window's mouse.</summary>
    void ClickAt(double x, double y)
    {
        var p = Field.TranslatePoint(Field.ToScreen(x, y), _w)!.Value;
        _w.MouseDown(p, MouseButton.Left);
        _w.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Typed into the box; the binding commits when the focus leaves it.</summary>
    void TypeRefDistance(string text)
    {
        var box = Get<TextBox>("RefDistanceBox");
        box.Focus();
        box.Text = text;
        Field.Focus();
        Dispatcher.UIThread.RunJobs();
    }

    Color Pixel(Point p)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = _w.CaptureRenderedFrame()!;
        double scale = frame.PixelSize.Width / _w.Bounds.Width;
        var buf = new byte[4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(buf, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { frame.CopyPixels(new PixelRect((int)(p.X * scale), (int)(p.Y * scale), 1, 1), handle.AddrOfPinnedObject(), 4, 4); }
        finally { handle.Free(); }
        return frame.Format == Avalonia.Platform.PixelFormat.Bgra8888
            ? Color.FromRgb(buf[2], buf[1], buf[0]) : Color.FromRgb(buf[0], buf[1], buf[2]);
    }

    // a field shown in its own window, then taken out of it; only a weak reference is kept
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    WeakReference ShownThenRemoved(Window host)
    {
        var view = new ShotGroupView { DataContext = _vm };
        host.Content = view;
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        host.Content = null;
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        return new WeakReference(view);
    }

    /// <summary>Each distance's unit is a ruler button; a click switches that box and the box shows the
    /// same distance in the new unit.</summary>
    [AvaloniaFact]
    public void UnitButtons_SwitchTheBoxes()
    {
        var dist = Get<Button>("DistanceUnitButton");
        var len = Get<Button>("LengthUnitButton");
        Assert.True(dist.IsEffectivelyVisible);
        Assert.Equal("100", Get<TextBox>("ShootDistanceBox").Text);
        dist.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("yd", _vm.DistanceUnit);
        Assert.Equal("109.36", Get<TextBox>("ShootDistanceBox").Text);
        len.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("in", _vm.LengthUnit);
        Assert.Equal((true, true), (_prefs.DistanceImperial, _prefs.LengthImperial));
        Assert.False(_vm.Modified);
    }

    /// <summary>GRT's ShotGroupMover: dragging the splitter widens the list and statistics and narrows the
    /// picture.</summary>
    [AvaloniaFact]
    public void Splitter_ResizesTheStatisticsApartFromThePicture()
    {
        var stats = Get<ItemsControl>("StatList");
        var split = Get<GridSplitter>("PanelSplit");
        double statsWidth = stats.Bounds.Width, fieldWidth = Field.Bounds.Width;
        var a = split.TranslatePoint(new Point(split.Bounds.Width / 2, split.Bounds.Height / 2), _w)!.Value;
        var b = a + new Point(200, 0);
        _w.MouseDown(a, MouseButton.Left);
        _w.MouseMove(a + (b - a) / 2, RawInputModifiers.LeftMouseButton);
        _w.MouseMove(b, RawInputModifiers.LeftMouseButton);
        _w.MouseUp(b, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        _w.UpdateLayout();
        Assert.Equal(statsWidth + 200, stats.Bounds.Width, 1);
        Assert.Equal(fieldWidth - 200, Field.Bounds.Width, 1);
        Assert.Equal(330 + 200, _prefs.PanelWidth!.Value, 1);   // kept like GRT's ShotGroupWinMoverH
    }

    /// <summary>The window (and a load's Shot group tab) opens with the panel width last dragged to; a missing or
    /// unusable width gives the default 330.</summary>
    [AvaloniaTheory]
    [InlineData(500.0, 500.0)]
    [InlineData(null, 330.0)]
    [InlineData(10.0, 330.0)]
    [InlineData(double.NaN, 330.0)]
    [InlineData(5000.0, 1200.0)]
    public void Splitter_OpensWhereItWasLeft(double? kept, double expected)
    {
        var vm = new ShotGroupViewModel(_dialogs, new ShotGroupPrefs { PanelWidth = kept }, imperial: false);
        var w = new ShotGroupWindow { DataContext = vm, Width = 2000, Height = 800 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var columns = w.FindControl<ShotGroupPanel>("Body")!.FindControl<Grid>("Columns")!;
        Assert.Equal(expected, columns.ColumnDefinitions[0].ActualWidth, 1);
        w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    void DragSplitter(Window w, double dx)
    {
        var split = w.FindControl<ShotGroupPanel>("Body")!.FindControl<GridSplitter>("PanelSplit")!;
        var a = split.TranslatePoint(new Point(split.Bounds.Width / 2, split.Bounds.Height / 2), w)!.Value;
        var b = a + new Point(dx, 0);
        w.MouseDown(a, MouseButton.Left);
        w.MouseMove(a + (b - a) / 2, RawInputModifiers.LeftMouseButton);
        w.MouseMove(b, RawInputModifiers.LeftMouseButton);
        w.MouseUp(b, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();
    }

    /// <summary>The divider stops where the list would be cut off; that width is the one kept.</summary>
    [AvaloniaFact]
    public void Splitter_StopsAtTheListsMinimum()
    {
        DragSplitter(_w, -200);
        var columns = Get<Grid>("Columns");
        Assert.Equal(250, columns.ColumnDefinitions[0].ActualWidth, 1);
        Assert.Equal(250, _prefs.PanelWidth!.Value, 1);
        Assert.Equal(250, Get<ScrollViewer>("PanelScroll").Bounds.Width, 1);
    }

    /// <summary>A width kept from a wide window leaves the picture and the divider on screen in a narrow one, and comes
    /// back when the window is wide again.</summary>
    [AvaloniaFact]
    public void Splitter_KeptWidth_LeavesThePictureOnScreen()
    {
        var prefs = new ShotGroupPrefs { PanelWidth = 1100 };
        var w = new ShotGroupWindow { DataContext = new ShotGroupViewModel(_dialogs, prefs, imperial: false), Width = 700, Height = 600 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();
        var body = w.FindControl<ShotGroupPanel>("Body")!;
        var field = body.FindControl<ShotGroupView>("Field")!;
        var split = body.FindControl<GridSplitter>("PanelSplit")!;
        Assert.True(field.Bounds.Width >= 100, $"picture {field.Bounds.Width}");
        Assert.True(split.Bounds.Right <= body.Bounds.Width - 100, $"divider at {split.Bounds.Right}");
        Assert.Equal(1100, prefs.PanelWidth);   // only a drag changes the kept width
        w.Width = 2000;
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();
        Assert.Equal(1100, body.FindControl<Grid>("Columns")!.ColumnDefinitions[0].ActualWidth, 1);
        w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>A field taken off screen isn't kept alive by the view model it showed (a re-templated tab, another
    /// project).</summary>
    [AvaloniaFact]
    public void RemovedField_IsNotHeldByTheViewModel()
    {
        LoadPicture();
        var host = new Window { Width = 600, Height = 400 };
        host.Show();
        var weak = ShownThenRemoved(host);
        for (var i = 0; i < 3 && weak.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.False(weak.IsAlive);
        host.Close();
    }

    /// <summary>A field shown again after a detach draws its picture at the zoom it had.</summary>
    [AvaloniaFact]
    public void FieldShownAgain_KeepsItsZoom_AndDrawsThePicture()
    {
        LoadPicture();
        var field = Field;
        var zoom = field.Zoom;
        var panel = (Panel)field.Parent!;
        var at = panel.Children.IndexOf(field);
        panel.Children.Remove(field);
        Dispatcher.UIThread.RunJobs();
        panel.Children.Insert(at, field);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(zoom, field.Zoom);
        Assert.True(field.HasBitmap);
    }

    [AvaloniaFact]
    public void Opens_TitleMenuAndControls()
    {
        Assert.Equal("Shot groups: measure & assess", _w.Title);
        Assert.Equal("Load Picture", AltText.Plain(Get<MenuItem>("LoadPictureItem").Header));
        Assert.False(Get<MenuItem>("SavePictureItem").IsEffectivelyEnabled);
        Assert.Equal("Group 1", Get<ComboBox>("GroupBox").SelectedItem);
        Assert.Equal("100", Get<TextBox>("ShootDistanceBox").Text);
        Assert.True(Get<CheckBox>("Sd1Check").IsChecked);
        Assert.Equal("-", Get<TextBlock>("ScoreText").Text);
    }

    /// <summary>Picking a group in the Groups list makes it the active one: its name, shots and statistics.</summary>
    [AvaloniaFact]
    public void GroupList_PickingAGroup_MakesItActive()
    {
        var box = Get<ComboBox>("GroupBox");
        LoadPicture();
        _vm.IsShotsMode = true;
        _vm.Click(0.2, 0.2);
        _vm.AddGroupCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, _vm.GroupIndex);   // the list refilling must not pull the selection back to the old group
        _vm.GroupName = "Second";
        Dispatcher.UIThread.RunJobs();
        _vm.Click(0.6, 0.6);
        _vm.Click(0.7, 0.6);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, _vm.GroupIndex);
        Assert.Equal(1, box.SelectedIndex);

        box.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, _vm.GroupIndex);
        Assert.Equal("Group 1", Get<TextBox>("GroupNameBox").Text);
        Assert.Single(_vm.PointRows);
        Assert.Equal(0, box.SelectedIndex);

        box.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Second", Get<TextBox>("GroupNameBox").Text);
        Assert.Equal(2, _vm.PointRows.Count);
        Assert.Equal(1, box.SelectedIndex);
    }

    /// <summary>Reference by two clicks, distance typed, then three shots: rows, stats and the shot drawn in the
    /// group's colour.</summary>
    [SampleAvaloniaFact]
    public void Mouse_ReferenceThenShots_DrawnAndCounted()
    {
        LoadPicture();
        Assert.True(Get<RadioButton>("RefMode").IsChecked);
        ClickAt(0.1, 0.5);
        ClickAt(0.35, 0.5);
        TypeRefDistance("25");
        Assert.Equal(0.1, _vm.Sheet.MmPerPixel, 9);
        Assert.True(Get<RadioButton>("ShotsMode").IsChecked);

        _vm.ShowPointCaption = false;
        ClickAt(0.5, 0.5);
        ClickAt(0.6, 0.5);
        ClickAt(0.5, 0.6);
        Assert.Equal(3, _vm.Group!.Points.Count);
        Assert.Equal(3, Get<ListBox>("PointList").ItemCount);
        Assert.Equal(0.5, _vm.Group.Points[0].X, 2);

        // inside the first shot: the picture's white under 55 % group green
        var c = Pixel(Field.TranslatePoint(Field.ToScreen(0.5, 0.5), _w)!.Value);
        Assert.True(c.G > 200 && c.R < 160 && c.B < 160, c.ToString());

        // a press on a shot selects it rather than adding one
        ClickAt(0.5, 0.5);
        Assert.Equal(3, _vm.Group!.Points.Count);
        Assert.Equal(0, _vm.PointIndex);
    }

    [SampleAvaloniaFact]
    public void DragShot_CaptureLost_EndsTheDrag()
    {
        LoadPicture();
        _vm.IsShotsMode = true;
        ClickAt(0.5, 0.5);
        IPointer? pointer = null;
        Field.AddHandler(InputElement.PointerMovedEvent, (_, e) => pointer = e.Pointer, handledEventsToo: true);
        Point a = Field.TranslatePoint(Field.ToScreen(0.5, 0.5), _w)!.Value, b = Field.TranslatePoint(Field.ToScreen(0.6, 0.55), _w)!.Value;
        var edits = 0;
        _vm.Edited += () => edits++;
        _w.MouseDown(a, MouseButton.Left);
        _w.MouseMove(a + (b - a) / 2, RawInputModifiers.LeftMouseButton);
        _w.MouseMove(b, RawInputModifiers.LeftMouseButton);
        pointer!.Capture(null);   // Alt+Tab or a dialog takes the mouse before the button is let go
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, edits);   // the drag counts as one edit
        Assert.Equal(0.6, _vm.Group!.Points[0].X, 2);
        _vm.ShowSd2 = !_vm.ShowSd2;
        Assert.Equal(2, edits);   // later edits still reach the load
    }

    /// <summary>A clipboard format the platform cannot deliver is skipped; the picture after it is pasted.</summary>
    [AvaloniaFact]
    public async Task Paste_AFormatThatFails_TriesTheNextOne()
    {
        var png = ShotGroupViewModelTests.Target(400, 300);
        await _w.PasteAsync(["odd/format", "image/png"],
            f => f == "image/png" ? Task.FromResult<object?>(png) : throw new InvalidOperationException("cannot deliver " + f));
        Assert.True(_vm.HasPicture);
    }

    /// <summary>FastStone Capture offers only bare Windows bitmaps; CF_BITMAP fails, the DIB is pasted.</summary>
    [AvaloniaTheory, InlineData("CF_DIB"), InlineData("Unknown_Format_8")]
    public async Task Paste_ABareWindowsBitmap_IsPasted(string format)
    {
        var dib = ClipboardImagesTests.Dib();
        await _w.PasteAsync([ClipboardImages.Bitmap, format],
            f => f == format ? Task.FromResult<object?>(dib) : throw new System.Runtime.InteropServices.COMException("no HGLOBAL"));
        Assert.True(_vm.HasPicture);
    }

    /// <summary>Avalonia reports a second button pressed mid-drag as a move, not a new press, so the drag is not
    /// turned into a click.</summary>
    [SampleAvaloniaFact]
    public void DragShot_SecondButtonPressed_StaysADrag()
    {
        LoadPicture();
        _vm.IsShotsMode = true;
        ClickAt(0.5, 0.5);
        Point a = Field.TranslatePoint(Field.ToScreen(0.5, 0.5), _w)!.Value, b = Field.TranslatePoint(Field.ToScreen(0.6, 0.55), _w)!.Value;
        var edits = 0;
        _vm.Edited += () => edits++;
        _w.MouseDown(a, MouseButton.Left);
        _w.MouseMove(a + (b - a) / 2, RawInputModifiers.LeftMouseButton);
        _w.MouseMove(b, RawInputModifiers.LeftMouseButton);
        _w.MouseDown(b, MouseButton.Right, RawInputModifiers.LeftMouseButton);   // a second button mid-drag
        _w.MouseUp(b, MouseButton.Left, RawInputModifiers.RightMouseButton);
        _w.MouseUp(b, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(_vm.Group!.Points);   // no shot added at the release
        Assert.Equal(0.6, _vm.Group.Points[0].X, 2);
        Assert.Equal(1, edits);   // the drag ended as one edit
    }

    [SampleAvaloniaFact]
    public void DragShot_MovesIt_OneUndo()
    {
        LoadPicture();
        _vm.IsShotsMode = true;
        ClickAt(0.5, 0.5);
        Point a = Field.TranslatePoint(Field.ToScreen(0.5, 0.5), _w)!.Value, b = Field.TranslatePoint(Field.ToScreen(0.6, 0.55), _w)!.Value;
        _w.MouseDown(a, MouseButton.Left);
        _w.MouseMove(a + (b - a) / 2, RawInputModifiers.LeftMouseButton);
        _w.MouseMove(b, RawInputModifiers.LeftMouseButton);
        _w.MouseUp(b, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(_vm.Group!.Points);
        Assert.Equal(0.6, _vm.Group.Points[0].X, 2);
        Assert.Equal(0.55, _vm.Group.Points[0].Y, 2);
        _vm.UndoCommand.Execute(null);
        Assert.Equal(0.5, _vm.Group!.Points[0].X, 2);
    }

    /// <summary>A reference end point grabbed in the picture and dragged: the end point follows the mouse, the
    /// distance stays, the group rescales, no shot or new reference is placed, and one undo takes it back. Also with
    /// the Reference radio checked ("clicking again either one of the end points"), where a click elsewhere
    /// would start a new reference.</summary>
    [AvaloniaFact]
    public void DragReferenceEndPoint_FineTunesTheReference_InAnyMode_OneUndo()
    {
        LoadPicture();
        ClickAt(0.1, 0.5);
        ClickAt(0.35, 0.5);
        TypeRefDistance("25");
        Assert.Equal(0.1, _vm.Sheet.MmPerPixel, 9);
        Assert.True(_vm.IsShotsMode);

        Hover(At(0.35, 0.5));
        Assert.Equal(StandardCursorType.SizeAll.ToString(), Field.Cursor?.ToString());
        var grab = Assert.Single(Assert.Single(Field.Grabs(_vm)));
        Assert.True(Point.Distance(grab, Field.ToScreen(0.35, 0.5)) < 1);

        var edits = 0;
        _vm.Edited += () => edits++;
        Drag(At(0.35, 0.5), At(0.6, 0.5));
        Assert.Equal(1, edits);
        Assert.Equal(0.1, _vm.Sheet.Ref1X, 6);   // the first point stays
        Assert.Equal(0.5, _vm.Sheet.Ref1Y, 6);
        Assert.Equal(0.6, _vm.Sheet.Ref2X, 2);
        Assert.Equal(0.5, _vm.Sheet.Ref2Y, 2);
        Assert.Equal(25, _vm.Sheet.RefDistanceMm);
        Assert.Equal(0.05, _vm.Sheet.MmPerPixel, 9);   // 25 mm over 500 px now
        Assert.True(_vm.Group is null || _vm.Group.Points.Count == 0);   // no shot placed
        Assert.True(_vm.IsShotsMode);

        Hover(At(0.7, 0.6));
        Assert.Empty(Field.Grabs(_vm));
        Assert.Null(Field.Cursor);

        _vm.IsReferenceMode = true;
        Drag(At(0.1, 0.5), At(0.1, 0.3));   // the first point, with the Reference radio on
        Assert.Equal(0.1, _vm.Sheet.Ref1X, 2);
        Assert.Equal(0.3, _vm.Sheet.Ref1Y, 2);
        Assert.Equal(0.6, _vm.Sheet.Ref2X, 2);   // the second point stays: not a new reference
        Assert.Equal(2, edits);

        _vm.UndoCommand.Execute(null);
        Assert.Equal(0.5, _vm.Sheet.Ref1Y, 2);
        _vm.UndoCommand.Execute(null);
        Assert.Equal(0.35, _vm.Sheet.Ref2X, 2);
        Assert.Equal(0.1, _vm.Sheet.MmPerPixel, 9);
    }

    [AvaloniaFact]
    public void DeleteKey_DeletesTheSelectedShot()
    {
        LoadPicture();
        _vm.IsShotsMode = true;
        ClickAt(0.5, 0.5);
        Field.Focus();
        _w.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(_vm.Group!.Points);
    }

    /// <summary>Delete in the Notes list deletes the selected note, not the shot still selected in the Points list.</summary>
    [AvaloniaFact]
    public async Task DeleteKey_InTheNotesList_DeletesTheNote()
    {
        LoadPicture();
        _vm.IsShotsMode = true;
        ClickAt(0.5, 0.5);
        await AddNote();
        var notes = Get<ListBox>("NoteList");
        notes.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        notes.ContainerFromIndex(0)!.Focus();   // a click on the note in the list
        Assert.True(_vm.HasPoint);
        _w.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(_vm.Group!.Notes);
        Assert.Single(_vm.Group.Points);
    }

    /// <summary>Delete with the Groups box focused deletes no shot; in the Points list it deletes the selected one.</summary>
    [AvaloniaFact]
    public void DeleteKey_DeletesAShot_OnlyFromThePictureOrThePointsList()
    {
        LoadPicture();
        _vm.IsShotsMode = true;
        ClickAt(0.5, 0.5);
        Get<ComboBox>("GroupBox").Focus();
        _w.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(_vm.Group!.Points);
        Get<ListBox>("PointList").ContainerFromIndex(0)!.Focus();
        _w.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(_vm.Group!.Points);
    }

    /// <summary>The saved picture: the picture's size, PNG with GRTMultiPlatform as Software; JPEG by extension.</summary>
    [AvaloniaFact]
    public void WritePicture_PictureSize_PngSoftware_Jpeg()
    {
        LoadPicture(600, 400);
        _vm.IsShotsMode = true;
        _vm.ShowPointCaption = false;
        _vm.Click(0.5, 0.5);
        _vm.Click(0.55, 0.5);
        var png = Path.Combine(_dir, "out.png");
        ShotGroupView.WritePicture(_vm, png);
        var bytes = File.ReadAllBytes(png);
        using (var codec = SKCodec.Create(new MemoryStream(bytes)))
            Assert.Equal((SKEncodedImageFormat.Png, 600, 400), (codec.EncodedFormat, codec.Info.Width, codec.Info.Height));
        Assert.Contains("Software\0" + BuildInfo.WindowTitle, Encoding.Latin1.GetString(bytes));
        using (var bmp = SKBitmap.Decode(bytes))
        {
            var c = bmp.GetPixel(300, 200);
            Assert.True(c.Green > 200 && c.Green > c.Red + 40 && c.Green > c.Blue + 40, c.ToString());
        }

        var jpg = Path.Combine(_dir, "out.JPG");
        ShotGroupView.WritePicture(_vm, jpg);
        using var jc = SKCodec.Create(new MemoryStream(File.ReadAllBytes(jpg)));
        Assert.Equal((SKEncodedImageFormat.Jpeg, 600, 400), (jc.EncodedFormat, jc.Info.Width, jc.Info.Height));
    }

    /// <summary>Opens the current sheets after <paramref name="change"/>, as a hand-edited .shotgroup would.</summary>
    void Reopen(Func<ShotGroupSheet, ShotGroupSheet> change)
    {
        var path = Path.Combine(_dir, "edited.shotgroup");
        ShotGroupFile.Save(path, [change(_vm.Sheet)]);
        Assert.True(_vm.OpenFileAsync(path).GetAwaiter().GetResult());
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void WriteZoomed_PastTheBitmapLimit_ReportsTooLarge_AsAnIOError()
    {
        LoadPicture(1000, 800);
        var centre = Field.TranslatePoint(new Point(Field.Bounds.Width / 2, Field.Bounds.Height / 2), _w)!.Value;
        for (int i = 0; i < 60; i++) _w.MouseWheel(centre, new Vector(0, 1));   // up to the ×40 limit
        Dispatcher.UIThread.RunJobs();
        var path = Path.Combine(_dir, "zoomed.png");
        var e = Assert.Throws<IOException>(() => Field.WriteZoomed(path));
        Assert.Contains("16384", e.Message);
        Assert.False(File.Exists(path));
    }

    [AvaloniaFact]
    public void WritePicture_SizeFromTheFilePastTheLimit_ReportsTooLarge()
    {
        LoadPicture(600, 400);
        Reopen(s => s with { Picture = s.Picture! with { Width = 200000, Height = 150000 } });
        Assert.Throws<IOException>(() => ShotGroupView.WritePicture(_vm, Path.Combine(_dir, "big.png")));
    }

    [AvaloniaFact]
    public void APictureOfZeroSizeInTheFile_IsNotShown_AndWritingItReportsAnIOError()
    {
        LoadPicture(600, 400);
        Reopen(s => s with { Picture = s.Picture! with { Width = 0, Height = 0 } });
        using (_w.CaptureRenderedFrame()) { }
        var at = Field.ToScreen(0.5, 0.5);
        Assert.True(double.IsFinite(at.X) && double.IsFinite(at.Y));
        var pic = Field.ToPicture(new Point(10, 10));
        Assert.True(double.IsFinite(pic.X) && double.IsFinite(pic.Y));
        Assert.Throws<IOException>(() => ShotGroupView.WritePicture(_vm, Path.Combine(_dir, "zero.png")));
    }

    [AvaloniaFact]
    public void ANoteWithAHugeTextSize_StatsBoxOffTheMap_StillDraws()
    {
        LoadPicture(600, 400);
        _vm.IsShotsMode = true;
        _vm.Click(0.5, 0.5);
        _vm.Click(0.55, 0.5);
        Reopen(s => s with
        {
            StatisticSize = 1e12,
            Groups = s.Groups.Select(g => g with
            {
                ShowStatsText = true, StatsTextLeft = 1e300, StatsTextTop = double.NaN,
                Notes = [new ShotNote(0.1, 0.1, 0.3, 0.2) { Text = "big", TextSize = 1e12, Border = 1000000 }],
            }).ToList(),
        });
        var started = DateTime.UtcNow;
        using (_w.CaptureRenderedFrame()) { }
        ShotGroupView.WritePicture(_vm, Path.Combine(_dir, "notes.png"));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
    }

    Point At(double x, double y) => Field.TranslatePoint(Field.ToScreen(x, y), _w)!.Value;

    void Drag(Point a, Point b)
    {
        _w.MouseDown(a, MouseButton.Left);
        _w.MouseMove(a + (b - a) / 2, RawInputModifiers.LeftMouseButton);
        _w.MouseMove(b, RawInputModifiers.LeftMouseButton);
        _w.MouseUp(b, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    async Task<ShotNote> AddNote()
    {
        if (_vm.Group is null) _vm.AddGroupCommand.Execute(null);
        _dialogs.OnEditNote = t => t;
        await _vm.AddNoteCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        return _vm.Group!.Notes[^1];
    }

    [AvaloniaFact]
    public async Task DragNoteCorner_ResizesIt_OneUndo()
    {
        LoadPicture();
        var n = await AddNote();   // 0.05, 0.75, 0.3 x 0.12
        Drag(At(n.X + n.W, n.Y + n.H), At(0.45, 0.95));
        var r = _vm.Group!.Notes[0];
        Assert.Equal((0.05, 0.75), (Math.Round(r.X, 3), Math.Round(r.Y, 3)));
        Assert.Equal(0.4, r.W, 2);
        Assert.Equal(0.2, r.H, 2);
        _vm.UndoCommand.Execute(null);
        Assert.Equal(0.3, _vm.Group!.Notes[0].W, 6);

        Drag(At(n.X, n.Y), At(0.1, 0.7));   // the top-left corner: the bottom-right stays
        r = _vm.Group!.Notes[0];
        Assert.Equal(0.1, r.X, 2);
        Assert.Equal(0.7, r.Y, 2);
        Assert.Equal(0.35, r.X + r.W, 2);
        Assert.Equal(0.87, r.Y + r.H, 2);
    }

    void Hover(Point p)
    {
        _w.MouseMove(p, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task NoteGrabs_ShowOnlyWithTheMouseInTheNote_EvenWhenSelected()
    {
        LoadPicture();
        TwoShots();
        var n = await AddNote();   // 0.05, 0.75, 0.3 x 0.12
        Assert.True(_vm.NoteIndex >= 0);
        Hover(At(0.7, 0.6));   // away from the shots, the note and the stats box
        Assert.Empty(Field.Grabs(_vm));

        Hover(At(n.X + n.W / 2, n.Y + n.H / 2));
        var grabs = Assert.Single(Field.Grabs(_vm));
        Assert.True(Point.Distance(grabs[0], Field.ToScreen(n.X, n.Y)) < 1);
        Assert.True(Point.Distance(grabs[2], Field.ToScreen(n.X + n.W, n.Y + n.H)) < 1);

        var c = StatsCorners();
        Hover(c[0] + (c[2] - c[0]) / 2);   // into the stats box: its grabs only
        grabs = Assert.Single(Field.Grabs(_vm));
        Assert.Equal(Field.Corners(Field.StatsBoxPx(_vm)!.Value), grabs);

        Hover(At(0.7, 0.6));
        Assert.Empty(Field.Grabs(_vm));
    }

    [AvaloniaFact]
    public async Task NoteOverTheStatsBox_TakesTheDrag()
    {
        LoadPicture();
        _vm.IsShotsMode = true;
        ClickAt(0.3, 0.3);
        ClickAt(0.35, 0.32);
        _vm.IsShotsMode = false;
        await AddNote();
        var g = _vm.Group!;
        Assert.True(g.ShowStatsText && _vm.Stats != null);
        _vm.BeginDrag();
        _vm.MoveNote(0, g.StatsTextLeft, g.StatsTextTop);
        _vm.EndDrag();
        Dispatcher.UIThread.RunJobs();
        double sx = _vm.Group!.StatsTextLeft, sy = _vm.Group.StatsTextTop;
        Drag(At(sx + 0.02, sy + 0.02), At(sx - 0.08, sy + 0.12));
        Assert.Equal((sx, sy), (_vm.Group!.StatsTextLeft, _vm.Group.StatsTextTop));
        Assert.Equal(sx - 0.1, _vm.Group.Notes[0].X, 2);
        Assert.Equal(sy + 0.1, _vm.Group.Notes[0].Y, 2);
    }

    /// <summary>A group with two shots and its stats box shown; the box's corners in window coordinates.</summary>
    Point[] StatsCorners()
    {
        Dispatcher.UIThread.RunJobs();
        var box = Field.StatsBoxPx(_vm) ?? throw new InvalidOperationException("no stats box");
        return Field.Corners(box).Select(c => Field.TranslatePoint(c, _w)!.Value).ToArray();
    }

    void TwoShots()
    {
        _vm.IsShotsMode = true;
        ClickAt(0.3, 0.3);
        ClickAt(0.35, 0.32);
        _vm.IsShotsMode = false;
        Assert.True(_vm.Group!.ShowStatsText && _vm.Stats != null);
    }

    [AvaloniaFact]
    public void DragStatsCorner_ScalesTheText_OppositeCornerStays_OneUndo()
    {
        LoadPicture();
        TwoShots();
        var c = StatsCorners();
        var (left, top) = (_vm.Group!.StatsTextLeft, _vm.Group.StatsTextTop);
        Drag(c[2], c[2] + (c[2] - c[0]));   // bottom-right out by the box's own size: twice as big
        Assert.Equal(2, _vm.Sheet.StatisticSize, 1);
        Assert.Equal((left, top), (_vm.Group!.StatsTextLeft, _vm.Group.StatsTextTop));
        var big = StatsCorners();
        Assert.Equal(2, (big[2].X - big[0].X) / (c[2].X - c[0].X), 1);
        _vm.UndoCommand.Execute(null);
        Assert.Equal(1, _vm.Sheet.StatisticSize);

        c = StatsCorners();
        Drag(c[0], c[0] + (c[2] - c[0]) / 2);   // top-left in by half: half the size, bottom-right stays
        Assert.Equal(0.5, _vm.Sheet.StatisticSize, 1);
        var small = StatsCorners();
        Assert.True(Point.Distance(small[2], c[2]) < 2, $"{small[2]} vs {c[2]}");
    }

    [AvaloniaFact]
    public void DragStatsCorner_PastTheOppositeCorner_StopsAtTheSmallestText()
    {
        LoadPicture();
        TwoShots();
        var c = StatsCorners();
        Drag(c[1], c[3] + (c[3] - c[1]));
        Assert.Equal(ShotGroupViewModel.MinStatisticSize, _vm.Sheet.StatisticSize);
        Assert.True(double.IsFinite(_vm.Group!.StatsTextLeft) && double.IsFinite(_vm.Group.StatsTextTop));
    }

    [AvaloniaFact]
    public void DragInsideTheStatsBox_StillMovesIt()
    {
        LoadPicture();
        TwoShots();
        var c = StatsCorners();
        var mid = c[0] + (c[2] - c[0]) / 2;
        var (left, top) = (_vm.Group!.StatsTextLeft, _vm.Group.StatsTextTop);
        Drag(mid, mid + new Vector(30, 20));
        Assert.Equal(1, _vm.Sheet.StatisticSize);
        Assert.True(_vm.Group!.StatsTextLeft > left && _vm.Group.StatsTextTop > top);
    }

    [AvaloniaFact]
    public void NoteEditor_OptionsComeBackInTheNote()
    {
        var note = new ShotNote(0.1, 0.2, 0.3, 0.1) { Text = "ES", BackColor = "#102030", ForeColor = "#405060", BorderColor = "#708090" };
        var w = new ShotNoteEditWindow(note, ["~~Group.ES~~"]);
        w.Show();
        Assert.True(w.FindControl<Control>("Options")!.IsVisible);
        Assert.Equal(12m, w.FindControl<NumericUpDown>("TextSize")!.Value);
        Assert.Equal(80m, w.FindControl<NumericUpDown>("NoteOpacity")!.Value);
        w.FindControl<NumericUpDown>("TextSize")!.Value = 28;
        w.FindControl<NumericUpDown>("BorderWidth")!.Value = 0;
        w.FindControl<NumericUpDown>("NoteOpacity")!.Value = 40;
        w.FindControl<TextBox>("Text")!.Text = "SD";
        var fonts = w.FindControl<ComboBox>("TextFont")!;
        Assert.Equal("System", fonts.SelectedItem);
        if (fonts.ItemCount > 1) fonts.SelectedIndex = 1;
        var r = w.Result();
        Assert.Equal(("SD", 28.0, 0, 0.4), (r.Text, r.TextSize, r.Border, r.Alpha));
        Assert.Equal(fonts.SelectedItem, r.TextFont);
        Assert.Equal(("#102030", "#405060", "#708090"), (r.BackColor, r.ForeColor, r.BorderColor));
        Assert.Equal((0.1, 0.2, 0.3, 0.1), (r.X, r.Y, r.W, r.H));
        w.SetColour(ShotNoteEditWindow.Part.Back, "#ff0000");
        Assert.Equal("#ff0000", w.Result().BackColor);
        w.Close();
    }

    /// <summary>OK without touching anything answers the note as it was: a GRT note's 11.5 pt, 33.3 % opacity and empty
    /// font are not rounded or filled in (no change, no undo step).</summary>
    [AvaloniaFact]
    public void NoteEditor_UntouchedOk_KeepsTheNoteExactly()
    {
        var note = new ShotNote(0.1, 0.2, 0.3, 0.1) { Text = "ES", TextSize = 11.5, Alpha = 0.333, TextFont = "", Border = 250 };
        var w = new ShotNoteEditWindow(note, ["~~Group.ES~~"]);
        w.Show();
        Assert.Equal(note, w.Result());
        w.FindControl<NumericUpDown>("TextSize")!.Value = 14;
        Assert.Equal(14.0, w.Result().TextSize);
        Assert.Equal((0.333, "", 250), (w.Result().Alpha, w.Result().TextFont, w.Result().Border));
        w.Close();
    }

    [AvaloniaFact]
    public void TextEditor_HasNoNoteOptions()
    {
        var w = new ShotNoteEditWindow("plain", [], "Title");
        w.Show();
        Assert.False(w.FindControl<Control>("Options")!.IsVisible);
        w.Close();
    }

    [AvaloniaFact]
    public void NoteEditor_InsertsThePragmaAtTheCaret()
    {
        var w = new ShotNoteEditWindow("ES  mm", ["~~Group.ES~~", "~~Group.Name~~"]);
        w.Show();
        var text = w.FindControl<TextBox>("Text")!;
        text.CaretIndex = 3;
        w.Insert();
        Assert.Equal("ES ~~Group.ES~~ mm", text.Text);
        w.FindControl<ComboBox>("Pragmas")!.SelectedIndex = 1;
        text.SelectionStart = 0;
        text.SelectionEnd = 2;
        w.Insert();
        Assert.Equal("~~Group.Name~~ ~~Group.ES~~ mm", text.Text);
        w.Close();
    }

    [AvaloniaFact]
    public void Close_WithChanges_AsksAndBackKeepsItOpen()
    {
        _vm.AddGroupCommand.Execute(null);
        _w.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True(_w.IsVisible);
        Assert.Single(_dialogs.Asked);
        _dialogs.ShotGroupChanged.Enqueue(SaveChoice.Discard);
        _w.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(_w.IsVisible);
    }

    [AvaloniaFact]
    public void Close_SavingToAPathTheSystemRejects_SaysSo_AndStaysOpen()
    {
        _vm.AddGroupCommand.Execute(null);
        _dialogs.ShotGroupChanged.Enqueue(SaveChoice.Save);
        _dialogs.ShotGroupSaves.Enqueue(Path.Combine(_dir, "bad\0name.shotgroup"));   // ArgumentException from the file system
        _w.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True(_w.IsVisible);
        var prompt = Assert.IsType<PromptWindow>(Assert.Single(_w.OwnedWindows));
        prompt.Close();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Opt-in screenshot for the build report: GRT_CAPTURE_DIR=… dotnet test --filter Capture_ShotGroups.</summary>
    [AvaloniaFact]
    public void Capture_ShotGroups_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        _w.Width = 1400;
        _w.Height = 900;
        Dispatcher.UIThread.RunJobs();
        LoadPicture();
        ClickAt(0.1, 0.9);
        ClickAt(0.35, 0.9);
        TypeRefDistance("100");
        foreach (var (x, y) in new[] { (0.44, 0.36), (0.57, 0.43), (0.5, 0.55), (0.41, 0.48), (0.54, 0.31), (0.72, 0.68) })
            ClickAt(x, y);
        _vm.PointFlyer = true;
        _vm.ShowSd2 = true;
        _vm.ShowSizeRect = true;
        _vm.IsPoaMode = true;
        ClickAt(0.5, 0.45);
        _vm.PointSelection = 0;
        _vm.PointScoreIndex = 12;
        Field.Fit();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        _w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-shotgroups.png"), PngBitmapEncoderOptions.Default);
    }

    /// <summary>Its owner closing (or the app quitting) closes it without asking: the main window asked already.</summary>
    [AvaloniaFact]
    public void OwnerClosing_ClosesIt_WithoutAsking()
    {
        var owner = new Window();
        owner.Show();
        var vm = new ShotGroupViewModel(_dialogs, new ShotGroupPrefs(), imperial: false);
        var w = new ShotGroupWindow { DataContext = vm };
        w.Show(owner);
        var path = Path.Combine(_dir, "owned.png");
        File.WriteAllBytes(path, ShotGroupViewModelTests.Target(400, 300));
        _dialogs.PictureOpens.Enqueue(path);
        vm.LoadPictureCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.Modified);
        owner.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(owner.IsVisible);
        Assert.False(w.IsVisible);
        Assert.Empty(_dialogs.Asked);
    }

    /// <summary>When the list scrolls (a short window), its scroll bar takes its own column; the Delete
    /// and − buttons, the group name box and the statistics end before it. An auto-hiding bar lay over the right edge
    /// of the list and cut them by 8 px (the same in the Results pane).</summary>
    [AvaloniaFact]
    public void ScrollingList_ScrollBarCoversNothing()
    {
        var vm = new ShotGroupViewModel(_dialogs, new ShotGroupPrefs(), imperial: true);
        var w = new ShotGroupWindow { DataContext = vm, Width = 1280, Height = 600 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var shots = Enumerable.Range(0, 10).Select(i => new ShotPoint(0.4 + i * 0.01, 0.4 + i % 3 * 0.01)).ToList();
        shots.Add(new ShotPoint(0.6, 0.6) { PointOfAim = true });
        vm.Show(new ShotGroupSheet("Group 1")   // 100 yd, a 1 in reference: statistics in in / MOA / MIL, with the POA rows
        {
            Picture = ShotGroupImages.FromBytes("target.png", ShotGroupViewModelTests.Target(1000, 800)),
            Ref1X = 0.1, Ref1Y = 0.5, Ref2X = 0.35, Ref2Y = 0.5, RefDistanceMm = 25.4, ShootDistanceM = 91.44,
            Groups = [new ShotGroup("Group 1") { Points = shots }],
        });
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();

        var body = w.FindControl<ShotGroupPanel>("Body")!;
        var scroll = body.FindControl<ScrollViewer>("PanelScroll")!;
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height, "the list should scroll in this window");
        var bar = scroll.GetVisualDescendants().OfType<ScrollBar>()
            .Single(b => b.Orientation == Orientation.Vertical && b.TemplatedParent == scroll);
        Assert.True(bar.IsEffectivelyVisible && bar.Bounds.Width > 0, "no scroll bar");
        var barLeft = bar.TranslatePoint(new Point(), scroll)!.Value.X;

        var stats = body.FindControl<ItemsControl>("StatList")!;
        var values = stats.GetVisualDescendants().OfType<TextBlock>().Where(t => Grid.GetColumn(t) > 0 && t.Text?.Length > 0).ToList();
        Assert.True(values.Count(t => Grid.GetColumn(t) == 3) >= 6, "no MIL column");
        Control[] edges = [body.FindControl<Button>("DeletePointButton")!, body.FindControl<Button>("DeleteGroupButton")!,
            body.FindControl<TextBox>("GroupNameBox")!, body.FindControl<Button>("AddNoteButton")!];
        foreach (var c in edges.Concat(values))
        {
            var right = c.TranslatePoint(new Point(c.Bounds.Width, 0), scroll)!.Value.X;
            Assert.True(right <= barLeft + 0.01, $"{c.Name ?? (c as TextBlock)?.Text} ends at {right}, the scroll bar starts at {barLeft}");
        }
        foreach (var c in edges.Take(2).Concat(values))   // nothing is squeezed below its own width either
        {
            var had = c.Bounds.Width;
            c.Measure(Size.Infinity);
            Assert.True(c.DesiredSize.Width - c.Margin.Left - c.Margin.Right <= had + 0.01,
                $"{c.Name ?? (c as TextBlock)?.Text} needs {c.DesiredSize.Width}, has {had}");
        }
        Assert.False(scroll.AllowAutoHide);   // the bar in its own column, as the Results pane's
        _dialogs.ShotGroupChanged.Enqueue(SaveChoice.Discard);
        w.Close();
        Dispatcher.UIThread.RunJobs();
    }
    /// <summary>Escape closes as the X button does, so with changes it asks first.</summary>
    [AvaloniaFact]
    public void Escape_WithChanges_Asks_ThenCloses()
    {
        _vm.AddGroupCommand.Execute(null);
        _dialogs.ShotGroupChanged.Enqueue(SaveChoice.Cancel);
        _w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(_w.IsVisible);
        Assert.Single(_dialogs.Asked);
        _dialogs.ShotGroupChanged.Enqueue(SaveChoice.Discard);
        _w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(_w.IsVisible);
    }
}
