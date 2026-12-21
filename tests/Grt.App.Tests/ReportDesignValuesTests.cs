// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The designed report's values (caliber.*, gun.*, projectile.*, propellant.*, results.*) read as the panels show them.</summary>
public class ReportDesignValuesTests
{
    public static TheoryData<string> UnitSystems => new() { "metric", "imperial" };

    static UnitSet Units(string name) => name == "imperial" ? UnitSet.Imperial : UnitSet.Metric;

    static (LoadDocument Doc, ComputeOutcome Outcome) Load(string path)
    {
        var doc = GrtLoadFile.Open(path);
        return (doc, LadderDriver.Compute(doc.Snapshot(), new Settings()));
    }

    [SampleTheory]
    [MemberData(nameof(UnitSystems))]
    public void Fields_MatchThePanels(string system)
    {
        var u = Units(system);
        var (doc, o) = Load(Samples.First);
        var v = new ReportValues(doc, o, u);
        foreach (var def in FieldCatalog.Groups.SelectMany(g => g.Fields))
        {
            var field = new FieldViewModel(doc, def, () => u);
            var expected = def.Kind switch
            {
                FieldKind.Text => field.Text.Trim() is { Length: > 0 } t ? "%%" + t + "%%" : "",
                FieldKind.Flag => Strings.Get(field.IsChecked ? "Yes" : "No"),
                _ when field.Choices is { } c && !def.ChoicesAreCounts => c[field.ChoiceIndex],   // ladder steps print their number
                _ when def.Name is "cbto" or "bbto" && !(field.BaseValue > 0) => "",
                _ => $"{field.Text} {field.UnitLabel}".Trim(),
            };
            Assert.True(expected == v.Get(def.Section, def.Name, null), $"{def.Section}.{def.Name}: {expected} ≠ {v.Get(def.Section, def.Name, null)}");
        }
    }

    [SampleTheory]
    [MemberData(nameof(UnitSystems))]
    public void Results_MatchTheResultsPanel(string system)
    {
        var u = Units(system);
        var (doc, o) = Load(Samples.First);
        var v = new ReportValues(doc, o, u);
        foreach (var name in ResultValueLists.Names)
        {
            var row = Assert.Single(ResultView.Summary(o.Main, u, name));
            Assert.Equal(row.Value, v.Get("results", name, null));
            if (name != "OptimalBarrelTime") Assert.Equal(row.Label, ResultView.Label(name));   // its label carries the node
        }
    }

    [SampleFact]
    public void Ladder_FollowsTheFocusedStep()
    {
        var (doc, o) = Load(Samples.Load(Samples.Ladder));
        doc.CurveFocusIdx = 2;
        var step = o.Steps.Single(s => s.Index == 1);
        var v = new ReportValues(doc, o, UnitSet.Metric);
        Assert.Equal(Assert.Single(ResultView.Summary(step.Result, UnitSet.Metric, "MaxPressure")).Value, v.Get("results", "MaxPressure", null));
        var mc = new FieldViewModel(doc, FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == "propellant" && f.Name == "mc"),
            () => UnitSet.Metric);
        Assert.Equal($"{mc.ShowBase(step.ChargeKg)} {mc.UnitLabel}", v.Get("propellant", "mc", null));
    }

    [SampleFact]
    public void Decimals_Override()
    {
        var (doc, o) = Load(Samples.First);
        var v = new ReportValues(doc, o, UnitSet.Metric);
        Assert.Equal(o.Main.MaxPressure.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " bar",
            v.Get("results", "MaxPressure", "2"));
        Assert.Matches(@"^\d+\.\d{3} \S", v.Get("caliber", "casevol", "3"));
        Assert.Matches(@"^\d+ ms$", v.Get("results", "MuzzleTime", "0"));
    }

    [SampleFact]
    public void Unknown_IsEmpty()
    {
        var (doc, o) = Load(Samples.First);
        var v = new ReportValues(doc, o, UnitSet.Metric);
        Assert.Equal("", v.Get("caliber", "nosuch", null));
        Assert.Equal("", v.Get("results", "nosuch", null));
        Assert.Equal("", new ReportValues(doc, null, UnitSet.Metric).Get("results", "MaxPressure", null));
    }

    [SampleFact]
    public void SectionQualified_ThroughTheExpander()
    {
        var (doc, o) = Load(Samples.First);
        var v = new ReportValues(doc, o, UnitSet.Metric);
        Assert.Equal(v.Get("projectile", "mname", null), v.Expand("~~projectile.mname~~"));
        Assert.Equal(v.Get("propellant", "mname", null), v.Expand("~~propellant.mname~~"));
        Assert.Equal(v.Get("results", "MaxPressure", "1"), v.Expand("~~results.MaxPressure(\"1\")~~"));
    }
}
