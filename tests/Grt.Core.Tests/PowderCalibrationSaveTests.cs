// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Saving a calibrated powder: to the user DB (a copy or the user's own entry) and into load files.</summary>
public sealed class PowderCalibrationSaveTests : IDisposable
{
    readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("gmp-calsave-");

    public void Dispose()
    {
        foreach (var d in _dir.EnumerateDirectories("*", SearchOption.AllDirectories)) Writable(d.FullName);
        _dir.Delete(true);
    }

    static XDocument Load006() => XDocument.Load(Repo.Load("006 "));

    static PowderModel Calibrated(XDocument load) =>
        PowderModel.From(load).With("Ba", 0.777).With("a0", 1.5).With("z1", 0.42).With("z2", 0.81);

    /// <summary>Load 006 with a Measurement tab, saved in its own folder.</summary>
    string Saved(string folder)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.FullName, folder));
        var load = Load006();
        load.Descendants("appendix").Single().Add(new XElement("measurement", new XAttribute("index", 5),
            new XAttribute("title", "Measurement"), new XElement("charge", new XAttribute("name", "C1"),
                new XAttribute("value", "0.003"), new XElement("shot", new XAttribute("name", "Shot #1"),
                    new XAttribute("velocity", "800"), new XAttribute("pressure", "0")))));
        var path = Path.Combine(dir.FullName, "load.grtload");
        GrtLoadFile.Save(new LoadDocument(load), path);
        return path;
    }

    static string Input(XDocument x, string name) =>
        (string)x.Descendants("propellant").Single().Elements("input").Single(e => (string?)e.Attribute("name") == name)
            .Attribute("value")!;

    static string Appendix(string path) => GrtLoadFile.Open(path).Xml.Descendants("appendix").Single().ToString();

    [Fact]
    public void CopyName_HasDate() =>
        Assert.Equal("H4350 (calibrated 2026-10-23)",
            PowderCalibrationSave.CopyName(new PowderName("Hodgdon", "H4350"), new DateTime(2026, 10, 23, 17, 5, 0)));

    // Calibrating a calibrated copy replaces its date instead of adding a second one.
    [Theory]
    [InlineData("H4350 (calibrated 2026-10-23)")]
    [InlineData("H4350 (calibrated 2026-10-23) Copy1")]
    [InlineData("H4350 (calibrated 2026-10-23) (calibrated 2026-11-01) Copy2")]
    [InlineData("H4350")]
    public void CopyName_ReplacesAnEarlierDate(string name) =>
        Assert.Equal("H4350 (calibrated 2026-11-18)",
            PowderCalibrationSave.CopyName(new PowderName("Hodgdon", name), new DateTime(2026, 11, 18)));

    [SampleFact]
    public void ToEntry_HoldsModelValues()
    {
        var e = PowderCalibrationSave.ToEntry(Calibrated(Load006()), "H4831 (calibrated 2026-10-23)");
        Assert.Equal("Hodgdon", e.Get("mname"));
        Assert.Equal("H4831 (calibrated 2026-10-23)", e.Get("pname"));
        Assert.Equal(0.777, GrtLoad.Val(e.Get("Ba")), 12);
        Assert.Equal(1.5, GrtLoad.Val(e.Get("a0")), 12);
        Assert.Equal(0.42, GrtLoad.Val(e.Get("z1")), 12);
        Assert.Equal(0.81, GrtLoad.Val(e.Get("z2")), 12);
        Assert.True(GrtLoad.Val(e.Get("Qex")) > 0);
    }

    [SampleFact]
    public void SaveCopy_AddsNewUserEntry()
    {
        var db = new UserDb(_dir.FullName);
        var m = Calibrated(Load006());
        Assert.Null(PowderCalibrationSave.FindUserEntry(db, m.Key));
        db.Add("propellant", PowderCalibrationSave.ToEntry(m, PowderCalibrationSave.CopyName(m.Key, DateTime.Today)));
        Assert.Single(db.Entries("propellant"));
        Assert.Null(PowderCalibrationSave.FindUserEntry(db, m.Key));   // the copy has its own name
    }

    [SampleFact]
    public void Update_ReplacesExistingUserEntry()
    {
        var db = new UserDb(_dir.FullName);
        var load = Load006();
        var own = PowderModel.From(load);
        db.Add("propellant", PowderCalibrationSave.ToEntry(own, own.Key.Name)
            .With("descr", "my lot notes").With("Qlty", "3").With("Br", "1.25"));
        var m = Calibrated(load);
        var found = PowderCalibrationSave.FindUserEntry(db, new PowderName(" hodgdon", "h4831"));
        Assert.NotNull(found);
        db.Update("propellant", found, PowderCalibrationSave.UpdateOf(found, m));
        var e = Assert.Single(db.Entries("propellant"));
        Assert.Equal(0.777, GrtLoad.Val(e.Get("Ba")), 12);
        Assert.Equal("my lot notes", e.Get("descr"));   // the user's own columns stay
        Assert.Equal("3", e.Get("Qlty"));
        Assert.Equal("", e.Get("Br"));   // the old model's derived burn rates no longer fit
    }

    [SampleFact]
    public void ApplyToFiles_KeepsChargesAndLadder()
    {
        var path = Saved("a");
        var before = GrtLoadFile.Open(path).Xml;
        var appendix = Appendix(path);
        var m = Calibrated(before).With("mc", 9).With("laddercnt", 1).With("laddermc", 1);
        var rows = PowderCalibrationSave.ApplyToFiles(m, [path], _ => false);
        Assert.Equal((path, (string?)null), Assert.Single(rows));
        var after = GrtLoadFile.Open(path).Xml;
        foreach (var n in new[] { "mc", "laddercnt", "laddermc" }) Assert.Equal(Input(before, n), Input(after, n));
        Assert.Equal(0.777, GrtLoad.Val(Input(after, "Ba")), 12);
        Assert.Equal(appendix, Appendix(path));
    }

    [SampleFact]
    public void ApplyToFiles_SkipsUnsavedOpenFile()
    {
        var path = Saved("a");
        var bytes = File.ReadAllBytes(path);
        var rows = PowderCalibrationSave.ApplyToFiles(Calibrated(Load006()), [path], p => p == path);
        Assert.Equal("open with unsaved changes", Assert.Single(rows).Error);
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [SampleFact]
    public void ApplyToFiles_ReadOnlyFile_ReportsAndContinues()
    {
        var locked = Saved("locked");
        var free = Saved("free");
        ReadOnly(locked);
        var rows = PowderCalibrationSave.ApplyToFiles(Calibrated(Load006()), [locked, free], _ => false);
        Assert.Equal(2, rows.Count);
        Assert.NotNull(rows[0].Error);
        Assert.Null(rows[1].Error);
        Assert.Equal(0.777, GrtLoad.Val(Input(GrtLoadFile.Open(free).Xml, "Ba")), 12);
        Assert.NotEqual(0.777, GrtLoad.Val(Input(GrtLoadFile.Open(locked).Xml, "Ba")));
    }

    [Fact]
    public void ApplyToFiles_MissingFile_ReportsAndContinues()
    {
        var rows = PowderCalibrationSave.ApplyToFiles(new PowderModel(new XElement("propellant")),
            [Path.Combine(_dir.FullName, "gone.grtload")], _ => false);
        Assert.NotNull(Assert.Single(rows).Error);
    }

    [SampleFact]
    public void PutBack_WritesTheOldBytes_OnlyWhileTheFileIsAsApplied()
    {
        var path = Saved("a");
        var before = File.ReadAllBytes(path);
        PowderCalibrationSave.ApplyToFiles(Calibrated(Load006()), [path], _ => false);
        var after = File.ReadAllBytes(path);
        Assert.Equal(PowderCalibrationSave.ChangedSince, PowderCalibrationSave.PutBack(path, before, [1, 2, 3]));
        Assert.Equal(after, File.ReadAllBytes(path));
        Assert.Null(PowderCalibrationSave.PutBack(path, before, after));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void PutBack_MissingFile_ReportsTheError() =>
        Assert.NotNull(PowderCalibrationSave.PutBack(Path.Combine(_dir.FullName, "gone.grtload"), [1], [2]));

    [Fact]
    public void Restore_PutsTheOriginalBack_OnlyWhileTheEntryIsAsWritten()
    {
        var db = new UserDb(_dir.FullName);
        var own = db.Add("propellant", UserEntry.FromValues([("mname", "Hodgdon"), ("pname", "H4831"), ("Ba", "0.5")]));
        var written = db.Update("propellant", own, own.With("Ba", "0.777"));
        var later = db.Update("propellant", written, written.With("descr", "edited"));
        Assert.False(db.Restore("propellant", written, own));
        Assert.Equal("edited", Assert.Single(db.Entries("propellant")).Get("descr"));
        Assert.True(db.Restore("propellant", later, own));
        Assert.Equal("0.5", Assert.Single(db.Entries("propellant")).Get("Ba"));
    }

    // Save renames a temp file over the target, so on Unix the folder decides; on Windows the file's attribute.
    static void ReadOnly(string path)
    {
        if (OperatingSystem.IsWindows()) File.SetAttributes(path, FileAttributes.ReadOnly);
        else File.SetUnixFileMode(Path.GetDirectoryName(path)!, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    }

    static void Writable(string dir)
    {
        if (OperatingSystem.IsWindows())
            foreach (var f in Directory.GetFiles(dir)) File.SetAttributes(f, FileAttributes.Normal);
        else File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    static PowderModel WithPn(string? pn) => new(new XElement("propellant",
        new XElement("input", new XAttribute("name", "mname"), new XAttribute("value", "Hodgdon")),
        new XElement("input", new XAttribute("name", "pname"), new XAttribute("value", "H4895")),
        new XElement("input", new XAttribute("name", "Ba"), new XAttribute("value", "0.8")),
        pn == null ? null : new XElement("input", new XAttribute("name", "pn"), new XAttribute("value", pn))));

    /// <summary>A fit with pn saves pn in the user DB copy and in Update; pn 1 is saved blank.</summary>
    [Fact]
    public void ToEntry_AndUpdate_KeepTheFittedPn()
    {
        Assert.Equal("1.08", PowderCalibrationSave.ToEntry(WithPn("1.08"), "H4895 (calibrated 2026-11-29)").Get("pn"));
        Assert.Equal("", PowderCalibrationSave.ToEntry(WithPn(null), "H4895").Get("pn"));
        var own = UserEntry.FromValues([("mname", "Hodgdon"), ("pname", "H4895"), ("Ba", "0.7"), ("pn", "1.2"), ("descr", "mine")]);
        Assert.Equal("1.08", PowderCalibrationSave.UpdateOf(own, WithPn("1.08")).Get("pn"));
        var back = PowderCalibrationSave.UpdateOf(own, WithPn("1"));
        Assert.Equal("", back.Get("pn"));   // fitted back to the standard
        Assert.Equal("mine", back.Get("descr"));
    }
}
