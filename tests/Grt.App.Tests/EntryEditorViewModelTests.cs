// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

public sealed class EntryEditorViewModelTests
{
    static UserEntry Bullet() => UserEntry.FromRaw(DbEntry.Blank("projectile").With("mname", "Mk").With("pname", "Old")
        .With("futurefield", "keep").Fields.Select(f => f.Name == "gdia" ? (f.Name, "7.8199999999999994") : f));

    [Fact]
    public void Fields_AreTheTablesLoadInputs()
    {
        var vm = new EntryEditorViewModel("projectile", Bullet(), () => UnitSet.Metric, "t");
        var names = vm.Fields.Select(f => f.Def.Name).ToList();
        Assert.Contains("pname", names);
        Assert.Contains("Dbul", names);
        Assert.Contains("mp", names);
        Assert.DoesNotContain("ProjectileName", names);
        Assert.All(names, n => Assert.Contains(n, DbEntry.LoadFields("projectile")));
        Assert.Equal("Old", vm.Fields.Single(f => f.Def.Name == "pname").Text);
    }

    [Fact]
    public void Result_ChangesOnlyEditedColumns()
    {
        var vm = new EntryEditorViewModel("projectile", Bullet(), () => UnitSet.Metric, "t");
        vm.Fields.Single(f => f.Def.Name == "pname").Text = "New";
        var r = vm.Result();
        Assert.Equal("New", r.Get("pname"));
        Assert.Equal("7.8199999999999994", r.Fields.Single(f => f.Name == "gdia").Raw);
        Assert.Equal("keep", r.Get("futurefield"));
    }

    /// <summary>A user bullet's or powder's notes (GRT's descr) can be edited; only a change is written.</summary>
    [Theory]
    [InlineData("projectile")]
    [InlineData("propellant")]
    public void Notes_AreEditable(string table)
    {
        var e = DbEntry.Blank(table).With("mname", "Mk").With("descr", "line one\nline two");
        var vm = new EntryEditorViewModel(table, e, () => UnitSet.Metric, "t");
        Assert.True(vm.HasNotes);
        Assert.Equal("line one\nline two", vm.Notes);
        Assert.Equal("line one\nline two", vm.Result().Get("descr"));
        vm.Notes = "new note";
        Assert.Equal("new note", vm.Result().Get("descr"));
    }

    [Fact]
    public void Caliber_HasNoNotesBox()   // the Cartridge Designer edits a caliber's notes
    {
        var vm = new EntryEditorViewModel("caliber", DbEntry.Blank("caliber"), () => UnitSet.Metric, "t");
        Assert.False(vm.HasNotes);
    }

    /// <summary>The Projectile Database editor's Tail type sits above the tail's sizes, has the main
    /// screen's ★ (Assist - Projectile tail) and greys the sizes while it is flatbase.</summary>
    [Fact]
    public void TailType_HasTheStar_SitsAboveTheSizes_AndGreysThemOnFlatbase()
    {
        var d = new FakeDialogs();
        var vm = new EntryEditorViewModel("projectile", Bullet(), () => UnitSet.Metric, "t", dialogs: d);
        var names = vm.Fields.Select(f => f.Def.Name).ToList();
        int i = names.IndexOf("gTailType");
        Assert.Equal(["gpressure", "gTailType", "gtailh", "gTailDiaA", "gTailDiaB"], names.GetRange(i - 1, 5));
        FieldViewModel F(string n) => vm.Fields.Single(f => f.Def.Name == n);
        var tail = F("gTailType");

        Assert.True(tail.HasAssist);
        tail.Assist!.Execute(null);
        Assert.Single(d.Tails);

        tail.Text = "0";
        Assert.All(new[] { "gtailh", "gTailDiaA", "gTailDiaB" }, n => Assert.True(F(n).IsMuted));
        tail.Text = "2";
        Assert.All(new[] { "gtailh", "gTailDiaA", "gTailDiaB" }, n => Assert.False(F(n).IsMuted));
        tail.Text = "1";
        Assert.False(F("gtailh").IsMuted);
        Assert.False(F("gpressure").IsMuted);
    }

    static UserEntry Tailed(string type) => Bullet().With("gtailtype", type).With("gtailh", "4.5")
        .With("gtaildiaA", "6.4").With("gtaildiaB", "7.8");

    static readonly string[] TailSizes = ["gtailh", "gTailDiaA", "gTailDiaB"];

