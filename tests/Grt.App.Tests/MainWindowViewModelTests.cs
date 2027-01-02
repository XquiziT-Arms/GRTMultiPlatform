// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Headless.XUnit;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

[Collection("IconSet")]   // MonoIcons sets the app-wide IconSet.Mono; the print preview prefs are app-wide too
public sealed class MainWindowViewModelTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly string _tmp = Directory.CreateTempSubdirectory("grtapp-").FullName;
    readonly MainWindowViewModel _vm;

    public MainWindowViewModelTests() => _vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a());

    public void Dispose()
    {
        _vm.Dispose();
        _ws.Dispose();
        _noDb.Dispose();
        Directory.Delete(_tmp, recursive: true);
    }

    /// <summary>A new user with no load open can start the gun database from the toolbar / Ctrl+F4:
    /// it opens stand-alone (nothing to apply to), New saves a gun with no load's projectile in it, and the gun can
    /// be copied and edited from there.</summary>
    [Fact]
    public async Task GunDb_WithNoLoadOpen_OpensStandAlone_AndNewSavesAGun()
    {
        using var u = new TempUserDb();
        var d = new FakeDialogs { OnEditGun = e => { e.Name = "First Rifle"; return true; } };
        using var vm = new MainWindowViewModel(_ws, _noDb, u.Db, d, a => a());
        Assert.Null(vm.Selected);
        Assert.True(vm.OpenGunDbCommand.CanExecute(null));

        await vm.OpenGunDbCommand.ExecuteAsync(null);
        var gunDb = Assert.Single(d.GunDbs);
        Assert.True(gunDb.IsStandalone);
        Assert.False(gunDb.CanApply);
        Assert.Empty(d.GunNoMatchCanSelect);   // no "No exact match" question without a load

        await gunDb.NewCommand.ExecuteAsync(null);
        var row = Assert.Single(gunDb.Rows);
        Assert.Equal("First Rifle", row.Name);
        Assert.NotNull(row.Settings);
        Assert.Same(row, gunDb.Selected);
        Assert.False(gunDb.CanApply);
        d.OnEditGun = _ => true;   // New with a copy: kept under the editor's free name
        await gunDb.CopyCommand.ExecuteAsync(null);
        gunDb.SaveCommand.Execute(null);
        Assert.Equal(["First Rifle", "First Rifle Copy1"], gunDb.Rows.Select(r => r.Name));
    }

    [Fact]
    public async Task New_AddsSelectedTab()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        var tab = Assert.Single(_vm.Tabs);
        Assert.Same(tab, _vm.Selected);
        Assert.Equal("noname", tab.Header);
    }

    [Fact]
    public async Task PowderCalibration_OnAnUnsavedLoad_OpensWithItsOwnList()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        _vm.OpenPowderCalibrationCommand.Execute(null);
        var calib = Assert.Single(_dialogs.PowderCalibrations);
        await calib.Ready;
        Assert.Empty(calib.Powders);
        Assert.Empty(_dialogs.Infos);
    }

    [Fact]
    public void PowderCalibration_WithNoLoadOpen_Opens()
    {
        _vm.OpenPowderCalibrationCommand.Execute(null);
        Assert.Single(_dialogs.PowderCalibrations);
        Assert.Empty(_dialogs.Infos);
    }

    [Fact]
    public async Task OpenAndSave_StartInTheLoadsFolder_UntilTheLoadIsSaved()
    {
        var loads = Directory.CreateDirectory(Path.Combine(_tmp, "Loads")).FullName;
        using var vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a()) { LoadsFolder = loads };
        await vm.NewCommand.ExecuteAsync(null);
        await vm.OpenCommand.ExecuteAsync(null);
        var saved = Path.Combine(_tmp, "elsewhere", "x.grtload");
        Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
        _dialogs.SaveAnswers.Enqueue(saved);
        await vm.SaveAsync(vm.Selected!, saveAs: false);
        await vm.OpenCommand.ExecuteAsync(null);
        await vm.SaveAsync(vm.Selected!, saveAs: true);
        Assert.Equal([loads, loads, Path.GetDirectoryName(saved), Path.GetDirectoryName(saved)], _dialogs.StartFolders);
    }

    [Fact]
    public async Task OpenAndSave_WithNoLoadOpen_StartInTheFolderLastUsed_AndTheSessionKeepsIt()
    {
        var loads = Directory.CreateDirectory(Path.Combine(_tmp, "Loads")).FullName;
        var group = new MainWindows();
        using var vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a(), group: group) { LoadsFolder = loads };
        var saved = Path.Combine(_tmp, "work", "x.grtload");
        Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
        await vm.NewCommand.ExecuteAsync(null);
        _dialogs.SaveAnswers.Enqueue(saved);
        await vm.SaveAsync(vm.Selected!, saveAs: false);
        await vm.CloseTabCommand.ExecuteAsync(vm.Selected);
        Assert.Empty(vm.Tabs);
        await vm.OpenCommand.ExecuteAsync(null);                 // nothing open: the folder saved to, not Loads
        await vm.NewCommand.ExecuteAsync(null);
        await vm.SaveAsync(vm.Selected!, saveAs: true);          // a new load's Save as starts there too
        Assert.Equal([loads, Path.GetDirectoryName(saved), Path.GetDirectoryName(saved)], _dialogs.StartFolders);
        Assert.Equal(Path.GetDirectoryName(saved), group.Session().LoadFolder);

        var other = new MainWindows { LoadFolder = Path.Combine(_tmp, "gone") };   // a folder since removed
        using var vm2 = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a(), group: other) { LoadsFolder = loads };
        await vm2.OpenCommand.ExecuteAsync(null);
        Assert.Equal(loads, _dialogs.StartFolders[^1]);
    }

    [SampleFact]
    public async Task Open_TwiceSameFile_OneTab()
    {
        _dialogs.OpenAnswers.Enqueue(Samples.First);
        _dialogs.OpenAnswers.Enqueue(Samples.First);
        await _vm.OpenCommand.ExecuteAsync(null);
        await _vm.OpenCommand.ExecuteAsync(null);
        Assert.Single(_vm.Tabs);
    }

    [Fact]
    public async Task Open_BadFile_ShowsError()
    {
        var bad = Path.Combine(_tmp, "bad.grtload");
        File.WriteAllText(bad, "<nope/>");
        await _vm.OpenPathAsync(bad);
        Assert.Empty(_vm.Tabs);
        Assert.Single(_dialogs.Errors);
    }

    string SavedWithPrimer(bool dropAsGrt)
    {
        var path = Path.Combine(_tmp, "primer.grtload");
        var doc = LoadDocument.CreateNew();
        doc.Set("propellant", "primer", "CCI BR-4");
        GrtLoadFile.Save(doc, path);
        if (dropAsGrt)
        {
            var x = System.Xml.Linq.XDocument.Load(path);
            System.Xml.Linq.Extensions.Remove(x.Descendants("input").Where(i => (string?)i.Attribute("name") == "primer"));
            x.Save(path);
        }
        return path;
    }

    [Fact]
    public async Task Open_FileGrtSaved_SaysWhichGmpFieldsCameBack()
    {
        await _vm.OpenPathAsync(SavedWithPrimer(dropAsGrt: true));
        var alert = Assert.Single(_dialogs.Alerts);
        Assert.Equal(Strings.Get("GmpFields_Title"), alert.Title);
        Assert.Contains("Primer", alert.Message);
        Assert.Equal("CCI BR-4", _vm.Selected!.Document.Get("propellant", "primer"));
    }

    [Fact]
    public async Task Open_FileGmpSaved_NoAlert()
    {
        await _vm.OpenPathAsync(SavedWithPrimer(dropAsGrt: false));
        Assert.Single(_vm.Tabs);
        Assert.Empty(_dialogs.Alerts);
    }

    [SampleFact]
    public async Task WorkspaceOpenFromAnotherThread_AddsOneTabViaPost()
    {
        var queue = new List<Action>();
        using var vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => { lock (queue) queue.Add(a); });
        await Task.Run(() => _ws.Open(Samples.First));   // plugin Load_File
        await Task.Run(() => _ws.Open(Samples.First));   // already open: only activates
        Assert.Empty(vm.Tabs);                           // nothing touched off the UI thread
        lock (queue) foreach (var a in queue) a();
        Assert.Single(vm.Tabs);
        Assert.Same(vm.Tabs[0], vm.Selected);
    }

    [Fact]
    public async Task SelectingATab_PutsItOnTop()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        await _vm.NewCommand.ExecuteAsync(null);
        _vm.Selected = _vm.Tabs[0];
        Assert.Same(_vm.Tabs[0].Document, _ws.OnTop);
    }

    [SampleFact]
    public async Task SaveAs_WritesFile_ClearsChanged()
    {
        await _vm.OpenPathAsync(Samples.First);
        var tab = _vm.Tabs[0];
        tab.Document.Set("gun", "GunName", "Test");
        var target = Path.Combine(_tmp, "copy.grtload");
        _dialogs.SaveAnswers.Enqueue(target);
        Assert.True(await _vm.SaveAsync(tab, saveAs: true));
        Assert.True(File.Exists(target));
        Assert.False(tab.Document.Changed);
        Assert.Equal("copy", tab.Header);
    }

    [SampleFact]
    public async Task SaveAs_Failure_ShowsError_KeepsChanged()
    {
        await _vm.OpenPathAsync(Samples.First);
        var tab = _vm.Tabs[0];
        var oldPath = tab.Document.Path;
        tab.Document.Set("gun", "GunName", "Test");
        _dialogs.SaveAnswers.Enqueue(Path.Combine(_tmp, "no-such-dir", "x.grtload"));
        Assert.False(await _vm.SaveAsync(tab, saveAs: true));
        Assert.Single(_dialogs.Errors);
        Assert.True(tab.Document.Changed);
        Assert.Equal(oldPath, tab.Document.Path);
    }

    [Fact]
    public async Task Save_Untitled_AsksForAPath()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.False(await _vm.SaveAsync(_vm.Tabs[0], saveAs: false));   // cancelled dialog
        Assert.Empty(_dialogs.Errors);
    }

    async Task<DocumentViewModel> OpenCopyAsync(string name = "load")
    {
        var path = Path.Combine(_tmp, name + ".grtload");
        File.Copy(Samples.First, path);
        await _vm.OpenPathAsync(path);
        return _vm.Selected!;
    }

    /// <summary>Refresh with unsaved changes asks first; Cancel keeps them.</summary>
    [SampleFact]
    public async Task RefreshChanged_Cancel_KeepsTheChanges()
    {
        var tab = await OpenCopyAsync();
        tab.Document.Set("gun", "GunName", "Test");
        await _vm.RefreshCommand.ExecuteAsync(null);
        Assert.Single(_dialogs.Asked);
        Assert.Equal("Test", tab.Document.Get("gun", "GunName"));
        Assert.True(tab.Document.Changed);
    }

    [SampleFact]
    public async Task RefreshChanged_Reload_BringsBackTheSavedLoadInTheSameTab()
    {
        var first = await OpenCopyAsync("first");
        var tab = await OpenCopyAsync("second");
        var saved = tab.Document.Get("gun", "GunName");
        tab.Document.Set("gun", "GunName", "Test");
        _dialogs.Confirms.Enqueue(true);
        await _vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(saved, tab.Document.Get("gun", "GunName"));
        Assert.Equal("second", tab.Header);
        Assert.False(_vm.UndoCommand.CanExecute(null));
        Assert.Equal([first, tab], _vm.Tabs);
        Assert.Same(tab, _vm.Selected);
    }

    [SampleFact]
    public async Task RefreshUnchanged_ReloadsWithoutAsking_PicksUpTheFileOnDisk()
    {
        var tab = await OpenCopyAsync();
        var other = GrtLoadFile.Open(tab.Document.Path!);
        other.Set("gun", "GunName", "Edited elsewhere");
        GrtLoadFile.Save(other, tab.Document.Path!);
        await _vm.RefreshCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.Asked);
        Assert.Equal("Edited elsewhere", tab.Document.Get("gun", "GunName"));
    }

    [Fact]
    public async Task Refresh_Untitled_IsOff_UntilSaved()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.False(_vm.RefreshCommand.CanExecute(null));
        _dialogs.SaveAnswers.Enqueue(Path.Combine(_tmp, "new.grtload"));
        await _vm.SaveAsync(_vm.Tabs[0], saveAs: false);
        Assert.True(_vm.RefreshCommand.CanExecute(null));
    }

    [SampleFact]
    public async Task Refresh_MissingFile_ShowsTheErrorAndKeepsTheTab()
    {
        var tab = await OpenCopyAsync();
        tab.Document.Set("gun", "GunName", "Test");
        File.Delete(tab.Document.Path!);
        _dialogs.Confirms.Enqueue(true);
        await _vm.RefreshCommand.ExecuteAsync(null);
        Assert.Single(_dialogs.Errors);
        Assert.Equal("Test", tab.Document.Get("gun", "GunName"));
        Assert.Same(tab, Assert.Single(_vm.Tabs));
    }

    [SampleFact]
    public async Task CloseChanged_Cancel_KeepsTab()
    {
        await _vm.OpenPathAsync(Samples.First);
        _vm.Tabs[0].Document.Set("gun", "GunName", "Test");
        _dialogs.SaveChanges.Enqueue(SaveChoice.Cancel);
        await _vm.CloseTabCommand.ExecuteAsync(_vm.Tabs[0]);
        Assert.Single(_vm.Tabs);
    }

    [SampleFact]
    public async Task CloseChanged_Discard_ClosesTab()
    {
        await _vm.OpenPathAsync(Samples.First);
        _vm.Tabs[0].Document.Set("gun", "GunName", "Test");
        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        await _vm.CloseTabCommand.ExecuteAsync(_vm.Tabs[0]);
        Assert.Empty(_vm.Tabs);
        Assert.Empty(_ws.Documents);
    }

    [SampleFact]
    public async Task Quit_AsksOnlyForChangedDocuments_CancelStops()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        await _vm.OpenPathAsync(Samples.First);
        _vm.Tabs[1].Document.Set("gun", "GunName", "Test");
        _dialogs.SaveChanges.Enqueue(SaveChoice.Cancel);
        Assert.False(await _vm.ConfirmCloseAllAsync());
        Assert.Single(_dialogs.Asked);
    }

    [Fact]
    public void StaleSwitchedPosts_DoNotLivelock()
    {
        var queue = new List<Action>();
        void Drain() { List<Action> batch; lock (queue) { batch = [.. queue]; queue.Clear(); } foreach (var a in batch) a(); }
        // New computes each load on the thread pool and its Computed posts land in the queue whenever that finishes
        // (late on a busy machine); held back here so the queue only has the switch posts this test is about
        var computes = new ManualResetEventSlim();
        var ws = new Workspace(new Settings(), compute: (x, s) => { computes.Wait(); return LadderDriver.Compute(x, s); });
        try
        {
            using var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), _dialogs, a => { lock (queue) queue.Add(a); });
            var a = ws.New();
            var b = ws.New();
            Drain();
            var tabA = vm.Tabs.First(t => t.Document == a);
            vm.Selected = tabA;
            ws.SetOnTop(b);
            for (var i = 0; i < 10 && queue.Count > 0; i++) Drain();
            Assert.Empty(queue);
            Assert.Same(vm.Selected!.Document, ws.OnTop);
        }
        finally
        {
            ws.Dispose();
            computes.Set();
        }
    }

    [Fact]
    public void NoHost_NoPluginItems() => Assert.Empty(_vm.PluginItems);

    [Fact]
    public void RefreshPlugins_PicksUpPluginsLoadedAfterConstruction()
    {
        var pluginDir = Path.Combine(_tmp, "plugins");
        Directory.CreateDirectory(Path.Combine(pluginDir, "a"));
        File.WriteAllText(Path.Combine(pluginDir, "a", "com.grt.plugin.xml"), """
            <GordonsReloadingTool>
              <plugin name="t" id="com.t.a" version="1" provider="t" description="d" launch-type="ondemand"
                      launch-windows="x" launch-linux="x" launch-macos="x">
                <menu><menuitem id="go" label="Go"/></menu>
              </plugin>
            </GordonsReloadingTool>
            """);
        File.WriteAllText(Path.Combine(pluginDir, "a", "x"), "");
        using var host = new Grt.PluginHost.PluginHost(_ws, ColorPresets.Default(),
            new PluginHostOptions { Start = _ => null, ToolPort = null });
        using var vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a(), host);
        Assert.Empty(vm.PluginItems);
        host.Start(pluginDir);
        vm.RefreshPlugins();
        Assert.Equal("Go", Assert.Single(vm.PluginItems).Label);
        vm.RefreshPlugins();
        Assert.Single(vm.PluginItems);
    }

    [Fact]
    public void RefreshPlugins_MenuItemsToTheMenu_ToolbarItemsToTheToolbarWithTheirIcons()
    {
        var pluginDir = Path.Combine(_tmp, "plugins");
        Directory.CreateDirectory(Path.Combine(pluginDir, "a", "media"));
        File.WriteAllText(Path.Combine(pluginDir, "a", "com.grt.plugin.xml"), """
            <GordonsReloadingTool>
              <plugin name="t" id="com.t.a" version="1" provider="t" description="d" launch-type="ondemand"
                      launch-windows="x" launch-linux="x" launch-macos="x">
                <menu><menuitem id="go" label="Go"/></menu>
                <toolbar>
                  <toolbaritem id="tb" label="Tb" tooltip="Tip" icon="media\t.png"/>
                  <toolbaritem id="tc" label="Tc" icon="media/missing.png"/>
                </toolbar>
              </plugin>
            </GordonsReloadingTool>
            """);
        File.WriteAllText(Path.Combine(pluginDir, "a", "x"), "");
        File.WriteAllText(Path.Combine(pluginDir, "a", "media", "t.png"), "");
        using var host = new Grt.PluginHost.PluginHost(_ws, ColorPresets.Default(),
            new PluginHostOptions { Start = _ => null, ToolPort = null });
        host.Start(pluginDir);
        using var vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a(), host);
        vm.RefreshPlugins();
        Assert.Equal("Go", Assert.Single(vm.PluginItems).Label);   // GRT: menu items in the menu only
        Assert.Equal(new[] { "Tb", "Tc" }, vm.PluginButtons.Select(b => b.Item.Label));
        Assert.Equal(Path.Combine(pluginDir, "a", "media", "t.png"), vm.PluginButtons[0].IconPath);
        Assert.Null(vm.PluginButtons[1].IconPath);   // missing file: the plug glyph
        Assert.Equal("Tip", vm.PluginButtons[0].Tip);
        Assert.Equal("Tc", vm.PluginButtons[1].Tip);   // no tooltip: the label
    }

    [Fact]
    public async Task UseImperial_SwitchesTheSelectedTab_UseMetricSwitchesBack()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        _vm.UseImperialCommand.Execute(null);
        Assert.True(_vm.Selected!.IsImperial);
        _vm.UseMetricCommand.Execute(null);
        Assert.False(_vm.Selected.IsImperial);
    }

    /// <summary>View ▸ Change all units to ▸ default: GRT's per-key defaults, a mixed set, saved in the session.</summary>
    [Fact]
    public async Task UseDefaultUnits_SetsGrtsPerKeyDefaults_SavedInTheSession()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        _vm.UseDefaultUnitsCommand.Execute(null);
        var tab = _vm.Selected!;
        Assert.True(tab.IsDefaultUnits);
        Assert.False(tab.IsMetric);
        Assert.False(tab.IsImperial);
        Assert.Same(UnitCatalog.Grain, _ws.Units["charge", Quantity.Mass]);
        Assert.Same(UnitCatalog.Millimetre, _ws.Units["oal", Quantity.Length]);
        Assert.Equal("system=default", _vm.LastOpen().Units);
        _vm.UseMetricCommand.Execute(null);
        Assert.True(tab.IsMetric);
        Assert.False(tab.IsDefaultUnits);
    }

    [Fact]
    public void UseImperial_WithoutATab_DoesNothing()
    {
        _vm.UseImperialCommand.Execute(null);
        Assert.Null(_vm.Selected);
    }

    [Fact]
    public async Task About_ShowsTheAboutWindow()
    {
        await _vm.AboutCommand.ExecuteAsync(null);
        Assert.Equal(1, _dialogs.AboutShown);
        Assert.Empty(_dialogs.Infos);
    }

    [Fact]
    public void Title_NoTab_IsAppTitle()
    {
        Assert.Equal(BuildInfo.WindowTitle, _vm.Title);
    }

    [SampleFact]
    public async Task SaveAs_OntoAFileOpenInAnotherTab_IsRefused_BothStayAsTheyWere()
    {
        var a = CopyOf("a");
        var before = File.ReadAllBytes(a);
        await _vm.OpenPathAsync(a);
        await _vm.NewCommand.ExecuteAsync(null);
        var untitled = _vm.Selected!;
        _dialogs.SaveAnswers.Enqueue(a);

        Assert.False(await _vm.SaveAsync(untitled, saveAs: true));

        Assert.Equal(Strings.Format("Error_SaveOpenInTab", a), Assert.Single(_dialogs.Errors));
        Assert.Null(untitled.Document.Path);
        Assert.Equal(before, File.ReadAllBytes(a));
    }

    [SampleFact]
    public async Task SaveAs_OntoItsOwnFile_Saves()
    {
        var a = CopyOf("a");
        await _vm.OpenPathAsync(a);
        _dialogs.SaveAnswers.Enqueue(a);
        Assert.True(await _vm.SaveAsync(_vm.Selected!, saveAs: true));
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task SaveAndSaveAs_NeedATab()
    {
        Assert.False(_vm.SaveCommand.CanExecute(null));
        Assert.False(_vm.SaveAsCommand.CanExecute(null));
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.True(_vm.SaveCommand.CanExecute(null));
        Assert.True(_vm.SaveAsCommand.CanExecute(null));
        _ws.Close(_vm.Selected!.Document);
        Assert.False(_vm.SaveCommand.CanExecute(null));
        Assert.False(_vm.SaveAsCommand.CanExecute(null));
    }

    [Fact]
    public async Task Title_Untitled()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.Equal(BuildInfo.WindowTitle + " - [noname]", _vm.Title);
    }

    [Fact]
    public async Task Title_FollowsSaveAs()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _dialogs.SaveAnswers.Enqueue(Path.Combine(_tmp, "My Load.grtload"));
        await _vm.SaveAsCommand.ExecuteAsync(null);
        Assert.Contains(nameof(_vm.Title), changed);
        Assert.Equal(BuildInfo.WindowTitle + " - [My Load]", _vm.Title);
    }

    [Fact]
    public async Task Title_AndTab_HaveNoStar_ForUnsavedChanges_TheRedTabShowsThem()   // "C", like GRT
    {
        await _vm.NewCommand.ExecuteAsync(null);
        _vm.Selected!.Document.Set("gun", "GunName", "Test");
        Assert.True(_vm.Selected.Changed);
        Assert.Equal("noname", _vm.Selected.Header);
        Assert.Equal(BuildInfo.WindowTitle + " - [noname]", _vm.Title);
    }

    string CopyOf(string name)
    {
        var path = Path.Combine(_tmp, name + ".grtload");
        File.Copy(Samples.First, path);
        return path;
    }

    [SampleFact]
    public async Task LastOpen_SavedFilesInTabOrder_SelectedOnTop_UntitledLeftOut()
    {
        var a = CopyOf("a");
        var b = CopyOf("b");
        await _vm.OpenPathAsync(a);
        await _vm.NewCommand.ExecuteAsync(null);
        await _vm.OpenPathAsync(b);

        var session = _vm.LastOpen();

        Assert.Equal([a, b], session.Paths);
        Assert.Equal(1, session.OnTop);
    }

    [SampleFact]
    public async Task LastOpen_RemembersTheUnitTable()
    {
        await _vm.OpenPathAsync(CopyOf("a"));
        Assert.Same(UnitSet.Metric, _vm.LastOpen().UnitTable());

        _ws.SetUnits(UnitSet.Metric.With("oal", UnitCatalog.Inch));

        Assert.Same(UnitCatalog.Inch, _vm.LastOpen().UnitTable()["oal", Quantity.Length]);
        Assert.False(_vm.LastOpen().Imperial);   // the old switch is never written
    }

    [SampleFact]
    public async Task Restore_OpensTheFiles_PutsTheSavedOneOnTop()
    {
        var a = CopyOf("a");
        var b = CopyOf("b");

        await _vm.RestoreWindowAsync(new WindowSession([a, b], 0));

        Assert.Equal(["a", "b"], _vm.Tabs.Select(t => t.Header));
        Assert.Equal("a", _vm.Selected?.Header);
    }

    [Fact]
    public async Task FirstStart_OpensOneNewEmptyLoad()
    {
        using var vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a()) { LoadsFolder = _tmp };

        await vm.StartAsync(null, []);

        var tab = Assert.Single(vm.Tabs);
        Assert.Null(tab.Document.Path);
        Assert.Empty(vm.Recent);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Open_ANonXmlFile_SaysItIsNotALoad()   // not the XML parser's "Data at the root level ..."
    {
        var path = Path.Combine(_tmp, "letter.grtload");
        File.WriteAllText(path, "Dear Charlie,");

        await _vm.OpenPathAsync(path);

        Assert.Empty(_vm.Tabs);
        Assert.Equal(Strings.Format("Error_NotALoad", path), Assert.Single(_dialogs.Errors));
    }

    [SampleFact]
    public async Task Restore_SkipsAMissingFile_AndReturnsItForOneMessage()
    {
        var a = CopyOf("a");
        var gone = Path.Combine(_tmp, "gone.grtload");

        var missing = await _vm.RestoreWindowAsync(new WindowSession([gone, a], 0));

        Assert.Equal("a", Assert.Single(_vm.Tabs).Header);
        Assert.Equal("a", _vm.Selected?.Header);
        Assert.Empty(_dialogs.Errors);
        Assert.Equal([gone], missing);
    }

    [Fact]
    public async Task TellMissing_OneMessageListingTheFiles_NoneWhenNothingIsMissing()
    {
        await _vm.TellMissingAsync([]);
        Assert.Empty(_dialogs.Infos);

        var x = Path.Combine(_tmp, "x.grtload");
        var y = Path.Combine(_tmp, "y.grtload");
        await _vm.TellMissingAsync([x, y]);

        Assert.Equal(Strings.Format("Session_Missing", x + Environment.NewLine + y), Assert.Single(_dialogs.Infos));
    }

    [SampleFact]
    public async Task Restore_AFileThatFailsUnexpectedly_ShowsTheError_TheOthersStillOpen()
    {
        var odd = SavedWithPrimer(dropAsGrt: true);   // its "GMP fields came back" alert fails
        var a = CopyOf("a");
        _dialogs.AlertThrows = new InvalidOperationException("boom");

        await _vm.RestoreWindowAsync(new WindowSession([odd, a], 1));

        Assert.Contains(_vm.Tabs, t => t.Document.Path == a);
        Assert.Equal(Strings.Format("Error_OpenFailed", odd, "boom"), Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public async Task ViewMetric_ResetsAMixedTable_AndTicksFollow()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        _ws.SetUnits(UnitSet.Metric.With("oal", UnitCatalog.Inch));
        Assert.False(_vm.Selected!.IsMetric);
        _vm.UseImperialCommand.Execute(null);
        Assert.True(_vm.Selected.IsImperial);
        _vm.UseMetricCommand.Execute(null);
        Assert.Same(UnitSet.Metric, _ws.Units);
        Assert.True(_vm.Selected.IsMetric);
    }

    [SampleFact]
    public async Task Open_And_Save_PutTheFileOnTopOfRecent()
    {
        var a = CopyOf("a");
        var b = CopyOf("b");
        await _vm.OpenPathAsync(a);
        await _vm.OpenPathAsync(b);
        Assert.Equal([b, a], _vm.Recent.Select(r => r.Path));
        await _vm.SaveAsync(_vm.Tabs.Single(t => t.Document.Path == a), saveAs: false);
        Assert.Equal([a, b], _vm.Recent.Select(r => r.Path));
        Assert.Equal("a.grtload", _vm.Recent[0].Name);
        Assert.True(_vm.HasRecent);
    }

    [Fact]
    public void Recent_SameNameInTwoFolders_ShowsTheFolders_AndUnderscoresStayLiteral()
    {
        var a = Path.Combine(_tmp, "A", "308 Win.grtload");
        var b = Path.Combine(_tmp, "B", "308 Win.grtload");
        var c = Path.Combine(_tmp, "my_load.grtload");
        _vm.LoadRecent([a, b, c]);
        Assert.Equal(["308 Win.grtload (A)", "308 Win.grtload (B)", "my__load.grtload"], _vm.Recent.Select(r => r.Label));
        Assert.Equal([a, b, c], _vm.Recent.Select(r => r.Path));
    }

    [SampleFact]
    public async Task Open_SeveralFilesAtOnce_OpensEach_TheLastSelected()
    {
        var a = CopyOf("a");
        var b = CopyOf("b");
        _dialogs.OpenManyAnswers.Enqueue([a, b]);
        await _vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal([a, b], _vm.Tabs.Select(t => t.Document.Path));
        Assert.Equal(b, _vm.Selected!.Document.Path);
    }

    [Fact]
    public async Task Untitled_NeverInRecent()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.Empty(_vm.Recent);
        Assert.False(_vm.HasRecent);
    }

    [SampleFact]
    public async Task OpenRecent_MissingFile_ShowsTheErrorAndDropsIt()
    {
        var gone = Path.Combine(_tmp, "gone.grtload");
        var kept = CopyOf("kept");
        _vm.LoadRecent([gone, kept]);
        await _vm.OpenRecentCommand.ExecuteAsync(_vm.Recent[0]);
        Assert.Single(_dialogs.Errors);
        Assert.Equal([kept], _vm.Recent.Select(r => r.Path));
    }

    [SampleFact]
    public async Task OpenRecent_OpensAndMovesUp()
    {
        var a = CopyOf("a");
        var b = CopyOf("b");
        _vm.LoadRecent([a, b]);
        await _vm.OpenRecentCommand.ExecuteAsync(_vm.Recent[1]);
        Assert.Equal(b, _vm.Selected!.Document.Path);
        Assert.Equal([b, a], _vm.Recent.Select(r => r.Path));
    }

    [SampleFact]
    public async Task Restore_LeavesTheRecentOrderAlone()
    {
        var a = CopyOf("a");
        var b = CopyOf("b");
        _vm.LoadRecent([a, b]);
        await _vm.RestoreWindowAsync(new WindowSession([b, a], 0));
        Assert.Equal([a, b], _vm.Recent.Select(r => r.Path));
    }

    [SampleFact]
    public async Task LastOpen_KeepsRecentAndUnits()
    {
        var a = CopyOf("a");
        await _vm.OpenPathAsync(a);
        _ws.SetUnits(UnitSet.Metric.With("mc", UnitCatalog.Grain));
        var s = _vm.LastOpen();
        Assert.Equal([a], s.Recent);
        Assert.Equal(_ws.Units.ToCfg(), s.Units);
    }

    [Fact]
    public async Task UndoRedo_ActOnTheSelectedTab()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        var doc = _vm.Selected!.Document;
        Assert.False(_vm.UndoCommand.CanExecute(null));
        int raised = 0;
        _vm.UndoCommand.CanExecuteChanged += (_, _) => raised++;
        doc.Set("caliber", "CaliberName", "X");
        Assert.True(raised > 0);
        Assert.True(_vm.UndoCommand.CanExecute(null));
        _vm.UndoCommand.Execute(null);
        Assert.Null(doc.Get("caliber", "CaliberName"));
        Assert.True(_vm.RedoCommand.CanExecute(null));
        _vm.RedoCommand.Execute(null);
        Assert.Equal("X", doc.Get("caliber", "CaliberName"));
        raised = 0;
        await _vm.NewCommand.ExecuteAsync(null);   // a new tab comes on top: its history is empty
        Assert.True(raised > 0);
        Assert.False(_vm.UndoCommand.CanExecute(null));
    }

    [Fact]
    public void DrawingFlags_OnByDefault_TogglesFlip()
    {
        Assert.True(_vm.Dimensioning);
        Assert.True(_vm.ValuesTable);
        _vm.ToggleDimensioningCommand.Execute(null);
        _vm.ToggleValuesTableCommand.Execute(null);
        Assert.False(_vm.Dimensioning);
        Assert.False(_vm.ValuesTable);
    }

    [Fact]
    public void DrawingFlags_SavedInLastOpen_AndLoaded()
    {
        _vm.ToggleValuesTableCommand.Execute(null);
        var session = _vm.LastOpen();
        Assert.True(session.Dimensioning);
        Assert.False(session.ValuesTable);

        _vm.LoadDrawingFlags(new LastOpen([], 0, Dimensioning: false));
        Assert.False(_vm.Dimensioning);
        Assert.True(_vm.ValuesTable);   // missing -> on
    }

    [Fact]
    public void DrawingEffects_OffByDefault_Toggle_SavedAndLoaded()
    {
        Assert.False(_vm.Effect3D);
        Assert.False(_vm.Glow);
        _vm.ToggleEffect3DCommand.Execute(null);
        _vm.ToggleGlowCommand.Execute(null);
        Assert.True(_vm.Effect3D);
        Assert.True(_vm.Glow);
        var session = _vm.LastOpen();
        Assert.True(session.Effect3D);
        Assert.True(session.Glow);

        _vm.LoadDrawingFlags(new LastOpen([], 0, Effect3D: true));
        Assert.True(_vm.Effect3D);
        Assert.False(_vm.Glow);   // missing -> off
    }

    [Fact]
    public void PropellantGraph_OnByDefault_Toggles_SavedAndLoaded()
    {
        Assert.True(_vm.PropellantGraph);
        _vm.TogglePropellantGraphCommand.Execute(null);
        Assert.False(_vm.PropellantGraph);
        Assert.False(_vm.LastOpen().PropellantGraph);

        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.True(_vm.PropellantGraph);   // missing -> on
        _vm.LoadDrawingFlags(new LastOpen([], 0, PropellantGraph: false));
        Assert.False(_vm.PropellantGraph);
    }

    /// <summary>View ▸ Inspector / Tool Tips, on by default, kept in the session.</summary>
    [Fact]
    public void Inspector_OnByDefault_Toggles_SavedAndLoaded()
    {
        Assert.True(_vm.Inspector);
        Assert.Null(_vm.LastOpen().Inspector);   // on is the default, not written
        _vm.ToggleInspectorCommand.Execute(null);
        Assert.False(_vm.Inspector);
        Assert.False(_vm.LastOpen().Inspector);

        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.True(_vm.Inspector);   // missing -> on
        _vm.LoadDrawingFlags(new LastOpen([], 0, Inspector: false));
        Assert.False(_vm.Inspector);
    }

    /// <summary>View ▸ Expert mode (GRT's ViewExpertMode, on in Gordon's cfg): off shows the compact list in every tab.</summary>
    [Fact]
    public async Task ExpertMode_OnByDefault_SwitchesEveryTab_SavedAndLoaded()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.True(_vm.ExpertMode);
        Assert.False(_vm.Selected!.Compact);
        _vm.ToggleExpertModeCommand.Execute(null);
        Assert.False(_vm.ExpertMode);
        Assert.True(_vm.Selected!.Compact);
        Assert.False(_vm.LastOpen().ExpertMode);
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.True(_vm.Selected!.Compact);   // a new tab opens in the chosen mode

        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.True(_vm.ExpertMode);   // missing -> on
        Assert.All(_vm.Tabs, t => Assert.False(t.Compact));
        _vm.LoadDrawingFlags(new LastOpen([], 0, ExpertMode: false));
        Assert.False(_vm.ExpertMode);
    }

    /// <summary>View ▸ Show property fields ▸ (GRT's Arrangement_AutoRemoveInsert): each item shows or hides one panel.
    /// Expert mode and compact keep their own sets (GRT's ViewFieldArrangement / ViewFieldArrangementCompact; Gordon's
    /// compact cfg is the compact list and the results only), for every tab and kept in the session.</summary>
    [Fact]
    public async Task ShowPropertyFields_TogglesPanels_PerMode_SavedAndLoaded()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.Equal(Panels.ExpertLayout, _vm.ShownPanels);
        Assert.Equal(Panels.Caliber | Panels.Projectile | Panels.Propellant | Panels.Drawing | Panels.Results, Panels.ExpertLayout);
        Assert.Equal(Panels.Compact | Panels.Results, Panels.CompactLayout);
        Assert.Equal(Panels.ExpertLayout, _vm.Selected!.Panels);

        _vm.TogglePanelCommand.Execute(Panels.Drawing);
        Assert.Equal(Panels.ExpertLayout & ~Panels.Drawing, _vm.ShownPanels);
        Assert.Equal(_vm.ShownPanels, _vm.Selected!.Panels);

        _vm.ExpertMode = false;
        Assert.Equal(Panels.CompactLayout, _vm.ShownPanels);
        Assert.Equal(Panels.CompactLayout, _vm.Selected!.Panels);
        _vm.TogglePanelCommand.Execute(Panels.Drawing);
        Assert.Equal(Panels.CompactLayout | Panels.Drawing, _vm.Selected!.Panels);
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.Equal(Panels.CompactLayout | Panels.Drawing, _vm.Selected!.Panels);   // a new tab opens with the set

        var saved = _vm.LastOpen();
        Assert.Equal((int)(Panels.ExpertLayout & ~Panels.Drawing), saved.ExpertPanels);
        Assert.Equal((int)(Panels.CompactLayout | Panels.Drawing), saved.CompactPanels);

        _vm.LoadDrawingFlags(new LastOpen([], 0));   // missing -> GRT's layouts
        Assert.Equal(Panels.ExpertLayout, _vm.ExpertPanels);
        Assert.Equal(Panels.CompactLayout, _vm.CompactPanels);
        _vm.LoadDrawingFlags(new LastOpen([], 0, ExpertPanels: (int)Panels.Results | 0x400, CompactPanels: (int)Panels.Compact));
        Assert.Equal(Panels.Results, _vm.ExpertPanels);   // unknown bits dropped
        Assert.Equal(Panels.Compact, _vm.CompactPanels);
        Assert.All(_vm.Tabs, t => Assert.Equal(Panels.Results, t.Panels));
    }

    /// <summary>GRT's LayoutChooseWin: shown at start while View ▸ Show Arrangement Selection Window at Startup is on
    /// (GRT's ViewExpertModeFirstChoose, on in Gordon's cfg); a picture sets Expert mode, Skip keeps it, and
    /// "Don't show this again" turns the menu item off.</summary>
    [Fact]
    public async Task ArrangementWindow_AtStart_SetsExpertMode_UntilTurnedOff()
    {
        Assert.True(_vm.ArrangementAtStartup);
        _dialogs.Arrangements.Enqueue((false, false));   // Compact
        await _vm.ChooseArrangementAtStartAsync();
        Assert.False(_vm.ExpertMode);
        Assert.True(_vm.ArrangementAtStartup);

        _dialogs.Arrangements.Enqueue((null, true));   // Skip, don't show again
        await _vm.ChooseArrangementAtStartAsync();
        Assert.False(_vm.ExpertMode);
        Assert.False(_vm.ArrangementAtStartup);
        Assert.False(_vm.LastOpen().ArrangementAtStartup);

        await _vm.ChooseArrangementAtStartAsync();   // off: not shown
        Assert.Equal(2, _dialogs.ArrangementsShown);

        _vm.ToggleArrangementAtStartupCommand.Execute(null);
        Assert.True(_vm.ArrangementAtStartup);
        _dialogs.Arrangements.Enqueue((true, false));   // Expert Mode
        await _vm.ChooseArrangementAtStartAsync();
        Assert.True(_vm.ExpertMode);

        _vm.LoadDrawingFlags(new LastOpen([], 0, ArrangementAtStartup: false));
        Assert.False(_vm.ArrangementAtStartup);
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.True(_vm.ArrangementAtStartup);   // missing -> on
    }

    /// <summary>Opening a load with values not verified yet explains the red, orange and green boxes and lists those
    /// values; "Don't show this again" turns the View menu's item off.</summary>
    [SampleFact]
    public async Task VerifyNotice_OnOpen_UntilTurnedOff()
    {
        string Copy(string name)
        {
            var p = Path.Combine(_tmp, name + ".grtload");
            File.Copy(Samples.First, p);
            return p;
        }
        Assert.True(_vm.VerifyNotice);
        await _vm.OpenPathAsync(Copy("a"));
        var (title, message, checkbox) = Assert.Single(_dialogs.Notes);
        Assert.Equal(Strings.Get("Verify_Title"), title);
        Assert.Equal(Strings.Get("Arrangement_DontShow"), checkbox);
        Assert.StartsWith(Strings.Format("Verify_Open", "a"), message);
        Assert.Contains(Strings.Get("Field_Measure_Legend"), message);
        Assert.EndsWith(_vm.Selected!.MeasureNote!, message);
        Assert.True(_vm.VerifyNotice);

        // every value verified: nothing to explain
        var done = Copy("done");
        var doc = GrtLoadFile.Open(done);
        foreach (var (section, name) in Measured.Fields) Measured.Confirm(doc, section, name);
        Assert.Empty(Measured.Unconfirmed(doc));
        GrtLoadFile.Save(doc, done);
        await _vm.OpenPathAsync(done);
        Assert.Single(_dialogs.Notes);

        _dialogs.NoteChecked = true;
        await _vm.OpenPathAsync(Copy("b"));
        Assert.Equal(2, _dialogs.Notes.Count);
        Assert.False(_vm.VerifyNotice);
        Assert.False(_vm.LastOpen().VerifyNotice);
        await _vm.OpenPathAsync(Copy("c"));
        Assert.Equal(2, _dialogs.Notes.Count);

        _vm.ToggleVerifyNoticeCommand.Execute(null);
        Assert.True(_vm.VerifyNotice);
        await _vm.OpenPathAsync(Copy("d"));
        Assert.Equal(3, _dialogs.Notes.Count);
    }

    /// <summary>A new load: once its cartridge, projectile and powder are all picked, the note says their values are
    /// defaults to verify; picking again, or in a copy of a load, doesn't repeat it.</summary>
    [Fact]
    public async Task VerifyNotice_OnANewLoad_OnceAllThreeArePicked()
    {
        using var u = new TempUserDb();
        var d = new FakeDialogs();
        using var vm = new MainWindowViewModel(_ws, _noDb, u.Db, d, a => a());
        await vm.NewCommand.ExecuteAsync(null);
        Assert.Empty(d.Notes);

        async Task Pick(string table, string name)
        {
            var blank = DbEntry.Blank(table).With(DbEntry.NameColumn(table), name);
            var e = u.Db.Add(table, table == "caliber" ? blank : blank.With("mname", "Mk"));
            d.PickAnswer = new DbItem(0, table == "caliber" ? "" : "Mk", name, "", "", e);
            var tab = vm.Selected!;
            await tab.PickCommand.ExecuteAsync(tab.Groups.Single(g => g.Def.Section == table));
        }
        await Pick("caliber", "Test Cal");
        await Pick("propellant", "Test Powder");
        Assert.Empty(d.Notes);
        await Pick("projectile", "Test Bullet");
        Assert.StartsWith(Strings.Get("Verify_New"), Assert.Single(d.Notes).Message);

        await Pick("propellant", "Other Powder");
        Assert.Single(d.Notes);
        vm.CreateCopyCommand.Execute(vm.Selected);
        Assert.Equal(2, vm.Tabs.Count);
        await Pick("propellant", "Third Powder");
        Assert.Single(d.Notes);
    }

    [Fact]
    public async Task DiagramMode_SwitchesEveryTab_FollowsTheChartToggle_SavedAndLoaded()   // GRT's ViewDiagramMode
    {
        await _vm.NewCommand.ExecuteAsync(null);
        var first = _vm.Selected!;
        Assert.Equal(ChartAxis.Travel, _vm.DiagramMode);
        Assert.Equal(0, _vm.LastOpen().DiagramMode);

        _vm.UseTimeAxisCommand.Execute(null);
        Assert.Equal(ChartAxis.Time, first.Axis);
        Assert.Equal(1, _vm.LastOpen().DiagramMode);
        await _vm.NewCommand.ExecuteAsync(null);
        var second = _vm.Selected!;
        Assert.NotSame(first, second);
        Assert.Equal(ChartAxis.Time, second.Axis);   // a new tab opens in the current mode

        first.Axis = ChartAxis.Travel;               // the chart's own p/x toggle
        Assert.Equal(ChartAxis.Travel, _vm.DiagramMode);
        Assert.Equal(ChartAxis.Travel, second.Axis);
        Assert.Equal(0, _vm.LastOpen().DiagramMode);

        _vm.LoadDrawingFlags(new LastOpen([], 0, DiagramMode: 1));
        Assert.Equal(ChartAxis.Time, _vm.DiagramMode);
        Assert.All(_vm.Tabs, t => Assert.Equal(ChartAxis.Time, t.Axis));
        _vm.LoadDrawingFlags(new LastOpen([], 0));   // missing -> GRT's default p/l
        Assert.Equal(ChartAxis.Travel, _vm.DiagramMode);
        _vm.LoadDrawingFlags(new LastOpen([], 0, DiagramMode: 1));
        _vm.LoadDrawingFlags(new LastOpen([], 0, DiagramMode: 7));   // bad -> p/l (GRT: Val, 0 unless 1)
        Assert.Equal(ChartAxis.Travel, _vm.DiagramMode);
        _vm.UseTimeAxisCommand.Execute(null);
        _vm.UseTravelAxisCommand.Execute(null);
        Assert.All(_vm.Tabs, t => Assert.Equal(ChartAxis.Travel, t.Axis));
    }

    [Fact]
    public async Task Dispose_StopsFollowingTheTabs()   // as a closed tab: no handler left on it
    {
        var vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var tab = vm.Selected!;
        vm.Dispose();

        tab.Axis = ChartAxis.Time;

        Assert.Equal(ChartAxis.Travel, vm.DiagramMode);
    }

    /// <summary>The database lists' column widths are kept with the session (GRT's WinListColumnWidths).</summary>
    [Fact]
    public void DbColumnWidths_SavedAndLoaded()
    {
        DbColumnPrefs.Clear();
        Assert.Null(_vm.LastOpen().DbColumns);
        DbColumnPrefs.Set("caliber", "4,70,*,150,100,60,90,90");
        Assert.Equal("4,70,*,150,100,60,90,90", _vm.LastOpen().DbColumns!["caliber"]);
        DbColumnPrefs.Clear();
        _vm.LoadDrawingFlags(new LastOpen([], 0, DbColumns: new Dictionary<string, string> { ["projectile"] = "4,*,70,60,60,60,60,70,80,80,80" }));
        Assert.Equal("4,*,70,60,60,60,60,70,80,80,80", DbColumnPrefs.Get("projectile"));
        Assert.Null(DbColumnPrefs.Get("caliber"));
        DbColumnPrefs.Clear();
    }

    /// <summary>The ladder strip's ▤▲/▼ order. GRT keeps it nowhere (not saved); a tester asked for it
    /// to be kept like the p/x – p/t switch, which is the app-wide session pref ViewDiagramMode.</summary>
    [Fact]
    public async Task LadderOrder_SwitchesEveryTab_FollowsTheStripButton_SavedAndLoaded()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        var first = _vm.Selected!;
        Assert.False(_vm.LadderDescending);
        Assert.Null(_vm.LastOpen().LadderDescending);

        first.LadderDescending = true;               // the strip's own button
        Assert.True(_vm.LadderDescending);
        Assert.True(_vm.LastOpen().LadderDescending);
        await _vm.NewCommand.ExecuteAsync(null);
        var second = _vm.Selected!;
        Assert.True(second.LadderDescending);        // a new tab opens in the current order
        second.LadderDescending = false;
        Assert.False(first.LadderDescending);
        Assert.Null(_vm.LastOpen().LadderDescending);   // GRT's default ▲ is saved as missing

        _vm.LoadDrawingFlags(new LastOpen([], 0, LadderDescending: true));
        Assert.All(_vm.Tabs, t => Assert.True(t.LadderDescending));
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.All(_vm.Tabs, t => Assert.False(t.LadderDescending));
    }

    /// <summary>The results menu's trace Hermite filter and rise-time calibration (GRT's DiagramCurvePtcHermite /
    /// DiagramCurvePtcTimeCalibration, both off by default): every tab follows, saved as missing when off.</summary>
    [Fact]
    public async Task TraceHermiteAndCalibrate_ReachEveryTab_SavedAndLoaded()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.Null(_vm.LastOpen().TraceHermite);
        Assert.Null(_vm.LastOpen().TraceCalibrate);
        _vm.TraceHermite = true;
        _vm.TraceCalibrate = true;
        Assert.True(_vm.Selected!.TraceHermite);
        Assert.True(_vm.Selected.TraceCalibrate);
        Assert.True(_vm.LastOpen().TraceHermite);
        Assert.True(_vm.LastOpen().TraceCalibrate);
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.True(_vm.Selected!.TraceHermite);   // a new tab opens with the current switches

        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.All(_vm.Tabs, t => Assert.False(t.TraceHermite || t.TraceCalibrate));
        _vm.LoadDrawingFlags(new LastOpen([], 0, TraceHermite: true, TraceCalibrate: true));
        Assert.All(_vm.Tabs, t => Assert.True(t.TraceHermite && t.TraceCalibrate));
    }

    /// <summary>The toolbar's drawing button opens the chamber while the Chamber tab is picked, so its tip says so and
    /// follows the tab.</summary>
    [Fact]
    public void DrawingTip_FollowsTheDrawingTab()
    {
        Assert.Equal("Cartridge drawing", _vm.DrawingTip);
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _vm.DrawingActive = 1;
        Assert.Equal("Chamber drawing", _vm.DrawingTip);
        Assert.Contains(nameof(_vm.DrawingTip), changed);
        _vm.DrawingActive = 0;
        Assert.Equal("Cartridge drawing", _vm.DrawingTip);
        Assert.Contains(MenuModel.Toolbar, e => e.Key == "Cmd_CartridgeDrawing" && e.TipPath == nameof(_vm.DrawingTip));
    }

    /// <summary>The Drawing pane's Cartridge | Chamber tabs, GRT's pref ViewDrawingActive (written by
    /// MainEditWin.cdiaTabs_TabChange, read by every cdiaTabs_Open, the Caliber DB window's too).</summary>
    [Fact]
    public void DrawingActive_PicksThePanelAndTheLargeView_SavedAndLoaded_AndStartsTheCaliberDb()
    {
        Assert.Equal((0, DrawingKind.Cartridge, DrawingKind.Cartridge), (_vm.DrawingActive, _vm.DrawingKind, _vm.ZoomDrawingKind));
        Assert.Null(_vm.LastOpen().DrawingActive);
        _vm.DrawingActive = 1;
        Assert.Equal((DrawingKind.ChamberPanel, DrawingKind.Chamber), (_vm.DrawingKind, _vm.ZoomDrawingKind));
        Assert.Equal(1, _vm.LastOpen().DrawingActive);

        _vm.OpenCaliberDbCommand.Execute(null);
        Assert.Equal(1, _dialogs.DbWindows.Last().Vm.DrawingIndex);
        _vm.DrawingActive = 0;
        _vm.OpenProjectileDbCommand.Execute(null);   // another table: a new window, the cartridge again
        _vm.LoadDrawingFlags(new LastOpen([], 0, DrawingActive: 1));
        Assert.Equal(1, _vm.DrawingActive);
        _vm.LoadDrawingFlags(new LastOpen([], 0, DrawingActive: 5));   // GRT clamps to 0..1
        Assert.Equal(1, _vm.DrawingActive);
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Equal(0, _vm.DrawingActive);
    }

    /// <summary>GRT's ViewResultsTitleSummaryConfig and ViewResultsValueConfig: one pair for the app, every tab
    /// shows them, kept in the session; blank is GRT's default and is saved as missing.</summary>
    [Fact]
    public async Task ResultValues_SetEveryTab_SavedAndLoaded()
    {
        await _vm.NewCommand.ExecuteAsync(null);
        var first = _vm.Selected!;
        Assert.Null(_vm.LastOpen().ResultsLists);
        Assert.Null(_vm.LastOpen().ResultsSummary);

        _vm.ResultsLists = "MaxPressure\n\nImpulse";
        _vm.ResultsSummary = "==~~work.CaliberName~~==";
        Assert.Equal("MaxPressure\n\nImpulse", first.ResultsLists);
        Assert.Equal("==~~work.CaliberName~~==", first.ResultsSummary);
        await _vm.NewCommand.ExecuteAsync(null);
        Assert.Equal("MaxPressure\n\nImpulse", _vm.Selected!.ResultsLists);   // a new tab opens with them
        Assert.Equal("==~~work.CaliberName~~==", _vm.Selected!.ResultsSummary);
        Assert.Equal("MaxPressure\n\nImpulse", _vm.LastOpen().ResultsLists);
        Assert.Equal("==~~work.CaliberName~~==", _vm.LastOpen().ResultsSummary);

        _vm.ResultsLists = " \n";
        Assert.Null(_vm.LastOpen().ResultsLists);

        _vm.LoadDrawingFlags(new LastOpen([], 0, ResultsLists: "Impulse", ResultsSummary: "x"));
        Assert.All(_vm.Tabs, t => Assert.Equal("Impulse", t.ResultsLists));
        Assert.All(_vm.Tabs, t => Assert.Equal("x", t.ResultsSummary));
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Null(_vm.ResultsLists);
        Assert.Null(_vm.ResultsSummary);
    }

    [Fact]
    public void DiagramMode_AppliesToTabsOpenBeforeTheWindow()
    {
        _ws.New();
        using var vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a());
        vm.UseTimeAxisCommand.Execute(null);
        Assert.All(vm.Tabs, t => Assert.Equal(ChartAxis.Time, t.Axis));
        vm.Tabs[0].Axis = ChartAxis.Travel;
        Assert.Equal(ChartAxis.Travel, vm.DiagramMode);
    }

    [AvaloniaFact]   // open windows' toolbars switch with it, on the UI thread
    public void MonoIcons_OffByDefault_Toggles_SavedAndLoaded()
    {
        try
        {
            Assert.False(_vm.MonoIcons);
            _vm.ToggleMonoIconsCommand.Execute(null);
            Assert.True(_vm.MonoIcons);
            Assert.True(IconSet.Mono);   // every toolbar switches
            Assert.True(_vm.LastOpen().MonoIcons);

            _vm.LoadDrawingFlags(new LastOpen([], 0));
            Assert.False(_vm.MonoIcons);
            Assert.False(IconSet.Mono);
        }
        finally { IconSet.Mono = false; }
    }

    [Fact]
    public void PrintTextSizeAndZoom_SavedAndLoaded_BadValuesSnapped()
    {
        try
        {
            PrintPrefs.TextSize = 120;
            PrintPrefs.Zoom = 35;
            Assert.Equal((120, 35), (_vm.LastOpen().PrintTextSize, _vm.LastOpen().PrintZoom));

            _vm.LoadDrawingFlags(new LastOpen([], 0));   // an older session: GRT's defaults
            Assert.Equal((85, 10), (PrintPrefs.TextSize, PrintPrefs.Zoom));

            _vm.LoadDrawingFlags(new LastOpen([], 0, PrintTextSize: 123, PrintZoom: 500));
            Assert.Equal((123, 100), (PrintPrefs.TextSize, PrintPrefs.Zoom));   // a typed 1 % size is kept

            _vm.LoadDrawingFlags(new LastOpen([], 0, PrintTextSize: 1000, PrintZoom: 5));
            Assert.Equal((85, 10), (PrintPrefs.TextSize, PrintPrefs.Zoom));   // out of range: GRT's default
        }
        finally { PrintPrefs.TextSize = 85; PrintPrefs.Zoom = 10; }
    }

    /// <summary>The print margins (ours) are saved with the session; an older session has none (56 pt on every side),
    /// and a saved side outside 5..60 mm is brought into it.</summary>
    [Fact]
    public void PrintMargins_SavedAndLoaded_MissingIsTheDefault_OutOfRangeClamped()
    {
        try
        {
            Assert.Equal(Grt.Core.Report.PageMargins.Default, _vm.LastOpen().PrintMargins);
            PrintPrefs.Margins = new Grt.Core.Report.PageMargins(20, 30, 40, 50);
            Assert.Equal(new Grt.Core.Report.PageMargins(20, 30, 40, 50), _vm.LastOpen().PrintMargins);

            _vm.LoadDrawingFlags(new LastOpen([], 0));   // an older session
            Assert.Equal(Grt.Core.Report.PageMargins.Default, PrintPrefs.Margins);

            _vm.LoadDrawingFlags(new LastOpen([], 0, PrintMargins: new Grt.Core.Report.PageMargins(30, 1, 1000, double.NaN)));
            Assert.Equal(new Grt.Core.Report.PageMargins(30, Grt.Core.Report.PageMargins.MinPoints, Grt.Core.Report.PageMargins.MaxPoints, 56),
                PrintPrefs.Margins);
        }
        finally { PrintPrefs.Margins = Grt.Core.Report.PageMargins.Default; }
    }

    /// <summary>Extras ▸ Unit converter: one converter for the app, its units, values and decimals in the session.</summary>
    [Fact]
    public void UnitConverter_OnePerApp_SavedAndLoaded()
    {
        _vm.OpenUnitConverterCommand.Execute(null);
        _vm.OpenUnitConverterCommand.Execute(null);
        Assert.Equal(2, _dialogs.UnitConverters.Count);
        Assert.All(_dialogs.UnitConverters, c => Assert.Same(_vm.UnitConverter, c));

        _vm.UnitConverter.SetFromCommand.Execute("J");
        Assert.Equal(_vm.UnitConverter.State, _vm.LastOpen().UnitConverter);
        Assert.Equal("J", _vm.LastOpen().UnitConverter!.From);

        _vm.LoadDrawingFlags(new LastOpen([], 0, UnitConverter: new UnitConverterState("bar", "psi", "1", "", 2)));
        Assert.Equal(("bar", "14.50"), (_vm.UnitConverter.From, _vm.UnitConverter.ToValue));
        _vm.LoadDrawingFlags(new LastOpen([], 0));   // an older session: the defaults
        Assert.Equal(UnitConverterState.Default, _vm.UnitConverter.State);
    }

    /// <summary>Extras ▸ Optimal Barrel Time: nothing without a load; on the selected load otherwise; its chronograph
    /// distance and half-nodes flag in the session (an older session: none, half-nodes on).</summary>
    [SampleFact]
    public async Task PowderSearch_NeedsALoad_OpensOnIt()
    {
        _vm.OpenPowderSearchCommand.Execute(null);
        Assert.Empty(_dialogs.PowderSyntheses);

        await _vm.OpenPathAsync(Samples.First);
        _vm.OpenPowderSearchCommand.Execute(null);
        var s = Assert.Single(_dialogs.PowderSyntheses);
        Assert.Equal(Path.GetFileName(Samples.First), s.FileName);
    }

    [SampleFact]
    public async Task Obt_NeedsALoad_PrefsSavedAndLoaded()
    {
        _vm.OpenObtCommand.Execute(null);
        Assert.Empty(_dialogs.Obts);

        await _vm.OpenPathAsync(Samples.First);
        _vm.OpenObtCommand.Execute(null);
        var obt = Assert.Single(_dialogs.Obts);
        Assert.Equal(Path.GetFileName(Samples.First), obt.FileName);

        obt.ChronoText = "4.5";
        obt.HalfNodes = false;
        Assert.Equal((4.5, false), (_vm.LastOpen().ObtChronoDistance, _vm.LastOpen().ObtHalfNodes));

        _vm.LoadDrawingFlags(new LastOpen([], 0, ObtChronoDistance: 3, ObtHalfNodes: false));
        Assert.Equal((3.0, false), (_vm.Obt.ChronoDistance, _vm.Obt.HalfNodes));
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Equal((null, true), (_vm.Obt.ChronoDistance, _vm.Obt.HalfNodes));
    }

    [SampleFact]
    public async Task Ballistic_NeedsALoad_StateSavedAndLoaded()
    {
        _vm.OpenBallisticCalculatorCommand.Execute(null);
        Assert.Empty(_dialogs.Ballistics);

        await _vm.OpenPathAsync(Samples.First);
        _vm.OpenBallisticCalculatorCommand.Execute(null);
        var b = Assert.Single(_dialogs.Ballistics);
        Assert.Equal(Path.GetFileName(Samples.First), b.FileName);
        Assert.Null(_vm.LastOpen().Ballistic);   // untouched: the defaults follow the units

        b.Zero.Text = "300";
        Assert.Equal(300, _vm.LastOpen().Ballistic!.ZeroRangeM);

        var saved = BallisticCalcState.Default(false) with { ZeroRangeM = 250, HumidityPct = 900 };
        _vm.LoadDrawingFlags(new LastOpen([], 0, Ballistic: saved));
        Assert.Equal((250.0, 0.0), (_vm.Ballistic.State!.ZeroRangeM, _vm.Ballistic.State.HumidityPct));   // bad value checked
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Null(_vm.Ballistic.State);
    }

    /// <summary>The calculator's clicked units and unticked columns live in the session; a key that isn't a hideable
    /// column (Range, or a stranger) is dropped on load.</summary>
    [Fact]
    public void Ballistic_UnitsAndHiddenColumns_SavedAndLoaded()
    {
        Assert.Null(_vm.LastOpen().BallisticUnits);
        Assert.Null(_vm.LastOpen().BallisticHiddenColumns);
        _vm.Ballistic.Units["length"] = "cm";
        _vm.Ballistic.HiddenColumns.Add("energy");
        _vm.Ballistic.HiddenColumns.Add("drop");
        var session = _vm.LastOpen();
        Assert.Equal("cm", session.BallisticUnits!["length"]);
        Assert.Equal(["drop", "energy"], session.BallisticHiddenColumns);

        _vm.LoadDrawingFlags(new LastOpen([], 0, BallisticHiddenColumns: ["wind", "range", "bogus", "mach"]));
        Assert.Equal(["mach", "wind"], _vm.Ballistic.HiddenColumns.Order(StringComparer.Ordinal));
        Assert.Empty(_vm.Ballistic.Units);
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Empty(_vm.Ballistic.HiddenColumns);
    }

    /// <summary>OBT's "Create grtload file copy" makes the copy the active load, as GRT does.</summary>
    [SampleFact]
    public async Task Obt_CreateCopy_OpensTheCopyAsTheSelectedTab()
    {
        var dir = Directory.CreateTempSubdirectory("grt-obt-").FullName;
        try
        {
            await _vm.OpenPathAsync(Samples.Load(Samples.Ladder));
            _vm.OpenObtCommand.Execute(null);
            var obt = Assert.Single(_dialogs.Obts);
            var load = ObtTool.WithPowder(_vm.Selected!.Document.Snapshot(), 0.02);
            obt.VelocityText = ObtTool.Run(load, _ws.Settings).MuzzleVelocity.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            obt.ChronoText = "0";
            await obt.ComputeCommand.ExecuteAsync(null);

            var path = Path.Combine(dir, "copy.grtload");
            _dialogs.SaveAnswers.Enqueue(path);
            await obt.CreateCopyCommand.ExecuteAsync(null);
            Assert.Equal(path, _vm.Selected!.Document.Path);
            Assert.Equal(2, _vm.Tabs.Count);
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>Create copy again onto a copy that is open in a tab. Unedited, the tab is read back and shows the
    /// new copy (so a later save can't put the old values back); with unsaved edits the copy is refused and the file
    /// and the tab are left as they were. The source load's own file is guarded the same way.</summary>
    [SampleFact]
    public async Task Obt_CreateCopy_OntoAnOpenTab_ReloadsIt_OrRefusesWhenEdited()
    {
        var dir = Directory.CreateTempSubdirectory("grt-obt-").FullName;
        try
        {
            var source = Path.Combine(dir, "source.grtload");
            File.Copy(Samples.Load(Samples.Ladder), source);
            await _vm.OpenPathAsync(source);
            var sourceTab = _vm.Selected!;
            _vm.OpenObtCommand.Execute(null);
            var obt = Assert.Single(_dialogs.Obts);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            async Task Calibrate(double f)
            {
                var load = ObtTool.WithPowder(sourceTab.Document.Snapshot(), f);
                obt.VelocityText = ObtTool.Run(load, _ws.Settings).MuzzleVelocity.ToString("0.0", inv);
                obt.ChronoText = "0";
                await obt.ComputeCommand.ExecuteAsync(null);
            }
            double Ba(LoadDocument d) => GrtLoad.Parse(d.Snapshot()).P.Ba;
            double BaOnDisk(string p) => GrtLoad.Parse(System.Xml.Linq.XDocument.Load(p)).P.Ba;

            await Calibrate(0.02);
            var path = Path.Combine(dir, "copy.grtload");
            _dialogs.SaveAnswers.Enqueue(path);
            await obt.CreateCopyCommand.ExecuteAsync(null);
            var copyTab = _vm.Selected!;
            Assert.Equal(path, copyTab.Document.Path);
            double first = Ba(copyTab.Document);

            // the copy's tab is unedited: written again with another calibration, the tab shows the new file
            obt.BackCommand.Execute(null);
            await Calibrate(0.05);
            _dialogs.SaveAnswers.Enqueue(path);
            await obt.CreateCopyCommand.ExecuteAsync(null);
            Assert.Empty(_dialogs.Errors);
            Assert.Equal(2, _vm.Tabs.Count);
            Assert.Same(copyTab, _vm.Selected);
            Assert.NotEqual(first, BaOnDisk(path), 6);
            Assert.Equal(BaOnDisk(path), Ba(copyTab.Document), 9);
            Assert.False(copyTab.Document.Changed);

            // edited and unsaved: refused, nothing written, the edit kept
            copyTab.Document.SetNumber("projectile", "g1bc", 0.123);
            Assert.True(copyTab.Document.Changed);
            var bytes = File.ReadAllBytes(path);
            obt.BackCommand.Execute(null);
            await Calibrate(0.08);
            _dialogs.SaveAnswers.Enqueue(path);
            await obt.CreateCopyCommand.ExecuteAsync(null);
            Assert.Equal(Strings.Format("Error_SaveOpenInTab", path), Assert.Single(_dialogs.Errors));
            Assert.Equal(bytes, File.ReadAllBytes(path));
            Assert.True(copyTab.Document.Changed);
            Assert.Equal(0.123, copyTab.Document.GetNumber("projectile", "g1bc"), 9);

            // the source's own file: unedited, it is read back too
            _dialogs.Errors.Clear();
            _dialogs.SaveAnswers.Enqueue(source);
            await obt.CreateCopyCommand.ExecuteAsync(null);
            Assert.Empty(_dialogs.Errors);
            Assert.Equal(BaOnDisk(source), Ba(sourceTab.Document), 9);
            Assert.False(sourceTab.Document.Changed);
            Assert.Same(sourceTab, _vm.Selected);
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>Extras ▸ Propellant burn rate chart: no load needed (an unreadable DB gives an empty chart), opened on
    /// combined each time; "Do not show this note again" in the session (an older session: the note shows).</summary>
    [Fact]
    public async Task BurnRateChart_NoLoadNeeded_HideNoteSavedAndLoaded()
    {
        _vm.OpenBurnRateChartCommand.Execute(null);
        var chart = Assert.Single(_dialogs.BurnRateCharts);
        Assert.Empty(chart.Table.Rows);
        Assert.Equal(BurnRateSort.Combined, chart.Sort);
        Assert.Null(_vm.LastOpen().BurnRateHideNote);

        _dialogs.NoteChecked = true;
        await chart.ShowNoteAsync();
        Assert.True(_vm.LastOpen().BurnRateHideNote);

        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.False(_vm.BurnRate.HideNote);
        Assert.Null(_vm.LastOpen().BurnRateHideNote);
        _vm.LoadDrawingFlags(new LastOpen([], 0, BurnRateHideNote: true));
        Assert.True(_vm.BurnRate.HideNote);
    }

    /// <summary>The chart opens on the view used last (an older session: the ranked list), with the load's powder marked.</summary>
    [Fact]
    public void BurnRateChart_ViewSavedAndLoaded()
    {
        _vm.OpenBurnRateChartCommand.Execute(null);
        var chart = Assert.Single(_dialogs.BurnRateCharts);
        Assert.Equal((true, false), (chart.IsList, chart.HasLoad));
        Assert.Null(_vm.LastOpen().BurnRateByMaker);
        chart.ShowByMakerCommand.Execute(null);
        Assert.True(_vm.LastOpen().BurnRateByMaker);
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.False(_vm.BurnRate.ByMaker);
        _vm.LoadDrawingFlags(new LastOpen([], 0, BurnRateByMaker: true));
        Assert.True(_vm.BurnRate.ByMaker);
    }

    /// <summary>Extras ▸ Calculate shot groups needs no load; inches and yards when the length unit is inches; the last
    /// folder in the session.</summary>
    [Fact]
    public void ShotGroups_NoLoadNeeded_ImperialAndFolderInSession()
    {
        _vm.OpenShotGroupsCommand.Execute(null);
        Assert.False(Assert.Single(_dialogs.ShotGroups).Imperial);
        Assert.Null(_vm.LastOpen().ShotGroupFolder);

        _ws.SetUnits(UnitSet.Imperial);
        _vm.OpenShotGroupsCommand.Execute(null);
        Assert.True(_dialogs.ShotGroups[1].Imperial);

        _vm.ShotGroups.Folder = "/targets";
        Assert.Equal("/targets", _vm.LastOpen().ShotGroupFolder);
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Null(_vm.ShotGroups.Folder);
        _vm.LoadDrawingFlags(new LastOpen([], 0, ShotGroupFolder: "/t2"));
        Assert.Equal("/t2", _vm.ShotGroups.Folder);
    }

    /// <summary>The shot group panel's width (GRT's ShotGroupWinMoverH) is kept in the session.</summary>
    [Fact]
    public void ShotGroups_PanelWidthInSession()
    {
        Assert.Null(_vm.LastOpen().ShotGroupPanelWidth);
        _vm.ShotGroups.PanelWidth = 480;
        Assert.Equal(480, _vm.LastOpen().ShotGroupPanelWidth);
        _vm.LoadDrawingFlags(new LastOpen([], 0, ShotGroupPanelWidth: 400));
        Assert.Equal(400, _vm.ShotGroups.PanelWidth);
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Null(_vm.ShotGroups.PanelWidth);
    }

    /// <summary>View ▸ Results &amp; diagram ▸ Configure view of the result values: shows the current prefs and Apply sets
    /// them for every tab.</summary>
    [Fact]
    public void ResultValues_OpenShowsThePrefs_ApplySetsThem()
    {
        _vm.ResultsLists = "Impulse";
        _vm.OpenResultValuesCommand.Execute(null);
        var w = Assert.Single(_dialogs.ResultValues);
        Assert.Equal("Impulse", w.ListsText);
        w.SummaryText = "==x==";
        w.ApplyCommand.Execute(null);
        Assert.Equal("==x==", _vm.ResultsSummary);
        Assert.Equal("Impulse", _vm.ResultsLists);
    }

    /// <summary>Extras ▸ Black Powder Calculator: one for the app, no load needed, its six inputs in the session (an
    /// older session: GRT's defaults).</summary>
    [Fact]
    public void BlackPowder_OnePerApp_SavedAndLoaded()
    {
        _vm.OpenBlackPowderCommand.Execute(null);
        _vm.OpenBlackPowderCommand.Execute(null);
        Assert.Equal(2, _dialogs.BlackPowders.Count);
        Assert.All(_dialogs.BlackPowders, c => Assert.Same(_vm.BlackPowder, c));
        Assert.Equal(BlackPowderState.Default, _vm.LastOpen().BlackPowder);

        _vm.BlackPowder.PowderIndex = 2;
        _vm.BlackPowder.BarrelLengthText = "30";
        Assert.Equal(new BlackPowderState("MuzzleLoader", "Goex FFFg", "", 30, 0, 0), _vm.LastOpen().BlackPowder);

        var s = new BlackPowderState("Cartridge", "Goex FFg", "RoundNose", 32, 493, 65);
        _vm.LoadDrawingFlags(new LastOpen([], 0, BlackPowder: s));
        Assert.Equal("380 m/s (1248 ft/s)", _vm.BlackPowder.ResultText);
        Assert.Equal(s, _vm.LastOpen().BlackPowder);
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Equal(BlackPowderState.Default, _vm.BlackPowder.State);
    }

    /// <summary>Extras ▸ Parametric powder search: its settings and Live diagram, shared by its windows, in the session
    /// (an older session: GRT's defaults, Live diagram off).</summary>
    [Fact]
    public void PowderSearch_SettingsSavedAndLoaded()
    {
        Assert.Null(_vm.LastOpen().PowderSearch);
        Assert.Null(_vm.LastOpen().PowderSearchLive);
        var c = PowderSearchConfig.Default with { Tolerance = 75, P = new(true, 3.8e8, 3.7e8, 3.9e8), SortBy = "v_down" };
        _vm.LoadDrawingFlags(new LastOpen([], 0, PowderSearch: c, PowderSearchLive: true));
        Assert.Same(c, _vm.SynthPrefs.Config);
        Assert.True(_vm.SynthPrefs.LiveDiagram);
        Assert.Same(c, _vm.LastOpen().PowderSearch);
        Assert.True(_vm.LastOpen().PowderSearchLive);
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Null(_vm.SynthPrefs.Config);
        Assert.False(_vm.SynthPrefs.LiveDiagram);
    }
}
