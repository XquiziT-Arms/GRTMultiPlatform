// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>LabRadar series in the Measurement table: the V-column picker, the chosen column and track rows.</summary>
public class MeasurementColumnsViewModelTests
{
    const string Xml = """
        <appendix>
          <Measurement index="1" title="M">
            <charge name="Series 1" value="0" expanded="true" menu="V0;V20;V50" menuvalue="V20" menuunit="yard">
              <shot name="Shot0001" velocity="800" pressure="0" V0="800" V20="790.5" />
              <shot name="Shot0002" velocity="810" pressure="0" V0="810" />
              <shot name="Shot0003" velocity="820" pressure="0" V0="820" V20="810.5">
                <track time="0" velo="820" dist="0" /><track time="1.25" velo="815" dist="0.9144" />
              </shot>
            </charge>
            <charge name="Plain" value="0.003" expanded="true"><shot name="" velocity="700" pressure="0" /></charge>
          </Measurement>
        </appendix>
        """;

    readonly LoadDocument _doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), Xml);
    readonly FakeDialogs _dialogs = new();
    readonly MeasurementTabViewModel _vm;

    public MeasurementColumnsViewModelTests() =>
        _vm = new(_doc, (MeasurementTab)LoadAppendix.Read(_doc)[0], () => UnitSet.Metric, _dialogs);

    MeasurementTab Stored => (MeasurementTab)LoadAppendix.Read(_doc)[0];
    MeasurementRow Row(string property) => _vm.Rows.First(r => r.Property == property);
    MeasurementRow Series => Row("Series 1");

    [SampleFact]
    public void ChargeRow_HasThePicker_NoAddShot()
    {
        Assert.Equal((true, false), (Series.HasMenu, Series.CanAddShot));
        Assert.Equal(["V0", "V20", "V50"], Series.MenuItems);
        Assert.Equal("V20", Series.MenuValue);
        Assert.Equal((false, true), (Row("Plain").HasMenu, Row("Plain").CanAddShot));
    }

    [SampleFact]
    public void ShotRows_ShowTheChosenColumn_MissingIsBlank()
    {
        Assert.Equal(("790.5 m/s", "790.5"), (Row("Shot0001").Value, Row("Shot0001").ValueEdit));
        Assert.Equal(("", ""), (Row("Shot0002").Value, Row("Shot0002").ValueEdit));
    }

    [SampleFact]
    public void StatsRows_FollowTheColumn() =>
        Assert.Equal("800.5 m/s", _vm.Rows.First(r => r.IsStat && r.ChargeIndex == 0).Value);

    [SampleFact]
    public void SetColumn_WritesOneUndoStep_RowsFollow()
    {
        _vm.SetColumn(Series, "V0");
        Assert.Equal("V0", Stored.Charges[0].MenuValue);
        Assert.Equal("810.0 m/s", Row("Shot0002").Value);
        Assert.Equal("V0", Series.MenuValue);
        _doc.Undo();
        Assert.Equal("V20", Stored.Charges[0].MenuValue);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void SetColumn_SameOrUnknownColumn_WritesNothing()
    {
        _vm.SetColumn(Series, "V20");
        _vm.SetColumn(Series, "V99");
        _vm.SetColumn(Row("Plain"), "V0");
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void ShotValue_WritesTheChosenColumn()
    {
        Assert.True(_vm.Commit(Row("Shot0002"), MeasurementField.Value, "805"));
        Assert.Equal((805.0, 810.0), (Stored.Charges[0].Shots[1].Values["V20"], Stored.Charges[0].Shots[1].VelocityMs));
        Assert.Equal("805.0 m/s", Row("Shot0002").Value);
    }

    [SampleFact]
    public void AddShot_MenuCharge_WritesNothing()
    {
        _vm.AddShotCommand.Execute(Series);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void ShotWithTrack_ExpandsToTrackRows()
    {
        var shot = Row("Shot0003");
        Assert.Equal((true, false), (shot.HasTrack, Row("Shot0001").HasTrack));
        Assert.DoesNotContain(_vm.Rows, r => r.IsTrack);
        _vm.ToggleCommand.Execute(shot);
        Assert.True(Row("Shot0003").IsExpanded);
        var tracks = _vm.Rows.Where(r => r.IsTrack).ToList();
        Assert.Equal([("Track #1", "820.0 m/s", "0.00 yd", "0.0000 ms"), ("Track #2", "815.0 m/s", "1.00 yd", "1.2500 ms")],
            tracks.Select(r => (r.Property, r.Value, r.Pressure, r.Note)));
        Assert.Equal((0, 2, 1), (tracks[1].ChargeIndex, tracks[1].ShotIndex, tracks[1].TrackIndex));
        Assert.Equal(_vm.Rows.ToList().IndexOf(Row("Shot0003")) + 1, _vm.Rows.ToList().IndexOf(tracks[0]));
        _vm.ToggleCommand.Execute(Row("Shot0003"));
        Assert.DoesNotContain(_vm.Rows, r => r.IsTrack);
        Assert.True(Series.IsExpanded);   // the charge stays open
    }

    [SampleFact]
    public void TrackRows_AreEditable()
    {
        _vm.ToggleCommand.Execute(Row("Shot0003"));
        Assert.True(_vm.CanEditCell(Row("Track #2"), MeasurementField.Note));
        Assert.False(_vm.CanEditCell(Row("Track #2"), MeasurementField.Name));
        Assert.Equal("1.2500", MeasurementTabViewModel.EditText(Row("Track #2"), MeasurementField.Note));
        Assert.True(_vm.Commit(Row("Track #2"), MeasurementField.Value, "812"));
        Assert.True(_vm.Commit(Row("Track #2"), MeasurementField.Pressure, "2"));
        Assert.True(_vm.Commit(Row("Track #2"), MeasurementField.Note, "1.5"));
        var p = Stored.Charges[0].Shots[2].Track[1];
        Assert.Equal(812, p.VelocityMs, 9);
        Assert.Equal(1.8288, p.DistM, 9);
        Assert.Equal(1.5, p.TimeMs, 9);
        Assert.Contains(_vm.Rows, r => r.IsTrack);   // the edits keep the track rows open
    }

    [SampleFact]
    public async Task TrackRow_MenuAndDelete_LeaveTheChargeAlone()
    {
        _vm.ToggleCommand.Execute(Row("Shot0003"));
        var track = Row("Track #1");
        Assert.DoesNotContain(_vm.MenuFor(track), i => i.Command == _vm.DeleteCommand || i.Command == _vm.CutCommand);
        _dialogs.Confirms.Enqueue(true);   // would delete the charge
        await _vm.DeleteCommand.ExecuteAsync(track);
        _vm.CutCommand.Execute(track);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void Chart_UsesTheChosenColumn() =>
        Assert.Equal([790.5, 0, 810.5], _vm.Picture!.Charges[0].Shots.Select(s => s.VelocityMs));
    const string Diagram = "\"Series 1\": Show tracking diagram";

    MeasurementRow DiagramRow => _vm.Rows.Single(r => r.IsDiagram);

    [SampleFact]
    public void DiagramRow_AfterTheShotsAndTracks_BeforeTheStats()
    {
        _vm.ToggleCommand.Execute(Row("Shot0003"));
        var rows = _vm.Rows.ToList();
        var at = rows.IndexOf(DiagramRow);
        Assert.Equal(rows.FindLastIndex(r => r.IsTrack) + 1, at);
        Assert.True(rows[at + 1].IsStat);
        Assert.Equal(0, DiagramRow.ChargeIndex);
        Assert.DoesNotContain(rows, r => r.IsDiagram && r.ChargeIndex == 1);   // Plain has no tracks
    }

    [SampleFact]
    public void DiagramRow_PictureHasEveryShotsTrack_NoHighlightUntilATrackIsOpen()
    {
        var p = DiagramRow.Diagram!;
        Assert.Equal([0, 0, 2], p.Tracks.Select(t => t.Count));
        Assert.Equal((-1, "V20", "yard"), (p.Highlight, p.MenuValue, p.MenuUnit));
        _vm.ToggleCommand.Execute(Row("Shot0003"));
        Assert.Equal(2, DiagramRow.Diagram!.Highlight);
    }

    [SampleFact]
    public void DiagramRow_HighlightsTheLastShotOpened()
    {
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), Xml.Replace(
            """V20="790.5" />""", """V20="790.5"><track time="0" velo="800" dist="0" /></shot>"""));
        var vm = new MeasurementTabViewModel(doc, (MeasurementTab)LoadAppendix.Read(doc)[0], () => UnitSet.Metric, _dialogs);
        MeasurementRow R(string p) => vm.Rows.First(r => r.Property == p);
        vm.ToggleCommand.Execute(R("Shot0003"));
        vm.ToggleCommand.Execute(R("Shot0001"));
        Assert.Equal(0, vm.Rows.Single(r => r.IsDiagram).Diagram!.Highlight);
        vm.ToggleCommand.Execute(R("Shot0001"));
        Assert.Equal(2, vm.Rows.Single(r => r.IsDiagram).Diagram!.Highlight);
    }

    [SampleFact]
    public void DiagramRow_OnlyWhileTheChargeIsOpen()
    {
        _vm.ToggleShotsCommand.Execute(Series);
        Assert.DoesNotContain(_vm.Rows, r => r.IsDiagram);
    }

    [SampleFact]
    public void DiagramRow_NotEditable_MenuIsTheShowOptions()
    {
        var d = DiagramRow;
        Assert.All(Enum.GetValues<MeasurementField>(), f => Assert.False(_vm.CanEditCell(d, f)));
        Assert.False(d.HasToggle);
        Assert.Equal(["\"Series 1\": Show shots", Diagram, "\"Series 1\": Show summary", "Import", "Chrono vs. simulation…"], _vm.MenuFor(d).Select(i => AltText.Plain(i.Header)));
    }

    [SampleFact]
    public async Task DiagramRow_CutCopyPasteDelete_DoNothing()
    {
        var d = DiagramRow;
        _vm.CopyCommand.Execute(Row("Plain"));
        _vm.PasteCommand.Execute(d);
        _dialogs.Confirms.Enqueue(true);
        await _vm.DeleteCommand.ExecuteAsync(d);
        _vm.CutCommand.Execute(d);
        Assert.False(_doc.CanUndo);
        var clip = new MeasurementClipboard();
        var vm = new MeasurementTabViewModel(_doc, Stored, () => UnitSet.Metric, _dialogs, clip);
        vm.CopyCommand.Execute(vm.Rows.Single(r => r.IsDiagram));
        Assert.Null(clip.Item);
    }

    [SampleFact]
    public void Menu_ShowTrackingDiagram_OnEveryRowOfASeriesWithTracks()
    {
        _vm.ToggleCommand.Execute(Row("Shot0003"));
        foreach (var r in _vm.Rows.Where(r => r.ChargeIndex == 0))
            Assert.True(_vm.MenuFor(r).Single(i => AltText.Plain(i.Header) == Diagram).IsChecked);
        Assert.DoesNotContain(_vm.MenuFor(Row("Plain")), i => i.Header.Contains("Tracking"));
        Assert.Equal(["\"Series 1\": Show shots", Diagram, "\"Series 1\": Show summary"], _vm.MenuFor(Series).Take(3).Select(i => AltText.Plain(i.Header)));
    }

    [SampleFact]
    public void Menu_ShowTrackingDiagram_FlipsTheOptionAsOneUndoStep()
    {
        var item = _vm.MenuFor(Series).Single(i => AltText.Plain(i.Header) == Diagram);
        item.Command!.Execute(item.Parameter);
        Assert.False(Stored.Charges[0].ShowTrackingDiagram);
        Assert.DoesNotContain(_vm.Rows, r => r.IsDiagram);
        Assert.False(_vm.MenuFor(Series).Single(i => AltText.Plain(i.Header) == Diagram).IsChecked);
        _vm.MenuFor(Series).Single(i => AltText.Plain(i.Header) == Diagram).Command!.Execute(Series);
        Assert.True(Stored.Charges[0].ShowTrackingDiagram);
        Assert.Contains(_vm.Rows, r => r.IsDiagram);
        _doc.Undo();
        _doc.Undo();
        _vm.Refresh();
        Assert.True(Stored.Charges[0].ShowTrackingDiagram);
        Assert.False(_doc.CanUndo);
    }
}
