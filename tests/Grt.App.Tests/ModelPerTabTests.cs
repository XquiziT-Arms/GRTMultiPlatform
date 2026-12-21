// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Two load tabs with the same inputs, one in Gordon's model and one in Kolbe's,
/// switched model together. The Model panel's "Model applies to: All load tabs | This tab only" now lets each tab (in
/// any window) keep its own model; All load tabs is the old behaviour. This tab only is the default (a load saved in
/// Kolbe's model opened in Gordon's, and switching it switched every tab).</summary>
[Collection("IconSet")]
public sealed class ModelPerTabTests : IDisposable
{
    /// <summary>The workspace's settings: Gordon's model, with a Kolbe resolver for the tabs that switch.</summary>
    static readonly Settings Start = new() { Bnp1Powder = _ => new Bnp1Powder(Bnp1Base.Single, 1.0e-8) };
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _tmp = Directory.CreateTempSubdirectory("grt-test-").FullName;

    public void Dispose()
    {
        foreach (var o in _own) o.Dispose();
        _noDb.Dispose();
        try { Directory.Delete(_tmp, true); } catch (IOException) { }
    }

    Workspace Ws() { var w = new Workspace(Start, TimeSpan.FromMilliseconds(20)); _own.Add(w); return w; }

    MainWindowViewModel Vm(Workspace ws, MainWindows? group = null)
    {
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a(), group: group);
        _own.Add(vm);
        return vm;
    }

    /// <summary>A new tab in <paramref name="vm"/>, selected.</summary>
    static DocumentViewModel NewTab(MainWindowViewModel vm, Workspace ws)
    {
        vm.Group?.Activate(vm);
        var doc = ws.New();
        var tab = vm.Tabs.Single(t => t.Document == doc);
        vm.Selected = tab;
        return tab;
    }

    /// <summary>Opens <paramref name="path"/> in <paramref name="vm"/>: its tab.</summary>
    static DocumentViewModel Open(MainWindowViewModel vm, Workspace ws, string path)
    {
        var doc = ws.Open(path);
        return vm.Tabs.Single(t => t.Document == doc);
    }

    static InteriorModel ModelOf(Workspace ws, DocumentViewModel t) => ws.SettingsOf(t.Document).Model;

    static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 500 && !done(); i++) await Task.Delay(20);
        Assert.True(done());
    }

    [Fact]
    public void Default_IsThisTabOnly_AndAnOlderSessionWithoutTheChoiceGetsIt()
    {
        var vm = Vm(Ws());
        Assert.True(vm.ModelPerTab);
        Assert.False(vm.ModelAllTabs);
        Assert.Null(vm.LastOpen().ModelPerTab);   // the default is left out of the session
        vm.ModelPerTab = false;
        Assert.False(vm.LastOpen().ModelPerTab);

        var shell = Vm(Ws());
        shell.Shell.Load(new LastOpen([], 0));   // a session from an older version kept nothing for All load tabs
        Assert.True(shell.ModelPerTab);
        shell.Shell.Load(new LastOpen([], 0, ModelPerTab: false));
        Assert.False(shell.ModelPerTab);
    }

    [Fact]
    public void AllLoadTabs_OneModelForEveryTab()
    {
        var ws = Ws();
        var vm = Vm(ws);
        vm.UseModelScopeCommand.Execute("all");
        Assert.False(vm.ModelPerTab);
        Assert.True(vm.ModelAllTabs);
        var a = NewTab(vm, ws);
        var b = NewTab(vm, ws);
        vm.UseModelCommand.Execute("Bnp1");
        Assert.True(a.Bnp1Mode);
        Assert.True(b.Bnp1Mode);
        Assert.Equal(InteriorModel.Bnp1, ws.Settings.Model);
        Assert.Equal(InteriorModel.Bnp1, ModelOf(ws, a));
        Assert.Null(ws.ModelOf(a.Document));
        Assert.True(a.ModelTag && b.ModelTag);   // every tab running Kolbe's model has the tag
        Assert.Null(a.Document.Get(LoadModel.Section, LoadModel.ModelName));   // nothing kept in the load
    }

    [Fact]
    public void ThisTabOnly_ChangesOnlyTheCurrentTab_AndTheButtonFollowsTheTab()
    {
        var ws = Ws();
        var vm = Vm(ws);
        var a = NewTab(vm, ws);
        var b = NewTab(vm, ws);
        vm.UseModelScopeCommand.Execute("tab");
        Assert.True(vm.ModelPerTab);
        Assert.Null(vm.LastOpen().ModelPerTab);   // the default

        vm.UseModelCommand.Execute("Bnp1");   // b is selected
        vm.UseBnp1HeatLossCommand.Execute("0.5");
        Assert.True(b.Bnp1Mode);
        Assert.False(a.Bnp1Mode);
        Assert.Equal(InteriorModel.Bnp1, ModelOf(ws, b));
        Assert.Equal(0.5, ws.SettingsOf(b.Document).Bnp1HeatLoss);
        Assert.Equal(InteriorModel.Grt, ModelOf(ws, a));
        Assert.Equal(1, ws.SettingsOf(a.Document).Bnp1HeatLoss);
        Assert.Equal(InteriorModel.Grt, ws.Settings.Model);   // the shared settings are not touched
        Assert.Equal(Strings.Get("Model_ButtonKolbe"), vm.ModelButtonText);
        Assert.True(b.ModelTag);    // Kolbe beside a Gordon's tab
        Assert.False(a.ModelTag);
        Assert.EndsWith(", " + Strings.Get("Label_Bnp1Model"), b.TabName);

        vm.Selected = a;
        Assert.Equal(Strings.Get("Model_ButtonGordons"), vm.ModelButtonText);
        Assert.False(vm.Bnp1Model);
        Assert.Equal(1, vm.Bnp1HeatLoss);
        Assert.True(b.Bnp1Mode);   // showing a's model changes nothing in b
        Assert.Equal(0.5, ws.SettingsOf(b.Document).Bnp1HeatLoss);

        vm.Selected = b;
        Assert.True(vm.Bnp1Model);
        Assert.Equal(0.5, vm.Bnp1HeatLoss);
        Assert.False(b.Document.Changed);   // the load keeps its model quietly, the next save writes it
        Assert.Equal("kolbe", b.Document.Get(LoadModel.Section, LoadModel.ModelName));
    }

    [Fact]
    public void NewTab_StartsWithTheCurrentTabsModel()
    {
        var ws = Ws();
        var vm = Vm(ws);
        NewTab(vm, ws);
        vm.ModelPerTab = true;
        vm.UseModelCommand.Execute("Bnp1");
        vm.UseBnp1CovolumeCommand.Execute("0");
        var c = NewTab(vm, ws);
        Assert.True(c.Bnp1Mode);
        Assert.Equal(InteriorModel.Bnp1, ModelOf(ws, c));
        Assert.False(ws.SettingsOf(c.Document).Bnp1Covolume);
        Assert.True(c.ModelTag);
    }

    [Fact]
    public void BackToAllLoadTabs_EveryTabTakesTheCurrentTabsModel()
    {
        var ws = Ws();
        var vm = Vm(ws);
        var a = NewTab(vm, ws);
        var b = NewTab(vm, ws);
        vm.ModelPerTab = true;
        vm.UseModelCommand.Execute("Bnp1");   // b
        vm.UseBnp1HeatLossCommand.Execute("0.25");
        vm.ModelPerTab = false;               // b is current
        Assert.True(a.Bnp1Mode);
        Assert.True(b.Bnp1Mode);
        Assert.Equal(InteriorModel.Bnp1, ws.Settings.Model);
        Assert.Equal(0.25, ws.Settings.Bnp1HeatLoss);
        Assert.Null(ws.ModelOf(a.Document));
        Assert.Null(ws.ModelOf(b.Document));
        Assert.True(a.ModelTag && b.ModelTag);
        vm.UseModelCommand.Execute("Grt");   // and they switch together again
        Assert.False(a.Bnp1Mode || b.Bnp1Mode);
        Assert.False(a.ModelTag || b.ModelTag);
        Assert.Equal(InteriorModel.Grt, ModelOf(ws, a));
    }

    /// <summary>The "Kolbe" tag follows the tab's own model (XquiziT Arms): also on a single tab, under All
    /// load tabs, on a tab opened later, and the header hears of it.</summary>
    [Fact]
    public void KolbeTag_OnEveryTabRunningKolbesModel_AndOnNoOther()
    {
        var ws = Ws();
        var vm = Vm(ws);
        var a = NewTab(vm, ws);
        Assert.False(a.ModelTag);
        var heard = new List<string?>();
        a.PropertyChanged += (_, e) => heard.Add(e.PropertyName);
        vm.UseModelCommand.Execute("Bnp1");
        Assert.True(a.ModelTag);
        Assert.Contains(nameof(DocumentViewModel.ModelTag), heard);
        Assert.Contains(nameof(DocumentViewModel.TabName), heard);
        Assert.EndsWith(", " + Strings.Get("Label_Bnp1Model"), a.TabName);
        var b = NewTab(vm, ws);
        Assert.True(b.ModelTag);
        vm.UseModelScopeCommand.Execute("tab");
        Assert.True(a.ModelTag && b.ModelTag);
        vm.UseModelCommand.Execute("Grt");   // b only
        Assert.True(a.ModelTag);
        Assert.False(b.ModelTag);
        Assert.DoesNotContain(Strings.Get("Label_Bnp1Model"), b.TabName);
    }

    [SampleFact]
    public void SavedPerTab_ReopensInItsModel_ThroughGordonsReloadingTool_AndAllTabsIgnoresIt()
    {
        var ws = Ws();
        var vm = Vm(ws);
        vm.ModelPerTab = true;
        var src = Path.Combine(_tmp, "load.grtload");
        File.Copy(Samples.First, src);
        var tab = Open(vm, ws, src);
        vm.Selected = tab;
        vm.UseModelCommand.Execute("Bnp1");
        vm.UseBnp1HeatLossCommand.Execute("0.75");
        var path = Path.Combine(_tmp, "saved.grtload");
        GrtLoadFile.Save(tab.Document, path);

        // Gordon's Reloading Tool drops inputs it doesn't know and keeps the GMP fields note
        var x = XDocument.Load(path);
        x.Descendants("input").Where(i => ((string?)i.Attribute("name"))?.StartsWith("gmp", StringComparison.Ordinal) == true).Remove();
        x.Save(path);

        var ws2 = Ws();
        var vm2 = Vm(ws2);
        NewTab(vm2, ws2);   // a Gordon's tab is current
        vm2.ModelPerTab = true;
        var opened = Open(vm2, ws2, path);
        Assert.True(opened.Bnp1Mode);
        Assert.Equal(InteriorModel.Bnp1, ModelOf(ws2, opened));
        Assert.Equal(0.75, ws2.SettingsOf(opened.Document).Bnp1HeatLoss);
        vm2.Selected = opened;
        Assert.Equal(Strings.Get("Model_ButtonKolbe"), vm2.ModelButtonText);

        var ws3 = Ws();
        var vm3 = Vm(ws3);   // All load tabs: the remembered model is ignored
        vm3.ModelPerTab = false;
        var plain = Open(vm3, ws3, path);
        Assert.False(plain.Bnp1Mode);
        Assert.Equal(InteriorModel.Grt, ModelOf(ws3, plain));
    }

    /// <summary>With the default, a load saved in Kolbe's model opens in Kolbe's beside Gordon's tabs,
    /// and switching it back changes only that tab.</summary>
    [SampleFact]
    public void Default_ALoadSavedInKolbes_OpensInKolbes_AndTheOtherTabsKeepGordons()
    {
        var ws = Ws();
        var vm = Vm(ws);
        var src = Path.Combine(_tmp, "load.grtload");
        File.Copy(Samples.First, src);
        var tab = Open(vm, ws, src);
        vm.Selected = tab;
        vm.UseModelCommand.Execute("Bnp1");
        var path = Path.Combine(_tmp, "kolbe.grtload");
        GrtLoadFile.Save(tab.Document, path);

        var ws2 = Ws();
        var vm2 = Vm(ws2);   // a fresh start: nothing set
        var a = NewTab(vm2, ws2);
        var b = NewTab(vm2, ws2);
        var opened = Open(vm2, ws2, path);
        vm2.Selected = opened;
        Assert.True(opened.Bnp1Mode);
        Assert.Equal(Strings.Get("Model_ButtonKolbe"), vm2.ModelButtonText);
        Assert.False(a.Bnp1Mode || b.Bnp1Mode);

        vm2.UseModelCommand.Execute("Grt");
        Assert.False(opened.Bnp1Mode);
        vm2.Selected = a;
        vm2.UseModelCommand.Execute("Bnp1");
        Assert.True(a.Bnp1Mode);
        Assert.False(b.Bnp1Mode || opened.Bnp1Mode);
    }

    /// <summary>The same load in two tabs, Gordon's in one and Kolbe's in the other, at the same time; each gives what its
    /// model gives alone (no result changes), and its report names its model.</summary>
    [SampleFact]
    public async Task TwoTabs_SameInputs_GordonsInOne_KolbesInTheOther()
    {
        var ws = Ws();
        var vm = Vm(ws);
        vm.ModelPerTab = true;
        var p1 = Path.Combine(_tmp, "one.grtload");
        var p2 = Path.Combine(_tmp, "two.grtload");
        File.Copy(Samples.First, p1);
        File.Copy(Samples.First, p2);
        var grt = Open(vm, ws, p1);
        var kolbe = Open(vm, ws, p2);
        vm.Selected = kolbe;
        vm.UseModelCommand.Execute("Bnp1");

        await Until(() => ws.CurrentStateOf(grt.Document)?.Outcome != null && ws.CurrentStateOf(kolbe.Document)?.Outcome is { } k
            && k.Main.ModelLabel.Length > 0);
        var g = ws.CurrentStateOf(grt.Document)!.Outcome!;
        var k = ws.CurrentStateOf(kolbe.Document)!.Outcome!;
        Assert.Equal("", g.Main.ModelLabel);
        Assert.StartsWith("BNP1 model", k.Main.ModelLabel);

        var alone = LadderDriver.Compute(grt.Document.Snapshot(), Start);
        Assert.Equal(alone.Main.MuzzleVelocity, g.Main.MuzzleVelocity);
        var kolbeAlone = LadderDriver.Compute(kolbe.Document.Snapshot(), Start with { Model = InteriorModel.Bnp1 });
        Assert.Equal(kolbeAlone.Main.MuzzleVelocity, k.Main.MuzzleVelocity);

        // windows opened from a load and its report use that load's model
        Assert.Equal(InteriorModel.Grt, grt.ModelSettings.Model);
        Assert.Equal(InteriorModel.Bnp1, kolbe.ModelSettings.Model);
        var page = "====Report====\n";
        Assert.DoesNotContain("Kolbe's model", new ReportValues(grt.Document, g, UnitSet.Metric).Expand(page));
        Assert.Contains("Kolbe's model", new ReportValues(kolbe.Document, k, UnitSet.Metric).Expand(page));
    }

    [Fact]
    public void TwoWindows_KeepTheirOwnModels_UnderThisTabOnly_AndStayInStepUnderAllLoadTabs()
    {
        var ws = Ws();
        var group = new MainWindows();
        var a = Vm(ws, group);
        var b = Vm(ws, group);
        var ta = NewTab(a, ws);
        var tb = NewTab(b, ws);

        a.ModelPerTab = true;
        Assert.True(b.ModelPerTab);   // the choice itself is shared
        group.Activate(a);
        a.UseModelCommand.Execute("Bnp1");
        Assert.True(ta.Bnp1Mode);
        Assert.False(tb.Bnp1Mode);
        Assert.False(b.Bnp1Model);
        Assert.Equal(InteriorModel.Grt, ModelOf(ws, tb));
        var sibling = a.Sibling();
        _own.Add(sibling);
        Assert.True(sibling.Bnp1Model);   // a new window starts with the window's current tab's model

        b.UseModelCommand.Execute("Grt");   // b's own change touches nothing in a
        Assert.True(ta.Bnp1Mode);

        a.ModelPerTab = false;   // All load tabs: every tab in every window takes a's current tab's model
        Assert.False(b.ModelPerTab);
        Assert.True(b.Bnp1Model);
        Assert.True(tb.Bnp1Mode);
        Assert.Equal(InteriorModel.Bnp1, ModelOf(ws, tb));
        Assert.Null(ws.ModelOf(tb.Document));
        b.UseModelCommand.Execute("Grt");
        Assert.False(a.Bnp1Model);
        Assert.False(ta.Bnp1Mode);
    }

    /// <summary>Two running copies of GMP share one session file but nothing else: under This tab only neither copy's
    /// tabs change when the other's do, and a copy started later takes the session's choice, and Gordon's model for new tabs.</summary>
    [Fact]
    public void TwoRunningCopies_SharingOneSession_KeepTheirOwnModels()
    {
        var session = new LastOpen([], 0, ModelPerTab: true);
        var ws1 = Ws();
        var one = Vm(ws1);
        one.LoadDrawingFlags(session);
        var ws2 = Ws();
        var two = Vm(ws2);
        two.LoadDrawingFlags(session);
        Assert.True(one.ModelPerTab && two.ModelPerTab);
        var t1 = NewTab(one, ws1);
        var t2 = NewTab(two, ws2);
        one.UseModelCommand.Execute("Bnp1");
        var saved = one.LastOpen();
        Assert.NotEqual(false, saved.ModelPerTab);   // This tab only (the default, left out)
        Assert.Null(saved.Bnp1Model);   // Not kept
        Assert.False(t2.Bnp1Mode);
        Assert.Equal(InteriorModel.Grt, ModelOf(ws2, t2));
        Assert.True(t1.Bnp1Mode);

        var ws3 = Ws();
        var three = Vm(ws3);
        three.LoadDrawingFlags(saved with { Bnp1Model = true });
        Assert.True(three.ModelPerTab);
        var t3 = NewTab(three, ws3);
        Assert.False(t3.Bnp1Mode);   // A copy started later starts in Gordon's model
        Assert.True(t1.Bnp1Mode);
        Assert.False(t2.Bnp1Mode);
    }

    [AvaloniaFact]
    public void ModelPanel_HasTheAppliesToRow_UnderTheModels_BoundToTheChoice()
    {
        var ws = Ws();
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        _own.Add(vm);
        var w = new MainWindow(vm, host: null) { Width = 1600, Height = 900 };
        w.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var button = w.Part<Button>("ModelButton");
            button.IsVisible = true;
            Dispatcher.UIThread.RunJobs();
            var panel = Assert.IsType<ModelPanel>(Assert.IsType<Flyout>(button.Flyout).Content);
            button.Flyout.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            var scope = panel.SegmentsOf("ScopeRow");
            Assert.Equal(["All load tabs", "This tab only"], scope.Select(s => ((TextBlock)s.Content!).Text));
            Assert.Equal("This tab only", Avalonia.Automation.AutomationProperties.GetName(scope[1]));
            Assert.False(scope[0].IsChecked);   // This tab only is the default
            Assert.True(scope[1].IsChecked);
            scope[0].Command!.Execute(scope[0].CommandParameter);
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.ModelPerTab);
            Assert.True(scope[0].IsChecked);
            Assert.False(scope[1].IsChecked);
            scope[1].Command!.Execute(scope[1].CommandParameter);
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.ModelPerTab);
            Assert.True(scope[1].IsChecked);
            Assert.False(scope[0].IsChecked);
            Assert.True(scope[1].IsEffectivelyEnabled);   // open under either model, not in the greyed Kolbe options
            var card = (Panel)panel.Scroller.Content!;
            var sections = card.Children.ToList();
            Assert.Equal(1, sections.FindIndex(c => c is StackPanel sp && sp.Children.OfType<Grid>().Any(g => g.Name == "ScopeRow")));   // right under the models
        }
        finally { w.Close(); }
    }
}
