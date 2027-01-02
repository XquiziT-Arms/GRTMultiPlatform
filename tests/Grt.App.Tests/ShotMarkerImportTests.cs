// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Import;
using Grt.Core.Import.ShotMarker;
using Grt.Core.Report;
using Grt.Engine;
using SkiaSharp;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Add ▸ ShotMarker and Measurement ▸ Import ▸ ShotMarker on the ladder sample, with ShotMarker's own sample
/// exports: each ticked string a Measurement tab and a Shot group tab.</summary>
public sealed class ShotMarkerImportTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly LoadDocument _doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
    readonly string _dir = Directory.CreateTempSubdirectory("grt-sm-").FullName;
    readonly DocumentViewModel _vm;

    public ShotMarkerImportTests()
    {
        _ws.Add(_doc);
        Directory.CreateDirectory(Path.Combine(_dir, "doku", "en", "report"));
        File.WriteAllText(Path.Combine(_dir, "doku", "en", "report", "default-full.txt"), "====== Load ======\n~~load~~");
        _vm = new DocumentViewModel(_ws, _doc, _noDb, TestUserDb.Unused(), _dialogs, a => a(),
            pages: new ReportPages(Path.Combine(_dir, "doku"), "en"));
    }

    public void Dispose() { _vm.Dispose(); _ws.Dispose(); _noDb.Dispose(); Directory.Delete(_dir, true); }

    static string Tar => ShotMarkerFixtures.Path(ShotMarkerFixtures.Tar);
    static string Csv => ShotMarkerFixtures.Path(ShotMarkerFixtures.Csv);

    IReadOnlyList<AppendixTab> Tabs => LoadAppendix.Read(_doc);

    [SampleFact]
    public async Task AddMenu_TheTarsThreeStrings_EachAMeasurementTabAndAShotGroupTab_OneUndo()
    {
        var before = Tabs.Count;
        _dialogs.ImportFiles.Enqueue([Tar]);
        await _vm.AddShotMarkerTabCommand.ExecuteAsync(null);
        Assert.Equal(["Add ShotMarker strings (*.csv, *.tar)…"], _dialogs.ImportTitles);
        Assert.Equal([ImportFileKind.ShotMarker], _dialogs.ImportKinds);
        var picker = Assert.Single(_dialogs.ShotMarkerImports);
        Assert.Equal(3, picker.Rows.Count);
        Assert.All(picker.Rows, r => Assert.True(r.Tick));   // one target on the frame: all ticked
        Assert.False(picker.HasPoints);
        Assert.Equal("From: SM_export_Sep_21.tar", picker.From);
        Assert.Equal("1000 yd", picker.Rows[0].Distance);

        var added = Tabs.Skip(before).ToList();
        Assert.Equal(6, added.Count);
        var names = picker.Rows.Select(r => r.Name).ToList();
        for (var i = 0; i < 3; i++)
        {
            var m = Assert.IsType<MeasurementTab>(added[2 * i]);
            Assert.Equal("ShotMarker " + names[i], m.Title);
            var charge = Assert.Single(m.Charges);
            Assert.Equal(names[i], charge.Name);
            Assert.True(charge.MassKg > 0);   // the ladder's masses, as the other imports
            var g = Assert.IsType<ShotGroupTab>(added[2 * i + 1]);
            Assert.True(g.HasPicture);
            Assert.Equal("ShotMarker " + names[i], g.Title);
        }
        Assert.Equal(before + 1, _vm.SelectedTab);   // the first new tab
        Assert.Empty(_dialogs.Errors);

        _doc.Undo();
        Assert.Equal(before, Tabs.Count);
    }

    [SampleFact]
    public async Task TheSheet_HoldsTheImpactsWithoutSighters_AndShotMarkersFigures()
    {
        var before = Tabs.Count;
        _dialogs.ImportFiles.Enqueue([Tar]);
        await _vm.AddShotMarkerTabCommand.ExecuteAsync(null);
        var s = ShotMarkerImport.Read(Tar, new List<string>())[0];
        var sheet = ShotGroupFile.Sheet(LoadAppendix.Element(_doc, before + 1)!);
        var g = Assert.Single(sheet.Groups);
        Assert.Equal(s.Shots.Count(sh => sh.IsImported), g.Points.Count);
        Assert.Contains("Mean radius", g.Notes.Single().Text);
        Assert.Equal(s.DistanceMetres, sheet.ShootDistanceM, 6);
        using var bmp = SKBitmap.Decode(sheet.Picture!.Data);
        Assert.Equal(sheet.Picture.Width, bmp.Width);
        Assert.Equal(sheet.Picture.Height, bmp.Height);
    }

    [SampleFact]
    public async Task OnlyTheTickedStrings_AndCancelAddsNothing()
    {
        var before = Tabs.Count;
        _dialogs.ShotMarkerAnswer = vm => false;
        _dialogs.ImportFiles.Enqueue([Tar]);
        await _vm.AddShotMarkerTabCommand.ExecuteAsync(null);
        Assert.Equal(before, Tabs.Count);
        Assert.False(_doc.CanUndo);

        _dialogs.ShotMarkerAnswer = vm =>
        {
            vm.NoneCommand.Execute(null);
            Assert.False(vm.CanImport);
            vm.Rows[1].Tick = true;
            return true;
        };
        _dialogs.ImportFiles.Enqueue([Tar]);
        await _vm.AddShotMarkerTabCommand.ExecuteAsync(null);
        var added = Tabs.Skip(before).ToList();
        Assert.Equal(2, added.Count);
        Assert.Equal("ShotMarker " + _dialogs.ShotMarkerImports[^1].Rows[1].Name, added[0].Title);
    }

    [SampleFact]
    public async Task TheCsv_FourPointsOnOneFrame_TicksTheShootersPoint()
    {
        _dialogs.ShotMarkerAnswer = vm =>
        {
            Assert.True(vm.HasPoints);
            var point = vm.SelectedPoint!;
            Assert.All(vm.Rows, r => Assert.Equal(r.String.FiringPoint is null || r.String.FiringPoint == point.Code, r.Tick));
            var other = vm.Points.First(p => p != point);
            vm.SelectedPoint = other;
            Assert.All(vm.Rows, r => Assert.Equal(r.String.FiringPoint is null || r.String.FiringPoint == other.Code, r.Tick));
            return false;
        };
        _dialogs.ImportFiles.Enqueue([Csv]);
        await _vm.AddShotMarkerTabCommand.ExecuteAsync(null);
        Assert.Single(_dialogs.ShotMarkerImports);
    }

    [SampleFact]
    public async Task AFileWithNoStrings_SaysSo_AndAddsNothing()
    {
        var before = Tabs.Count;
        var path = Path.Combine(_dir, "empty.csv");
        File.WriteAllText(path, "a,b,c\n");
        _dialogs.ImportFiles.Enqueue([path]);
        await _vm.AddShotMarkerTabCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.ShotMarkerImports);
        Assert.Equal(before, Tabs.Count);
        Assert.Single(_dialogs.Errors);
        Assert.StartsWith("No ShotMarker strings found in empty.csv", _dialogs.Errors[0]);
    }

    [SampleFact]
    public async Task FromTheGallery_TheTarIsOffered_AndImportedWithoutAFileDialog()
    {
        GalleryEdit.AddPicturesTab(_doc, "Files", GalleryEdit.File("SM_export_Sep_21.tar", File.ReadAllBytes(Tar)));
        GalleryEdit.AddPicturesTab(_doc, "Files", GalleryEdit.File("other.xlsx", "x"u8.ToArray()));
        var before = Tabs.Count;
        var device = _vm.AddMenuItems().OfType<TabMenuItem>().Single(i => i.Header == "Add ShotMarker strings (*.csv, *.tar)…");
        var pick = device.Children![1]!.Children!.Single()!;
        Assert.Equal("SM_export_Sep_21.tar", pick.Header);
        await _vm.AddImportFromGalleryCommand.ExecuteAsync(pick.Parameter);
        Assert.Empty(_dialogs.ImportTitles);
        Assert.Equal(6, Tabs.Count - before);
    }

    [SampleFact]
    public async Task MeasurementImport_AddsTheTabs_LeavingThisTabsCharges()
    {
        var tab = new MeasurementTabViewModel(_doc, (MeasurementTab)Tabs[0], () => UnitSet.Metric, _dialogs);
        var charges = ((MeasurementTab)Tabs[0]).Charges.Count;
        var before = Tabs.Count;
        _dialogs.ImportFiles.Enqueue([Tar]);
        await tab.ImportAsync(ImportDevice.ShotMarker);
        Assert.Equal(charges, ((MeasurementTab)Tabs[0]).Charges.Count);
        Assert.Equal(6, Tabs.Count - before);
        _doc.Undo();
        Assert.Equal(before, Tabs.Count);
    }

    [SampleFact]
    public async Task ImportSaveReopen_KeepsTheTabs()
    {
        _dialogs.ImportFiles.Enqueue([Tar]);
        await _vm.AddShotMarkerTabCommand.ExecuteAsync(null);
        var path = Path.Combine(_dir, "sm.grtload");
        GrtLoadFile.Save(_doc, path);
        var back = GrtLoadFile.Open(path);
        var tabs = LoadAppendix.Read(back);
        Assert.Equal(Tabs.Select(t => (t.GetType(), t.Title)), tabs.Select(t => (t.GetType(), t.Title)));
        for (var i = 0; i < tabs.Count; i++)
        {
            if (tabs[i] is not ShotGroupTab) continue;
            var a = ShotGroupFile.Sheet(LoadAppendix.Element(_doc, i)!);
            var b = ShotGroupFile.Sheet(LoadAppendix.Element(back, i)!);
            Assert.Equal(a.Groups[0].Points.Count, b.Groups[0].Points.Count);
            Assert.Equal(a.Groups[0].Points.Select(p => (p.Flyer, p.Score)), b.Groups[0].Points.Select(p => (p.Flyer, p.Score)));
            Assert.Equal(a.RefDistanceMm, b.RefDistanceMm, 6);
            Assert.Equal(a.PointSize, b.PointSize, 6);
            Assert.Equal(a.Picture!.Data, b.Picture!.Data);
            Assert.Equal(a.Groups[0].Notes.Single().Text, b.Groups[0].Notes.Single().Text);
        }
        var m = tabs.OfType<MeasurementTab>().Last();
        Assert.Equal(Tabs.OfType<MeasurementTab>().Last().Charges[0].Shots.Select(s => (s.Name, s.Note)), m.Charges[0].Shots.Select(s => (s.Name, s.Note)));
    }

    [Fact]
    public void TheRenderer_DrawsThePictureAtTheLayoutsSize()
    {
        foreach (var s in ShotMarkerImport.Read(Tar, new List<string>()))
        {
            var face = ShotMarkerImport.Face(s);
            var r = ShotMarkerRenderer.Render(s, face, RenderOptions.ForGrt);
            var p = TargetLayout.Projection(s, face, RenderOptions.ForGrt);
            Assert.Equal(p, r.Projection);
            using var bmp = SKBitmap.Decode(r.Png);
            Assert.Equal((p.PixelWidth, p.PixelHeight), (bmp.Width, bmp.Height));
            Assert.Equal((r.Width, r.Height), (bmp.Width, bmp.Height));
        }
    }

    /// <summary>The model above says the furniture exists; this says it is visible. Both are
    /// needed. The first version of that model-only test passed against a face whose polys
    /// carried colour "b" — which the renderer draws as a zero-area FILL, and whose label it
    /// strokes white on a white board. Every assertion above held and the rendered picture was
    /// blank. Only a pixel can tell those two apart.</summary>
    [Fact]
    public void TheGenericFacesFurnitureActuallyRendersAsVisibleInk()
    {
        TargetFace g = TargetFaceLibrary.Generic(1887, 1908);
        var s = new SmString("s1", "empty", DateTimeOffset.UnixEpoch, "GENERIC", 300, "yd",
                             1887, 1908, 7.82, null, Array.Empty<SmShot>(), null);

        var r = ShotMarkerRenderer.Render(s, g, new RenderOptions(DrawFurniture: false));
        using SKBitmap bmp = SKBitmap.Decode(r.Png);

        double arm = Math.Min(1887, 1908) * 0.04;
        Assert.True(DarkPixels(bmp, r.Projection, -arm, 0, arm, 0) > 0, "horizontal cross arm drew nothing");
        Assert.True(DarkPixels(bmp, r.Projection, 0, -arm, 0, arm) > 0, "vertical cross arm drew nothing");

        // The bar, its end ticks and the label, taken as one box across the bottom-left
        // corner where Generic() puts them.
        TargetPoly bar = g.Polys.Last(p => p.Points.Count == 2 && p.Points[0].YMm == p.Points[1].YMm);
        TargetText label = Assert.Single(g.Texts);
        Assert.True(
            DarkPixels(bmp, r.Projection,
                       bar.Points[0].XMm, bar.Points[0].YMm,
                       bar.Points[1].XMm, label.YMm + label.SizeMm) > 0,
            "scale bar and its label drew nothing");
    }

    /// <summary>Counts pixels darker than mid-grey inside an mm-space box. The board is white
    /// and its own edge lies on the canvas border, so anything dark inside is furniture.</summary>
    private static int DarkPixels(SKBitmap bmp, TargetProjection p,
                                  double x1Mm, double y1Mm, double x2Mm, double y2Mm)
    {
        var (fx1, fy1) = p.ToFraction(Math.Min(x1Mm, x2Mm), Math.Max(y1Mm, y2Mm));
        var (fx2, fy2) = p.ToFraction(Math.Max(x1Mm, x2Mm), Math.Min(y1Mm, y2Mm));

        // Two pixels of slack: a 1 px stroke centred on the mathematical line can land just
        // outside a box drawn exactly on that line.
        int left = Math.Max(0, (int)(fx1 * bmp.Width) - 2);
        int top = Math.Max(0, (int)(fy1 * bmp.Height) - 2);
        int right = Math.Min(bmp.Width - 1, (int)(fx2 * bmp.Width) + 2);
        int bottom = Math.Min(bmp.Height - 1, (int)(fy2 * bmp.Height) + 2);

        int dark = 0;
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
            {
                SKColor c = bmp.GetPixel(x, y);
                if ((c.Red + c.Green + c.Blue) / 3 < 128) dark++;
            }
        return dark;
    }
}
