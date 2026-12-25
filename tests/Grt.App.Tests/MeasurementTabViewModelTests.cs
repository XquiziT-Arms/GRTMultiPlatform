// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.App.ViewModels;
using Grt.Core;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

public class MeasurementTabViewModelTests
{
    UnitSet _units = UnitSet.Imperial;

    MeasurementTabViewModel Vm()
    {
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder));
        return new(doc, (MeasurementTab)LoadAppendix.Read(doc)[1], () => _units, new FakeDialogs());
    }

    (LoadDocument Doc, MeasurementTabViewModel Vm) Fixture(string xml = MeasurementFixture.Xml)
    {
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), xml);
        return (doc, new(doc, LoadAppendix.Read(doc).OfType<MeasurementTab>().First(), () => _units, new FakeDialogs()));
    }

    static (string, string, string, string) Text(MeasurementRow r) => (r.Property, r.Value, r.Pressure, r.Note);

    [SampleFact]
    public async Task ExportPicture_SuggestsDocumentAndTab_WritesThePath_ShowsAFailure()
    {
        var dialogs = new FakeDialogs();
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder));
        var vm = new MeasurementTabViewModel(doc, (MeasurementTab)LoadAppendix.Read(doc)[1], () => _units, dialogs);
        var written = new List<string>();

        await vm.ExportPictureAsync(path => { written.Add(path); return Task.CompletedTask; });   // cancelled
        Assert.Equal($"{doc.Caption} - {vm.Title}", Assert.Single(dialogs.PictureNames));
        Assert.Equal(Strings.Get("Meas_ExportChartPicture"), Assert.Single(dialogs.PictureTitles));
        Assert.Empty(written);

        dialogs.PictureSaves.Enqueue("/x/chart.png");
        await vm.ExportPictureAsync(path => { written.Add(path); return Task.CompletedTask; });
        Assert.Equal("/x/chart.png", Assert.Single(written));

        dialogs.PictureSaves.Enqueue("/x/chart.png");
        await vm.ExportPictureAsync(_ => throw new IOException("disk full"));
        Assert.Contains("disk full", Assert.Single(dialogs.Errors));
    }

    [SampleFact]
    public async Task ExportData_SuggestsDocumentAndTab_WritesThePath_ShowsAFailure()
    {
        var dialogs = new FakeDialogs();
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder));
        var vm = new MeasurementTabViewModel(doc, (MeasurementTab)LoadAppendix.Read(doc)[1], () => _units, dialogs);
        var written = new List<string>();

        await vm.ExportDataAsync(path => { written.Add(path); return Task.CompletedTask; });   // cancelled
        Assert.Equal($"{doc.Caption} - {vm.Title}", Assert.Single(dialogs.DataNames));
        Assert.Empty(written);

        dialogs.DataSaves.Enqueue("/x/chart.json");
        await vm.ExportDataAsync(path => { written.Add(path); return Task.CompletedTask; });
        Assert.Equal("/x/chart.json", Assert.Single(written));

        dialogs.DataSaves.Enqueue("/x/chart.json");
        await vm.ExportDataAsync(_ => throw new IOException("disk full"));
        Assert.Contains("disk full", Assert.Single(dialogs.Errors));
    }

    [SampleFact]
    public void Imperial_RowsLikeGrt()
    {
        var r = Vm().Rows;
        Assert.Equal(18, r.Count);   // the collapsed second charge still shows its summary
        Assert.Equal(MeasurementRowKind.Header, r[0].Kind);
        Assert.Equal("Measurement results", r[0].Property);
        Assert.Equal(("41.90 gr", "41.90 gr", "", "first"), Text(r[1]));
        Assert.True(r[1].IsExpanded);
        Assert.Equal(("Shot #1", "2650.3 ft/s", "0 psi", "PF=344.5"), Text(r[2]));
        Assert.Equal(("Shot #2", "2647.3 ft/s", "0 psi", ""), Text(r[3]));
        Assert.Equal(("Shot #3", "2655.2 ft/s", "0 psi", ""), Text(r[4]));
        Assert.Equal(("avg", "2650.9 ft/s", "-", ""), Text(r[5]));
        Assert.Equal(("sd", "4.0 ft/s", "-", ""), Text(r[6]));
        Assert.Equal(("es", "7.9 ft/s", "-", ""), Text(r[7]));
        Assert.Equal(("min", "2647.3 ft/s", "-", ""), Text(r[8]));
        Assert.Equal(("max", "2655.2 ft/s", "-", ""), Text(r[9]));
        Assert.Equal(("delta", "0.0 ft/s", "0.0 psi", ""), Text(r[10]));
        Assert.All(r.Skip(5).Take(6), x => Assert.Equal(MeasurementRowKind.Stat, x.Kind));
        Assert.Equal(("42.30 gr", "42.30 gr", "", ""), Text(r[11]));
        Assert.True(r[11].IsExpanded);   // not folded: only its shots are off
        Assert.All(r.Skip(12), x => Assert.Equal(MeasurementRowKind.Stat, x.Kind));
    }

    [SampleFact]
    public void ShowShots_SecondCharge_DeltaAgainstFirst()
    {
        var vm = Vm();
        vm.ToggleShotsCommand.Execute(vm.Rows[11]);
        var r = vm.Rows;
        Assert.Equal(20, r.Count);
        Assert.True(r[11].IsExpanded);
        Assert.Equal(("Shot #1", "2749.6 ft/s", "43511 psi", ""), Text(r[12]));
        Assert.Equal(("avg", "2759.6 ft/s", "44236.5 psi", ""), Text(r[14]));
        Assert.Equal(("sd", "14.1 ft/s", "1025.6 psi", ""), Text(r[15]));
        // the first charge has no pressures (0 bar): no base for a pressure delta, so 0, not the whole avg
        Assert.Equal(("delta", "+108.7 ft/s", "0.0 psi", ""), Text(r[19]));
    }

    [SampleFact]
    public void Toggle_FoldsFirstChargeToItsNameLine()
    {
        var vm = Vm();
        vm.ToggleCommand.Execute(vm.Rows[1]);
        Assert.Equal(9, vm.Rows.Count);   // header, the first charge's name line, the second with its summary
        Assert.False(vm.Rows[1].IsExpanded);
        Assert.Equal(MeasurementRowKind.Charge, vm.Rows[2].Kind);
        Assert.DoesNotContain(vm.Rows, r => r.ChargeIndex == 0 && !r.IsCharge);
    }

    [SampleFact]
    public void Refresh_ShowsTheNewUnits()
    {
        var vm = Vm();
        _units = UnitSet.Metric;
        vm.Refresh();
        Assert.Equal("2.715 g", vm.Rows[1].Value);
        Assert.Equal(("Shot #1", "807.8 m/s", "0 bar", "PF=344.5"), Text(vm.Rows[2]));
        vm.ToggleShotsCommand.Execute(vm.Rows[11]);
        Assert.Equal(("Shot #1", "838.1 m/s", "3000 bar", ""), Text(vm.Rows[12]));
        Assert.Equal(("avg", "841.1 m/s", "3050.0 bar", ""), Text(vm.Rows[14]));
    }

    [SampleFact]
    public void ChargeWithoutShots_HasNoStats_NextDeltaIsZero()
    {
        _units = UnitSet.Metric;
        var r = Fixture("""
            <appendix>
              <Measurement index="1" title="m">
                <charge name="empty" expanded="true" value="0.0027" />
                <charge name="one" expanded="true" value="0.0028"><shot name="" velocity="800" pressure="0" note="" /></charge>
              </Measurement>
            </appendix>
            """).Vm.Rows;
        Assert.Equal(MeasurementRowKind.Charge, r[1].Kind);
        Assert.Equal(MeasurementRowKind.Charge, r[2].Kind);
        Assert.Equal(("sd", "-", "-", ""), Text(r[5]));
        Assert.Equal(("delta", "0.0 m/s", "0.0 bar", ""), Text(r[r.Count - 1]));
    }

    [SampleFact]
    public void NamedShot_KeepsItsName()
    {
        var r = Fixture("""
            <appendix>
              <Measurement index="1" title="m">
                <charge name="c" expanded="true" value="0.0027"><shot name="first%20fouler" velocity="800" /></charge>
              </Measurement>
            </appendix>
            """).Vm.Rows;
        Assert.Equal("first fouler", r[2].Property);
    }

    [SampleFact]
    public void Fixture_ExcludedShotIsListed_ButLeftOutOfTheStats()
    {
        var r = Fixture().Vm.Rows;
        Assert.Equal(14, r.Count);
        Assert.Equal(("40.0 gr", "40.00 gr", "", "hot day"), Text(r[1]));
        Assert.Equal("40.00", r[1].ValueEdit);
        Assert.False(r[1].MassMissing);
        Assert.Equal(("Shot #1", "2624.7 ft/s", "0 psi", ""), Text(r[2]));
        Assert.Equal((0, 0, "2624.7", "0"), (r[2].ChargeIndex, r[2].ShotIndex, r[2].ValueEdit, r[2].PressureEdit));
        Assert.Equal(("Shot #2", "2657.5 ft/s", "0 psi", ""), Text(r[3]));
        Assert.Equal(("Shot #3", "2952.8 ft/s", "0 psi", "flyer"), Text(r[4]));
        Assert.Equal([false, false, true], r.Skip(2).Take(3).Select(x => x.IsExcluded));
        Assert.True(r[5].IsDiagram);   // its first shot has a tracking point
        Assert.Equal(("avg", "2641.1 ft/s", "-", ""), Text(r[6]));
        Assert.Equal(("sd", "23.2 ft/s", "-", ""), Text(r[7]));
        Assert.Equal(("es", "32.8 ft/s", "-", ""), Text(r[8]));
        Assert.Equal(("min", "2624.7 ft/s", "-", ""), Text(r[9]));
        Assert.Equal(("max", "2657.5 ft/s", "-", ""), Text(r[10]));
        Assert.Equal(("delta", "0.0 ft/s", "0.0 psi", ""), Text(r[11]));
        Assert.Equal(("39.5 gr", "39.50 gr", "", ""), Text(r[12]));
        Assert.DoesNotContain(r, x => x.IsShot && x.ChargeIndex == 1);   // its shots are off
        Assert.Equal(("Charge 3", "39.50 gr", "", ""), Text(r[13]));
    }

    [SampleFact]
    public void ShowStatsOff_ExpandedChargeHasNoStatsRows()
    {
        var vm = Fixture().Vm;
        vm.ToggleShotsCommand.Execute(vm.Rows[12]);   // 39.5 gr: expandedstats="false"
        Assert.Equal(16, vm.Rows.Count);
        Assert.Equal(("Shot #2", "2605.0 ft/s", "52214 psi", ""), Text(vm.Rows[14]));   // 794 m/s, 3600 bar
        Assert.Equal("Charge 3", vm.Rows[15].Property);
    }

    [SampleFact]
    public void Refresh_ReReadsTheDocument()
    {
        var (doc, vm) = Fixture();
        doc.SetAppendixTab(1, MeasurementEdit.SetChargeNote(LoadAppendix.Element(doc, 1)!, 0, "cold"));
        vm.Refresh();
        Assert.Equal("cold", vm.Rows[1].Note);
        Assert.True(vm.Rows[1].IsExpanded);
    }

    [SampleFact]
    public void Refresh_TabNoLongerMeasurement_HeaderOnly()
    {
        var (doc, vm) = Fixture();
        doc.SetAppendixTab(1, new XElement("note", new XAttribute("index", "1")));
        vm.Refresh();
        Assert.Single(vm.Rows);
        Assert.False(vm.CanEdit);
    }

    [SampleFact]
    public void Locked_CannotEdit()
    {
        var (doc, vm) = Fixture();
        Assert.True(vm.CanEdit);
        doc.Locked = true;
        vm.Refresh();
        Assert.False(vm.CanEdit);
    }
}
