// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Grt.App.Views;
using TestSupport;
using Grt.Core.Report;
using Xunit;

namespace Grt.App.Tests;

public class DokuPageViewTests
{
    static DokuImage Img(int? w = null, int? h = null, int? pct = null) => new("x.png", w, h, pct, DokuAlign.None, "");

    [Theory]
    [InlineData(null, null, 100, 1920, 921.6, 900, 900, 432)]
    [InlineData(400, 400, null, 800, 800, 900, 400, 400)]
    [InlineData(300, null, null, 800, 800, 900, 300, 300)]
    [InlineData(null, null, null, 1920, 921.6, 900, 900, 432)]
    [InlineData(null, null, null, 100, 50, 900, 100, 50)]
    [InlineData(999999, 999999, null, 800, 800, 900, 10000, 10000)]   // a typed ?W never allocates a huge picture
    [InlineData(null, null, 99999, 800, 400, 900, 10000, 5000)]
    public void Fit_Sizes(int? w, int? h, int? pct, double nw, double nh, double page, double ew, double eh)
    {
        var s = ReportImages.Fit(Img(w, h, pct), new Size(nw, nh), page);
        Assert.Equal(ew, s.Width, 3);
        Assert.Equal(eh, s.Height, 3);
    }

    static (Window Win, DokuPageView Page) Shown(string text)
    {
        var page = new DokuPageView();
        var win = new Window { Width = 900, Height = 700, Content = new ScrollViewer { Content = page } };
        win.Show();
        page.Show(DokuParser.Parse(text));
        win.UpdateLayout();
        return (win, page);
    }

    [AvaloniaFact]
    public void Show_HeadingParagraphTableRule()
    {
        var (win, page) = Shown("====== Title ======\ntext **bold**\n\n^ a ^ b ^\n| 1 | 2 |\n----");
        Assert.Equal(4, page.Children.Count);
        Assert.IsAssignableFrom<Grid>(page.Children[2]);
        Assert.Equal(4, ((Grid)page.Children[2]).Children.Count);
        Assert.IsType<Separator>(page.Children[3]);
        win.Close();
    }

    [AvaloniaFact]
    public void Show_LinkRaisesLinkClicked()
    {
        var (win, page) = Shown("[[report:default-full|Detailed]]");
        string? target = null;
        page.LinkClicked += t => target = t;
        var button = page.GetVisualDescendants().OfType<Button>().Single();
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("report:default-full", target);
        win.Close();
    }

    /// <summary>The link, heading shade and cell borders are theme brushes, so a light theme gets its own.</summary>
    [AvaloniaFact]
    public void Show_LinkAndTable_UseTheThemeBrushes()
    {
        var (win, page) = Shown("[[report:default-full|Detailed]]\n\n^ h ^\n| 1 |");
        var link = page.GetVisualDescendants().OfType<Button>().Single().Content as TextBlock;
        Assert.Same(win.FindResource("GrtLink"), link!.Foreground);
        var cells = page.GetVisualDescendants().OfType<Border>().Where(b => b.Parent is Grid).ToList();
        Assert.Same(win.FindResource("GrtDokuTableBorder"), cells[0].BorderBrush);
        Assert.Same(win.FindResource("GrtDokuHeadingBg"), cells[0].Background);
        Assert.Null(cells[1].Background);
        win.Close();
    }

    /// <summary>A page on screen follows View ▸ Text size; the PDF keeps Scale 1.</summary>
    [AvaloniaFact]
    public void Show_Scale_SizesTheTextAndHeadings()
    {
        var page = new DokuPageView { Scale = 1.5 };
        page.Show(DokuParser.Parse("====== Title ======\ntext\n  * item"));
        Assert.Equal(36, ((TextBlock)page.Children[0]).FontSize);
        Assert.Equal(19.5, ((TextBlock)page.Children[1]).FontSize);
        Assert.Equal(19.5, ((StackPanel)page.Children[2]).Children.OfType<TextBlock>().Single().FontSize);
        page.Scale = 1;
        page.Show(DokuParser.Parse("text"));
        Assert.Equal(13, ((TextBlock)page.Children[0]).FontSize);
    }

