// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Skia.Helpers;
using SkiaSharp;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The report as a PDF: GRT's page look, page splits, light colours.</summary>
public sealed class ReportPdfTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    public void Dispose() { _ws.Dispose(); _noDb.Dispose(); }

    static readonly ReportPages Pages = new(Path.Combine(AppContext.BaseDirectory, "doku"), "en");
    static readonly DateTime At = new(2026, 10, 14, 15, 30, 0);

    DocumentViewModel Vm(string path) => new(_ws, GrtLoadFile.Open(path), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());

    static async Task<string> Pdf(IReadOnlyList<DokuBlock> blocks, bool metric = true, Func<DokuImage, double, bool, Control?>? images = null)
    {
        using var ms = new MemoryStream();
        await ReportPdf.WriteAsync(ms, blocks, ReportPageSetup.For(metric, At), images);
        return Encoding.Latin1.GetString(ms.ToArray());
    }

    static int PageCount(string pdf) => Regex.Matches(pdf, @"/Type\s*/Page\b").Count;

    static DokuTable LongTable(int rows, int spanAt = -1)
    {
        var cells = new List<DokuTableCell>();
        for (int r = 0; r < rows; r++)
        {
            if (r == spanAt + 1) continue;   // covered by the span above
            cells.Add(new DokuTableCell(r, 0, r == spanAt ? 2 : 1, 1, false, DokuAlign.Left, [new DokuText("row " + r, InlineStyle.None)]));
        }
        return new DokuTable(rows, 1, true, cells);
    }

    [SampleAvaloniaFact]
    public async Task DefaultFull_IsAPdf()
    {
        var doc = Vm(Samples.Load(Samples.Ladder));
        var report = new ReportViewModel(doc, Pages);
        report.Navigate("report:default-full");
        var pdf = await Pdf(report.Blocks, images: (i, w, print) => ReportImages.Create(i, doc, w, print));
        Assert.StartsWith("%PDF", pdf);
        Assert.True(PageCount(pdf) >= 1);
    }

    [AvaloniaTheory]
    [InlineData(true, "595 842")]
    [InlineData(false, "612 792")]
    public async Task PaperSize_FollowsTheUnits(bool metric, string size)
    {
        var pdf = await Pdf(DokuParser.Parse("Hello"), metric);
        Assert.Matches(@"/MediaBox\s*\[\s*0\s+0\s+" + size.Replace(" ", @"\s+") + @"\s*\]", pdf);
    }

    [AvaloniaFact]
    public async Task PageBreak_GivesTwoPages() =>
        Assert.Equal(2, PageCount(await Pdf(DokuParser.Parse("A\n~~PrinterPageBreak~~\nB"))));

    /// <summary>A designed section ticked "Start on a new page" starts a new PDF page; ticked on the first
    /// section it adds no blank page.</summary>
    [AvaloniaTheory]
    [InlineData(false, true, 2)]
    [InlineData(true, false, 1)]
    [InlineData(false, false, 1)]
    public async Task DesignedSection_NewPage(bool first, bool second, int pages)
    {
        var design = new ReportDesign
        {
            Name = "T",
            Sections =
            [
                new ReportSection { Heading = "One", NewPage = first, Items = [new ReportItem { Key = ReportItem.TextKey, Label = "A", Text = "a" }] },
                new ReportSection { Heading = "Two", NewPage = second, Items = [new ReportItem { Key = ReportItem.TextKey, Label = "B", Text = "b" }] },
            ],
        };
        var markup = Grt.App.Reports.ReportDesignMarkup.Build(design, new Grt.App.Reports.ReportItemCatalog());
        Assert.Equal(pages, PageCount(await Pdf(DokuParser.Parse(markup))));
    }

    /// <summary>gmp.tabs("newpage") prints each marked tab on its own PDF page, with no blank page before the first.</summary>
    [SampleAvaloniaFact]
    public async Task MarkedTabs_EachOnANewPage()
    {
        var doc = AppendixFixture.Doc(Samples.First, """
            <appendix>
              <note index="1" hasfocus="true" showinreport="true" title="One" text="a" />
              <note index="2" hasfocus="false" showinreport="true" title="Two" text="b" />
              <note index="3" hasfocus="false" showinreport="true" title="Three" text="c" />
            </appendix>
            """);
        var v = new ReportValues(doc, null, UnitSet.Metric);
        Assert.Equal(1, PageCount(await Pdf(DokuParser.Parse(v.Get("gmp", "tabs", null)!))));
        Assert.Equal(3, PageCount(await Pdf(DokuParser.Parse(v.Get("gmp", "tabs", "newpage")!))));
    }

    [AvaloniaFact]
    public void LongTable_SplitsOnARowBoundary()
    {
        var setup = ReportPageSetup.For(true, At);
        // Measure a row first, then put the spanning cell (rows k and k+1) where the first page would end, so that its
        // inner boundary (top of row k+1) is the last row boundary that fits: a cut there would go through the span.
        double rowHeight, gridTop;
        var probe = ReportPdf.Layout([LongTable(120, spanAt: 500)], setup, null);
        try
        {
            var g = probe.Page.Children.OfType<Grid>().Single();
            rowHeight = g.RowDefinitions[0].ActualHeight;
            gridTop = g.Bounds.Y;
        }
        finally { probe.Host.Close(); }
        // A spanning cell shares its height between its two rows (half each), so the table is one row shorter there:
        // the inner boundary lands at k * rowHeight + rowHeight / 2, which is the last boundary that fits.
        int k = (int)Math.Floor((setup.LayoutHeight - gridTop - rowHeight / 2) / rowHeight);

        var col = ReportPdf.Layout([LongTable(120, spanAt: k)], setup, null);
        try
        {
            var grid = col.Page.Children.OfType<Grid>().Single();
            double spanTop = grid.Bounds.Y + grid.RowDefinitions.Take(k).Sum(r => r.ActualHeight);
            double inner = grid.Bounds.Y + grid.RowDefinitions.Take(k + 1).Sum(r => r.ActualHeight);
            double spanBottom = grid.Bounds.Y + grid.RowDefinitions.Take(k + 2).Sum(r => r.ActualHeight);
            Assert.True(inner <= setup.LayoutHeight && spanBottom > setup.LayoutHeight, $"straddle: rowH {rowHeight} gridTop {gridTop} k {k} top {spanTop} inner {inner} bottom {spanBottom} LH {setup.LayoutHeight} rows {grid.RowDefinitions[k].ActualHeight}/{grid.RowDefinitions[k + 1].ActualHeight}");

            var slices = Pagination.Paginate(col.Cuts, col.Forced, col.Height, setup.LayoutHeight);
            Assert.True(slices.Count >= 2);
            Assert.True(Math.Abs(slices[0].Bottom - spanTop) < 0.01 || Math.Abs(slices[0].Bottom - spanBottom) < 0.01,
                $"first page ends at {slices[0].Bottom}, inside the span {spanTop}..{spanBottom}");
            foreach (var s in slices.SkipLast(1))
            {
                Assert.Contains(col.Cuts, c => Math.Abs(c - s.Bottom) < 0.01);
                Assert.True(Math.Abs(s.Bottom - inner) > 0.01, "cut through the spanning cell");
            }
        }
        finally { col.Host.Close(); }
    }

    /// <summary>With 15 loading ladder steps the Load steps line is wider than the page; every line of the
    /// printed report stays inside the right margin, the long line wrapping in its cell.</summary>
    [SampleAvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FifteenStepLadder_EveryLineInsideTheMargin(bool metric)
    {
        _ws.SetUnits(metric ? UnitSet.Metric : UnitSet.Imperial);
        var doc = new DocumentViewModel(_ws, _ws.Open(FifteenSteps()), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (doc.Outcome == null && DateTime.UtcNow < deadline) await Task.Delay(20);
        Assert.Equal(15, doc.Outcome!.Steps.Count + 1);
        var report = new ReportViewModel(doc, Pages);
        report.Navigate("report:default-full");
        var setup = ReportPageSetup.For(metric, At);
        var col = ReportPdf.Layout(report.Blocks, setup, (i, w, print) => ReportImages.Create(i, doc, w, print));
        try
        {
            var texts = col.Page.GetVisualDescendants().OfType<TextBlock>().ToList();
            var steps = texts.Single(t => Plain(t).Count(c => c == ',') >= 14);
            foreach (var t in texts)
            {
                var r = new Rect(t.Bounds.Size).TransformToAABB(t.TransformToVisual(col.Page)!.Value);
                Assert.True(r.Right <= setup.LayoutWidth + 1, $"'{Plain(t)}' ends at {r.Right}, page {setup.LayoutWidth}");
            }
            var label = texts.First(t => Plain(t).Trim() == "Ladder steps");
            Assert.True(steps.DesiredSize.Height > 1.5 * label.DesiredSize.Height, $"the steps line did not wrap: {steps.DesiredSize} vs {label.DesiredSize}");
            Assert.All(texts.Where(t => Plain(t).Trim() is "Seating depth" or "Projectile length" or "Case volume"),
                t => Assert.Equal(label.DesiredSize.Height, t.DesiredSize.Height));   // the labels stay on one line
        }
        finally { col.Host.Close(); }
    }

    /// <summary>The full report's drawing is set at 360 wide; at a large text size the printed column is narrower (at
    /// 300 % about 167): on paper it shrinks to the page width, keeping its shape, instead of running past the right margin.</summary>
    [SampleAvaloniaTheory]
    [InlineData(100)]
    [InlineData(85)]
    [InlineData(150)]
    [InlineData(300)]
    public async Task DefaultReport_PicturesStayInsideTheMargin(int textSize)
    {
        var doc = new DocumentViewModel(_ws, _ws.Open(FifteenSteps()), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (doc.Outcome == null && DateTime.UtcNow < deadline) await Task.Delay(20);
        var report = new ReportViewModel(doc, Pages);
        report.Navigate("report:default-full");
        var setup = ReportPageSetup.For(false, At, textSize);
        var col = ReportPdf.Layout(report.Blocks, setup, (i, w, print) => ReportImages.Create(i, doc, w, print));
        try
        {
            var pictures = col.Page.GetVisualDescendants().OfType<Control>().Where(c => c is ChartView or CartridgeDrawingView).ToList();
            Assert.Equal(2, pictures.Count);
            foreach (var c in pictures)
            {
                var r = new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(col.Page)!.Value);
                Assert.True(r.Right <= setup.LayoutWidth + 1, $"{c.GetType().Name} ends at {r.Right}, page {setup.LayoutWidth}");
                Assert.Equal(c is ChartView ? 0.48 : 1, c.Bounds.Height / c.Bounds.Width, 2);   // the shape is kept
            }
        }
        finally { col.Host.Close(); }
    }

    /// <summary>A chart at 100 % inside a table cell (a measurement tab's tracking chart spans its table): on paper the
    /// table, padding and lines included, still ends inside the right margin.</summary>
    [AvaloniaTheory]
    [InlineData(45)]
    [InlineData(85)]
    [InlineData(100)]
    public void ChartInATableCell_StaysInsideTheMargin(int textSize)
    {
        var blocks = DokuParser.Parse("^ Shot ^ Speed ^ Spread ^\n| 1 | 2900 | 0.5 |\n|  {{result.diagramcurves.png?100%}}|||\n");
        var setup = ReportPageSetup.For(false, At, textSize);
        var col = ReportPdf.Layout(blocks, setup, (i, w, print) => new Border { Background = Brushes.Gray, Width = ReportImages.Fit(i, new Size(1920, 921.6), w).Width, Height = 100 });
        try
        {
            foreach (var c in col.Page.GetVisualDescendants().OfType<Control>().Where(c => c is Border or Grid))
            {
                var r = new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(col.Page)!.Value);
                Assert.True(r.Right <= setup.LayoutWidth + 1, $"{c.GetType().Name} ends at {r.Right}, page {setup.LayoutWidth}");
            }
        }
        finally { col.Host.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(600, 288, 500, 500, 240)]
    [InlineData(400, 400, 500, 400, 400)]
    public void FitToPaper_ShrinksOnlyWhatIsTooWide(double w, double h, double page, double ew, double eh)
    {
        var c = ReportPdf.FitToPaper(new Border { Width = w, Height = h }, page)!;
        Assert.Equal(ew, c.Width, 3);
        Assert.Equal(eh, c.Height, 3);
    }

    /// <summary>Visual check: with GRT_CAPTURE_DIR set, writes the printed pages of the 15-step
    /// ladder's detailed report (imperial) as PNGs.</summary>
    [AvaloniaFact]
    public async Task Capture_FifteenStepLadderPage_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        _ws.SetUnits(UnitSet.Imperial);
        var doc = new DocumentViewModel(_ws, _ws.Open(FifteenSteps()), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (doc.Outcome == null && DateTime.UtcNow < deadline) await Task.Delay(20);
        var report = new ReportViewModel(doc, Pages);
        report.Navigate("report:default-full");
        using var printed = await ReportPdf.RenderAsync(report.Blocks, ReportPageSetup.For(false, At),
            (i, w, print) => ReportImages.Create(i, doc, w, print));
        const float scale = 2;
        for (int i = 0; i < printed.Count; i++)
        {
            using var bitmap = new SKBitmap((int)(printed.PageWidth * scale), (int)(printed.PageHeight * scale));
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.White);
                canvas.Scale(scale);
                canvas.DrawPicture(printed.Pages[i]);
            }
            using var png = File.Create(Path.Combine(dir, $"fifteen-step-report-page{i + 1}.png"));
            bitmap.Encode(png, SKEncodedImageFormat.Png, 100);
        }
    }

    static string Plain(TextBlock t) => t.Text ?? string.Concat(t.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text) ?? []);

    /// <summary>The ladder sample saved with 15 loading ladder steps, in a temp file.</summary>
    static string FifteenSteps()
    {
        var path = Path.Combine(Path.GetTempPath(), "grt-test-" + Guid.NewGuid().ToString("N") + ".grtload");
        File.WriteAllText(path, File.ReadAllText(Samples.Load(Samples.Ladder))
            .Replace("name=\"laddercnt\" value=\"5\"", "name=\"laddercnt\" value=\"15\""));
        return path;
    }

    /// <summary>Wrapped table rows still split between pages on a row boundary.</summary>
    [AvaloniaFact]
    public async Task WrappedRows_StillSplitOnRowBoundaries()
    {
        var text = string.Concat(Enumerable.Repeat("a long cell text that has to wrap ", 12));
        var cells = new List<DokuTableCell>();
        for (int r = 0; r < 40; r++)
        {
            cells.Add(new DokuTableCell(r, 0, 1, 1, true, DokuAlign.Left, [new DokuText("row " + r, InlineStyle.None)]));
            cells.Add(new DokuTableCell(r, 1, 1, 1, false, DokuAlign.Left, [new DokuText(text, InlineStyle.None)]));
        }
        var setup = ReportPageSetup.For(true, At);
        var col = ReportPdf.Layout([new DokuTable(40, 2, false, cells)], setup, null);
        try
        {
            var grid = col.Page.Children.OfType<Grid>().Single();
            double right = grid.Children.Max(c => grid.Bounds.X + c.Bounds.Right);
            Assert.True(right <= setup.LayoutWidth + 1, $"cells end at {right}, page {setup.LayoutWidth}");
            var rows = grid.RowDefinitions.Select(r => r.ActualHeight).ToList();
            var slices = Pagination.Paginate(col.Cuts, col.Forced, col.Height, setup.LayoutHeight);
            Assert.True(slices.Count >= 2);
            var bounds = Enumerable.Range(1, rows.Count).Select(k => grid.Bounds.Y + rows.Take(k).Sum()).ToList();
            foreach (var s in slices.SkipLast(1))
                Assert.Contains(bounds, b => Math.Abs(b - s.Bottom) < 0.01);
        }
        finally { col.Host.Close(); }
        Assert.True(PageCount(await Pdf([new DokuTable(40, 2, false, cells)])) >= 2);
    }

    /// <summary>A page never ends right after a heading: the heading goes over with what it heads.</summary>
    [AvaloniaFact]
    public void Heading_StaysWithTheNextBlock()
    {
        static DokuParagraph Para(string t) => new([new DokuText(t, InlineStyle.None)]);
        var setup = ReportPageSetup.For(true, At);
        var blocks = Enumerable.Range(0, 60).Select(i => (DokuBlock)Para("filler line " + i))
            .Prepend(new DokuHeading(2, [new DokuText("First", InlineStyle.None)])).ToList();
        blocks.Insert(30, new DokuHeading(2, [new DokuText("Middle", InlineStyle.None)]));
        var col = ReportPdf.Layout(blocks, setup, null);
        try
        {
            var headings = col.Page.Children.OfType<TextBlock>().Where(t => t.FontWeight == FontWeight.Bold).ToList();
            Assert.Equal(2, headings.Count);
            Assert.All(headings, h => Assert.DoesNotContain(col.Cuts, c => Math.Abs(c - h.Bounds.Bottom) < 0.01));
            Assert.Contains(col.Cuts, c => c > headings[1].Bounds.Bottom);   // the blocks after it still allow a cut
        }
        finally { col.Host.Close(); }
    }

    /// <summary>A StretchLast table keeps its first column at its own width, gives the middle ones at least a seventh
    /// of the page and runs the last to the right margin (a blank measurement sheet).</summary>
    [AvaloniaFact]
    public void StretchLastTable_LastColumnRunsToTheRightMargin()
    {
        var cell = (int r, int c) => new DokuTableCell(r, c, 1, 1, r == 0, DokuAlign.Center, [new DokuText(r == 0 ? "Head" : "", InlineStyle.None)]);
        var cells = Enumerable.Range(0, 3).SelectMany(r => Enumerable.Range(0, 4).Select(c => cell(r, c))).ToList();
        var setup = ReportPageSetup.For(true, At);
        var col = ReportPdf.Layout([new DokuTable(3, 4, false, cells) { StretchLast = true }], setup, null);
        try
        {
            var grid = col.Page.Children.OfType<Grid>().Single();
            var widths = grid.ColumnDefinitions.Select(c => c.ActualWidth).ToList();
            Assert.True(Math.Abs(grid.Bounds.Right - setup.LayoutWidth) < 1, $"table ends at {grid.Bounds.Right}, page {setup.LayoutWidth}");
            Assert.True(widths[0] < setup.LayoutWidth / 4, $"first column {widths[0]}");
            // the middle columns (Velocity, Pressure) get room to write a reading in: a seventh of the page
            Assert.True(widths[1] >= setup.LayoutWidth / 7 - 0.5 && widths[2] >= setup.LayoutWidth / 7 - 0.5, $"middle {widths[1]}, {widths[2]}");
            Assert.True(widths[3] > widths[1] * 1.5, $"last column {widths[3]}");
        }
        finally { col.Host.Close(); }
    }

    /// <summary>The column is laid out with no screen scale; a 0.5 px border must not round away to nothing.</summary>
    [AvaloniaFact]
    public async Task TableCellEdges_ArePainted()
    {
        var cell = (int r, int c) => new DokuTableCell(r, c, 1, 1, false, DokuAlign.Left, [new DokuText($"c{r}{c}", InlineStyle.None)]);
        var table = new DokuTable(2, 2, false, [cell(0, 0), cell(0, 1), cell(1, 0), cell(1, 1)]);
        var col = ReportPdf.Layout([table], ReportPageSetup.For(true, At), null);
        try
        {
            using var bmp = new SKBitmap((int)col.Page.Bounds.Width + 20, (int)col.Height + 20);
            using (var canvas = new SKCanvas(bmp))
            {
                canvas.Clear(SKColors.White);
                await DrawingContextHelper.RenderAsync(canvas, (Visual)col.Host.Content!);
            }
            var grid = col.Page.Children.OfType<Grid>().Single();
            var first = grid.Children.OfType<Border>().First();
            int midY = (int)(grid.Bounds.Y + first.Bounds.Center.Y);
            int edgeX = (int)Math.Round(grid.Bounds.X + first.Bounds.Right);
            bool ink = false;
            for (int x = edgeX - 2; x <= edgeX + 1; x++)
                if (bmp.GetPixel(x, midY) is var p && p.Red < 240) ink = true;
            Assert.True(ink, "no grid line painted on the cell edge");
        }
        finally { col.Host.Close(); }
    }

    [SampleAvaloniaFact]
    public async Task NoResults_StillWritesAPdf()
    {
        var doc = Vm(Samples.First);   // straight after opening: no compute has finished yet
        var report = new ReportViewModel(doc, Pages);
        report.Navigate("report:default-full");
        Assert.StartsWith("%PDF", await Pdf(report.Blocks, images: (i, w, print) => ReportImages.Create(i, doc, w, print)));
    }

    [AvaloniaFact]
    public void DarkApp_ColumnIsLight()
    {
        Assert.Equal(ThemeVariant.Dark, Avalonia.Application.Current!.ActualThemeVariant);
        var col = ReportPdf.Layout(DokuParser.Parse("Some text"), ReportPageSetup.For(true, At), null);
        try
        {
            Assert.Equal(ThemeVariant.Light, col.Host.ActualThemeVariant);
            var tb = col.Page.GetVisualDescendants().OfType<TextBlock>().First();
            var c = Assert.IsAssignableFrom<ISolidColorBrush>(tb.Foreground).Color;
            Assert.True(c.R < 100 && c.G < 100 && c.B < 100, $"text colour {c}");
        }
        finally { col.Host.Close(); }
    }

    [Fact]
    public void Setup_A4AndLetter()
    {
        var a4 = ReportPageSetup.For(true, At);
        Assert.Equal((595d, 842d), (a4.PageWidth, a4.PageHeight));
        Assert.Equal(0.85, a4.Scale);   // GRT's default text size, 85 %
        Assert.Equal((595 - 112) / 0.85, a4.LayoutWidth, 3);
        var letter = ReportPageSetup.For(false, At);
        Assert.Equal((612d, 792d), (letter.PageWidth, letter.PageHeight));
        Assert.StartsWith("GRTMultiPlatform ", a4.Header);
        Assert.Equal("Page 3", a4.PageLabel(3));
    }

    /// <summary>The paper is the computer's (GRT printed on the printer's paper): Letter in the US whatever the load's
    /// units, A4 in metric regions. Report and Help both use it (the report followed the load's units).</summary>
    [Theory]
    [InlineData("US", 612d, 792d)]
    [InlineData("DE", 595d, 842d)]
    public void Setup_ForThisComputer_FollowsTheRegion(string region, double width, double height)
    {
        var setup = ReportPageSetup.ForThisComputer(At, 85, new System.Globalization.RegionInfo(region));
        Assert.Equal((width, height), (setup.PageWidth, setup.PageHeight));
        Assert.Equal(0.85, setup.Scale);
    }

    [Fact]
    public void Setup_TextSizeIsTheScale()
    {
        var big = ReportPageSetup.For(true, At, 150);
        Assert.Equal(1.5, big.Scale);
        Assert.Equal((595 - 112) / 1.5, big.LayoutWidth, 3);
        Assert.Equal((842 - 112) / 1.5, big.LayoutHeight, 3);
    }

    /// <summary>Bigger text reflows onto more pages; the preview's pages are the PDF's pages.</summary>
    // Code review: the hidden layout page frees its decoded pictures once the pages are recorded; the pages keep them.
    [AvaloniaFact]
    public async Task Render_FreesTheLayoutPictures_AndThePagesStillShowThem()
    {
        var made = new List<Image>();
        Control? Picture(DokuImage i, double w, bool print)
        {
            using var red = new SKBitmap(100, 100);
            red.Erase(SKColors.Red);
            using var data = red.Encode(SKEncodedImageFormat.Png, 100);
            var image = new Image { Source = new Avalonia.Media.Imaging.Bitmap(data.AsStream()), Width = 100, Height = 100 };
            made.Add(image);
            return image;
        }
        var blocks = new DokuBlock[] { new DokuImageBlock(new DokuImage("red.png", 100, 100, null, DokuAlign.None, "")) };
        using var printed = await ReportPdf.RenderAsync(blocks, ReportPageSetup.For(true, At), Picture);
        Assert.NotEmpty(made);
        Assert.All(made, i => Assert.Null(i.Source));
        using var bmp = new SKBitmap(595, 842);
        using (var canvas = new SKCanvas(bmp)) { canvas.Clear(SKColors.White); canvas.DrawPicture(printed.Pages[0]); }
        Assert.Contains(bmp.Pixels, c => c.Red > 200 && c.Green < 60 && c.Blue < 60);
    }

    [AvaloniaFact]
    public async Task TextSize_ChangesThePageCount_PreviewMatchesThePdf()
    {
        var blocks = new DokuBlock[] { LongTable(150) };
        using var small = await ReportPdf.RenderAsync(blocks, ReportPageSetup.For(true, At, 40), null);
        using var large = await ReportPdf.RenderAsync(blocks, ReportPageSetup.For(true, At, 200), null);
        Assert.True(large.Count > small.Count * 3, $"{small.Count} pages at 40 %, {large.Count} at 200 %");
        Assert.Equal((40, 200), (small.TextSize, large.TextSize));
        Assert.Equal((595d, 842d), (large.PageWidth, large.PageHeight));
        Assert.All(large.Pages, p => Assert.Equal(new SKRect(0, 0, 595, 842), p.CullRect));

        using var ms = new MemoryStream();
        large.WritePdf(ms);
        Assert.Equal(large.Count, PageCount(Encoding.Latin1.GetString(ms.ToArray())));
        using var again = new MemoryStream();
        Assert.Equal(large.Count, await ReportPdf.WriteAsync(again, blocks, ReportPageSetup.For(true, At, 200)));
    }

    /// <summary>A page picture is the printed page: the column drawn into the margins at the text size, with the
    /// header and the page number.</summary>
    [AvaloniaFact]
    public async Task PagePicture_HasInkInsideTheMargins_Only()
    {
        using var r = await ReportPdf.RenderAsync(DokuParser.Parse("Some text on the page"), ReportPageSetup.For(true, At), null);
        var page = Assert.Single(r.Pages);
        using var bmp = new SKBitmap(595, 842);
        using (var c = new SKCanvas(bmp)) { c.Clear(SKColors.White); c.DrawPicture(page); }
        bool Ink(int x0, int y0, int x1, int y1)
        {
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    if (bmp.GetPixel(x, y).Red < 200) return true;
            return false;
        }
        Assert.True(Ink(56, 56, 539, 120), "no body text");
        Assert.True(Ink(56, 15, 300, 30), "no header");
        Assert.True(Ink(400, 800, 539, 830), "no page number");
        Assert.True(Ink(56, 800, 300, 830), "no copyright footer");
        Assert.False(Ink(0, 0, 50, 842), "ink in the left margin");
    }

    /// <summary>Every printed page carries our copyright line at the bottom left (the page number stays at the right).</summary>
    [Fact]
    public void Setup_FooterIsOurCopyright() =>
        Assert.Equal("GRTMultiPlatform © XquiziT Arms", ReportPageSetup.For(true, At).Footer);

    /// <summary>The PDF says who made it: author, creator (the app and build), producer.</summary>
    [AvaloniaFact]
    public async Task Pdf_HasAuthorCreatorProducer()
    {
        var pdf = await Pdf(DokuParser.Parse("Hello"));   // a PDF string escapes its parentheses
        Assert.Matches(@"/Author\s*\(XquiziT Arms\)", pdf);
        Assert.Matches(@"/Creator\s*\(" + Regex.Escape(BuildInfo.WindowTitle.Replace("(", @"\(").Replace(")", @"\)")) + @"\)", pdf);
        Assert.Matches(@"/Producer\s*\(GRTMultiPlatform\)", pdf);
    }

    /// <summary>The text size scales what is drawn, not only where the pages break: the same line is twice as wide at 100 % as at 50 %.</summary>
    [AvaloniaFact]
    public async Task PagePicture_DrawsAtTheTextSize()
    {
        async Task<int> TextWidth(int size)
        {
            using var r = await ReportPdf.RenderAsync(DokuParser.Parse("Some text on the page"), ReportPageSetup.For(true, At, size), null);
            using var bmp = new SKBitmap(595, 842);
            using (var c = new SKCanvas(bmp)) { c.Clear(SKColors.White); c.DrawPicture(r.Pages[0]); }
            int right = 0;
            for (int y = 56; y < 200; y++)
                for (int x = 56; x < 539; x++)
                    if (bmp.GetPixel(x, y).Red < 200) right = Math.Max(right, x);
            return right - 56;
        }
        int half = await TextWidth(50), full = await TextWidth(100);
        Assert.InRange(full / (double)half, 1.8, 2.2);
    }

    /// <summary>The header and footer text is drawn in a face that has its letters: a CJK date or page label falls back
    /// from the default face (which lacks them) to one the system has.</summary>
    [Fact]
    public void HeaderFace_FallsBackForLettersTheDefaultLacks()
    {
        Assert.Same(SKTypeface.Default, ReportPdf.FaceFor("Page 1 of 2"));
        const string cjk = "第 1 页";
        if (SKTypeface.Default.ContainsGlyphs(cjk) || SKFontManager.Default.MatchCharacter('第') is null) return;   // nothing to fall back to
        Assert.True(ReportPdf.FaceFor(cjk).ContainsGlyphs(cjk));
        Assert.Same(SKTypeface.Default, ReportPdf.FaceFor("\ud800"));   // a lone surrogate is no letter
    }
}
