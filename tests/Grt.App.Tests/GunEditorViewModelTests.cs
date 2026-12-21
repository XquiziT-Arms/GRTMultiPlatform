// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class GunEditorViewModelTests
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    GunEditorViewModel Import(LoadDocument load, FakeDialogs? d = null) =>
        new(GunEditMode.Import, DbEntry.Blank("gun").With("name", "Range Gun").With("data", GunData.FromLoad(load, "Range Gun")),
            load, _noDb, TestUserDb.Unused(), d ?? new FakeDialogs(), () => _ws.Units);

    static FieldViewModel Field(IEnumerable<object> rows, string name) => rows.OfType<FieldViewModel>().Single(f => f.Def.Name == name);

    [SampleFact]
    public void Import_ShowsTheLoadsCaliberAndBarrel_UnderItsTitle()
    {
        var load = _ws.Open(Samples.First);
        var e = Import(load);
        Assert.Equal(Strings.Get("GunDb_Editor_Import"), e.Title);
        Assert.Equal("Range Gun", e.Name);
        Assert.Equal(load.Get("caliber", "oal"), e.Scratch.Get("caliber", "oal"));
        Assert.Equal(load.Get("gun", "xe"), e.Scratch.Get("gun", "xe"));
        Assert.DoesNotContain(e.LeftRows.Concat(e.RightRows).OfType<FieldViewModel>(), f => f.Def.Name == "gjump");
        Assert.Equal(["mgun", "twistlen"], e.RightRows.OfType<FieldViewModel>().Select(f => f.Def.Name));
    }

    [SampleFact]
    public void ReadOnlyRows_UseTheLoadsProjectile()
    {
        var load = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, load, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var e = Import(load);
        string Info(IEnumerable<object> rows, string key) => rows.OfType<InfoRow>().Single(r => r.Label == Strings.Get(key)).Text;
        Assert.NotEqual("", Info(e.LeftRows, "Grid_ProjectilePath"));
        Assert.Equal(Info(vm.LeftRows, "Grid_ProjectilePath"), Info(e.LeftRows, "Grid_ProjectilePath"));
        Assert.Equal(Info(vm.LeftRows, "Grid_EffCaseVolume"), Info(e.LeftRows, "Grid_EffCaseVolume"));
    }

    [SampleFact]
    public void Units_FollowTheLoad()
    {
        var load = _ws.Open(Samples.First);
        _ws.SetUnits(UnitSet.Imperial);
        var vm = new DocumentViewModel(_ws, load, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var e = Import(load);
        Assert.Equal(Field(vm.LeftRows, "xe").UnitLabel, Field(e.LeftRows, "xe").UnitLabel);
    }

    [SampleFact]
    public void BlankName_OrInvalidField_CantSave()
    {
        var e = Import(_ws.Open(Samples.First));
        Assert.True(e.CanSave);
        e.Name = "  ";
        Assert.False(e.CanSave);
        e.Name = "x";
        Field(e.LeftRows, "oal").Text = "abc";
        Assert.False(e.CanSave);
    }

    [SampleFact]
    public void Edits_StayInTheEditor_UntilResult()
    {
        var load = _ws.Open(Samples.First);
        var before = load.Get("caliber", "oal");
        var e = Import(load);
        Field(e.LeftRows, "oal").Text = "70.5";
        e.Name = "Renamed";
        e.Description = "Note";
        var result = e.Result();
        Assert.Equal(before, load.Get("caliber", "oal"));
        Assert.Equal("Renamed", result.Get("name"));
        Assert.Equal("Note", result.Get("descr"));
        var gun = GunData.Read(result.Get("data"))!;
        Assert.Equal("Renamed", gun.Name);
        Assert.Equal(70.5, gun.Data.GetNumber("caliber", "oal"), 6);
        Assert.Null(gun.Data.Get("projectile", "mp"));   // the load's projectile is only shown, never saved
    }

    [SampleFact]
    public void Result_KeepsUnknownSectionsAndInputs()
    {
        var load = _ws.Open(Samples.First);
        var data = XDocument.Parse(GunData.FromLoad(load, "Old"));
        var root = data.Root!.Element("InnerBallistikInput")!;
        root.Add(new XElement("leakage", new XElement("input", new XAttribute("name", "gap"), new XAttribute("value", "0.1"))));
        root.Element("caliber")!.Add(new XElement("input", new XAttribute("name", "future"), new XAttribute("value", "42"),
            new XAttribute("unit", ""), new XAttribute("type", "string"), new XAttribute("descr", "")));
        var entry = DbEntry.Blank("gun").With("name", "Old").With("data", data.ToString()).With("cdate", "2026-01-02");

        var e = new GunEditorViewModel(GunEditMode.Edit, entry, load, _noDb, TestUserDb.Unused(), new FakeDialogs(), () => _ws.Units);
        var result = e.Result();

        var gun = GunData.Read(result.Get("data"))!;
        Assert.Equal("0.1", gun.Data.Get("leakage", "gap"));
        Assert.Equal("42", gun.Data.Get("caliber", "future"));
        Assert.Equal("2026-01-02", result.Get("cdate"));
        Assert.Equal(Strings.Get("GunDb_Editor_Edit"), e.Title);
    }

    [SampleFact]
    public void New_StartsEmpty()
    {
        var e = new GunEditorViewModel(GunEditMode.New, DbEntry.Blank("gun").With("name", "noname"),
            _ws.Open(Samples.First), _noDb, TestUserDb.Unused(), new FakeDialogs(), () => _ws.Units);
        Assert.Equal("noname", e.Name);
        Assert.Equal("", Field(e.LeftRows, "oal").Text);
        Assert.Equal(Strings.Get("GunDb_Editor_New"), e.Title);
    }

    [SampleFact]
    public async Task PickCaliber_FillsTheEditor_NotTheLoad()
    {
        var load = _ws.Open(Samples.First);
        var name = load.Get("caliber", "CaliberName");
        var cal = DbEntry.Blank("caliber").With(DbEntry.NameColumn("caliber"), "Picked Cal");
        var d = new FakeDialogs { PickAnswer = new DbItem(0, "", "Picked Cal", "", "", cal) };
        var e = Import(load, d);
        var search = e.LeftRows.OfType<SearchRow>().Single();

        await e.PickCaliberCommand.ExecuteAsync(search.Group);

        Assert.Equal("Picked Cal", e.Scratch.Get("caliber", "CaliberName"));
        Assert.Equal("Picked Cal", search.Text);
        Assert.Equal(name, load.Get("caliber", "CaliberName"));
        Assert.NotNull(d.LastPicker);   // the caliber picker was shown
        Assert.False(search.HasAddToDb);
    }

    /// <summary>Calibers are edited only in the Cartridge Designer, from the gun editor's
    /// caliber picker too: New and Edit open the designer, not a second caliber editor.</summary>
    [SampleFact]
    public async Task PickCaliber_NewAndEdit_OpenTheCartridgeDesigner()
    {
        var load = _ws.Open(Samples.First);
        var d = new FakeDialogs();
        var e = Import(load, d);
        await e.PickCaliberCommand.ExecuteAsync(e.LeftRows.OfType<SearchRow>().Single().Group);
        var picker = d.LastPicker!;
        Assert.NotNull(picker.DesignCaliber);
        Assert.False(picker.HasEdit);
        DbItem? requested = new(0, "", "x", "", "", null);
        picker.DesignRequested += item => requested = item;
        await picker.NewCommand.ExecuteAsync(null);
        Assert.Null(requested);   // a new caliber in the designer
        picker.DesignCaliber!(null);
        Assert.Single(d.CartridgeDesigners);
    }
    [SampleFact]
    public async Task PickCaliber_ReplacesTheCaliberfile_WithThePickedCalibers()
    {
        var load = _ws.Open(Samples.First);
        var gunLoad = _ws.Open(Samples.First);
        gunLoad.ReplaceSection(new XElement("caliberfile",
            new XElement("var", new XAttribute("name", "cipname"), new XAttribute("value", "Cal%20A")),
            new XElement("var", new XAttribute("name", "L1"), new XAttribute("value", "11.11"))));
        var entry = DbEntry.Blank("gun").With("name", "G").With("data", GunData.FromLoad(gunLoad, "G"));
        var cal = DbEntry.Blank("caliber").With("cipname", "Cal B, 6.5\"").With("L1", "49.49").With("Pmax", "4200");
        var d = new FakeDialogs { PickAnswer = new DbItem(0, "", "Cal B, 6.5\"", "", "", cal) };
        var e = new GunEditorViewModel(GunEditMode.Edit, entry, load, _noDb, TestUserDb.Unused(), d, () => _ws.Units);

        await e.PickCaliberCommand.ExecuteAsync(e.LeftRows.OfType<SearchRow>().Single().Group);

        var file = XDocument.Parse(e.Result().Get("data")).Root!.Element("InnerBallistikInput")!.Element("caliberfile")!;
        var vars = file.Elements("var").Select(v => ((string)v.Attribute("name")!, (string)v.Attribute("value")!)).ToList();
        Assert.DoesNotContain(vars, v => Uri.UnescapeDataString(v.Item2).Contains("Cal A"));
        Assert.Equal(DbEntry.Columns["caliber"], vars.Select(v => v.Item1));   // every column, in GRT's order
        Assert.Contains(("cipname", "Cal%20B%2C%206.5%22"), vars);
        Assert.Contains(("L1", "49.49"), vars);
        Assert.Contains(("Pmax", "4200"), vars);
    }

    [SampleFact]
    public async Task Leakage_EditsTheScratch_AndTheSavedGunKeepsTheGroup()
    {
        var load = _ws.Open(Samples.Load("031 leak gap and round hole"));
        var d = new FakeDialogs();
        var e = Import(load, d);
        var row = e.RightRows.OfType<InfoRow>().Single(r => r.Label == Strings.Get("Grid_Leakage"));
        Assert.Same(e.LeakageCommand, row.Edit);
        await e.LeakageCommand.ExecuteAsync(null);
        var editor = Assert.Single(d.Leakages);
        Assert.Equal(2, editor.Items.Count);
        editor.AddCommand.Execute(Leak.Slot);
        editor.Apply();
        Assert.Equal("3 leaks", row.Text);
        Assert.Equal(2, load.ToEngineInputs().W.Leakage!.Count);   // the open load is untouched
        Assert.Equal(3, GunData.Read(e.Result().Get("data"))!.Data.ToEngineInputs().W.Leakage!.Count);
    }
}
