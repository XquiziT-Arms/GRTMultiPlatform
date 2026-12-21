// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Powder synthesis in BNP1 mode seeds its candidate powders in memory only: the store's file and entries stay
/// as they were and no Changed is raised (which would recompute every open document).</summary>
public sealed class Bnp1SynthesisSeedTests : IDisposable
{
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _dir = Directory.CreateTempSubdirectory("grt-bnp1synth-").FullName;

    public void Dispose()
    {
        foreach (var o in _own) o.Dispose();
        _noDb.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 1500 && !done(); i++) await Task.Delay(20);
        Assert.True(done());
    }

    [SampleFact]
    public async Task Synthesis_LeavesTheStoreUnchanged()
    {
        var path = Path.Combine(_dir, "bnp1-powders.json");
        var store = Bnp1PowderStore.Load(path);
        // the document's own powder has an entry, so its own recompute in BNP1 mode saves nothing either
        var own = PowderModel.From(System.Xml.Linq.XDocument.Load(Samples.Load(Samples.Ladder))).Key;
        store.Set(own, new Bnp1Entry(Bnp1Base.Single, 3e-9, "fitted", null, new DateTime(2026, 10, 24, 0, 0, 0, DateTimeKind.Utc)));
        var before = File.ReadAllText(path);
        int changed = 0;
        store.Changed += () => Interlocked.Increment(ref changed);
        var settings = new Settings { Model = InteriorModel.Bnp1, Bnp1Powder = store.Resolve };
        store.SeedSettings = settings;

        var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        _own.Add(ws);
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        var dvm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(dvm);
        var cols = DbEntry.FromLoad("propellant", doc).ToDictionary(c => c.Column, c => c.Value, StringComparer.OrdinalIgnoreCase);
        var row = new Dictionary<string, string>(cols, StringComparer.OrdinalIgnoreCase) { ["pname"] = "P0", ["Br"] = "", ["Bp"] = "", ["Brp"] = "" };
        var vm = dvm.NewPowderSynthesis(PowderSearch.Rows([row], []));
        vm.ToleranceText = "1000";
        vm.FindCommand.Execute(null);
        vm.SelectedFound = vm.Found.First();
        vm.AddCommand.Execute(null);
        vm.P.Enabled = true;
        vm.P.TargetText = "3740"; vm.P.MinText = "3700"; vm.P.MaxText = "3780";
        ws.UseSettings(settings);
        vm.StartCommand.Execute(null);
        await Until(() => !vm.Busy && vm.ProgressText.Length > 0);

        Assert.Equal("Kolbe's model", vm.ModelLabel);
        Assert.Equal(before, File.ReadAllText(path));
        Assert.Equal(0, changed);
    }
}
