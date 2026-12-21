// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class GunDbViewModelTests
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    static UserEntry Gun(LoadDocument from, string name) =>
        DbEntry.Blank("gun").With("name", name).With("data", GunData.FromLoad(from, name));

    GunDbViewModel Vm(TempUserDb u, LoadDocument load, FakeDialogs d) => new(load, _noDb, u.Db, d, () => UnitSet.Metric);

    [SampleFact]
    public void Lists_SortedByName_WithDate()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "b gun"));
        var a = u.Db.Add("gun", Gun(load, "A gun"));
        u.Db.Update("gun", a, a.With("descr", "x"));

        var vm = Vm(u, load, new FakeDialogs());

        Assert.Equal(["A gun", "b gun"], vm.Rows.Select(r => r.Name));
        Assert.All(vm.Rows, r => Assert.Equal("2026-10-09", r.Date));
        Assert.Null(vm.Selected);
    }

    [SampleFact]
    public async Task New_NameWithOddCharacters_RoundTrips()
    {
        using var u = new TempUserDb();
        const string odd = "Rem 700 (24\") #2 100%";
        var d = new FakeDialogs { OnEditGun = e => { e.Name = odd; return true; } };
        var vm = Vm(u, _ws.Open(Samples.First), d);

        await vm.NewCommand.ExecuteAsync(null);

        var saved = Assert.Single(new UserDb(u.Dir).Entries("gun"));
        Assert.Equal(odd, saved.Get("name"));
        Assert.Equal(odd, GunData.Read(saved.Get("data"))!.Name);
        Assert.Equal(odd, vm.Selected!.Name);
    }

    // Review: an empty gun list gave no hint how to add a gun.
    [SampleFact]
    public async Task EmptyList_ShowsTheHint_UntilAGunIsAdded()
    {
        using var u = new TempUserDb();
        var vm = Vm(u, _ws.Open(Samples.First), new FakeDialogs { OnEditGun = _ => true });
        Assert.True(vm.IsEmpty);
        await vm.NewCommand.ExecuteAsync(null);
        Assert.False(vm.IsEmpty);
    }

    [SampleFact]
    public async Task New_Cancel_SavesNothing()
    {
        using var u = new TempUserDb();
        var vm = Vm(u, _ws.Open(Samples.First), new FakeDialogs());
        await vm.NewCommand.ExecuteAsync(null);
        Assert.False(File.Exists(u.Db.PathOf("gun")));
    }

    [SampleFact]
    public async Task Copy_StartsFromSelected_AndGetsCopyN()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "G"));
        var d = new FakeDialogs { OnEditGun = e => { Assert.Equal("G Copy1", e.Name); return true; } };   // shown, not renamed silently
        var vm = Vm(u, load, d);
        vm.Selected = vm.Rows[0];

        await vm.CopyCommand.ExecuteAsync(null);

        Assert.Equal(["G", "G Copy1"], vm.Rows.Select(r => r.Name));
    }

    // Review: a gun renamed to another gun's name made two guns of one name (guns are found by name).
    [SampleFact]
    public async Task Edit_ToAnotherGunsName_SaysSo_AndAsksAgain_WithTheEditsKept()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "G"));
        u.Db.Add("gun", Gun(load, "H"));
        var names = new Queue<string>(["g", "K"]);
        var seen = new List<string>();
        var d = new FakeDialogs
        {
            OnEditGun = e => { seen.Add(e.Description); e.Description = "edited"; e.Name = names.Dequeue(); return true; },
        };
        var vm = Vm(u, load, d);
        vm.Selected = vm.Rows.Single(r => r.Name == "H");

        await vm.EditCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Format("GunDb_NameTaken", "g"), Assert.Single(d.Errors));
        Assert.Equal(["", "edited"], seen);
        Assert.Equal(["G", "K"], vm.Rows.Select(r => r.Name));
        Assert.Equal("K", vm.Selected!.Settings!.Name);
    }

    [SampleFact]
    public async Task New_WithATakenName_SaysSo_AndAsksAgain()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "G"));
        var names = new Queue<string>(["G", "K"]);
        var d = new FakeDialogs { OnEditGun = e => { e.Name = names.Dequeue(); return true; } };
        var vm = Vm(u, load, d);

        await vm.NewCommand.ExecuteAsync(null);

        Assert.Single(d.Errors);
        Assert.Equal(["G", "K"], vm.Rows.Select(r => r.Name));
    }

    [SampleFact]
    public async Task Edit_SavesChanges_InPlace()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "G"));
        var d = new FakeDialogs
        {
            OnEditGun = e =>
            {
                Assert.Equal(Strings.Get("GunDb_Editor_Edit"), e.Title);
                e.Description = "new note";
                return true;
            },
        };
        var vm = Vm(u, load, d);
        vm.Selected = vm.Rows[0];

        await vm.EditCommand.ExecuteAsync(null);

        var saved = Assert.Single(u.Db.Entries("gun"));
        Assert.Equal("new note", saved.Get("descr"));
        Assert.Equal("2026-10-09", saved.Get("mdate"));
    }

    [SampleFact]
    public async Task Edit_GunRemovedMeanwhile_AsksToSaveAsNew()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "G"));
        var d = new FakeDialogs { OnEditGun = _ => { u.Db.Delete("gun", u.Db.Entries("gun")[0]); return true; } };
        d.Confirms.Enqueue(true);
        var vm = Vm(u, load, d);
        vm.Selected = vm.Rows[0];

        await vm.EditCommand.ExecuteAsync(null);

        Assert.Contains(Strings.Get("UserDb_Gone"), d.Asked);
        Assert.Single(u.Db.Entries("gun"));
    }

    [SampleFact]
    public async Task Delete_AsksFirst()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "G"));
        var d = new FakeDialogs();
        d.Confirms.Enqueue(false);
        d.Confirms.Enqueue(true);
        var vm = Vm(u, load, d);
        vm.Selected = vm.Rows[0];

        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Single(vm.Rows);
        vm.Selected = vm.Rows[0];
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(vm.Rows);
    }

    [SampleFact]
    public async Task Import_TakesGunsOnly_AndShowsSummary()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        var src = Path.Combine(u.Dir, "in.xml");
        File.WriteAllBytes(src, UserDbFile.Encode(UserDbFile.Write(
            [("gun", Gun(load, "Imported")), ("caliber", DbEntry.Blank("caliber").With(DbEntry.NameColumn("caliber"), "C"))])));
        var d = new FakeDialogs();
        d.UserFileOpens.Enqueue(src);
        var vm = Vm(u, load, d);

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Equal(["Imported"], vm.Rows.Select(r => r.Name));
        Assert.False(File.Exists(u.Db.PathOf("caliber")));
        Assert.Equal(Strings.Format("UserDb_Imported", 1, 0, 0), Assert.Single(d.Infos));
    }

    [SampleFact]
    public async Task Export_WritesSelected_ButNeverTheLiveFile()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "G"));
        u.Db.Add("projectile", DbEntry.Blank("projectile").With("pname", "Bullet"));
        var live = File.ReadAllBytes(u.Db.PathOf("gun"));
        var bullets = File.ReadAllBytes(u.Db.PathOf("projectile"));
        var d = new FakeDialogs();
        var outPath = Path.Combine(u.Dir, "out.gun");
        d.UserFileSaves.Enqueue(u.Db.PathOf("gun"));
        d.UserFileSaves.Enqueue(u.Db.PathOf("projectile"));   // another table's live file is refused too
        d.UserFileSaves.Enqueue(outPath);
        var vm = Vm(u, load, d);
        vm.Selected = vm.Rows[0];

        await vm.ExportCommand.ExecuteAsync(null);
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Equal([Strings.Format("Db_ExportLive", "gun.xml"), Strings.Format("Db_ExportLive", "projectile.xml")], d.Errors);
        Assert.Equal(live, File.ReadAllBytes(u.Db.PathOf("gun")));
        Assert.Equal(bullets, File.ReadAllBytes(u.Db.PathOf("projectile")));

        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Equal(["G"], UserDbFile.Read(outPath).Select(e => e.Entry.Get("name")));
    }

    [SampleFact]
    public async Task Apply_SetsTheGunOnTheLoad()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        var gunLoad = _ws.Open(Samples.First);
        gunLoad.Set("gun", "xe", "612");
        u.Db.Add("gun", Gun(gunLoad, "Long"));
        var vm = Vm(u, load, new FakeDialogs());
        vm.Selected = vm.Rows[0];

        Assert.True(await vm.ApplyAsync());

        Assert.Equal("612", load.Get("gun", "xe"));
        Assert.Equal("Long", load.Get("gun", "GunName"));
        Assert.True(load.Changed);
    }

    [SampleFact]
    public void LockedLoad_DisablesApply_WithReason()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "G"));
        var vm = Vm(u, load, new FakeDialogs());
        vm.Selected = vm.Rows[0];
        Assert.True(vm.CanApply);
        load.Locked = true;
        vm.Selected = null;
        vm.Selected = vm.Rows[0];
        Assert.False(vm.CanApply);
        Assert.Equal(Strings.Get("GunDb_Locked"), vm.ApplyTip);
    }

    [SampleFact]
    public async Task UnreadableData_ListedButNotEditable()
    {
        using var u = new TempUserDb();
        u.Db.Add("gun", DbEntry.Blank("gun").With("name", "Broken").With("data", "not xml"));
        var d = new FakeDialogs { OnEditGun = _ => throw new Xunit.Sdk.XunitException("editor must not open") };
        d.Confirms.Enqueue(true);
        var load = _ws.Open(Samples.First);
        var vm = Vm(u, load, d);
        vm.Selected = vm.Rows.Single();

        await vm.EditCommand.ExecuteAsync(null);
        Assert.False(await vm.ApplyAsync());
        Assert.Equal([Strings.Get("GunDb_Unreadable"), Strings.Get("GunDb_Unreadable")], d.Errors);
        Assert.False(load.Changed);

        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(vm.Rows);
    }

    [SampleFact]
    public void DamagedFile_ShowsError_DisablesWrites()
    {
        using var u = new TempUserDb();
        File.WriteAllText(u.Db.PathOf("gun"), "<GordonsReloadingTool><gunfile><var");
        var before = File.ReadAllText(u.Db.PathOf("gun"));
        var vm = Vm(u, _ws.Open(Samples.First), new FakeDialogs());

        Assert.NotNull(vm.UserError);
        Assert.Empty(vm.Rows);
        Assert.False(vm.NewCommand.CanExecute(null));
        Assert.False(vm.ImportCommand.CanExecute(null));
        Assert.Equal(before, File.ReadAllText(u.Db.PathOf("gun")));
    }

    [SampleFact]
    public void SelectMatch_FindsTheLoadsGun()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        var other = _ws.Open(Samples.First);
        other.Set("gun", "xe", "1");
        u.Db.Add("gun", Gun(other, "Other"));
        u.Db.Add("gun", Gun(load, load.Get("gun", "GunName") ?? ""));
        var vm = Vm(u, load, new FakeDialogs());

        Assert.True(vm.SelectMatch());
        Assert.Equal(load.Get("gun", "GunName") ?? "", vm.Selected!.Name);
    }

    // A load named "Krieger-1 Copy1" with Krieger-1's values asked "No exact match" on every open.
    [SampleFact]
    public void SelectMatch_CopyNamedLoad_SelectsTheGunWithItsValues()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        load.Set("gun", "GunName", "Krieger-1 Copy1");
        var other = GunData.Read(GunData.FromLoad(load, "Other"))!.Data;   // a copy: _ws.Open gives the same load
        other.Set("gun", "xe", "1");
        u.Db.Add("gun", Gun(other, "Other"));
        u.Db.Add("gun", Gun(load, "A twin"));        // same values, another name: the original name wins
        u.Db.Add("gun", Gun(load, "Krieger-1"));
        var vm = Vm(u, load, new FakeDialogs());

        Assert.True(vm.SelectMatch());
        Assert.Equal("Krieger-1", vm.Selected!.Name);
        Assert.Equal("Krieger-1 Copy1", load.Get("gun", "GunName"));   // opening doesn't change the load
    }

    [SampleFact]
    public void SelectMatch_RenamedLoad_SelectsAGunWithItsValues()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        load.Set("gun", "GunName", "My rifle");
        u.Db.Add("gun", Gun(load, "Krieger-1"));
        var vm = Vm(u, load, new FakeDialogs());

        Assert.True(vm.SelectMatch());
        Assert.Equal("Krieger-1", vm.Selected!.Name);
    }

    [SampleFact]
    public void SelectMatch_CopyNamedLoad_OtherValues_SelectsTheOriginal_ButAnEditedLoadStillAsks()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "Krieger-1"));
        load.Set("gun", "xe", "1");   // after saving: the load now has other values than the gun

        load.Set("gun", "GunName", "Krieger-1 Copy2");
        var vm = Vm(u, load, new FakeDialogs());
        Assert.True(vm.SelectMatch());
        Assert.Equal("Krieger-1", vm.Selected!.Name);

        load.Set("gun", "GunName", "Krieger-1");      // same name, other values: GRT's "No exact match"
        Assert.False(Vm(u, load, new FakeDialogs()).SelectMatch());

        load.Set("gun", "GunName", "KRIEGER-1 Copy1");   // Gun names are keys without case, as the Gun DB's
        vm = Vm(u, load, new FakeDialogs());
        Assert.True(vm.SelectMatch());
        Assert.Equal("Krieger-1", vm.Selected!.Name);
    }

    [Theory]
    [InlineData("Krieger-1 Copy1", "Krieger-1")]
    [InlineData("Krieger-1 Copy1 Copy3", "Krieger-1")]
    [InlineData("Krieger-1", "Krieger-1")]
    [InlineData("Copycat", "Copycat")]
    [InlineData("Rifle Copy", "Rifle Copy")]
    public void OriginalName_DropsCopyN(string name, string original) =>
        Assert.Equal(original, GunDbViewModel.OriginalName(name));

    [SampleFact]
    public async Task ImportFromLoad_EditorThenSaved_AndSelected()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        var d = new FakeDialogs
        {
            OnEditGun = e =>
            {
                Assert.Equal(Strings.Get("GunDb_Editor_Import"), e.Title);
                e.Name = "From Load";
                return true;
            },
        };
        var vm = Vm(u, load, d);

        await vm.ImportFromLoadAsync();

        Assert.Equal("From Load", vm.Selected!.Name);
        Assert.Equal(load.Get("caliber", "oal"), vm.Selected.Settings!.Data.Get("caliber", "oal"));
    }

    [SampleFact]
    public async Task Copy_RenamedToCopyN_StoresMatchingGunName()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "G"));
        var d = new FakeDialogs { OnEditGun = _ => true };
        var vm = Vm(u, load, d);
        vm.Selected = vm.Rows[0];

        await vm.CopyCommand.ExecuteAsync(null);

        Assert.Equal(["G", "G Copy1"], vm.Rows.Select(r => r.Name));
        Assert.All(vm.Rows, r => Assert.Equal(r.Name, r.Settings!.Name));
    }

    [SampleFact]
    public async Task ImportFromLoad_NameClash_StoresMatchingGunName()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        var name = load.Get("gun", "GunName") ?? "";
        u.Db.Add("gun", Gun(load, name.Trim().Length > 0 ? name.Trim() : "noname"));
        var vm = Vm(u, load, new FakeDialogs { OnEditGun = _ => true });

        await vm.ImportFromLoadAsync();

        Assert.Equal(2, vm.Rows.Count);
        Assert.All(vm.Rows, r => Assert.Equal(r.Name, r.Settings!.Name));
        Assert.EndsWith("Copy1", vm.Selected!.Name);
    }
    [SampleFact]
    public async Task Import_NameClash_StoresMatchingGunName_AndLeavesExistingGunsAlone()
    {
        using var u = new TempUserDb();
        var load = _ws.Open(Samples.First);
        u.Db.Add("gun", Gun(load, "G"));
        u.Db.Add("gun", Gun(load, "Hx").With("name", "H"));   // GRT wrote it with another GunName: not ours to fix
        var before = u.Db.Entries("gun");
        var src = Path.Combine(u.Dir, "in.xml");
        File.WriteAllBytes(src, UserDbFile.Encode(UserDbFile.Write([("gun", Gun(load, "G").With("descr", "theirs"))])));
        var d = new FakeDialogs();
        d.UserFileOpens.Enqueue(src);
        var vm = Vm(u, load, d);

        await vm.ImportCommand.ExecuteAsync(null);

        var after = u.Db.Entries("gun");
        Assert.Equal(["G", "H", "G Copy1"], after.Select(e => e.Get("name")));
        Assert.Equal("G Copy1", GunData.Read(after[2].Get("data"))!.Name);
        Assert.True(after[0].SameAs(before[0]));
        Assert.True(after[1].SameAs(before[1]));
        Assert.Equal(Strings.Format("UserDb_Imported", 1, 0, 1), Assert.Single(d.Infos));
    }
}
