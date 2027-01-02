// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The report's pragma values on a validation load (metric units).</summary>
public class ReportValuesTests
{
    static readonly UnitSet U = UnitSet.Metric;

    static (LoadDocument Doc, ComputeOutcome Outcome) Ladder()
    {
        var doc = GrtLoadFile.Open(Samples.Load(Samples.Ladder));
        return (doc, LadderDriver.Compute(doc.Snapshot(), new Settings()));
    }

    static (LoadDocument Doc, ComputeOutcome Outcome) Plain()
    {
        var doc = GrtLoadFile.Open(Samples.First);
        return (doc, LadderDriver.Compute(doc.Snapshot(), new Settings()));
    }

    static readonly System.Text.RegularExpressions.Regex PagePragma = new(
        @"~~(?<src>file|result|work)\.(?<prop>[\w\-]+)(?:\(\s*""(?<arg>[^""]*)""\s*\))?~~");

    /// <summary>Every shipped report page, in every language: all its pragmas expand (a value, or blank only for the
    /// ones a load may leave empty), and no <c>~~</c> is left in the text.</summary>
    [SampleTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("ru")]
    [InlineData("uk")]
    public void ShippedPages_AllPragmasExpand(string lang)
    {
        var (doc, o) = Plain();
        var v = new ReportValues(doc, o, U);
        var dir = Path.Combine(AppContext.BaseDirectory, "doku", lang, "report");
        var files = Directory.GetFiles(dir, "*.txt");
        Assert.Contains(files, f => Path.GetFileName(f) == "start.txt");
        Assert.Contains(files, f => Path.GetFileName(f) == "default-full.txt");
        Assert.Contains(files, f => Path.GetFileName(f) == "default-compact.txt");
        string[] mayBeBlank = ["tabs", "cbto", "recoilenergy", "caption", "path"];
        foreach (var file in files)
        {
            var page = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match m in PagePragma.Matches(page))
            {
                var src = m.Groups["src"].Value;
                var prop = m.Groups["prop"].Value;
                if (prop.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || prop.StartsWith("picture", StringComparison.OrdinalIgnoreCase)) continue;
                if (mayBeBlank.Contains(prop.ToLowerInvariant())) continue;
                var arg = m.Groups["arg"].Success ? m.Groups["arg"].Value : null;
                Assert.False(string.IsNullOrWhiteSpace(v.Get(src, prop, arg)), $"{lang}/{Path.GetFileName(file)}: {m.Value} is blank");
            }
            var text = v.Expand(page);
            Assert.DoesNotContain("~~", text.Replace("~~PrinterPageBreak~~", ""));
            Assert.NotEmpty(DokuParser.Parse(text));
        }
    }

    /// <summary>The detailed and compact pages show every value GRT's did.</summary>
    [SampleTheory]
    [InlineData("default-full")]
    [InlineData("default-compact")]
    public void DefaultPages_ShowTheSameValuesAsGrts(string page)
    {
        var (doc, o) = Plain();
        var v = new ReportValues(doc, o, U);
        var text = v.Expand(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "doku", "en", "report", page + ".txt")));
        foreach (var (src, prop, arg) in new (string, string, string?)[]
        {
            ("result", "MaxPressure", "-#"), ("result", "MuzzlePressure", "-#"), ("result", "MuzzleVelocity", "-#"),
            ("result", "BarrelTime", "#.0000"), ("result", "BulletLeadTime", "#.0000"), ("result", "OBT", "#.0000"),
            ("result", "LoadRatio", "-#.0%"), ("result", "BurnRatio", "-#.0%"), ("result", "MuzzleEnergy", "-#"),
            ("result", "IPSCFactor", null), ("result", "MIPFactor", null),
            ("work", "CaliberName", null), ("work", "ProjectileName", null), ("work", "PropellantName", null),
            ("work", "ladderlist", null), ("work", "gdepth", null), ("work", "glen", null), ("work", "casevol", null),
            ("work", "caselen", null), ("work", "oal", null), ("file", "path", null),
        })
        {
            var value = v.Get(src, prop, arg);
            if (!string.IsNullOrEmpty(value)) Assert.Contains(value, text);
        }
        Assert.Contains("CBTO", text);
        Assert.Contains("caliber.drawing.png", text);
        if (page == "default-full") { Assert.Contains("result.diagramcurves.png", text); }
    }

    [SampleFact]
    public void Result_DefaultFormat_UsesDisplayUnit()
    {
        var (doc, o) = Plain();
        var v = new ReportValues(doc, o, U);
        Assert.Equal(XojoFormat.Format(o.Main.MaxPressure, "0") + " bar", v.Get("result", "MaxPressure", null));
        Assert.Equal(XojoFormat.Format(o.Main.MuzzleVelocity, "0.0") + " m/s", v.Get("result", "v0", null));
    }

    [SampleFact]
    public void Result_FollowsChangeUnits()   // The result keys, over the system
    {
        var (doc, o) = Plain();
        var v = new ReportValues(doc, o, U.CycleResult(Quantity.Pressure).CycleResult(Quantity.Velocity));
        Assert.EndsWith(" psi", v.Get("result", "MaxPressure", null));
        Assert.EndsWith(" ft/s", v.Get("result", "v0", null));
        Assert.EndsWith(" J", v.Get("result", "MuzzleEnergy", null));
    }

    [SampleFact]
    public void Result_AliasesAndCase()
    {
        var (doc, o) = Plain();
        var v = new ReportValues(doc, o, U);
        Assert.Equal(v.Get("result", "MaxPressure", null), v.Get("RESULT", "pmax", null));
        Assert.Equal(v.Get("result", "BarrelTime", null), v.Get("result", "BT", null));
    }

    [SampleFact]
    public void Result_FormatAndUnitArgument()
    {
        var (doc, o) = Plain();
        var v = new ReportValues(doc, o, U);
        Assert.Equal(XojoFormat.Format(UnitCatalog.Psi.FromBase(o.Main.MaxPressure), "#,##0") + " psi",
            v.Get("result", "Pmax", "#,##0 psi"));
        Assert.Equal(XojoFormat.Format(o.Main.LoadRatio, "0.0%"), v.Get("result", "LoadRatio", "0.0 %"));
    }

    [SampleFact]
    public void Result_RecoilImpulseAndForce_UseTheImpulseAndForceUnits()
    {
        var doc = GrtLoadFile.Open(Samples.First);
        doc.SetNumber("gun", "mgun", 4.5, "kg");
        var o = LadderDriver.Compute(doc.Snapshot(), new Settings());
        var r = o.Main;
        Assert.True(r.RecoilImpulse > 1 && r.RecoilForce > 1);
        var metric = new ReportValues(doc, o, U);
        Assert.Equal(XojoFormat.Format(r.RecoilImpulse, "0.00") + " Ns", metric.Get("result", "Impulse", null));
        Assert.Equal(XojoFormat.Format(r.RecoilImpulseProjectile, "0.00") + " Ns", metric.Get("result", "ImpulseProjectile", null));
        Assert.Equal(XojoFormat.Format(r.RecoilImpulsePropellant, "0.00") + " Ns", metric.Get("result", "ImpulsePropellant", null));
        // the engine's RecoilForce is kN, as GRT's
        Assert.Equal(XojoFormat.Format(r.RecoilForce * 1000, "0") + " N", metric.Get("result", "RecoilForce", null));
        Assert.Equal(XojoFormat.Format(r.RecoilForce, "0.00") + " kN", metric.Get("result", "RecoilForce", "0.00 kN"));

        var imperial = new ReportValues(doc, o, UnitSet.Imperial);
        Assert.Equal(XojoFormat.Format(r.RecoilImpulse / 4.4482216152605, "0.00") + " lbf·s", imperial.Get("result", "Impulse", null));
        Assert.Equal(XojoFormat.Format(r.RecoilForce * 1000 / 4.4482216152605, "0") + " lbf", imperial.Get("result", "RecoilForce", null));
        Assert.Equal(XojoFormat.Format(r.RecoilImpulse, "0.000") + " Ns", imperial.Get("result", "Impulse", "0.000 Ns"));
    }

    /// <summary>Load 039: GRT shows a recoil force of 9.043 kN; the engine stores kN, so the
    /// display must not read it as N.</summary>
    [SampleFact]
    public void Result_RecoilForce_Load039_MatchesGrtsKilonewtons()
    {
        var doc = GrtLoadFile.Open(Samples.Load("039 powder-measure-template"));
        var o = LadderDriver.Compute(doc.Snapshot(), new Settings());
        Assert.Equal(9.043, o.Main.RecoilForce, 0.0005);
        Assert.Equal("9043 N", new ReportValues(doc, o, U).Get("result", "RecoilForce", null));
        Assert.Equal("9.04 kN", new ReportValues(doc, o, U).Get("result", "RecoilForce", "0.00 kN"));
        Assert.Equal("2033 lbf", new ReportValues(doc, o, UnitSet.Imperial).Get("result", "RecoilForce", null));

        var metric = ResultView.Summary(o.Main, U, "RecoilForce").Single().Value;
        Assert.Equal("9043 N", metric);
        Assert.Equal("9.04 kN", ResultView.Summary(o.Main, U.CycleResult(Quantity.Force), "RecoilForce").Single().Value);
        Assert.Equal("2033 lbf", ResultView.Summary(o.Main, UnitSet.Imperial, "RecoilForce").Single().Value);
    }

    [SampleFact]
    public void Result_FixedMasks()
    {
        var (doc, o) = Plain();
        var v = new ReportValues(doc, o, U);
        Assert.Equal(XojoFormat.Format(o.Main.Efficiency, "-#.0%"), v.Get("result", "Efficiency", "0.000"));
        Assert.Equal(XojoFormat.Format(o.Main.IPSCFaktor, "-#") + " / " + XojoFormat.Format(o.Main.MIPFaktor, "-#"),
            v.Get("result", "Factors", null));
    }

    [SampleFact]
    public void Result_Burnout()
    {
        var (doc, o) = Plain();
        var r = o.Main;
        var text = new ReportValues(doc, o, U).Get("result", "BurnOutTime", null);
        if (!r.BurnoutInBarrel) Assert.Equal("N/A", text);
        else Assert.Equal(XojoFormat.Format(r.Points[r.PointIdxBurnout].time, "0.0000") + " ms", text);
    }

    [SampleFact]
    public void Result_NoOutcome_IsEmpty()
    {
        var (doc, _) = Plain();
        var v = new ReportValues(doc, null, U);
        Assert.Equal("", v.Get("result", "Pmax", null));
        Assert.Equal("", v.Get("result", "BurnOutTime", null));
    }

    [SampleFact]
    public void Result_InvalidResult_IsEmpty()
    {
        var (doc, o) = Plain();
        o.Main.invalidData = true;
        Assert.Equal("", new ReportValues(doc, o, U).Get("result", "Pmax", null));
    }

    [SampleFact]
    public void Result_FollowsSelectedLadderStep()
    {
        var (doc, o) = Ladder();
        Assert.True(o.Steps.Count >= 2);
        doc.CurveFocusIdx = 2;
        var step = o.Steps.Single(s => s.Index == 1);
        Assert.Equal(XojoFormat.Format(step.Result.MaxPressure, "0") + " bar", new ReportValues(doc, o, U).Get("result", "Pmax", null));
        doc.CurveFocusIdx = 0;
        Assert.Equal(XojoFormat.Format(o.Main.MaxPressure, "0") + " bar", new ReportValues(doc, o, U).Get("result", "Pmax", null));
    }

    [SampleFact]
    public void LadderList_HighlightsSelectedStep()
    {
        var (doc, o) = Ladder();
        doc.CurveFocusIdx = 2;
        var items = new ReportValues(doc, o, U).Get("work", "ladderlist", null)!.Split(", ");
        Assert.Equal(o.Steps.Count + 1, items.Length);
        Assert.Equal("__**" + ResultView.Charge(o.Steps.Single(s => s.Index == 1).ChargeKg, U) + "**__", items[2]);
        Assert.Equal(ResultView.Charge(o.MainChargeKg, U), items[0]);
    }

    [SampleFact]
    public void Work_IfLadder()
    {
        var (ladder, lo) = Ladder();
        var (plain, po) = Plain();
        Assert.Equal("(Loading ladder)", new ReportValues(ladder, lo, U).Get("work", "ifladder", null));
        Assert.Equal("", new ReportValues(plain, po, U).Get("work", "ifladder", null));
    }

    [SampleFact]
    public void Work_NamesAndFields()
    {
        var (doc, o) = Plain();
        var v = new ReportValues(doc, o, U);
        Assert.Equal(doc.Get("caliber", "CaliberName") ?? "", v.Get("work", "CaliberName", null));
        Assert.Equal(
            string.Join(" ", new[] { doc.Get("propellant", "mname"), doc.Get("propellant", "pname") }
                .Select(s => (s ?? "").Trim()).Where(s => s.Length > 0)),
            v.Get("work", "PropellantName", null));
        Assert.EndsWith(" mm", v.Get("work", "oal", null));
        Assert.EndsWith(" gr H₂O", v.Get("work", "Vb", null));   // GRT prints Vb, the Effective case volume (gr H2O)
    }

    [SampleTheory]
    [InlineData("oal", "-#.00", " mm")]
    [InlineData("gdepth", "-#.00", " mm")]
    [InlineData("casevol", "-#.00", " gr H₂O")]
    public void Work_NoFormat_UsesGrtsUnitMask(string name, string mask, string unit)
    {
        var (doc, o) = Plain();
        var field = FieldCatalog.Groups.SelectMany(g => g.Fields).First(f => f.Name == name);
        var du = U[field.Name, field.Quantity!.Value];
        var v = new FieldViewModel(doc, field, () => U).BaseValue!.Value;
        Assert.Equal(XojoFormat.Format(du.FromBase(v), mask) + unit, new ReportValues(doc, o, U).Get("work", name, null));
    }

    [SampleFact]
    public void Work_NoFormat_Imperial_FourDecimalInches()
    {
        var (doc, o) = Plain();
        var field = FieldCatalog.Groups.SelectMany(g => g.Fields).First(f => f.Name == "glen");
        var v = new FieldViewModel(doc, field, () => UnitSet.Imperial).BaseValue!.Value;
        Assert.Equal(XojoFormat.Format(v / 0.0254, "-#.0000") + " in",
            new ReportValues(doc, o, UnitSet.Imperial).Get("work", "glen", null));
    }

    /// <summary>GMP's CBTO and BBTO: blank until entered, then like the other lengths.</summary>
    [SampleFact]
    public void Work_CbtoBbto_BlankUntilEntered()
    {
        var (doc, o) = Plain();
        Assert.Equal("", new ReportValues(doc, o, U).Get("work", "cbto", null));
        Assert.Equal("", new ReportValues(doc, o, U).Get("work", "bbto", null));
        doc.SetNumber("projectile", "cbto", 56.5);
        doc.SetNumber("projectile", "bbto", 0);
        Assert.Equal("56.50 mm", new ReportValues(doc, o, U).Get("work", "cbto", null));
        Assert.Equal("", new ReportValues(doc, o, U).Get("work", "bbto", null));
        Assert.Equal("2.2244 in", new ReportValues(doc, o, UnitSet.Imperial).Get("work", "cbto", null));
    }

    /// <summary>GRT's work.gdepthc: the guided seating depth as a length (no percentage), as the other lengths print.</summary>
    [SampleFact]
    public void Work_GuidedSeatingDepth_PrintsLikeALength()
    {
        var (doc, o) = Plain();
        doc.SetNumber("projectile", "gdepth", 7.8, "mm");
        doc.SetNumber("projectile", "gtailh", 3, "mm");
        doc.SetNumber("projectile", "gtailtype", 2);
        Assert.Equal("4.80 mm", new ReportValues(doc, o, U).Get("work", "gdepthc", null));
        Assert.Equal(".1890 in", new ReportValues(doc, o, UnitSet.Imperial).Get("work", "gdepthc", null));   // GRT's "-#.0000": no leading 0
        Assert.Equal("4.8 mm", new ReportValues(doc, o, U).Get("work", "gdepthc", "#.#"));
        doc.SetNumber("projectile", "gtailtype", 0);
        Assert.Equal("6.99 mm", new ReportValues(doc, o, U).Get("work", "gdepthc", null));   // 7.80, no longer than the sample's neck
        doc.SetNumber("caliber", "caselen", 48.77, "mm");
        doc.SetVar("caliberfile", "L2", "41.8");                    // neck 6.97 mm: no longer than it, as the panel
        Assert.Equal("6.97 mm", new ReportValues(doc, o, U).Get("work", "gdepthc", null));
    }

    /// <summary>Work.Vb, the Effective case volume as the panel works it out, in its ruler's unit.</summary>
    [SampleFact]
    public void Work_EffCaseVolume_PrintsLikeThePanel()
    {
        var (doc, o) = Plain();
        doc.SetNumber("caliber", "casevol", 3.356847554827505, "cm3");   // 51.70 grain H2O
        doc.SetNumber("projectile", "Dbul", 6.7056, "mm");
        doc.SetNumber("projectile", "gdepth", 10.79754, "mm");
        doc.SetNumber("projectile", "gtailh", 3.84, "mm");
        doc.SetNumber("projectile", "gTailDiaA", 6.71, "mm");
        doc.SetNumber("projectile", "gTailDiaB", 5.26, "mm");
        doc.SetNumber("projectile", "gTailType", 2);
        Assert.Equal("46.13 gr H₂O", new ReportValues(doc, o, U).Get("work", "Vb", null));   // grain H2O default
        Assert.Equal("46.13 gr H₂O", new ReportValues(doc, o, UnitSet.Imperial).Get("work", "Vb", null));
        Assert.Equal("2.9951 cm³", new ReportValues(doc, o, U.With("Vb", UnitCatalog.CubicCentimetre)).Get("work", "Vb", null));
        Assert.Equal(".1828 in³", new ReportValues(doc, o, U.With("Vb", UnitCatalog.CubicInch)).Get("work", "Vb", null));
        Assert.Equal("3.0 cm³", new ReportValues(doc, o, U.With("Vb", UnitCatalog.CubicCentimetre)).Get("work", "Vb", "#.0"));
    }

    const string Rows = "|  L6/OAL  |  ~~work.oal~~  ||||||\r|  CBTO           |                                        ||||||\r^ Results  ^^^^^^\r";

    /// <summary>GRT's report pages have an empty CBTO row to write in by hand: GMP fills it, and adds a BBTO row
    /// under it when BBTO is entered.</summary>
    [SampleFact]
    public void Page_FillsCbtoRow_AddsBbtoRowWhenEntered()
    {
        var (doc, o) = Plain();
        Assert.Equal("|  L6/OAL  |  ~~work.oal~~  ||||||\r|  CBTO           |                                        ||||||\r^ Results  ^^^^^^\r"
            .Replace("~~work.oal~~", new ReportValues(doc, o, U).Get("work", "oal", null)),
            new ReportValues(doc, o, U).Expand(Rows));
        doc.SetNumber("projectile", "cbto", 56.5);
        doc.SetNumber("projectile", "bbto", 25.4);
        var page = new ReportValues(doc, o, U).Expand(Rows);
        Assert.Contains("|  CBTO           |  56.50 mm  ||||||\r|  BBTO  |  25.40 mm  ||||||\r^ Results", page);
    }

    /// <summary>Barrel round count and tuner setting: under the CBTO row (and its BBTO row) when entered.</summary>
    [SampleFact]
    public void Page_AddsBarrelRowsUnderCbto_WhenEntered()
    {
        var (doc, o) = Plain();
        Assert.DoesNotContain("Barrel", new ReportValues(doc, o, U).Expand(Rows));
        doc.Set("gun", "roundcount", "1250", "", "integer");
        var page = new ReportValues(doc, o, U).Expand(Rows);
        Assert.Contains("|  CBTO           |                                        ||||||\r|  Barrel round count  |  1250  ||||||\r^ Results", page);
        Assert.Equal("1250", new ReportValues(doc, o, U).Get("work", "roundcount", null));
        doc.SetNumber("projectile", "cbto", 56.5);
        doc.SetNumber("projectile", "bbto", 25.4);
        doc.Set("gun", "tuner", "Tuner 3, +2 clicks");
        page = new ReportValues(doc, o, U).Expand(Rows);
        Assert.Contains("|  CBTO           |  56.50 mm  ||||||\r|  BBTO  |  25.40 mm  ||||||\r|  Barrel round count  |  1250  ||||||\r"
            + "|  Barrel tuner setting  |  %%Tuner 3, +2 clicks%%  ||||||\r^ Results", page);
        Assert.Equal("%%Tuner 3, +2 clicks%%", new ReportValues(doc, o, U).Get("work", "tuner", null));
    }

    /// <summary>A page with its own empty barrel rows gets them filled, not a second row.</summary>
    [SampleFact]
    public void Page_WithOwnBlankBarrelRows_FillsThem()
    {
        var (doc, o) = Plain();
        const string own = "|  Barrel round count  |      ||||||\r|  Tuner setting  |      ||||||\r";
        Assert.Equal(own, new ReportValues(doc, o, U).Expand(own));
        doc.Set("gun", "roundcount", "1250", "", "integer");
        doc.Set("gun", "tuner", "3");
        var page = new ReportValues(doc, o, U).Expand(own + Rows);
        Assert.StartsWith("|  Barrel round count  |  1250  ||||||\r|  Tuner setting  |  %%3%%  ||||||\r", page);
        Assert.DoesNotContain("|  Barrel round count  |  1250  ||||||\r^", page);
        Assert.DoesNotContain("|  Barrel tuner setting  |", page);
    }

    const string PropellantRows = "|  Propellant     |  ~~work.mc~~, ~~work.PropellantName~~  ||||||\r|  Load steps     |  x  ||||||\r";

    /// <summary>Primer / Type: information only, printed under the propellant row when entered.</summary>
    [SampleFact]
    public void Page_AddsPrimerRowUnderPropellant_WhenEntered()
    {
        var (doc, o) = Plain();
        Assert.DoesNotContain("Primer", new ReportValues(doc, o, U).Expand(PropellantRows));
        doc.Set("propellant", "primer", "Federal 210M");
        var page = new ReportValues(doc, o, U).Expand(PropellantRows);
        Assert.Contains("||||||\r|  Primer / Type  |  %%Federal 210M%%  ||||||\r|  Load steps", page);
        Assert.Equal("%%Federal 210M%%", new ReportValues(doc, o, U).Get("work", "primer", null));
    }

    const string OwnBbtoRows = "|  CBTO           |                                        ||||||\r|  BBTO           |                                        ||||||\r^ Results  ^^^^^^\r";

    /// <summary>A page with its own BBTO row gets that row filled, not a second BBTO row.</summary>
    [SampleFact]
    public void Page_WithOwnBlankBbtoRow_FillsIt_AddsNoSecond()
    {
        var (doc, o) = Plain();
        doc.SetNumber("projectile", "cbto", 56.5);
        doc.SetNumber("projectile", "bbto", 25.4);
        var page = new ReportValues(doc, o, U).Expand(OwnBbtoRows);
        Assert.Equal("|  CBTO           |  56.50 mm  ||||||\r|  BBTO           |  25.40 mm  ||||||\r^ Results  ^^^^^^\r", page);
    }

    [SampleFact]
    public void Page_WithOwnBlankBbtoRow_OnlyBbtoEntered_FillsOnlyBbto()
    {
        var (doc, o) = Plain();
        doc.SetNumber("projectile", "bbto", 25.4);
        var page = new ReportValues(doc, o, U).Expand(OwnBbtoRows);
        Assert.Equal(OwnBbtoRows.Replace("|  BBTO           |                                        ||||||", "|  BBTO           |  25.40 mm  ||||||"), page);
    }

    [SampleFact]
    public void Page_WithOwnBbtoPragma_AddsNoSecondBbtoRow()
    {
        var (doc, o) = Plain();
        doc.SetNumber("projectile", "cbto", 56.5);
        doc.SetNumber("projectile", "bbto", 25.4);
        var page = new ReportValues(doc, o, U).Expand(Rows + "|  Base to ogive  |  ~~work.bbto~~  ||||||\r");
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(page, "25.40 mm"));
        Assert.DoesNotContain("|  BBTO  |", page);
    }

    [SampleFact]
    public void Page_WithOwnPrimerRow_AddsNoSecond()
    {
        var (doc, o) = Plain();
        doc.Set("propellant", "primer", "Federal 210M");
        var page = new ReportValues(doc, o, U).Expand(PropellantRows + "|  Primer  |  ~~work.primer~~  ||||||\r");
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(page, "Federal 210M"));
    }

    /// <summary>Brass / Type: information only, under the primer row when both are entered.</summary>
    [SampleFact]
    public void Page_AddsBrassRowUnderPrimer_WhenEntered()
    {
        var (doc, o) = Plain();
        doc.Set("propellant", "brass", "Lapua, 3x fired");
        var page = new ReportValues(doc, o, U).Expand(PropellantRows);
        Assert.Contains("||||||\r|  Brass / Type  |  %%Lapua, 3x fired%%  ||||||\r|  Load steps", page);
        Assert.Equal("%%Lapua, 3x fired%%", new ReportValues(doc, o, U).Get("work", "brass", null));
        doc.Set("propellant", "primer", "Federal 210M");
        page = new ReportValues(doc, o, U).Expand(PropellantRows);
        Assert.Contains("|  Primer / Type  |  %%Federal 210M%%  ||||||\r|  Brass / Type  |  %%Lapua, 3x fired%%  ||||||\r|  Load steps", page);
    }

    const string OwnBlankInfoRows = "|  Primer         |                                        ||||||\r|  Brass          |                                        ||||||\r^ Results  ^^^^^^\r";

    /// <summary>A page with its own empty Primer and Brass rows gets them filled, not a second row.</summary>
    [SampleFact]
    public void Page_WithOwnBlankPrimerAndBrassRows_FillsThem()
    {
        var (doc, o) = Plain();
        Assert.EndsWith("Load steps     |  x  ||||||\r" + OwnBlankInfoRows, new ReportValues(doc, o, U).Expand(PropellantRows + OwnBlankInfoRows));
        doc.Set("propellant", "primer", "Federal 210M");
        doc.Set("propellant", "brass", "Lapua");
        var page = new ReportValues(doc, o, U).Expand(PropellantRows + OwnBlankInfoRows);
        Assert.EndsWith("Load steps     |  x  ||||||\r|  Primer         |  %%Federal 210M%%  ||||||\r|  Brass          |  %%Lapua%%  ||||||\r^ Results  ^^^^^^\r", page);
    }

    [SampleFact]
    public void Page_WithOwnBlankPrimerTypeRow_FillsIt()
    {
        var (doc, o) = Plain();
        doc.Set("propellant", "primer", "CCI 450");
        var page = new ReportValues(doc, o, U).Expand("|  Primer / Type  |      ||||||\r");
        Assert.Equal("|  Primer / Type  |  %%CCI 450%%  ||||||\r", page);
    }

    [SampleFact]
    public void Page_WithoutBlankCbtoRow_IsUnchanged()
    {
        var (doc, o) = Plain();
        doc.SetNumber("projectile", "cbto", 56.5);
        doc.SetNumber("projectile", "bbto", 25.4);
        Assert.Equal("|  CBTO  |  mine  ||\n", new ReportValues(doc, o, U).Expand("|  CBTO  |  mine  ||\n"));
    }

    [SampleFact]
    public void File_Values()
    {
        var (doc, o) = Plain();
        var v = new ReportValues(doc, o, U);
        Assert.Equal(Path.GetFileName(Samples.First), v.Get("file", "Name", null));
        Assert.Equal(doc.Caption, v.Get("file", "caption", null));
        Assert.Equal(doc.Path, v.Get("file", "Path", null));
    }

    [SampleFact]
    public void Unknown_IsEmpty()
    {
        var (doc, o) = Plain();
        var v = new ReportValues(doc, o, U);
        Assert.Equal("", v.Get("caliber", "drawing", null));
        Assert.Equal("", v.Get("result", "Nope", null));
        Assert.Equal("", v.Get("work", "nope", null));
    }

    [SampleFact]
    public void Tabs_NotesAndMeasurements()
    {
        var doc = AppendixFixture.Doc(Samples.First,
            """
            <appendix>
              <note index="1" hasfocus="false" showinreport="true" title="Range" text="windy" />
              <note index="2" hasfocus="false" showinreport="false" title="Hidden" text="secret" />
            </appendix>
            """);
        var v = new ReportValues(doc, null, U);
        Assert.Equal("====Range====\nwindy", v.Get("result", "Tabs", null));
        Assert.Equal("windy\nsecret", v.Get("result", "Notes", null));
        Assert.Equal("secret", v.Get("result", "Note", " hidden "));
    }

    const string MarkedXml = """
        <appendix>
          <shotgroup index="6" hasfocus="false" showinreport="true" title="Groups" />
          <gallery index="3" hasfocus="false" showinreport="true" title="Range%20pics">
            <picture name="dot.png" type="png" width="1" height="1" data="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==" />
            <picture name="sheet.xls" type="xls" width="0" height="0" data="AAECAw==" />
            <picture name="a|b.png" type="png" width="1" height="1" data="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==" />
          </gallery>
          <gallery index="4" hasfocus="false" showinreport="false" title="Hidden%20pics">
            <picture name="dot.png" type="png" width="1" height="1" data="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==" />
          </gallery>
          <note index="1" hasfocus="false" showinreport="true" title="Range" text="windy%0D%0Acold" />
          <note index="2" hasfocus="false" showinreport="false" title="Hidden" text="secret" />
          <Measurement index="5" showinreport="true" title="Chrono">
            <charge name="Charge%201" value="0" expanded="true"><shot name="" velocity="800" pressure="0" /></charge>
          </Measurement>
        </appendix>
        """;

    /// <summary>GMP's gmp.tabs prints every tab ticked Show in report in tab order: a note's title and
    /// text, a measurement's tables as result.tabs, a picture tab's pictures (by tab and place, so two tabs may hold
    /// the same name). A shot group tab without a picture is left out; result.tabs is unchanged.</summary>
    [SampleFact]
    public void GmpTabs_PrintsTheTickedTabsInOrder()
    {
        var doc = AppendixFixture.Doc(Samples.First, MarkedXml);
        long gallery = LoadAppendix.Read(doc).OfType<GalleryTab>().First().Id;
        var v = new ReportValues(doc, null, U);
        var tabs = v.Get("gmp", "tabs", null)!;
        Assert.StartsWith("====%%Range%%====\nwindy\\\\\ncold\n\n====%%Range pics%%====\n", tabs);
        Assert.Contains("{{result.picture.dot.png?appendixID=" + gallery + "&group=0}}", tabs);
        Assert.Contains("{{result.picture.picture?appendixID=" + gallery + "&group=2}}", tabs);
        Assert.DoesNotContain("sheet.xls", tabs);
        Assert.DoesNotContain("secret", tabs);
        Assert.DoesNotContain("Hidden pics", tabs);
        Assert.DoesNotContain("Groups", tabs);
        Assert.True(tabs.IndexOf("Range pics", StringComparison.Ordinal) < tabs.IndexOf("====%%Chrono%%====", StringComparison.Ordinal));
        Assert.Contains("|  1  |  800.0 m/s  |", tabs);
        // GRT's own code keeps printing as before
        var grt = v.Get("result", "Tabs", null)!;
        Assert.StartsWith("====Range====\nwindy\\\\\ncold\n====Chrono====\n", grt);
        Assert.DoesNotContain("picture", grt);
        var blocks = DokuParser.Parse(tabs);
        var pics = blocks.OfType<DokuImageBlock>().Select(b => b.Image).ToList();
        Assert.Equal(2, pics.Count);
        Assert.All(pics, p => Assert.Equal((int?)gallery, p.AppendixId));
    }

    /// <summary>Gmp.pictures prints only the Picture tabs ticked Show in report, as gmp.tabs does, without
    /// their notes or measurements.</summary>
    [SampleFact]
    public void GmpPictures_OnlyTheTickedPictureTabs()
    {
        var doc = AppendixFixture.Doc(Samples.First, MarkedXml);
        long gallery = LoadAppendix.Read(doc).OfType<GalleryTab>().First().Id;
        var pics = new ReportValues(doc, null, U).Get("gmp", "pictures", null)!;
        Assert.StartsWith("====%%Range pics%%====\n{{result.picture.dot.png?appendixID=" + gallery + "&group=0}}", pics);
        Assert.Contains("{{result.picture.picture?appendixID=" + gallery + "&group=2}}", pics);
        Assert.DoesNotContain("sheet.xls", pics);
        Assert.DoesNotContain("Hidden pics", pics);
        Assert.DoesNotContain("windy", pics);
        Assert.DoesNotContain("Chrono", pics);
        Assert.DoesNotContain("Groups", pics);
    }

    /// <summary>A Shot group tab ticked Show in report prints its picture with the groups drawn on it
    /// (GMP's appendix.ShotGroup.png by the tab's hidden ID) under its title, in gmp.tabs and gmp.pictures, on its own
    /// box alone: the Picture tab the picture came from may be unticked. A ticked tab without a picture and an
    /// unticked one print nothing; GRT's result.tabs still leaves shot groups out.</summary>
    [SampleFact]
    public void GmpTabs_ShotGroupTab_PrintsItsPicture_OnItsOwnBox()
    {
        const string dot = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";
        var doc = AppendixFixture.Doc(Samples.First, $"""
            <appendix>
              <gallery index="1" hasfocus="false" showinreport="false" title="Pics">
                <picture name="dot.png" type="png" width="1" height="1" data="{dot}" />
              </gallery>
              <shotgroup index="2" hasfocus="true" showinreport="true" title="Shot%20group%3A%20dot.png" zoom="1">
                <picture name="dot.png" type="png" width="1" height="1" data="{dot}" />
                <group name="Group%201"><point x="0.5" y="0.5" /></group>
              </shotgroup>
              <shotgroup index="3" hasfocus="false" showinreport="true" title="Empty" />
              <shotgroup index="4" hasfocus="false" showinreport="false" title="Hidden%20group">
                <picture name="dot.png" type="png" width="1" height="1" data="{dot}" />
              </shotgroup>
            </appendix>
            """);
        var tabs = LoadAppendix.Read(doc).OfType<ShotGroupTab>().ToList();
        Assert.Equal([true, false, true], tabs.Select(t => t.HasPicture));
        long id = tabs[0].Id;
        var v = new ReportValues(doc, null, U);
        var expected = "====%%Shot group: dot.png%%====\n{{appendix.ShotGroup.png?appendixID=" + id + "}}";
        Assert.Equal(expected, v.Get("gmp", "tabs", null));
        Assert.Equal(expected, v.Get("gmp", "pictures", null));
        Assert.Equal("", v.Get("result", "Tabs", null));
        var image = Assert.Single(DokuParser.Parse(expected).OfType<DokuImageBlock>()).Image;
        Assert.Equal(("appendix.ShotGroup.png", (int?)id, (int?)null, (int?)null), (image.Name, image.AppendixId, image.Group, image.Shot));

        // the shot group's box alone: unticking the picture tab was no condition, ticking it adds that tab's own print
        doc.SetShowInReport(0, true);
        var both = v.Get("gmp", "pictures", null)!;
        Assert.StartsWith("====%%Pics%%====\n{{result.picture.dot.png?", both);
        Assert.EndsWith(expected, both);
        doc.SetShowInReport(1, false);
        var pics = v.Get("gmp", "tabs", null)!;
        Assert.StartsWith("====%%Pics%%====\n", pics);
        Assert.DoesNotContain("ShotGroup", pics);
    }

    /// <summary>gmp.tabs("newpage"): a page break between the tabs that print, none before the first or after the
    /// last, and none for a tab that prints nothing. Without the argument the tabs are as before.</summary>
    [SampleFact]
    public void GmpTabs_NewPage_BreaksBetweenTheTabs()
    {
        var doc = AppendixFixture.Doc(Samples.First, """
            <appendix>
              <shotgroup index="1" hasfocus="true" showinreport="true" title="Empty" />
              <note index="2" hasfocus="false" showinreport="true" title="One" text="a" />
              <gallery index="3" hasfocus="false" showinreport="true" title="Files">
                <picture name="sheet.csv" type="csv" width="0" height="0" data="YQ%3D%3D" />
              </gallery>
              <note index="4" hasfocus="false" showinreport="false" title="Hidden" text="secret" />
              <note index="5" hasfocus="false" showinreport="true" title="Two" text="b" />
              <note index="6" hasfocus="false" showinreport="true" title="Three" text="c" />
            </appendix>
            """);
        var v = new ReportValues(doc, null, U);
        var plain = v.Get("gmp", "tabs", null)!;
        Assert.Equal("====%%One%%====\na\n\n====%%Two%%====\nb\n\n====%%Three%%====\nc", plain);
        var broken = v.Get("gmp", "tabs", "newpage")!;
        Assert.Equal(plain.Replace("\n\n", "\n\n~~PrinterPageBreak~~\n\n"), broken);
        Assert.Equal(broken, v.Expand("~~gmp.tabs(\"newpage\")~~"));   // the breaks stay for the parser
        var blocks = DokuParser.Parse(broken);
        Assert.Equal(2, blocks.Count(b => b is DokuPageBreak));
        Assert.IsType<DokuHeading>(blocks[0]);
        Assert.All(blocks.Select((b, i) => (b, i)).Where(x => x.b is DokuPageBreak), x => Assert.IsType<DokuHeading>(blocks[x.i + 1]));
    }

    /// <summary>A Picture tab holding no picture (only other files) prints nothing, not even its title, in
    /// gmp.tabs and gmp.pictures.</summary>
    [SampleFact]
    public void GmpTabs_GalleryWithoutPictures_PrintsNothing()
    {
        var doc = AppendixFixture.Doc(Samples.First, """
            <appendix>
              <gallery index="1" hasfocus="true" showinreport="true" title="Files">
                <picture name="sheet.csv" type="csv" width="0" height="0" data="YQ%3D%3D" />
              </gallery>
              <gallery index="2" hasfocus="false" showinreport="true" title="Nothing" />
            </appendix>
            """);
        Assert.Equal(2, LoadAppendix.Read(doc).OfType<GalleryTab>().Count());
        var v = new ReportValues(doc, null, U);
        Assert.Equal("", v.Get("gmp", "tabs", null));
        Assert.Equal("", v.Get("gmp", "tabs", "newpage"));
        Assert.Equal("", v.Get("gmp", "pictures", null));
    }

    /// <summary>Gmp.notes prints only the notes ticked Show in report, each with its line breaks; result.notes
    /// still prints them all.</summary>
    [SampleFact]
    public void GmpNotes_OnlyTheTickedNotes()
    {
        var doc = AppendixFixture.Doc(Samples.First, MarkedXml);
        var v = new ReportValues(doc, null, U);
        Assert.Equal("windy\\\\\ncold", v.Get("gmp", "notes", null));
        Assert.Equal("windy\r\ncold\nsecret", v.Get("result", "notes", null));
    }

    /// <summary>The designer's Notes item: its label (in the code's argument, escaped) above the ticked notes; no
    /// ticked note prints nothing, not a lone label.</summary>
    [SampleFact]
    public void GmpNotes_Label_OnlyAboveTickedNotes()
    {
        var label = "My \"notes\" ~~x~~ 100%";
        var arg = Uri.EscapeDataString(label);
        var marked = new ReportValues(AppendixFixture.Doc(Samples.First, MarkedXml), null, U);
        Assert.Equal("**" + Grt.App.Reports.ReportDesignMarkup.Literal(label) + "**\n\nwindy\\\\\ncold", marked.Get("gmp", "notes", arg));
        var none = new ReportValues(AppendixFixture.Doc(Samples.First,
            """
            <appendix>
              <note index="1" hasfocus="false" showinreport="false" title="Hidden" text="secret" />
            </appendix>
            """), null, U);
        Assert.Equal("", none.Get("gmp", "notes", arg));
        var design = new ReportDesign { Name = "T", Sections = [new ReportSection { Items = [new ReportItem { Key = "notes", Label = label }] }] };
        var page = none.Expand(Grt.App.Reports.ReportDesignMarkup.Build(design, new Grt.App.Reports.ReportItemCatalog()));
        Assert.DoesNotContain("notes", page);
        Assert.DoesNotContain("**", page);
        Assert.Contains("windy", marked.Expand(Grt.App.Reports.ReportDesignMarkup.Build(design, new Grt.App.Reports.ReportItemCatalog())));
    }

    /// <summary>A ticked tab with a blank title prints its contents without an empty heading.</summary>
    [SampleFact]
    public void GmpTabs_BlankTitle_NoEmptyHeading()
    {
        var doc = AppendixFixture.Doc(Samples.First,
            """
            <appendix>
              <note index="1" hasfocus="false" showinreport="true" title="%20" text="windy" />
            </appendix>
            """);
        Assert.Equal("windy", new ReportValues(doc, null, U).Get("gmp", "tabs", null));
    }

    [SampleFact]
    public void Tabs_Note_KeepsItsLineBreaks()
    {
        var doc = AppendixFixture.Doc(Samples.First,
            """
            <appendix>
              <note index="1" hasfocus="false" showinreport="true" title="Analysis" text="Mode: Ladder&#10;Files: 10" />
            </appendix>
            """);
        var v = new ReportValues(doc, null, U);
        Assert.Equal("====Analysis====\nMode: Ladder\\\\\nFiles: 10", v.Get("result", "Tabs", null));
    }

    static string MeasurementTabs(string? appendixXml = null, UnitSet? units = null)
    {
        var xml = appendixXml ?? AppendixFixture.Xml.Replace("""showinreport="false" title="Imported""", """showinreport="true" title="Imported""");
        var doc = AppendixFixture.Doc(Samples.First, ShotsShown(xml));
        var tabs = new ReportValues(doc, null, units ?? U).Get("result", "Tabs", null)!;
        return tabs[tabs.IndexOf("====Imported Measurement====", StringComparison.Ordinal)..];
    }

    /// <summary>Every charge with Show Shots on, so its shot rows print; Show Summary stays as written.</summary>
    static string ShotsShown(string xml)
    {
        var e = System.Xml.Linq.XElement.Parse(xml);
        foreach (var c in e.Descendants().Where(d => d.Name.LocalName == "charge")) c.SetAttributeValue("expanded", "true");
        return e.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    [SampleFact]
    public void Tabs_Measurement_PrintsGrtsShotTable()
    {
        var charge1 = ResultView.Charge(0.002715074329, U);
        var expected = string.Join("\n",
            "====Imported Measurement====",
            "**%%41.90 gr%%: " + charge1 + "**",
            "",
            "%%first%%",
            "",
            "^  Shot  ^  Velocity  ^  Pressure  ^  Note  ^",
            "|  1  |  807.8 m/s  |    |  %%PF=344.5%%  |",
            "|  2  |  806.9 m/s  |    |    |",
            "|  3  |  809.3 m/s  |    |    |",
            "~~~>",
            "",
            "^    ^  AVG (Average)  ^  SD (standard deviation)  ^  ES (extreme spread)  ^  Minimum  ^  Maximum  ^",
            "^  Velocity  |  808.0 m/s  |  1.2 m/s  |  2.4 m/s  |  806.9 m/s  |  809.3 m/s  |",
            "");
        Assert.StartsWith(expected, MeasurementTabs());
    }

    /// <summary>The table shows the result units the measurement tab shows (its unit click / Change units), not the
    /// system ones: Metric with velocity cycled to ft/s and pressure to psi.</summary>
    [SampleFact]
    public void Tabs_Measurement_UsesTheResultUnits()
    {
        var units = U.With("velocity", UnitCatalog.FootPerSecond).With("pressure", UnitCatalog.Psi);
        var tabs = MeasurementTabs(units: units);
        Assert.Contains("|  2  |  2647.3 ft/s  |    |    |", tabs);
        Assert.Contains("|  1  |  2749.6 ft/s  |  43511 psi  |    |", tabs);
        Assert.Contains("^  Pressure  |  44236.5 psi  |", tabs);
        Assert.DoesNotContain("m/s", tabs);
        Assert.DoesNotContain(" bar", tabs);
    }

    [SampleFact]
    public void Tabs_Measurement_PrintsPressureOnlyWhenMeasured()
    {
        var tabs = MeasurementTabs();
        var second = tabs[tabs.IndexOf("**%%42.30 gr", StringComparison.Ordinal)..];
        Assert.Contains("|  1  |  838.1 m/s  |  3000 bar  |    |", second);
        Assert.Contains("^  Pressure  |  3050.0 bar  |  70.7 bar  |  100.0 bar  |  3000.0 bar  |  3100.0 bar  |", second);
        Assert.DoesNotContain("^  Pressure  |", tabs[..tabs.IndexOf("**%%42.30 gr", StringComparison.Ordinal)]);
        Assert.DoesNotContain(" 0 bar", tabs);
    }

    /// <summary>GRT's report lists every shot: the shot's DokuText reads no excludefromsummary. The stats are the
    /// summary, without the excluded shot.</summary>
    [SampleFact]
    public void Tabs_Measurement_ListsExcludedShots_StatsLeaveThemOut()
    {
        var xml = AppendixFixture.Xml
            .Replace("""showinreport="false" title="Imported""", """showinreport="true" title="Imported""")
            .Replace("""<shot name="" velocity="806.89704" pressure="0" note="" />""", """<shot name="" velocity="806.89704" pressure="0" note="" excludefromsummary="true" />""");
        var tabs = MeasurementTabs(xml);
        Assert.Contains("|  2  |  806.9 m/s  |", tabs);
        Assert.Contains("|  3  |  809.3 m/s  |", tabs);
        Assert.Contains("^  Velocity  |  808.6 m/s  |", tabs);
    }

    [SampleFact]
    public void Tabs_Measurement_LeavesOutAChargeNotShownInReport()
    {
        var xml = AppendixFixture.Xml.Replace("""showinreport="false" title="Imported""", """showinreport="true" title="Imported""");
        var all = MeasurementTabs(xml);
        Assert.Contains("**%%41.90 gr%%", all);
        var hidden = MeasurementTabs(HideFirstCharge(xml));
        Assert.StartsWith("====Imported Measurement====\n**%%42.30 gr", hidden);
        Assert.DoesNotContain("41.90 gr", hidden);
        Assert.DoesNotContain("first", hidden);          // its note
        Assert.DoesNotContain("807.8 m/s", hidden);      // its shots and stats
        Assert.Equal(all[all.IndexOf("**%%42.30 gr", StringComparison.Ordinal)..], hidden["====Imported Measurement====\n".Length..]);
    }

    static string HideFirstCharge(string xml)
    {
        int at = xml.IndexOf("<charge ", StringComparison.OrdinalIgnoreCase);
        Assert.True(at >= 0);
        return xml[..at] + "<charge showinreport=\"false\" " + xml[(at + "<charge ".Length)..];
    }

    const string TrackedXml = """
        <appendix>
          <Note index="1" title="n" />
          <Measurement index="2" title="Imported Measurement" showinreport="true">
            <charge name="Plain" value="0" expanded="true"><shot name="p" velocity="700" /></charge>
            <charge name="Series 1" value="0" expanded="true" menu="V0;V20" menuvalue="V0" menuunit="yard" sourceoptions="%7B%22ShowTrackingDiagram%22%3Afalse%7D">
              <shot name="Shot0001" velocity="800" showtrackdiagraminreport="true"><track time="0" velo="800" dist="0" /></shot>
              <shot name="Shot0002" velocity="801" showtrackdiagraminreport="false"><track time="0" velo="801" dist="0" /></shot>
              <shot name="Shot0003" velocity="802" excludefromsummary="true"><track time="0" velo="802" dist="0" /></shot>
              <shot name="Shot0004" velocity="803" />
            </charge>
          </Measurement>
        </appendix>
        """;

    /// <summary>GRT's shot DokuText: after the shot's row, a row with the tracking diagram of that shot when its
    /// showtrackdiagraminreport is set and it has tracking points; appendixID is the tab's ID, group and shot 0-based.
    /// The series' Show Tracking Diagram and the shot's exclusion do not matter.</summary>
    [SampleFact]
    public void Tabs_Measurement_DiagramRowAfterEachFlaggedShotWithTracks()
    {
        var doc = AppendixFixture.Doc(Samples.First, TrackedXml);
        long id = LoadAppendix.Read(doc).OfType<MeasurementTab>().Single().Id;
        Assert.True(id >= 1);
        var tabs = new ReportValues(doc, null, U).Get("result", "Tabs", null)!;
        string Diagram(int shot) =>
            "|  {{appendix.MeasurementTrackDiagram.png?100%&appendixID=" + id + "&group=1&shot=" + shot + "}}  ||||\n";
        Assert.Contains("|  %%Shot0001%%  |  800.0 m/s  |    |    |\n" + Diagram(0) + "|  %%Shot0002%%", tabs);
        Assert.Contains("|  %%Shot0002%%  |  801.0 m/s  |    |    |\n|  %%Shot0003%%", tabs);   // flag off
        Assert.Contains("|  %%Shot0003%%  |  802.0 m/s  |    |    |\n" + Diagram(2) + "|  %%Shot0004%%", tabs);   // missing = on
        Assert.Contains("|  %%Shot0004%%  |  803.0 m/s  |    |    |\n~~~>\n\n", tabs);   // no tracks
        Assert.Equal(2, tabs.Split("MeasurementTrackDiagram").Length - 1);
    }

    [SampleFact]
    public void Tabs_Measurement_DiagramRowParsesAsAPictureAcrossTheTable()
    {
        var doc = AppendixFixture.Doc(Samples.First, TrackedXml);
        long id = LoadAppendix.Read(doc).OfType<MeasurementTab>().Single().Id;
        var blocks = DokuParser.Parse(new ReportValues(doc, null, U).Get("result", "Tabs", null)!);
        var table = blocks.OfType<DokuTable>().Single(t => t.Cells.Any(c => c.Inlines.OfType<DokuImageRun>().Any() && c.Row == 2));
        Assert.Equal(4, table.Columns);
        var cell = table.Cells.Single(c => c is { Row: 2 });
        Assert.Equal((0, 4), (cell.Column, cell.ColSpan));
        var image = Assert.Single(cell.Inlines.OfType<DokuImageRun>()).Image;
        Assert.Equal(("appendix.MeasurementTrackDiagram.png", (int?)100, (int?)id, (int?)1, (int?)0), (image.Name, image.Percent, image.AppendixId, image.Group, image.Shot));
    }

    [SampleFact]
    public void Tabs_Measurement_LabradarSeriesPrintsTheChosenColumn()
    {
        const string xml = """
            <appendix><Measurement index="1" title="Imported Measurement" showinreport="true">
              <charge name="Series 1" value="0" menu="V0;V20" menuvalue="V20">
                <shot name="Shot0001" velocity="800" pressure="0" V0="800" V20="790.5" />
                <shot name="Shot0002" velocity="810" pressure="0" V0="810" />
              </charge>
            </Measurement></appendix>
            """;
        var tabs = MeasurementTabs(xml);
        Assert.Contains("|  %%Shot0001%%  |  790.5 m/s  |", tabs);
        Assert.Contains("|  %%Shot0002%%  |    |", tabs);
        Assert.DoesNotContain("810.0 m/s", tabs);
    }

    /// <summary>Later GRT versions drop Notes and Measurements from a ladder's report unless the top charge is
    /// selected; ours prints them for every charge.</summary>
    [SampleFact]
    public void Tabs_Ladder_PrintWhicheverChargeIsSelected()
    {
        var xml = AppendixFixture.Xml.Replace("""showinreport="false" title="Imported""", """showinreport="true" title="Imported""");
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), xml);
        var outcome = LadderDriver.Compute(doc.Snapshot(), new Settings());
        Assert.NotEmpty(outcome.Steps);
        foreach (var focus in new[] { 0, 1, outcome.Steps.Count })
        {
            doc.CurveFocusIdx = focus;
            var tabs = new ReportValues(doc, outcome, U).Get("result", "Tabs", null)!;
            Assert.Contains("====My Note====", tabs);
            Assert.Contains("====Imported Measurement====", tabs);
        }
    }

    /// <summary>A blank sheet to fill in by hand: a shot with no velocity prints a blank cell
    /// like pressure, the Note column runs to the right margin, and with nothing measured there are no stats.</summary>
    [SampleFact]
    public void Tabs_Measurement_BlankSheet()
    {
        const string xml = """
            <appendix><Measurement index="1" title="Imported Measurement" showinreport="true">
              <charge name="Charge 1" value="0"><shot name="" velocity="0" pressure="0" /><shot name="" velocity="0" pressure="0" /></charge>
            </Measurement></appendix>
            """;
        var tabs = MeasurementTabs(xml);
        Assert.Contains("|  1  |    |    |    |\n|  2  |    |    |    |\n~~~>\n", tabs);
        Assert.DoesNotContain("m/s", tabs);
        Assert.DoesNotContain("AVG", tabs);
        var shots = DokuParser.Parse(tabs).OfType<DokuTable>().Single();
        Assert.True(shots.StretchLast);
    }

    [SampleFact]
    public void Tabs_Measurement_PartlyMeasured_StatsLeaveOutTheBlankShots()
    {
        const string xml = """
            <appendix><Measurement index="1" title="Imported Measurement" showinreport="true">
              <charge name="Charge 1" value="0"><shot name="" velocity="800" pressure="0" /><shot name="" velocity="0" pressure="0" /></charge>
            </Measurement></appendix>
            """;
        var tabs = MeasurementTabs(xml);
        Assert.Contains("|  2  |    |    |    |", tabs);
        Assert.Contains("^  Velocity  |  800.0 m/s  |  -  |  0.0 m/s  |  800.0 m/s  |  800.0 m/s  |", tabs);
    }

    [SampleFact]
    public void Tabs_Measurement_ParsesAsTables()
    {
        var blocks = DokuParser.Parse(MeasurementTabs());
        Assert.Equal(4, blocks.OfType<DokuTable>().Count());
        var shots = blocks.OfType<DokuTable>().First();
        Assert.Equal((4, 4), (shots.Rows, shots.Columns));
        var pressure = shots.Cells.Single(c => c is { Row: 1, Column: 2 });
        Assert.Equal(1, pressure.ColSpan);
        Assert.All(pressure.Inlines, i => Assert.True(i is DokuText t && t.Text.Trim().Length == 0));
    }
}
