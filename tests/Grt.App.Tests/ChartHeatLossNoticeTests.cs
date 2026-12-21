// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;
using ChartMarker = Grt.App.ViewModels.ChartMarker;

namespace Grt.App.Tests;

/// <summary>In BNP1 mode the results diagram's white notice box shows the heat loss in use ("HL 75%")
/// under the Compare entry, and the box sits at the upper right, as at the left it covered "Pmax absolute".</summary>
public class ChartHeatLossNoticeTests
{
    sealed class Source : IChartSource
    {
#pragma warning disable CS0067
        public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067
        public IReadOnlyList<ChartCurve> Curves { get; set; } = [];
        public IReadOnlyList<ChartMarker> Markers => [];
        public IReadOnlyList<ChartBand> Bands => [new("Pmax absolute", 3000)];
        public string? ChartNote { get; set; }
        public ChartAxis Axis { get; set; }
        public string XLabel => "x";
        public string PressureLabel => "p";
        public string VelocityLabel => "v";
        public string EnergyLabel => "e";
        public UnitSet Units => UnitSet.Metric;
        public void NextLadderRow() { }
    }

    static ChartCurve Load() => new("Load", true, [0, 1, 2], [100, 3000, 1500], [10, 500, 800]);
    static ChartCurve Grt() => new("Gordon's", false, [0, 1, 2], [100, 2900, 1400], [10, 490, 790]) { IsCompare = true };

    static ScottPlot.Plot Drawn(Source s)
    {
        var plot = new ScottPlot.Plot();
        new ChartPainter(plot).Draw(s, 800, 400);
        return plot;
    }

    static List<string> Entries(ScottPlot.Plot plot) => plot.Legend.GetItems().Select(i => i.LabelText).ToList();

    [Theory]
    [InlineData(1.0, "HL 100%")]
    [InlineData(0.75, "HL 75%")]
    [InlineData(0.5, "HL 50%")]
    [InlineData(0.25, "HL 25%")]
    [InlineData(0.0, "HL 0%")]
    public void HeatLossNote_InBnp1Mode_IsHlAndThePercent(double factor, string want) =>
        Assert.Equal(want, ChartSeries.HeatLossNote(new Settings { Model = InteriorModel.Bnp1, Bnp1HeatLoss = factor, Bnp1Covolume = false }));

    [Fact]
    public void HeatLossNote_InGrtMode_IsNone() =>
        Assert.Null(ChartSeries.HeatLossNote(new Settings { Bnp1HeatLoss = 0.5 }));

    [AvaloniaFact]
    public void Bnp1Alone_TheBoxShowsTheHeatLoss_AtTheUpperRight()
    {
        var plot = Drawn(new Source { Curves = [Load()], ChartNote = "HL 75%" });
        Assert.True(plot.Legend.IsVisible);
        Assert.Equal(ScottPlot.Alignment.UpperRight, plot.Legend.Alignment);
        Assert.Equal(["HL 75%"], Entries(plot));
    }

    [AvaloniaFact]
    public void Bnp1WithCompare_TheBoxHasGordonsThenTheHeatLoss_AtTheUpperRight()
    {
        var s = new Source { Curves = [Grt(), Load()], ChartNote = "HL 50%" };
        var plot = Drawn(s);
        Assert.Equal(ScottPlot.Alignment.UpperRight, plot.Legend.Alignment);
        Assert.Equal(["Gordon's", "HL 50%"], Entries(plot));
        new ChartPainter(plot).Draw(s, 800, 400);   // a redraw does not add them twice
        Assert.Equal(["Gordon's", "HL 50%"], Entries(plot));
    }

    [AvaloniaFact]
    public void GrtMode_NoNote_NoBox()
    {
        var plot = Drawn(new Source { Curves = [Load()] });
        Assert.False(plot.Legend.IsVisible);
        Assert.Empty(Entries(plot));
    }

    /// <summary>The open load's chart carries the note in BNP1 mode and follows a heat loss change (Ctrl+H, the menu).</summary>
    [SampleFact]
    public async Task Document_InBnp1Mode_ChartNoteIsTheHeatLoss_AndFollowsAChange()
    {
        var bnp1 = new Settings
        {
            Model = InteriorModel.Bnp1, Bnp1HeatLoss = 0.75, Bnp1Covolume = false,   // the covolume line has its own tests
            Bnp1Powder = d => new Bnp1Powder(Bnp1Base.Single, GrtLoad.Parse(d).P.Ba),
        };
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var ws = new Workspace(bnp1, TimeSpan.FromMilliseconds(20));
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        using var vm = new DocumentViewModel(ws, doc, noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        for (int i = 0; i < 500 && vm.Curves.Count == 0; i++) await Task.Delay(20);
        Assert.NotEmpty(vm.Curves);
        Assert.Equal("HL 75%", vm.ChartNote);
        Assert.Equal("HL 75%", ResultsChartLayout.Of(vm, 800, 400).Note);

        ws.UseSettings(bnp1 with { Bnp1HeatLoss = 0.25 });
        for (int i = 0; i < 500 && vm.ChartNote != "HL 25%"; i++) await Task.Delay(20);
        Assert.Equal("HL 25%", vm.ChartNote);

        ws.UseSettings(bnp1 with { Model = InteriorModel.Grt });
        for (int i = 0; i < 500 && vm.ChartNote != null; i++) await Task.Delay(20);
        Assert.Null(vm.ChartNote);
    }

    [AvaloniaFact]
    public void NoCurves_NoNote()
    {
        var layout = ResultsChartLayout.Of(new Source { ChartNote = "HL 75%" }, 800, 400);
        Assert.Null(layout.Note);
        Assert.False(layout.ShowLegend);
    }
}