    /// <summary>Changing a boattail to flatbase blanks the three tail sizes, Save stays on, and changing
    /// back leaves them blank.</summary>
    [Fact]
    public void TailType_ChangedToFlatbase_BlanksTheTailSizes_AndCanSave()
    {
        var vm = new EntryEditorViewModel("projectile", Tailed("2"), () => UnitSet.Metric, "t");
        FieldViewModel F(string n) => vm.Fields.Single(f => f.Def.Name == n);
        Assert.All(TailSizes, n => Assert.NotEqual("", F(n).Text));

        F("gTailType").ChoiceIndex = 0;   // Flatbase

        Assert.All(TailSizes, n => Assert.Equal("", F(n).Text));
        Assert.All(TailSizes, n => Assert.False(F(n).IsInvalid));
        Assert.True(vm.CanSave);
        var r = vm.Result();
        Assert.All(new[] { "gtailh", "gtaildiaA", "gtaildiaB" }, c => Assert.Equal(0, double.Parse(r.Get(c), System.Globalization.CultureInfo.InvariantCulture)));
        F("gTailType").ChoiceIndex = 2;   // Boattail again
        Assert.All(TailSizes, n => Assert.Equal("", F(n).Text));
        Assert.True(vm.CanSave);
    }

    /// <summary>The ★ Assist - Projectile tail's Flatbase card blanks the sizes too (not "0").</summary>
    [Fact]
    public void TailAssist_Flatbase_BlanksTheTailSizes()
    {
        var vm = new EntryEditorViewModel("projectile", Tailed("2"), () => UnitSet.Metric, "t");
        FieldViewModel F(string n) => vm.Fields.Single(f => f.Def.Name == n);
        var assist = new TailViewModel(F("gTailType"), F("gtailh"), F("gTailDiaA"), F("gTailDiaB")) { CardIndex = (int)TailCard.Flatbase };
        Assert.True(assist.Apply());
        Assert.Equal(0, F("gTailType").BaseValue);
        Assert.All(TailSizes, n => Assert.Equal("", F(n).Text));
        Assert.True(vm.CanSave);
    }

    /// <summary>Opening a flatbase entry that still has tail sizes (many of Gordon's) changes nothing.</summary>
    [Fact]
    public void FlatbaseEntry_WithSizes_KeepsThemWhenOpened()
    {
        var entry = Tailed("0");
        var vm = new EntryEditorViewModel("projectile", entry, () => UnitSet.Metric, "t");
        FieldViewModel F(string n) => vm.Fields.Single(f => f.Def.Name == n);
        Assert.Equal("4.5", F("gtailh").Text);
        Assert.Equal("6.4", F("gTailDiaA").Text);
        Assert.Equal("7.8", F("gTailDiaB").Text);
        Assert.All(TailSizes, n => Assert.True(F(n).IsMuted));
        var r = vm.Result();
        Assert.Equal("4.5", r.Get("gtailh"));
        Assert.Equal("6.4", r.Get("gtaildiaA"));
        Assert.Equal("7.8", r.Get("gtaildiaB"));
    }

    /// <summary>The database window's details grey a flatbase bullet's tail sizes, not a boattail's.</summary>
    [Theory]
    [InlineData("0", true)]
    [InlineData("", true)]
    [InlineData("2", false)]
    public void DetailRows_GreyTheTailSizes_OfAFlatbase(string type, bool muted)
    {
        var vm = new EntryEditorViewModel("projectile", Tailed(type), () => UnitSet.Metric, "t");
        var rows = vm.Fields.ToDictionary(f => f.Def.Name, DetailRow.From);
        Assert.All(TailSizes, n => Assert.Equal(muted, rows[n].IsMuted));
        Assert.False(rows["gTailType"].IsMuted);
        Assert.False(rows["Dbul"].IsMuted);
        Assert.Equal("4.5 mm", rows["gtailh"].Value);
    }

    [Fact]
    public void InvalidNumber_CantSave()
    {
        var vm = new EntryEditorViewModel("projectile", Bullet(), () => UnitSet.Metric, "t");
        Assert.True(vm.CanSave);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var dia = vm.Fields.Single(f => f.Def.Name == "Dbul");
        dia.Text = "abc";
        Assert.False(vm.CanSave);
        Assert.Contains(nameof(vm.CanSave), raised);   // the Save button greys out at once
        Assert.NotNull(vm.SaveTip);
        dia.Text = "7.82";
        Assert.True(vm.CanSave);
        Assert.Null(vm.SaveTip);
    }

    /// <summary>A blank projectile got into the user database in testing: Save needs a name (the maker may stay
    /// empty), with a tip saying so.</summary>
    [Theory]
    [InlineData("projectile", "pname")]
    [InlineData("propellant", "pname")]
    [InlineData("caliber", "CaliberName")]
    public void BlankName_CantSave(string table, string nameField)
    {
        var vm = new EntryEditorViewModel(table, DbEntry.Blank(table), () => UnitSet.Metric, "t");
        Assert.False(vm.CanSave);
        Assert.Equal(Strings.Get("Editor_NeedName"), vm.SaveTip);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var name = vm.Fields.Single(f => f.Def.Name == nameField);
        name.Text = "Mine";
        Assert.True(vm.CanSave);
        Assert.Null(vm.SaveTip);
        Assert.Contains(nameof(vm.CanSave), raised);   // the Save button lights up as the name is typed
        Assert.Contains(nameof(vm.SaveTip), raised);
        name.Text = "   ";
        Assert.False(vm.CanSave);
    }
}
