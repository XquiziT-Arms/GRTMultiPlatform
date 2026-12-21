// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Headless.XUnit;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using SkiaSharp;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Print only went to the default printer (the shell's "print" action); the print preview
/// now lists the printers, so a report can go to the colour printer instead.</summary>
[Collection("IconSet")]   // PrintPrefs is app-wide
public sealed class PrinterChoiceTests : IDisposable
{
    readonly FakeDialogs _dialogs = new();
    readonly string _dir = Directory.CreateTempSubdirectory("grt-test-").FullName;
    static readonly InstalledPrinters Two = new(["Laser BW", "Colour Inkjet"], "Laser BW");

    public PrinterChoiceTests() => PrintPrefs.Printer = null;

    public void Dispose()
    {
        PrintPrefs.Printer = null;
        Directory.Delete(_dir, true);
    }

    static Task<PrintedReport> Render(int size)
    {
        using var rec = new SKPictureRecorder();
        rec.BeginRecording(new SKRect(0, 0, 595, 842)).DrawRect(10, 10, 20, 20, new SKPaint { Color = SKColors.Black });
        return Task.FromResult(new PrintedReport(595, 842, size, [rec.EndRecording()]));
    }

    PrintPreviewViewModel Vm(List<string> log, InstalledPrinters printers) =>
        new(Render, _ => "Report.pdf", _dialogs)
        {
            PrintFolder = _dir, Now = () => new DateTime(2026, 12, 5, 9, 0, 0),
            FindPrinters = () => printers,
            Printer = _ => { log.Add("default"); return true; },
            PrintTo = (_, name) => { log.Add("to " + name); return true; },
            Opener = _ => { log.Add("viewer"); return true; },
        };

    [AvaloniaFact]
    public async Task Preview_ListsThePrinters_AndPrintsToThePickedOne()
    {
        var log = new List<string>();
        var vm = Vm(log, Two);
        Assert.True(vm.HasPrinters);
        Assert.Equal(["Laser BW (default)", "Colour Inkjet", "PDF viewer (choose there)"], vm.Printers.Select(p => p.Text));
        Assert.Equal(PrinterChoiceKind.Default, vm.SelectedPrinter!.Kind);

        await vm.PrintCommand.ExecuteAsync(null);   // the default printer, as before
        vm.SelectedPrinter = vm.Printers[1];
        await vm.PrintCommand.ExecuteAsync(null);   // the colour printer
        vm.SelectedPrinter = vm.Printers[2];
        await vm.PrintCommand.ExecuteAsync(null);   // the viewer, whose print dialog chooses
        Assert.Equal(["default", "to Colour Inkjet", "viewer"], log);

        // the pick is kept for the session: the next preview starts on the colour printer
        vm.SelectedPrinter = vm.Printers[1];
        Assert.Equal("Colour Inkjet", Vm([], Two).SelectedPrinter!.Name);
    }

    [AvaloniaFact]
    public async Task PickedPrinter_Unreachable_OpensTheViewer_NotTheDefaultPrinter()
    {
        var log = new List<string>();
        var vm = Vm(log, Two);
        vm.PrintTo = (_, name) => { log.Add("to " + name); return false; };
        vm.SelectedPrinter = vm.Printers[1];
        await vm.PrintCommand.ExecuteAsync(null);
        Assert.Equal(["to Colour Inkjet", "viewer"], log);
    }

    [AvaloniaFact]
    public async Task NoPrintersKnown_NoList_PrintOpensTheViewerAsBefore()
    {
        var log = new List<string>();
        var vm = Vm(log, InstalledPrinters.None);
        vm.Printer = _ => { log.Add("default"); return false; };   // macOS/Linux: no print action
        Assert.False(vm.HasPrinters);
        Assert.Null(vm.SelectedPrinter);
        await vm.PrintCommand.ExecuteAsync(null);
        Assert.Equal(["default", "viewer"], log);
    }

    [Fact]
    public void Windows_PrintTo_UsesTheShellsPrintToAction_WithThePrintersName()
    {
        var p = SystemPrinter.StartInfo(@"C:\t\a b.pdf", "windows", "HP Color LaserJet")!;
        Assert.True(p.UseShellExecute);
        Assert.Equal("printto", p.Verb);
        Assert.Equal(@"C:\t\a b.pdf", p.FileName);
        Assert.Equal("\"HP Color LaserJet\"", p.Arguments);
        Assert.Null(SystemPrinter.StartInfo("/t/a.pdf", "macos", "HP"));
    }

    [Theory]
    [InlineData("HP LaserJet,winspool,Ne01:", "HP LaserJet")]
    [InlineData(@"\\srv\Colour, 2nd floor,winspool,Ne02:", @"\\srv\Colour, 2nd floor")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void DefaultPrinter_FromWindowsDeviceValue(string? device, string? name) =>
        Assert.Equal(name, SystemPrinter.DefaultFromDevice(device));
}
