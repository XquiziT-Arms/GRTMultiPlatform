// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Powder Calibration's BNP1 mode: model switch, base and Ba, the Ba-only fit, warnings, and Save to
/// bnp1-powders.json (never GRT's database).</summary>
public sealed class PowderCalibrationBnp1ViewModelTests : IDisposable
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("gmp-calbnp1-");
    readonly UserDb _user;
    readonly Bnp1PowderStore _store;
    readonly Settings _settings;

    public PowderCalibrationBnp1ViewModelTests()
    {
        _user = new UserDb(Directory.CreateDirectory(Path.Combine(_dir.FullName, "user")).FullName);
        _store = Bnp1PowderStore.Load(Path.Combine(_dir.FullName, "bnp1-powders.json"));
        _settings = new Settings { Model = InteriorModel.Bnp1, Bnp1Powder = _store.Resolve };
        _store.SeedSettings = _settings;
    }

    public void Dispose() => _dir.Delete(true);

    PowderCalibrationViewModel Vm(string file, Settings? s = null, bool store = true) =>
        new(s ?? _settings, _user, new FakeDialogs(), () => [], _ => { }, new CalibrationPrefs { Files = [file] }, file, null,
            store ? () => _store : () => null);

    /// <summary><see cref="Vm(string, Settings?, bool)"/> that answers Save's question for the User line's name with these, in turn.</summary>
    PowderCalibrationViewModel Naming(string file, params string[] names)
    {
        var dialogs = new FakeDialogs();
        foreach (var n in names) dialogs.TextAnswers.Enqueue(n);
        return new(_settings, _user, dialogs, () => [], _ => { }, new CalibrationPrefs { Files = [file] }, file, null, () => _store);
    }

    /// <summary>Puts a Ba into the load file itself, as picking a User line does.</summary>
    static void SetLoadBa(string path, Bnp1Entry e)
    {
        var doc = new LoadDocument(GrtLoadFile.Open(path).Xml);
        Bnp1LoadBa.Set(doc, e);
        GrtLoadFile.Save(doc, path);
    }

    string Saved(string name = "a", bool book = false, double g1bc = -1)
    {
        var load = XDocument.Load(book ? Samples.Load(Samples.Ladder)
            : Samples.NotInBook(Samples.Load(Samples.Ladder), _dir.FullName));   // seeded, not a book powder
        if (g1bc >= 0)
        {
            var bc = new LoadDocument(load);
            bc.SetNumber("projectile", "g1bc", g1bc);
            bc.SetNumber("projectile", "g7bc", 0);
            load = bc.Snapshot();
        }
        var mc = GrtLoad.Parse(load).P.mc;
        var tab = new XElement("measurement", new XAttribute("index", 5), new XAttribute("title", "Measurement"));
        int i = 0;
        foreach (var kg in new[] { mc * 0.98, mc })
            tab.Add(new XElement("charge", new XAttribute("name", $"C{++i}"), new XAttribute("value", kg.ToString("R", Inv)),
                new XElement("shot", new XAttribute("name", "Shot #1"), new XAttribute("velocity", "800"), new XAttribute("pressure", "0"))));
        load.Descendants("appendix").Single().Add(tab);
        var path = Path.Combine(_dir.FullName, name + ".grtload");
        GrtLoadFile.Save(new LoadDocument(load), path);
        return path;
    }

    static PowderName KeyOf(string path) => PowderModel.From(GrtLoadFile.Open(path).Xml).Key;

    /// <summary><see cref="Saved"/> with another powder name.</summary>
    string SavedAs(string name, string powder)
    {
        var doc = new LoadDocument(GrtLoadFile.Open(Saved(name)).Xml);
        doc.Set("propellant", "pname", powder);
        var path = Path.Combine(_dir.FullName, name + ".grtload");
        GrtLoadFile.Save(doc, path);
        return path;
    }

    // With an older powder remembered in the list, the window picked that one (unmarked in the tree), so
    // Fit and Save went to it and the open load's powder still said "Ba seeded from GRT".
    [SampleFact]
    public async Task FitAndSave_GoToTheOpenLoadsPowder_AndToFilesJustAdded()
    {
        var older = SavedAs("older", "Older powder");
        var mine = Saved("mine");
        Interior.Run(GrtLoadFile.Open(mine).Xml, _settings);   // the main window seeds it first
        Assert.NotNull(_store.SeededFor(GrtLoadFile.Open(mine).Xml));   // with the load, not saved
        Assert.Null(_store.Get(KeyOf(mine)));
        var dialogs = new FakeDialogs();
        dialogs.TextAnswers.Enqueue("My rifle");
        var vm = new PowderCalibrationViewModel(_settings, _user, dialogs, () => [], _ => { },
            new CalibrationPrefs { Files = [older, mine] }, mine, null, () => _store);   // Listed, not added on open
        await vm.Ready;
        Assert.Equal(KeyOf(mine), vm.SelectedPowder!.Key);
        await vm.Bnp1SeedTask;
        await vm.FitCommand.ExecuteAsync(null);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Equal("fitted", _store.Get(KeyOf(mine))!.Source);
        Assert.NotNull(_store.SeededFor(GrtLoadFile.Open(mine).Xml));   // the load stays on its seed until the line is picked
        Assert.Equal("BNP1 model, Ba seeded from GRT", Interior.Run(GrtLoadFile.Open(mine).Xml, _settings).ModelLabel);

        // opened with no load: files added for another powder are the ones shown, fitted and saved
        var added = SavedAs("added", "Added powder");
        var vm2 = new PowderCalibrationViewModel(_settings, _user, new FakeDialogs(), () => [], _ => { },
            new CalibrationPrefs { Files = [older] }, null, null, () => _store);
        await vm2.Ready;
        Assert.Equal(KeyOf(older), vm2.SelectedPowder!.Key);
        await vm2.AddFilesAsync([added]);
        Assert.Equal(KeyOf(added), vm2.SelectedPowder!.Key);
    }

    [SampleFact]
    public async Task ModelSwitch_DefaultsToTheAppsModel()
    {
        var path = Saved();
        var bnp1 = Vm(path);
        await bnp1.Ready;
        Assert.True(bnp1.ShowKolbe);
        var grt = Vm(path, new Settings());
        await grt.Ready;
        Assert.False(grt.ShowKolbe);
        Assert.Equal(Strings.Get("Calibration_Warnings"), grt.WarningsHeading);   // Gordon's model has its own heading
        Assert.Equal(Strings.Get("Calibration_Bnp1Warnings"), bnp1.WarningsHeading);
    }

    [SampleFact]
    public async Task Bnp1Mode_UsesStoreEntry_BaseAndBa()
    {
        var path = Saved();
        _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Double, 4.5, "user", null, DateTime.UtcNow));
        var vm = Vm(path);
        await vm.Ready;
        Assert.Equal(Bnp1Base.Double, vm.Bnp1BaseKind);
        Assert.Equal(4.5, vm.Bnp1Ba);
    }

    /// <summary>The Ba box takes "." or "," on a comma locale, like every other field, and shows Ba.</summary>
    [SampleFact]
    public async Task Bnp1BaBox_TakesPointOrCommaOnACommaLocale()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var path = Saved();
            // The box is in the book's 1/(s·bar), Bnp1Ba in GRT's 1/(s·at)
            _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Double, Bnp1Book.FromBookBa(4.5), "user", null, DateTime.UtcNow));
            var vm = Vm(path);
            await vm.Ready;
            Assert.Equal("4,5", vm.Bnp1BaText);
            vm.Bnp1BaText = "0.55";
            Assert.Equal(Bnp1Book.FromBookBa(0.55), vm.Bnp1Ba);
            vm.Bnp1BaText = "0,56";
            Assert.Equal(Bnp1Book.FromBookBa(0.56), vm.Bnp1Ba);
            vm.Bnp1BaText = "x";   // not a number: Ba is kept
            Assert.Equal(Bnp1Book.FromBookBa(0.56), vm.Bnp1Ba);
            vm.Bnp1BaText = " ";
            Assert.Null(vm.Bnp1Ba);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [SampleFact]
    public async Task Bnp1Mode_SeedsWhenTheStoreHasNoEntry()
    {
        var path = Saved();
        var vm = Vm(path);
        await vm.Ready;
        await vm.Bnp1SeedTask;
        Assert.Null(_store.Get(KeyOf(path)));   // The seed goes with the load, it is not saved
        Assert.Equal(_store.SeededFor(GrtLoadFile.Open(path).Xml)!.Ba, vm.Bnp1Ba);
        Assert.True(vm.Bnp1Seeded);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Null(_store.Get(KeyOf(path)));   // an unedited seed stays a seed
    }

    /// <summary>An unedited starting value (fitted to load data or Kolbe's book less 3%) is not copied into the user's file, so a
    /// later GMP's value still reaches them; an edited one is saved as the user's, and Undo takes it out again.</summary>
    [SampleTheory]
    [InlineData("Hodgdon", "H4831", Bnp1Entry.HodgdonSource)]
    [InlineData("Vihtavuori", "24N41", Bnp1Entry.VihtavuoriSource)]
    [InlineData("Vihtavuori", "N170", Bnp1Entry.VihtavuoriSource)]
    [InlineData("Alliant", "Reloder 7", Bnp1Entry.LymanSource)]
    [InlineData("ADI", "AR 2206H", Bnp1Entry.AdiSource)]
    [InlineData("Somchem", "S321", Bnp1Entry.SomchemSource)]
    [InlineData("RWS-Rottweil", "R902", Bnp1Entry.RwsSource)]
    [InlineData("Shooters World", "Precision (S062-02)", Bnp1Entry.ShootersWorldSource)]
    [InlineData("Accurate", "2520", Bnp1Entry.WesternSource)]
    [InlineData("Norma", "203B", Bnp1Entry.BookLessSource)]
    public async Task Bnp1Mode_AStartingValueIsSavedOnlyWhenEdited(string maker, string name, string source)
    {
        var doc = new LoadDocument(GrtLoadFile.Open(Saved()).Xml);
        doc.Set("propellant", "mname", maker);
        doc.Set("propellant", "pname", name);
        var path = Path.Combine(_dir.FullName, name + ".grtload");
        GrtLoadFile.Save(doc, path);
        var key = KeyOf(path);
        var vm = Naming(path, "My rifle");
        await vm.Ready;
        Assert.Equal(Bnp1Book.Get(key)!.Ba, vm.Bnp1Ba);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.False(File.Exists(Path.Combine(_dir.FullName, "bnp1-powders.json")));
        Assert.Equal(source, _store.Get(key)!.Source);
        vm.Bnp1Ba = 0.5;
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        var line = Assert.Single(_store.Lines(key));   // a User line beside the default, which stays as issued
        Assert.Equal(("user", 0.5, "My rifle"), (line.Source, line.Ba, line.Name));
        Assert.Equal(source, _store.Get(key)!.Source);
        await vm.UndoWriteCommand.ExecuteAsync(null);
        Assert.Equal(source, _store.Get(key)!.Source);
        Assert.Empty(_store.Lines(key));   // no line of the user's own is left
    }

    [SampleFact]
    public async Task Bnp1Mode_NoBa_ShowsMessage_AndFitDoesNothing()
    {
        var vm = Vm(Saved(), store: false);
        await vm.Ready;
        Assert.Null(vm.Bnp1Ba);
        Assert.False(string.IsNullOrEmpty(vm.Bnp1Message));
        // Kolbe's box greyed and unticked, with the note; Gordon's alone can still be fitted
        Assert.False(vm.KolbeAvailable);
        Assert.False(vm.KolbeTicked);
        Assert.Equal(Strings.Get("AutoFit_NoKolbe"), vm.KolbeNote);
        Assert.True(vm.FitCommand.CanExecute(null));
        vm.FitGordons = false;
        Assert.False(vm.FitCommand.CanExecute(null));
        Assert.Equal(Strings.Get("AutoFit_NeedModel"), vm.ModelWarning);
    }

    [SampleFact]
    public async Task Fit_InBnp1Mode_MovesOnlyBa_AndKeepsTheBase()
    {
        var path = Saved();
        _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Double, 3, "user", null, DateTime.UtcNow));
        var vm = Vm(path);
        await vm.Ready;
        vm.FitGordons = false;   // Kolbe's only
        var model = vm.Model!.Propellant.ToString();
        await vm.FitCommand.ExecuteAsync(null);
        Assert.Equal(Bnp1Base.Double, vm.Bnp1BaseKind);
        Assert.Equal(model, vm.Model!.Propellant.ToString());
        Assert.NotEqual(3, vm.Bnp1Ba);
        Assert.NotNull(vm.Offsets);
        Assert.Equal(3, _store.Get(KeyOf(path))!.Ba);   // nothing saved until Save
    }

    [SampleFact]
    public async Task Warnings_ComeFromTheBnp1RunOfEachRow()
    {
        var path = Saved();
        _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Single, 9, "user", null, DateTime.UtcNow));
        var vm = Vm(path);
        await vm.Ready;
        await vm.Computing;
        var rows = vm.Offsets!.Rows;
        Assert.NotEmpty(rows);
        Assert.NotEmpty(vm.Warnings);
        var expected = rows.Select(r => string.Join("; ", PowderCalibration.DataRuleWarnings(r, r.LoadRatio ?? 1)
            .Select(Strings.Get))).Where(t => t.Length > 0).ToList();
        Assert.Equal(expected, vm.Warnings.Select(w => w.Text).ToList());
        Assert.Equal(rows.Count, vm.Offsets.Rows.Count);   // never excluded
    }

    // After Clear the "BNP1 model data warnings" heading and the message lines (a file's "no measured
    // charge", "Fit aborted") were left over.
    [SampleFact]
    public async Task Clear_LeavesNoWarningsHeadingOrMessages()
    {
        var path = Saved();
        _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Single, 9, "user", null, DateTime.UtcNow));
        var dialogs = new FakeDialogs();
        var vm = new PowderCalibrationViewModel(_settings, _user, dialogs, () => [], _ => { },
            new CalibrationPrefs { Files = [path] }, path, null, () => _store);
        await vm.Ready;
        await vm.Computing;
        Assert.True(vm.HasWarnings);
        var bad = Path.Combine(_dir.FullName, "bad.grtload");
        File.WriteAllText(bad, "not xml");
        await vm.AddFilesAsync([bad]);
        Assert.NotEmpty(vm.Log);

        dialogs.Confirms.Enqueue(true);
        await vm.ClearCommand.ExecuteAsync(null);
        await vm.Computing;
        Assert.True(vm.ShowKolbe);
        Assert.False(vm.HasWarnings);
        Assert.Empty(vm.Log);

        // the heading shows only with a warning; Remove that empties the list clears the messages too
        await vm.AddFilesAsync([path, bad]);
        await vm.Computing;
        Assert.True(vm.HasWarnings);
        Assert.NotEmpty(vm.Log);
        vm.SelectedNode = vm.Powders[0];
        vm.RemoveCommand.Execute(null);
        Assert.False(vm.HasWarnings);
        Assert.Empty(vm.Log);
    }

    [SampleFact]
    public async Task Save_WritesFittedEntry_NotGrtDb()
    {
        var path = Saved("load one");
        _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Double, 3, "user", null, DateTime.UtcNow));
        var vm = Naming(path, "User");   // the name offered, kept: the same line is updated
        await vm.Ready;
        vm.FitGordons = false;   // Kolbe's only
        await vm.FitCommand.ExecuteAsync(null);
        var fitted = vm.Bnp1Ba!.Value;
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        var e = _store.Get(KeyOf(path))!;
        Assert.Equal("fitted", e.Source);
        Assert.Equal(fitted, e.Ba);
        Assert.Equal(Bnp1Base.Double, e.Base);
        Assert.Equal("load one.grtload", e.FittedFrom);
        Assert.Single(_store.Lines(KeyOf(path)));
        Assert.Equal((_settings.Bnp1Covolume, _settings.Bnp1HeatLoss), (e.Covolume!.Value, e.HeatLoss!.Value));   // what its Ba goes with
        Assert.Empty(Directory.GetFiles(_user.Folder));   // the user DB is untouched
    }

    /// <summary>Another name makes another User line beside the first; Cancel or a blank name saves nothing.</summary>
    [SampleFact]
    public async Task Save_AnotherName_AddsALine_CancelSavesNothing()
    {
        var path = Saved("load one");
        var key = KeyOf(path);
        _store.SetLine(key, new Bnp1Entry(Bnp1Base.Double, 3, "user", null, DateTime.UtcNow) { Name = "Old barrel" });
        var dialogs = new FakeDialogs();
        var vm = new PowderCalibrationViewModel(_settings, _user, dialogs, () => [], _ => { }, new CalibrationPrefs { Files = [path] }, path,
            null, () => _store);
        await vm.Ready;
        await vm.FitCommand.ExecuteAsync(null);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);   // no answer: Cancel
        Assert.Equal(3, Assert.Single(_store.Lines(key)).Ba);
        Assert.True(vm.HasUnsavedFit);
        dialogs.TextAnswers.Enqueue("  ");
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Single(_store.Lines(key));

        dialogs.TextAnswers.Enqueue(" New barrel ");
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Equal(["Old barrel", "New barrel"], _store.Lines(key).Select(l => l.Name));
        Assert.Equal(3, _store.Lines(key)[0].Ba);
        Assert.Equal(vm.Bnp1Ba, _store.Lines(key)[1].Ba);
        Assert.False(vm.HasUnsavedFit);
        Assert.Null(Bnp1LoadBa.Read(GrtLoadFile.Open(path).Xml));   // the load is never written

        await vm.UndoWriteCommand.ExecuteAsync(null);
        Assert.Equal("Old barrel", Assert.Single(_store.Lines(key)).Name);
    }

    // A BNP1 Save had no undo. Undo puts the powder's earlier entry back.
    [SampleFact]
    public async Task Undo_Save_PutsTheEarlierEntryBack()
    {
        var path = Saved();
        _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Double, 3, "user", null, DateTime.UtcNow));
        var before = _store.Get(KeyOf(path));
        var vm = Naming(path, "User");
        await vm.Ready;
        await vm.FitCommand.ExecuteAsync(null);
        var fitted = vm.Bnp1Ba;
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Equal("fitted", _store.Get(KeyOf(path))!.Source);
        await vm.UndoWriteCommand.ExecuteAsync(null);
        Assert.Equal(before, _store.Get(KeyOf(path)));
        Assert.Equal(fitted, vm.Bnp1Ba);   // the fit on screen stays
        Assert.True(vm.HasUnsavedFit);
        Assert.Equal(Strings.Format("Calibration_UndoneBnp1", KeyOf(path)), vm.Log[^1]);
    }

    [SampleFact]
    public async Task Undo_Save_SeededPowder_TakesTheEntryOut()
    {
        var path = Saved();
        var vm = Naming(path, "My rifle");
        await vm.Ready;
        await vm.Bnp1SeedTask;
        Assert.Null(_store.Get(KeyOf(path)));   // only seeded
        await vm.FitCommand.ExecuteAsync(null);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.NotNull(_store.Get(KeyOf(path)));
        await vm.UndoWriteCommand.ExecuteAsync(null);
        Assert.Null(_store.Get(KeyOf(path)));
    }

    [SampleFact]
    public async Task Bnp1Mode_ApplyToFilesIsOff()
    {
        var vm = Vm(Saved());
        await vm.Ready;
        Assert.False(vm.ApplyToFilesCommand.CanExecute(null));
        vm.ShowKolbe = false;
        Assert.True(vm.ApplyToFilesCommand.CanExecute(null));
    }

    [SampleFact]
    public async Task GrtMode_InsideABnp1App_RunsTheGrtEngine()
    {
        var path = Saved();
        _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Single, 3, "user", null, DateTime.UtcNow));
        var vm = Vm(path);   // the app is in BNP1
        await vm.Ready;
        await vm.Computing;
        vm.ShowKolbe = false;
        await vm.Computing;
        var pure = PowderCalibration.Compute(vm.Model!, [PowderCalibration.Read(path)], new Settings());
        Assert.Equal(pure.Rows.Select(r => r.PredictedMs), vm.Offsets!.Rows.Select(r => r.PredictedMs));
        await vm.FitCommand.ExecuteAsync(null);   // the GRT fit tunes GRT parameters against GRT
        var after = PowderCalibration.Compute(vm.Model!, [PowderCalibration.Read(path)], new Settings());
        Assert.Equal(after.Rows.Select(r => r.PredictedMs), vm.Offsets!.Rows.Select(r => r.PredictedMs));
    }

    [SampleFact]
    public async Task Seeding_RunsOffTheUiThread_AndFitWaitsForIt()
    {
        var path = Saved();
        using var gate = new ManualResetEventSlim();
        var vm = new PowderCalibrationViewModel(_settings, _user, new FakeDialogs(), () => [], _ => { }, new CalibrationPrefs { Files = [path] },
            path, null, () => _store, (st, load) => { gate.Wait(); return st.Resolve(load); });
        await vm.Ready;   // selection returned while the seed is still blocked
        Assert.True(vm.Bnp1Seeding);
        Assert.Null(vm.Bnp1Ba);
        Assert.False(vm.FitCommand.CanExecute(null));
        gate.Set();
        await vm.Bnp1SeedTask;
        Assert.False(vm.Bnp1Seeding);
        Assert.NotNull(vm.Bnp1Ba);
        Assert.True(vm.FitCommand.CanExecute(null));
    }

    [SampleFact]
    public async Task Seeding_StaleResultForAnotherPowder_IsIgnored()
    {
        var a = Saved("a");
        var other = new LoadDocument(GrtLoadFile.Open(a).Xml);
        other.Set("propellant", "pname", "Other");
        var b = Path.Combine(_dir.FullName, "b.grtload");
        GrtLoadFile.Save(other, b);
        using var gate = new ManualResetEventSlim();
        PowderName first = KeyOf(a);
        var vm = new PowderCalibrationViewModel(_settings, _user, new FakeDialogs(), () => [], _ => { }, new CalibrationPrefs(),
            null, null, () => _store, (st, l) =>
            {
                var key = PowderModel.From(l).Key;
                if (key.Equals(first)) { gate.Wait(); return new Bnp1Powder(Bnp1Base.Single, 111, true); }
                return new Bnp1Powder(Bnp1Base.Single, 222, true);
            });
        await vm.AddFilesAsync([a, b]);
        var firstSeed = vm.Bnp1SeedTask;   // powder a, blocked
        vm.SelectedPowder = vm.Powders.Single(p => p.Key.Equals(KeyOf(b)));
        await vm.Bnp1SeedTask;
        Assert.Equal(222, vm.Bnp1Ba);
        gate.Set();
        await firstSeed;
        Assert.Equal(222, vm.Bnp1Ba);   // powder a's late result is dropped
    }

    [SampleFact]
    public async Task Save_ZeroBa_IsRefused()
    {
        var path = Saved();
        _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Single, 3, "user", null, DateTime.UtcNow));
        var old = _store.Get(KeyOf(path));
        var dialogs = new FakeDialogs();
        var vm = new PowderCalibrationViewModel(_settings, _user, dialogs, () => [], _ => { }, new CalibrationPrefs { Files = [path] }, path, null,
            () => _store);
        await vm.Ready;
        vm.Bnp1Ba = 0;
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Equal(old, _store.Get(KeyOf(path)));
        Assert.Single(dialogs.Errors);
    }

    [SampleFact]
    public async Task Save_TypedBa_IsUser_FittedBa_IsFitted()
    {
        var path = Saved();
        _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Single, 3, "user", null, DateTime.UtcNow));
        var vm = Naming(path, "User", "User");
        await vm.Ready;
        vm.Bnp1Ba = 4.25;
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Equal("user", _store.Get(KeyOf(path))!.Source);
        Assert.Equal(4.25, _store.Get(KeyOf(path))!.Ba);
        await vm.FitCommand.ExecuteAsync(null);
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Equal("fitted", _store.Get(KeyOf(path))!.Source);
    }

    [SampleFact]
    public async Task Seeding_Cancelled_ReturnsToIdle_WithTheNoBaMessage()
    {
        var a = Saved();
        var vm = new PowderCalibrationViewModel(_settings, _user, new FakeDialogs(), () => [], _ => { }, new CalibrationPrefs(),
            null, null, () => _store, (st, l) => throw new OperationCanceledException());
        await vm.AddFilesAsync([a]);
        await vm.Bnp1SeedTask;
        Assert.False(vm.Bnp1Seeding);
        Assert.False(string.IsNullOrEmpty(vm.Bnp1Message));
    }

    [SampleFact]
    public async Task Save_UneditedLoadedEntry_KeepsItsSourceAndFittedFrom()
    {
        var path = Saved();
        var when = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Single, 3, "fitted", "x.grtload", when));
        var vm = Naming(path, "x.grtload");
        await vm.Ready;
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        var e = _store.Get(KeyOf(path))!;
        Assert.Equal("fitted", e.Source);
        Assert.Equal("x.grtload", e.FittedFrom);
        vm.Bnp1Ba = 3.5;
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        e = _store.Get(KeyOf(path))!;
        Assert.Equal("user", e.Source);
        Assert.Null(e.FittedFrom);
    }

    /// <summary>Fit starts from the powder's original Ba (the book's here), not the saved one shown,
    /// and says so in the log.</summary>
    [SampleFact]
    public async Task Fit_StartsFromTheShippedBa_NotTheSavedOne()
    {
        var path = Saved("book", book: true);
        var shipped = Bnp1Book.Get(KeyOf(path));
        Assert.NotNull(shipped);
        SetLoadBa(path, new Bnp1Entry(shipped!.Base, shipped.Ba * 3, "fitted", null, DateTime.UtcNow));
        var vm = Vm(path);
        await vm.Ready;
        await vm.Bnp1SeedTask;
        Assert.Equal(shipped.Ba * 3, vm.Bnp1Ba);
        await vm.FitCommand.ExecuteAsync(null);
        Assert.Contains(Strings.Format("Calibration_Bnp1FitStart",
            FieldCatalog.ShowConstant(Bnp1Book.ToBookBa(shipped.Ba), CultureInfo.CurrentCulture)), vm.Log);
    }

    /// <summary>With OBT's chronograph distance, Kolbe's offsets compare the speeds worked back to the
    /// muzzle with the load's BC, as OBT Auto Fit does; with none, as measured.</summary>
    [SampleFact]
    public async Task ChronoDistance_SpeedsWorkedBackToTheMuzzle()
    {
        var path = Saved("bc", g1bc: 0.5);
        double? distance = 15;
        var vm = new PowderCalibrationViewModel(_settings, _user, new FakeDialogs(), () => [], _ => { },
            new CalibrationPrefs { Files = [path] }, path, null, () => _store, chronoDistance: () => distance);
        await vm.Ready;
        await vm.Bnp1SeedTask;
        await vm.Computing;
        var muzzle = ObtTool.MuzzleVelocity(800, 15, 0.5, 0)!.Value;
        Assert.All(vm.Offsets!.Rows, r => Assert.Equal(muzzle, r.MeasuredMs, 9));
        Assert.Equal(Strings.Format("Calibration_Bnp1Chrono", 15.ToString("0.###", CultureInfo.CurrentCulture) + " m"), vm.Bnp1ChronoText);

        distance = null;
        vm.SetModel(vm.Model!);
        await vm.Computing;
        Assert.All(vm.Offsets!.Rows, r => Assert.Equal(800, r.MeasuredMs, 9));
        Assert.Equal(Strings.Get("Calibration_Bnp1ChronoNone"), vm.Bnp1ChronoText);
    }

    static bool LogsFitStart(PowderCalibrationViewModel vm)
    {
        var head = Strings.Get("Calibration_Bnp1FitStart").Split("{0}")[0];
        return vm.Log.Any(l => l.StartsWith(head, StringComparison.Ordinal));
    }

    /// <summary>Review of d43b10d8: with no original to be had (the seed from Gordon's model fails) Fit starts from the
    /// Ba shown and the log says nothing about an original.</summary>
    [SampleFact]
    public async Task Fit_NoOriginal_StartsFromTheBaShown_NoStartLine()
    {
        var path = Saved("noseed");
        _store.Set(KeyOf(path), new Bnp1Entry(Bnp1Base.Double, 3e-9, "user", null, DateTime.UtcNow));
        _store.SeedFunc = _ => null;
        var vm = Vm(path);
        await vm.Ready;
        await vm.Bnp1SeedTask;
        vm.FitGordons = false;   // Kolbe's only: its log line is not named
        Assert.Null(_store.Original(GrtLoadFile.Open(path).Xml));
        await vm.FitCommand.ExecuteAsync(null);
        Assert.False(LogsFitStart(vm));
        Assert.Contains(vm.Log, l => l.StartsWith(Strings.Get("Calibration_Fitted").Split("{0}")[0], StringComparison.Ordinal));
    }

    /// <summary>Review of d43b10d8: the original's Ba is the start only for the base it was found for. Another base
    /// picked: the fit starts from the Ba shown and logs no original (the same base: see
    /// <see cref="Fit_StartsFromTheShippedBa_NotTheSavedOne"/>).</summary>
    [SampleFact]
    public async Task Fit_OtherBaseThanTheOriginals_StartsFromTheBaShown()
    {
        var path = Saved("base", book: true);
        var shipped = Bnp1Book.Get(KeyOf(path))!;
        var other = shipped.Base == Bnp1Base.Single ? Bnp1Base.Double : Bnp1Base.Single;
        SetLoadBa(path, new Bnp1Entry(other, shipped.Ba * 3, "fitted", null, DateTime.UtcNow));
        var vm = Vm(path);
        await vm.Ready;
        await vm.Bnp1SeedTask;
        Assert.Equal(other, vm.Bnp1BaseKind);
        await vm.FitCommand.ExecuteAsync(null);
        Assert.False(LogsFitStart(vm));

        vm.Bnp1BaseKind = shipped.Base;   // the original's base: it is the start again
        await vm.FitCommand.ExecuteAsync(null);
        Assert.True(LogsFitStart(vm));
    }

    /// <summary>Review of d43b10d8: the chronograph line follows a distance changed in Optimal Barrel Time (shown again
    /// by every fit and run) and the units, and says the speeds stay as measured when the loads have no BC.</summary>
    [SampleFact]
    public async Task ChronoLine_FollowsDistanceAndUnits_SaysNoBc()
    {
        var path = Saved("nobc", g1bc: 0);
        double? distance = null;
        var units = UnitSet.Metric;
        var vm = new PowderCalibrationViewModel(_settings, _user, new FakeDialogs(), () => [], _ => { },
            new CalibrationPrefs { Files = [path] }, path, () => units, () => _store, chronoDistance: () => distance);
        await vm.Ready;
        await vm.Bnp1SeedTask;
        await vm.Computing;
        Assert.Equal(Strings.Get("Calibration_Bnp1ChronoNone"), vm.Bnp1ChronoText);
        int raised = 0;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.Bnp1ChronoText)) raised++; };

        distance = 15;   // set in Optimal Barrel Time: the next fit shows it
        await vm.FitCommand.ExecuteAsync(null);
        Assert.True(raised > 0);
        var m = 15.ToString("0.###", CultureInfo.CurrentCulture) + " m";
        Assert.Equal(Strings.Format("Calibration_Bnp1ChronoNoBc", m), vm.Bnp1ChronoText);   // no BC: nothing worked back
        Assert.All(vm.Offsets!.Rows, r => Assert.Equal(800, r.MeasuredMs, 9));

        raised = 0;
        units = UnitSet.Imperial;
        vm.RefreshUnits();
        Assert.True(raised > 0);
        Assert.Equal(Strings.Format("Calibration_Bnp1ChronoNoBc", (15 / Units.Foot).ToString("0.###", CultureInfo.CurrentCulture) + " ft"),
            vm.Bnp1ChronoText);

        raised = 0;
        distance = 20;
        vm.SetModel(vm.Model!);   // an offsets run shows it too
        await vm.Computing;
        Assert.True(raised > 0);
    }
}
