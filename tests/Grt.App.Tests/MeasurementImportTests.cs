// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Import;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Measurement ▸ Import on the ladder sample (masses 3.7389 … 3.7648 g) with the three-charge fixture tab.</summary>
public sealed class MeasurementImportTests : IDisposable
{
    readonly FakeDialogs _dialogs = new();
    readonly LoadDocument _doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
    readonly MeasurementTabViewModel _vm;
    readonly string _dir = Directory.CreateTempSubdirectory("grt-import-").FullName;

    public MeasurementImportTests() =>
        _vm = new(_doc, (MeasurementTab)LoadAppendix.Read(_doc)[0], () => UnitSet.Metric, _dialogs);

    public void Dispose() => Directory.Delete(_dir, true);

    MeasurementTab Stored => (MeasurementTab)LoadAppendix.Read(_doc)[0];
    string[] Names => Stored.Charges.Select(c => c.Name).ToArray();

    string Write(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    [SampleFact]
    public async Task TwoFiles_AppendedInOrder_LadderMasses_OneUndo()
    {
        _dialogs.ImportFiles.Enqueue([Write("a.csv", ImportFixtures.Caldwell), Write("b.csv", ImportFixtures.Caldwell)]);
        await _vm.ImportAsync(ImportDevice.Caldwell);
        Assert.Equal(["Import Caldwell readings (*.csv)…"], _dialogs.ImportTitles);
        Assert.Equal([ImportFileKind.Csv], _dialogs.ImportKinds);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "Caldwell 1", "Caldwell 2", "Caldwell 1", "Caldwell 2"], Names);
        double[] masses = [3.738897106985812e-3, 3.745376997985787e-3, 3.738897106985812e-3, 3.745376997985787e-3];   // the index restarts for each file
        var stored = Stored.Charges.Skip(3).Select(c => c.MassKg).ToArray();
        Assert.Equal(masses.Length, stored.Length);
        for (var i = 0; i < masses.Length; i++) Assert.Equal(masses[i], stored[i], 15);
        Assert.Equal("Caldwell \"a.csv\"", Stored.Charges[3].Note);
        Assert.Empty(_dialogs.Errors);
        _doc.Undo();
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3"], Names);
        Assert.False(_doc.CanUndo);
    }

    /// <summary>Imported charges show their shots and summary right away, as the file stores them (imports show
    /// both).</summary>
    [SampleFact]
    public async Task ImportedCharges_ShowTheirShots_AsStored()
    {
        _dialogs.ImportFiles.Enqueue([Write("a.csv", ImportFixtures.Caldwell)]);
        await _vm.ImportAsync(ImportDevice.Caldwell);
        Assert.All(Stored.Charges.Skip(3), c => Assert.True(c.Expanded && c.ShowStats));
        var headers = _vm.Rows.Where(r => r.Kind == MeasurementRowKind.Charge && r.ChargeIndex >= 3).ToArray();
        Assert.Equal(2, headers.Length);
        Assert.All(headers, r => Assert.True(r.IsExpanded));
    }

    [SampleFact]
    public async Task Cancelled_NothingHappens()
    {
        await _vm.ImportAsync(ImportDevice.MagnetoSpeed);
        Assert.Equal(["Import MagnetoSpeed readings (*.csv)…"], _dialogs.ImportTitles);
        Assert.False(_doc.CanUndo);
        Assert.Empty(_dialogs.Errors);
    }

    [SampleFact]
    public async Task ProChrono_AsksTheUnits_ClosingImportsNothing()
    {
        var path = Write("p.csv", ImportFixtures.ProChrono);
        _dialogs.ImportFiles.Enqueue([path]);
        _dialogs.Units.Enqueue(null);
        await _vm.ImportAsync(ImportDevice.ProChrono);
        Assert.False(_doc.CanUndo);

        _dialogs.ImportFiles.Enqueue([path]);
        _dialogs.Units.Enqueue(false);
        await _vm.ImportAsync(ImportDevice.ProChrono);
        var charge = Stored.Charges[3];
        Assert.Equal("Load A", charge.Name);
        Assert.Equal(838.29144, charge.Shots[0].VelocityMs, 9);
        Assert.Equal(3.738897106985812e-3, charge.MassKg, 15);
    }

    [SampleFact]
    public async Task GarminXero_OneGroupPerFile_LadderMasses_FpsAskedOnce()
    {
        _dialogs.ImportFiles.Enqueue([Write("Xero 1.csv", ImportFixtures.GarminXero), Write("Xero 2.csv", ImportFixtures.GarminXero)]);
        _dialogs.GarminUnits.Enqueue(false);
        await _vm.ImportAsync(ImportDevice.GarminXero);
        Assert.Equal(["Add Garmin Xero measurements (*.csv, *.xls, *.xlsx)…"], _dialogs.ImportTitles);
        Assert.Equal([ImportFileKind.Excel], _dialogs.ImportKinds);
        Assert.Equal(1, _dialogs.GarminUnitsAsked);
        Assert.Empty(_dialogs.Units);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "Xero 1", "Xero 2"], Names);
        var charge = Stored.Charges[3];
        Assert.Equal("Garmin Xero \"Xero 1.csv\" – windy", charge.Note);
        Assert.Equal(2835.8 * 0.3048, charge.Shots[0].VelocityMs, 9);
        Assert.Equal(3.738897106985812e-3, charge.MassKg, 15);
        Assert.Equal(3.738897106985812e-3, Stored.Charges[4].MassKg, 15);   // the index restarts for each file
        Assert.Empty(_dialogs.Errors);
        _doc.Undo();
        Assert.Equal(3, Stored.Charges.Count);
    }

    [SampleFact]
    public async Task FxConnect_OneGroupPerString_ExcludedShotKept_LadderMasses()
    {
        _dialogs.ImportFiles.Enqueue([Write("FX 1.csv", ImportFixtures.FxConnect)]);
        await _vm.ImportAsync(ImportDevice.FxConnect);
        Assert.Equal(["Add FX Chronograph measurements (*.csv)…"], _dialogs.ImportTitles);
        Assert.Equal([ImportFileKind.Csv], _dialogs.ImportKinds);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "Federal 22LR 510", "Sellier & Bellot Subsonic HP"], Names);
        var charge = Stored.Charges[3];
        Assert.Equal("FX Chronograph \"FX 1.csv\" – Bergara B14R – 2026-10-15 18:12 – 40.00 gr", charge.Note);
        Assert.Equal(383.16, charge.Shots[0].VelocityMs, 9);
        Assert.Equal(3, charge.Shots.Count);
        Assert.Equal(3.738897106985812e-3, charge.MassKg, 15);
        Assert.Empty(_dialogs.Errors);
    }

    [SampleFact]
    public async Task PressureTrace_OneGroupPerFile_PtcFilter_LadderGoesOnAcrossFiles()
    {
        _dialogs.ImportFiles.Enqueue([Write("a.ptc", ImportFixtures.PressureTrace), Write("b.ptc", ImportFixtures.PressureTrace)]);
        await _vm.ImportAsync(ImportDevice.PressureTrace);
        Assert.Equal(["Import PressureTrace II readings"], _dialogs.ImportTitles);
        Assert.Equal([ImportFileKind.PressureTrace], _dialogs.ImportKinds);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "150.00 grain", "150.00 grain"], Names);
        var charge = Stored.Charges[3];
        Assert.Equal("PressureTrace II \"a.ptc\" Rem 03A4 30-06 24 inch", charge.Note);
        Assert.Equal(2733 * 0.3048, charge.Shots[0].VelocityMs, 9);
        Assert.Equal(46929.25 * 0.06894757293168361, charge.Shots[0].PressureBar, 9);
        // GRT's PressureTrace import gives the second file the second ladder mass (one series per file)
        Assert.Equal(3.738897106985812e-3, charge.MassKg, 15);
        Assert.Equal(3.745376997985787e-3, Stored.Charges[4].MassKg, 15);
        Assert.Empty(_dialogs.Errors);
        _doc.Undo();
        Assert.Equal(3, Stored.Charges.Count);
    }

    [SampleFact]
    public async Task GRTrace_GroupPerCharge_GrtraceFilter_MassFromTheFile()
    {
        _dialogs.ImportFiles.Enqueue([Write("t.grtrace", ImportFixtures.GRTrace)]);
        await _vm.ImportAsync(ImportDevice.GRTrace);
        Assert.Equal(["Add GRTrace measurements"], _dialogs.ImportTitles);
        Assert.Equal([ImportFileKind.GRTrace], _dialogs.ImportKinds);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "", ""], Names);
        var charge = Stored.Charges[3];
        Assert.Equal("GRTrace \"t.grtrace\" DEVA Clone", charge.Note);
        Assert.Equal(784.25040000000558, charge.Shots[0].VelocityMs, 9);
        Assert.Equal("30-06 03A4", charge.Shots[0].Name);
        Assert.Equal(3720.268221753498, charge.Shots[0].PressureBar, 9);
        // the file's own powder charge, not the ladder
        Assert.Equal(49 * 0.00006479891, charge.MassKg, 15);
        Assert.Equal(50 * 0.00006479891, Stored.Charges[4].MassKg, 15);
        Assert.Empty(_dialogs.Errors);
        _doc.Undo();
        Assert.Equal(3, Stored.Charges.Count);
    }

    [SampleFact]
    public async Task Athlon_OneGroupPerFile_ExcelFilter_LadderMasses()
    {
        string Sample(string name) => Path.Combine(Samples.Root, "validation", "chrono", "Athlon", name);
        _dialogs.ImportFiles.Enqueue([Sample("1_38863.xlsx"), Sample("Rifle_92705 (1).xlsx")]);
        await _vm.ImportAsync(ImportDevice.Athlon);
        Assert.Equal(["Add Athlon Rangecraft measurements (*.xlsx)…"], _dialogs.ImportTitles);
        Assert.Equal([ImportFileKind.Excel], _dialogs.ImportKinds);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "1", "Rifle"], Names);
        var charge = Stored.Charges[3];
        Assert.Equal("Athlon Rangecraft \"1_38863.xlsx\" – 139.0 gr – carica 39.2", charge.Note);
        Assert.Equal(810.3, charge.Shots[0].VelocityMs, 9);
        Assert.Equal(2547.6 * 0.3048, Stored.Charges[4].Shots[0].VelocityMs, 9);
        Assert.Equal(3.738897106985812e-3, charge.MassKg, 15);
        Assert.Equal(0, _dialogs.GarminUnitsAsked);
        Assert.Empty(_dialogs.Errors);
    }

    /// <summary>An imported FX shot can be left out of the summary (right-click) and its velocity edited (click).</summary>
    [SampleFact]
    public async Task FxConnect_ImportedShot_CanBeExcluded_AndEdited()
    {
        _dialogs.ImportFiles.Enqueue([Write("FX 1.csv", ImportFixtures.FxConnect)]);
        await _vm.ImportAsync(ImportDevice.FxConnect);
        var shot = _vm.Rows.First(r => r.IsShot && r.ChargeIndex == 3 && !r.IsExcluded);
        var exclude = _vm.MenuFor(shot).Single(m => m.Header == Strings.Get("Meas_Exclude"));
        Assert.True(exclude.IsEnabled);
        exclude.Command!.Execute(exclude.Parameter);
        Assert.True(Stored.Charges[3].Shots[shot.ShotIndex].Excluded);
        Assert.True(_vm.CanEditCell(_vm.Rows.First(r => r.IsShot && r.ChargeIndex == 3), MeasurementField.Value));
    }

    /// <summary>A session recorded with the Xero on m/s and the app on FPS is labelled FPS.</summary>
    [SampleFact]
    public async Task GarminXero_SpeedsAreMs_FpsFilesTakenAsMetres_MsFileUnchanged()
    {
        var ms = ImportFixtures.GarminXero.Replace("(FPS)", "(M/S)").Replace("2835.8", "864.4");
        _dialogs.ImportFiles.Enqueue([Write("a.csv", ImportFixtures.GarminXero), Write("m.csv", ms), Write("b.csv", ImportFixtures.GarminXero)]);
        _dialogs.GarminUnits.Enqueue(true);
        await _vm.ImportAsync(ImportDevice.GarminXero);
        Assert.Equal(1, _dialogs.GarminUnitsAsked);
        Assert.Equal(["a", "m", "b"], Names[3..]);
        Assert.Equal([2835.8, 864.4, 2835.8], Stored.Charges.Skip(3).Select(c => c.Shots[0].VelocityMs));
        Assert.Empty(_dialogs.Errors);
    }

    [SampleFact]
    public async Task GarminXero_SpeedsAreMs_MpsFileUnchanged()
    {
        var mps = ImportFixtures.GarminXero.Replace("(FPS)", "(MPS)").Replace("2835.8", "819.5");
        _dialogs.ImportFiles.Enqueue([Write("a.csv", ImportFixtures.GarminXero), Write("mps.csv", mps)]);
        _dialogs.GarminUnits.Enqueue(true);
        await _vm.ImportAsync(ImportDevice.GarminXero);
        Assert.Equal(1, _dialogs.GarminUnitsAsked);
        Assert.Equal([2835.8, 819.5], Stored.Charges.Skip(3).Select(c => c.Shots[0].VelocityMs));
    }

    [SampleFact]
    public async Task GarminXero_MsOrMpsHeaders_NotAsked()
    {
        _dialogs.ImportFiles.Enqueue([Write("m.csv", ImportFixtures.GarminXero.Replace("(FPS)", "(M/S)")),
            Write("mps.csv", ImportFixtures.GarminXero.Replace("(FPS)", "(MPS)"))]);
        await _vm.ImportAsync(ImportDevice.GarminXero);
        Assert.Equal(0, _dialogs.GarminUnitsAsked);
        Assert.Equal(2835.8, Stored.Charges[3].Shots[0].VelocityMs, 9);
        Assert.Equal(2835.8, Stored.Charges[4].Shots[0].VelocityMs, 9);
    }

    [SampleFact]
    public async Task GarminXero_UnitsQuestionClosed_ImportsNothing()
    {
        _dialogs.ImportFiles.Enqueue([Write("a.csv", ImportFixtures.GarminXero)]);
        _dialogs.GarminUnits.Enqueue(null);
        await _vm.ImportAsync(ImportDevice.GarminXero);
        Assert.Equal(1, _dialogs.GarminUnitsAsked);
        Assert.False(_doc.CanUndo);
        Assert.Empty(_dialogs.Errors);
    }

    [SampleFact]
    public async Task GarminXero_DamagedXlsAndXlsx_SameLocalizedProblem_OthersImport()
    {
        var bad = Path.Combine(_dir, "bad.xls");
        File.WriteAllBytes(bad, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[1024]]);
        var badX = Path.Combine(_dir, "bad.xlsx");
        File.WriteAllBytes(badX, [(byte)'P', (byte)'K', 3, 4, .. new byte[100]]);
        _dialogs.ImportFiles.Enqueue([bad, badX, Write("g.csv", ImportFixtures.GarminXero)]);
        _dialogs.GarminUnits.Enqueue(false);
        await _vm.ImportAsync(ImportDevice.GarminXero);
        var damaged = Strings.Get("Import_Damaged");
        Assert.NotEqual("Import_Damaged", damaged);
        Assert.Equal([$"bad.xls: {damaged}\nbad.xlsx: {damaged}"], _dialogs.Errors);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "g"], Names);
    }

    [SampleFact]
    public async Task GarminXero_UnknownUnit_Refused_OthersImport()
    {
        _dialogs.ImportFiles.Enqueue([Write("kmh.csv", ImportFixtures.GarminXero.Replace("(FPS)", "(KM/H)")), Write("g.csv", ImportFixtures.GarminXero)]);
        _dialogs.GarminUnits.Enqueue(false);
        await _vm.ImportAsync(ImportDevice.GarminXero);
        Assert.Equal(["kmh.csv: the speed unit \"KM/H\" cannot be read; only FPS, MPS and M/S can"], _dialogs.Errors);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "g"], Names);
    }

    [SampleFact]
    public async Task GarminXero_OtherFormat_NothingFound()
    {
        _dialogs.ImportFiles.Enqueue([Write("c.csv", ImportFixtures.Caldwell)]);
        await _vm.ImportAsync(ImportDevice.GarminXero);
        Assert.Equal(["No measurements found in c.csv"], _dialogs.Errors);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public async Task NothingImportable_NamedInTheMessage_OthersImport()
    {
        _dialogs.ImportFiles.Enqueue([Write("empty.csv", "a,b,c\n"), Write("c.csv", ImportFixtures.Caldwell)]);
        await _vm.ImportAsync(ImportDevice.Caldwell);
        Assert.Equal(["No measurements found in empty.csv"], _dialogs.Errors);
        Assert.Equal(5, Stored.Charges.Count);
    }

    [SampleFact]
    public async Task MissingFile_NamedWithTheError_OthersImport()
    {
        _dialogs.ImportFiles.Enqueue([Path.Combine(_dir, "gone.csv"), Write("c.csv", ImportFixtures.Caldwell)]);
        await _vm.ImportAsync(ImportDevice.Caldwell);
        Assert.StartsWith("gone.csv: ", Assert.Single(_dialogs.Errors));
        Assert.Equal(5, Stored.Charges.Count);
    }

    [SampleFact]
    public async Task LabradarFolder_TitleReportsAndTracks_Mass0()
    {
        _dialogs.Folders.Enqueue(ImportFixtures.WriteLabradar(_dir));
        await _vm.ImportAsync(ImportDevice.LabradarFolder);
        Assert.Equal(["Add Labradar measurements"], _dialogs.ImportTitles);
        var charge = Stored.Charges[3];
        Assert.Equal(("Series 1", 0.0), (charge.Name, charge.MassKg));
        Assert.Equal(2, charge.Shots.Count);
        Assert.Empty(_dialogs.Errors);
    }

    [SampleFact]
    public async Task LabradarFolder_NoReports_SaysSo()
    {
        _dialogs.Folders.Enqueue(_dir);
        await _vm.ImportAsync(ImportDevice.LabradarFolder);
        Assert.Equal([$"No measurements found in {_dir}"], _dialogs.Errors);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public async Task LockedWhileTheDialogIsOpen_AddsNothing()
    {
        _dialogs.ImportFiles.Enqueue([Write("c.csv", ImportFixtures.Caldwell)]);
        _dialogs.OnImportFiles = () => _doc.Locked = true;
        await _vm.ImportAsync(ImportDevice.Caldwell);
        _doc.Locked = false;
        Assert.Equal(3, Stored.Charges.Count);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public async Task Locked_AsksNothing()
    {
        _doc.Locked = true;
        await _vm.ImportAsync(ImportDevice.Caldwell);
        Assert.Empty(_dialogs.ImportTitles);
    }
}
