// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using TestSupport;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>The report window on the pages shipped with the app (doku/ is copied to the test output).</summary>
public sealed class ReportWindowTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    public void Dispose() { _ws.Dispose(); _noDb.Dispose(); }

    static readonly ReportPages Pages = new(Path.Combine(AppContext.BaseDirectory, "doku"), "en");

    DocumentViewModel Vm(LoadDocument doc) =>
        new(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());

    DocumentViewModel Plain() => Vm(GrtLoadFile.Open(Samples.First));

    [SampleAvaloniaFact]
    public void Opens_OnStartPage()
    {
        var vm = new ReportViewModel(Plain(), Pages);
        Assert.Equal(ReportPages.StartId, vm.CurrentId);
        Assert.Contains(vm.Blocks, b => b is DokuParagraph or DokuList);
        Assert.False(vm.CanGoBack);
    }

    [SampleAvaloniaFact]
    public void Link_GoesToDefaultFull_BackAndHome()
    {
        var vm = new ReportViewModel(Plain(), Pages);
        vm.Navigate("report:default-full");
        Assert.Equal("report:default-full", vm.CurrentId);
        Assert.Contains(vm.Blocks, b => b is DokuTable);
        vm.BackCommand.Execute(null);
        Assert.Equal(ReportPages.StartId, vm.CurrentId);
        Assert.True(vm.CanGoForward);
        vm.ForwardCommand.Execute(null);
        Assert.Equal("report:default-full", vm.CurrentId);
        vm.HomeCommand.Execute(null);
        Assert.Equal(ReportPages.StartId, vm.CurrentId);
    }

    [SampleAvaloniaFact]
    public void MissingPage_ShowsMessage()
    {
        var vm = new ReportViewModel(Plain(), Pages);
        vm.Navigate("doku:no-such-page");
        var p = Assert.IsType<DokuParagraph>(Assert.Single(vm.Blocks));
        Assert.Equal("Page not found: doku:no-such-page", ((DokuText)p.Inlines[0]).Text);
        Assert.True(vm.CanGoBack);
    }

    [SampleAvaloniaFact]
    public void TemplateNote_IsTheStartPage()
    {
        var doc = AppendixFixture.Doc(Samples.First,
            """<appendix><note index="1" hasfocus="false" showinreport="false" title="T" reporttemplate="true" text="My page ~~file.Caption~~" /></appendix>""");
        var vm = new ReportViewModel(Vm(doc), Pages);
        Assert.Equal(ReportPages.CustomId, vm.CurrentId);
        var text = string.Concat(Assert.IsType<DokuParagraph>(Assert.Single(vm.Blocks)).Inlines.OfType<DokuText>().Select(t => t.Text));
        Assert.Equal("My page " + doc.Caption, text);
    }

    [SampleAvaloniaFact]
    public void ToolbarLabels_AreNotClipped()
    {
        var win = new ReportWindow { DataContext = new ReportViewModel(Plain(), Pages) };
        win.Show();
        win.UpdateLayout();
        HelpWindowTests.AssertToolbarLabelsFit(win);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void LongParagraphs_WrapToTheWindow()
    {
        var vm = new ReportViewModel(Plain(), Pages);
        var win = new ReportWindow { DataContext = vm };
        win.Show();
        vm.Navigate("doku:start");
        win.UpdateLayout();
        var scroller = win.FindControl<ScrollViewer>("Scroller")!;
        Assert.All(win.Page.GetVisualDescendants().OfType<TextBlock>(),
            t => Assert.True(t.TranslatePoint(new Avalonia.Point(t.Bounds.Width, 0), scroller)!.Value.X <= scroller.Viewport.Width + 0.5,
                $"\"{t.Text}\" ends past the window"));
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Window_ShowsPage_LinkNavigates_ImagesHaveSize()
    {
        var vm = new ReportViewModel(Plain(), Pages);
        var win = new ReportWindow { DataContext = vm };
        win.Show();
        win.UpdateLayout();
        var link = win.Page.GetVisualDescendants().OfType<Button>().First(b => (string?)b.Tag == "report:default-full");
        link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        win.UpdateLayout();
        Assert.Equal("report:default-full", vm.CurrentId);
        var drawing = win.Page.GetVisualDescendants().OfType<CartridgeDrawingView>().Single();
        Assert.True(drawing.Bounds.Width > 0 && drawing.Bounds.Height > 0);
        Assert.Contains(win.Page.GetVisualDescendants().OfType<ChartView>(), c => c.Bounds.Width > 0);
        win.Close();
    }

    /// <summary>The pictures follow the window's width: narrowing the window shrinks the 100 % diagram to it.</summary>
    [SampleAvaloniaFact]
    public async Task Images_FollowTheWindowWidth()
    {
        var vm = new ReportViewModel(Plain(), Pages);
        var win = new ReportWindow { DataContext = vm, Width = 1400, Height = 800 };
        win.Show();
        vm.Navigate("report:default-full");
        var scroller = win.FindControl<ScrollViewer>("Scroller")!;
        double ChartWidth() => win.Page.GetVisualDescendants().OfType<ChartView>().First().Width;
        async Task Settle()
        {
            win.UpdateLayout();
            await Task.Delay(400);   // the window has stopped changing width
            win.UpdateLayout();
        }
        await Settle();
        Assert.Equal(scroller.Viewport.Width - 32, ChartWidth(), 1);
        win.Width = 600;
        await Settle();
        Assert.Equal(scroller.Viewport.Width - 32, ChartWidth(), 1);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void ScrollOffset_KeptOnRefresh_ResetOnNavigation()
    {
        var vm = new ReportViewModel(Plain(), Pages);
        var win = new ReportWindow { DataContext = vm, Height = 150 };
        win.Show();
        vm.Navigate("report:default-full");
        win.UpdateLayout();
        var scroller = win.FindControl<ScrollViewer>("Scroller")!;
        Assert.True(scroller.Extent.Height > scroller.Viewport.Height);
        scroller.Offset = new Avalonia.Vector(0, 40);
        win.UpdateLayout();
        vm.Refresh();
        win.UpdateLayout();
        Assert.Equal(40, scroller.Offset.Y);
        vm.HomeCommand.Execute(null);
        win.UpdateLayout();
        Assert.Equal(0, scroller.Offset.Y);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void OpenReport_IsOwnedByTheMainWindow()
    {
        using var vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => Avalonia.Threading.Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        _ws.Open(Samples.Load(Samples.Ladder));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (vm.Selected == null && DateTime.UtcNow < deadline)
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.OpenReport();
        Assert.NotNull(w.Report);
        Assert.Same(w, w.Report!.Owner);
        w.Report.Close();
        w.Close();
    }

    static string Pmax(ReportViewModel r) => string.Join("|", r.Blocks.OfType<DokuTable>().SelectMany(x => x.Cells)
        .Select(c => string.Concat(c.Inlines.OfType<DokuText>().Select(i => i.Text)).Trim()));

    [SampleAvaloniaFact]
    public async Task Report_FollowsANewComputeWithoutRefresh()
    {
        var doc = _ws.Open(Samples.First);
        var dvm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var report = new ReportViewModel(dvm, Pages);
        report.Navigate("report:default-full");
        static async Task Curves(DocumentViewModel d, Action trigger)
        {
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void On(object? _, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(d.Curves)) done.TrySetResult(); }
            d.PropertyChanged += On;
            trigger();
            await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
            d.PropertyChanged -= On;
        }
        string Expected() => new ReportValues(dvm.Document, dvm.Outcome, dvm.Units).Get("result", "MaxPressure", "-#")!;
        // opened before the first compute: filled in when it arrives. Outcome shows (workspace state) a moment before
        // Curves is set and the report redraws, so wait for the report itself rather than for Outcome alone, and for
        // Curves: the compute is applied to the end, so its last change cannot be taken for the edit's.
        for (var t = DateTime.UtcNow; (dvm.Outcome == null || dvm.Curves.Count == 0 || !Pmax(report).Split('|').Contains(Expected()))
             && DateTime.UtcNow - t < TimeSpan.FromSeconds(10);)
            await Task.Delay(10);
        Assert.Contains(Expected(), Pmax(report).Split('|'));
        var first = Expected();
        var mc = dvm.Groups.Single(g => g.Def.Section == "propellant").Fields.Single(f => f.Def.Name == "mc");
        await Curves(dvm, () => mc.Text = (double.Parse(mc.Text, System.Globalization.CultureInfo.InvariantCulture) * 1.05)
            .ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.NotEqual(first, Expected());
        Assert.Contains(Expected(), Pmax(report).Split('|'));
    }

    [SampleAvaloniaFact]
    public async Task Window_HasPdfButtons_AndWiresTheWriter()
    {
        var vm = new ReportViewModel(Plain(), Pages);
        var win = new ReportWindow { DataContext = vm };
        win.Show();
        var texts = win.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string).ToList();
        Assert.Contains("Save as PDF…", texts);
        Assert.Contains("Print…", texts);
        Assert.Contains(win.KeyBindings, k => k.Command == vm.PrintCommand);
        using var ms = new MemoryStream();
        await vm.WritePdf!(ms);
        Assert.Equal("%PDF"u8.ToArray(), ms.ToArray()[..4]);
        Assert.NotNull(vm.ShowPreview);   // Print opens the preview over this window
        using (var pages = await vm.RenderPrint!(120))
        {
            Assert.Equal(120, pages.TextSize);
            Assert.True(pages.Count >= 1);
        }
        win.Close();
    }
    /// <summary>Visual check against GRT's report: with GRT_CAPTURE_DIR set, writes the detailed report (first
    /// sample, computed) as a PNG and a PDF.</summary>
    [AvaloniaFact]
    public async Task Capture_DetailedReport_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        var dvm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (dvm.Outcome == null && DateTime.UtcNow < deadline) await Task.Delay(20);
        var vm = new ReportViewModel(dvm, Pages);
        vm.Navigate("report:default-full");
        var win = new ReportWindow { DataContext = vm, Width = 1000, Height = 1000 };
        win.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-report-default-full.png"), PngBitmapEncoderOptions.Default);
        await using var pdf = File.Create(Path.Combine(dir, "grtmultiplatform-report-default-full.pdf"));
        await vm.WritePdf!(pdf);
        win.Close();
    }

    /// <summary>With GRT_CAPTURE_DIR set, writes the end of the detailed report for a LabRadar series whose first
    /// shot's tracking diagram is shown in the report, as a PNG and a PDF.</summary>
    [AvaloniaFact]
    public async Task Capture_ShotDiagramInReport_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        static string Track(int v0) => string.Concat(Enumerable.Range(0, 20).Select(k =>
            $"<track time=\"{k * 0.001:0.000}\" velo=\"{v0 - k * 0.8:0.0}\" dist=\"{k * 0.8:0.0}\" />"));
        var xml = $"""
            <appendix>
              <Measurement index="1" title="Imported Measurement" showinreport="true">
                <charge name="Series 1" value="0" menu="V0;V20" menuvalue="V0" menuunit="yard">
                  <shot name="Shot0001" velocity="800" showtrackdiagraminreport="true">{Track(800)}</shot>
                  <shot name="Shot0002" velocity="806" showtrackdiagraminreport="false">{Track(806)}</shot>
                  <shot name="Shot0003" velocity="797" showtrackdiagraminreport="false">{Track(797)}</shot>
                </charge>
              </Measurement>
            </appendix>
            """;
        var vm = new ReportViewModel(Vm(AppendixFixture.Doc(Samples.First, xml)), Pages);
        vm.Navigate("report:default-full");
        var win = new ReportWindow { DataContext = vm, Width = 1000, Height = 1000 };
        win.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        win.FindControl<ScrollViewer>("Scroller")!.ScrollToEnd();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-report-shot-diagram.png"), PngBitmapEncoderOptions.Default);
        await using var pdf = File.Create(Path.Combine(dir, "grtmultiplatform-report-shot-diagram.pdf"));
        await vm.WritePdf!(pdf);
        win.Close();
    }
}
