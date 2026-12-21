// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>File ▸ windows and projects.</summary>
[Collection("IconSet")]   // MonoIcons is app-wide
public sealed class ProjectsWindowsTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly string _tmp = Directory.CreateTempSubdirectory("grtproj-").FullName;
    readonly MainWindows _group = new();
    readonly MainWindowViewModel _vm;
    readonly List<(MainWindowViewModel Vm, WindowRect? Rect)> _shown = new();
    readonly List<MainWindowViewModel> _front = new();
    readonly List<MainWindowViewModel> _closed = new();
    readonly List<string> _revealed = new();
    readonly string _a, _b, _c;
    static readonly WindowRect Rect = new(62, 69, 1429, 821, false);

    public ProjectsWindowsTests()
    {
        _group.Show = (vm, r) => _shown.Add((vm, r));
        _group.Front = _front.Add;
        _group.Close = vm =>
        {
            _closed.Add(vm);
            _group.Release(vm);
            return true;
        };
        _vm = NewVm();
        _a = Copy("a");
        _b = Copy("b");
        _c = Copy("c");
    }

    MainWindowViewModel NewVm() =>
        new(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a(), group: _group) { ShowFile = _revealed.Add, Placement = () => Rect };

    string Copy(string name)
    {
        var path = Path.Combine(_tmp, name + ".grtload");
        File.Copy(Samples.First, path);
        return path;
    }

    string ProjectPath(string name = "p") => Path.Combine(_tmp, name + ".grtproject");

    public void Dispose()
    {
        foreach (var vm in _group.All.ToList()) vm.Dispose();
        _vm.Dispose();
        _ws.Dispose();
        _noDb.Dispose();
        Directory.Delete(_tmp, recursive: true);
    }

    async Task<string> SaveProject(MainWindowViewModel vm, string name = "p")
    {
        _dialogs.SaveAnswers.Enqueue(ProjectPath(name));
        await vm.SaveAsProjectCommand.ExecuteAsync(null);
        return ProjectPath(name);
    }

    // ---- projects ----

    [SampleFact]
    public async Task SaveAsProject_WritesGrtsFile_TabsActiveAndWindow_LoadsNotSaved()
    {
        await _vm.OpenPathAsync(_a);
        await _vm.OpenPathAsync(_b);
        await _vm.NewCommand.ExecuteAsync(null);   // unsaved: not part of a project
        _vm.Selected = _vm.Tabs[1];
        _vm.Tabs[1].Document.Set("gun", "GunName", "Test");
        var path = await SaveProject(_vm);

        var file = ProjectFile.Read(path);
        Assert.Equal([_a, _b], file.Items);
        Assert.Equal(1, file.ActiveIdx);
        Assert.Equal(Rect, file.Window);
        Assert.Equal("b.grtproject", _dialogs.SuggestedNames[0]);
        Assert.True(_vm.Tabs[1].Document.Changed);   // the load itself is not saved
        Assert.Equal(path, _vm.Project!.Path);
        Assert.False(_vm.ProjectChanged);
        Assert.Equal(_tmp, _vm.ProjectFolder);
    }

    [SampleFact]
    public async Task SaveAsProject_Again_StartsInTheProjectsFolderWithItsName()
    {
        await _vm.OpenPathAsync(_a);
        await SaveProject(_vm);
        _dialogs.SaveAnswers.Enqueue(null);
        await _vm.SaveAsProjectCommand.ExecuteAsync(null);
        Assert.Equal(_tmp, _dialogs.StartFolders[^1]);
        Assert.Equal("p.grtproject", _dialogs.SuggestedNames[^1]);
    }

    [SampleFact]
    public async Task SaveProjectChanges_WritesWithoutDialog()
    {
        await _vm.OpenPathAsync(_a);
        var path = await SaveProject(_vm);
        await _vm.OpenPathAsync(_b);
        Assert.True(_vm.ProjectChanged);
        var dialogs = _dialogs.SuggestedNames.Count;
        await _vm.SaveProjectCommand.ExecuteAsync(null);
        Assert.Equal(dialogs, _dialogs.SuggestedNames.Count);
        Assert.Equal([_a, _b], ProjectFile.Read(path).Items);
        Assert.False(_vm.ProjectChanged);
    }

    [SampleFact]
    public async Task EnableStates_AsGrt()
    {
        Assert.False(_vm.SaveProjectCommand.CanExecute(null));
        Assert.False(_vm.ShowProjectOnDiskCommand.CanExecute(null));
        Assert.False(_vm.CloseProjectCommand.CanExecute(null));
        Assert.True(_vm.SaveAsProjectCommand.CanExecute(null));
        Assert.True(_vm.OpenProjectCommand.CanExecute(null));
        Assert.True(_vm.NewWindowCommand.CanExecute(null));
        Assert.True(_vm.OpenToNewWindowCommand.CanExecute(null));
        Assert.False(_vm.CloseWindowCommand.CanExecute(null));    // one window
        Assert.False(_vm.ChangeWindowCommand.CanExecute(null));

        await _vm.OpenPathAsync(_a);
        await SaveProject(_vm);
        Assert.True(_vm.SaveProjectCommand.CanExecute(null));
        Assert.True(_vm.ShowProjectOnDiskCommand.CanExecute(null));
        Assert.True(_vm.CloseProjectCommand.CanExecute(null));

        _vm.NewWindowCommand.Execute(null);
        Assert.True(_vm.CloseWindowCommand.CanExecute(null));
        Assert.True(_vm.ChangeWindowCommand.CanExecute(null));
    }

    [SampleFact]
    public async Task Title_HasTheProjectPart_NoStarWhenChanged()
    {
        // No unsaved mark in the title bar, the red tab only; a changed project shows no " *" either.
        await _vm.OpenPathAsync(_a);
        var path = await SaveProject(_vm);
        Assert.Equal($"{BuildInfo.WindowTitle} - {{PROJECT {path}}} - [a]", _vm.Title);
        await _vm.OpenPathAsync(_b);
        Assert.True(_vm.ProjectChanged);
        Assert.Equal($"{BuildInfo.WindowTitle} - {{PROJECT {path}}} - [b]", _vm.Title);
        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        await _vm.CloseProjectCommand.ExecuteAsync(null);
        Assert.Equal($"{BuildInfo.WindowTitle} - [b]", _vm.Title);
    }

    [SampleFact]
    public async Task UnsavedTab_DoesNotChangeTheProject()
    {
        await _vm.OpenPathAsync(_a);
        await SaveProject(_vm);
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.False(_vm.ProjectChanged);
    }

    [SampleFact]
    public async Task CloseProject_Changed_AsksWithTheFileName_CancelKeeps_DiscardDrops_TabsStay()
    {
        await _vm.OpenPathAsync(_a);
        await SaveProject(_vm);
        await _vm.OpenPathAsync(_b);
        _dialogs.SaveChanges.Enqueue(SaveChoice.Cancel);
        await _vm.CloseProjectCommand.ExecuteAsync(null);
        Assert.Equal(["p.grtproject"], _dialogs.Asked);
        Assert.NotNull(_vm.Project);

        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        await _vm.CloseProjectCommand.ExecuteAsync(null);
        Assert.Null(_vm.Project);
        Assert.Equal(2, _vm.Tabs.Count);
        Assert.Equal([_a], ProjectFile.Read(ProjectPath()).Items);
    }

    [SampleFact]
    public async Task CloseProject_Save_WritesThenCloses_Unchanged_DoesNotAsk()
    {
        await _vm.OpenPathAsync(_a);
        await SaveProject(_vm);
        await _vm.CloseProjectCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.Asked);
        Assert.Null(_vm.Project);

        await SaveProject(_vm);
        await _vm.OpenPathAsync(_b);
        _dialogs.SaveChanges.Enqueue(SaveChoice.Save);
        await _vm.CloseProjectCommand.ExecuteAsync(null);
        Assert.Null(_vm.Project);
        Assert.Equal([_a, _b], ProjectFile.Read(ProjectPath()).Items);
    }

    [SampleFact]
    public async Task ShowProjectOnDisk_RevealsTheProjectFile()
    {
        await _vm.OpenPathAsync(_a);
        var path = await SaveProject(_vm);
        _vm.ShowProjectOnDiskCommand.Execute(null);
        Assert.Equal([path], _revealed);
    }

    [SampleFact]
    public async Task OpenProject_GrtWrittenFile_NewWindowWithTabsActiveAndRect()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        var path = ProjectPath("grt");
        File.WriteAllText(path, $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes" ?>
            <GordonsReloadingTool>
            <project>
            <window maximized="true" x="62" y="69" w="1429" h="821" />
            <file path="{_a}" />
            <file active="true" path="{_b}" />
            </project>
            </GordonsReloadingTool>
            """);
        _dialogs.OpenAnswers.Enqueue(path);
        await _vm.OpenProjectCommand.ExecuteAsync(null);

        var (win, rect) = Assert.Single(_shown);
        Assert.NotSame(_vm, win);
        Assert.Equal(new WindowRect(62, 69, 1429, 821, true), rect);
        Assert.Equal(["a", "b"], win.Tabs.Select(t => t.Document.Caption));
        Assert.Equal("b", win.Selected!.Document.Caption);
        Assert.Equal(path, win.Project!.Path);
        Assert.False(win.ProjectChanged);
        Assert.Single(_vm.Tabs);   // the first window keeps its own tab
        Assert.Equal(path, _vm.RecentProjects[0].Path);   // Projects have their own list
    }

    [SampleFact]
    public async Task PlainOpen_OfAProject_OpensItsWindow_AlreadyOpen_ComesToFront()
    {
        await _vm.OpenPathAsync(_a);
        var path = await SaveProject(_vm);
        _dialogs.OpenAnswers.Enqueue(path);
        await _vm.OpenCommand.ExecuteAsync(null);
        Assert.Empty(_shown);              // shown by this window already
        Assert.Equal([_vm], _front);
    }

    [SampleFact]
    public async Task OpenProject_Damaged_ShowsErrorAndNoWindow()
    {
        File.WriteAllText(ProjectPath(), "<GordonsReloadingTool><nope /></GordonsReloadingTool>");
        await _vm.OpenPathAsync(ProjectPath());
        Assert.Single(_dialogs.Errors);
        Assert.Empty(_shown);
        Assert.Single(_group.All);
    }

    [SampleFact]
    public async Task OpenProject_MissingFile_ShowsErrorAndCountsAsChanged()
    {
        new ProjectFile([_a, Path.Combine(_tmp, "gone.grtload")], 0, null).Write(ProjectPath());
        await _vm.OpenPathAsync(ProjectPath());
        var win = Assert.Single(_shown).Vm;
        Assert.Single(win.Tabs);
        Assert.Single(_dialogs.Errors);
        Assert.True(win.ProjectChanged);
    }

    [SampleFact]
    public async Task OpenFile_InvalidPath_ShowsErrorInsteadOfThrowing()
    {
        Assert.Null(await _vm.OpenPathAsync("bad\0name.grtload"));
        Assert.Single(_dialogs.Errors);
    }

    [SampleFact]
    public async Task OpenProject_InvalidPathInside_ShowsErrorAndOpensTheRest()
    {
        File.WriteAllText(ProjectPath(), $"<GordonsReloadingTool><project><file path=\"\" /><file path=\"{_a}\" /></project></GordonsReloadingTool>");
        await _vm.OpenPathAsync(ProjectPath());
        var win = Assert.Single(_shown).Vm;
        Assert.Equal(["a"], win.Tabs.Select(t => t.Document.Caption));
        Assert.Empty(_dialogs.Errors);
    }

    // With the project's loads already open in another window, Open project gave an empty
    // window, and its Save wrote an empty project.
    [SampleFact]
    public async Task OpenProject_LoadsOpenInAnotherWindow_MoveToTheProjectWindow_SaveKeepsThem()
    {
        await _vm.OpenPathAsync(_a);
        await _vm.OpenPathAsync(_b);
        var a = _vm.Tabs[0].Document;
        new ProjectFile([_a, _b], 1, null).Write(ProjectPath());
        await _vm.OpenPathAsync(ProjectPath());

        var win = Assert.Single(_shown).Vm;
        Assert.Equal(["a", "b"], win.Tabs.Select(t => t.Document.Caption));
        Assert.Same(a, win.Tabs[0].Document);     // the same load, edits and all, not a second copy
        Assert.Equal("b", win.Selected!.Document.Caption);
        Assert.Empty(_vm.Tabs);
        Assert.Null(_vm.Selected);
        Assert.False(win.ProjectChanged);
        Assert.Empty(_front);                     // the other window does not come to the front

        await win.SaveProjectCommand.ExecuteAsync(null);
        Assert.Equal([_a, _b], ProjectFile.Read(ProjectPath()).Items);
    }

    [SampleFact]
    public async Task OpenProject_LoadOfAnotherProjectsWindow_Moves_ThatProjectStillHasIt()
    {
        await _vm.OpenPathAsync(_a);
        await _vm.OpenPathAsync(_c);
        var first = await SaveProject(_vm, "first");
        new ProjectFile([_a, _b], 0, null).Write(ProjectPath("second"));
        await _vm.OpenPathAsync(ProjectPath("second"));

        var win = Assert.Single(_shown).Vm;
        Assert.Equal(["a", "b"], win.Tabs.Select(t => t.Document.Caption));
        Assert.Equal(["c"], _vm.Tabs.Select(t => t.Document.Caption));
        Assert.False(_vm.ProjectChanged);         // a is shown in the other window, still the first project's
        await _vm.SaveProjectCommand.ExecuteAsync(null);
        Assert.Equal([_a, _c], ProjectFile.Read(first).Items);
        Assert.Equal(1, ProjectFile.Read(first).ActiveIdx);
    }

    // ---- windows ----

    [SampleFact]
    public void ExportResultsSettings_SharedBySiblings_SavedFromAnyWindow()
    {
        _vm.NewWindowCommand.Execute(null);
        var win = Assert.Single(_shown).Vm;
        var config = ExportResultsConfig.Default with { Format = "json", Curves = false };
        win.ExportResults = config;
        _group.Activate(_vm);
        Assert.Equal(config, _vm.ExportResults);
        Assert.Equal(config, _group.Session().ExportResults);
    }

    // Powder Calibration's list is one for the app. Before, each new window had its own (empty) list and the
    // session kept the active window's, so a list cleared from one window came back from the other at the next start;
    // and Clear did not write the session, so it only stuck when GMP closed normally.
    [SampleFact]
    public async Task CalibrationList_SharedBySiblings_ClearedFromAnyWindow_SessionWrittenAtOnce()
    {
        var measured = Path.Combine(_tmp, "measured.grtload");
        var load = System.Xml.Linq.XDocument.Load(Samples.Load(Samples.Ladder));
        load.Descendants("appendix").Single().Add(new System.Xml.Linq.XElement("measurement",
            new System.Xml.Linq.XAttribute("index", 5), new System.Xml.Linq.XAttribute("title", "Measurement"),
            new System.Xml.Linq.XElement("charge", new System.Xml.Linq.XAttribute("name", "C1"),
                new System.Xml.Linq.XAttribute("value", "0.003"),
                new System.Xml.Linq.XElement("shot", new System.Xml.Linq.XAttribute("name", "Shot #1"),
                    new System.Xml.Linq.XAttribute("velocity", "850"), new System.Xml.Linq.XAttribute("pressure", "0")))));
        GrtLoadFile.Save(new LoadDocument(load), measured);
        _vm.Calibration.Files = [measured];   // the first use's list, back from the session

        await _vm.OpenInNewWindowAsync(_a);
        var win = Assert.Single(_shown).Vm;
        var told = 0;
        _group.SessionChanged = () => told++;
        win.OpenPowderCalibrationCommand.Execute(null);   // the open _a is not added
        var calib = Assert.Single(_dialogs.PowderCalibrations);
        await calib.Ready;
        Assert.Single(calib.Powders);   // the other window's list
        told = 0;
        _dialogs.Confirms.Enqueue(true);
        await calib.ClearCommand.ExecuteAsync(null);
        Assert.Empty(calib.Powders);
        Assert.True(told > 0);   // the session is written at once

        _group.Activate(_vm);   // the session keeps the active window's prefs
        Assert.Null(_group.Session().CalibrationFiles);
        Assert.Empty(_vm.Calibration.Files);
    }

    [SampleFact]
    public void NewWindow_ShowsACascadedWindowWithANewLoad()
    {
        _vm.NewWindowCommand.Execute(null);
        var (win, rect) = Assert.Single(_shown);
        Assert.Null(rect);
        Assert.Equal("noname", Assert.Single(win.Tabs).Header);
        Assert.Empty(_vm.Tabs);
        Assert.Equal(2, _group.All.Count);
    }

    [SampleFact]
    public async Task OpenToNewWindow_OpensThere_AlreadyOpen_ShowsItsWindow()
    {
        await _vm.OpenPathAsync(_a);
        _dialogs.OpenAnswers.Enqueue(_b);
        await _vm.OpenToNewWindowCommand.ExecuteAsync(null);
        var win = Assert.Single(_shown).Vm;
        Assert.Equal("b", Assert.Single(win.Tabs).Document.Caption);
        Assert.Single(_vm.Tabs);

        _dialogs.OpenAnswers.Enqueue(_a);
        await win.OpenToNewWindowCommand.ExecuteAsync(null);
        Assert.Single(_shown);
        Assert.Equal([_vm], _front);
        Assert.Equal(2, _group.All.Count);
    }

    [SampleFact]
    public async Task OpenToNewWindow_BadFile_LeavesNoWindow()
    {
        var bad = Path.Combine(_tmp, "bad.grtload");
        File.WriteAllText(bad, "<nope/>");
        _dialogs.OpenAnswers.Enqueue(bad);
        await _vm.OpenToNewWindowCommand.ExecuteAsync(null);
        Assert.Empty(_shown);
        Assert.Single(_group.All);
    }

    [SampleFact]
    public async Task Open_InOneWindow_OfAFileOpenInAnother_ShowsItThere()
    {
        await _vm.OpenPathAsync(_a);
        var win = NewVm();
        await win.OpenPathAsync(_b);
        await win.OpenPathAsync(_a);
        Assert.Single(win.Tabs);
        Assert.Equal([_vm], _front);
        Assert.Equal("a", _vm.Selected!.Document.Caption);
    }

    [SampleFact]
    public async Task PluginOpen_LandsInTheActiveWindow()
    {
        var win = NewVm();
        _group.Activate(win);
        _ws.Open(_a);   // a plugin's Load_File
        Assert.Single(win.Tabs);
        Assert.Empty(_vm.Tabs);
        _group.Activate(_vm);
        _ws.Open(_b);
        Assert.Single(_vm.Tabs);
        await Task.CompletedTask;
    }

    [SampleFact]
    public async Task ClosingATab_KeepsTheOtherWindowsSelection()
    {
        await _vm.OpenPathAsync(_a);
        var win = NewVm();
        await win.OpenPathAsync(_b);
        await win.OpenPathAsync(_c);
        win.Selected = win.Tabs[0];
        _group.Activate(_vm);
        await _vm.CloseTabCommand.ExecuteAsync(_vm.Tabs[0]);
        Assert.Equal("b", win.Selected!.Document.Caption);
        Assert.Empty(_vm.Tabs);
    }

    [SampleFact]
    public async Task ChangeWindow_BringsTheNextToTheFront_Cycling()
    {
        var two = NewVm();
        var three = NewVm();
        _vm.ChangeWindowCommand.Execute(null);
        two.ChangeWindowCommand.Execute(null);
        three.ChangeWindowCommand.Execute(null);
        Assert.Equal([two, three, _vm], _front);
        Assert.Same(_vm, _group.Active);
        await Task.CompletedTask;
    }

    [SampleFact]
    public async Task CloseWindow_ClosesItsLoads_OthersStay_LastWindowIsKept()
    {
        await _vm.OpenPathAsync(_a);
        var win = NewVm();
        await win.OpenPathAsync(_b);
        win.CloseWindowCommand.Execute(null);
        Assert.Equal([win], _closed);
        Assert.Equal([_a], _ws.Documents.Select(d => d.Path));
        Assert.Equal([_vm], _group.All);
        Assert.False(_vm.CloseWindowCommand.CanExecute(null));

        _group.Release(_vm);   // the last window closing is quitting: its files stay for the session
        Assert.Equal([_vm], _group.All);
        Assert.Single(_ws.Documents);
    }

    [SampleFact]
    public async Task Quit_WhileAQuitIsAsking_JoinsIt_AsksOnce()
    {
        await _vm.OpenPathAsync(_a);
        _vm.Tabs[0].Document.Set("gun", "GunName", "Test");
        var answer = new TaskCompletionSource<SaveChoice>();
        _dialogs.SaveChangesPending = answer;
        var first = _group.QuitAsync();
        var second = _group.QuitAsync();
        Assert.False(second.IsCompleted);
        answer.SetResult(SaveChoice.Cancel);
        Assert.False(await first);
        Assert.False(await second);
        Assert.Equal(["a"], _dialogs.Asked);
        Assert.Empty(_closed);

        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        Assert.True(await _group.QuitAsync());   // a later Quit asks again
        Assert.Equal(["a", "a"], _dialogs.Asked);
    }

    [SampleFact]
    public async Task Quit_AsksInEveryWindow_CancelStops_DiscardClosesAll()
    {
        await _vm.OpenPathAsync(_a);
        var win = NewVm();
        await win.OpenPathAsync(_b);
        _vm.Tabs[0].Document.Set("gun", "GunName", "Test");
        win.Tabs[0].Document.Set("gun", "GunName", "Test");
        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        _dialogs.SaveChanges.Enqueue(SaveChoice.Cancel);
        await _vm.QuitCommand.ExecuteAsync(null);
        Assert.Equal(["a", "b"], _dialogs.Asked);
        Assert.Empty(_closed);
        Assert.False(_group.Quitting);

        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        Assert.True(await _group.QuitAsync());
        Assert.True(_group.Quitting);
        Assert.Equal([_vm, win], _closed);
        Assert.Equal(2, _ws.Documents.Count);   // kept for the session
        Assert.Equal(2, _group.All.Count);
    }

    [SampleFact]
    public async Task Quit_AsksForAChangedProject()
    {
        await _vm.OpenPathAsync(_a);
        await SaveProject(_vm);
        await _vm.OpenPathAsync(_b);
        _dialogs.SaveChanges.Enqueue(SaveChoice.Cancel);
        Assert.False(await _group.QuitAsync());
        Assert.Equal(["p.grtproject"], _dialogs.Asked);
    }

    [SampleFact]
    public async Task Session_HasEveryWindow_FirstAlsoInPaths_AndRestores()
    {
        await _vm.OpenPathAsync(_a);
        var win = NewVm();
        await win.OpenPathAsync(_b);
        await win.OpenPathAsync(_c);
        var project = await SaveProject(win);
        win.Selected = win.Tabs[0];

        var session = _group.Session();
        Assert.Equal([_a], session.Paths);
        Assert.Equal(_tmp, session.ProjectFolder);
        var ws = session.WindowList();
        Assert.Equal(2, ws.Count);
        Assert.Equal(new WindowSession([_b, _c], 0, project, Rect) with { Paths = ws[1].Paths }, ws[1]);
        Assert.Equal([_b, _c], ws[1].Paths);

        using var ws2 = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        var group = new MainWindows();
        using var first = new MainWindowViewModel(ws2, _noDb, TestUserDb.Unused(), _dialogs, a => a(), group: group);
        using var second = new MainWindowViewModel(ws2, _noDb, TestUserDb.Unused(), _dialogs, a => a(), group: group);
        await first.RestoreWindowAsync(ws[0]);
        await second.RestoreWindowAsync(ws[1]);
        Assert.Equal(["a"], first.Tabs.Select(t => t.Document.Caption));
        Assert.Equal(["b", "c"], second.Tabs.Select(t => t.Document.Caption));
        Assert.Equal("b", second.Selected!.Document.Caption);
        Assert.Equal(project, second.Project!.Path);
        Assert.False(second.ProjectChanged);
    }

    [SampleFact]
    public async Task SessionChanged_OnTabOpenCloseAndSave_SoACrashKeepsTheOpenFiles()
    {
        var told = 0;
        _group.SessionChanged = () => told++;
        await _vm.OpenPathAsync(_a);
        Assert.Equal(1, told);
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.Equal(2, told);
        _dialogs.SaveAnswers.Enqueue(Path.Combine(_tmp, "new.grtload"));
        Assert.True(await _vm.SaveAsync(_vm.Selected!, saveAs: false));
        Assert.Equal(3, told);
        _ws.Close(_vm.Selected!.Document);
        Assert.Equal(4, told);
    }

    /// <summary>A new tab order and a View setting are written at once too, not only at a clean exit.</summary>
    [SampleFact]
    public async Task SessionChanged_OnTabMove_AndOnASharedViewSetting_Once()
    {
        NewVm();
        await _vm.OpenPathAsync(_a);
        await _vm.OpenPathAsync(_b);
        var told = 0;
        _group.SessionChanged = () => told++;
        _vm.MoveTab(_vm.Tabs[1], 0);
        Assert.Equal(1, told);
        _vm.Dimensioning = !_vm.Dimensioning;
        Assert.Equal(2, told);
    }

    /// <summary>Starting with a file ("Open with", a file dropped on the program) keeps the last session: its windows
    /// come back and the file opens on top in window 1.</summary>
    [SampleFact]
    public async Task Start_WithAFile_RestoresTheSession_ThenOpensTheFileOnTopInWindow1()
    {
        var session = new[] { new WindowSession([_a], 0), new WindowSession([_b], 0, Rect: Rect) };
        await _vm.StartAsync(session, [_c]);
        Assert.Equal([_a, _c], _vm.Tabs.Select(t => t.Document.Path));
        Assert.Equal(_c, _vm.Selected?.Document.Path);
        var second = Assert.Single(_shown).Vm;
        Assert.Equal([_b], second.Tabs.Select(t => t.Document.Path));
        Assert.Same(_vm, _group.Active);
    }

    /// <summary>Window 1's files are gone (a USB stick out) but window 2's are there: window 1 gets a new load, it is
    /// not left empty.</summary>
    [SampleFact]
    public async Task Start_Window1sFilesGone_Window1GetsANewLoad()
    {
        var gone = Path.Combine(_tmp, "gone.grtload");
        var session = new[] { new WindowSession([gone], 0), new WindowSession([_b], 0) };
        await _vm.StartAsync(session, []);
        var tab = Assert.Single(_vm.Tabs);
        Assert.Null(tab.Document.Path);
        Assert.Equal([_b], Assert.Single(_shown).Vm.Tabs.Select(t => t.Document.Path));
        Assert.Contains(_dialogs.Infos, i => i.Contains(gone));
    }

    /// <summary>The first start with a file opens only that file (no template, no extra new load).</summary>
    [SampleFact]
    public async Task Start_FirstStartWithAFile_OpensOnlyThatFile()
    {
        await _vm.StartAsync(null, [_a]);
        Assert.Equal([_a], _vm.Tabs.Select(t => t.Document.Path));
        Assert.Empty(_shown);
    }

    /// <summary>Loads and projects dropped from a file manager open; other files are left alone.</summary>
    [SampleFact]
    public async Task Drop_OpensTheLoadsAndProjects_NotOtherFiles()
    {
        var picture = Path.Combine(_tmp, "x.jpg");
        File.WriteAllText(picture, "");
        Assert.Equal(["/l/A.GRTLOAD", "/l/B.gmpload", "/l/p.grtproject"], MainWindowViewModel.Openable(["/l/A.GRTLOAD", "/l/B.gmpload", "/l/x.jpg", "/l/p.grtproject"]));
        await _vm.OpenDroppedAsync([picture, _a, _b]);
        Assert.Equal([_a, _b], _vm.Tabs.Select(t => t.Document.Path));
        Assert.Empty(_dialogs.Errors);
    }

    [SampleFact]
    public async Task PowderCalibration_SeesTheTabsOfEveryWindow()
    {
        var win = NewVm();
        await _vm.OpenPathAsync(_a);
        await win.OpenPathAsync(_b);
        Assert.Equal([_a, _b], _vm.OpenDocuments().Select(d => d.Path).Order());
        Assert.Equal([_a, _b], win.OpenDocuments().Select(d => d.Path).Order());
    }

    /// <summary>The note on values not verified yet: once for several files (the last one), not for a file already
    /// open, and once for a project, about its load on top.</summary>
    [SampleFact]
    public async Task VerifyNotice_OncePerOpening_AndPerProject()
    {
        await _vm.OpenPathsAsync([_a, _b]);
        Assert.StartsWith("b: ", Assert.Single(_dialogs.Notes).Message);
        await _vm.OpenPathAsync(_a);   // already open
        Assert.Single(_dialogs.Notes);

        await _vm.OpenInNewWindowAsync(_c);
        Assert.Equal(2, _dialogs.Notes.Count);
        Assert.StartsWith("c: ", _dialogs.Notes[1].Message);

        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        var d = new FakeDialogs();
        using var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), d, a => a());
        File.WriteAllText(ProjectPath(), new ProjectFile([_a, _b], 0, null).ToXml());
        await vm.OpenPathAsync(ProjectPath());
        Assert.Equal(2, vm.Tabs.Count);
        Assert.StartsWith("a: ", Assert.Single(d.Notes).Message);
    }

    [SampleFact]
    public async Task Prefs_AndRecent_AreSharedByAllWindows()
    {
        var win = NewVm();
        _vm.Dimensioning = false;
        Assert.False(win.Dimensioning);
        _vm.ExpertMode = false;
        Assert.False(win.ExpertMode);
        _vm.ArrangementAtStartup = false;
        Assert.False(win.ArrangementAtStartup);
        _vm.VerifyNotice = false;
        Assert.False(win.VerifyNotice);
        _vm.ExpertPanels = Panels.Results;
        Assert.Equal(Panels.Results, win.ExpertPanels);
        _vm.CompactPanels = Panels.Compact;
        Assert.Equal(Panels.Compact, win.CompactPanels);

        var sibling = _vm.Sibling();
        Assert.False(sibling.Dimensioning);
        Assert.False(sibling.ExpertMode);
        Assert.False(sibling.ArrangementAtStartup);
        Assert.False(sibling.VerifyNotice);
        Assert.Equal(Panels.Results, sibling.ExpertPanels);
        Assert.Equal(Panels.Compact, sibling.CompactPanels);
        Assert.Same(_vm.UnitConverter, sibling.UnitConverter);
        Assert.Same(_vm.Recent, sibling.Recent);
        Assert.Same(_vm.ColorPresets, sibling.ColorPresets);   // a new window saves the session with the chosen preset

        await sibling.OpenPathAsync(_a);
        Assert.Equal(_a, _vm.Recent[0].Path);
        Assert.True(_vm.HasRecent);
    }
}

/// <summary>The File menu's window and project items, the toolbar button and closing a window, on real windows.</summary>
public sealed class ProjectsWindowsViewTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly MainWindows _group = new();
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public ProjectsWindowsViewTests()
    {
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), _dialogs, a => Dispatcher.UIThread.Post(a), group: _group);
        _w = new MainWindow(_vm, host: null);
        _w.Show();
    }

    public void Dispose()
    {
        foreach (var vm in _group.All.ToList()) vm.Dispose();
        _w.Close();
        _ws.Dispose();
        _db.Dispose();
    }

    static void Pump()
    {
        for (var i = 0; i < 20; i++) Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void FileMenu_HasTheItemsInGrtsOrder_BoundToTheCommands()
    {
        var file = (MenuItem)_w.FindControl<Menu>("MainMenu")!.Items[0]!;
        var headers = file.Items.OfType<MenuItem>().Select(i => i.Header as string).ToList();
        static string S(string key) => Strings.Get(key);
        Assert.Equal([S("Cmd_New"), S("Cmd_NewWindow"), S("Cmd_Open"), S("Cmd_OpenToNewWindow")], headers.Take(4));
        var projects = new[] { "Cmd_OpenProject", "Menu_RecentProjects", "Cmd_SaveProject", "Cmd_SaveAsProject", "Cmd_ShowProjectOnDisk", "Cmd_CloseProject" }
            .Select(S).ToList();
        var at = headers.IndexOf(projects[0]);
        Assert.Equal(projects, headers.Skip(at).Take(6));
        Assert.Equal([S("Cmd_CloseWindow"), S("Cmd_ChangeWindow"), S("Cmd_Exit")], headers.TakeLast(3));
        var item = file.Items.OfType<MenuItem>().Single(i => (string?)i.Header == S("Cmd_SaveAsProject"));
        Assert.Same(_vm.SaveAsProjectCommand, item.Command);
    }

    [AvaloniaFact]
    public void Toolbar_OpenToNewWindow_HasTheFolderWinIcon()
    {
        var button = _w.GetVisualDescendants().OfType<Button>().Single(b => b.Command == _vm.OpenToNewWindowCommand);
        Assert.Equal("folder_win", ((ToolbarIcon)button.Content!).Icon);
    }

    [AvaloniaFact]
    public void Place_PutsTheWindowAtTheRect_OffScreen_Refused()
    {
        var w = new MainWindow();
        Assert.True(w.Place(new WindowRect(100, 120, 900, 700, false)));
        Assert.Equal(new PixelPoint(100, 120), w.Position);
        Assert.Equal(WindowStartupLocation.Manual, w.WindowStartupLocation);
        Assert.False(new MainWindow().Place(new WindowRect(-30000, -30000, 900, 700, false)));
        Assert.False(new MainWindow().Place(null));
    }

    [AvaloniaFact]
    public void Placement_IsTheWindowsBounds()
    {
        _w.Position = new PixelPoint(50, 60);
        Pump();
        var r = _vm.Placement!();
        Assert.Equal((50, 60, false), (r.X, r.Y, r.Maximized));
        Assert.True(r.Width > 0 && r.Height > 0);
    }

    /// <summary>GRT's Tabs_PrepareTabColors: in a window with a saved project every tab takes the project colours
    /// (color_tabpanel_project_bg for the selected tab, _bg_inactive for the others, _border_selected for the selected
    /// tab's border); without a project, the plain ones.</summary>
    [SampleAvaloniaFact]
    public async Task ProjectWindow_TintsItsTabs_AsGrt()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        await _vm.NewCommand.ExecuteAsync(null);
        Pump();
        var tabs = _w.FindControl<TabControl>("Tabs")!;
        Assert.Equal(2, tabs.ItemCount);
        TabItem Tab(int i) => (TabItem)tabs.ContainerFromIndex(i)!;
        var selected = tabs.SelectedIndex;
        Border Root(TabItem t) => t.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_LayoutRoot");
        Color Res(string key) => ((ISolidColorBrush)_w.FindResource(key)!).Color;
        Color Of(IBrush? b) => ((ISolidColorBrush)b!).Color;

        Assert.Equal(Res("GrtTabBg"), Of(Root(Tab(selected)).Background));
        Assert.Equal(Res("GrtTabBgInactive"), Of(Tab(1 - selected).Background));

        _vm.Project = new ProjectLink(Path.Combine(Path.GetTempPath(), "p.grtproject"), []);
        Pump();
        Assert.Equal(Res("GrtTabProjectBg"), Of(Root(Tab(selected)).Background));
        Assert.Equal(Res("GrtTabProjectBorder"), Of(Root(Tab(selected)).BorderBrush));
        Assert.Equal(Res("GrtTabProjectBgInactive"), Of(Tab(1 - selected).Background));
        Assert.NotEqual(Res("GrtTabBg"), Res("GrtTabProjectBg"));

        _vm.Project = null;
        Pump();
        Assert.Equal(Res("GrtTabBg"), Of(Root(Tab(selected)).Background));
        Assert.Equal(Res("GrtTabBgInactive"), Of(Tab(1 - selected).Background));
    }

    [AvaloniaFact]
    public void ClosingASecondWindow_AsksForItsLoads_ThenItsFilesClose()
    {
        _vm.NewWindowCommand.Execute(null);
        Pump();
        var second = _group.All[1];
        var w2 = new MainWindow(second, host: null);
        w2.Show();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (second.Tabs.Count < 1 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        var doc = Assert.Single(second.Tabs).Document;
        doc.Set("gun", "GunName", "Test");
        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        w2.Close();
        Pump();
        Assert.Single(_dialogs.Asked);
        Assert.Equal([_vm], _group.All);
        Assert.DoesNotContain(doc, _ws.Documents);
        Assert.False(w2.IsVisible);
        second.Dispose();
    }
}
