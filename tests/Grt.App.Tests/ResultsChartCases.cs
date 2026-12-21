// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Xml.Linq;
using Grt.App.ViewModels;
using Grt.App.Views;
using ChartMarker = Grt.App.ViewModels.ChartMarker;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.Tests;

/// <summary>Results diagrams to draw in tests: every validation load in p/x and p/t as the document
/// builds them (curves, ladder steps, markers, bands), plus a dashed Compare curve, pressure traces (focused, thin,
/// Hermite, the file's colour and the chart's own), imperial units, both palettes and several sizes and text factors.</summary>
public static class ResultsChartCases
{
    public sealed record Case(string Name, Source Source, int Width, int Height, double TextScale, ChartPainter.Palette Colors);

    public sealed class Source : IChartSource
    {
#pragma warning disable CS0067
        public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067
        public IReadOnlyList<ChartCurve> Curves { get; init; } = [];
        public IReadOnlyList<ChartMarker> Markers { get; init; } = [];
        public IReadOnlyList<ChartBand> Bands { get; init; } = [];
        public IReadOnlyList<ChartTrace> Traces { get; init; } = [];
        public ChartAxis Axis { get; set; }
        public UnitSet Units { get; init; } = UnitSet.Metric;
        public string XLabel => ChartSeries.XLabel(Units, Axis);
        public string PressureLabel => ChartSeries.PressureLabel(Units);
        public string VelocityLabel => ChartSeries.VelocityLabel(Units);
        public string EnergyLabel => ChartSeries.EnergyLabel(Units);
        public void NextLadderRow() { }
    }

    /// <summary>The load's diagram as DocumentViewModel.Show builds it (the load's own result shown).</summary>
    public static Source Of(ComputeOutcome o, UnitSet u, ChartAxis axis)
    {
        var numbers = ResultView.HasNumbers(o.Main);
        return new Source
        {
            Axis = axis, Units = u,
            Markers = ChartSeries.Markers(o.Main, u, axis),
            Bands = numbers ? ChartSeries.Bands(o.MaxAllowedPressure, u) : [],
            Curves = numbers ? ChartSeries.Build(o, u, axis) : [],
        };
    }

    static readonly string[] Sizes = ["800x400", "640x300", "1400x1000", "0x0", "450x260"];

    public static IEnumerable<Case> All()
    {
        var files = Directory.GetFiles(Path.Combine(Samples.Root, "validation", "loads"), "*.grtload").Order(StringComparer.Ordinal).ToList();
        int n = 0;
        foreach (var f in files)
        {
            var o = LadderDriver.Compute(XDocument.Load(f), new Settings());
            var name = Path.GetFileNameWithoutExtension(f);
            var u = n % 5 == 3 ? UnitSet.Imperial : UnitSet.Metric;
            foreach (var axis in new[] { ChartAxis.Travel, ChartAxis.Time })
            {
                var size = Sizes[n % Sizes.Length].Split('x').Select(int.Parse).ToArray();
                var scale = n % 7 == 2 ? 1.5 : n % 7 == 5 ? 0.8 : 1;
                var colors = n % 4 == 1 ? ChartPainter.Light : ChartPainter.Dark;
                var src = Of(o, u, axis);
                yield return new($"{name} {axis}", src, size[0], size[1], scale, colors);
                // the extras on a few loads: Compare with GRT's dashed curve and its legend, traces over p/t
                if (n % 9 == 0 && src.Curves.FirstOrDefault(c => c.IsMain) is { } main)
                {
                    yield return new($"{name} {axis} compare", new Source
                    {
                        Axis = axis, Units = u, Markers = src.Markers, Bands = src.Bands,
                        Curves = [.. src.Curves, Compare(main)],
                    }, 800, 400, 1, ChartPainter.Dark);
                    if (axis == ChartAxis.Time)
                        yield return new($"{name} traces", src.WithTraces(Traces(main)), 640, 300, scale, colors);
                }
                n++;
            }
        }
        yield return new("empty", new Source(), 800, 400, 1, ChartPainter.Dark);
        yield return new("markers only", new Source { Markers = [new("Burnout", 0.4, "1.2 ms"), new("Muzzle", 1.1)] }, 800, 400, 1, ChartPainter.Dark);
    }

    /// <summary>The picture's pixel size: a case of size 0 (unknown to the painter) renders at 800×400.</summary>
    public static (int W, int H) PictureSize(Case c) => (c.Width > 0 ? c.Width : 800, c.Height > 0 ? c.Height : 400);

    static Source WithTraces(this Source s, IReadOnlyList<ChartTrace> traces) => new()
    {
        Axis = s.Axis, Units = s.Units, Markers = s.Markers, Bands = s.Bands, Curves = s.Curves, Traces = traces,
    };

    static ChartCurve Compare(ChartCurve main) =>
        new("Gordon's", false, main.X, main.Pressure.Select(p => p * 0.93).ToArray(), main.Velocity.Select(v => v * 0.98).ToArray())
        { IsCompare = true, Time = main.Time, Travel = main.Travel };

    static IReadOnlyList<ChartTrace> Traces(ChartCurve main)
    {
        var x = main.X.Select(v => v * 1.08).ToArray();
        double[] Wobble(double k) => main.Pressure.Select((p, i) => p * k * (1 + 0.03 * Math.Sin(i * 0.7))).ToArray();
        return
        [
            new(x, Wobble(1.05), true, null, true),
            new(x, Wobble(0.95), false, "#80C0FF", false),
            new(x, Wobble(1.12), false, "bad", true),
        ];
    }
}
