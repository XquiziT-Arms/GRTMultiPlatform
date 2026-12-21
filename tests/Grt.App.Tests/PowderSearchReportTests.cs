// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Parametric powder search's results list as text and HTML (GRT's viasynth_ResultsPage).</summary>
public class PowderSearchReportTests
{
    static readonly SynthTargets Targets = new(P: new(3735, 3700, 3770), V: new(850, 840, 860));

    static readonly SynthReportHeader Header = new("006 test.grtload", "284 Shehane", "Bullet 180, 33.50 mm",
        "7.00 mm", "4.20 cm³", "55.00 mm", "80.00 mm", "300 bar");

    static readonly IReadOnlyList<SynthTolRow> Tolerances =
    [
        SynthTolRow.From("3735", "3700", "3770", "bar"), SynthTolRow.From("850", "840", "860", "m/s"),
        SynthTolRow.From("", "", "", "ms"), SynthTolRow.From("", "", "", "ms"),
        SynthTolRow.From("", "", "", "%"), SynthTolRow.From("", "", "", "%"),
    ];

    /// <summary>In tolerance on pressure, over on velocity, over the caliber max, a press charge and an invalid BLT.</summary>
    static SynthResultItem Hot(string name = "N140", double ps = 500) => Item(name, 0.003, new Result
    {
        MaxPressure = 3735, MuzzleVelocity = 900, MuzzleEnergy = 3500, MuzzleTime = 1.2, BulletLeadTime10Pmax = 0.9,
        LoadRatio = 1.06, z = 0.995, Efficiency = 0.312,
    }, ps);

    static SynthResultItem Item(string name, double kg, Result r, double ps) =>
        new(name, kg, r, PowderSynthesis.Marks(PowderSynthesis.Rounded(r, ps), Targets), [], false, false);

    static PowderSearchReport Report(params SynthResultItem[] items) =>
        new(Header, Tolerances, items, Targets, Ps: 500, PMax: 3700, UnitSet.Metric, "GRTMultiPlatform 9.9.9");

    [Fact]
    public void TolRow_ShowsOnlyNumbersAboveZero_TargetOnlyWithABound()
    {
        Assert.Equal(new SynthTolRow("3735", "3700", "3770", "bar"), SynthTolRow.From(" 3735 ", "3700", "3770", "bar"));
        Assert.Equal(new SynthTolRow("-", "-", "-", "bar"), SynthTolRow.From("3735", "", "0", "bar"));
        Assert.Equal(new SynthTolRow("-", "-", "5", "%"), SynthTolRow.From("abc", "-1", "5", "%"));
    }

    [Fact]
    public void Cells_AreGrtsThirteenColumns()
    {
        var cells = Report().Cells(Hot());
        Assert.Equal(new (string, string)[]
        {
            ("", ""), ("N140", ""), ("3.000", ""), ("106.0", ""), ("3735✔", "ok"), ("▲900", "warning"), ("3500", ""),
            ("99.5", ""), ("31.2", ""), ("1.2000", ""), ("invalid", "warning"), ("-", ""),
            ("ATTENTION OVERPRESSURE!, Warning! Compressed charge! It can cause unexpected pressure spikes!, " +
             "BLT is not valid: the initial pressure is above 10% Pmax, Outside the tolerance", "warning"),
        }, cells);
    }

    [Fact]
    public void Cells_BelowMin_IsADownArrow_NearMaxNote_RecoilInTheEnergyUnit()
    {
        var item = Item("A", 0.003, new Result
        {
            MaxPressure = 3500, MuzzleVelocity = 845, MuzzleEnergy = 3400, MuzzleTime = 1.1, BulletLeadTime10Pmax = 0.8,
            LoadRatio = 0.95, z = 1, Efficiency = 0.3, RecoilEnergy = 12.346,
        }, ps: 300);
        var cells = Report(item).Cells(item);
        Assert.Equal(("▼3500", "warning"), cells[4]);
        Assert.Equal(("845✔", "ok"), cells[5]);
        Assert.Equal(("0.8000", ""), cells[10]);
        Assert.Equal(("12.35", ""), cells[11]);
        Assert.Equal(("The working pressure is near the highest permitted gas pressure!, Outside the tolerance", ""), cells[12]);
    }

    [Fact]
    public void Columns_LeftFirst_CentredMiddle_LastUnpadded()
    {
        Assert.Equal(new[] { "a    bb  c", "ccc  d   eeee" }, PowderSearchReport.Columns([["a", "bb", "c"], ["ccc", "d", "eeee"]]));
        Assert.Equal("  Min.  ", PowderSearchReport.Centre("Min.", 8));
        Assert.Equal(" Target ", PowderSearchReport.Centre("Target", 8));
    }

