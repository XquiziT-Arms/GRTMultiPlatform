// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The host-neutral shell GMP's main window and GMP Web share: its session round trip, the model
/// settings it hands the host, and its small menu rules.</summary>
public sealed class AppShellTests
{
    sealed class FakeHost : IAppShellHost
    {
        public Settings Settings { get; private set; } = new();
        public int Used;

        public void ForEachTab(Action<DocumentViewModel> apply) { }

        public void UseSettings(Settings settings)
        {
            Settings = settings;
            Used++;
        }
    }

    [Fact]
    public void Defaults_AreGmps()
    {
        var shell = new AppShell(new FakeHost());
        Assert.True(shell.Dimensioning && shell.ValuesTable && shell.PropellantGraph && shell.Inspector && shell.ExpertMode);
        Assert.False(shell.Effect3D || shell.Glow || shell.MonoIcons || shell.Bnp1Model || shell.CompareGrt);
        Assert.Equal(1, shell.Bnp1HeatLoss);
        Assert.True(shell.Bnp1Covolume);
        Assert.Equal(ChartAxis.Travel, shell.DiagramMode);
        Assert.Equal(Panels.ExpertLayout, shell.ShownPanels);
        Assert.Equal(PaneSplits.Default, shell.ShownSplits);
    }

    [Fact]
    public void Load_ThenSave_KeepsTheSession()
    {
        var session = new LastOpen([], 0, Dimensioning: false, ValuesTable: false, PropellantGraph: false, MonoIcons: true,
            DiagramMode: 1, ResultsSummary: "a", ResultsLists: "b", ExpertMode: false, ArrangementAtStartup: false,
            ExpertPanels: (int)Panels.CompactLayout, CompactPanels: (int)Panels.ExpertLayout, Effect3D: true, Glow: true,
            DrawingActive: 1, LadderDescending: true, ExpertSplits: PaneSplits.Default with { Left = 30 },
            CompactSplits: PaneSplits.Default with { Compact = 50 }, TraceHermite: true, TraceCalibrate: true,
            Bnp1Model: true, CompareGrt: true, Inspector: false, Bnp1HeatLoss: 0.5, Bnp1Covolume: false, VerifyNotice: false);
        var shell = new AppShell(new FakeHost());
        shell.Load(session);
        // The model and Compare are not kept, every start is Gordon's model alone
        Assert.Equal(session with { Bnp1Model = null, CompareGrt = null }, shell.Save(new LastOpen(session.Paths, 0)));
    }

    [Fact]
    public void Save_LeavesDefaultsOut_AsTheSessionFileDid()
    {
        var saved = new AppShell(new FakeHost()).Save(LastOpen.None);
        Assert.Null(saved.Effect3D);
        Assert.Null(saved.Inspector);
        Assert.Null(saved.VerifyNotice);
        Assert.Null(saved.Bnp1HeatLoss);
        Assert.Null(saved.Bnp1Covolume);
        Assert.Null(saved.Bnp1Model);
        Assert.Null(saved.ResultsSummary);
        Assert.Equal(0, saved.DiagramMode);
        Assert.True(saved.ExpertMode);
    }

    [Fact]
    public void ModelSwitch_GivesTheHostNewSettings_Once()
    {
        var host = new FakeHost();
        var shell = new AppShell(host);
        shell.ModelPerTab = false;   // All load tabs: the host's own settings
        shell.Bnp1Model = true;
        Assert.Equal(InteriorModel.Bnp1, host.Settings.Model);
        shell.Bnp1HeatLoss = 0.25;
        Assert.Equal(0.25, host.Settings.Bnp1HeatLoss);
        Assert.Equal(2, host.Used);
        Assert.Throws<ArgumentOutOfRangeException>(() => shell.Bnp1HeatLoss = 1.5);
        Assert.Equal(0.25, shell.Bnp1HeatLoss);
        shell.Bnp1Covolume = false;
        Assert.False(host.Settings.Bnp1Covolume);
        Assert.Equal(3, host.Used);
        shell.Bnp1Covolume = false;   // no change: no new settings
        Assert.Equal(3, host.Used);
    }

    [Fact]
    public void RecentLabel_AddsTheFolder_OnlyForTwins()
    {
        var a = Path.Combine("x", "one", "load.grtload");
        var b = Path.Combine("x", "two", "load.grtload");
        var c = Path.Combine("x", "two", "other.grtload");
        Assert.Equal("load.grtload (one)", AppShell.RecentLabel([a, b, c], a));
        Assert.Equal("other.grtload", AppShell.RecentLabel([a, b, c], c));
    }

    [Fact]
    public void MoveTarget_ClampsAndSkipsNoMove()
    {
        Assert.Equal(2, AppShell.MoveTarget(0, 9, 3));
        Assert.Null(AppShell.MoveTarget(1, 1, 3));
        Assert.Null(AppShell.MoveTarget(-1, 0, 3));
    }

    [Fact]
    public void ProjectChanged_ComparesFullPathsInOrder()
    {
        var a = Path.GetFullPath("a.grtload");
        var b = Path.GetFullPath("b.grtload");
        Assert.False(AppShell.ProjectChanged([a, b], ["a.grtload", "b.grtload"]));
        Assert.True(AppShell.ProjectChanged([b, a], [a, b]));
    }
}
