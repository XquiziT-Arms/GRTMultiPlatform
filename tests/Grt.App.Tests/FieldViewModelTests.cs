// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

public class FieldViewModelTests
{
    static FieldDef Def(string section, string name) =>
        FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == section && f.Name == name);

    static (LoadDocument Doc, FieldViewModel Vm) Field(string section, string name, UnitSet? units = null)
    {
        var doc = GrtLoadFile.Open(Samples.First);
        var u = units ?? UnitSet.Metric;
        return (doc, new FieldViewModel(doc, Def(section, name), () => u));
    }

    /// <summary>GRT's hover help for the input (its en.mo kInfo_* text), shown on the document's info line.</summary>
    [SampleTheory]
    [InlineData("caliber", "ps", "The initial gas pressure (ps) is what it takes to get the bullet moving.")]
    [InlineData("caliber", "Aeff", "The effective cross section is the bullet area")]
    [InlineData("propellant", "a1", "The burn progression factors (a0/a1)")]
    [InlineData("projectile", "gTailDiaB", "For a bullet with a shaped tail")]
    [InlineData("gun", "xe", "The barrel length (xe)")]
    public void Info_IsTheHelpText(string section, string name, string start) =>
        Assert.StartsWith(start, Field(section, name).Vm.Info);

    /// <summary>For a shotshell GRT words five inputs for shot and wads.</summary>
    [SampleFact]
    public void Info_FollowsTheShotshellFlag()
    {
        var (doc, glen) = Field("projectile", "glen");
        Assert.StartsWith("The projectile length is", glen.Info);
        new FieldViewModel(doc, Def("caliber", "shotshell"), () => UnitSet.Metric).IsChecked = true;
        Assert.StartsWith("The bullet length runs from the bullet tip to its bottom (slugs)", glen.Info);
        Assert.StartsWith("The case volume is the space inside the empty case without projectile, shot or wads",
            new FieldViewModel(doc, Def("caliber", "casevol"), () => UnitSet.Metric).Info);
        Assert.StartsWith("The barrel length (xe)", new FieldViewModel(doc, Def("gun", "xe"), () => UnitSet.Metric).Info);
    }

    [SampleFact]
    public void Info_IsNull_WhereGrtHasNone() => Assert.Null(Field("propellant", "eta").Vm.Info);

    [SampleFact]
    public void Length_ShowsMillimetres_InMetric()
    {
        var (doc, vm) = Field("caliber", "oal");
        Assert.Equal("mm", vm.UnitLabel);
        Assert.Equal(doc.GetNumber("caliber", "oal"), double.Parse(vm.Text, System.Globalization.CultureInfo.InvariantCulture), 0.005);
    }

    [SampleFact]
    public void Length_ShowsInches_InImperial_AndWritesMillimetres()
    {
        var (doc, vm) = Field("caliber", "oal", UnitSet.Imperial);
        Assert.Equal("in", vm.UnitLabel);
        vm.Text = "2.25";
        Assert.False(vm.IsInvalid);
        Assert.Equal(57.15, doc.GetNumber("caliber", "oal"), 1e-9);
        Assert.Equal("mm", doc.UnitOf("caliber", "oal"));
    }

    /// <summary>1e308 in is finite, but 1e308 × 25.4 mm is not; the file must not get value="Infinity".</summary>
    [SampleFact]
    public void Length_ThatOverflowsInMillimetres_IsRefused()
    {
        var (doc, vm) = Field("caliber", "oal", UnitSet.Imperial);
        var before = doc.Get("caliber", "oal");
        vm.Text = "1e308";
        Assert.True(vm.IsInvalid);
        Assert.Equal(Strings.Format("Field_TooLarge", "in"), vm.Problem);   // the unit is named
        Assert.Equal(before, doc.Get("caliber", "oal"));
    }

    /// <summary>The Sebert factor takes 0 to 1, as its help says; a value outside is refused and
    /// outlined, and the load keeps its last good value.</summary>
    [SampleTheory]
    [InlineData("1.2")]
    [InlineData("-0.1")]
    [InlineData("5")]
    public void Sebert_OutsideZeroToOne_IsRefused(string text)
    {
        var (doc, vm) = Field("caliber", "sebert");
        var before = doc.Get("caliber", "sebert");
        vm.Text = text;
        Assert.True(vm.IsInvalid);
        Assert.Equal(Strings.Format("Field_OutOfRange", "0", "1"), vm.Problem);
        Assert.Equal(before, doc.Get("caliber", "sebert"));
    }

    [SampleTheory]
    [InlineData("0", 0)]
    [InlineData("1", 1)]
    [InlineData("0.62", 0.62)]
    public void Sebert_FromZeroToOne_IsWritten(string text, double value)
    {
        var (doc, vm) = Field("caliber", "sebert");
        vm.Text = text;
        Assert.False(vm.IsInvalid);
        Assert.Equal(value, doc.GetNumber("caliber", "sebert"), 1e-12);
    }

    /// <summary>GRT's own input limits on typed values (in the file unit): barrel at most 2 m, twist 0 or more, Ba
    /// 0.1–15, k 1.0001–1.5, powder temperature −20–60 °C. A value outside is refused; the load keeps its last good one.</summary>
    [SampleTheory]
    [InlineData("gun", "xe", "2001", false)]
    [InlineData("gun", "xe", "2000", true)]
    [InlineData("gun", "twistlen", "-1", false)]
    [InlineData("gun", "twistlen", "0", true)]
    [InlineData("propellant", "Ba", "0.09", false)]
    [InlineData("propellant", "Ba", "15.1", false)]
    [InlineData("propellant", "Ba", "0.5", true)]
    [InlineData("propellant", "k", "1", false)]
    [InlineData("propellant", "k", "1.6", false)]
    [InlineData("propellant", "k", "1.23", true)]
    [InlineData("propellant", "pt", "-21", false)]
    [InlineData("propellant", "pt", "61", false)]
    [InlineData("propellant", "pt", "-20", true)]
    public void GrtInputLimits_RefuseTypedValuesOutside(string section, string name, string text, bool ok)
    {
        var (doc, vm) = Field(section, name);
        var before = doc.Get(section, name);
        vm.Text = text;
        Assert.Equal(!ok, vm.IsInvalid);
        if (ok) Assert.Equal(double.Parse(text, System.Globalization.CultureInfo.InvariantCulture), doc.GetNumber(section, name), 1e-9);
        else Assert.Equal(before, doc.Get(section, name));
    }

    /// <summary>GRT's solver reads every input but mp in its fixed unit whatever the attribute says (a foreign
    /// file's casevol unit="grain H2O" is cm³ to it), so the box shows that number, and the results match it.</summary>
    [Fact]
    public void ForeignUnitAttribute_ShowsTheNumberTheSolverReads()
    {
        var doc = new LoadDocument(XDocument.Parse(
            "<GordonsReloadingTool><InnerBallistikInput><caliber>" +
            "<input name=\"casevol\" value=\"56\" unit=\"grain H2O\" type=\"decimal\" descr=\"\" /></caliber><propellant>" +
            "<input name=\"mc\" value=\"40\" unit=\"grain\" type=\"decimal\" descr=\"\" /></propellant><projectile>" +
            "<input name=\"mp\" value=\"168\" unit=\"grain\" type=\"decimal\" descr=\"\" /></projectile>" +
            "</InnerBallistikInput></GordonsReloadingTool>"));
        var (w, p) = doc.ToEngineInputs();
        var units = UnitSet.Metric.With("casevol", UnitCatalog.CubicCentimetre);
        FieldViewModel F(string s, string n) => new(doc, Def(s, n), () => units);
        var casevol = F("caliber", "casevol");
        Assert.Equal("56", casevol.Text);
        Assert.Equal(w.casevol, casevol.BaseValue!.Value, 12);
        var mc = F("propellant", "mc");
        Assert.Equal("40", mc.Text);
        Assert.Equal(p.mc, mc.BaseValue!.Value, 12);
        Assert.Equal(w.mp, F("projectile", "mp").BaseValue!.Value, 12);   // mp's attribute counts, as in GRT

        casevol.Text = "57";   // an edit stays in the unit the solver reads
        Assert.Equal(57.0 / 1e6, doc.ToEngineInputs().W.casevol, 12);
    }

    /// <summary>Every GRT-written sample's attributes are GRT's fixed units, so each box shows what it did
    /// before the attribute stopped counting.</summary>
    [SampleFact]
    public void GrtWrittenSamples_ShowTheSameNumbers_AsWhenTheAttributeCounted()
    {
        var fields = FieldCatalog.Groups.SelectMany(g => g.Fields).Where(f => f.Kind is FieldKind.Number or FieldKind.Integer).ToList();
        int checkedInputs = 0;
        foreach (var file in Directory.GetFiles(Path.Combine(Samples.Root, "validation", "loads"), "*.grtload"))
        {
            var doc = GrtLoadFile.Open(file);
            foreach (var f in fields.Where(f => doc.Get(f.Section, f.Name) != null))
            {
                var stored = doc.GetNumber(f.Section, f.Name);
                var old = FileUnits.Of(doc.UnitOf(f.Section, f.Name), f.FileUnit) is { } u ? u.ToBase(stored) : stored;
                Assert.Equal(old, new FieldViewModel(doc, f, () => UnitSet.Metric).BaseValue);
                checkedInputs++;
            }
        }
        Assert.True(checkedInputs > 1000);
    }

    [Fact]
    public void Mass_StoredInGrain_ShowsGrams()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("projectile", "mp", 180, "grain");
        var vm = new FieldViewModel(doc, Def("projectile", "mp"), () => UnitSet.Metric);
        Assert.Equal("11.664", vm.Text);
    }

    [Fact]
    public void PowderTemp_ShowsCelsius_InMetric()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("propellant", "pt", 21.11111111111111, "Cel");
        var vm = new FieldViewModel(doc, Def("propellant", "pt"), () => UnitSet.Metric);
        Assert.Equal("°C", vm.UnitLabel);
        Assert.Equal("21.1", vm.Text);
    }

    [SampleFact]
    public void Field_ShowsItsOwnKeysUnit_OthersTheSystem()
    {
        var doc = GrtLoadFile.Open(Samples.First);
        var units = UnitSet.Metric.With("oal", UnitCatalog.Inch);
        var oal = new FieldViewModel(doc, Def("caliber", "oal"), () => units);
        var caselen = new FieldViewModel(doc, Def("caliber", "caselen"), () => units);
        Assert.Equal("in", oal.UnitLabel);
        Assert.Same(UnitCatalog.Inch, oal.DisplayUnit);
        Assert.Equal("mm", caselen.UnitLabel);
    }

    [Fact]
    public void PowderTemp_ShowsFahrenheit_InImperial_AndWritesCelsius()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("propellant", "pt", 21.11111111111111, "Cel");
        var vm = new FieldViewModel(doc, Def("propellant", "pt"), () => UnitSet.Imperial);
        Assert.Equal("°F", vm.UnitLabel);
        Assert.Equal("70", vm.Text);
        vm.Text = "32";
        Assert.False(vm.IsInvalid);
        Assert.Equal(0, doc.GetNumber("propellant", "pt"), 1e-9);
        Assert.Equal("Cel", doc.UnitOf("propellant", "pt"));
    }

    [Fact]
    public void GunWeight_ShowsKilograms_InMetric()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("gun", "mgun", 4.5, "kg");
        var vm = new FieldViewModel(doc, Def("gun", "mgun"), () => UnitSet.Metric);
        Assert.Equal("kg", vm.UnitLabel);
        Assert.Equal("4.5", vm.Text);
    }

    [Fact]
    public void GunWeight_ShowsPounds_InImperial_AndWritesKilograms()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("gun", "mgun", 4.5, "kg");
        var vm = new FieldViewModel(doc, Def("gun", "mgun"), () => UnitSet.Imperial);
        Assert.Equal("lb", vm.UnitLabel);
        Assert.Equal("9.92", vm.Text);
        vm.Text = "10";
        Assert.False(vm.IsInvalid);
        Assert.Equal(4.5359237, doc.GetNumber("gun", "mgun"), 1e-9);
        Assert.Equal("kg", doc.UnitOf("gun", "mgun"));
    }

    [Theory]
    [InlineData("caliber", "oal", 84.12345, "mm", "84.12")]
    [InlineData("caliber", "casevol", 3.408791037300658, "cm3", "52.5")]   // grain H2O, GRT's default
    [InlineData("caliber", "pMaxZul", 4049.94, "bar", "4050")]
    [InlineData("caliber", "ps", 250.0038995, "bar", "250")]
    [InlineData("gun", "mgun", 9.97903214, "kg", "10")]
    [InlineData("caliber", "Aeff", 39.870888, "mm2", "39.871")]
    [InlineData("propellant", "Ba", 0.123456789, "", "0.12346")]   // k, Ba, a0 at most 5 decimals
    [InlineData("propellant", "z1", 0.123456789, "", "0.12346")]   // z1, z2 too
    [InlineData("propellant", "a1", 0.123456789, "", "0.123456789")]
    public void Numbers_ShowRoundedForTheirUnit(string section, string name, double value, string unit, string shown)
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber(section, name, value, unit);
        Assert.Equal(shown, new FieldViewModel(doc, Def(section, name), () => UnitSet.Metric).Text);
    }

    [Fact]
    public void Imperial_ShowsInchesToFourPlaces_AndPsiWhole()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("caliber", "oal", 84.28991, "mm");
        doc.SetNumber("caliber", "pMaxZul", 4400.027262, "bar");
        Assert.Equal("3.3185", new FieldViewModel(doc, Def("caliber", "oal"), () => UnitSet.Imperial).Text);
        Assert.Equal("63817", new FieldViewModel(doc, Def("caliber", "pMaxZul"), () => UnitSet.Imperial).Text);
    }

    [Fact]
    public void TypingBackTheRoundedValue_KeepsFullPrecision()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("caliber", "casevol", 4.532068846, "cm3");
        var vm = new FieldViewModel(doc, Def("caliber", "casevol"), () => UnitSet.Metric.With("casevol", UnitCatalog.CubicCentimetre));
        vm.Text = "4.532";
        Assert.Equal(4.532068846, doc.GetNumber("caliber", "casevol"), 1e-12);
    }

    [SampleFact]
    public void Commit_AcceptsCommaDecimal()
    {
        var (doc, vm) = Field("caliber", "oal");
        vm.Text = "57,15";
        Assert.False(vm.IsInvalid);
        Assert.Equal(57.15, doc.GetNumber("caliber", "oal"), 1e-12);
    }

    [SampleFact]
    public void Commit_Garbage_IsInvalid_AndLeavesTheDocumentAlone()
    {
        var (doc, vm) = Field("caliber", "oal");
        var before = doc.Get("caliber", "oal");
        vm.Text = "abc";
        Assert.True(vm.IsInvalid);
        Assert.Equal(before, doc.Get("caliber", "oal"));
        Assert.False(doc.Changed);
    }

    [SampleFact]
    public void Integer_RejectsFractions()
    {
        var (doc, vm) = Field("propellant", "laddercnt");
        vm.Text = "2.5";
        Assert.True(vm.IsInvalid);
        vm.Text = "3";
        Assert.False(vm.IsInvalid);
        Assert.Equal(3, doc.GetNumber("propellant", "laddercnt"));
    }

    [SampleFact]
    public void UnchangedText_DoesNotMarkTheDocumentChanged()
    {
        var (doc, vm) = Field("caliber", "oal");
        vm.Text = vm.Text;
        Assert.False(doc.Changed);
    }

    /// <summary>ShownValue (the results heading) is the stored value even while the box holds refused text.</summary>
    [SampleFact]
    public void ShownValue_IsTheStoredValue_WhileTheBoxIsRefused()
    {
        var (_, vm) = Field("caliber", "oal");
        var shown = vm.Text;
        Assert.Equal(shown, vm.ShownValue);
        vm.Text = "45,5,0";
        Assert.True(vm.IsInvalid);
        Assert.Equal("45,5,0", vm.Text);
        Assert.Equal(shown, vm.ShownValue);
        vm.Text = shown;
        Assert.Equal(shown, vm.ShownValue);
    }

    /// <summary>A unit switch refreshes the box: text it refused stays, outlined, so the user does not think it went
    /// in; a new value for the field replaces it.</summary>
    [SampleFact]
    public void Refresh_KeepsRefusedText_UntilTheValueChanges()
    {
        var units = UnitSet.Metric;
        var doc = GrtLoadFile.Open(Samples.First);
        var vm = new FieldViewModel(doc, Def("caliber", "oal"), () => units);
        vm.Text = "45,5,0";
        var problem = vm.Problem;
        units = UnitSet.Imperial;
        vm.Refresh(keepRefused: true);   // the unit switch
        Assert.True(vm.IsInvalid);
        Assert.Equal("45,5,0", vm.Text);
        Assert.Equal(problem, vm.Problem);
        Assert.Equal("in", vm.UnitLabel);

        doc.SetNumber("caliber", "oal", 70, "mm");   // e.g. a DB fill
        vm.Refresh(keepRefused: true);
        Assert.False(vm.IsInvalid);
        Assert.Equal(70 / 25.4, double.Parse(vm.Text, System.Globalization.CultureInfo.InvariantCulture), 1e-3);
    }

    [SampleFact]
    public void Refresh_AfterAGoodValue_ForgetsTheRefusedText()
    {
        var (_, vm) = Field("caliber", "oal");
        vm.Text = "abc";
        vm.Text = "70";
        vm.Refresh(keepRefused: true);
        Assert.False(vm.IsInvalid);
        Assert.Equal("70", vm.Text);
    }

    [Fact]
    public void BadValueInFile_IsFlaggedOnOpen()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.Set("caliber", "oal", "12x", "mm", "decimal");
        var vm = new FieldViewModel(doc, Def("caliber", "oal"), () => UnitSet.Metric);
        Assert.True(vm.IsInvalid);
        Assert.Equal("12x", vm.Text);
    }

    [SampleFact]
    public void Text_RoundTripsUrlEncodedCharacters()
    {
        var (doc, vm) = Field("gun", "GunName");
        vm.Text = "My Rifle/1 26\"";
        Assert.Equal("My Rifle/1 26\"", doc.Get("gun", "GunName"));
    }

    [SampleFact]
    public void Flag_WritesTrueFalse()
    {
        var (doc, vm) = Field("caliber", "shotshell");
        vm.IsChecked = true;
        Assert.Equal("true", doc.Get("caliber", "shotshell"));
    }

    [SampleFact]
    public void LockedDocument_IsInvalid_WithReason()
    {
        var (doc, vm) = Field("caliber", "oal");
        doc.Locked = true;
        vm.Text = "60";
        Assert.True(vm.IsInvalid);
        Assert.NotNull(vm.Problem);
    }

    [Fact]
    public void EveryLabelAndGroupTitle_HasAString()
    {
        foreach (var g in FieldCatalog.Groups)
        {
            Strings.Get(g.TitleKey);
            foreach (var f in g.Fields) Strings.Get(f.LabelKey);
        }
    }

    /// <summary>GRT's order: within each section the catalog follows the order GRT writes the inputs
    /// (taken from a GRT-saved sample). If this fails, reorder the catalog, not the test.</summary>
    [SampleFact]
    public void CatalogOrder_FollowsGrtsFileOrder()
    {
        var root = XDocument.Load(Samples.First).Root!.Element("InnerBallistikInput")!;
        foreach (var g in FieldCatalog.Groups)
        {
            var fileOrder = root.Element(g.Section)!.Elements("input").Select(i => (string)i.Attribute("name")!).ToList();
            var ours = g.Fields.Select(f => f.Name).Where(n => fileOrder.Contains(n)).ToList();
            Assert.Equal(fileOrder.Where(ours.Contains).ToList(), ours);
        }
    }

    /// <summary>Names have no unit, so their box also takes the unit column ("6.5 Creedmoor Sig Fury Converted LRP" was cut off).</summary>
    [SampleFact]
    public void TextField_SpansTheUnitColumn_NumbersDoNot()
    {
        Assert.Equal(2, Field("caliber", "CaliberName").Vm.InputSpan);
        Assert.Equal(1, Field("caliber", "oal").Vm.InputSpan);
    }

    /// <summary>The main window's fields show a missing number as 0, as the engine reads it; only the gun editor shows it blank.</summary>
    [Fact]
    public void MissingNumber_ShowsZero_UnlessBlankWhenMissing()
    {
        var doc = LoadDocument.CreateEmpty();
        Assert.Equal("0", new FieldViewModel(doc, Def("caliber", "oal"), () => UnitSet.Metric).Text);
        Assert.Equal("", new FieldViewModel(doc, Def("caliber", "oal"), () => UnitSet.Metric, blankWhenMissing: true).Text);
    }

    [SampleFact]
    public void SetBase_WritesFullPrecision_InTheStoredUnit()
    {
        var (_, vm) = Field("propellant", "mc", UnitSet.Metric);     // shown in g, 3 decimals
        double kg = 58.68 * Grt.Engine.Units.Grain;                  // 3.80240... g
        vm.SetBase(kg);
        Assert.Equal(kg, vm.BaseValue!.Value, 15);
        Assert.Equal(vm.ShowBase(kg), vm.Text);
        Assert.False(vm.IsInvalid);
    }

    [Fact]
    public void Refresh_ShowsAStoredNonNumberAsInvalid()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.Set("caliber", "oal", "abc", "mm", "decimal");
        var vm = new FieldViewModel(doc, Def("caliber", "oal"), () => UnitSet.Metric);
        Assert.True(vm.IsInvalid);
        vm.Text = "70";
        Assert.False(vm.IsInvalid);
        doc.Undo();   // the file's "abc" is back
        vm.Refresh();
        Assert.True(vm.IsInvalid);
        Assert.Equal("abc", vm.Text);
    }

    /// <summary>Powder mass and the ladder's step size in grains always show two decimals (46.50, not
    /// 46.5), as the ladder strip does; other units and other grain inputs keep dropping trailing zeros.</summary>
    [Theory]
    [InlineData("mc", 46.5, "46.50")]
    [InlineData("mc", 46, "46.00")]
    [InlineData("laddermc", 0.4, "0.40")]
    public void PowderMassInGrain_ShowsTwoDecimals(string name, double grains, string shown)
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("propellant", name, grains * UnitCatalog.Grain.Factor / UnitCatalog.Gram.Factor, "g");   // GRT stores grams
        var vm = new FieldViewModel(doc, Def("propellant", name), () => UnitSet.Imperial);
        Assert.Equal(shown, vm.Text);
        Assert.Equal("gr", vm.UnitLabel);
    }

    [Fact]
    public void PowderMassInGrain_TypedShort_ShowsTwoDecimalsAfterRefresh_AndStoresTheValue()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("propellant", "mc", 2.6, "g");
        var vm = new FieldViewModel(doc, Def("propellant", "mc"), () => UnitSet.Imperial);
        vm.Text = "46.5";
        Assert.False(vm.IsInvalid);
        Assert.Equal(46.5 * UnitCatalog.Grain.Factor / UnitCatalog.Gram.Factor, doc.GetNumber("propellant", "mc"), 1e-9);
        Assert.Equal("g", doc.UnitOf("propellant", "mc"));   // the file keeps GRT's unit
        vm.Refresh();
        Assert.Equal("46.50", vm.Text);
    }

    [Fact]
    public void PowderMassInGrams_AndProjectileMassInGrain_StillDropTrailingZeros()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("propellant", "mc", 2.5, "g");
        doc.SetNumber("projectile", "mp", 130, "grain");
        Assert.Equal("2.5", new FieldViewModel(doc, Def("propellant", "mc"), () => UnitSet.Metric).Text);
        Assert.Equal("130", new FieldViewModel(doc, Def("projectile", "mp"), () => UnitSet.Imperial).Text);
        Assert.Equal("gr", new FieldViewModel(doc, Def("projectile", "mp"), () => UnitSet.Imperial).UnitLabel);
    }

    [Fact]
    public void CaseVolumeInGrainH2O_ShowsGrH2O()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("caliber", "casevol", 3.408791037300658, "cm3");
        Assert.Equal("gr H₂O", new FieldViewModel(doc, Def("caliber", "casevol"), () => UnitSet.Imperial).UnitLabel);
    }
    // The inputs a user must measure for an accurate simulation are marked until typed or confirmed.
    [SampleFact]
    public void Measure_MarksTheMeasuredInputs_Only()
    {
        Assert.True(Field("caliber", "casevol").Vm.NeedsMeasure);
        Assert.True(Field("gun", "xe").Vm.CanMeasure);
        Assert.True(Field("caliber", "Dz").Vm.CanMeasure);
        var mp = Field("projectile", "mp").Vm;
        Assert.False(mp.CanMeasure);
        Assert.False(mp.NeedsMeasure);
    }

    // Powder mass must be filled in, so it is outlined red.
    [SampleFact]
    public void Measure_PowderMassIsOutlinedRed()
    {
        var (_, mc) = Field("propellant", "mc");
        Assert.True(mc.CanMeasure);
        Assert.True(mc.IsMeasureUnverified);
        Assert.True(mc.NeedsMeasure);
        mc.Text = "40";
        Assert.True(mc.IsMeasureEntered);
    }

    // Red unverified, orange typed in, green verified, so a reviewer sees what the user checked.
    [SampleFact]
    public void Measure_TypingAValueMarksItEntered_NotVerified_AsOneUndoStep()
    {
        var (doc, f) = Field("caliber", "casevol");
        Assert.True(f.IsMeasureUnverified);
        f.Text = "3.5";
        Assert.True(f.IsMeasureEntered);
        Assert.False(f.IsMeasureUnverified);
        Assert.True(f.NeedsMeasure);
        Assert.StartsWith(Strings.Get("Field_Measure_TipEntered"), f.Tip);
        doc.Undo();
        f.Refresh();
        Assert.True(f.IsMeasureUnverified);
        Assert.NotEqual(3.5, doc.GetNumber("caliber", "casevol"));
    }

    [SampleFact]
    public void Measure_TheCrossTakesTheVerificationBack_ToEnteredOrUnverified()
    {
        var (_, typed) = Field("caliber", "casevol");
        typed.Text = "3.5";
        typed.ConfirmMeasureCommand.Execute(null);
        Assert.True(typed.IsMeasureVerified);
        Assert.False(typed.NeedsMeasure);
        Assert.StartsWith(Strings.Get("Field_Measure_TipVerified"), typed.Tip);
        typed.UnconfirmMeasureCommand.Execute(null);
        Assert.True(typed.IsMeasureEntered);

        var (_, picked) = Field("gun", "xe");
        picked.ConfirmMeasureCommand.Execute(null);
        picked.UnconfirmMeasureCommand.Execute(null);
        Assert.True(picked.IsMeasureUnverified);
    }

    [SampleFact]
    public void Measure_TheTipExplainsTheColours()
    {
        var (_, f) = Field("caliber", "oal");
        Assert.EndsWith(Strings.Get("Field_Measure_Legend"), f.Tip);
        Assert.Null(Field("projectile", "mp").Vm.Tip);
    }

    [SampleFact]
    public void Measure_TheTickConfirmsTheValueAsItIs()
    {
        var (doc, f) = Field("gun", "xe");
        var before = doc.Get("gun", "xe");
        Assert.StartsWith(Strings.Get("Field_Measure_Tip"), f.Tip);
        f.ConfirmMeasureCommand.Execute(null);
        Assert.False(f.NeedsMeasure);
        Assert.Equal(before, doc.Get("gun", "xe"));
    }

    [SampleFact]
    public void Measure_AnotherValueFromOutsideBringsTheMarkBack()
    {
        var (doc, f) = Field("gun", "xe");
        f.ConfirmMeasureCommand.Execute(null);
        doc.SetNumber("gun", "xe", 700, "mm");   // a gun or database pick
        f.Refresh();
        Assert.True(f.NeedsMeasure);
    }

    [SampleFact]
    public void Measure_ABadValueStaysRed_AndDoesNotConfirm()
    {
        var (_, f) = Field("caliber", "oal");
        f.Text = "abc";
        Assert.True(f.IsFlagged);
        Assert.True(f.NeedsMeasure);
        Assert.Equal(Strings.Get("Field_NotANumber") + "\n" + Strings.Get("Field_NotANumber_Hint"), f.Tip);   // names the decimal signs
    }

    // Emptying a verified field showed red "Not a number" with no ✓ and silently kept the old value. GRT reads
    // an empty input as Val("") = 0, so a blank commits as 0: the document follows the box and the ✓ shows again.
    [SampleFact]
    public void Measure_EmptyingAVerifiedField_CommitsZero_AndShowsTheTick()
    {
        var (doc, f) = Field("caliber", "casevol");
        f.ConfirmMeasureCommand.Execute(null);
        Assert.True(f.IsMeasureVerified);
        f.Text = "";
        Assert.False(f.IsInvalid);
        Assert.Equal(0, doc.GetNumber("caliber", "casevol"));
        Assert.False(f.IsMeasureVerified);
        Assert.True(f.NeedsMeasure);
    }

    [SampleFact]
    public void EmptyingANumber_CommitsZero_AsGrtReadsIt()
    {
        var (doc, vm) = Field("propellant", "laddercnt");
        vm.Text = "  ";
        Assert.False(vm.IsInvalid);
        Assert.Equal(0, doc.GetNumber("propellant", "laddercnt"));
    }

    // An emptied box stays empty (a "0" put an Edit ▸ Paste in front of it); a 0 from elsewhere shows "0".
    [SampleFact]
    public void EmptiedBox_StaysEmptyOnRefresh_UntilTheValueChanges()
    {
        var (doc, vm) = Field("propellant", "laddercnt");
        vm.Text = "";
        vm.Refresh();
        Assert.Equal("", vm.Text);
        doc.SetNumber("propellant", "laddercnt", 3, "");
        vm.Refresh();
        Assert.Equal("3", vm.Text);
        doc.SetNumber("propellant", "laddercnt", 0, "");
        vm.Refresh();
        Assert.Equal("0", vm.Text);
    }

    // Code review: typing CBTO rewrites OAL through SetBase; the same shown value keeps OAL's confirmation.
    [SampleFact]
    public void Measure_ALinkedWriteOfTheSameShownValueKeepsTheConfirmation()
    {
        var (_, f) = Field("caliber", "oal");
        f.ConfirmMeasureCommand.Execute(null);
        f.SetBase(f.BaseValue!.Value * (1 + 1e-9));   // other digits, same text
        Assert.False(f.NeedsMeasure);
        f.SetBase(f.BaseValue!.Value + 0.001);           // a millimetre longer
        Assert.True(f.NeedsMeasure);
    }

    [SampleFact]
    public void Measure_ALinkedWriteOfTheSameShownValueKeepsATypedInMark()
    {
        var (_, f) = Field("caliber", "oal");
        f.Text = "3.25";
        f.SetBase(f.BaseValue!.Value * (1 + 1e-9));
        Assert.True(f.IsMeasureEntered);
        f.SetBase(f.BaseValue!.Value + 0.001);
        Assert.True(f.IsMeasureUnverified);
    }

    /// <summary>A powder's tcc of 0 shows the standard value greyed in the empty box with
    /// "(default)" beside it; a value of the user's own gets a Default button that writes the 0 back.</summary>
    [Fact]
    public void TempCoefficient_ZeroShowsTheStandardValue_DefaultPutsItBack()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("propellant", "tcc", 0, "");
        var f = new FieldViewModel(doc, Def("propellant", "tcc"), () => UnitSet.Metric);
        Assert.Equal("", f.Text);
        Assert.Equal("-0.0214", f.Placeholder);
        Assert.Equal("(default)", f.UnitText);
        Assert.False(f.CanUseStandard);

        f.Text = "-0.01";
        Assert.Equal(-0.01, doc.GetNumber("propellant", "tcc"));
        Assert.Equal("", f.UnitText);
        Assert.True(f.CanUseStandard);

        f.UseStandardCommand.Execute(null);
        Assert.Equal(0, doc.GetNumber("propellant", "tcc"));
        Assert.Equal("", f.Text);
        Assert.Equal("(default)", f.UnitText);
        f.Refresh();
        Assert.Equal("", f.Text);

        Assert.Null(new FieldViewModel(doc, Def("propellant", "pt"), () => UnitSet.Metric).Placeholder);
    }
}
