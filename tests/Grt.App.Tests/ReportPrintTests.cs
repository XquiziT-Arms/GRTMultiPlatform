// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Save as PDF… / Print… in the report window.</summary>
public sealed class ReportPrintTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _dir = Directory.CreateTempSubdirectory("grt-pdf-").FullName;

    public void Dispose()
    {
        _ws.Dispose();
        _noDb.Dispose();
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(_dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Directory.Delete(_dir, true);
    }

    static readonly ReportPages Pages = new(Path.Combine(AppContext.BaseDirectory, "doku"), "en");

    static readonly DateTime At = new(2026, 10, 14, 15, 30, 0);

    [Fact]
    public void SuggestedPdfName_KeepsTheLoadNameAsWritten() =>
        Assert.Equal("Luger P08 9mm CSB4 - HN 125 SWC HS [v2] 1.5 2026-10-14 1530.pdf",
            ReportViewModel.SuggestedPdfName(Path.Combine("x", "Luger P08 9mm CSB4 - HN 125 SWC HS [v2] 1.5.grtload"), "ignored", At));

    [Fact]
    public void SuggestedPdfName_RemovesForbiddenCharacters() =>
        // removed, not replaced: "a/b" becomes "ab"
        Assert.Equal("Load 9mm ab 2026-10-14 1530.pdf", ReportViewModel.SuggestedPdfName(null, "Load: 9mm a/b", At));

    [Fact]
    public void SuggestedPdfName_UnsavedLoad_UsesTheTitle() =>
        Assert.Equal("Untitled 2026-10-14 1530.pdf", ReportViewModel.SuggestedPdfName(null, "Untitled", At));

    (ReportViewModel Report, FakeDialogs Dialogs) Report()
    {
        var dialogs = new FakeDialogs();
        var doc = new DocumentViewModel(_ws, GrtLoadFile.Open(Samples.First), _noDb, TestUserDb.Unused(), dialogs, a => a());
        // no printer unless a test gives one: the tests below the printer tests cover the viewer fallback
        var report = new ReportViewModel(doc, Pages) { Now = () => At, PrintFolder = _dir, Printer = _ => false, Opener = _ => true };
        report.WritePdf = s => { s.Write("%PDF-test"u8); return Task.CompletedTask; };
        report.RenderPrint = size => Task.FromResult(new PrintedReport(595, 842, size, [Page()]));
        // Print shows the preview; these tests press its Print at once
        report.ShowPreview = p => { _previews.Add(p); return p.PrintCommand.ExecuteAsync(null); };
        return (report, dialogs);
    }

    readonly List<PrintPreviewViewModel> _previews = [];

    static SkiaSharp.SKPicture Page()
    {
        using var rec = new SkiaSharp.SKPictureRecorder();
        rec.BeginRecording(new SkiaSharp.SKRect(0, 0, 595, 842));
        return rec.EndRecording();
    }

    [SampleAvaloniaFact]
    public async Task Print_OpensThePreview_WithoutRendererOrWindow_Nothing()
    {
        var (report, _) = Report();
        await report.PrintCommand.ExecuteAsync(null);
        Assert.Single(_previews);
        report.ShowPreview = null;
        await report.PrintCommand.ExecuteAsync(null);
        report.ShowPreview = p => { _previews.Add(p); return Task.CompletedTask; };
        report.RenderPrint = null;
        await report.PrintCommand.ExecuteAsync(null);
        Assert.Single(_previews);
    }

    [SampleAvaloniaFact]
    public async Task SavePdf_WritesTheChosenFile_WithTheSuggestedName()
    {
        var (report, dialogs) = Report();
        var target = Path.Combine(_dir, "out.pdf");
        dialogs.PdfSaves.Enqueue(target);
        await report.SavePdfCommand.ExecuteAsync(null);
        Assert.Equal(ReportViewModel.SuggestedPdfName(report.Document.Document.Path, report.Title, At), Assert.Single(dialogs.PdfNames));
        Assert.Equal("%PDF-test", File.ReadAllText(target));
        Assert.Equal([target], Directory.GetFiles(_dir));
        Assert.Empty(dialogs.Errors);
    }

    [SampleAvaloniaFact]
    public async Task SavePdf_Cancelled_DoesNothing()
    {
        var (report, dialogs) = Report();
        await report.SavePdfCommand.ExecuteAsync(null);
        Assert.Empty(Directory.GetFiles(_dir));
        Assert.Empty(dialogs.Errors);
    }

    [SampleAvaloniaFact]
    public async Task SavePdf_WriterFails_NoFileAndError()
    {
        var (report, dialogs) = Report();
        report.WritePdf = s => { s.Write("%PDF-part"u8); throw new IOException("disk full"); };
        var target = Path.Combine(_dir, "out.pdf");
        dialogs.PdfSaves.Enqueue(target);
        await report.SavePdfCommand.ExecuteAsync(null);
        Assert.Empty(Directory.GetFiles(_dir));
        Assert.Contains("disk full", Assert.Single(dialogs.Errors));
    }

    [SampleAvaloniaFact]
    public async Task SavePdf_ReadOnlyFolder_Error()
    {
        if (OperatingSystem.IsWindows()) return;   // no Unix mode bits
        var (report, dialogs) = Report();
        var ro = Directory.CreateDirectory(Path.Combine(_dir, "ro")).FullName;
        File.SetUnixFileMode(ro, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            dialogs.PdfSaves.Enqueue(Path.Combine(ro, "out.pdf"));
            await report.SavePdfCommand.ExecuteAsync(null);
            Assert.Empty(Directory.GetFiles(ro));
            Assert.Single(dialogs.Errors);
        }
        finally { File.SetUnixFileMode(ro, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
    }

    [SampleAvaloniaFact]
    public async Task Print_SendsThePdfToThePrinter_NotTheViewer()
    {
        var (report, dialogs) = Report();
        string? printed = null;
        bool opened = false;
        report.Printer = p => { printed = p; return true; };
        report.Opener = _ => opened = true;
        await report.PrintCommand.ExecuteAsync(null);
        var name = ReportViewModel.SuggestedPdfName(report.Document.Document.Path, report.Title, At);
        Assert.Equal(Path.Combine(_dir, "20261014-153000-000", name), printed);
        Assert.StartsWith("%PDF", File.ReadAllText(printed!));
        Assert.False(opened);
        Assert.Empty(dialogs.Errors);
    }

    [SampleAvaloniaFact]
    public async Task Print_NoPrinter_WritesIntoItsOwnSubfolder_AndOpensIt()
    {
        var (report, dialogs) = Report();
        string? opened = null;
        report.Opener = p => { opened = p; return true; };
        await report.PrintCommand.ExecuteAsync(null);
        var name = ReportViewModel.SuggestedPdfName(report.Document.Document.Path, report.Title, At);
        Assert.Equal(Path.Combine(_dir, "20261014-153000-000", name), opened);
        Assert.StartsWith("%PDF", File.ReadAllText(opened!));
        Assert.Empty(dialogs.Errors);
    }

    /// <summary>A viewer that still has the first PDF open (Acrobat on Windows locks it) must not stop the next Print.</summary>
    [SampleAvaloniaFact]
    public async Task Print_TwiceInTheSameMinute_GivesDifferentPaths_WithTheSameFileName()
    {
        var (report, dialogs) = Report();
        var now = At;
        report.Now = () => now;
        var opened = new List<string>();
        report.Opener = p => { opened.Add(p); return true; };
        await report.PrintCommand.ExecuteAsync(null);
        now = At.AddSeconds(7).AddMilliseconds(250);
        await report.PrintCommand.ExecuteAsync(null);
        Assert.Equal(2, opened.Count);
        Assert.NotEqual(opened[0], opened[1]);
        Assert.Equal(Path.GetFileName(opened[0]), Path.GetFileName(opened[1]));
        Assert.All(opened, p => Assert.True(File.Exists(p)));
        Assert.Empty(dialogs.Errors);
    }

    [SampleAvaloniaFact]
    public async Task Print_PrunesSubfoldersOlderThanADay_KeepsFreshAndForeignOnes()
    {
        var (report, _) = Report();
        report.Opener = _ => true;
        var edge = Directory.CreateDirectory(Path.Combine(_dir, "20261013-153000-000")).FullName;   // exactly a day: not older
        var fresh = Directory.CreateDirectory(Path.Combine(_dir, "20261014-090000-000")).FullName;
        var foreign = Directory.CreateDirectory(Path.Combine(_dir, "my notes")).FullName;
        var older = Directory.CreateDirectory(Path.Combine(_dir, "20250101-000000-000")).FullName;
        await report.PrintCommand.ExecuteAsync(null);
        Assert.False(Directory.Exists(older));
        Assert.True(Directory.Exists(edge));
        Assert.True(Directory.Exists(fresh));
        Assert.True(Directory.Exists(foreign));
        Assert.True(Directory.Exists(Path.Combine(_dir, "20261014-153000-000")));
    }

    [SampleAvaloniaFact]
    public async Task Print_NoViewer_ErrorNamesThePdf()
    {
        var (report, dialogs) = Report();
        report.Opener = _ => false;
        await report.PrintCommand.ExecuteAsync(null);
        var file = Assert.Single(Directory.GetFiles(_dir, "*.pdf", SearchOption.AllDirectories));
        Assert.Contains(file, Assert.Single(dialogs.Errors));
    }
}
