// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A new, empty Shot group tab takes a dropped picture file and a pasted picture, as its hint says.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class ShotGroupTabPictureTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _dir = Directory.CreateTempSubdirectory("grtsgpic-").FullName;
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public ShotGroupTabPictureTests()
    {
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        _w = new MainWindow(_vm, host: null) { Width = 1400, Height = 800 };
        _w.Show();
    }

    public void Dispose() { _w.Close(); _vm.Dispose(); _ws.Dispose(); _db.Dispose(); Directory.Delete(_dir, true); }

    static void Pump()
    {
        for (var i = 0; i < 20; i++) Dispatcher.UIThread.RunJobs();
    }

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

    ShotGroupTabView View => _w.GetVisualDescendants().OfType<ShotGroupTabView>().Single(v => v.IsEffectivelyVisible);
    ShotGroupViewModel Calc => ((ShotGroupTabViewModel)View.DataContext!).Calc;

    void AddEmptyTab()
    {
        _ws.Open(AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(_dir, "a.grtload")));
        Pump(() => _vm.Tabs.Count >= 1);
        Pump();
        _vm.Selected!.AddMenuItems().OfType<TabMenuItem>().Single(i => i.Header == "New shot group (calculator)…").Command!.Execute(null);
        Pump();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();   // hit testing needs a rendered frame
        Pump();
        Assert.False(Calc.HasPicture);
    }

    string PictureFile()
    {
        var path = Path.Combine(_dir, "target.png");
        File.WriteAllBytes(path, ShotGroupViewModelTests.Target(400, 300));
        return path;
    }

    IStorageFile Storage(string path) => _w.StorageProvider.TryGetFileFromPathAsync(path).GetAwaiter().GetResult()!;

    void PressPaste()
    {
        var modifier = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        _w.KeyPressQwerty(PhysicalKey.V, modifier);
        _w.KeyReleaseQwerty(PhysicalKey.V, modifier);
        Pump();
    }

    void SetClipboard(DataTransferItem item)
    {
        var data = new DataTransfer();
        data.Add(item);
        var set = _w.Clipboard!.SetDataAsync(data);
        Pump(() => set.IsCompleted);
    }

    [SampleAvaloniaFact]
    public void ADroppedPictureFile_IsLoaded()
    {
        AddEmptyTab();
        var field = View.Body.PictureField;
        var at = field.TranslatePoint(new Point(field.Bounds.Width / 2, field.Bounds.Height / 2), _w)!.Value;
        var accepted = DragDropEffects.None;
        _w.AddHandler(DragDrop.DragOverEvent, (_, e) => accepted = e.DragEffects, handledEventsToo: true);
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(Storage(PictureFile())));
        const DragDropEffects all = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
        _w.DragDrop(at, RawDragEventType.DragEnter, data, all, RawInputModifiers.None);
        _w.DragDrop(at, RawDragEventType.DragOver, data, all, RawInputModifiers.None);
        Assert.Equal(DragDropEffects.Copy, accepted);
        _w.DragDrop(at, RawDragEventType.Drop, data, all, RawInputModifiers.None);
        Pump();
        Assert.Equal(400, Calc.Sheet.Picture?.Width);
    }

    /// <summary>Right after the tab is added nothing in it has the focus.</summary>
    [SampleAvaloniaFact]
    public void APastedPictureFile_IsLoaded_WithoutAClickFirst()
    {
        AddEmptyTab();
        SetClipboard(DataTransferItem.CreateFile(Storage(PictureFile())));
        PressPaste();
        Pump(() => Calc.HasPicture);
        Assert.Equal(400, Calc.Sheet.Picture!.Width);
    }

    [SampleAvaloniaFact]
    public void APastedBitmap_IsLoaded_IntoTheClickedField()
    {
        AddEmptyTab();
        View.Body.PictureField.Focus();
        using var bitmap = new Bitmap(PictureFile());
        SetClipboard(DataTransferItem.Create(DataFormat.Bitmap, bitmap));
        PressPaste();
        Pump(() => Calc.HasPicture);
        Assert.Equal(400, Calc.Sheet.Picture!.Width);
    }

    /// <summary>Ctrl+V in the tab's title box stays the box's own paste.</summary>
    [SampleAvaloniaFact]
    public void PasteInTheTitleBox_LeavesThePicture()
    {
        AddEmptyTab();
        View.FindControl<TextBox>("TitleBox")!.Focus();
        SetClipboard(DataTransferItem.CreateFile(Storage(PictureFile())));
        PressPaste();
        Thread.Sleep(100);
        Pump();
        Assert.False(Calc.HasPicture);
    }
}