    [Fact]
    public void Text_HeaderLabelsPaddedPerGroup_ToleranceRows_WarnTitle()
    {
        var lines = Report(Hot()).ToText().Split('\n');
        Assert.Equal("Powder search within set tolerance windows", lines[0]);
        Assert.Equal("GRTMultiPlatform 9.9.9", lines[1]);
        Assert.Contains(" File             | 006 test.grtload", lines);
        Assert.Contains(" Case             | 4.20 cm³, 55.00 mm", lines);
        Assert.Contains(" Initial pressure | 300 bar", lines);
        Assert.Single(lines, l => Regex.IsMatch(l, @"^ Tolerance window +\|  Target    Min\.     Max\.   Unit$"));
        Assert.Single(lines, l => Regex.IsMatch(l, @"^ Maximum pressure +\|   3735     3700     3770   bar$"));
        Assert.Single(lines, l => Regex.IsMatch(l, @"^ Burnt propellant +\|    -        -        -     %$"));
        Assert.Contains("!! WARNING !!", lines);
    }

    [Fact]
    public void Text_Table_TitlesUnitsAndRows()
    {
        var text = Report(Hot("N140"), Hot("Reloder 22")).ToText();
        var lines = text.Split('\n');
        int t = Array.FindIndex(lines, l => l.StartsWith("propellant"));
        Assert.True(t > 0);
        Assert.Matches(@"^propellant\s+mass\s+load ratio\s+pmax\s+v0\s+E0\s+burnt\s+eff\.\s+BT\s+BLT\s+recoil$", lines[t]);
        Assert.Matches(@"^\s+g\s+%\s+bar\s+m/s\s+J\s+%\s+%\s+ms\s+ms\s+J$", lines[t + 1]);
        Assert.StartsWith("N140        3.000", lines[t + 2]);
        Assert.StartsWith("Reloder 22  3.000", lines[t + 3]);
        Assert.EndsWith("  ATTENTION OVERPRESSURE!, Warning! Compressed charge! It can cause unexpected pressure spikes!, " +
            "BLT is not valid: the initial pressure is above 10% Pmax, Outside the tolerance", lines[t + 3]);
        Assert.Equal(lines[t + 2].IndexOf("3735✔"), lines[t + 3].IndexOf("3735✔"));
        Assert.DoesNotContain("{", text);
    }

    [Fact]
    public void Html_FillsEveryPlaceholder_EscapesNames()
    {
        var html = Report(Hot("A & B <x>")).ToHtml();
        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("<title>006 test - Parametric powder search</title>", html);
        Assert.DoesNotMatch(new Regex(@"\{[A-Za-z_][A-Za-z0-9_]*\}"), html);
        Assert.Contains("<th scope=\"col\" class=\"num\" data-sort=\"num\">pmax<span class=\"unit\">bar</span></th>", html);
        Assert.Contains("<th scope=\"col\" class=\"txt\">Warnings, Notes</th>", html);
        Assert.Contains("<td>3770</td>", html);
        Assert.Contains("<tr><td class=\"pic\"></td><td class=\"txt\">A &amp; B &lt;x&gt;</td>", html);
        Assert.Contains("<td class=\"num ok\">3735✔</td>", html);
        Assert.Contains("<td class=\"num warning\">▲900</td>", html);
        Assert.Contains("<td class=\"txt warning\">ATTENTION OVERPRESSURE!", html);
        Assert.EndsWith("</html>\n", html);
    }

    [Fact]
    public void Html_DiagramCell_ThumbnailAndFullSizePicture()
    {
        var sizes = new List<(string, int, int)>();
        var report = Report(Hot("A & B")) with
        {
            Picture = (item, w, h) => { sizes.Add((item.Name, w, h)); return [1, 2, 3]; },
        };
        var html = report.ToHtml();
        Assert.Equal([("A & B", 140, 100), ("A & B", 700, 500)], sizes);
        Assert.Contains("<td class=\"pic\"><figure class=\"thumb\" tabindex=\"0\">" +
            "<img class=\"small\" width=\"140\" height=\"100\" src=\"data:image/png;base64,AQID\" alt=\"Show results diagram\">" +
            "<figcaption><img width=\"700\" height=\"500\" src=\"data:image/png;base64,AQID\" alt=\"\"><br>A &amp; B</figcaption></figure></td>", html);
    }

    [Fact]
    public void Title_IsTheFileBaseAndTheWindowName() =>
        Assert.Equal("006 test - Parametric powder search", Report().Title);
}
