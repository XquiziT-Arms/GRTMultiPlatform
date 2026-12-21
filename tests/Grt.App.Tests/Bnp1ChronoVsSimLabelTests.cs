// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Chrono vs Sim in BNP1 mode says "BNP1 model" (and "Ba seeded from GRT" for a seeded powder); GRT shows none.</summary>
public class Bnp1ChronoVsSimLabelTests
{
    static readonly Settings Seeded = new()
    {
        Model = InteriorModel.Bnp1, Bnp1Powder = _ => new Bnp1Powder(Bnp1Base.Single, 1.0e-8, true),
    };

    static IReadOnlyList<Charge> Charges(LoadDocument doc) => ((MeasurementTab)LoadAppendix.Read(doc)[0]).Charges;

    [SampleFact]
    public async Task ViewModel_LabelFromTheRuns_OnlyInBnp1Mode()
    {
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
        var grt = new ChronoVsSimViewModel(doc.Snapshot(), new Settings(), Charges(doc), () => UnitSet.Metric, "006.grtload");
        await grt.Ready;
        Assert.Equal("", grt.ModelLabel);
        Assert.False(grt.HasModelLabel);

        var bnp1 = new ChronoVsSimViewModel(doc.Snapshot(), Seeded, Charges(doc), () => UnitSet.Metric, "006.grtload");
        await bnp1.Ready;
        Assert.Equal("Kolbe's model, Ba seeded from Gordon's Reloading Tool for this load", bnp1.ModelLabel);
        Assert.True(bnp1.HasModelLabel);
    }

    [SampleAvaloniaFact]
    public void Window_ShowsTheLabel_OnlyInBnp1Mode()
    {
        foreach (var (settings, expected) in new[] { (new Settings(), ""), (Seeded, "Kolbe's model, Ba seeded from Gordon's Reloading Tool for this load") })
        {
            var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
            var vm = new ChronoVsSimViewModel(doc.Snapshot(), settings, Charges(doc), () => UnitSet.Metric, "006.grtload");
            var w = new ChronoVsSimWindow { DataContext = vm };
            w.Show();
            try
            {
                Worker.Wait(vm.Ready);
                Dispatcher.UIThread.RunJobs();
                var label = w.FindControl<TextBlock>("ModelLabel")!;
                Assert.Equal(expected, label.Text ?? "");
                Assert.Equal(expected.Length > 0, label.IsEffectivelyVisible);
            }
            finally { w.Close(); }
        }
    }
}
