// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GMP started in Kolbe's model with Compare on when the last session ended that way. Every start is
/// now Gordon's model alone (Compare off); Kolbe's own options (heat loss, covolume) are still kept.</summary>
public sealed class StartModelTests : IDisposable
{
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); }

    MainWindowViewModel Vm(Workspace ws)
    {
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(vm);
        return vm;
    }

    Workspace Ws(Settings s)
    {
        var ws = new Workspace(s, TimeSpan.FromMilliseconds(20));
        _own.Add(ws);
        return ws;
    }

    [Fact]
    public void StartAfterAKolbeCompareSession_IsGordonsModelAlone()
    {
        var vm = Vm(Ws(new Settings()));
        vm.UseModelCommand.Execute("Bnp1");
        vm.CompareGrt = true;
        vm.Bnp1HeatLoss = 0.5;
        vm.Bnp1Covolume = false;
        // what this build saves, and what an older build saved
        foreach (var session in new[] { vm.LastOpen(), vm.LastOpen() with { Bnp1Model = true, CompareGrt = true } })
        {
            var store = Bnp1PowderStore.Load(Path.Combine(Directory.CreateTempSubdirectory("grt-test-").FullName, "bnp1-powders.json"));
            var settings = Bnp1Startup.Settings(session, store);
            Assert.Equal(InteriorModel.Grt, settings.Model);
            Assert.False(settings.CompareGrt);
            var ws = Ws(settings);
            var next = Vm(ws);
            next.LoadDrawingFlags(session);
            Assert.False(next.Bnp1Model);
            Assert.True(next.GordonsModel);
            Assert.False(next.CompareGrt);
            Assert.Equal(Strings.Get("Model_ButtonGordons"), next.ModelButtonText);
            Assert.Equal(InteriorModel.Grt, ws.Settings.Model);
            Assert.False(ws.Settings.CompareGrt);
            // Kolbe's own options are still the last session's, for when Kolbe's model is picked
            Assert.Equal(0.5, next.Bnp1HeatLoss);
            Assert.False(next.Bnp1Covolume);
        }
    }
}
