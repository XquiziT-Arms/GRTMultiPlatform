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

/// <summary>Extras ▸ BNP1 covolume has a shortcut (Ctrl+Shift+V, Cmd+Shift+V on macOS), and the results
/// diagram's white box shows "Covolume" under Gordon's and the heat loss while it is on; off shows nothing, as Compare.</summary>
public class CovolumeShortcutTests
{
    sealed class Source : IChartSource
    {
#pragma warning disable CS0067
        public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067
        public IReadOnlyList<ChartCurve> Curves { get; set; } = [];
        public IReadOnlyList<ChartMarker> Markers => [];
        public IReadOnlyList<ChartBand> Bands => [];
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

    static List<string> Entries(Source s)
    {
        var plot = new ScottPlot.Plot();
        new ChartPainter(plot).Draw(s, 800, 400);
        return plot.Legend.GetItems().Select(i => i.LabelText).ToList();
    }

    [Fact]
    public void CovolumeOn_TheNoteHasACovolumeLine_OffHasNone()
    {
        var bnp1 = new Settings { Model = InteriorModel.Bnp1, Bnp1HeatLoss = 0.75 };
        Assert.Equal("HL 75%\nCovolume", ChartSeries.HeatLossNote(bnp1 with { Bnp1Covolume = true }));
        Assert.Equal("HL 75%", ChartSeries.HeatLossNote(bnp1 with { Bnp1Covolume = false }));
        Assert.Null(ChartSeries.HeatLossNote(new Settings { Bnp1Covolume = true }));
    }

    [AvaloniaFact]
    public void TheBox_ListsGordonsThenHlThenCovolume_EachOnItsOwnLine()
    {
        Assert.Equal(["Gordon's", "HL 75%", "Covolume"], Entries(new Source { Curves = [Grt(), Load()], ChartNote = "HL 75%\nCovolume" }));
        Assert.Equal(["HL 75%", "Covolume"], Entries(new Source { Curves = [Load()], ChartNote = "HL 75%\nCovolume" }));
        Assert.Equal(["HL 75%"], Entries(new Source { Curves = [Load()], ChartNote = "HL 75%" }));
    }

    [Fact]
    public void CovolumeKey_IsBound_CtrlShiftV_CmdShiftVOnMac()
    {
        var item = MenuModel.KeyBindings.Single(e => e.Command == "ToggleBnp1CovolumeCommand");
        Assert.Equal(("Ctrl+Shift+V", "Cmd+Shift+V"), (item.Gesture, item.MacGesture));
        Assert.True(item.Bnp1);
        // no other bound key of the window clashes with it
        Assert.Single(MenuModel.KeyBindings, e => e.Gesture == "Ctrl+Shift+V" || e.MacGesture == "Cmd+Shift+V");
    }
}
