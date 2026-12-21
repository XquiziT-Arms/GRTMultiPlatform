// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A load with unsaved changes has its tab name in red, as in GRT.</summary>
public sealed class TabChangedColorTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grttabred-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db;
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public TabChangedColorTests()
    {
        _db = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        _w = new MainWindow(_vm, host: null) { Width = 1200, Height = 700 };
        _w.Show();
    }

    public void Dispose()
    {
        _w.Close();
        _vm.Dispose();
        _db.Dispose();
        _ws.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    void Pump(Func<bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!until() && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    TextBlock Title(DocumentViewModel tab) => _w.GetVisualDescendants().OfType<TextBlock>()
        .Single(t => t.Name == "TabTitle" && t.DataContext == tab);

    IBrush Red => _w.TryFindResource("GrtDanger", _w.ActualThemeVariant, out var r) ? (IBrush)r! : throw new Exception("no GrtDanger");

    [SampleAvaloniaFact]
    public async Task ChangedLoad_TabNameTurnsRed_AndBackAfterSave()
    {
        var path = Path.Combine(_dir, "308 Win.grtload");
        File.Copy(Samples.Load(Samples.Ladder), path);
        var doc = _ws.Open(path);
        Pump(() => _vm.Selected?.Document == doc);
        var tab = _vm.Selected!;
        Assert.False(tab.Changed);
        Assert.NotEqual(Red, Title(tab).Foreground);

        doc.Set("propellant", "mass", "43");
        Pump(() => tab.Changed && Title(tab).Classes.Contains("changed"));
        Assert.True(tab.Changed);
        Assert.Equal(Red, Title(tab).Foreground);

        Assert.True(await _vm.SaveAsync(tab, saveAs: false));
        Pump(() => !Title(tab).Classes.Contains("changed"));
        Assert.False(tab.Changed);
        Assert.NotEqual(Red, Title(tab).Foreground);
    }

    [SampleAvaloniaFact]
    public void UndoBackToTheSavedValue_TabNameIsNoLongerRed()
    {
        var path = Path.Combine(_dir, "308 Win.grtload");
        File.Copy(Samples.Load(Samples.Ladder), path);
        var doc = _ws.Open(path);
        Pump(() => _vm.Selected?.Document == doc);
        var tab = _vm.Selected!;

        doc.Set("propellant", "mass", "43");
        Pump(() => Title(tab).Classes.Contains("changed"));
        Assert.Equal(Red, Title(tab).Foreground);

        _vm.UndoCommand.Execute(null);
        Pump(() => !Title(tab).Classes.Contains("changed"));
        Assert.False(tab.Changed);
        Assert.DoesNotContain("*", tab.Header);
        Assert.NotEqual(Red, Title(tab).Foreground);

        _vm.RedoCommand.Execute(null);
        Pump(() => Title(tab).Classes.Contains("changed"));
        Assert.True(tab.Changed);
        Assert.Equal(Red, Title(tab).Foreground);
    }
}
