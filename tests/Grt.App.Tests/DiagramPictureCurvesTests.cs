// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using SkiaSharp;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The saved results chart has its curves (not an empty chart with ScottPlot's default ±10 axes under a
/// correct summary).</summary>
[Collection("IconSet")]
public sealed class DiagramPictureCurvesTests : IDisposable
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

    static int Count(byte[] png, ScottPlot.Color c)
    {
        using var bmp = SKBitmap.Decode(png);
        int n = 0;
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
            {
                var p = bmp.GetPixel(x, y);
                if (Math.Abs(p.Red - c.R) + Math.Abs(p.Green - c.G) + Math.Abs(p.Blue - c.B) < 30) n++;
            }
        return n;
    }

    [SampleAvaloniaTheory]
    [InlineData(DiagramOutput.Complete, false)]
    [InlineData(DiagramOutput.Complete, true)]
    [InlineData(DiagramOutput.DiagramOnly, false)]
    [InlineData(DiagramOutput.DiagramOnly, true)]
    public async Task Png_DrawsThePressureCurve(DiagramOutput output, bool light)
    {
        var png = DiagramPicture.Png(await Computed(), output, 1400, 650, light);
        var pressure = (light ? ChartPainter.Light : ChartPainter.Dark).PressureColor;
        Assert.True(Count(png, pressure) > 500, $"pressure-coloured pixels: {Count(png, pressure)}");
    }
}
