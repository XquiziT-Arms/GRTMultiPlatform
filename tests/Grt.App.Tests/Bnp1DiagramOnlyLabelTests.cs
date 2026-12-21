// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.LogicalTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>File ▸ Export results-diagram as picture, "Diagram only": a BNP1 chart carries "BNP1 model" above it; a GRT
/// chart is the chart alone, as before.</summary>
[Collection("IconSet")]
public sealed class Bnp1DiagramOnlyLabelTests : IDisposable
{
    static readonly Settings Bnp1 = new() { Model = InteriorModel.Bnp1, Bnp1Powder = _ => new Bnp1Powder(Bnp1Base.Single, 1.0e-8) };
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); }

    async Task<DocumentViewModel> Computed(Settings s)
    {
        var ws = new Workspace(s, TimeSpan.FromMilliseconds(20));
        _own.Add(ws);
        var vm = new DocumentViewModel(ws, ws.Open(Samples.First), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(vm);
        for (int i = 0; i < 200 && vm.IsComputing; i++) await Task.Delay(50);
        for (int i = 0; i < 200 && s.Model == InteriorModel.Bnp1 && !vm.HasModelLabel; i++) await Task.Delay(50);
        return vm;
    }

    [SampleAvaloniaFact]
    public async Task DiagramOnly_Bnp1_HasTheLabelAboveTheChart()
    {
        var vm = await Computed(Bnp1);
        var content = DiagramPicture.Content(vm, DiagramOutput.DiagramOnly, light: true);
        var label = content.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "ModelLabel");
        Assert.Equal("Kolbe's model", label.Text);
        Assert.Single(content.GetLogicalDescendants().OfType<ChartView>());
        Assert.Equal(0x89, DiagramPicture.Png(vm, DiagramOutput.DiagramOnly, 800, 500, light: true)[0]);   // still renders
    }

    [SampleAvaloniaFact]
    public async Task DiagramOnly_Grt_IsTheChartAlone()
    {
        var vm = await Computed(new Settings());
        Assert.IsType<ChartView>(DiagramPicture.Content(vm, DiagramOutput.DiagramOnly, light: true));
    }
}
