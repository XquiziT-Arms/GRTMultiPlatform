// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The file tab's context menu: New Tab, Create copy, Create copy (with attachments),
/// Show file on disk, Close.</summary>
public sealed class TabContextMenuTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grttabmenu-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db;
    readonly FakeDialogs _dialogs = new();
    readonly List<string> _shown = new();
    readonly MainWindowViewModel _vm;
    readonly string _path;

    public TabContextMenuTests()
    {
        _db = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), _dialogs, a => Dispatcher.UIThread.Post(a))
            { ShowFile = p => _shown.Add(p) };
        _path = Path.Combine(_dir, "308 Win (2).grtload");
        File.Copy(Samples.Load(Samples.Ladder), _path);
    }

    public void Dispose()
    {
        _vm.Dispose();
        _db.Dispose();
        _ws.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    void Pump(Func<bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!until() && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
    }

    DocumentViewModel OpenSample()
    {
        var doc = _ws.Open(_path);
        Pump(() => _vm.Selected?.Document == doc);
        return _vm.Selected!;
    }

    [SampleAvaloniaFact]
    public void CreateCopy_OpensAnUnsavedCopyInANewTab_NamedWithTheNextNumber()
    {
        var tab = OpenSample();
        _vm.CreateCopyCommand.Execute(tab);
        Pump(() => _vm.Tabs.Count == 2 && _vm.Selected != tab);
        var copy = _vm.Selected!;
        Assert.NotSame(tab, copy);
        Assert.Null(copy.Document.Path);
        Assert.Equal("308 Win (3)", copy.Header);
        Assert.True(copy.Changed);
        Assert.Null(copy.Document.Xml.Root!.Element("InnerBallistikInput")!.Element("appendix"));
        Assert.Equal(tab.Document.Get("propellant", "mass"), copy.Document.Get("propellant", "mass"));

        _vm.CreateCopyWithAttachmentsCommand.Execute(tab);
        Pump(() => _vm.Tabs.Count == 3);
        Assert.NotNull(_vm.Selected!.Document.Xml.Root!.Element("InnerBallistikInput")!.Element("appendix"));
        Assert.Equal("308 Win (4)", _vm.Selected.Header);
        Assert.True(_vm.Selected.Changed);
    }

    // The copy's path line shows the source folder at once, and saving puts it there.
    [SampleAvaloniaFact]
    public async Task Copy_ShowsItsPathInTheSourceFolder_AndSavesThereWithoutAsking()
    {
        var tab = OpenSample();
        _vm.CreateCopyCommand.Execute(tab);
        Pump(() => _vm.Tabs.Count == 2 && _vm.Selected != tab);
        var copy = _vm.Selected!;
        var target = Path.Combine(_dir, "308 Win (3).grtload");
        Assert.Equal(target, copy.PathText);
        Assert.False(_vm.ShowOnDiskCommand.CanExecute(copy));

        Assert.True(await _vm.SaveAsync(copy, saveAs: false));
        Assert.Empty(_dialogs.SuggestedNames);
        Assert.True(File.Exists(target));
        Assert.Equal(target, copy.Document.Path);
        Assert.Equal("308 Win (3)", copy.Header);
    }

    [SampleAvaloniaFact]
    public async Task Copy_WhoseTargetAppearedMeanwhile_AsksWhereToSave_InTheSourceFolder()
    {
        var tab = OpenSample();
        _vm.CreateCopyCommand.Execute(tab);
        Pump(() => _vm.Tabs.Count == 2 && _vm.Selected != tab);
        File.WriteAllText(Path.Combine(_dir, "308 Win (3).grtload"), "keep");
        Assert.False(await _vm.SaveAsync(_vm.Selected!, saveAs: false));
        Assert.Equal("308 Win (3).grtload", _dialogs.SuggestedNames[^1]);
        Assert.Equal(_dir, _dialogs.StartFolders[^1]);
        Assert.Equal("keep", File.ReadAllText(Path.Combine(_dir, "308 Win (3).grtload")));
    }

    [SampleAvaloniaFact]
    public async Task SavingACopyAs_SuggestsItsName()
    {
        var tab = OpenSample();
        _vm.CreateCopyCommand.Execute(tab);
        Pump(() => _vm.Tabs.Count == 2 && _vm.Selected != tab);
        await _vm.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal("308 Win (3).grtload", _dialogs.SuggestedNames[^1]);
    }

    [SampleAvaloniaFact]
    public async Task ShowFileOnDisk_ShowsTheSavedFile_DisabledForAnUnsavedLoad()
    {
        var tab = OpenSample();
        Assert.True(_vm.ShowOnDiskCommand.CanExecute(tab));
        _vm.ShowOnDiskCommand.Execute(tab);
        Assert.Equal([_path], _shown);

        _vm.NewCommand.Execute(null);
        Pump(() => _vm.Tabs.Count == 2);
        var untitled = _vm.Selected!;
        Assert.False(_vm.ShowOnDiskCommand.CanExecute(untitled));
        var changed = 0;
        _vm.ShowOnDiskCommand.CanExecuteChanged += (_, _) => changed++;
        _dialogs.SaveAnswers.Enqueue(Path.Combine(_dir, "new.grtload"));
        await _vm.SaveCommand.ExecuteAsync(null);
        Assert.True(changed > 0);
        Assert.True(_vm.ShowOnDiskCommand.CanExecute(untitled));
    }

    [SampleAvaloniaFact]
    public void TheTabHeader_HasGrtsContextMenu()
    {
        var w = new MainWindow(_vm, host: null);
        w.Show();
        try
        {
            var tab = OpenSample();
            var tabs = w.FindControl<TabControl>("Tabs")!;
            Pump(() => tabs.ContainerFromIndex(0) != null);
            var header = tabs.ContainerFromIndex(0)!.GetVisualDescendants<Control>().First(c => c.ContextMenu != null);
            var items = header.ContextMenu!.Items.OfType<MenuItem>().ToList();
            Assert.Equal(new[] { "Cmd_NewTab", "Cmd_CreateCopy", "Cmd_CreateCopyWithAttachments", "Cmd_ShowFileOnDisk", "Cmd_CloseTab" }
                .Select(Strings.Get), items.Select(i => (string?)i.Header));
            header.ContextMenu.Open(header);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new System.Windows.Input.ICommand[]
                { _vm.NewCommand, _vm.CreateCopyCommand, _vm.CreateCopyWithAttachmentsCommand, _vm.ShowOnDiskCommand, _vm.CloseTabCommand },
                items.Select(i => i.Command));
            Assert.All(items.Skip(1), i => Assert.Same(tab, i.CommandParameter));

            items[3].Command!.Execute(items[3].CommandParameter);
            Assert.Equal([_path], _shown);
            header.ContextMenu.Close();
        }
        finally { w.Close(); }
    }
}
