// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Projectile Database ▸ Import… of a QuickLOAD bullet list (.bul). Made-up rows only, no QuickLOAD data.</summary>
public sealed class ImportBulletListTests
{
    static string Row(string name, string mass = "175", string dia = ".308")
    {
        var f = new string[21];
        Array.Fill(f, "");
        (f[0], f[1], f[2], f[6], f[8], f[10], f[20]) = (name, mass, "1.240", "G1", dia, "0.505", "25");
        return "\"" + string.Join("\",\"", f) + "\"";
    }

    static string WriteList(string dir, params string[] rows)
    {
        var path = Path.Combine(dir, "testmaker.bul");
        File.WriteAllText(path, string.Join("\r\n", rows));
        return path;
    }

    static DbPickerViewModel Picker(TempUserDb u, FakeDialogs d, string table = "projectile") =>
        new(_ => [], u.Db, table, "t", d, () => UnitSet.Metric) { Tab = 1 };

    [Fact]
    public async Task BulletList_ShowsTheTickList_ImportsTheTicked_NamesWithoutCopyN()
    {
        using var u = new TempUserDb();
        var list = WriteList(u.Dir, Row(".308, 175, Match 1234"), Row(".224, 77, Varmint 5678", "77", ".224"), Row("No weight", ""));
        var d = new FakeDialogs();
        d.BulletListAnswer = vm => { vm.Rows[1].Bring = false; return true; };
        d.UserFilesOpens.Enqueue([list]);
        await Picker(u, d).ImportCommand.ExecuteAsync(null);
        Assert.True(Assert.Single(d.UserFilesBulletLists));
        var vm = Assert.Single(d.BulletListImports);
        Assert.Equal(2, vm.Rows.Count);
        Assert.Equal(Strings.Format("BulletList_LeftOut", 1), vm.LeftOut);
        var b = Assert.Single(u.Db.Entries("projectile"));
        Assert.Equal(("Testmaker", "Match 1234", "userfile", "qlimport"), (b.Get("mname"), b.Get("pname"), b.Get("mode"), b.Get("status")));
        Assert.Equal(Strings.Format("UserDb_Imported", 1, 0, 0), Assert.Single(d.Infos));

        // the same list again: the bullet already there is not ticked, the other one is
        d.UserFilesOpens.Enqueue([list]);
        d.BulletListAnswer = _ => true;
        await Picker(u, d).ImportCommand.ExecuteAsync(null);
        var again = d.BulletListImports[1];
        Assert.Equal([false, true], again.Rows.Select(r => r.Bring));
        Assert.Equal(Strings.Get("BulletList_InYours"), again.Rows[0].Status);
        Assert.Equal(["Match 1234", "Varmint 5678"], u.Db.Entries("projectile").Select(e => e.Get("pname")));
    }

    [Fact]
    public async Task Cancel_EndsTheImport_NothingWritten_LaterFilesNotAsked()
    {
        using var u = new TempUserDb();
        var first = WriteList(Directory.CreateDirectory(Path.Combine(u.Dir, "a")).FullName, Row("One"));
        var second = WriteList(Directory.CreateDirectory(Path.Combine(u.Dir, "b")).FullName, Row("Two"));
        var d = new FakeDialogs { BulletListAnswer = _ => false };
        d.UserFilesOpens.Enqueue([first, second]);
        await Picker(u, d).ImportCommand.ExecuteAsync(null);
        Assert.Single(d.BulletListImports);
        Assert.Empty(u.Db.Entries("projectile"));
        Assert.Empty(d.Infos);
    }

    [Fact]
    public async Task ListWithoutBullets_SaysSo()
    {
        using var u = new TempUserDb();
        var list = WriteList(u.Dir, "; nothing", Row("No weight", ""));
        var d = new FakeDialogs();
        d.UserFilesOpens.Enqueue([list]);
        await Picker(u, d).ImportCommand.ExecuteAsync(null);
        Assert.Empty(d.BulletListImports);
        Assert.Equal(Strings.Format("BulletList_Empty", "testmaker.bul"), Assert.Single(d.Errors));
    }

    [Fact]
    public async Task OtherTables_DontOfferBulletLists()
    {
        using var u = new TempUserDb();
        var d = new FakeDialogs();
        d.UserFilesOpens.Enqueue([]);
        await Picker(u, d, "caliber").ImportCommand.ExecuteAsync(null);
        Assert.False(Assert.Single(d.UserFilesBulletLists));
    }

    [Fact]
    public void BulletTheGmpDatabaseHolds_IsNotTicked_AndNamed()
    {
        var list = QuickLoadBullets.Parse(Row(".308, 175, Match #1234") + "\n" + Row("Fresh 9999", "150"), "testmaker.bul");
        var known = new[] { new QuickLoadBullets.KnownBullet("Testmaker", "MK 1234", 7.82, 175, () => 31.5) };
        var vm = new ImportBulletListViewModel("testmaker.bul", list, [], known);
        Assert.Equal([false, true], vm.Rows.Select(r => r.Bring));
        Assert.Equal(Strings.Format("BulletList_InGmp", "Testmaker MK 1234"), vm.Rows[0].Status);
        Assert.Equal(Strings.Get("BringBack_New"), vm.Rows[1].Status);
        Assert.Equal("∅ 7.82 mm, 150 gr, 31.5 mm, G1 0.505", vm.Rows[1].Values);
        Assert.False(vm.HasLeftOut);
        vm.NoneCommand.Execute(null);
        Assert.False(vm.CanImport);
        vm.AllCommand.Execute(null);
        Assert.Equal(2, vm.Chosen.Count());
    }
}
