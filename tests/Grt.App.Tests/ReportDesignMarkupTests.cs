// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.Reports;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A report design turned into report markup, and that markup filled for a load.</summary>
public class ReportDesignMarkupTests
{
    static readonly ReportItemCatalog Catalog = new();

    static ReportDesign Design(int columns, params ReportItem[] items) =>
        new() { Name = "T", Sections = [new ReportSection { Heading = "Load", Columns = columns, Items = items.ToList() }] };

    static ReportItem I(string key, string? label = null, int? decimals = null) => new() { Key = key, Label = label, Decimals = decimals };

    static string Cell(DokuTable t, int row, int col) =>
        string.Concat(t.Cells.Single(c => c.Row == row && c.Column == col).Inlines.OfType<DokuText>().Select(x => x.Text)).Trim();

    [Fact]
    public void Section_IsAHeadingAndAFullWidthTable()
    {
        var text = ReportDesignMarkup.Build(Design(2, I("field:caliber.casevol"), I("result:MaxPressure"), I("field:gun.xe")), Catalog);
        Assert.StartsWith("===== %%Load%% =====\n", text);
        Assert.Contains("| %%" + Strings.Get("Field_caliber_casevol") + "%%  | ~~caliber.casevol~~  | %%" + Strings.Get("Result_MaxPressure")
            + "%%  | ~~results.MaxPressure~~  |\n", text);
        var blocks = DokuParser.Parse(text);
        Assert.Equal(2, Assert.IsType<DokuHeading>(blocks[0]).Level);
        var table = Assert.IsType<DokuTable>(blocks[1]);
        Assert.True(table.FullWidth);
        Assert.Equal(4, table.Columns);
        Assert.Equal(2, table.Rows);
        Assert.Equal(4, table.Cells.Count(c => c.Row == 1));   // the short last row is padded, not spanned
    }

