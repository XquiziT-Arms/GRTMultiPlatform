// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A load dragged from a file manager onto the main window opens like File ▸ Open.</summary>
public sealed class MainWindowDropTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtdrop-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db;
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public MainWindowDropTests()
    {
        _db = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        _w = new MainWindow(_vm, host: null) { Width = 1200, Height = 700 };
        _w.Show();
        Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();   // hit testing needs a rendered frame
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose()
    {
        _w.Close();
        _vm.Dispose();
        _db.Dispose();
        _ws.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [SampleAvaloniaFact]
    public void DroppedLoad_Opens()
    {
        var path = Path.Combine(_dir, "308 Win.grtload");
        File.Copy(Samples.Load(Samples.Ladder), path);
        var at = new Point(600, 350);   // somewhere inside the window, over one of its controls
        var accepted = DragDropEffects.None;   // what the window answers, read after its own handler
        _w.AddHandler(DragDrop.DragOverEvent, (_, e) => accepted = e.DragEffects, handledEventsToo: true);
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(_w.StorageProvider.TryGetFileFromPathAsync(path).GetAwaiter().GetResult()!));
        const DragDropEffects all = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
        _w.DragDrop(at, RawDragEventType.DragEnter, data, all, RawInputModifiers.None);
        _w.DragDrop(at, RawDragEventType.DragOver, data, all, RawInputModifiers.None);
        Assert.Equal(DragDropEffects.Copy, accepted);
        _w.DragDrop(at, RawDragEventType.Drop, data, all, RawInputModifiers.None);

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (_vm.Selected?.Document.Path != path && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
        Assert.Equal(path, _vm.Selected?.Document.Path);
    }
}
