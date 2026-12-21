// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core.Report;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The help window's pages: the handbook shipped in help/en (copied to the test output).</summary>
public sealed class HelpViewModelTests : IDisposable
{
    readonly FakeDialogs _dialogs = new();
    readonly string _dir = Directory.CreateTempSubdirectory("grt-helpprint-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    HelpViewModel Vm(string id = HelpViewModel.StartId) => new(HelpViewModel.DefaultPages(), _dialogs, id);

    [AvaloniaFact]
    public void Opens_OnThePage_TitledByItsHeading()
    {
        var vm = Vm();
        Assert.Equal("doku:start", vm.CurrentId);
        Assert.Equal("GRTMultiPlatform Help", vm.Title);
        Assert.False(vm.CanGoBack);
    }

    /// <summary>A help root of its own in the temp folder: <paramref name="pages"/> maps id → text.</summary>
    HelpViewModel TempVm(string id, params (string Id, string Text)[] pages)
    {
        var root = Path.Combine(_dir, "help");
        foreach (var (pid, text) in pages)
        {
            var file = Path.Combine([root, "en", .. pid.Split(':')]) + ".txt";
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
        return new(new ReportPages(root, "en"), _dialogs, id);
    }

    static List<string> ListTargets(HelpViewModel vm) => vm.Blocks.OfType<DokuList>().SelectMany(l => l.Items)
        .SelectMany(i => i.Inlines).OfType<DokuLink>().Select(l => l.Target).ToList();

    /// <summary>A list line that links to a page that is not there is not shown, nor a heading left with nothing
    /// under it; a labelled line ("How-To: [[…]]") goes too.</summary>
    [AvaloniaFact]
    public void ListLine_ToAMissingPage_IsLeftOut()
    {
        var vm = TempVm("doku:start",
            ("doku:start", "====== Start ======\n\n===== Kept =====\n\n  * [[en:doku:here|Here]]\n  * How-To: [[en:doku:gone|Gone]]\n\n"
                           + "===== Empty =====\n\n  * [[en:doku:gone2|Gone too]]\n"),
            ("doku:here", "====== Here ======\n\nText.\n"));
        var targets = ListTargets(vm);
        Assert.Contains("en:doku:here", targets);
        Assert.DoesNotContain("en:doku:gone", targets);
        Assert.DoesNotContain("en:doku:gone2", targets);
        var headings = vm.Blocks.OfType<DokuHeading>().Select(h => string.Concat(h.Inlines.OfType<DokuText>().Select(t => t.Text)).Trim()).ToList();
        Assert.Contains("Kept", headings);
        Assert.DoesNotContain("Empty", headings);
    }

    /// <summary>Prose that mentions a missing page keeps its line.</summary>
    [AvaloniaFact]
    public void ProseLine_WithALinkToAMissingPage_Stays() =>
        Assert.Contains("en:doku:gone", ListTargets(TempVm("doku:start",
            ("doku:start", "====== Start ======\n\n  * Some text first, then [[en:doku:gone|a link]] in the line.\n"))));

    [AvaloniaFact]
    public void Page_CrOnlyLineEndings_RendersAsLines()
    {
        var vm = TempVm("doku:start", ("doku:start", "====== One ======\r\rText.\r\r===== Two =====\r\r===== Three =====\r"));
        Assert.Equal("One", vm.Title);
        Assert.Equal(3, vm.Blocks.OfType<DokuHeading>().Count());
    }

    [AvaloniaFact]
    public void SyntaxPage_IsTitled() => Assert.Equal("Page syntax", Vm(HelpViewModel.SyntaxId).Title);

    /// <summary>A tester's tribute page loads under its own title and shows in the help search.</summary>
    [AvaloniaFact]
    public void TributePage_IsTitled_AndFoundBySearch()
    {
        var vm = Vm(HelpViewModel.TributeId);
        Assert.Equal("tribute", vm.CurrentId);
        Assert.Equal("Tribute to Gordon\u2019s Legacy", vm.Title);
        Assert.Contains(vm.Search("Richard Gordon Faika"), h => h.PageId == HelpViewModel.TributeId);
    }

    [AvaloniaFact]
    public void Link_Back_Forward_Home()
    {
        var vm = Vm();
        vm.Navigate("en:doku:dbpropellant");
        Assert.Equal("doku:dbpropellant", vm.CurrentId);
        vm.Navigate("toolbar");   // no namespace: a sibling of the shown page
        Assert.Equal("doku:toolbar", vm.CurrentId);
        vm.BackCommand.Execute(null);
        Assert.Equal("doku:dbpropellant", vm.CurrentId);
        Assert.True(vm.CanGoForward);
        vm.ForwardCommand.Execute(null);
        Assert.Equal("doku:toolbar", vm.CurrentId);
        vm.HomeCommand.Execute(null);
        Assert.Equal("doku:start", vm.CurrentId);
        Assert.False(vm.CanGoForward);
    }

    [AvaloniaFact]
    public void FaqLink_OpensTheFaq()
    {
        var vm = Vm("faq:faq");
        vm.Navigate("en:faq:faq-cbto");
        Assert.Equal("faq:faq-cbto", vm.CurrentId);
        Assert.NotEqual("faq:faq-cbto", vm.Title);   // the page exists, so its heading is the title
    }

    [AvaloniaFact]
    public void DroppedPage_ShowsNotFound()
    {
        var vm = Vm();
        vm.Navigate("en:doku:license");
        var p = Assert.IsType<DokuParagraph>(Assert.Single(vm.Blocks));
        Assert.Equal("Page not found: doku:license", ((DokuText)p.Inlines[0]).Text);
        Assert.Equal("doku:license", vm.Title);
    }

    [AvaloniaFact]
    public void Show_GoesThereWithHistory()
    {
        var vm = Vm();
        vm.Show("doku:assist-powdermass");
        Assert.Equal("doku:assist-powdermass", vm.CurrentId);
        vm.BackCommand.Execute(null);
        Assert.Equal("doku:start", vm.CurrentId);
    }

    [AvaloniaFact]
    public void Show_SamePage_AddsNoHistory()
    {
        var vm = Vm();
        vm.Show("doku:start");
        vm.Show("DOKU:Start");
        Assert.False(vm.CanGoBack);
    }

    [AvaloniaFact]
    public async Task Print_WritesTheTitledPdf_AndPrintsIt()
    {
        string? printed = null;
        var vm = Vm();
        vm.PrintFolder = _dir;
        vm.Now = () => new DateTime(2026, 10, 15, 9, 5, 0);
        vm.Printer = p => { printed = p; return true; };
        vm.Opener = _ => throw new InvalidOperationException("printed, so no viewer");
        vm.RenderPrint = size => Task.FromResult(new PrintedReport(595, 842, size, []));
        vm.ShowPreview = p => p.PrintCommand.ExecuteAsync(null);   // the preview's Print, pressed at once
        await vm.PrintCommand.ExecuteAsync(null);
        Assert.Equal("GRTMultiPlatform Help 2026-10-15 0905.pdf", Path.GetFileName(printed));
        Assert.True(File.Exists(printed));
        Assert.Empty(_dialogs.Errors);
    }

    [AvaloniaFact]
    public async Task Print_NoPrinter_OpensThePdf()
    {
        string? opened = null;
        var vm = Vm();
        vm.Printer = _ => false;
        vm.PrintFolder = _dir;
        vm.Now = () => new DateTime(2026, 10, 15, 9, 5, 0);
        vm.Opener = p => { opened = p; return true; };
        vm.RenderPrint = size => Task.FromResult(new PrintedReport(595, 842, size, []));
        vm.ShowPreview = p => p.PrintCommand.ExecuteAsync(null);   // the preview's Print, pressed at once
        await vm.PrintCommand.ExecuteAsync(null);
        Assert.NotNull(opened);
        Assert.Equal("GRTMultiPlatform Help 2026-10-15 0905.pdf", Path.GetFileName(opened));
        Assert.True(File.Exists(opened));
        Assert.Empty(_dialogs.Errors);
    }
}