    /// <summary>A section ticked "Start on a new page" begins with a page break of its own.</summary>
    [Fact]
    public void NewPage_PutsAPageBreakBeforeTheSection()
    {
        var design = new ReportDesign
        {
            Name = "T",
            Sections =
            [
                new ReportSection { Heading = "One", Items = [I("result:MaxPressure")] },
                new ReportSection { Heading = "Two", NewPage = true, Items = [I("result:MaxPressure")] },
            ],
        };
        var text = ReportDesignMarkup.Build(design, Catalog);
        Assert.Contains("~~PrinterPageBreak~~\n\n===== %%Two%% =====\n", text);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "PrinterPageBreak"));
        var blocks = DokuParser.Parse(text);
        var at = blocks.ToList().FindIndex(b => b is DokuPageBreak);
        Assert.Equal("Two", string.Concat(Assert.IsType<DokuHeading>(blocks[at + 1]).Inlines.OfType<DokuText>().Select(t => t.Text)).Trim());
        Assert.DoesNotContain("PrinterPageBreak", ReportDesignMarkup.Build(Design(1, I("result:MaxPressure")), Catalog));
    }

    /// <summary>An item ticked "Start on a new page" ends the values before it and starts a new page; the
    /// values after it carry on in the same section's layout.</summary>
    [Fact]
    public void ItemNewPage_PutsAPageBreakBeforeTheItem()
    {
        var second = I("result:Factors");
        second.NewPage = true;
        var text = ReportDesignMarkup.Build(Design(1, I("result:MaxPressure"), second), Catalog);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "PrinterPageBreak"));
        var pressure = text.IndexOf("results.MaxPressure", StringComparison.Ordinal);
        var brk = text.IndexOf("~~PrinterPageBreak~~", StringComparison.Ordinal);
        var factors = text.IndexOf("results.Factors", StringComparison.Ordinal);
        Assert.True(pressure < brk && brk < factors);
        var blocks = DokuParser.Parse(text);
        var at = blocks.ToList().FindIndex(b => b is DokuPageBreak);
        Assert.IsType<DokuTable>(blocks[at - 1]);
        Assert.IsType<DokuTable>(blocks[at + 1]);
    }

    /// <summary>A break on a value the catalog doesn't know is skipped with it.</summary>
    [Fact]
    public void ItemNewPage_OnAnUnknownItem_AddsNoBreak()
    {
        var unknown = I("result:NoSuchValue");
        unknown.NewPage = true;
        Assert.DoesNotContain("PrinterPageBreak", ReportDesignMarkup.Build(Design(1, I("result:MaxPressure"), unknown), Catalog));
    }

    /// <summary>The marked tabs' "Start each tab on a new page" goes to gmp.tabs as its argument; off, and on any other
    /// item, the markup is as before.</summary>
    [Fact]
    public void EachTabNewPage_GoesToGmpTabs()
    {
        var tabs = I("tabs:marked");
        Assert.Contains("\n~~gmp.tabs~~\n\n", ReportDesignMarkup.Build(Design(1, tabs), Catalog));
        tabs.EachTabNewPage = true;
        var text = ReportDesignMarkup.Build(Design(1, tabs), Catalog);
        Assert.Contains("\n~~gmp.tabs(\"newpage\")~~\n\n", text);
        Assert.DoesNotContain("PrinterPageBreak", text);   // the breaks go between the tabs, filled in with them
        var pictures = I("pictures:marked");
        pictures.EachTabNewPage = true;
        Assert.Contains("\n~~gmp.pictures~~\n\n", ReportDesignMarkup.Build(Design(1, pictures), Catalog));
    }

    [Fact]
    public void LabelAndDecimals_Override()
    {
        var text = ReportDesignMarkup.Build(Design(1, I("result:MaxPressure", "Pmax", 2), I("result:Factors", decimals: 3), I("file:name", decimals: 1)), Catalog);
        Assert.Contains("| %%Pmax%%  | ~~results.MaxPressure(\"2\")~~  |", text);
        Assert.Contains("~~results.Factors~~", text);   // no decimals for a pair of values
        Assert.Contains("%%~~file.name~~%%", text);
    }

    /// <summary>GRT's worked-out guided seating depth sits in the projectile group after the seating depth.</summary>
    [Fact]
    public void Catalog_OffersGuidedSeatingDepth_AfterSeatingDepth()
    {
        var keys = Catalog.Items.Select(i => i.Key).ToList();
        Assert.Equal(keys.IndexOf("field:projectile.gdepth") + 1, keys.IndexOf("work:gdepthc"));
        Assert.Equal("Guided seating depth", Catalog.Find("work:gdepthc")!.Label);
        var text = ReportDesignMarkup.Build(Design(1, I("work:gdepthc"), I("work:gdepthc", decimals: 3)), Catalog);
        Assert.Contains("| ~~work.gdepthc~~  |", text);
        Assert.Contains("| ~~work.gdepthc(\"0.000\")~~  |", text);
    }

    /// <summary>Effective case volume is in the caliber group, after the cartridge length as in the panel.</summary>
    [Fact]
    public void Catalog_OffersEffCaseVolume_AfterCartridgeLength()
    {
        var keys = Catalog.Items.Select(i => i.Key).ToList();
        Assert.Equal(keys.IndexOf("field:caliber.oal") + 1, keys.IndexOf("work:Vb"));
        Assert.Equal("Effective case volume", Catalog.Find("work:Vb")!.Label);
        var text = ReportDesignMarkup.Build(Design(1, I("work:Vb"), I("work:Vb", decimals: 3)), Catalog);
        Assert.Contains("| ~~work.Vb~~  |", text);
        Assert.Contains("| ~~work.Vb(\"0.000\")~~  |", text);
    }

    /// <summary>The marked tabs print the marked pictures already, so the picker offers neither "pictures
    /// marked" nor pictures by name; designs that have them still print them.</summary>
    [Fact]
    public void Catalog_OffersNoPictureItems_ButEarlierDesignsStillPrintThem()
    {
        Assert.DoesNotContain(Catalog.Items, i => i.Key.Equals("pictures:marked", StringComparison.OrdinalIgnoreCase));
        var def = Catalog.Find("Pictures:Marked")!;
        Assert.Equal("Pictures", def.Group);
        Assert.Equal("Pictures marked Show in report", def.Label);
        Assert.Equal(ReportItemKind.Tabs, def.Kind);
        Assert.DoesNotContain(Catalog.Items, i => i.Key.StartsWith("picture:", StringComparison.OrdinalIgnoreCase));
        var text = ReportDesignMarkup.Build(Design(1, I("pictures:marked"), I("picture:My shot.jpg")), Catalog);
        Assert.Contains("\n~~gmp.pictures~~\n\n", text);
        Assert.Contains("{{result.picture.My shot.jpg}}", text);
    }

    [Fact]
    public void UnknownItems_AreSkipped()
    {
        var text = ReportDesignMarkup.Build(Design(1, I("future:thing"), I("field:caliber.nosuch"), I("field:caliber.oal")), Catalog);
        Assert.DoesNotContain("future", text);
        Assert.DoesNotContain("nosuch", text);
        Assert.Contains("~~caliber.oal~~", text);
    }

    [Fact]
    public void ImagesAndNotes_StandAlone()
    {
        var text = ReportDesignMarkup.Build(Design(2, I("field:caliber.oal"), I("image:drawing"), I("notes"), I("picture:My shot.jpg")), Catalog);
        var blocks = DokuParser.Parse(text);
        Assert.IsType<DokuTable>(blocks[1]);
        Assert.Equal("caliber.drawing.png", Assert.IsType<DokuImageBlock>(blocks[2]).Image.Name);
        Assert.Contains("~~gmp.notes(\"" + Uri.EscapeDataString(Strings.Get("Rd_Notes")) + "\")~~", text);
        Assert.Contains("{{result.picture.My shot.jpg}}", text);
    }

    /// <summary>The notes item prints only ticked notes and the tabs item every ticked tab, by GMP's own codes;
    /// the tabs item brings its own headings, so no label line.</summary>
    [Fact]
    public void NotesAndMarkedTabs_UseGmpCodes()
    {
        var text = ReportDesignMarkup.Build(Design(1, I("notes"), I("tabs:marked")), Catalog);
        // the label goes in the code: gmp.notes prints it only above ticked notes
        Assert.Contains("~~gmp.notes(\"" + Uri.EscapeDataString(Strings.Get("Rd_Notes")) + "\")~~\n\n", text);
        Assert.DoesNotContain("**", text);
        Assert.Contains("\n~~gmp.tabs~~\n\n", text);
        Assert.DoesNotContain(Strings.Get("Rd_MarkedTabs"), text);
        Assert.DoesNotContain("result.notes", text);
        Assert.DoesNotContain("result.tabs", text);
    }

    /// <summary>A section's label and value widths, percent of the page, go on GMP's width line after
    /// its table; automatic is *; both automatic is the plain full-width line.</summary>
    [Theory]
    [InlineData(20, 30, "~~~ 20 30")]
    [InlineData(15, null, "~~~ 15 *")]
    [InlineData(null, 40, "~~~ * 40")]
    [InlineData(null, null, "~~~")]
    public void Widths_GoOnTheWidthLine(int? label, int? value, string line)
    {
        var d = Design(2, I("field:caliber.oal"), I("field:caliber.casevol"), I("image:drawing"), I("field:gun.xe"));
        d.Sections[0].LabelWidth = label;
        d.Sections[0].ValueWidth = value;
        var text = ReportDesignMarkup.Build(d, Catalog);
        Assert.Equal(2, text.Split("\n" + line + "\n").Length - 1);   // both tables of the section
        var tables = DokuParser.Parse(text).OfType<DokuTable>().ToList();
        Assert.Equal(2, tables.Count);
        Assert.All(tables, t =>
        {
            Assert.True(t.FullWidth);
            if (label == null && value == null) Assert.Null(t.ColumnWidths);
            else Assert.Equal(new[] { label, value }, t.ColumnWidths);
        });
    }

    [Theory]
    [InlineData("a ~~file.name~~ b")]
    [InlineData("a%%%b|c")]
    [InlineData("50% ~ 60%")]
    [InlineData("x~~")]
    [InlineData("**bold** [[link]] | cell")]
    public void UserText_PrintsAsWritten(string text)
    {
        var d = Design(1, I("field:caliber.oal", text));
        d.Sections[0].Heading = text;
        var expanded = PragmaExpander.Expand(ReportDesignMarkup.Build(d, Catalog), (_, _, _) => "VALUE");
        var blocks = DokuParser.Parse(expanded);
        text = text.Replace("%%%", "%");   // %% can't be printed: it becomes %
        Assert.Equal(text, string.Concat(Assert.IsType<DokuHeading>(blocks[0]).Inlines.OfType<DokuText>().Select(t => t.Text)).Trim());
        var table = Assert.IsType<DokuTable>(blocks[1]);
        Assert.Equal(2, table.Columns);
        Assert.Equal(text, Cell(table, 0, 0));
        Assert.Equal("VALUE", Cell(table, 0, 1));
    }

    [Fact]
    public void EmptyHeading_HasNoHeadingLine()
    {
        var d = Design(1, I("field:caliber.oal"));
        d.Sections[0].Heading = " ";
        Assert.StartsWith("| ", ReportDesignMarkup.Build(d, Catalog));
    }

    [Fact]
    public void Catalog_HasEveryGroup()
    {
        var groups = Catalog.Items.Select(i => i.Group).Distinct().ToList();
        Assert.Equal(new[] { "Caliber", "Gun", "Projectile", "Propellant", "Results", "File", "Tabs", "Images", "Text" }, groups);
        Assert.Equal(ReportItemKind.Tabs, Catalog.Find("tabs:marked")!.Kind);
        Assert.All(Catalog.Items, i => Assert.False(string.IsNullOrWhiteSpace(i.Label)));
        Assert.Equal(Catalog.Items.Count, Catalog.Items.Select(i => i.Key).Distinct().Count());
        Assert.NotNull(Catalog.Find("picture:anything.png"));
        Assert.Null(Catalog.Find("picture:a|b"));
    }

    [Fact]
    public void BuiltIn_KnowsAllItsKeys()
    {
        foreach (var item in ReportDesigns.BuiltIn().Sections.SelectMany(s => s.Items))
            Assert.True(Catalog.Find(item.Key) != null, item.Key);
    }

    /// <summary>The anti-goal: the built-in design, filled for a load, shows the panels' values.</summary>
    [SampleFact]
    public void BuiltIn_Filled_ShowsThePanelsValues()
    {
        var u = UnitSet.Imperial;
        var doc = GrtLoadFile.Open(Samples.Load(Samples.Ladder));
        var o = LadderDriver.Compute(doc.Snapshot(), new Settings());
        doc.CurveFocusIdx = 2;
        var step = o.Steps.Single(s => s.Index == 1);
        var blocks = DokuParser.Parse(new ReportValues(doc, o, u).Expand(ReportDesignMarkup.Build(ReportDesigns.BuiltIn(), new ReportItemCatalog())));
        var cells = blocks.OfType<DokuTable>().SelectMany(t => Enumerable.Range(0, t.Rows).SelectMany(r =>
            Enumerable.Range(0, t.Columns / 2).Select(c => (Label: Cell(t, r, 2 * c), Value: Cell(t, r, 2 * c + 1))))).ToList();
        string Value(string label) => cells.First(c => c.Label == label).Value;

        Assert.Equal(Assert.Single(ResultView.Summary(step.Result, u, "MaxPressure")).Value, Value(Strings.Get("Result_MaxPressure")));
        Assert.Equal(Assert.Single(ResultView.Summary(step.Result, u, "MuzzleVelocity")).Value, Value(Strings.Get("Result_MuzzleVelocity")));
        var oal = new FieldViewModel(doc, FieldCatalog.Groups[0].Fields.Single(f => f.Name == "oal"), () => u);
        Assert.Equal($"{oal.Text} {oal.UnitLabel}", Value(Strings.Get("Field_caliber_oal")));
        // the focused step's charge underlined and bold in the load steps
        Assert.Contains(blocks.OfType<DokuTable>().SelectMany(t => t.Cells).SelectMany(c => c.Inlines).OfType<DokuText>(),
            t => t.Style == (InlineStyle.Bold | InlineStyle.Underline) && t.Text == ResultView.Charge(step.ChargeKg, u));
    }
}
