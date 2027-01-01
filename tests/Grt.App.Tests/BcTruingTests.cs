// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;
using Ext = Grt.Engine.Exterior;

namespace Grt.App.Tests;

/// <summary>Ballistic calculator ▸ True the BC…: a load that was never trued shows and flies what it did before; a trued
/// BC is flown and named, with a way back to the database BC; the truing window finds the BC, says why it can't, and
/// Keep in load keeps it in the load and, on request, as a user projectile.</summary>
public sealed class BcTruingTests : IDisposable
{
    static readonly Settings S = new();
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    readonly Workspace _ws = new(S, TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    public void Dispose() { _ws.Dispose(); _noDb.Dispose(); }

    LoadDocument Open()
    {
        var doc = _ws.Open(Samples.Load(Samples.Ladder));
        _ws.SetUnits(UnitSet.Metric);
        return doc;
    }

    BallisticViewModel Vm(LoadDocument doc, Func<TruedBc, bool, Task<bool>>? save = null) =>
        new(doc, _ws.Units, S, null, new BallisticPrefs(), _dialogs) { SaveTrued = save };

    static readonly UnitDef Metre = new(Quantity.Length, "m", 1, 0);

    /// <summary>A message's text up to its second number, with the line filled in.</summary>
    static string Head(string key, int line) => string.Format(Inv, Strings.Get(key).Split("{1}")[0], line);

    static double Db(LoadDocument doc, string column) => doc.GetNumber("projectile", column);

    [SampleFact]
    public void NeverTrued_TheCalculatorIsAsBefore()
    {
        var doc = Open();
        string before = doc.Snapshot().ToString();
        var vm = Vm(doc);
        Assert.False(vm.HasTrued);
        Assert.False(vm.UsingTrued);
        Assert.Equal("", vm.TruedNote);
        Assert.Equal(Db(doc, "g1bc").ToString("0.###", Inv), vm.G1.Text);
        Assert.Equal(Db(doc, "g7bc") > 0, vm.UseG7);
        Assert.NotEmpty(vm.Rows);
        Assert.Equal("", vm.Message ?? "");
        // the window reads the load and leaves it as it was
        Assert.Equal(before, doc.Snapshot().ToString());
        // the same inputs give the same table every time
        Assert.Equal(vm.TableText('\t'), Vm(doc).TableText('\t'));
    }

    [SampleFact]
    public void Trued_IsFlown_Named_AndTheDatabaseBcIsOneClickAway()
    {
        var doc = Open();
        string untrued = Vm(doc).TableText('\t');
        double dbG7 = Db(doc, "g7bc"), dbG1 = Db(doc, "g1bc");
        var trued = new TruedBc(Math.Round((dbG7 > 0 ? dbG7 : 0.3) * 1.05, 4), true, LoadTruedBc.Speeds, "2027-01-01");
        Assert.True(LoadTruedBc.Set(doc, trued));

        var vm = Vm(doc);
        Assert.True(vm.HasTrued);
        Assert.True(vm.UsingTrued);
        Assert.True(vm.UseG7);
        Assert.Equal(BcTruingViewModel.Bc(trued.Bc), vm.G7.Text);
        Assert.Equal(Strings.Format("Ballistic_TruedInUse", "G7", BcTruingViewModel.Bc(trued.Bc),
            Strings.Get("Ballistic_TruedFromSpeeds"), "2027-01-01"), vm.TruedNote);
        Assert.Equal(Strings.Get("Ballistic_UseDatabaseBc"), vm.SwitchBcText);
        Assert.NotEqual(untrued, vm.TableText('\t'));

        vm.SwitchBcCommand.Execute(null);
        Assert.False(vm.UsingTrued);
        Assert.True(vm.HasTrued);
        Assert.Equal(dbG7 > 0 ? dbG7.ToString("0.###", Inv) : "", vm.G7.Text);
        Assert.Equal(dbG1 > 0 ? dbG1.ToString("0.###", Inv) : "", vm.G1.Text);
        Assert.StartsWith(Strings.Format("Ballistic_TruedNotInUse", "G7", BcTruingViewModel.Bc(trued.Bc),
            Strings.Get("Ballistic_TruedFromSpeeds"), "2027-01-01"), vm.TruedNote);
        Assert.Equal(Strings.Get("Ballistic_UseTruedBc"), vm.SwitchBcText);
        // back on the database BC: exactly the untrued table
        Assert.Equal(untrued, vm.TableText('\t'));

        vm.SwitchBcCommand.Execute(null);
        Assert.True(vm.UsingTrued);
        Assert.Equal(BcTruingViewModel.Bc(trued.Bc), vm.G7.Text);

        // the projectile's own BCs were never touched
        Assert.Equal(dbG7, Db(doc, "g7bc"));
        Assert.Equal(dbG1, Db(doc, "g1bc"));
    }

    [SampleFact]
    public void Trued_ForAnotherBullet_IsNotUsed()
    {
        var doc = Open();
        string untrued = Vm(doc).TableText('\t');
        LoadTruedBc.Set(doc, new TruedBc(0.3, true, LoadTruedBc.Drops, "2027-01-01"));
        doc.Set("projectile", "pname", "Another bullet");
        var vm = Vm(doc);
        Assert.False(vm.HasTrued);
        Assert.NotEqual("0.3", vm.G7.Text);
        doc.Set("projectile", "pname", GrtLoadFile.Open(Samples.Load(Samples.Ladder)).Get("projectile", "pname")!);
        Assert.True(Vm(doc).HasTrued);
        Assert.NotNull(untrued);
    }

    /// <summary>Speeds flown by the engine at a known BC from the calculator's own shot, typed into the truing window
    /// in its units.</summary>
    static void TypeSpeeds(BcTruingViewModel t, Ext.ShotInputs shot, double bc, params double[] metres)
    {
        var rows = new Ext.Solver().Solve(shot with { DragModel = Ext.StandardDrag.G7(bc), Ranges = metres }).Rows;
        for (int i = 0; i < rows.Count; i++)
        {
            t.Lines[i].Range = t.RangeUnit.FromBase(rows[i].RangeM).ToString("R", Inv);
            t.Lines[i].Value = t.SpeedUnit.FromBase(rows[i].Velocity).ToString("R", Inv);
        }
    }

    [SampleFact]
    public async Task TrueBc_FindsTheBc_KeepInLoad_FliesIt()
    {
        var doc = Open();
        (TruedBc Bc, bool User)? saved = null;
        var vm = Vm(doc, (t, user) => { saved = (t, user); LoadTruedBc.Set(doc, t); return Task.FromResult(true); });
        var shot = vm.TruingShot();
        Assert.NotNull(shot);
        _dialogs.OnBcTruing = async t =>
        {
            t.UseG7 = true;
            TypeSpeeds(t, shot!, 0.287, 0, 300, 600);
            Assert.False(t.CanKeep);
            await t.CalculateCommand.ExecuteAsync(null);
            Assert.Equal("", t.Message);
            Assert.True(t.CanKeep);
            Assert.StartsWith(Strings.Format("BcTruing_Result", "G7", ""), t.ResultText);
            Assert.All(t.Lines.Take(3), l => Assert.NotEqual("", l.Calculated));
            t.AddToUserDb = true;
            return true;
        };
        await vm.TrueBcCommand.ExecuteAsync(null);
        var truing = Assert.Single(_dialogs.BcTruingWindows);
        Assert.True(truing.CanAddToUserDb);
        Assert.NotNull(saved);
        Assert.True(saved!.Value.User);
        Assert.True(saved.Value.Bc.G7);
        Assert.Equal(LoadTruedBc.Speeds, saved.Value.Bc.Method);
        Assert.Equal(0.287, saved.Value.Bc.Bc, 0.287 * 0.003);
        Assert.True(vm.UsingTrued);
        Assert.Equal(BcTruingViewModel.Bc(saved.Value.Bc.Bc), vm.G7.Text);
        Assert.Equal("", vm.Message ?? "");
    }

    [SampleFact]
    public async Task TrueBc_Cancelled_OrNotKept_ChangesNothing()
    {
        var doc = Open();
        var vm = Vm(doc, (_, _) => Task.FromResult(false));
        string table = vm.TableText('\t'), g7 = vm.G7.Text;
        await vm.TrueBcCommand.ExecuteAsync(null);                 // Cancel
        Assert.False(vm.HasTrued);
        var shot = vm.TruingShot()!;
        _dialogs.OnBcTruing = async t =>
        {
            TypeSpeeds(t, shot, 0.3, 0, 500);
            await t.CalculateCommand.ExecuteAsync(null);
            return true;
        };
        await vm.TrueBcCommand.ExecuteAsync(null);                 // Keep in load, but the load refused it
        Assert.False(vm.HasTrued);
        Assert.Equal(g7, vm.G7.Text);
        Assert.Equal(table, vm.TableText('\t'));
    }

    [SampleFact]
    public async Task TruingWindow_SaysWhyItCant()
    {
        var doc = Open();
        var vm = Vm(doc);
        var shot = vm.TruingShot()!;
        var t = new BcTruingViewModel(vm.TruingShot, true, 0.2, 0.3, Metre, UnitCatalog.MetrePerSecond, "Bullet", false);

        await t.CalculateCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Get("BcTruing_TooFewSpeeds"), t.Message);

        t.Lines[0].Range = "0";
        await t.CalculateCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format("BcTruing_Incomplete", 1), t.Message);

