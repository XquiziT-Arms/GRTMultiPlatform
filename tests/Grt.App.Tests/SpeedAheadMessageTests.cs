// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The speed caution in the main window's warnings, next to the pressure ones (outside review).</summary>
public sealed class SpeedAheadMessageTests : IDisposable
{
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly List<IDisposable> _own = [];
    readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("grt-speedahead-");

    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); _dir.Delete(true); }

    [Fact]
    public void Text_SaysHowMuchFaster_AtWhichCharges_InTheUnits()
    {
        var a = new SpeedAhead(197 * 0.3048, 5.9, 3, 68.0 * SevenCreedmoorFixture.Grain, 69.0 * SevenCreedmoorFixture.Grain);
        var text = ResultView.SpeedAheadText(a, UnitSet.Imperial);
        Assert.Equal(Strings.Format("Flag_SpeedAhead", "197", "ft/s", "5.9", "68.00–69.00", "gr"), text);
        Assert.Equal(Strings.Format("Flag_SpeedAhead", "197", "ft/s", "5.9", "68.00", "gr"),
            ResultView.SpeedAheadText(a with { MaxChargeKg = a.MinChargeKg }, UnitSet.Imperial));   // one charge
    }

    async Task<DocumentViewModel> Open(IReadOnlyList<double>? fps)
    {
        var path = Path.Combine(_dir.FullName, $"7cm-{Guid.NewGuid():N}.grtload");
        SevenCreedmoorFixture.Load(Samples.Load("000 6.5 CM 144 H4350"), fps).Save(path);
        var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        _own.Add(ws);
        var vm = new DocumentViewModel(ws, ws.Open(path), _noDb, TestUserDb.Unused(), new FakeDialogs(), x => x());
        _own.Add(vm);
        for (int i = 0; i < 1000 && vm.Summary.Count == 0; i++) await Task.Delay(20);
        Assert.NotEmpty(vm.Summary);
        return vm;
    }

    static readonly string Head = Strings.Get("Flag_SpeedAhead")[..Strings.Get("Flag_SpeedAhead").IndexOf('{')];

    [SampleFact]
    public async Task FastRifle_ShowsTheCaution_WithThePressureWarnings()
    {
        var vm = await Open(SevenCreedmoorFixture.MeanFps.Select(v => v * 1.06).ToList());
        var m = Assert.Single(vm.Messages, x => x.StartsWith(Head, StringComparison.Ordinal));
        Assert.Contains("m/s", m);   // the workspace's units (metric)
        Assert.True(vm.HasMessages);
    }

    [SampleFact]
    public async Task SevenCreedmoor_NoCaution()
    {
        var vm = await Open(null);
        Assert.DoesNotContain(vm.Messages, x => x.StartsWith(Head, StringComparison.Ordinal));
    }
}
