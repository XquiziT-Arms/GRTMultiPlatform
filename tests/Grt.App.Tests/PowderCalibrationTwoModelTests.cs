// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Powder Calibration fits Gordon's and Kolbe's models at the same time, as OBT Auto Fit,
/// with a tick box for each (both ticked at first); the table, chart and warnings show one at a time.</summary>
public sealed class PowderCalibrationTwoModelTests : IDisposable
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("gmp-cal2-");
    readonly UserDb _user;
    readonly Bnp1PowderStore _store;

    public PowderCalibrationTwoModelTests()
    {
        _user = new UserDb(Directory.CreateDirectory(Path.Combine(_dir.FullName, "user")).FullName);
        _store = Bnp1PowderStore.Load(Path.Combine(_dir.FullName, "bnp1-powders.json"));
    }

    public void Dispose() => _dir.Delete(true);

    Settings App(InteriorModel model)
    {
        var s = new Settings { Model = model, Bnp1Powder = _store.Resolve };
        _store.SeedSettings = s;
        return s;
    }

    /// <summary>A load of a powder not in the book with two measured charges, its Kolbe Ba set in the store.</summary>
    string Saved(string name = "a", bool ba = true)
    {
        var load = Samples.NotInBook(Samples.Load(Samples.Ladder), _dir.FullName);
        var doc = XDocument.Load(load);
        var mc = GrtLoad.Parse(doc).P.mc;
        var tab = new XElement("measurement", new XAttribute("index", 5), new XAttribute("title", "Measurement"));
        int i = 0;
        foreach (var kg in new[] { mc * 0.98, mc })
            tab.Add(new XElement("charge", new XAttribute("name", $"C{++i}"), new XAttribute("value", kg.ToString("R", Inv)),
                new XElement("shot", new XAttribute("name", "Shot #1"), new XAttribute("velocity", "800"), new XAttribute("pressure", "0"))));
        doc.Descendants("appendix").Single().Add(tab);
        var path = Path.Combine(_dir.FullName, name + ".grtload");
        GrtLoadFile.Save(new LoadDocument(doc), path);
        if (ba) _store.Set(PowderModel.From(GrtLoadFile.Open(path).Xml).Key, new Bnp1Entry(Bnp1Base.Double, 3, "user", null, DateTime.UtcNow));
        return path;
    }

    async Task<PowderCalibrationViewModel> Open(string file, InteriorModel model, FakeDialogs? dialogs = null, bool store = true)
    {
        var vm = new PowderCalibrationViewModel(App(model), _user, dialogs ?? new FakeDialogs(), () => [], _ => { },
            new CalibrationPrefs { Files = [file] }, file, null, store ? () => _store : () => null);
        await vm.Ready;
        await vm.Bnp1SeedTask;
        await vm.Computing;
        return vm;
    }

    static string Prefixed(string model) => Strings.Format("Calibration_ModelLog", Strings.Get(model), "");
    static string FittedStart => Strings.Get("Calibration_Fitted").Split("{0}")[0];

    [SampleFact]
    public async Task BothTicked_FitFitsBoth_TheSwitchShowsEach()
    {
        var vm = await Open(Saved(), InteriorModel.Bnp1);
        Assert.True(vm.FitGordons);
        Assert.True(vm.KolbeTicked);
        Assert.True(vm.CanShowBoth);
        Assert.True(vm.ShowKolbe);   // starts on the app's model
        Assert.Equal("", vm.KolbeNote);
        Assert.Equal("", vm.ModelWarning);
        var start = vm.Model!.Propellant.ToString();

        await vm.FitCommand.ExecuteAsync(null);
        Assert.NotEqual(start, vm.Model!.Propellant.ToString());   // Gordon's fitted
        Assert.NotEqual(3, vm.Bnp1Ba);                              // Kolbe's fitted
        Assert.Contains(vm.Log, l => l.StartsWith(Prefixed("AutoFit_ModelGordons") + FittedStart, StringComparison.Ordinal));
        Assert.Contains(vm.Log, l => l.StartsWith(Prefixed("AutoFit_ModelKolbe") + FittedStart, StringComparison.Ordinal));
        Assert.True(vm.HasUnsavedFit);
        Assert.True(vm.CanShowBoth);
        Assert.True(vm.ShowKolbe);
        var kolbe = vm.Offsets!;
        Assert.Equal(Strings.Get("Calibration_Bnp1Warnings"), vm.WarningsHeading);
        Assert.False(vm.ApplyToFilesCommand.CanExecute(null));   // Apply stays Gordon's only

        vm.ShowGordons = true;
        await vm.Computing;
        Assert.False(vm.ShowKolbe);
        Assert.NotNull(vm.Offsets);
        Assert.NotEqual(kolbe, vm.Offsets);
        Assert.Equal(Strings.Get("Calibration_Warnings"), vm.WarningsHeading);
        Assert.True(vm.ApplyToFilesCommand.CanExecute(null));
    }

    [SampleFact]
    public async Task KolbeOnly_LeavesGordonsAlone_AndShowsKolbe()
    {
        var vm = await Open(Saved(), InteriorModel.Grt);
        Assert.False(vm.ShowKolbe);   // the app is in Gordon's model
        vm.FitGordons = false;
        Assert.True(vm.ShowKolbe);    // the one ticked is shown
        Assert.False(vm.CanShowBoth);
        await vm.Computing;
        var start = vm.Model!.Propellant.ToString();
        await vm.FitCommand.ExecuteAsync(null);
        Assert.Equal(start, vm.Model!.Propellant.ToString());
        Assert.NotEqual(3, vm.Bnp1Ba);
        Assert.Contains(vm.Log, l => l.StartsWith(FittedStart, StringComparison.Ordinal));   // one model: not named
        Assert.False(vm.CanShowBoth);
    }

    [SampleFact]
    public async Task GordonsOnly_LeavesKolbeAlone_AndShowsGordons()
    {
        var vm = await Open(Saved(), InteriorModel.Bnp1);
        vm.FitKolbe = false;
        Assert.False(vm.ShowKolbe);
        Assert.False(vm.CanShowBoth);
        await vm.Computing;
        var start = vm.Model!.Propellant.ToString();
        await vm.FitCommand.ExecuteAsync(null);
        Assert.NotEqual(start, vm.Model!.Propellant.ToString());
        Assert.Equal(3, vm.Bnp1Ba);
        Assert.Contains(vm.Log, l => l.StartsWith(FittedStart, StringComparison.Ordinal));
        Assert.NotNull(vm.Offsets);
    }

    [SampleFact]
    public async Task NoKolbeBa_KolbeGreyedWithANote_FitFitsGordonsOnly()
    {
        var vm = await Open(Saved(ba: false), InteriorModel.Grt, store: false);
        Assert.Null(vm.Bnp1Ba);
        Assert.False(vm.KolbeAvailable);
        Assert.False(vm.KolbeTicked);
        Assert.True(vm.FitKolbe);   // the user's choice comes back on a powder with a Ba
        Assert.Equal(Strings.Get("AutoFit_NoKolbe"), vm.KolbeNote);
        var start = vm.Model!.Propellant.ToString();
        Assert.True(vm.FitCommand.CanExecute(null));
        await vm.FitCommand.ExecuteAsync(null);
        Assert.NotEqual(start, vm.Model!.Propellant.ToString());
        Assert.Null(vm.Bnp1Ba);
        Assert.Contains(vm.Log, l => l.StartsWith(FittedStart, StringComparison.Ordinal));

        vm.Bnp1BaText = "0.5";   // a typed Ba: Kolbe's box comes back ticked
        Assert.True(vm.KolbeAvailable);
        Assert.True(vm.KolbeTicked);
        Assert.Equal("", vm.KolbeNote);
    }

    [SampleFact]
    public async Task NothingTicked_FitOff_WithAWarning()
    {
        var vm = await Open(Saved(), InteriorModel.Grt);
        Assert.True(vm.FitCommand.CanExecute(null));
        vm.FitGordons = false;
        vm.FitKolbe = false;
        Assert.False(vm.FitCommand.CanExecute(null));
        Assert.Equal(Strings.Get("AutoFit_NeedModel"), vm.ModelWarning);
        vm.FitKolbe = true;
        Assert.True(vm.FitCommand.CanExecute(null));
        Assert.Equal("", vm.ModelWarning);
    }

    [SampleFact]
    public async Task BothFitted_SaveSavesBoth_UndoTakesEachBack()
    {
        var path = Saved("load one");
        var key = PowderModel.From(GrtLoadFile.Open(path).Xml).Key;
        var dialogs = new FakeDialogs();
        dialogs.TextAnswers.Enqueue("My rifle");
        var vm = await Open(path, InteriorModel.Bnp1, dialogs);
        await vm.FitCommand.ExecuteAsync(null);
        var fitted = vm.Bnp1Ba!.Value;
        await vm.SaveToUserDbCommand.ExecuteAsync(null);

        Assert.NotEmpty(Directory.GetFiles(_user.Folder));   // Gordon's: in the user database
        Assert.Single(dialogs.Infos);
        var line = Assert.Single(_store.Lines(key), l => l.Name == "My rifle");   // Kolbe's: a User line
        Assert.Equal(("fitted", fitted), (line.Source, line.Ba));
        Assert.Contains(vm.Log, l => l.EndsWith(Strings.Format("Calibration_Saved", ""), StringComparison.Ordinal));
        Assert.Contains(vm.Log, l => l.EndsWith(Strings.Format("Calibration_Bnp1Saved", ""), StringComparison.Ordinal));
        Assert.False(vm.HasUnsavedFit);

        await vm.UndoWriteCommand.ExecuteAsync(null);   // Kolbe's line first, whichever model is shown
        Assert.DoesNotContain(_store.Lines(key), l => l.Name == "My rifle");
        Assert.True(vm.HasUnsavedFit);
        vm.ShowGordons = true;
        await vm.UndoWriteCommand.ExecuteAsync(null);   // then Gordon's copy
        Assert.Contains(vm.Log, l => l.EndsWith(Strings.Format("Calibration_UndoneCopy", ""), StringComparison.Ordinal));
    }

    [SampleFact]
    public async Task AFitThatDidNotHelp_IsNotSaved()
    {
        var path = Saved();
        var key = PowderModel.From(GrtLoadFile.Open(path).Xml).Key;
        var dialogs = new FakeDialogs();
        dialogs.TextAnswers.Enqueue("My rifle");
        var vm = await Open(path, InteriorModel.Grt, dialogs);
        foreach (var p in vm.Parameters.Where(p => p.Lockable)) p.IsLocked = true;   // Gordon's fit can move nothing
        var start = vm.Model!.Propellant.ToString();
        await vm.FitCommand.ExecuteAsync(null);
        Assert.Equal(start, vm.Model!.Propellant.ToString());
        Assert.Contains(Strings.Get("AutoFit_NotSavedGordons"), vm.Log);
        Assert.NotEqual(3, vm.Bnp1Ba);   // Kolbe's helped

        vm.Log.Clear();
        await vm.SaveToUserDbCommand.ExecuteAsync(null);
        Assert.Empty(Directory.GetFiles(_user.Folder));   // Gordon's left out
        Assert.Contains(_store.Lines(key), l => l.Name == "My rifle");   // Kolbe's saved
        Assert.Equal(Strings.Get("AutoFit_NotSavedGordons"), vm.Log[0]);
        Assert.False(vm.HasUnsavedFit);
    }
}
