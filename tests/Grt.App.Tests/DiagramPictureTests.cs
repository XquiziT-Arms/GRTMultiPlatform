// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Buffers.Binary;
using System.Text;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using SkiaSharp;
using Xunit;

namespace Grt.App.Tests;

/// <summary>File ▸ Export results-diagram as picture.. (GRT's ExportDiagramWin):
/// the results diagram as a PNG of the asked size, whole, chart only or propellant graph only, in either preset.</summary>
[Collection("IconSet")]   // the dark picture's chart reads the app-wide ViewLook
public sealed class DiagramPictureTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose()
    {
        _noDb.Dispose();
        _ws.Dispose();
    }

    async Task<DocumentViewModel> Computed()
    {
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        for (int i = 0; i < 200 && vm.Curves.Count == 0; i++) await Task.Delay(50);
        Assert.NotEmpty(vm.Curves);
        return vm;
    }

    static (int W, int H) SizeOf(byte[] png) =>
        (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));

    static SKColor Pixel(byte[] png, int x, int y)
    {
        using var bmp = SKBitmap.Decode(png);
        return bmp.GetPixel(x, y);
    }

    [SampleAvaloniaTheory]
    [InlineData(DiagramOutput.Complete)]
    [InlineData(DiagramOutput.DiagramOnly)]
    [InlineData(DiagramOutput.PropellantOnly)]
    public async Task Png_IsTheAskedSize_SignedWithTheAppName(DiagramOutput output)
    {
        var png = DiagramPicture.Png(await Computed(), output, 700, 400, light: false);
        Assert.Equal((700, 400), SizeOf(png));
        Assert.Contains("Software\0" + BuildInfo.WindowTitle, Encoding.Latin1.GetString(png));
    }

    [SampleAvaloniaTheory]
    [InlineData(false, "#1E2229")]
    [InlineData(true, "#FFFFFF")]
    public async Task Png_Background_FollowsThePreset(bool light, string hex)
    {
        var png = DiagramPicture.Png(await Computed(), DiagramOutput.Complete, 700, 400, light);
        Assert.Equal(SKColor.Parse(hex), Pixel(png, 1, 1));
        Assert.Equal(SKColor.Parse(hex), Pixel(png, 698, 398));
    }

    /// <summary>"Complete" puts the summary above the chart; "Diagram only" is the chart alone, filling the picture.</summary>
    [SampleAvaloniaFact]
    public async Task Complete_HasTheSummaryAboveTheChart()
    {
        var vm = await Computed();
        var complete = DiagramPicture.Png(vm, DiagramOutput.Complete, 700, 600, light: true);
        var chart = DiagramPicture.Png(vm, DiagramOutput.DiagramOnly, 700, 600, light: true);
        Assert.NotEqual(complete, chart);
        Assert.Equal(DiagramPicture.Png(vm, DiagramOutput.DiagramOnly, 700, 600, light: true), chart);
    }

    [SampleAvaloniaFact]
    public async Task Png_DoesNotMoveTheScreensChartAxis()
    {
        var vm = await Computed();
        vm.Axis = ChartAxis.Time;
        DiagramPicture.Png(vm, DiagramOutput.DiagramOnly, 300, 200, light: false);
        Assert.Equal(ChartAxis.Time, vm.Axis);
    }

    /// <summary>The dark picture's text is all light: the result line's projectile and propellant and the summary rows
    /// without a colour of their own (spin, load ratio, burnt share) came out black on the dark background, since the
    /// picture's window is never shown and the theme's text colour never reached it.</summary>
    [SampleAvaloniaFact]
    public async Task Png_Dark_HasNoBlackText()
    {
        var png = DiagramPicture.Png(await Computed(), DiagramOutput.Complete, 900, 700, light: false);
        using var bmp = SKBitmap.Decode(png);
        int black = 0;
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
                if (bmp.GetPixel(x, y) is var c && c.Red < 12 && c.Green < 12 && c.Blue < 12) black++;
        Assert.Equal(0, black);   // the background is #1E2229; nothing drawn on it is darker
    }

    /// <summary>A size the dialog refuses is an IOException (the export shows it as an error), not a 1.6 GB surface.</summary>
    [SampleAvaloniaTheory]
    [InlineData(20000, 20000)]
    [InlineData(16385, 100)]
    [InlineData(0, 100)]
    public async Task Png_TooBig_IsAnIOException(int w, int h)
    {
        var vm = await Computed();
        var e = Assert.Throws<IOException>(() => DiagramPicture.Png(vm, DiagramOutput.DiagramOnly, w, h, light: true));
        Assert.Equal(Strings.Get("ExpDrw_Failed"), e.Message);
    }
}
