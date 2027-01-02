// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

[CollectionDefinition(nameof(UserFieldsTests), DisableParallelization = true)]
public sealed class UserFieldsCollection;

/// <summary>The user's own names for Barrel round count and Tuner setting, and the Results line each can show
/// ("touch CBTO − CBTO"). The setups are app-wide, so these tests run alone and put the defaults back.</summary>
[Collection(nameof(UserFieldsTests))]
public sealed class UserFieldsTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public UserFieldsTests() => UserFields.Clear();
    public void Dispose() { UserFields.Clear(); _ws.Dispose(); _noDb.Dispose(); }

    static void Inline(Action a) => a();

    static FieldDef Def(string section, string name) =>
        FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == section && f.Name == name);

    static UserFieldSetting Touch(string op = UserFields.Minus, string other = "projectile/cbto", string? result = null) =>
        new("Touch CBTO", result, op, other);

    [Fact]
    public void Rename_KeepsTheName_ResetBringsTheDefaultBack()
    {
        int changed = 0;
        void On() => changed++;
        UserFields.Changed += On;
        try
        {
            Assert.Equal("Barrel round count", UserFields.Label("roundcount"));
            UserFields.Set("roundcount", new("  Touch CBTO "));
            Assert.Equal("Touch CBTO", UserFields.Label("roundcount"));
            Assert.Equal("Barrel tuner setting", UserFields.Label("tuner"));
            Assert.Equal(1, changed);
            UserFields.Set("roundcount", new("Touch CBTO"));   // the same again: nothing to save
            Assert.Equal(1, changed);
            UserFields.Reset("roundcount");
            Assert.Equal("Barrel round count", UserFields.Label("roundcount"));
            Assert.Null(UserFields.All);
            Assert.Equal(2, changed);
        }
        finally { UserFields.Changed -= On; }
    }

    [Fact]
    public void Set_DefaultNameOrBadFormula_IsCleaned_OtherFieldsRefused()
    {
        UserFields.Set("roundcount", new("Barrel round count"));
        Assert.Null(UserFields.All);
        UserFields.Set("tuner", new("Seating", "x", "*", "projectile/cbto"));   // unknown sign: name only
        Assert.Equal(new UserFieldSetting("Seating"), UserFields.Get("tuner"));
        UserFields.Set("tuner", new(null, null, UserFields.Plus, "gun/xe"));   // not a Cartridge length
        Assert.Null(UserFields.All);
        UserFields.Set("xe", new("Barrel"));
        Assert.Null(UserFields.All);
        Assert.False(UserFields.IsRenamable(Def("gun", "xe")));
        Assert.True(UserFields.IsRenamable(Def("gun", "tuner")));
    }

    [Fact]
    public void Session_KeepsNamesAndFormulas_ForEveryLoad()
    {
        UserFields.Set("roundcount", Touch(result: "Jump"));
        UserFields.Set("tuner", new(null, null, UserFields.Plus, "caliber/oal"));
        var file = Path.Combine(Path.GetTempPath(), "gmp-userfields-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            LastOpen.Write(file, new LastOpen([], 0, UserFields: UserFields.All));
            UserFields.Clear();
            UserFields.Load(LastOpen.Read(file).UserFields);
        }
        finally { File.Delete(file); }
        Assert.Equal(Touch(result: "Jump"), UserFields.Get("roundcount"));
        Assert.Equal(new UserFieldSetting(null, null, "+", "caliber/oal"), UserFields.Get("tuner"));
        Assert.Equal("Barrel tuner setting + Cartridge length", UserFields.ResultLabel("tuner", UserFields.Get("tuner")));
        UserFields.Load(null);
        Assert.Null(UserFields.All);
    }

    [Fact]
    public void MainWindowSession_SavesAndLoadsTheSetups()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        UserFields.Set("roundcount", Touch());
        Assert.Equal(Touch(), vm.LastOpen().UserFields!["roundcount"]);
        vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Null(UserFields.All);
        vm.LoadDrawingFlags(new LastOpen([], 0, UserFields: new Dictionary<string, UserFieldSetting> { ["tuner"] = new("Clicks") }));
        Assert.Equal("Clicks", UserFields.Label("tuner"));
    }

    [Theory]
    [InlineData("2.26", "-", 2.25, "in", "0.0100 in")]
    [InlineData("2.24", "-", 2.25, "in", "-0.0100 in")]
    [InlineData("2.25", "-", 2.25, "in", "0.0000 in")]
    [InlineData("1", "+", 2.25, "in", "3.2500 in")]
    [InlineData("57.5", "-", 56.5, "mm", "1.00 mm")]
    [InlineData("57,5", "-", 56.5, "mm", "1.00 mm")]
    [InlineData(" 0.3 ", "+", 56.5, "mm", "56.80 mm")]
    public void Value_IsFieldPlusOrMinusLength_InTheLengthsUnit(string own, string op, double length, string unit, string expected)
    {
        var u = unit == "in" ? UnitCatalog.Inch : UnitCatalog.Millimetre;
        Assert.Equal(expected, UserFields.Value(own, op, length * u.Factor, u));
    }

    [Theory]
    [InlineData("", 56.5)]
    [InlineData(null, 56.5)]
    [InlineData("Tuner 3, +2 clicks", 56.5)]
    [InlineData("57.5", 0)]
    public void Value_NotANumberOrNoLength_IsLeftOut(string? own, double lengthMm)
    {
        Assert.Null(UserFields.Value(own, UserFields.Minus, lengthMm / 1000, UnitCatalog.Millimetre));
    }

    [Fact]
    public void RoundCount_TakesDecimals_OnlyOnceItIsTheUsersOwn()
    {
        var doc = LoadDocument.CreateNew();
        var field = new FieldViewModel(doc, Def("gun", "roundcount"), () => UnitSet.Metric);
        field.Text = "2.26";
        Assert.True(field.IsInvalid);
        UserFields.Set("roundcount", Touch());
        field.Text = "2.26";
        Assert.False(field.IsInvalid, field.Problem);
        Assert.Equal("2.26", doc.Get("gun", "roundcount"));
        Assert.Contains(Strings.Get("UserField_Info"), field.Info);
    }

    async Task Computed(LoadDocument doc, Action trigger)
    {
        var done = new TaskCompletionSource();
        void On(LoadDocument d) { if (d == doc) done.TrySetResult(); }
        _ws.Computed += On;
        trigger();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _ws.Computed -= On;
    }

    static async Task Applied(DocumentViewModel vm)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void On(object? _, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(vm.Curves) && vm.Curves.Count > 0) done.TrySetResult();
        }
        vm.PropertyChanged += On;
        if (vm.Curves.Count > 0) done.TrySetResult();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        vm.PropertyChanged -= On;
    }

    static FieldViewModel Field(DocumentViewModel vm, string section, string name) =>
        vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == section && f.Def.Name == name);

    [SampleFact]
    public async Task Results_ShowTheFormulasLine_NextToRecoil_AndTheRenameCommandSetsIt()
    {
        var doc = _ws.Open(Samples.First);
        var dialogs = new FakeDialogs();
        using var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), dialogs, Inline);
        await Applied(vm);
        var before = vm.Summary.Select(r => r.Label).ToList();
        await Computed(doc, () =>
        {
            doc.SetNumber("projectile", "cbto", 56.5, "mm");
            doc.Set("gun", "roundcount", "57.5", "", "integer");
        });
        Assert.Equal(before, vm.Summary.Select(r => r.Label));   // no formula, no line

        var count = Field(vm, "gun", "roundcount");
        dialogs.RenameAnswers.Enqueue(Touch());
        count.Rename!.Execute(null);
        Assert.Equal(["roundcount"], dialogs.Renamed);
        Assert.Equal("Touch CBTO", count.Label);
        var row = vm.Summary.Single(r => r.Label == "Touch CBTO − CBTO");
        Assert.Equal("1.00 mm", row.Value);
        Assert.Equal(vm.Summary.Where(r => r != row).Max(r => r.Column), row.Column);

        dialogs.RenameAnswers.Enqueue(null);   // Cancel keeps it
        count.Rename.Execute(null);
        Assert.Equal("Touch CBTO", count.Label);

        UserFields.Set("tuner", new(null, "Tuner line", UserFields.Plus, "projectile/cbto"));
        await Computed(doc, () => doc.Set("gun", "tuner", "Tuner 3, +2 clicks"));
        Assert.DoesNotContain(vm.Summary, r => r.Label == "Tuner line");   // not a number: left out

        count.ResetNameCommand.Execute(null);
        Assert.Equal("Barrel round count", count.Label);
        Assert.Equal(before, vm.Summary.Select(r => r.Label));
    }

    [SampleFact]
    public async Task Results_AreTheSame_WithOrWithoutTheFieldsAndFormulas()
    {
        var doc = _ws.Open(Samples.First);
        using var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        var plain = LadderDriver.Compute(doc.Snapshot(), new Settings()).Main;
        UserFields.Set("roundcount", Touch());
        doc.Set("gun", "roundcount", "2.26", "", "integer");
        doc.Set("gun", "tuner", "3");
        var withFields = LadderDriver.Compute(doc.Snapshot(), new Settings()).Main;
        Assert.Equal(plain!.MaxPressure, withFields!.MaxPressure);
        Assert.Equal(plain.MuzzleVelocity, withFields.MuzzleVelocity);
    }

    [Fact]
    public void NewLoad_StartsWithEmptyValues_WhileTheNamesStay()
    {
        UserFields.Set("roundcount", Touch());
        var first = _ws.New();
        first.Set("gun", "roundcount", "2.26", "", "integer");
        first.Set("gun", "tuner", "3");
        var next = _ws.New();
        Assert.Null(next.Get("gun", "roundcount"));
        Assert.Null(next.Get("gun", "tuner"));
        Assert.Equal("Touch CBTO", UserFields.Label("roundcount"));
    }

    const string Rows = "|  L6/OAL  |  ~~work.oal~~  ||||||\r|  CBTO           |                                        ||||||\r^ Results  ^^^^^^\r";

    [SampleFact]
    public void Report_UsesTheUsersName_AndDefaultNamedRowsStillFill()
    {
        var doc = GrtLoadFile.Open(Samples.First);
        var o = LadderDriver.Compute(doc.Snapshot(), new Settings());
        doc.Set("gun", "roundcount", "2.26", "", "integer");
        UserFields.Set("roundcount", new("Touch | CBTO"));
        var page = new ReportValues(doc, o, UnitSet.Metric).Expand(Rows);
        Assert.Contains("|  Touch / CBTO  |  2.26  ||||||\r^ Results", page);
        const string own = "|  Barrel round count  |      ||||||\r";
        Assert.StartsWith("|  Barrel round count  |  2.26  ||||||\r", new ReportValues(doc, o, UnitSet.Metric).Expand(own + Rows));
        Assert.Equal("Touch | CBTO", new Grt.App.Reports.ReportItemCatalog().Find("field:gun.roundcount")!.Label);
    }
}
