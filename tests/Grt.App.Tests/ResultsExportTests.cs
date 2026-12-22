// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>File ▸ Export simulation results as.. (GRT's ExportResultsWin): one JSON
/// tree (file name, spec sections, results in display units, messages, data points), written as GRT's XML, JSON, a
/// CSV folder or an .ods spreadsheet.</summary>
public sealed class ResultsExportTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grt-expres-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly FakeDialogs _dialogs = new();
    readonly List<string> _opened = [];

    public void Dispose()
    {
        _ws.Dispose();
        Directory.Delete(_tmp, recursive: true);
    }

    (LoadDocument Doc, ComputeOutcome Outcome) Computed(string path)
    {
        var doc = _ws.Open(path);
        return (doc, LadderDriver.Compute(doc.Snapshot(), new Settings()));
    }

    JsonObject Tree(string path, ExportResultsConfig? c = null)
    {
        var (doc, o) = Computed(path);
        return ResultsExport.Tree(doc, o, UnitSet.Metric, c ?? ExportResultsConfig.Default, "out.xml");
    }

    /// <summary>The ladder sample's results: its steps and the load.</summary>
    int LadderRuns => Computed(Samples.Load(Samples.Ladder)).Outcome.Steps.Count + 1;

    static string[] Keys(JsonObject o) => o.Select(kv => kv.Key).ToArray();

    [SampleFact]
    public void Tree_SingleLoad_HasGrtsKeysInOrder()
    {
        var t = Tree(Samples.First);
        Assert.Equal(["File", "caliber", "caliberspec", "gun", "projectile", "propellant", "charge", "results", "messages",
            "datapointsinfo", "datapoints"], Keys(t));
        Assert.Equal("out.xml", (string?)t["File"]);
        Assert.EndsWith(" g", (string?)t["charge"]);
        var results = Keys(t["results"]!.AsObject());
        Assert.Equal(ExportResultsConfig.ResultKeys.Where(results.Contains), results);   // GRT's order
        Assert.Contains("PeakPressure", results);
        Assert.EndsWith(" bar", (string?)t["results"]!["PeakPressure"]);
        Assert.EndsWith(" %", (string?)t["results"]!["LoadRatio"]);
        Assert.EndsWith(" ms", (string?)t["results"]!["BarrelTime"]);
        Assert.Equal(["errors", "warnings", "notes"], Keys(t["messages"]!.AsObject()));
        Assert.Equal(["x_unit", "z_unit", "p_unit", "v_unit", "e_unit", "t_unit", "PointIdxZ1", "PointIdxPmax",
            "PointIdxBurnout", "PointIdxBurnedEnergy95"], Keys(t["datapointsinfo"]!.AsObject()));
        Assert.Equal(["x", "z", "p", "v", "e", "t"], Keys(t["datapoints"]!.AsArray()[0]!.AsObject()));
    }

    [SampleFact]
    public void Tree_FollowsTheTicks()
    {
        var c = ExportResultsConfig.Default with
        {
            ResultValues = ["MuzzleVelocity", "PeakPressure"], GunSpec = false, CaliberSpec = false, Curves = false,
        };
        var t = Tree(Samples.First, c);
        Assert.Equal(["File", "projectile", "propellant", "charge", "results", "messages"], Keys(t));
        Assert.Equal(["PeakPressure", "MuzzleVelocity"], Keys(t["results"]!.AsObject()));
    }

    [SampleFact]
    public void Tree_Ladder_OneItemPerCharge_SmallestFirst()
    {
        var path = Samples.Load(Samples.Ladder);
        var t = Tree(path, ExportResultsConfig.Default with { Ladder = true });
        var items = t["ladder"]!.AsArray();
        Assert.Equal(LadderRuns, items.Count);   // the steps and the load
        var charges = items.Select(i => double.Parse(((string)i!["charge"]!).Split(' ')[0],
            System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(charges.Order(), charges);
        Assert.Equal(["charge", "results", "messages", "datapointsinfo", "datapoints"], Keys(items[0]!.AsObject()));
        Assert.DoesNotContain("results", Keys(t));
        // the load only: no ladder array
        Assert.Contains("results", Keys(Tree(path)));
    }

    [SampleFact]
    public void Tree_LadderAskedWithoutALadder_IsTheLoadAlone()
    {
        var t = Tree(Samples.First, ExportResultsConfig.Default with { Ladder = true });
        Assert.Single(t["ladder"]!.AsArray());
    }

    [Theory]
    [InlineData(1.0, 10, new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 })]
    [InlineData(0.5, 10, new[] { 0, 1, 3, 5, 7, 9 })]
    [InlineData(0.25, 10, new[] { 0, 1, 5, 9 })]
    public void Thin_KeepsPointWhenCeilRises_AndTheLast(double r, int count, int[] kept) =>
        Assert.Equal(kept, ResultsExport.Thin(count, r, []));

    [Fact]
    public void Thin_AlwaysKeepsTheKeyPoints() =>
        Assert.Equal([0, 1, 4, 5, 9], ResultsExport.Thin(10, 0.25, [4, -1]));

    [SampleFact]
    public void Tree_ThinnedPoints_RenumberTheKeyIndexes()
    {
        var full = Tree(Samples.First);
        var thin = Tree(Samples.First, ExportResultsConfig.Default with { Resolution = 0.1 });
        Assert.True(thin["datapoints"]!.AsArray().Count < full["datapoints"]!.AsArray().Count);
        int pmax = (int)thin["datapointsinfo"]!["PointIdxPmax"]!;
        int fullPmax = (int)full["datapointsinfo"]!["PointIdxPmax"]!;
        Assert.Equal((string?)full["datapoints"]![fullPmax]!["p"], (string?)thin["datapoints"]![pmax]!["p"]);
    }

    [SampleFact]
    public void Xml_IsGrtsLayout()
    {
        var t = Tree(Samples.Load(Samples.Ladder), ExportResultsConfig.Default with { Ladder = true });
        var xml = ResultsExport.Xml(t);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>", xml);
        var root = XDocument.Parse(xml).Root!;
        Assert.Equal("GordonsReloadingTool", root.Name.LocalName);
        Assert.Equal("out.xml", root.Elements("value").First(e => (string?)e.Attribute("name") == "File").Attribute("value")!.Value);
        var ladder = root.Elements("ladder").ToList();
        Assert.Equal(LadderRuns, ladder.Count);
        Assert.NotNull(ladder[0].Attribute("charge"));
        var peak = ladder[0].Element("results")!.Elements("value").First(e => (string?)e.Attribute("name") == "PeakPressure");
        Assert.Equal("bar", (string?)peak.Attribute("unit"));
        Assert.Equal("number", (string?)peak.Attribute("type"));
        Assert.DoesNotContain(" ", (string)peak.Attribute("value")!);
        var point = ladder[0].Element("datapoints")!.Elements("point").First();
        Assert.Equal("0", (string?)point.Attribute("index"));
        Assert.NotNull(point.Attribute("p"));
        // a name with a space stays one string
        var name = root.Element("caliber")!.Elements("value").First(e => (string?)e.Attribute("name") == "CaliberName");
        Assert.Equal("string", (string?)name.Attribute("type"));
        Assert.Null(name.Attribute("unit"));
    }

    [Fact]
    public void Xml_MessagesHaveNoWrapper()
    {
        var t = new JsonObject
        {
            ["messages"] = new JsonObject
            {
                ["errors"] = new JsonArray("bad & worse"),
                ["warnings"] = new JsonArray(),
                ["notes"] = new JsonArray("a note"),
            },
        };
        var messages = XDocument.Parse(ResultsExport.Xml(t)).Root!.Element("messages")!;
        Assert.Equal("bad & worse", messages.Element("error")!.Attribute("value")!.Value);
        Assert.Null(messages.Element("errors"));
        Assert.Equal("a note", messages.Element("notes")!.Element("value")!.Attribute("value")!.Value);
    }

    [SampleFact]
    public void Json_RoundTrips()
    {
        var t = Tree(Samples.First);
        Assert.Equal(t.ToJsonString(), JsonNode.Parse(ResultsExport.Json(t))!.ToJsonString());
    }

    /// <summary>A second export to the same name replaces the earlier export: no stale "Results" folders stay.</summary>
    [SampleFact]
    public void Csv_AgainOverAnEarlierExport_LeavesNoStaleResults()
    {
        var path = Path.Combine(_tmp, "006 test.csv");
        var ladder = Tree(Samples.Load(Samples.Ladder), ExportResultsConfig.Default with { Ladder = true });
        var folder = ResultsExport.Write(path, ladder, "csv");
        File.WriteAllText(Path.Combine(folder, ".DS_Store"), "");
        ResultsExport.Write(path, Tree(Samples.Load(Samples.Ladder), ExportResultsConfig.Default), "csv");
        Assert.Single(Directory.GetDirectories(folder, "Results *"));
        Assert.Empty(Directory.GetDirectories(_tmp, "*tmp*"));
    }

    /// <summary>A folder of that name holding anything else is never deleted or mixed into: the export fails.</summary>
    [SampleFact]
    public void Csv_OverAFolderOfOtherFiles_IsRefused_AndTouchesNothing()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_tmp, "006 test")).FullName;
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "keep");
        var t = Tree(Samples.Load(Samples.Ladder), ExportResultsConfig.Default);
        Assert.Throws<IOException>(() => ResultsExport.Write(Path.Combine(_tmp, "006 test.csv"), t, "csv"));
        Assert.Equal(["notes.txt"], Directory.GetFileSystemEntries(folder).Select(Path.GetFileName));
        Assert.Single(Directory.GetFileSystemEntries(_tmp));
    }

    /// <summary>A folder of the user's own .csv files (a spreadsheet folder) is not an earlier export: it is refused
    /// and left alone (review final m4).</summary>
    [SampleFact]
    public void Csv_OverAFolderOfOtherCsvFiles_IsRefused_AndTouchesNothing()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_tmp, "006 test")).FullName;
        File.WriteAllText(Path.Combine(folder, "my loads.csv"), "keep");
        var t = Tree(Samples.Load(Samples.Ladder), ExportResultsConfig.Default);
        Assert.Throws<IOException>(() => ResultsExport.Write(Path.Combine(_tmp, "006 test.csv"), t, "csv"));
        Assert.Equal(["my loads.csv"], Directory.GetFileSystemEntries(folder).Select(Path.GetFileName));
    }

    [SampleFact]
    public void Csv_IsAFolderOfFiles()
    {
        var t = Tree(Samples.Load(Samples.Ladder), ExportResultsConfig.Default with { Ladder = true });
        var folder = ResultsExport.Write(Path.Combine(_tmp, "006 test.csv"), t, "csv");
        Assert.Equal(Path.Combine(_tmp, "006 test"), folder);
        foreach (var f in new[] { "caliber", "caliberspec", "gun", "projectile", "propellant" })
            Assert.True(File.Exists(Path.Combine(folder, f + ".csv")), f);
        var results = Directory.GetDirectories(folder, "Results *");
        Assert.Equal(LadderRuns, results.Length);
        var lines = File.ReadAllLines(Path.Combine(results[0], "results.csv"));
        Assert.Equal("name,value", lines[0]);
        Assert.Matches("^\"PeakPressure\",\"[0-9]+ bar\"$", lines[1]);
        Assert.StartsWith("index,x,z,p,v,e,t", File.ReadAllLines(Path.Combine(results[0], "datapoints.csv"))[0]);
        Assert.True(File.Exists(Path.Combine(results[0], "messages.csv")));
        Assert.True(File.Exists(Path.Combine(results[0], "datapointsinfo.csv")));
    }

    [SampleFact]
    public void Ods_IsARealSpreadsheet()
    {
        var t = Tree(Samples.Load(Samples.Ladder), ExportResultsConfig.Default with { Ladder = true });
        var path = ResultsExport.Write(Path.Combine(_tmp, "006 test.ods"), t, "ods");
        using var zip = ZipFile.OpenRead(path);
        var first = zip.Entries[0];
        Assert.Equal("mimetype", first.FullName);
        Assert.Equal(first.Length, first.CompressedLength);   // stored, as ODF requires
        using (var r = new StreamReader(first.Open())) Assert.Equal("application/vnd.oasis.opendocument.spreadsheet", r.ReadToEnd());
        Assert.NotNull(zip.GetEntry("META-INF/manifest.xml"));
        XNamespace table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
        var content = XDocument.Load(zip.GetEntry("content.xml")!.Open());
        var sheets = content.Descendants(table + "table").Select(s => (string)s.Attribute(table + "name")!).ToList();
        Assert.Equal("Cartridge Specs", sheets[0]);
        Assert.Equal("Ladder", sheets[1]);
        Assert.Equal(LadderRuns + 2, sheets.Count);   // specs, the ladder, then one per result
        Assert.Equal(sheets.Count, sheets.Distinct().Count());
    }

    [SampleFact]
    public void Ods_LadderSheet_OneColumnPerCharge()
    {
        var t = Tree(Samples.Load(Samples.Ladder), ExportResultsConfig.Default with { Ladder = true });
        var path = ResultsExport.Write(Path.Combine(_tmp, "006 ladder.ods"), t, "ods");
        using var zip = ZipFile.OpenRead(path);
        XNamespace table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0", office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
        var sheet = XDocument.Load(zip.GetEntry("content.xml")!.Open()).Descendants(table + "table")
            .Single(s => (string?)s.Attribute(table + "name") == "Ladder");
        var rows = sheet.Elements(table + "table-row")
            .Select(r => r.Elements(table + "table-cell").Select(c => c.Value).ToList()).ToList();
        Assert.Equal(["Name", "Unit", .. Enumerable.Range(1, LadderRuns).Select(i => $"Charge {i}")], rows[0]);
        Assert.Equal("charge", rows[1][0]);
        Assert.False(string.IsNullOrEmpty(rows[1][1]));   // the charge's unit
        var ladder = t["ladder"]!.AsArray();
        for (int i = 0; i < LadderRuns; i++)
            Assert.Equal(ladder[i]!["charge"]!.GetValue<string>().Split(' ')[0], rows[1][i + 2]);
        var results = ladder[0]!["results"]!.AsObject();
        Assert.Equal(results.Count(kv => kv.Value is JsonValue) + 1, rows.Count - 1);   // the charge, then each value
        var row = sheet.Elements(table + "table-row").ElementAt(2);
        Assert.Equal("float", (string?)row.Elements(table + "table-cell").ElementAt(2).Attribute(office + "value-type"));
    }

    [SampleTheory]
    [InlineData("xml")]
    [InlineData("json")]
    public void Write_TextFormats_WriteTheFile(string format)
    {
        var path = Path.Combine(_tmp, "006 test." + format);
        Assert.Equal(path, ResultsExport.Write(path, Tree(Samples.First), format));
        Assert.True(new FileInfo(path).Length > 1000);
    }

    [AvaloniaFact]
    public void Window_ShowsEveryTick()
    {
        var vm = new ExportResultsViewModel(ExportResultsConfig.Default);
        var w = new Grt.App.Views.ExportResultsWindow { DataContext = vm };
        w.Show();
        var boxes = w.GetVisualDescendants().OfType<Avalonia.Controls.CheckBox>().ToList();
        Assert.Equal(vm.Specs.Count + vm.Results.Count + 2, boxes.Count);   // and Curves, Show exported file
        w.Close();
    }

    [Fact]
    public void Config_Valid_DropsUnknownsAndClamps()
    {
        var c = ExportResultsConfig.Valid(ExportResultsConfig.Default with
        {
            ResultValues = ["muzzlevelocity", "Nope", "PeakPressure"], Format = "doc", Resolution = 5,
        });
        Assert.Equal(["PeakPressure", "MuzzleVelocity"], c.ResultValues);
        Assert.Equal(("xml", 1.0), (c.Format, c.Resolution));
        Assert.Equal(ExportResultsConfig.Default, ExportResultsConfig.Valid(null));
    }

    [Fact]
    public void Dialog_ShowsTheConfig_AndGivesItBack()
    {
        var vm = new ExportResultsViewModel(ExportResultsConfig.Default);
        Assert.Equal(4, vm.Specs.Count);
        Assert.Equal(ExportResultsConfig.ResultKeys.Count, vm.Results.Count);
        Assert.All(vm.Results, r => Assert.True(r.Ticked));
        Assert.Contains(vm.Results, r => r.Label == "Optimal Barrel Time (OBT) (Time)");   // GRT's label + " (Time)"
        Assert.Contains(vm.Results, r => r.Label == "Optimal Barrel Time (OBT) (Node)");
        // translatable: the suffix comes from the strings, not hard-coded English
        Assert.Equal("{0} (Time)|{0} (Node)", Strings.Get("ExpRes_ObtTime") + "|" + Strings.Get("ExpRes_ObtNode"));
        Assert.Equal(["XML (raw data)", "JSON (raw data)", "CSV (raw data)", "ODS (OpenOffice spreadsheet)"], vm.Formats);
        Assert.Equal(100, vm.Resolution);
        vm.Results[0].Ticked = false;
        vm.Specs[1].Ticked = false;
        vm.LadderAll = true;
        vm.Format = 2;
        vm.Resolution = 40;
        vm.ShowAfter = true;
        var (c, show) = vm.Accept();
        Assert.True(show);
        Assert.DoesNotContain("PeakPressure", c.ResultValues);
        Assert.False(c.GunSpec);
        Assert.Equal((true, "csv", 0.4), (c.Ladder, c.Format, c.Resolution));
    }

    MainWindowViewModel Main(ReloadingDb db) =>
        new(_ws, db, TestUserDb.Unused(), _dialogs, a => a()) { Opener = p => { _opened.Add(p); return true; } };

    [SampleAvaloniaFact]
    public async Task Command_ExportsTheLoad_SuggestsItsName_KeepsTheConfig()
    {
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var main = Main(db);
        var load = Path.Combine(_tmp, "006 test.grtload");
        File.Copy(Samples.First, load);
        await main.OpenPathAsync(load);
        for (int i = 0; i < 200 && _ws.StateOf(main.Selected!.Document)?.Outcome == null; i++) await Task.Delay(50);
        var json = Path.Combine(_tmp, "006 test.json");
        var config = ExportResultsConfig.Default with { Format = "json", Curves = false };
        _dialogs.ExportResults.Enqueue((config, true));
        _dialogs.ExportSaves.Enqueue(json);
        await main.ExportResultsCommand.ExecuteAsync(null);
        Assert.Equal([("006 test.json", "json")], _dialogs.ExportNames);
        Assert.Equal("006 test.json", (string?)JsonNode.Parse(File.ReadAllText(json))!["File"]);
        Assert.Equal([json], _opened);
        Assert.Equal(config, main.ExportResults);
    }

    /// <summary>Any failure to write (here a path the system refuses outright) is a message, not a crash.</summary>
    [SampleAvaloniaFact]
    public async Task Command_BadPath_ShowsAnError()
    {
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var main = Main(db);
        await main.OpenPathAsync(Samples.First);
        for (int i = 0; i < 200 && _ws.StateOf(main.Selected!.Document)?.Outcome == null; i++) await Task.Delay(50);
        _dialogs.ExportResults.Enqueue((ExportResultsConfig.Default with { Format = "json" }, true));
        _dialogs.ExportSaves.Enqueue(Path.Combine(_tmp, "bad\0name.json"));
        await main.ExportResultsCommand.ExecuteAsync(null);
        Assert.Single(_dialogs.Errors);
        Assert.Empty(_opened);
    }

    /// <summary>An edit whose compute has not finished: the results would be the old input's, so nothing is written.</summary>
    [SampleAvaloniaFact]
    public async Task Command_WhileAnEditIsComputing_WritesNothing()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromSeconds(30));   // the edit's compute stays pending
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var main = new MainWindowViewModel(ws, db, TestUserDb.Unused(), _dialogs, a => a()) { Opener = p => { _opened.Add(p); return true; } };
        await main.OpenPathAsync(Samples.First);
        var doc = main.Selected!.Document;
        for (int i = 0; i < 200 && ws.StateOf(doc)?.Outcome == null; i++) await Task.Delay(50);
        doc.SetNumber("propellant", "mc", doc.GetNumber("propellant", "mc") * 1.05, "g");
        var json = Path.Combine(_tmp, "stale.json");
        _dialogs.ExportResults.Enqueue((ExportResultsConfig.Default with { Format = "json" }, true));
        _dialogs.ExportSaves.Enqueue(json);
        await main.ExportResultsCommand.ExecuteAsync(null);
        Assert.False(File.Exists(json));
        Assert.Equal([Strings.Get("ExpRes_NoResults")], _dialogs.Errors);
        Assert.Empty(_opened);
    }

    /// <summary>CSV writes a folder named like the file; an existing one is replaced only after the user agrees.</summary>
    [SampleAvaloniaFact]
    public async Task Command_Csv_ExistingFolder_AsksBeforeReplacing()
    {
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var main = Main(db);
        await main.OpenPathAsync(Samples.First);
        for (int i = 0; i < 200 && _ws.StateOf(main.Selected!.Document)?.Outcome == null; i++) await Task.Delay(50);
        var csv = Path.Combine(_tmp, "out.csv");
        var folder = Path.Combine(_tmp, "out");
        Directory.CreateDirectory(folder);
        var config = ExportResultsConfig.Default with { Format = "csv", Curves = false };
        _dialogs.ExportResults.Enqueue((config, false));
        _dialogs.ExportSaves.Enqueue(csv);
        await main.ExportResultsCommand.ExecuteAsync(null);   // declined
        Assert.Single(_dialogs.Asked);
        Assert.Empty(Directory.GetFileSystemEntries(folder));

        _dialogs.ExportResults.Enqueue((config, false));
        _dialogs.ExportSaves.Enqueue(csv);
        _dialogs.Confirms.Enqueue(true);
        await main.ExportResultsCommand.ExecuteAsync(null);
        Assert.NotEmpty(Directory.GetFileSystemEntries(folder));
    }

    /// <summary>A folder (or file) of that name that is not an earlier export is refused before any "Replace it?"
    /// question, with a translated message (it asked, then refused in English).</summary>
    [SampleAvaloniaFact]
    public async Task Command_Csv_FolderOfOtherFiles_RefusedWithoutAsking()
    {
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var main = Main(db);
        await main.OpenPathAsync(Samples.First);
        for (int i = 0; i < 200 && _ws.StateOf(main.Selected!.Document)?.Outcome == null; i++) await Task.Delay(50);
        var folder = Directory.CreateDirectory(Path.Combine(_tmp, "out")).FullName;
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "keep");
        _dialogs.ExportResults.Enqueue((ExportResultsConfig.Default with { Format = "csv", Curves = false }, false));
        _dialogs.ExportSaves.Enqueue(Path.Combine(_tmp, "out.csv"));
        await main.ExportResultsCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.Asked);
        Assert.Equal([Strings.Format("ExpRes_CsvNotExport", folder)], _dialogs.Errors);
        Assert.Equal(["notes.txt"], Directory.GetFileSystemEntries(folder).Select(Path.GetFileName));
    }

    [SampleAvaloniaFact]
    public async Task Command_Cancelled_WritesNothing()
    {
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var main = Main(db);
        await main.OpenPathAsync(Samples.First);
        for (int i = 0; i < 200 && _ws.StateOf(main.Selected!.Document)?.Outcome == null; i++) await Task.Delay(50);
        await main.ExportResultsCommand.ExecuteAsync(null);   // dialog closed
        Assert.Empty(_dialogs.ExportNames);
        _dialogs.ExportResults.Enqueue((ExportResultsConfig.Default, true));
        await main.ExportResultsCommand.ExecuteAsync(null);   // save dialog cancelled
        Assert.Single(_dialogs.ExportNames);
        Assert.Empty(_opened);
        Assert.Empty(Directory.GetFiles(_tmp));
    }

    [Fact]
    public void Command_NeedsALoad()
    {
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var main = Main(db);
        Assert.False(main.ExportResultsCommand.CanExecute(null));
    }

    [Fact]
    public void Config_SurvivesTheSession()
    {
        var c = ExportResultsConfig.Default with { ResultValues = ["MuzzleEnergy"], Ladder = true, Format = "ods", Resolution = 0.3 };
        var text = System.Text.Json.JsonSerializer.Serialize(new LastOpen([], 0) with { ExportResults = c });
        var back = System.Text.Json.JsonSerializer.Deserialize<LastOpen>(text)!.ExportResults!;
        Assert.Equal(c.ResultValues, back.ResultValues);
        Assert.Equal((true, "ods", 0.3), (back.Ladder, back.Format, back.Resolution));
    }
}
