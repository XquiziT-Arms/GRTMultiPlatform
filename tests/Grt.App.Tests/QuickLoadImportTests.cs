// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>QuickLOAD imports in the app: a load (.dat) opened or dropped, the note on imported data, and
/// Caliber Database ▸ Import… of a caliber list (.vol). Made-up files only, no QuickLOAD data.</summary>
public sealed class QuickLoadImportTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly string _tmp = Directory.CreateTempSubdirectory("gmp-qlimport-").FullName;
    readonly MainWindowViewModel _vm;

    public QuickLoadImportTests() => _vm = new(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a());

    public void Dispose()
    {
        _vm.Dispose();
        _ws.Dispose();
        _noDb.Dispose();
        Directory.Delete(_tmp, true);
    }

    const string Load = """
        [metrics]
        pattyp=7 Testcal Magnum
        volful= 61.6
        patlan= 3
        hullen= 2
        bultyp=.300, 150, Testmaker Hunter 1234
        bulgew= 150
        [chargedata]
        pulver=Testpowder TP42 *T
        powwht= 50
        """;

    string Write(string name, string text)
    {
        var path = Path.Combine(_tmp, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public async Task DroppedLoad_OpensAsANewLoad_WithTheNote_AndOffersToSaveTheCaliber()
    {
        var dat = Write("Test load.dat", Load);
        Assert.Equal([dat], MainWindowViewModel.Openable([dat, Path.Combine(_tmp, "x.jpg")]));
        await _vm.OpenDroppedAsync([dat]);
        var doc = Assert.Single(_vm.Tabs).Document;
        Assert.Equal(Path.Combine(_tmp, "Test load" + GrtLoadFile.Extension), doc.CopyPath);
        var (title, message, _) = Assert.Single(_dialogs.Alerts);
        Assert.Equal(Strings.Get("QlImport_Title"), title);
        Assert.Contains(Strings.Get("QlImport_Units"), message);
        Assert.Contains(Strings.Get("QlImport_Powder"), message);
        Assert.Contains(Strings.Format("QlLoad_Caliber", Strings.Format("QlLoad_NotFound", "7 Testcal Magnum")), message);
        // not in the GMP Database: offered as the user's own caliber (answered "Not now" here)
        Assert.Equal(Strings.Format("QlLoad_SaveCaliber", "7 Testcal Magnum"), Assert.Single(_dialogs.AlertAsks).Item2);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task DatOfAnotherProgram_IsRefused_NoTab()
    {
        var dat = Write("save.dat", "[game]\nlevel=3\n");
        await _vm.OpenDroppedAsync([dat]);
        Assert.Empty(_vm.Tabs);
        Assert.Single(_dialogs.Errors);
        Assert.Empty(_dialogs.Alerts);
    }

    static string VolRow(string name, string vol = "61.6") =>
        $"\"{name}\",\"{vol}\",\"2\",\".3\",\".6\",\"45\",\"400\",\"Piezo CIP\",\"3\",\"\",\"\",\"\",\"\",\"\",\"\",\"\",\"\"";

    static DbPickerViewModel Picker(TempUserDb u, FakeDialogs d, string table) =>
        new(_ => [], u.Db, table, "t", d, () => UnitSet.Metric) { Tab = 1 };

    [Fact]
    public async Task CaliberList_NoteFirst_ThenTheTickList_ImportsTheTicked()
    {
        using var u = new TempUserDb();
        var vol = Write("test.vol", string.Join("\r\n", " 3 [calibers]", VolRow("7 Testcal Mag."), VolRow("7 Other"), VolRow("No case", "")));
        var d = new FakeDialogs();
        d.BulletListAnswer = vm => { vm.Rows[1].Bring = false; return true; };
        d.UserFilesOpens.Enqueue([vol]);
        await Picker(u, d, "caliber").ImportCommand.ExecuteAsync(null);
        Assert.True(Assert.Single(d.UserFilesCaliberLists));
        var (title, message, _) = Assert.Single(d.Alerts);
        Assert.Equal(Strings.Get("QlImport_Title"), title);
        Assert.Contains(Strings.Get("QlImport_Units"), message);
        var vm = Assert.Single(d.BulletListImports);
        Assert.Equal(Strings.Get("CaliberList_Title"), vm.Title);
        Assert.Equal(Strings.Format("CaliberList_LeftOut", 1), vm.LeftOut);
        Assert.Equal("61.6 gr H₂O, L3 50.8 mm, ∅ 7.62 mm, L6 76.2 mm, 4000 bar", vm.Rows[0].Values);
        var c = Assert.Single(u.Db.Entries("caliber"));
        Assert.Equal(("7 Testcal Mag.", "CIP", "qlimport"), (c.Get("cipname"), c.Get("standard"), c.Get("status")));

        // again: the caliber already there is not ticked
        d.UserFilesOpens.Enqueue([vol]);
        d.BulletListAnswer = _ => true;
        await Picker(u, d, "caliber").ImportCommand.ExecuteAsync(null);
        Assert.Equal([false, true], d.BulletListImports[1].Rows.Select(r => r.Bring));
        Assert.Equal(Strings.Get("BulletList_InYours"), d.BulletListImports[1].Rows[0].Status);
    }

    [Fact]
    public void CaliberTheGmpDatabaseHolds_IsNotTicked_AndNamed()
    {
        var list = QuickLoadCalibers.Parse(VolRow(".308 Win.") + "\n" + VolRow("7 New"), "x.vol");
        var vm = new ImportBulletListViewModel("x.vol", list, [], n => n == ".308 Win." ? ".308 Winchester" : null);
        Assert.Equal([false, true], vm.Rows.Select(r => r.Bring));
        Assert.Equal(Strings.Format("BulletList_InGmp", ".308 Winchester"), vm.Rows[0].Status);
        Assert.Equal("CIP", vm.Rows[0].Caliber);
    }

    [Fact]
    public async Task BulletList_TheNoteComesBeforeTheTickList_OtherFilesNoNote()
    {
        using var u = new TempUserDb();
        var bul = Write("testmaker.bul", "\".308, 175, Match 1234\",\"175\",\"1.240\",\"\",\"\",\"\",\"G1\",\"\",\".308\",\"\",\"0.505\"");
        var d = new FakeDialogs { BulletListAnswer = _ => false };
        d.UserFilesOpens.Enqueue([bul]);
        await Picker(u, d, "projectile").ImportCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Get("QlImport_Title"), Assert.Single(d.Alerts).Item1);
        Assert.Single(d.BulletListImports);

        var none = new FakeDialogs();
        none.UserFilesOpens.Enqueue([]);
        await Picker(u, none, "caliber").ImportCommand.ExecuteAsync(null);
        Assert.Empty(none.Alerts);
    }
}