    [AvaloniaFact]
    public void Show_ImageFromFactory_GetsAlignment()
    {
        var page = new DokuPageView { Images = i => new Border { Width = 10, Height = 10 } };
        page.Show(DokuParser.Parse("{{  x.png?10}}"));
        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Right, Assert.IsType<Border>(Assert.Single(page.Children)).HorizontalAlignment);
    }

    static (Rect Image, Rect Table, double Width) Placed(string text, double width = 900)
    {
        var img = new Border { Width = 100, Height = 100 };
        var page = new DokuPageView { Images = _ => img };
        var win = new Window { Width = 1000, Height = 700, Content = new ScrollViewer
        {
            Content = new Border { Width = width, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Child = page },
        } };
        win.Show();
        page.Show(DokuParser.Parse(text));
        win.UpdateLayout();
        var table = page.GetVisualDescendants().OfType<Grid>().Last(g => g.Children.OfType<Border>().Any(b => b != img));
        Rect Bounds(Control c) => c.TransformToVisual(page) is { } m ? new Rect(c.Bounds.Size).TransformToAABB(m) : default;
        // The grid is arranged no wider than the page; its cells say how wide it really is.
        var cells = table.Children.OfType<Border>().Select(Bounds).ToList();
        var whole = cells.Aggregate(Bounds(table), (a, c) => a.Union(c));
        var r = (Bounds(img), whole, page.Bounds.Width);
        win.Close();
        return r;
    }

    /// <summary>A table cell's text wider than the page wraps inside its cell (a 15-step ladder's
    /// Load steps line) instead of running past the right edge.</summary>
    [AvaloniaFact]
    public void Show_LongCellText_WrapsInsideThePage()
    {
        var steps = string.Join(", ", Enumerable.Range(0, 16).Select(i => (42.9 + 0.4 * i).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " gr"));
        var (_, table, width) = Placed("^ Load Data ^^\n| Caliber | 6.5 Creedmoor |\n| Load steps | " + steps + " |", 400);
        Assert.True(table.Right <= width + 0.5, $"table {table} page {width}");
        var (_, one, _) = Placed("^ Load Data ^^\n| Caliber | 6.5 Creedmoor |\n| Load steps | 42.90 gr |", 400);
        Assert.True(table.Height > one.Height + 10, $"no wrap: {table.Height} vs {one.Height}");
        Assert.True(one.Width < 300, $"a table that fits keeps its natural width: {one}");
    }

    /// <summary>A single word wider than the page (a long file path) breaks inside the cell.</summary>
    [AvaloniaFact]
    public void Show_LongWordInACell_BreaksInsideThePage()
    {
        var path = "C:/GRTMultiPlatform/" + string.Concat(Enumerable.Repeat("Loads/6.5CM/130ELD-M/", 8)) + "x.grtload";
        var (_, table, width) = Placed("^ File: ^ //" + path + "// ^", 400);
        Assert.True(table.Right <= width + 0.5, $"table {table} page {width}");
    }

    /// <summary>When the columns' own text does not fit, the widest gives way first: a label column keeps its width,
    /// and no column gets narrower than its longest word while the page has room for it.</summary>
    [AvaloniaFact]
    public void Show_TooWideColumns_WidestGivesWay_WordsStayWhole()
    {
        const string word = "Pneumonoultramicroscopicsilicovolcanoconiosis";
        var long1 = string.Concat(Enumerable.Repeat("plenty of words that wrap ", 30));
        var (_, table, width) = Placed($"| Label | {word} and a few more words | {long1} |", 500);
        Assert.True(table.Right <= width + 0.5, $"table {table} page {width}");
        var cells = CellWidths($"| Label | {word} and a few more words | {long1} |", 500);
        var natural = CellWidths("| Label |", 500)[0];
        var w = new TextBlock { Text = word, FontSize = 13 };
        w.Measure(Size.Infinity);
        Assert.InRange(cells[0], natural - 0.05, natural + 1);   // "Label" is not squeezed (its longest word rounds up a pixel)
        Assert.True(cells[1] >= w.DesiredSize.Width, $"{cells[1]} < word {w.DesiredSize.Width}");
        Assert.True(cells.Sum() <= 500.5, $"cells {string.Join(",", cells)}");
    }

    /// <summary>GMP's width line sets the columns' widths in percent of the page, the pattern repeating;
    /// * columns share the rest; widths over the page shrink to fit it.</summary>
    [AvaloniaTheory]
    [InlineData("| a | b |\n~~~ 20 30", new[] { 100.0, 150 })]
    [InlineData("| a | b | c | d |\n~~~ 10 40", new[] { 50.0, 200, 50, 200 })]
    [InlineData("| a | b |\n~~~ 20 *", new[] { 100.0, 400 })]
    [InlineData("| a | b | c | d |\n~~~ * 30", new[] { 100.0, 150, 100, 150 })]
    [InlineData("| a | b | c | d |\n~~~ 50 75", new[] { 100.0, 150, 100, 150 })]
    public void Show_WidthLine_SetsTheColumns(string text, double[] expected)
    {
        var cells = CellWidths(text, 500);
        Assert.Equal(expected.Length, cells.Length);
        for (int i = 0; i < cells.Length; i++) Assert.Equal(expected[i], cells[i], 1);
    }

    /// <summary>A long value wraps inside its set column and the table stays inside the page.</summary>
    [AvaloniaFact]
    public void Show_WidthLine_LongValueWrapsInItsColumn()
    {
        var path = "C:/GRTMultiPlatform/" + string.Concat(Enumerable.Repeat("Loads/6.5CM/130ELD-M/ ", 8)) + "x.grtload";
        var text = "| File path | " + path + " |\n| Short | x |\n~~~ 20 50";
        var (_, table, width) = Placed(text, 500);
        Assert.True(table.Right <= width + 0.5, $"table {table} page {width}");
        var cells = CellWidths(text, 500);
        Assert.Equal(250, cells[1], 1);
        var (_, one, _) = Placed("| File path | x |\n~~~ 20 50", 500);
        Assert.True(table.Height > 2 * one.Height, $"no wrap: {table.Height} vs {one.Height}");
    }

    /// <summary>The widths of the first table's cells on a page <paramref name="width"/> wide.</summary>
    static double[] CellWidths(string text, double width)
    {
        var page = new DokuPageView();
        var win = new Window { Width = 1000, Height = 700, Content = new Border
        {
            Width = width, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Child = page,
        } };
        win.Show();
        page.Show(DokuParser.Parse(text));
        win.UpdateLayout();
        var r = ((Grid)page.Children[0]).Children.Select(c => c.Bounds.Width).ToArray();
        win.Close();
        return r;
    }

    const string WideTable = "^ a long heading here ^ another long heading ^\n| 1 | 2 |";

    [AvaloniaFact]
    public void Show_FloatOnANarrowPage_PictureShrinks_TableWhole()
    {
        var (_, natural, _) = Placed(WideTable);
        var (img, table, width) = Placed("{{  x.png?100}}\n" + WideTable, natural.Width + 80);
        Assert.True(img.Width < 100 && img.Width >= 50, $"image {img}");
        Assert.Equal(natural.Width, table.Width, 1);
        Assert.True(table.Right <= img.Left && img.Right <= width + 0.5, $"table {table} image {img} page {width}");
    }

    [AvaloniaFact]
    public void Show_FloatOnAVeryNarrowPage_Stacks()
    {
        var (_, natural, _) = Placed(WideTable);
        var (img, table, w) = Placed("{{  x.png?100}}\n" + WideTable, natural.Width + 20);
        Assert.True(table.Top >= img.Bottom, $"table {table} image {img} page {w}");
        Assert.Equal(100, img.Width, 1);
    }

    [AvaloniaFact]
    public void Show_RightImage_TableBesideIt()
    {
        var (img, table, _) = Placed("{{  x.png?100}}\n^ a ^ b ^\n| 1 | 2 |");
        Assert.Equal(img.Top, table.Top, 1);
        Assert.True(table.Right <= img.Left, $"table {table} image {img}");
    }

    [AvaloniaFact]
    public void Show_LeftImage_TableBesideIt()
    {
        var (img, table, _) = Placed("{{x.png?100  }}\n^ a ^ b ^\n| 1 | 2 |");
        Assert.Equal(img.Top, table.Top, 1);
        Assert.True(img.Right <= table.Left, $"table {table} image {img}");
    }

    [AvaloniaFact]
    public void Show_RightImage_LongTextWrapsBesideIt()
    {
        var img = new Border { Width = 100, Height = 100 };
        var page = new DokuPageView { Images = _ => img };
        var win = new Window { Width = 400, Height = 700, Content = new ScrollViewer { Content = page } };
        win.Show();
        page.Show(DokuParser.Parse("{{  x.png?100}}\n\n" + string.Concat(Enumerable.Repeat("words that wrap ", 40))));
        win.UpdateLayout();
        var text = page.GetVisualDescendants().OfType<TextBlock>().Single();
        Rect Bounds(Control c) => new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(page)!.Value);
        Assert.True(Bounds(text).Right <= Bounds(img).Left && Bounds(img).Width == 100, $"text {Bounds(text)} image {Bounds(img)}");
        win.Close();
    }

    [AvaloniaFact]
    public void Show_UnalignedImage_TableBelow()
    {
        var (img, table, _) = Placed("{{x.png?100}}\n^ a ^ b ^\n| 1 | 2 |");
        Assert.True(table.Top >= img.Bottom, $"table {table} image {img}");
    }

    [AvaloniaFact]
    public void Show_MissingImage_IsSkipped()
    {
        var page = new DokuPageView { Images = _ => null };
        page.Show(DokuParser.Parse("{{x.png}}\n\ntext"));
        Assert.IsType<SelectableTextBlock>(Assert.Single(page.Children));
    }

    [AvaloniaFact]
    public void Show_ReplacesPreviousPage()
    {
        var page = new DokuPageView();
        page.Show(DokuParser.Parse("a\n\nb"));
        page.Show(DokuParser.Parse("c"));
        Assert.Single(page.Children);
    }

    [AvaloniaFact]
    public void Show_PageBreak_IsAZeroHeightMark()
    {
        var page = new DokuPageView();
        var win = new Window { Content = page, Width = 600, Height = 400 };
        win.Show();
        page.Show(DokuParser.Parse("A\n~~PrinterPageBreak~~\nB"));
        win.UpdateLayout();
        Assert.Equal(3, page.Children.Count);
        var mark = Assert.IsType<PageBreakMark>(page.Children[1]);
        Assert.Equal(0, mark.Bounds.Height);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void ReportImages_GalleryPicture_AndUnknown()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var doc = AppendixFixture.Doc(Samples.First);
        var vm = new DocumentViewModel(ws, doc, noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var pic = ReportImages.Create(new DokuImage("result.picture.dot.png", 40, null, null, DokuAlign.None, ""), vm, 900);
        Assert.IsType<Image>(pic);
        Assert.Equal((40.0, 40.0), (pic!.Width, pic.Height));
        Assert.Null(ReportImages.Create(new DokuImage("result.picture.none.png", null, null, null, DokuAlign.None, ""), vm, 900));
        Assert.Null(ReportImages.Create(new DokuImage("logo.png", null, null, null, DokuAlign.None, ""), vm, 900));
        Assert.IsType<CartridgeDrawingView>(ReportImages.Create(new DokuImage("caliber.drawing.png", 400, 400, null, DokuAlign.Right, ""), vm, 900));
    }

    /// <summary>A ticked picture tab's picture is found by tab and place, not by name; another file there, or a
    /// place past the end, prints nothing.</summary>
    [SampleAvaloniaFact]
    public void ReportImages_GalleryPicture_ByTabAndPlace()
    {
        const string png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var doc = AppendixFixture.Doc(Samples.First, $"""
            <appendix>
              <gallery index="1" hasfocus="false" showinreport="true" title="A">
                <picture name="dot.png" type="png" width="1" height="1" data="{png}" />
              </gallery>
              <gallery index="2" hasfocus="false" showinreport="true" title="B">
                <picture name="sheet.xls" type="xls" width="0" height="0" data="AAECAw==" />
                <picture name="dot.png" type="png" width="7" height="3" data="{png}" />
              </gallery>
            </appendix>
            """);
        var vm = new DocumentViewModel(ws, doc, noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        int b = (int)LoadAppendix.Read(doc).OfType<GalleryTab>().Single(t => t.Title == "B").Id;
        DokuImage At(int group) => new("result.picture.dot.png", null, null, null, DokuAlign.None, "") { AppendixId = b, Group = group };
        var pic = Assert.IsType<Image>(ReportImages.Create(At(1), vm, 900));
        Assert.Equal(7.0 / 3, pic.Width / pic.Height, 3);   // tab B's picture, not tab A's
        Assert.Null(ReportImages.Create(At(0), vm, 900));
        Assert.Null(ReportImages.Create(At(2), vm, 900));
    }

    [SampleAvaloniaFact]
    public void ReportImages_TrackDiagram_ByAppendixGroupAndShot()
    {
        const string xml = """
            <appendix>
              <Note index="1" title="n" />
              <Measurement index="5" title="M">
                <charge name="Plain" value="0"><shot name="s" velocity="800" /></charge>
                <charge name="Series 1" value="0" menu="V0;V20" menuvalue="V20" menuunit="yard">
                  <shot name="Shot0001" velocity="800"><track time="0" velo="800" dist="0" /><track time="1" velo="795" dist="1" /></shot>
                  <shot name="Shot0002" velocity="801"><track time="0" velo="801" dist="0" /></shot>
                </charge>
              </Measurement>
            </appendix>
            """;
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var vm = new DocumentViewModel(ws, AppendixFixture.Doc(Samples.First, xml), noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        DokuImage Img(int? appendix, int? group, int? shot) =>
            new("appendix.MeasurementTrackDiagram.png", null, null, null, DokuAlign.None, "") { AppendixId = appendix, Group = group, Shot = shot };

        // GRT's ReportImage: appendixID is the tab's ID; group and shot are 0-based and required
        var tabs = LoadAppendix.Read(vm.Document);
        int id = (int)tabs.OfType<MeasurementTab>().Single().Id, note = (int)tabs.OfType<NoteTab>().Single().Id;
        Assert.NotEqual(5, id);   // so matching the tab's index instead would fail
        var d = Assert.IsType<TrackDiagram>(ReportImages.Create(Img(id, 1, 1), vm, 960, print: true));
        Assert.True(d.Print);
        Assert.Equal(1, d.Picture!.Highlight);
        Assert.Equal(2, d.Picture.Tracks.Count);
        Assert.Equal("yard", d.Picture.MenuUnit);
        Assert.Equal((960.0, 960 * 0.48), (d.Width, d.Height));   // 1920 wide natively, capped at the page
        Assert.Equal(0, ((TrackDiagram)ReportImages.Create(Img(id, 1, 0), vm, 960)!).Picture!.Highlight);
        Assert.Null(ReportImages.Create(Img(id, 1, null), vm, 960));    // no shot
        Assert.Null(ReportImages.Create(Img(id, 1, 2), vm, 960));       // no such shot
        Assert.Null(ReportImages.Create(Img(id, 1, -1), vm, 960));
        Assert.Null(ReportImages.Create(Img(id, null, 0), vm, 960));    // no group
        Assert.Null(ReportImages.Create(Img(id, -1, 0), vm, 960));
        Assert.Null(ReportImages.Create(Img(id, 0, 0), vm, 960));       // group 0 has no tracks
        Assert.Null(ReportImages.Create(Img(id, 2, 0), vm, 960));       // no such group
        Assert.Null(ReportImages.Create(Img(5, 1, 0), vm, 960));        // the tab's index is not its ID
        Assert.Null(ReportImages.Create(Img(note, 1, 0), vm, 960));     // a note
        Assert.Null(ReportImages.Create(Img(null, 1, 0), vm, 960));
        Assert.Equal(UnitCatalog.MetrePerSecond, d.Picture.Velocity);
        // the result velocity unit the measurement tab shows, not the system one
        ws.SetUnits(UnitSet.Metric.With("velocity", UnitCatalog.FootPerSecond));
        Assert.Equal(UnitCatalog.FootPerSecond, ((TrackDiagram)ReportImages.Create(Img(id, 1, 0), vm, 960)!).Picture!.Velocity);
    }

    /// <summary>Appendix.ShotGroup.png prints the Shot group tab named by appendixID: its picture at
    /// the picture's size capped at the page, drawn by the tab's own calculator (so it shows what the tab shows), with
    /// the shots on it. Nothing for a tab without a picture, another kind of tab, the tab's index or no ID.</summary>
    [SampleAvaloniaFact]
    public void ReportImages_ShotGroup_ByAppendixId_DrawsTheTabsPicture()
    {
        var target = Convert.ToBase64String(ShotGroupViewModelTests.Target(1000, 800));
        var xml = $"""
            <appendix>
              <gallery index="1" hasfocus="false" showinreport="false" title="Pics">
                <picture name="dot.png" type="png" width="1" height="1" data="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==" />
              </gallery>
              <shotgroup index="5" hasfocus="true" showinreport="true" title="Shot%20group%3A%20target.png" zoom="1" pointSize="6.5">
                <picture name="target.png" type="png" width="1000" height="800" data="{target}" />
                <group name="Group%201" showPointCaption="false"><point x="0.5" y="0.5" /><point x="0.6" y="0.5" /><point x="0.5" y="0.6" /></group>
              </shotgroup>
              <shotgroup index="6" hasfocus="false" showinreport="true" title="Empty" />
            </appendix>
            """;
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var vm = new DocumentViewModel(ws, AppendixFixture.Doc(Samples.First, xml), noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        DokuImage Img(int? appendix) => new("appendix.ShotGroup.png", null, null, null, DokuAlign.None, "") { AppendixId = appendix };
        var tabs = LoadAppendix.Read(vm.Document);
        int id = (int)tabs.OfType<ShotGroupTab>().Single(t => t.HasPicture).Id, empty = (int)tabs.OfType<ShotGroupTab>().Single(t => !t.HasPicture).Id;
        int gallery = (int)tabs.OfType<GalleryTab>().Single().Id;
        Assert.NotEqual(5, id);

        var print = Assert.IsType<ShotGroupPrint>(ReportImages.Create(Img(id), vm, 900, print: true));
        Assert.Equal((900.0, 720.0), (print.Width, print.Height));   // 1000 × 800 natively, capped at the page
        Assert.Same(vm.AppendixTabs.OfType<ShotGroupTabViewModel>().Single(t => t.Id == id).Calc, print.Calc);
        Assert.Null(ReportImages.Create(Img(empty), vm, 900));
        Assert.Null(ReportImages.Create(Img(gallery), vm, 900));
        Assert.Null(ReportImages.Create(Img(5), vm, 900));
        Assert.Null(ReportImages.Create(Img(null), vm, 900));

        // drawn: inside the first shot the target's white under the group's 55 % green; beside the shots the white target
        var win = new Window { Content = print, Width = 900, Height = 720, SizeToContent = SizeToContent.Manual };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Assert.Equal(0.9, print.Zoom, 6);
        using (var frame = win.CaptureRenderedFrame()!)
        {
            double scale = frame.PixelSize.Width / win.Bounds.Width;
            var shot = Pixel(frame, 450 * scale, 360 * scale);
            Assert.True(shot.G > 200 && shot.R < 160 && shot.B < 160, shot.ToString());
            var paper = Pixel(frame, 450 * scale, 100 * scale);
            Assert.True(paper.R > 240 && paper.G > 240 && paper.B > 240, paper.ToString());
        }
        win.Close();
    }

    static Color Pixel(Avalonia.Media.Imaging.WriteableBitmap frame, double x, double y)
    {
        var buf = new byte[4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(buf, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { frame.CopyPixels(new PixelRect((int)x, (int)y, 1, 1), handle.AddrOfPinnedObject(), 4, 4); }
        finally { handle.Free(); }
        return frame.Format == Avalonia.Platform.PixelFormat.Bgra8888 ? Color.FromRgb(buf[2], buf[1], buf[0]) : Color.FromRgb(buf[0], buf[1], buf[2]);
    }
}
