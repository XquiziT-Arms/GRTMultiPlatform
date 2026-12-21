// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Powder Calibration's "the same charge is in more than one tab" line about an N150 file stayed
/// in the log with H4831SC selected. It now shows only while its file takes part.</summary>
public sealed class Issue274Tests : IDisposable
{
    readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("gmp-274-");
    readonly CalibrationPrefs _prefs = new();
    readonly UserDb _user;

    public Issue274Tests() => _user = new UserDb(Directory.CreateDirectory(Path.Combine(_dir.FullName, "user")).FullName);

    public void Dispose() => _dir.Delete(true);

    PowderCalibrationViewModel Vm(string? current = null) =>
        new(new Settings(), _user, new FakeDialogs(), () => [], _ => { }, _prefs, current);

    static string Note(string name) => Strings.Format("Calibration_Duplicates", name + ".grtload", 1);

    /// <summary>The ladder sample with one measured charge, the same in each of <paramref name="tabs"/> tabs.</summary>
    string Saved(string name, string powder, int tabs)
    {
        var doc = new LoadDocument(XDocument.Load(Samples.Load(Samples.Ladder)));
        doc.Set("propellant", "pname", powder);
        var mc = GrtLoad.Parse(doc.Xml).P.mc.ToString("R", CultureInfo.InvariantCulture);
        for (int t = 0; t < tabs; t++)
            doc.Xml.Descendants("appendix").Single().Add(new XElement("measurement",
                new XAttribute("index", 5 + t), new XAttribute("title", $"Measurement {t}"),
                new XElement("charge", new XAttribute("name", "C1"), new XAttribute("value", mc),
                    new XElement("shot", new XAttribute("name", "Shot #1"), new XAttribute("velocity", "800"),
                        new XAttribute("pressure", "0")))));
        var path = Path.Combine(_dir.FullName, name + ".grtload");
        GrtLoadFile.Save(doc, path);
        return path;
    }

    static CalibrationPowderNode Node(PowderCalibrationViewModel vm, string powder) => vm.Powders.Single(p => p.Key.Name == powder);

    [SampleFact]
    public async Task DuplicateNote_GoesWithItsPowder_AndComesBack()
    {
        var vm = Vm();
        await vm.AddFilesAsync([Saved("twice", "N150", 2), Saved("once", "H4350", 1)]);
        Assert.Equal([Note("twice")], vm.Log);
        Assert.True(await vm.SelectPowderAsync(Node(vm, "H4350")));
        Assert.Empty(vm.Log);
        Assert.True(await vm.SelectPowderAsync(Node(vm, "N150")));
        Assert.Equal([Note("twice")], vm.Log);
        await vm.Computing;
    }

    [SampleFact]
    public async Task DuplicateNote_OfAnotherPowder_IsNotThereWhenTheWindowOpens()
    {
        var once = Saved("once", "H4350", 1);
        _prefs.Files = [Saved("twice", "N150", 2), once];
        var vm = Vm(once);
        await vm.Ready;
        Assert.Equal("H4350", vm.SelectedPowder!.Key.Name);
        Assert.Empty(vm.Log);
        await vm.Computing;
    }

    [SampleFact]
    public async Task DuplicateNote_GoesWhenItsFileIsUntickedOrRemoved_OtherLinesStay()
    {
        var bad = Path.Combine(_dir.FullName, "bad.grtload");
        File.WriteAllText(bad, "not xml");
        var vm = Vm();
        await vm.AddFilesAsync([bad, Saved("twice", "N150", 2), Saved("once", "N150", 1)]);
        Assert.Equal(2, vm.Log.Count);
        var file = Node(vm, "N150").Files.Single(f => f.Name == "twice");
        file.IsChecked = false;
        Assert.Contains("bad.grtload", Assert.Single(vm.Log));
        file.IsChecked = true;
        Assert.Contains(Note("twice"), vm.Log);
        vm.SelectedNode = file;
        vm.RemoveCommand.Execute(null);
        Assert.Contains("bad.grtload", Assert.Single(vm.Log));
        await vm.Computing;
    }
}
