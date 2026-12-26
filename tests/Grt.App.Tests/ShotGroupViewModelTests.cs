// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using SkiaSharp;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Calculate shot groups' view model: picture, reference distance and
/// scale, shots, point of aim, flyers, scoring, notes, undo, .shotgroup load/save and the unsaved-changes question.</summary>
public sealed class ShotGroupViewModelTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "grt-sgvm-" + Guid.NewGuid().ToString("N"));
    readonly FakeDialogs _dialogs = new();
    readonly ShotGroupPrefs _prefs = new();

    public ShotGroupViewModelTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    /// <summary>A target picture: white with a black grid line every 100 pixels, from 50 (so 0.5 is between lines).</summary>
    public static byte[] Target(int w = 1000, int h = 800, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var bmp = new SKBitmap(w, h);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.White);
            using var p = new SKPaint { Color = SKColors.Black, StrokeWidth = 2 };
            for (var x = 50; x < w; x += 100) c.DrawLine(x, 0, x, h, p);
            for (var y = 50; y < h; y += 100) c.DrawLine(0, y, w, y, p);
        }
        using var data = bmp.Encode(format, 95);
        return data.ToArray();
    }

    string PictureFile(int w = 1000, int h = 800)
    {
        var path = Path.Combine(_dir, "target.png");
        File.WriteAllBytes(path, Target(w, h));
        return path;
    }

    ShotGroupViewModel Vm(bool imperial = false) => new(_dialogs, _prefs, imperial);

    /// <summary>A 1000 × 800 picture, reference points 250 px apart, 25 mm: 0.1 mm per pixel.</summary>
    async Task<ShotGroupViewModel> Scaled(bool imperial = false)
    {
        var vm = Vm(imperial);
        _dialogs.PictureOpens.Enqueue(PictureFile());
        await vm.LoadPictureCommand.ExecuteAsync(null);
        vm.Click(0.1, 0.5);
        vm.Click(0.35, 0.5);
        vm.RefDistanceText = imperial ? (25 / 25.4).ToString(System.Globalization.CultureInfo.InvariantCulture) : "25";
        return vm;
    }

    [Fact]
    public void New_OneGroup_NoPicture_Hint()
    {
        var vm = Vm();
        Assert.Equal("Shot groups: measure & assess", vm.Title);
        Assert.Equal(["Group 1"], vm.GroupNames);
        Assert.False(vm.HasPicture);
        Assert.False(vm.Modified);
        Assert.Equal(Strings.Get("Sg_HintPicture"), vm.Hint);
        Assert.Equal("100", vm.ShootDistanceText);
        Assert.Equal(("m", "mm"), (vm.DistanceUnit, vm.LengthUnit));
        vm.Click(0.5, 0.5);
        Assert.Empty(vm.Group!.Points);
    }

    [Fact]
    public async Task LoadPicture_SetsPicture_ThenAsksForReference()
    {
        var vm = Vm();
        var path = PictureFile();
        _dialogs.PictureOpens.Enqueue(path);
        await vm.LoadPictureCommand.ExecuteAsync(null);
        Assert.Equal(("target.png", "png", 1000, 800), (vm.Sheet.Picture!.Name, vm.Sheet.Picture.Type, vm.Sheet.Picture.Width, vm.Sheet.Picture.Height));
        Assert.Equal(ShotGroupMode.Reference, vm.Mode);
        Assert.Equal(Strings.Get("Sg_HintRef1"), vm.Hint);
        Assert.True(vm.Modified);
        Assert.Equal("Shot groups: measure & assess - *[Shot group.shotgroup]", vm.Title);
        Assert.Equal(_dir, _prefs.Folder);
        Assert.Null(_dialogs.Errors.SingleOrDefault());
    }

    [Fact]
    public async Task LoadPicture_NotAPicture_Error()
    {
        var vm = Vm();
        var path = Path.Combine(_dir, "x.png");
        File.WriteAllText(path, "no picture");
        _dialogs.PictureOpens.Enqueue(path);
        await vm.LoadPictureCommand.ExecuteAsync(null);
        Assert.False(vm.HasPicture);
        Assert.Contains("x.png", Assert.Single(_dialogs.Errors));
    }

    /// <summary>Two clicks set the reference points (Pixel2Millimeter: 25 mm over 250 px = 0.1 mm/px); then shots.</summary>
    [Fact]
    public async Task Reference_TwoClicks_ScaleFromDistance()
    {
        var vm = await Scaled();
        Assert.Equal((0.1, 0.5, 0.35, 0.5), (vm.Sheet.Ref1X, vm.Sheet.Ref1Y, vm.Sheet.Ref2X, vm.Sheet.Ref2Y));
        Assert.Equal(ShotGroupMode.Shots, vm.Mode);
        Assert.Equal(25, vm.Sheet.RefDistanceMm);
        Assert.Equal(0.1, vm.Sheet.MmPerPixel, 12);
        Assert.Equal(Strings.Get("Sg_HintShots"), vm.Hint);

        // a new reference: the first click drops the old second point (no scale until the second click)
        vm.StartReferenceCommand.Execute(null);
        vm.Click(0.2, 0.2);
        Assert.Equal((0.2, 0.2, 0.2, 0.2), (vm.Sheet.Ref1X, vm.Sheet.Ref1Y, vm.Sheet.Ref2X, vm.Sheet.Ref2Y));
        Assert.Equal(0, vm.Sheet.MmPerPixel);
    }

    /// <summary>A reference end point dragged: the distance stays, the scale follows, one undo step for the
    /// drag; a group with its own reference moves its own, not the sheet's.</summary>
    [Fact]
    public async Task Reference_DraggedEndPoint_RescalesWithTheSameDistance_OneUndo()
    {
        var vm = await Scaled();
        var edits = 0;
        vm.Edited += () => edits++;
        vm.BeginDrag();
        vm.MoveReferencePoint(1, 0.5, 0.5);
        vm.MoveReferencePoint(1, 0.6, 0.5);
        Assert.Equal(0, edits);   // nothing until the drag ends
        vm.EndDrag();
        Assert.Equal(1, edits);
        Assert.Equal((0.1, 0.5, 0.6, 0.5), (vm.Sheet.Ref1X, vm.Sheet.Ref1Y, vm.Sheet.Ref2X, vm.Sheet.Ref2Y));
        Assert.Equal(25, vm.Sheet.RefDistanceMm);
        Assert.Equal(0.05, vm.Sheet.MmPerPixel, 12);   // 25 mm over 500 px now
        Assert.Equal(ShotGroupMode.Shots, vm.Mode);
        vm.UndoCommand.Execute(null);
        Assert.Equal(0.35, vm.Sheet.Ref2X);
        Assert.Equal(0.1, vm.Sheet.MmPerPixel, 12);

        // the second group's own reference: the first point moved, the sheet's (group 1's) untouched
        vm.AddGroupCommand.Execute(null);
        vm.BeginDrag();
        vm.MoveReferencePoint(0, 0.1, 0.3);
        vm.EndDrag();
        Assert.Equal((0.1, 0.3, 0.35, 0.5), (vm.Group!.Reference!.X1, vm.Group.Reference.Y1, vm.Group.Reference.X2, vm.Group.Reference.Y2));
        Assert.Equal((0.1, 0.5), (vm.Sheet.Ref1X, vm.Sheet.Ref1Y));
        Assert.Equal(0.1, vm.Sheet.MmPerPixelOf(vm.Sheet.Groups[0]), 12);
    }

    [Fact]
    public async Task Reference_SecondHint_AfterFirstClick()
    {
        var vm = Vm();
        _dialogs.PictureOpens.Enqueue(PictureFile());
        await vm.LoadPictureCommand.ExecuteAsync(null);
        vm.Click(0.2, 0.2);
        Assert.Equal(Strings.Get("Sg_HintRef2"), vm.Hint);
        Assert.Equal(ShotGroupMode.Reference, vm.Mode);
    }

    // Code review: a reference half set on one group is not finished on another.
    [Fact]
    public async Task Reference_AnotherGroupStartsTheReferenceAgain()
    {
        var vm = Vm();
        _dialogs.PictureOpens.Enqueue(PictureFile());
        await vm.LoadPictureCommand.ExecuteAsync(null);
        vm.Click(0.2, 0.2);
        vm.AddGroupCommand.Execute(null);
        Assert.Equal(Strings.Get("Sg_HintRef1"), vm.Hint);
        vm.GroupIndex = 0;
        Assert.Equal(Strings.Get("Sg_HintRef1"), vm.Hint);
    }

    /// <summary>Three shots: the stats rows as Render_Points_GroupTable, mm + MOA + MIL at 100 m.</summary>
    [Fact]
    public async Task Shots_StatRows()
    {
        var vm = await Scaled();
        vm.Click(0.5, 0.5);
        vm.Click(0.53, 0.5);
        vm.Click(0.5, 0.54);
        Assert.Equal(["#1", "#2", "#3"], vm.PointRows.Select(r => r.Text));
        Assert.Equal(["1", "2", "3"], vm.Group!.Points.Select(p => p.Caption));
        Assert.Equal(2, vm.PointIndex);
        var st = vm.Stats!;
        Assert.Equal(3, st.Count);
        // ES: (0.53,0.5)–(0.5,0.54) = hypot(30, 32) px = 43.86 px = 4.386 mm
        Assert.Equal(Math.Sqrt(30 * 30 + 32 * 32) * 0.1, st.EsMm, 9);
        var rows = vm.StatRows;
        Assert.Equal(["Distance", "ES (extreme spread)", "SD (standard deviation)", "Minimum", "Mean", "Width", "Height"], rows.Select(r => r.Caption));
        Assert.Equal("100 m", rows[0].Length);
        Assert.Equal(("4.39 mm", "0.151 MOA", "0.044 MIL"), (rows[1].Length, rows[1].Moa, rows[1].Mil));
        Assert.Equal("3.00 mm", rows[5].Length);
        Assert.Equal("3.20 mm", rows[6].Length);
    }

    [Fact]
    public async Task NoReference_PixelsOnly()
    {
        var vm = Vm();
        _dialogs.PictureOpens.Enqueue(PictureFile());
        await vm.LoadPictureCommand.ExecuteAsync(null);
        vm.IsShotsMode = true;
        vm.Click(0.5, 0.5);
        vm.Click(0.53, 0.5);
        Assert.Equal(["Distance", "ES (extreme spread)", Strings.Get("Sg_NoReference")], vm.StatRows.Select(r => r.Caption));
        Assert.Equal("30.0 px", vm.StatRows[1].Length);
    }

    /// <summary>Inches and yards when imperial; the file stays metric.</summary>
    [Fact]
    public async Task Imperial_InchesYards_StoredMetric()
    {
        var vm = await Scaled(imperial: true);
        Assert.Equal(25, vm.Sheet.RefDistanceMm, 9);
        Assert.Equal(("yd", "in"), (vm.DistanceUnit, vm.LengthUnit));
        Assert.Equal("100", vm.ShootDistanceText);   // a new imperial sheet starts at 100 yd, not 100 m
        Assert.Equal(91.44, vm.Sheet.ShootDistanceM, 9);
        vm.ShootDistanceText = "200";
        Assert.Equal(182.88, vm.Sheet.ShootDistanceM, 9);
        vm.ShootDistanceText = "100";
        vm.Click(0.5, 0.5);
        vm.Click(0.5254, 0.5);
        Assert.Equal("100 yd", vm.StatRows[0].Length);
        Assert.Equal("0.100 in", vm.StatRows[1].Length);
    }

    /// <summary>A click on a unit switches that box (yd ↔ m, in ↔ mm, the statistics with the lengths); the
    /// sheet stays metric and unmodified; the choice is kept in the prefs, and back at the app's unit it follows the app.</summary>
    [Fact]
    public async Task UnitClicks_SwitchEachBox_KeptInPrefs()
    {
        var vm = await Scaled(imperial: true);   // the app in inches: yd and in
        vm.Click(0.5, 0.5);
        vm.Click(0.5254, 0.5);
        vm.ChangeDistanceUnitCommand.Execute(null);
        Assert.Equal(("m", "in"), (vm.DistanceUnit, vm.LengthUnit));
        Assert.Equal("91.44", vm.ShootDistanceText);
        Assert.Equal("91.4 m", vm.StatRows[0].Length);
        Assert.Equal("0.100 in", vm.StatRows[1].Length);
        Assert.Equal(false, _prefs.DistanceImperial);
        Assert.Null(_prefs.LengthImperial);

        vm.ChangeLengthUnitCommand.Execute(null);
        Assert.Equal(("m", "mm"), (vm.DistanceUnit, vm.LengthUnit));
        Assert.Equal("25", vm.RefDistanceText);
        Assert.Equal("2.54 mm", vm.StatRows[1].Length);
        Assert.Equal(false, _prefs.LengthImperial);

        vm.ShootDistanceText = "300";   // typed in the clicked unit
        Assert.Equal(300, vm.Sheet.ShootDistanceM, 9);
        vm.RefDistanceText = "50";
        Assert.Equal(50, vm.Sheet.RefDistanceMm, 9);
        Assert.True(vm.Modified);   // the typing edits; the clicks alone don't (below)

        var again = Vm(imperial: true);   // a new window keeps the choice
        Assert.Equal(("m", "mm"), (again.DistanceUnit, again.LengthUnit));
        Assert.Equal(100, again.Sheet.ShootDistanceM);   // its new sheet starts at 100 m
        Assert.False(again.Modified);
        again.ChangeDistanceUnitCommand.Execute(null);
        again.ChangeLengthUnitCommand.Execute(null);
        Assert.False(again.Modified);
        Assert.Equal(100, again.Sheet.ShootDistanceM);
        Assert.Equal(("yd", "in"), (again.DistanceUnit, again.LengthUnit));
        Assert.Null(_prefs.DistanceImperial);   // back at the app's unit: follows the app again
        Assert.Null(_prefs.LengthImperial);
        Assert.Equal(("m", "mm"), (Vm().DistanceUnit, Vm().LengthUnit));   // and a metric app stays metric
    }

    /// <summary>New sheet (and the New command) in imperial: 100 yd, kept in metres.</summary>
    [Fact]
    public void New_Imperial_StartsAt100Yards()
    {
        var vm = Vm(imperial: true);
        Assert.Equal("100", vm.ShootDistanceText);
        Assert.Equal(91.44, vm.Sheet.ShootDistanceM, 9);
        vm.ShootDistanceText = "300";
        vm.ClearPicture();   // a fresh sheet, as the New command makes
        Assert.Equal(91.44, vm.Sheet.ShootDistanceM, 9);
        Assert.Equal(100, Vm().Sheet.ShootDistanceM);
    }

    [Fact]
    public async Task Distances_BadTextIgnored_CommaAccepted()
    {
        var vm = await Scaled();
        vm.ShootDistanceText = "abc";
        Assert.Equal(100, vm.Sheet.ShootDistanceM);
        vm.ShootDistanceText = "-5";
        Assert.Equal(100, vm.Sheet.ShootDistanceM);
        vm.ShootDistanceText = "300,5";
        Assert.Equal(300.5, vm.Sheet.ShootDistanceM);
    }

    [Fact]
    public async Task Undo_AddMoveDelete()
    {
        var vm = await Scaled();
        vm.Click(0.5, 0.5);
        vm.Click(0.6, 0.6);
        vm.UndoCommand.Execute(null);
        Assert.Single(vm.Group!.Points);

        vm.BeginDrag();
        vm.MovePoint(0, 0.52, 0.5);
        vm.MovePoint(0, 0.55, 0.51);
        vm.EndDrag();
        Assert.Equal((0.55, 0.51), (vm.Group!.Points[0].X, vm.Group.Points[0].Y));
        vm.UndoCommand.Execute(null);
        Assert.Equal((0.5, 0.5), (vm.Group!.Points[0].X, vm.Group.Points[0].Y));

        vm.PointSelection = 0;
        vm.DeletePointCommand.Execute(null);
        Assert.Empty(vm.Group!.Points);
        vm.UndoCommand.Execute(null);
        Assert.Single(vm.Group!.Points);
    }

    [Fact]
    public async Task Undo_UpToThePicture_ThenNothing()
    {
        var vm = Vm();
        Assert.False(vm.UndoCommand.CanExecute(null));
        _dialogs.PictureOpens.Enqueue(PictureFile());
        await vm.LoadPictureCommand.ExecuteAsync(null);
        Assert.True(vm.UndoCommand.CanExecute(null));
        vm.UndoCommand.Execute(null);
        Assert.False(vm.HasPicture);
        Assert.False(vm.UndoCommand.CanExecute(null));
    }

    /// <summary>A flyer leaves the analysis but stays in the list; scoring as GRT's ComputeScore.</summary>
    [Fact]
    public async Task Flyer_AndScoring()
    {
        var vm = await Scaled();
        vm.Click(0.5, 0.5);
        vm.Click(0.51, 0.5);
        vm.Click(0.9, 0.9);
        Assert.Equal(3, vm.Stats!.Count);
        vm.PointFlyer = true;
        Assert.Equal(2, vm.Stats!.Count);
        Assert.Equal("#3 (flyer)", vm.PointRows[2].Text);
        Assert.True(vm.Group!.Points[2].Flyer);
        Assert.Equal(2, vm.PointIndex);

        Assert.Equal("-", vm.ScoreText);
        Assert.Equal(0, vm.PointScoreIndex);
        vm.PointScoreIndex = 12;
        Assert.Equal("10X", vm.Group!.Points[2].Score);
        vm.PointSelection = 0;
        vm.PointScoreIndex = 10;
        vm.PointSelection = 1;
        vm.PointScoreIndex = 1;
        Assert.Equal("19/20 (with 1 x '10X')", vm.ScoreText);
        Assert.Equal(["no scoring", "0 (miss)", "1"], ShotGroupViewModel.ScoreNames.Take(3));
    }

    [Fact]
    public async Task Poa_OnePerGroup_DeviationRows()
    {
        var vm = await Scaled();
        vm.Click(0.5, 0.5);
        vm.Click(0.52, 0.5);
        vm.IsPoaMode = true;
        vm.Click(0.51, 0.45);
        Assert.Equal(ShotGroupMode.Shots, vm.Mode);
        vm.IsPoaMode = true;
        vm.Click(0.51, 0.40);
        Assert.Single(vm.Group!.Points, p => p.PointOfAim);
        Assert.Equal((0.51, 0.40), (vm.Group!.Poa!.X, vm.Group.Poa.Y));
        Assert.Equal("POA (point of aim)", vm.PointRows[2].Text);
        Assert.Equal(["POA (Horizontal)", "POA (Vertical)"], vm.StatRows.TakeLast(2).Select(r => r.Caption));
        Assert.Equal(2, vm.Stats!.Count);
    }

    /// <summary>The point of aim set before any shot took the first list slot, so the first shot read "#2" in the
    /// Options list while its picture caption said "1". The list shows the caption now: the two match, also after a
    /// delete, and a point without a caption still counts the shots before it.</summary>
    [Fact]
    public async Task Poa_SetFirst_ListNumbersTheShotsAsThePicture()
    {
        var vm = await Scaled();
        vm.IsPoaMode = true;
        vm.Click(0.51, 0.45);
        vm.Click(0.5, 0.5);
        vm.Click(0.52, 0.5);
        Assert.Equal(["POA (point of aim)", "#1", "#2"], vm.PointRows.Select(r => r.Text));
        Assert.Equal(["", "1", "2"], vm.Group!.Points.Select(p => p.Caption));
        vm.PointFlyer = true;
        Assert.Equal("#2 (flyer)", vm.PointRows[2].Text);

        vm.PointSelection = 1;
        vm.DeletePointCommand.Execute(null);
        Assert.Equal(["POA (point of aim)", "#2 (flyer)"], vm.PointRows.Select(r => r.Text));
        Assert.Equal(["", "2"], vm.Group!.Points.Select(p => p.Caption));

        var noCaptions = vm.Sheet with
        {
            Groups = [vm.Group with { Points = vm.Group.Points.Select(p => p with { Caption = "" }).ToList() }],
        };
        var path = Path.Combine(_dir, "no captions.shotgroup");
        ShotGroupFile.Save(path, [noCaptions]);
        Assert.True(await vm.OpenFileAsync(path));
        Assert.Equal(["POA (point of aim)", "#1 (flyer)"], vm.PointRows.Select(r => r.Text));
    }

    [Fact]
    public async Task Groups_AddDeleteRename()
    {
        var vm = await Scaled();
        vm.AddGroupCommand.Execute(null);
        Assert.Equal(["Group 1", "Group 2"], vm.GroupNames);
        Assert.Equal(1, vm.GroupIndex);
        vm.Click(0.3, 0.3);
        Assert.Single(vm.Sheet.Groups[1].Points);
        Assert.Empty(vm.Sheet.Groups[0].Points);
        vm.GroupName = "Lot B";
        Assert.Equal(["Group 1", "Lot B"], vm.GroupNames);
        Assert.Equal("Lot B", vm.Group!.Name);
        vm.GroupSelection = 0;
        vm.DeleteGroupCommand.Execute(null);
        Assert.Equal(["Lot B"], vm.GroupNames);
        Assert.Equal(0, vm.GroupIndex);
        vm.GroupSelection = -1;   // a refilled list: the selection stays
        Assert.Equal(0, vm.GroupIndex);
    }

    [Fact]
    public async Task Options_ToggleTheGroupsFlags_Undoable()
    {
        var vm = await Scaled();
        Assert.True(vm.ShowSd1);
        vm.ShowSd1 = false;
        vm.ShowSd3 = true;
        vm.ShowFlyerTendency = true;
        Assert.False(vm.Group!.ShowSd1);
        Assert.True(vm.Group.ShowSd3 && vm.Group.ShowFlyerTendency);
        vm.UndoCommand.Execute(null);
        Assert.False(vm.Group!.ShowFlyerTendency);
    }

    [Fact]
    public async Task Notes_AddEditDelete_PragmasFilled()
    {
        var vm = await Scaled();
        vm.Click(0.5, 0.5);
        vm.Click(0.53, 0.5);
        _dialogs.OnEditNote = t => t;
        await vm.AddNoteCommand.ExecuteAsync(null);
        var n = Assert.Single(vm.Group!.Notes);
        Assert.Equal("~~Group.Name~~: ES ~~Group.ES~~", n.Text);
        Assert.Equal("Group 1: ES 3.00 mm", vm.NoteText(vm.Group, n));
        Assert.Contains("~~Group.SDMOA~~", _dialogs.NotePragmas[0]);
        Assert.Equal(["#1 ~~Group.Name~~: ES ~~Group.ES~~"], vm.NoteRows);

        _dialogs.OnEditNote = _ => "Width ~~Group.Width~~";
        await vm.EditNoteCommand.ExecuteAsync(null);
        Assert.Equal("Width 3.00 mm", vm.NoteText(vm.Group!, vm.Group!.Notes[0]));

        _dialogs.OnEditNote = _ => null;
        await vm.EditNoteAtAsync(0);
        Assert.Equal("Width ~~Group.Width~~", vm.Group!.Notes[0].Text);

        vm.DeleteNoteCommand.Execute(null);
        Assert.Empty(vm.Group!.Notes);
    }

    [Fact]
    public async Task Notes_EditorOptions_SavedWithOneUndo()
    {
        var vm = await Scaled();
        _dialogs.OnEditNote = t => t;
        await vm.AddNoteCommand.ExecuteAsync(null);
        _dialogs.OnEditNote = null;
        _dialogs.OnEditNoteStyle = n => n with
        {
            Text = "big", TextSize = 24, TextFont = "Arial", ForeColor = "#000000", BackColor = "#ffff00",
            BorderColor = "#ff0000", Border = 0, Alpha = 0.5,
        };
        await vm.EditNoteAtAsync(0);
        var n = vm.Group!.Notes[0];
        Assert.Equal(("big", 24.0, "Arial", "#000000", "#ffff00", "#ff0000", 0, 0.5),
            (n.Text, n.TextSize, n.TextFont, n.ForeColor, n.BackColor, n.BorderColor, n.Border, n.Alpha));
        Assert.Equal((0.05, 0.75, 0.3, 0.12), (n.X, n.Y, n.W, n.H));   // the editor leaves the box where it is
        vm.UndoCommand.Execute(null);
        Assert.Equal(12.0, vm.Group!.Notes[0].TextSize);
    }

    [Theory]
    [InlineData(2, 0.5, 0.4, 0.1, 0.1, 0.4, 0.3)]     // bottom-right: top-left stays
    [InlineData(0, 0.2, 0.15, 0.2, 0.15, 0.2, 0.07)]  // top-left: bottom-right stays
    [InlineData(1, 0.6, 0.0, 0.1, 0.0, 0.5, 0.22)]    // top-right
    [InlineData(3, 0.0, 0.5, 0.0, 0.1, 0.4, 0.4)]     // bottom-left
    [InlineData(2, 0.0, 0.0, 0.1, 0.1, 0.01, 0.01)]   // past the opposite corner: the smallest box
    public async Task ResizeNote_MovesOneCorner(int corner, double x, double y, double ex, double ey, double ew, double eh)
    {
        var vm = await Scaled();
        _dialogs.OnEditNote = t => t;
        await vm.AddNoteCommand.ExecuteAsync(null);
        vm.MoveNote(0, 0.1, 0.1);
        vm.ResizeNote(0, corner, x, y);
        vm.ResizeNote(0, corner, x, y);   // again from the new box: the same answer
        var n = vm.Group!.Notes[0];
        Assert.Equal(ex, n.X, 6);
        Assert.Equal(ey, n.Y, 6);
        Assert.Equal(ew, n.W, 6);
        Assert.Equal(eh, n.H, 6);
    }

    [Theory]
    [InlineData(2.5, 2.5)]
    [InlineData(0.1, 0.5)]    // the smallest
    [InlineData(99, 20)]      // the largest
    public async Task ResizeStatsBox_SetsTheSheetsTextSize_AndMovesTheBox(double size, double expected)
    {
        var vm = await Scaled();
        var edits = 0;
        vm.Edited += () => edits++;
        vm.BeginDrag();
        vm.ResizeStatsBox(size, 0.2, 0.3);
        vm.ResizeStatsBox(size, 0.25, 0.35);
        vm.EndDrag();
        Assert.Equal(expected, vm.Sheet.StatisticSize);
        Assert.Equal((0.25, 0.35), (vm.Group!.StatsTextLeft, vm.Group.StatsTextTop));
        Assert.Equal(1, edits);
        vm.UndoCommand.Execute(null);
        Assert.Equal(1, vm.Sheet.StatisticSize);
    }

    /// <summary>A group added before there is a reference shares the one set later, whichever group it is set on.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Reference_AddedGroupFirst_ReferenceIsShared(int setOn)
    {
        var vm = Vm();
        _dialogs.PictureOpens.Enqueue(PictureFile());
        await vm.LoadPictureCommand.ExecuteAsync(null);
        vm.AddGroupCommand.Execute(null);
        vm.GroupIndex = setOn;
        vm.StartReferenceCommand.Execute(null);
        vm.Click(0.1, 0.5);
        vm.Click(0.35, 0.5);                                       // 250 px
        vm.RefDistanceText = "25";

        foreach (var i in new[] { 0, 1 })
        {
            vm.GroupIndex = i;
            Assert.Equal("25", vm.RefDistanceText);
            Assert.Equal(0.1, vm.Sheet.MmPerPixelOf(vm.Group), 12);
        }
    }

    /// <summary>A group that has no scale of its own follows a later change of the shared one.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Reference_SharedDistanceChanged_EveryGroupWithoutItsOwnFollows(int changedOn)
    {
        var vm = await Scaled();                                   // 25 mm over 250 px
        vm.AddGroupCommand.Execute(null);
        vm.GroupIndex = changedOn;
        vm.RefDistanceText = "50";
        Assert.All(vm.Sheet.Groups, g => Assert.Equal(0.2, vm.Sheet.MmPerPixelOf(g), 12));
        Assert.Equal(50, vm.Sheet.RefDistanceMm);
    }

    /// <summary>A saved file with a blank second group (made before this fix) shares the first group's scale.</summary>
    [Fact]
    public async Task Reference_OpenedFileWithABlankGroup_SharesTheScale()
    {
        var made = await Scaled();
        var sheet = made.Sheet with
        {
            Groups = [.. made.Sheet.Groups, new ShotGroup("Group 2") { Reference = new ShotReference(0, 0, 0, 0, 0) }],
        };
        var path = Path.Combine(_dir, "blank.shotgroup");
        ShotGroupFile.Save(path, [sheet]);

        var vm = Vm();
        Assert.True(await vm.OpenFileAsync(path));
        vm.GroupIndex = 1;
        Assert.Equal("25", vm.RefDistanceText);
        Assert.Equal(0.1, vm.Sheet.MmPerPixelOf(vm.Group), 12);
        vm.RefDistanceText = "50";
        Assert.All(vm.Sheet.Groups, g => Assert.Equal(0.2, vm.Sheet.MmPerPixelOf(g), 12));
    }

    /// <summary>Each group keeps its own reference; a new group starts with the active one's.</summary>
    [Fact]
    public async Task Reference_PerGroup_NewGroupCopiesActive()
    {
        var vm = await Scaled();                                   // Group 1: 25 mm over 250 px
        vm.AddGroupCommand.Execute(null);
        Assert.Equal(1, vm.GroupIndex);
        Assert.Equal(0.1, vm.Sheet.MmPerPixelOf(vm.Group), 12);
        Assert.Equal("25", vm.RefDistanceText);

        vm.StartReferenceCommand.Execute(null);
        vm.Click(0.1, 0.5);
        vm.Click(0.6, 0.5);                                        // 500 px
        vm.RefDistanceText = "10";
        Assert.Equal(0.02, vm.Sheet.MmPerPixelOf(vm.Group), 12);
        vm.IsShotsMode = true;
        vm.Click(0.5, 0.5);
        Assert.Equal(0.02, vm.Stats!.MmPerPixel, 12);

        vm.GroupIndex = 0;
        Assert.Equal("25", vm.RefDistanceText);
        Assert.Equal(0.1, vm.Sheet.MmPerPixelOf(vm.Group), 12);
        Assert.Equal(0.1, vm.Sheet.MmPerPixel, 12);                // the sheet's is the first group's
        vm.GroupIndex = 1;
        Assert.Equal("10", vm.RefDistanceText);

        // rotating keeps every group's scale; a new picture clears them all
        vm.RotateRightCommand.Execute(null);
        Assert.Equal(0.02, vm.Sheet.MmPerPixelOf(vm.Sheet.Groups[1]), 9);
        Assert.Equal(0.1, vm.Sheet.MmPerPixelOf(vm.Sheet.Groups[0]), 9);
        vm.SetPicture(vm.Sheet.Picture!);
        Assert.All(vm.Sheet.Groups, g => Assert.Equal(0, vm.Sheet.MmPerPixelOf(g)));
    }

    /// <summary>Rotate right turns the picture and everything on it: (x, y) → (1 − y, x).</summary>
    [Fact]
    public async Task Rotate_PictureAndPoints()
    {
        var vm = await Scaled();
        vm.Click(0.2, 0.3);
        var mm = vm.Sheet.MmPerPixel;
        vm.RotateRightCommand.Execute(null);
        Assert.Equal((800, 1000), (vm.Sheet.Picture!.Width, vm.Sheet.Picture.Height));
        Assert.Equal(0.7, vm.Group!.Points[0].X, 12);
        Assert.Equal(0.2, vm.Group.Points[0].Y, 12);
        Assert.Equal(mm, vm.Sheet.MmPerPixel, 9);
        vm.RotateLeftCommand.Execute(null);
        Assert.Equal((1000, 800), (vm.Sheet.Picture!.Width, vm.Sheet.Picture.Height));
        Assert.Equal(0.2, vm.Group!.Points[0].X, 12);
        Assert.Equal(0.3, vm.Group.Points[0].Y, 12);
    }

    [Fact]
    public async Task SaveAs_ThenOpen_SameSheets()
    {
        var vm = await Scaled();
        vm.Click(0.5, 0.5);
        var path = Path.Combine(_dir, "range day.shotgroup");
        _dialogs.ShotGroupSaves.Enqueue(path);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Shot group.shotgroup", _dialogs.SuggestedNames.Last());
        Assert.False(vm.Modified);
        Assert.Equal("Shot groups: measure & assess - [range day.shotgroup]", vm.Title);
        Assert.True(File.Exists(path));

        var other = Vm();
        _dialogs.ShotGroupOpens.Enqueue(path);
        await other.OpenCommand.ExecuteAsync(null);
        Assert.Equal(path, other.Path);
        Assert.False(other.Modified);
        Assert.Equal(ShotGroupFile.Text(vm.Sheets), ShotGroupFile.Text(other.Sheets));
        Assert.Equal(25, other.Sheet.RefDistanceMm);
        Assert.Single(other.Group!.Points);
        Assert.False(other.UndoCommand.CanExecute(null));

        // Save again: no dialog
        other.Click(0.6, 0.6);
        await other.SaveCommand.ExecuteAsync(null);
        Assert.False(other.Modified);
        Assert.Equal(2, ShotGroupFile.Load(path).Sheets[0].Groups[0].Points.Count);
    }

    [Fact]
    public async Task Open_BadFile_ErrorAndUnchanged()
    {
        var vm = await Scaled();
        var path = Path.Combine(_dir, "bad.shotgroup");
        File.WriteAllText(path, "not xml");
        Assert.False(await vm.OpenFileAsync(path));
        Assert.Contains("bad.shotgroup", Assert.Single(_dialogs.Errors));
        Assert.True(vm.HasPicture);
    }

    /// <summary>GRT's "Content changed": Back stays, Discard goes, Yes saves first.</summary>
    [Fact]
    public async Task CanClose_AsksWhenChanged()
    {
        var vm = Vm();
        Assert.True(await vm.CanCloseAsync());
        Assert.Empty(_dialogs.Asked);

        vm.AddGroupCommand.Execute(null);
        Assert.False(await vm.CanCloseAsync());
        Assert.Equal("Shot group.shotgroup", _dialogs.Asked.Last());
        _dialogs.ShotGroupChanged.Enqueue(SaveChoice.Discard);
        Assert.True(await vm.CanCloseAsync());

        var path = Path.Combine(_dir, "s.shotgroup");
        _dialogs.ShotGroupChanged.Enqueue(SaveChoice.Save);
        _dialogs.ShotGroupSaves.Enqueue(path);
        Assert.True(await vm.CanCloseAsync());
        Assert.True(File.Exists(path));

        // Open over unsaved changes asks first; Back keeps them
        vm.AddGroupCommand.Execute(null);
        _dialogs.ShotGroupOpens.Enqueue(path);
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal(3, vm.Sheet.Groups.Count);
    }

    [Fact]
    public async Task New_ClearsAfterAsking()
    {
        var vm = await Scaled();
        _dialogs.ShotGroupChanged.Enqueue(SaveChoice.Discard);
        await vm.NewCommand.ExecuteAsync(null);
        Assert.False(vm.HasPicture);
        Assert.False(vm.Modified);
        Assert.Null(vm.Path);
    }

    [Fact]
    public async Task SavePicture_UsesTheWindowsWriter()
    {
        var vm = await Scaled();
        var written = new List<string>();
        vm.PictureWriter = written.Add;
        var path = Path.Combine(_dir, "out.png");
        _dialogs.PictureSaves.Enqueue(path);
        await vm.SavePictureCommand.ExecuteAsync(null);
        Assert.Equal([path], written);
        Assert.Equal("Shot group.png", _dialogs.PictureNames.Last());
    }

    [Fact]
    public async Task SavePicture_SuggestsASafeName_KeepingPeriodsAndSpaces()
    {
        var vm = await Scaled();
        vm.PictureWriter = _ => { };
        vm.Sheets = [vm.Sheet with { Title = "New sheet: x/y 1.5 [a]" }];
        await vm.SavePictureCommand.ExecuteAsync(null);
        Assert.Equal("New sheet- x-y 1.5 [a].png", _dialogs.PictureNames.Last());
    }

    [Fact]
    public async Task PointSize_CtrlWheel_Clamped()
    {
        var vm = await Scaled();
        vm.ScalePointSize(2);
        Assert.Equal(13, vm.Sheet.PointSize, 9);
        for (var i = 0; i < 20; i++) vm.ScalePointSize(2);
        Assert.Equal(100, vm.Sheet.PointSize);
    }

    [Fact]
    public void Images_JpegStaysJpeg_RotateSwapsSize()
    {
        var pic = ShotGroupImages.FromBytes("t.jpg", Target(300, 200, SKEncodedImageFormat.Jpeg))!;
        Assert.Equal(("jpeg", 300, 200), (pic.Type, pic.Width, pic.Height));
        var turned = ShotGroupImages.Rotate(pic, right: false)!;
        Assert.Equal(("jpeg", 200, 300), (turned.Type, turned.Width, turned.Height));
        Assert.Null(ShotGroupImages.FromBytes("x", [1, 2, 3]));
    }

    /// <summary>The distance boxes follow the load grid's number rule (one comma is a decimal point, more is no
    /// number); "abc", 0 or a negative distance goes back to the sheet's value instead of staying in the box.</summary>
    [Fact]
    public async Task Distance_BadEntry_BackToTheSheet()
    {
        var vm = await Scaled(imperial: true);
        foreach (var bad in new[] { "1,2,3", "abc", "0", "-5" })
        {
            vm.ShootDistanceText = bad;
            Assert.Equal(91.44, vm.Sheet.ShootDistanceM, 9);
            Assert.Equal("100", vm.ShootDistanceText);
        }
        vm.ShootDistanceText = "200,5";
        Assert.Equal(200.5 * 0.9144, vm.Sheet.ShootDistanceM, 9);
        var refBefore = vm.RefDistanceText;
        vm.RefDistanceText = "-1";
        Assert.Equal(refBefore, vm.RefDistanceText);
        Assert.Equal(25, vm.Sheet.RefDistanceMm, 9);
    }
}