        t.Lines[0].Value = "800";
        t.Lines[2].Range = "300";
        t.Lines[2].Value = "820";
        await t.CalculateCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format("BcTruing_NotSlower", 3), t.Message);
        Assert.False(t.CanKeep);

        t.Lines[2].Value = "799.99";
        await t.CalculateCommand.ExecuteAsync(null);
        Assert.StartsWith(Head("BcTruing_NoSolution", 3), t.Message);

        t.UseDrops = true;
        Assert.Equal("", t.Message);                               // a new method clears the old answer
        t.Lines[0].Range = "50";
        t.Lines[0].Value = "2";
        t.Lines[2].Range = "";
        t.Lines[2].Value = "";
        await t.CalculateCommand.ExecuteAsync(null);
        Assert.StartsWith(Head("BcTruing_InsideZero", 1), t.Message);

        var none = new BcTruingViewModel(() => null, true, 0, 0, Metre, UnitCatalog.MetrePerSecond, "", false);
        none.Lines[0].Range = "0"; none.Lines[0].Value = "800";
        none.Lines[1].Range = "300"; none.Lines[1].Value = "700";
        await none.CalculateCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Get("BcTruing_ShotInvalid"), none.Message);
        Assert.NotNull(shot);
    }

    [SampleFact]
    public async Task TruingWindow_Drops_InMoa_RoundTrip()
    {
        var doc = Open();
        var vm = Vm(doc);
        var shot = vm.TruingShot()!;
        var rows = new Ext.Solver().Solve(shot with { DragModel = Ext.StandardDrag.G1(0.61), Ranges = [600, 900] }).Rows;
        var t = new BcTruingViewModel(vm.TruingShot, false, 0.6, 0, Metre, UnitCatalog.MetrePerSecond, "", false)
        {
            UseDrops = true,
        };
        t.DropUnit = t.DropUnits.Single(u => u.Unit == Ext.TruingDropUnit.Moa);
        for (int i = 0; i < rows.Count; i++)
        {
            t.Lines[i].Range = rows[i].RangeM.ToString("R", Inv);
            t.Lines[i].Value = rows[i].ElevationMoa.ToString("R", Inv);
        }
        await t.CalculateCommand.ExecuteAsync(null);
        Assert.Equal("", t.Message);
        Assert.Equal(0.61, t.Result!.Bc, 1e-4);
        Assert.False(t.Result.G7);
        Assert.Equal(LoadTruedBc.Drops, t.Result.Method);
        Assert.Contains(Strings.Format("BcTruing_Database", "G1", "0.600", "+1.7 %"), t.ResultText);
    }

    [SampleFact]
    public async Task KeepInLoad_FromTheDocument_StoresIt_AndAddsTheUserProjectile()
    {
        using var u = new TempUserDb();
        var doc = Open();
        double g7 = Db(doc, "g7bc");
        var dvm = new DocumentViewModel(_ws, doc, _noDb, u.Db, _dialogs, a => a());
        var trued = new TruedBc(0.2891, true, LoadTruedBc.Drops, "2027-01-01");

        Assert.True(await dvm.SaveTruedBcAsync(trued, addToUserDb: false));
        Assert.Equal(trued, LoadTruedBc.Read(doc));
        Assert.Empty(u.Db.Entries("projectile"));

        Assert.True(await dvm.SaveTruedBcAsync(trued, addToUserDb: true));
        var entry = Assert.Single(u.Db.Entries("projectile"));
        string pname = doc.Get("projectile", "pname")!.Trim();
        Assert.Equal(Strings.Format("BcTruing_EntryName", pname), entry.Get("pname"));
        Assert.Equal(0.2891, double.Parse(entry.Get("g7bc"), Inv), 12);
        Assert.StartsWith(Strings.Format("BcTruing_EntryDescr", "G7", "0.2891", Strings.Get("Ballistic_TruedFromDrops"), "2027-01-01",
            g7 > 0 ? BcTruingViewModel.Bc(g7) : "-"), entry.Get("descr"));
        Assert.Equal(Strings.Format("UserDb_Added", entry.Get("pname")), _dialogs.Infos[^1]);
        // the load keeps its projectile and its own BC
        Assert.Equal(pname, doc.Get("projectile", "pname")!.Trim());
        Assert.Equal(g7, Db(doc, "g7bc"));

        // a second copy gets a name of its own
        await dvm.SaveTruedBcAsync(trued, addToUserDb: true);
        Assert.Equal(2, u.Db.Entries("projectile").Count);

        // the calculator the document opens keeps through it
        Assert.NotNull(dvm.NewBallistic(new BallisticPrefs()).SaveTrued);

        doc.Locked = true;
        Assert.False(await dvm.SaveTruedBcAsync(trued with { Bc = 0.3 }, addToUserDb: true));
        Assert.Equal(Strings.Get("GunDb_Locked"), _dialogs.Errors[^1]);
        Assert.Equal(0.2891, LoadTruedBc.Read(doc)!.Bc);
    }
}
