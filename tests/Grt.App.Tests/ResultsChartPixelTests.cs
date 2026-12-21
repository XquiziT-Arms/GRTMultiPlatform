// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Security.Cryptography;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The results diagram's pixels before and after a change to ChartPainter: with
/// GMP_CHART_PIXELS=&lt;file&gt; the first run writes each case's pixel hash there and later runs compare against it
/// (delete the file to take a new baseline). Pixels depend on the machine's fonts and Skia, so the hashes are not kept
/// in the repo; without the variable the cases only draw.</summary>
[Collection("IconSet")]
public sealed class ResultsChartPixelTests
{
    public static string Hash(ResultsChartCases.Case c)
    {
        var (w, h) = ResultsChartCases.PictureSize(c);
        using var plot = new ScottPlot.Plot();
        new ChartPainter(plot) { TextScale = c.TextScale, Colors = c.Colors }.Draw(c.Source, c.Width, c.Height);
        using var image = plot.GetImage(w, h);
        return Convert.ToHexString(SHA256.HashData(image.GetImageBytes(ScottPlot.ImageFormat.Bmp)));
    }

    [SampleAvaloniaFact]
    public void ResultsDiagram_PixelsMatchTheBaseline()
    {
        var hashes = ResultsChartCases.All().Select(c => (c.Name, Hash: Hash(c))).ToList();
        Assert.True(hashes.Count > 200, $"only {hashes.Count} cases");
        Assert.Equal(hashes.Count, hashes.Select(h => h.Name).Distinct().Count());
        if (Environment.GetEnvironmentVariable("GMP_CHART_PIXELS") is not { Length: > 0 } file) return;
        if (!File.Exists(file))
        {
            File.WriteAllLines(file, hashes.Select(h => h.Name + "\t" + h.Hash));
            return;
        }
        var baseline = File.ReadAllLines(file).Select(l => l.Split('\t')).ToDictionary(p => p[0], p => p[1]);
        var differ = hashes.Where(h => !baseline.TryGetValue(h.Name, out var b) || b != h.Hash).Select(h => h.Name).ToList();
        Assert.True(differ.Count == 0, $"{differ.Count} of {hashes.Count} diagrams differ: {string.Join("; ", differ.Take(10))}");
        Assert.Equal(baseline.Count, hashes.Count);
    }
}
