// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.Input;
using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public sealed class GridRowsTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    public void Dispose() { _ws.Dispose(); _noDb.Dispose(); }

    DocumentViewModel Vm(LoadDocument doc) => new(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
    static IEnumerable<object> All(DocumentViewModel vm) => vm.LeftRows.Concat(vm.ProjectileRows).Concat(vm.PropellantRows);

    /// <summary>A grid as text: 🔍 for the search row, the label for the rest, children of a ▸ row indented.</summary>
    static string[] Labels(IReadOnlyList<object> rows) => rows.Select(r => r switch
    {
        SearchRow => "🔍",
        SectionRow s => s.Title,
        InfoRow i => i.Label,
        FieldViewModel f => (f.IsChild ? "  " : "") + f.Label,
        _ => r.ToString()!,
    }).ToArray();

    [SampleFact]
    public void Grids_HoldGrtsRows_InGrtsOrder()
    {
        var vm = Vm(_ws.Open(Samples.First));
        Assert.Equal(new[] { "🔍", "Barrel ∅ (grooves)", "Max. allowed pressure", "Effective cross-section", "Case length",
            "Case volume", "Cartridge length", "Effective case volume", "Sebert factor", "Barrel length", "Projectile path",
            "Optional Parameters / Info", "Gun weight", "Twist length", "CBTO", "Barrel round count", "Barrel tuner setting",
            "Gas leaks (pressure loss)", "Primer impulse jump" },
            Labels(vm.LeftRows));
        Assert.Equal(new[] { "🔍", "Projectile ∅", "Projectile mass", "Projectile length", "Seating depth", "Guided seating depth", "Tail type",
            "  Tail length/depth", "  Tail diameter A", "  Tail diameter B", "Initial pressure", "Bullet resistance",
            "Optional Parameters / Info", "Construction / Material", "G1 BC", "G7 BC", "BBTO", "Sectional density (gsd)" }, Labels(vm.ProjectileRows));
        Assert.Equal(new[] { "🔍", "Heat of explosion per mass (Qex)", "Isentropic exponent (k)", "Combustion coefficient (Ba)",
            "Burn progression factor (a0)", "Transition limit (z1)", "Transition limit (z2)", "Pressure exponent", "Material density (Pc)",
            "Bulk density (Pcd)(Effective)", "Powder temperature (Pt)", "  Cold temp. coefficient (tcc)", "  Hot temp. coefficient (tch)",
            "Powder mass (mc)", "Loading ladder steps", "Step size", "Optional Parameters / Info", "Primer / Type", "Brass / Type" }, Labels(vm.PropellantRows));
    }

    /// <summary>GRT's compact list: one grid with the main values, no derived rows or powder
    /// constants, the ladder folded under powder mass and one Optional section at the end.</summary>
    [SampleFact]
    public void CompactGrid_HoldsGrtsCompactRows_InGrtsOrder()
    {
        var vm = Vm(_ws.Open(Samples.First));
        vm.Compact = true;
        Assert.Equal(new[] { "🔍", "Barrel ∅ (grooves)", "Max. allowed pressure", "Effective cross-section", "Case length",
            "Case volume", "Cartridge length", "Sebert factor", "Barrel length",
            "🔍", "Projectile ∅", "Projectile mass", "Projectile length", "Seating depth", "Tail type",
            "  Tail length/depth", "  Tail diameter A", "  Tail diameter B", "Initial pressure", "Bullet resistance",
            "🔍", "Powder temperature (Pt)", "  Cold temp. coefficient (tcc)", "  Hot temp. coefficient (tch)",
            "Powder mass (mc)", "  Loading ladder steps", "  Step size",
            "Optional Parameters / Info", "Construction / Material", "G1 BC", "G7 BC", "BBTO", "Gun weight", "Twist length", "CBTO", "Barrel round count", "Barrel tuner setting",
            "Gas leaks (pressure loss)", "Primer impulse jump", "Primer / Type", "Brass / Type" }, Labels(vm.CompactRows));
    }

    [SampleFact]
    public void Ladder_FoldsUnderPowderMass_OnlyInCompact_StartingOpen()
    {
        var vm = Vm(_ws.Open(Samples.First));
        var mc = Field(vm, "propellant", "mc");
        var ladder = new[] { Field(vm, "propellant", "laddercnt"), Field(vm, "propellant", "laddermc") };
        Assert.False(mc.HasChildren);   // expert: GRT lists the ladder as plain rows

        vm.Compact = true;
        Assert.True(mc.HasChildren);
        Assert.True(mc.IsExpanded);
        Assert.All(ladder, c => Assert.True(c.IsChild && c.IsShown));
        mc.ToggleCommand.Execute(null);
        Assert.All(ladder, c => Assert.False(c.IsShown));

        vm.Compact = false;
        Assert.False(mc.HasChildren);
        Assert.All(ladder, c => Assert.True(!c.IsChild && c.IsShown));
        Assert.Equal(new[] { "Powder mass (mc)", "Loading ladder steps", "Step size", "Optional Parameters / Info" },
            Labels(vm.PropellantRows).TakeLast(6).Take(4));
    }

    [SampleFact]
    public void FieldsGrtDoesNotShow_AreHidden_ButStillInTheDocument()
    {
        var vm = Vm(_ws.Open(Samples.First));
        var shown = All(vm).OfType<FieldViewModel>().Select(f => $"{f.Def.Section}.{f.Def.Name}").ToHashSet();
        var hidden = vm.Groups.SelectMany(g => g.Fields).Select(f => $"{f.Def.Section}.{f.Def.Name}").Where(n => !shown.Contains(n));
        Assert.Equal(new[] { "caliber.CaliberName", "caliber.shotshell", "gun.GunName",
            "projectile.ProjectileName", "projectile.mname", "projectile.pname", "projectile.lotid", "projectile.gpressure",
            "propellant.mname", "propellant.pname", "propellant.lotid", "propellant.a1", "propellant.eta" }, hidden);
    }

    [SampleFact]
    public void ExpandableRows_StartClosed_AndToggleTheirChildren()
    {
        var vm = Vm(_ws.Open(Samples.First));
        var tail = vm.ProjectileRows.OfType<FieldViewModel>().Single(f => f.Def.Name == "gTailType");
        Assert.True(tail.HasChildren);
        Assert.False(tail.IsExpanded);
        Assert.All(tail.Children, c => Assert.False(c.IsShown));
        tail.ToggleCommand.Execute(null);
        Assert.True(tail.IsExpanded);
        Assert.All(tail.Children, c => Assert.True(c.IsShown));
        Assert.True(vm.PropellantRows.OfType<FieldViewModel>().Single(f => f.Def.Name == "pt").HasChildren);
        Assert.True(vm.ProjectileRows.OfType<FieldViewModel>().Single(f => f.Def.Name == "mp").IsShown);
    }

    [Fact]
    public void TailType_IsAChoice_OfGrtsThreeShapes()
    {
        var vm = Vm(_ws.New());
        var tail = Field(vm, "projectile", "gTailType");
        Assert.True(tail.IsChoice);
        Assert.False(tail.IsTextBox);
        Assert.Equal(new[] { "Flatbase", "Hollowbase", "Boattail" }, tail.Choices);
        tail.ChoiceIndex = 2;
        Assert.Equal(2, tail.BaseValue);
        Field(vm, "projectile", "gTailType").Text = "1";
        Assert.Equal(1, tail.ChoiceIndex);
        Assert.False(Field(vm, "projectile", "mp").IsChoice);
    }

    /// <summary>GRT's "Loading ladder steps" is a dropdown, "1 (disabled)" then 2, 3, …; GMP offers up to 15,
    /// the most the ladder runs (LadderDriver.MaxSteps + 1).</summary>
    [Fact]
    public void LadderSteps_IsADropdown_From1Disabled_To15()
    {
        var vm = Vm(_ws.New());
        var steps = Field(vm, "propellant", "laddercnt");
        Assert.True(steps.IsChoice);
        Assert.False(steps.IsTextBox);
        Assert.Equal(["1 (disabled)", .. Enumerable.Range(2, 14).Select(n => n.ToString())], steps.Choices);
        Assert.Equal(15, LadderDriver.MaxSteps + 1);
        Assert.Equal(0, steps.ChoiceIndex);   // a new load: 1, disabled
        steps.ChoiceIndex = 14;
        Assert.Equal(15, vm.Document.GetNumber("propellant", "laddercnt"));
        steps.ChoiceIndex = 4;
        Assert.Equal(5, vm.Document.GetNumber("propellant", "laddercnt"));
        steps.Text = "0";                      // an old file's 0 and a count above 15 show as what runs
        Assert.Equal(0, steps.ChoiceIndex);
        steps.Text = "20";
        Assert.Equal(14, steps.ChoiceIndex);
        Assert.Equal(20, vm.Document.GetNumber("propellant", "laddercnt"));   // shown, not rewritten
    }

    [Fact]
    public void TailSizes_AreGreyed_ForAFlatBase_AsInGrt()
    {
        var vm = Vm(_ws.New());
        var tail = Field(vm, "projectile", "gTailType");
        tail.ChoiceIndex = 0;
        Assert.All(tail.Children, c => Assert.True(c.IsMuted));
        tail.ChoiceIndex = 2;
        Assert.All(tail.Children, c => Assert.False(c.IsMuted));
        Assert.All(Field(vm, "propellant", "pt").Children, c => Assert.False(c.IsMuted));
    }

    InfoRow Info(DocumentViewModel vm, string label) => All(vm).OfType<InfoRow>().Single(i => i.Label == label);
    static FieldViewModel Field(DocumentViewModel vm, string section, string name) =>
        vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == section && f.Def.Name == name);

    [Fact]
    public void WorkedOutRows_CarryGrtsHelpText()
    {
        var vm = Vm(_ws.New());
        Assert.StartsWith("The eff. projectile path (xeEff)", Info(vm, "Projectile path").Info);
        Assert.StartsWith("Vb is the free space", Info(vm, "Effective case volume").Info);
        Assert.Null(Info(vm, "Sectional density (gsd)").Info);
    }

    [Fact]
    public void ProjectilePath_And_SectionalDensity_AsGrtShowsThem()
    {
        // GRT, 6.5 Creedmoor + 130 gr ELD-M: projectile path 22.5071 in, sectional density 0.2665 lb/in².
        var vm = Vm(_ws.New());
        vm.IsImperial = true;
        Field(vm, "gun", "xe").Text = "24";
        Field(vm, "caliber", "caselen").Text = "1.918";
        Field(vm, "projectile", "gdepth").Text = "0.4251";
        Field(vm, "projectile", "Dbul").Text = "0.264";
        Field(vm, "projectile", "mp").Text = "130";
        var path = Info(vm, "Projectile path");
        Assert.Equal(("22.5071", "in"), (path.Text, path.Unit));   // 4 decimals as GRT
        var sd = Info(vm, "Sectional density (gsd)");
        Assert.Equal(("0.2665", "lb/in²"), (sd.Text, sd.Unit));
        Field(vm, "gun", "xe").Text = "26";
        Assert.Equal("24.5071", path.Text);
        vm.IsImperial = false;
        Assert.Equal(("622.48", "mm"), (path.Text, path.Unit));
        Assert.Equal(("0.1873", "g/mm²"), (sd.Text, sd.Unit));   // GRT's gsd in metric
    }

    [Fact]
    public void Imperial_ShowsCrossSectionAndDensities_InGrtsUnits()
    {
        // GRT, 6.5 Creedmoor + N550 in imperial: Effective cross-section 0.0537 in², densities 103.01 / 62.43 lb/ft³;
        // spec. explosive heat stays kJ/kg.
        var vm = Vm(_ws.New());
        Field(vm, "caliber", "Aeff").Text = "34.645092";
        Field(vm, "propellant", "pc").Text = "1650";
        Field(vm, "propellant", "pcd").Text = "1000";
        Field(vm, "propellant", "Qex").Text = "3950";
        vm.IsImperial = true;
        string Shown(string s, string n) => $"{Field(vm, s, n).Text} {Field(vm, s, n).UnitLabel}";
        Assert.Equal("0.0537 in²", Shown("caliber", "Aeff"));
        Assert.Equal("103.01 lb/ft³", Shown("propellant", "pc"));
        Assert.Equal("62.43 lb/ft³", Shown("propellant", "pcd"));
        Assert.Equal("3950 kJ/kg", Shown("propellant", "Qex"));
        vm.IsImperial = false;
        Assert.Equal("34.645 mm²", Shown("caliber", "Aeff"));
        Assert.Equal("1650 kg/m³", Shown("propellant", "pc"));
    }

    [Fact]
    public void Covolume_ShowsCm3PerGram_ButKeepsGrtsStoredUnit()
    {
        // Kolbe's book: covolume ~0.92 cm³/g, GRT's powders 1.0. The value is per gram; GRT's label (and the
        // "cm3/kg" it stores) is wrong, so only the shown unit changes.
        var vm = Vm(_ws.New());
        var eta = Field(vm, "propellant", "eta");
        eta.Text = "1";
        Assert.Equal("cm³/g", eta.UnitLabel);
        vm.IsImperial = true;
        Assert.Equal("cm³/g", eta.UnitLabel);
        Assert.Equal("cm3/kg", vm.Document.UnitOf("propellant", "eta"));
    }

    [Fact]
    public void EffCaseVolume_IsTheFreeVolumeWithTheBulletSeated()
    {
        // GRT, 6.5 Creedmoor + 130 gr ELD-M boattail seated 0.4251 in, case 51.70 grain H2O: Effective case volume 0.1828 in³.
        var vm = SeatedCreedmoor();
        var eff = Info(vm, "Effective case volume");
        Assert.Equal(("46.13", "gr H₂O"), (eff.Text, eff.Unit));   // 2.995 cm³, 0.1828 in³
        vm.IsImperial = true;
        Assert.Equal(("46.13", "gr H₂O"), (eff.Text, eff.Unit));
        Field(vm, "projectile", "gTailType").Text = "0";   // flat base: the whole seated length displaces (0.1811 in³)
        Assert.Equal("45.71", eff.Text);
    }

    /// <summary>With no unit picked on its ruler, the Effective case volume shows grain H2O like the case
    /// volume, in metric, imperial and GRT's default unit sets alike.</summary>
    [Fact]
    public void EffCaseVolume_DefaultsToGrainH2O_LikeTheCaseVolume()
    {
        var vm = SeatedCreedmoor();
        var eff = Info(vm, "Effective case volume");
        var casevol = Field(vm, "caliber", "casevol");
        foreach (var units in new[] { UnitSet.Metric, UnitSet.Imperial, UnitSet.Default })
        {
            Assert.Equal(UnitCatalog.GrainH2O, GridRows.EffCaseVolumeUnit(units));
            Assert.True(units.With("Vb", UnitCatalog.GrainH2O).Is(units));
        }
        Assert.Equal(casevol.UnitLabel, eff.Unit);
        Assert.Equal("gr H₂O", eff.Unit);
    }

    [SampleFact]
    public void PathLine_TipSaysDoubleClickShowsTheFolder_OnceSaved()
    {
        var vm = Vm(_ws.New());
        Assert.Equal("(not saved)", vm.PathTip);
        var saved = Vm(_ws.Open(Samples.First));
        Assert.Equal(Samples.First + "\nDouble-click to show it in its folder", saved.PathTip);
    }

    /// <summary>GRT's read-only gdepthc row: the seating depth, less the tail for a
    /// boattail, then its share of the neck (case length less L2) in parentheses, "+" past 100 %. Past the
    /// neck the value stops at the neck's length, as GRT shows it; the percentage keeps the whole value.</summary>
    [Fact]
    public void GuidedSeatingDepth_FollowsSeatingTailAndNeck_AsGrtShowsIt()
    {
        var vm = Vm(_ws.New());
        Field(vm, "caliber", "caselen").Text = "48.77";
        Field(vm, "projectile", "gdepth").Text = "7.8";
        Field(vm, "projectile", "gTailType").Text = "0";
        var row = Info(vm, "Guided seating depth");
        Assert.Equal(("7.8 mm", ""), (row.Text, row.Unit));         // flat base, no L2: no percentage
        vm.Document.SetVar("caliberfile", "L2", "41.8");             // neck 6.97 mm
        Assert.Equal("6.97 mm (+12%)", row.Text);                    // base in the shoulder: the neck's length, as GRT
        Field(vm, "projectile", "gTailType").Text = "2";
        Field(vm, "projectile", "gtailh").Text = "3";
        Assert.Equal("4.8 mm (69%)", row.Text);
        Field(vm, "projectile", "gtailh").Text = "9";
        Assert.StartsWith("0 mm", row.Text);                         // tail longer than the seating: 0
        Field(vm, "projectile", "gtailh").Text = "3";
        Field(vm, "caliber", "caselen").Text = "50";                 // neck 8.2 mm
        Assert.Equal("4.8 mm (59%)", row.Text);
        vm.IsImperial = true;
        Assert.Equal(("0.189 in (59%)", ""), (row.Text, row.Unit));
    }

    /// <summary>GRT shows "0.382 in.  (+22%)" with a ruler; GMP showed "0.382 (+22" (the narrow value
    /// column cut off "%)") and the unit apart, without a ruler. The row's text now carries its unit and spans the
    /// value and unit columns, and its ruler cycles GRT's own gdepthc key (the report's work.gdepthc), not the seating
    /// depth's.</summary>
    [Fact]
    public void GuidedSeatingDepth_ShowsUnitAndPercentInOneText_WithItsOwnRuler()
    {
        var vm = Vm(_ws.New());
        vm.IsImperial = true;
        Field(vm, "caliber", "caselen").Text = "1.92";
        vm.Document.SetVar("caliberfile", "L2", "41.8");             // neck 0.0089 m
        Field(vm, "projectile", "gTailType").Text = "0";
        Field(vm, "projectile", "gdepth").Text = "0.382";
        var row = Info(vm, "Guided seating depth");
        Assert.Matches(@"^0\.2743 in \(\+39%\)$", row.Text);        // no longer than the neck, 4 decimals as GRT
        Assert.True(row.UnitInText);
        Assert.Equal(2, row.ValueSpan);
        Assert.True(row.HasRuler);
        row.ChangeUnit!.Execute(null);
        Assert.Matches(@"^6\.97 mm \(\+39%\)$", row.Text);
        Assert.Contains("gdepthc=mm", _ws.Units.ToCfg());
        Assert.Equal("in", Field(vm, "projectile", "gdepth").UnitLabel);   // the seating depth keeps its own
        row.ChangeUnit.Execute(null);
        Assert.StartsWith("0.2743 in", row.Text);
    }

    [Fact]
    public void GuidedSeatingDepth_FollowsTheCartridgeLength()
    {
        var vm = Vm(_ws.New());
        Field(vm, "caliber", "caselen").Text = "48.77";
        Field(vm, "projectile", "glen").Text = "35";
        Field(vm, "caliber", "oal").Text = "75";
        var gdepth = Field(vm, "projectile", "gdepth").Text;
        Assert.Equal(gdepth + " mm", Info(vm, "Guided seating depth").Text);
        Field(vm, "caliber", "oal").Text = "76";
        Assert.NotEqual(gdepth, Field(vm, "projectile", "gdepth").Text);
        Assert.Equal(Field(vm, "projectile", "gdepth").Text + " mm", Info(vm, "Guided seating depth").Text);
    }

    [Fact]
    public void GuidedSeatingDepth_Info_AsksForPreciseProjectileSizes()
    {
        var info = Info(Vm(_ws.New()), "Guided seating depth").Info;
        Assert.StartsWith("The guided seating depth is the contact length", info);
        Assert.Contains("Requires precision projectile length and tail dimensions", info);
    }

    DocumentViewModel SeatedCreedmoor()
    {
        var vm = Vm(_ws.New());
        Field(vm, "caliber", "casevol").Text = "51.7";   // grain H2O, GRT's default (3.356847554827505 cm³)
        Field(vm, "projectile", "Dbul").Text = "6.7056";
        Field(vm, "projectile", "gdepth").Text = "10.79754";
        Field(vm, "projectile", "gtailh").Text = "3.84";
        Field(vm, "projectile", "gTailDiaA").Text = "6.71";
        Field(vm, "projectile", "gTailDiaB").Text = "5.26";
        Field(vm, "projectile", "gTailType").Text = "2";
        return vm;
    }

    [Fact]
    public void EffCaseVolume_HasItsOwnRuler_RememberedAsVb()
    {
        var vm = SeatedCreedmoor();
        var eff = Info(vm, "Effective case volume");
        Assert.True(eff.HasRuler);
        vm.IsImperial = true;
        Assert.Equal(("46.13", "gr H₂O"), (eff.Text, eff.Unit));   // like the case volume
        eff.ChangeUnit!.Execute(null);
        Assert.Equal("g H₂O", eff.Unit);
        eff.ChangeUnit.Execute(null);
        Assert.Equal(("2995", "mm³"), (eff.Text, eff.Unit));
        Assert.Contains("Vb=mm3", _ws.Units.ToCfg());
        Assert.Equal("cm3", vm.Document.UnitOf("caliber", "casevol"));   // the file keeps GRT's unit
        Assert.NotEqual("mm³", Field(vm, "caliber", "casevol").UnitLabel);   // the case volume keeps its own
    }

    [Fact]
    public void CaseVolume_ShowsGramsH2O()
    {
        var vm = Vm(_ws.New());
        var casevol = Field(vm, "caliber", "casevol");
        casevol.Text = "51.7";   // grain H2O
        while (casevol.UnitLabel != "g H₂O") casevol.ChangeUnit!.Execute(null);
        Assert.Equal("3.3501", casevol.Text);   // 4 decimals, as typed values keep them
    }

    [SampleFact]
    public void PropellantSearchRow_PutsTheLotInParentheses()
    {
        var vm = Vm(_ws.Open(Samples.First));
        var search = Assert.IsType<SearchRow>(vm.PropellantRows[0]);
        Field(vm, "propellant", "mname").Text = "Vihtavuori";
        Field(vm, "propellant", "pname").Text = "N550";
        Field(vm, "propellant", "lotid").Text = "2021-09-27";
        Assert.Equal("Vihtavuori N550 (2021-09-27)", search.Text);
        Field(vm, "propellant", "lotid").Text = "";
        Assert.Equal("Vihtavuori N550", search.Text);
    }

    [SampleFact]
    public void Columns_HoldGrtsGroups()
    {
        var vm = Vm(_ws.Open(Samples.First));
        string[] Sections(IReadOnlyList<object> rows) => rows.OfType<FieldViewModel>().Select(f => f.Def.Section).Distinct().ToArray();
        Assert.Equal(new[] { "caliber", "gun" }, Sections(vm.LeftRows.Where(r => r is not FieldViewModel { Def.Name: "cbto" }).ToList()));
        // GRT's projectile list shows the caliber's ps as its Initial pressure row
        Assert.Equal(new[] { "projectile" }, Sections(vm.ProjectileRows.Where(r => r is not FieldViewModel { Def.Name: "ps" }).ToList()));
        Assert.Contains(vm.ProjectileRows, r => r is FieldViewModel { Def: { Section: "caliber", Name: "ps" } });
        Assert.Equal(new[] { "propellant" }, Sections(vm.PropellantRows));
    }

    [SampleFact]
    public void SearchRows_OnlyForDatabaseGroups_First()
    {
        var vm = Vm(_ws.Open(Samples.First));
        Assert.Equal("caliber", Assert.IsType<SearchRow>(vm.LeftRows[0]).Group.Def.Section);
        Assert.Equal("projectile", Assert.IsType<SearchRow>(vm.ProjectileRows[0]).Group.Def.Section);
        Assert.Equal("propellant", Assert.IsType<SearchRow>(vm.PropellantRows[0]).Group.Def.Section);
        Assert.Equal(3, All(vm).OfType<SearchRow>().Count());
    }

    [SampleFact]
    public void SearchRow_NamesTheEntry_AndFollowsEdits()
    {
        var doc = _ws.Open(Samples.First);
        var vm = Vm(doc);
        var search = Assert.IsType<SearchRow>(vm.ProjectileRows[0]);
        Assert.Equal(doc.Get("projectile", "ProjectileName")!.Trim(), search.Text);
        Field(vm, "projectile", "ProjectileName").Text = "Berger 140";
        Assert.Equal("Berger 140", search.Text);
    }

    [Fact]
    public void SearchRow_Empty_OffersTheDatabase()
    {
        var vm = Vm(_ws.New());
        Assert.Equal(Strings.Get("ChooseFromDb"), Assert.IsType<SearchRow>(vm.LeftRows[0]).Text);
    }

    [SampleFact]
    public void Tones_MaxPressureDanger_SebertGood()
    {
        var vm = Vm(_ws.Open(Samples.First));
        var f = vm.Groups[0].Fields;
        Assert.True(f.Single(x => x.Def.Name == "pMaxZul").IsDanger);
        Assert.True(f.Single(x => x.Def.Name == "sebert").IsGood);
        Assert.False(f.Single(x => x.Def.Name == "oal").IsDanger);
    }

    // GRT colours the powder temperature row green, like Sebert.
    [Fact]
    public void Tones_PowderTemperatureGood()
    {
        var pt = Groups().SelectMany(g => g.Fields).Single(x => x.Def.Name == "pt");
        Assert.True(pt.IsGood);
    }

    static IReadOnlyList<FieldGroupViewModel> Groups()
    {
        var doc = LoadDocument.CreateEmpty();
        return FieldCatalog.Groups
            .Select(g => new FieldGroupViewModel(g, g.Fields.Select(f => new FieldViewModel(doc, f, () => UnitSet.Metric)).ToList()))
            .ToList();
    }

    static string Key(object row) => row switch
    {
        SearchRow s => "search:" + s.Group.Def.Section,
        FieldViewModel f => f.Def.Name,
        InfoRow i => i.Label,
        SectionRow => "section",
        _ => row.GetType().Name,
    };

    [Fact]
    public void GunLeft_IsGrtsGunEditorLeftGrid()
    {
        Assert.Equal(
            ["search:caliber", "Dz", "pMaxZul", "Aeff", "caselen", "casevol", "oal", Strings.Get("Grid_EffCaseVolume"),
             "sebert", "xe", Strings.Get("Grid_ProjectilePath")],
            GridRows.GunLeft(Groups()).Select(Key));
    }

    [Fact]
    public void GunRight_IsOptionalGunWeightTwist() =>
        Assert.Equal(["section", "mgun", "twistlen", "Gas leaks (pressure loss)"], GridRows.GunRight(Groups()).Select(Key));

    [Fact]
    public void Left_IsGunRowsThenBulletJump()
    {
        var g = Groups();
        Assert.Equal([.. GridRows.GunLeft(g).Select(Key), "section", "mgun", "twistlen", "cbto", "roundcount", "tuner", "Gas leaks (pressure loss)", "gjump"],
            GridRows.Left(g).Select(Key));
    }

    [Fact]
    public void Cbto_FollowsTheTwist_BbtoIsTheProjectilesOptional()   // CBTO with the caliber, BBTO with the bullet
    {
        var g = Groups();
        var projectile = GridRows.Projectile(g).Select(Key).ToList();
        Assert.DoesNotContain("cbto", projectile);
        Assert.Equal(["g7bc", "bbto"], projectile.Skip(projectile.IndexOf("g7bc")).Take(2));
        Assert.DoesNotContain("bbto", GridRows.Left(g).Select(Key));
        var compact = GridRows.Compact(g).Select(Key).ToList();
        Assert.Equal(["g7bc", "bbto"], compact.Skip(compact.IndexOf("g7bc")).Take(2));
        Assert.Equal(["twistlen", "cbto"], compact.Skip(compact.IndexOf("twistlen")).Take(2));
    }

    [Fact]
    public void SearchRow_CarriesItsActions_OnlyCaliberGetsTheGun()
    {
        var g = Groups();
        var pick = new RelayCommand(() => { });
        var add = new RelayCommand(() => { });
        var gun = new RelayCommand(() => { });
        var actions = new SearchActions(pick, add, gun, "why");

        var cal = (SearchRow)GridRows.Left(g, actions)[0];
        var proj = (SearchRow)GridRows.Projectile(g, actions)[0];
        var prop = (SearchRow)GridRows.Propellant(g, actions)[0];

        Assert.Same(pick, cal.Pick);
        Assert.Same(add, cal.AddToDb);
        Assert.Same(gun, cal.Gun);
        Assert.Equal("why", cal.Reason);
        Assert.True(cal.HasAddToDb);
        Assert.True(cal.HasGun);
        Assert.False(proj.HasGun);
        Assert.False(prop.HasGun);
        Assert.Same(add, proj.AddToDb);
        Assert.False(new SearchRow(g.Single(x => x.Def.Section == "caliber")).HasAddToDb);
    }

    // ---- Gas leakage row ----

    static string LeakXml(int type, string pos, string width, string height = "0", string name = "A") =>
        $"""<leakage><var name="type" value="{type}" /><var name="name" value="{name}" /><var name="position" value="{pos}" unit="mm" /><var name="width" value="{width}" unit="mm" /><var name="height" value="{height}" unit="mm" /></leakage>""";

    static (LoadDocument Doc, InfoRow Row) LeakRow(UnitSet units, params string[] leaks)
    {
        var doc = new LoadDocument(System.Xml.Linq.XDocument.Load(
            Path.Combine(Samples.Root, "validation", "loads", "000 6.5 CM 144 H4350.grtload")));
        if (leaks.Length > 0)
            doc.SetElement("gun", System.Xml.Linq.XElement.Parse("<leakagegroup>" + string.Concat(leaks) + "</leakagegroup>"));
        var groups = FieldCatalog.Groups
            .Select(g => new FieldGroupViewModel(g, g.Fields.Select(f => new FieldViewModel(doc, f, () => units)).ToList()))
            .ToList();
        return (doc, GridRows.GunRight(groups).OfType<InfoRow>().Single(r => r.Label == "Gas leaks (pressure loss)"));
    }

    /// <summary>The row (Windows PC, load 031): "Gas leaks (pressure loss)" | "2 Leakages", every leak in the group
    /// counted, errored ones too (their errors show in the editor).</summary>
    [SampleFact]
    public void Row_CountsTheLeaks_AsGrt() =>
        Assert.Equal("2 leaks", LeakRow(UnitSet.Metric, LeakXml(0, "50.514", "0.15"), LeakXml(1, "30", "2", name: "B")).Row.Text);

    /// <summary>One leak reads "1 leak", not "1 leaks".</summary>
    [SampleFact]
    public void Row_OneLeak_IsSingular() =>
        Assert.Equal("1 leak", LeakRow(UnitSet.Metric, LeakXml(0, "50.514", "0.15")).Row.Text);

    /// <summary>No leaks reads GRT's "Edit…" (a screenshot of GRT), not "0 Leakages".</summary>
    [SampleFact]
    public void Row_None() => Assert.Equal("Edit…", LeakRow(UnitSet.Metric).Row.Text);

    [SampleFact]
    public void Row_EmptyGroup_None()
    {
        var (doc, row) = LeakRow(UnitSet.Metric);
        doc.SetElement("gun", new System.Xml.Linq.XElement("leakagegroup"));
        Assert.Equal("Edit…", row.Text);
    }

    [SampleFact]
    public void Row_FollowsUndo()
    {
        var (doc, row) = LeakRow(UnitSet.Metric);
        doc.SetElement("gun", System.Xml.Linq.XElement.Parse("<leakagegroup>" + LeakXml(0, "50.514", "0.15") + "</leakagegroup>"));
        Assert.Equal("1 leak", row.Text);
        doc.Undo();
        Assert.Equal("Edit…", row.Text);
    }

    [Fact]
    public void LeakageRow_CarriesTheEditButton_WhenGiven()   // GRT's pencil Edit.., no ★
    {
        var cmd = new RelayCommand(() => { });
        static InfoRow Row(IEnumerable<object> rows) => rows.OfType<InfoRow>().Single(r => r.Label == "Gas leaks (pressure loss)");
        Assert.False(Row(GridRows.GunRight(Groups())).HasEdit);
        Assert.Same(cmd, Row(GridRows.GunRight(Groups(), cmd)).Edit);
        Assert.True(Row(GridRows.GunRight(Groups(), cmd)).HasEdit);
        Assert.False(Row(GridRows.GunRight(Groups(), cmd)).HasAssist);
        Assert.True(Row(GridRows.GunRight(Groups(), cmd)).IsEditable);
        Assert.Same(cmd, Row(GridRows.Left(Groups(), null, cmd)).Edit);
        Assert.False(Row(GridRows.Left(Groups())).HasEdit);
        Assert.All(GridRows.GunLeft(Groups()).OfType<InfoRow>(), r => Assert.False(r.HasAssist || r.HasEdit));
    }
}
