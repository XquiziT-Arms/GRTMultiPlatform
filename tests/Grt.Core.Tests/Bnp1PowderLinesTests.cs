// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Kolbe's defaults stay as issued and the user's own Ba values are lines beside
/// them, each with a name; a file from before that becomes one User line per powder.</summary>
public sealed class Bnp1PowderLinesTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "bnp1-lines-" + Guid.NewGuid().ToString("N"));

    public Bnp1PowderLinesTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    string File_ => Path.Combine(dir, "bnp1-powders.json");
    string CopyFile => Path.Combine(dir, Bnp1PowderStore.BeforeLinesName);

    static readonly PowderName N170 = new("Vihtavuori", "N170");
    static readonly PowderName X = new("Nobody", "Powder X");

    const string Old = """
        { "Version": 1, "Powders": {
          "vihtavuori|n170": { "Base": "Single", "Ba": 0.44914457, "Source": "user", "FittedFrom": null, "Date": "2026-12-09T10:00:00Z" },
          "nobody|powder x": { "Base": "Double", "Ba": 0.5, "Source": "fitted", "FittedFrom": "load.grtload", "Date": "2026-12-08T10:00:00Z" },
          "nobody|old seed": { "Base": "Double", "Ba": 0.3, "Source": "seeded from GRT", "FittedFrom": null, "Date": "2026-11-01T10:00:00Z" }
        } }
        """;

    static Bnp1Entry Line(double ba, string? name = null, int day = 1) =>
        new(Bnp1Base.Single, ba, "user", null, new DateTime(2026, 12, day, 0, 0, 0, DateTimeKind.Utc)) { Name = name };

    [Fact]
    public void AnOldFile_BecomesUserLines_AndIsCopiedBeforeTheFirstSave()
    {
        File.WriteAllText(File_, Old);
        var s = Bnp1PowderStore.Load(File_);
        var n170 = Assert.Single(s.Lines(N170));
        Assert.Equal((0.44914457, "user", null), (n170.Ba, n170.Source, n170.Name));
        Assert.Equal("load.grtload", Assert.Single(s.Lines(X)).FittedFrom);
        Assert.Equal(Bnp1Entry.VihtavuoriSource, s.Get(N170)!.Source);   // the default is as issued
        Assert.Equal(Old, File.ReadAllText(File_));   // reading changes nothing
        Assert.Equal(n170.Id, Bnp1PowderStore.Load(File_).Lines(N170)[0].Id);   // the same id every time

        var added = s.SetLine(N170, Line(0.46, " Krieger-1 ", 10));
        Assert.Equal("Krieger-1", added.Name);
        Assert.Equal(Old, File.ReadAllText(CopyFile));
        var again = Bnp1PowderStore.Load(File_);
        Assert.Equal([n170, added], again.Lines(N170));
        Assert.Single(again.Lines(X));
        Assert.Equal(1, again.OldSeededCount());
        again.SetLine(X, Line(0.6));
        Assert.Equal(Old, File.ReadAllText(CopyFile));   // only the first save copies
    }

    /// <summary>An older GMP reads the one entry per powder it knows: the newest line.</summary>
    [Fact]
    public void TheFile_StillHoldsEachPowdersNewestLine_ForAnOlderGmp()
    {
        var s = Bnp1PowderStore.Load(File_);
        s.SetLine(X, Line(0.7, "New", 5));
        s.SetLine(X, Line(0.6, "Old", 2));
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(File_));
        Assert.Equal(0.7, json.RootElement.GetProperty("Powders").GetProperty("nobody|powder x").GetProperty("Ba").GetDouble());
        Assert.Equal(2, json.RootElement.GetProperty("Lines").GetProperty("nobody|powder x").GetArrayLength());
        Assert.False(File.Exists(CopyFile));   // a new file has nothing to keep
    }

    [Fact]
    public void Lines_AreChangedAndDeletedOneByOne()
    {
        var s = Bnp1PowderStore.Load(File_);
        int changed = 0;
        s.Changed += () => changed++;
        var a = s.SetLine(N170, Line(0.45, "A"));
        var b = s.SetLine(N170, Line(0.46, "B"));
        s.SetLine(N170, a with { Ba = 0.47, Covolume = false, HeatLoss = 0.8 });
        Assert.Equal([0.47, 0.46], s.Lines(N170).Select(e => e.Ba));
        var read = Bnp1PowderStore.Load(File_).Lines(N170)[0];
        Assert.Equal((false, 0.8), (read.Covolume, read.HeatLoss));
        Assert.True(s.RemoveLine(N170, a.Id!));
        Assert.False(s.RemoveLine(N170, a.Id!));
        Assert.Equal([b], Bnp1PowderStore.Load(File_).Lines(N170));
        Assert.Equal(4, changed);
        Assert.Throws<ArgumentOutOfRangeException>(() => s.SetLine(N170, Line(0)));
    }

    [Fact]
    public void Set_NeverOverwritesANamedLine()
    {
        var s = Bnp1PowderStore.Load(File_);
        s.SetLine(N170, Line(0.45, "Named"));
        s.Set(N170, Line(0.46));
        s.Set(N170, Line(0.47));
        Assert.Equal([0.45, 0.47], s.Lines(N170).Select(e => e.Ba));
    }

    [Fact]
    public void FreeName_AddsANumber()
    {
        var s = Bnp1PowderStore.Load(File_);
        var a = s.SetLine(N170, Line(0.45, "Krieger-1"));
        s.SetLine(N170, Line(0.45, "Krieger-1 2"));
        Assert.Equal("Krieger-1 3", s.FreeName(N170, "krieger-1 ".Replace('k', 'K')));
        Assert.Equal("Krieger-1", s.FreeName(N170, "Krieger-1", a.Id));
        Assert.Equal("Krieger-1", s.FreeName(X, "Krieger-1"));   // per powder
    }

    [Fact]
    public void Default_EditedWithTheEditorsPassword_AndBackAsIssued()
    {
        var s = Bnp1PowderStore.Load(File_);
        var issued = s.Default(N170)!;
        s.SetDefault(N170, issued.Base, 0.5);
        Assert.True(s.IsDefaultEdited(N170));
        Assert.Empty(s.Lines(N170));   // never a User line
        var again = Bnp1PowderStore.Load(File_);
        Assert.Equal((0.5, Bnp1Entry.EditedSource), (again.Get(N170)!.Ba, again.Get(N170)!.Source));
        Assert.True(Bnp1Book.IsStarting(again.Default(N170)));
        Assert.False(Bnp1LoadBa.Keeps(again.Get(N170)!.Source));
        Assert.Equal(1, again.SetDefaults([(N170, issued.Base, null), (X, Bnp1Base.Single, null)]));
        Assert.Equal(issued, again.Default(N170));
        Assert.False(Bnp1PowderStore.Load(File_).IsDefaultEdited(N170));
    }

    [Fact]
    public void Rows_APowderWithoutADefault_HasOnlyItsLines()
    {
        var s = Bnp1PowderStore.Load(File_);
        Assert.Null(Assert.Single(Bnp1PowderList.Rows([(X, 4200)], s)).Shown);   // seeded per load
        s.SetLine(X, Line(0.45, "B"));
        s.SetLine(X, Line(0.46, "A"));
        Assert.Equal(["A", "B"], Bnp1PowderList.Rows([(X, 4200)], s).Select(r => r.Own!.Name));
        Assert.Empty(Bnp1BaseCheck.RowsOf(Bnp1PowderList.Rows([(X, 4200)], s)));
        s.SetLine(N170, Line(0.45, "C"));
        Assert.Single(Bnp1BaseCheck.RowsOf(Bnp1PowderList.Rows([(N170, 3800)], s)));   // the check file: each default once
    }

    /// <summary>An older GMP on the same user folder: it reads one entry per powder and writes only those back.</summary>
    static string AnOlderGmpSaves(string path, string? changedKey = null, double ba = 0)
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        json["Version"] = 1;
        json.Remove("Lines");
        json.Remove("Defaults");
        foreach (var (_, e) in json["Powders"]!.AsObject())
            foreach (var unknown in new[] { "Id", "Name", "NameDate" })
                e!.AsObject().Remove(unknown);
        if (changedKey is not null)
        {
            var e = json["Powders"]![changedKey]!;
            e["Ba"] = ba;
            e["Date"] = "2026-12-20T00:00:00Z";
        }
        return json.ToJsonString();
    }

    [Fact]
    public void AnOlderGmpSavingTheFile_LosesNoLine()
    {
        var s = Bnp1PowderStore.Load(File_);
        s.SetLine(X, Line(0.5, "A", 1));
        s.SetLine(X, Line(0.6, "B", 2));
        s.SetLine(N170, Line(0.45, "C", 3));
        s.SetDefault(N170, Bnp1Base.Single, 0.47);
        var expected = s.Lines(X);
        File.WriteAllText(File_, AnOlderGmpSaves(File_, "vihtavuori|n170", 0.46));

        var again = Bnp1PowderStore.Load(File_);
        Assert.Equal(expected, again.Lines(X));   // names and ids too
        Assert.Equal([("C", 0.45), (null, 0.46)], again.Lines(N170).Select(e => (e.Name, e.Ba)));   // what it changed is a line of its own
        Assert.Equal(0.47, again.Default(N170)!.Ba);
        Assert.Equal(4, Bnp1PowderStore.ReadLines(File_).Count);

        again.SetLine(X, Line(0.7, "D", 4));   // the file is whole again
        Assert.Equal(["A", "B", "D"], Bnp1PowderStore.Load(File_).Lines(X).Select(e => e.Name));
        Assert.Contains("\"Lines\"", File.ReadAllText(File_));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "Version": 1, "Powders": {} }""")]
    public void ACopyThatCantBeUsed_IsAsNone(string copy)
    {
        File.WriteAllText(File_, Old);
        File.WriteAllText(Path.Combine(dir, Bnp1PowderStore.CopyName), copy);
        var s = Bnp1PowderStore.Load(File_);
        Assert.Single(s.Lines(N170));
        Assert.Single(s.Lines(X));
    }

    [Fact]
    public void TheCopy_IsOnlyForAfterAnOlderGmp()
    {
        var s = Bnp1PowderStore.Load(File_);
        var a = s.SetLine(X, Line(0.5, "A"));
        var copy = Path.Combine(dir, Bnp1PowderStore.CopyName);
        var was = File.ReadAllText(copy);
        s.RemoveLine(X, a.Id!);
        File.WriteAllText(copy, was);
        Assert.Empty(Bnp1PowderStore.Load(File_).Lines(X));   // this GMP's own file stands
    }
}
