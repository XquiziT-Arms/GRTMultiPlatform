// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>The user's own Kolbe lines in a file of their own, which can be trimmed and read back
/// without touching the Kolbe defaults.</summary>
public sealed class Bnp1UserLinesFileTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "bnp1-user-" + Guid.NewGuid().ToString("N"));

    public Bnp1UserLinesFileTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    static readonly PowderName N170 = new("Vihtavuori", "N170");
    static readonly PowderName X = new("Nobody", "Powder \"X\", new");

    Bnp1PowderStore Store(string name = "a.json") => Bnp1PowderStore.Load(Path.Combine(dir, name));

    static Bnp1Entry Line(double ba, string? name = null, int day = 1) =>
        new(Bnp1Base.Single, ba, "user", null, new DateTime(2026, 12, day, 8, 30, 15, DateTimeKind.Utc)) { Name = name };

    static Bnp1UserLine[] LinesOf(Bnp1PowderStore s) => [.. new[] { N170, X }.SelectMany(p => s.Lines(p).Select(e => new Bnp1UserLine(p, e)))];

    static Bnp1Entry Bare(Bnp1Entry e) => e with { Id = null, NameDate = null };

    [Fact]
    public void EverythingALineHolds_ComesBackExactly_InAnEmptyCopy()
    {
        var s = Store();
        s.SetLine(N170, Line(0.44914457123456789, "Krieger-1", 3));
        s.SetLine(N170, Line(1.0 / 3));
        s.SetLine(X, new Bnp1Entry(Bnp1Base.Double, 0.5172839, "fitted", "Ladder, 5 loads.grtload", new DateTime(2026, 11, 30, 23, 59, 58, DateTimeKind.Utc))
            { Name = "a \"quoted\", name", HeatLoss = 0.125, Covolume = true });
        s.SetLine(X, Line(0.6, "covolume off", 4) with { HeatLoss = 0, Covolume = false, Note = "lot 7, \"dry\"" });
        var path = Path.Combine(dir, "User powder bases 2026-12-12.csv");
        Bnp1UserLinesFile.Write(path, LinesOf(s));

        var read = Bnp1UserLinesFile.Read(File.ReadAllText(path));
        var copy = Store("b.json");
        var changes = Bnp1UserLinesFile.Changes(read, copy);
        Assert.All(changes, c => Assert.True(c.Old is null && c.Suggested));
        Assert.Equal(4, Bnp1UserLinesFile.Apply(copy, changes));
        Assert.Equal(LinesOf(s).Select(l => (l.Powder, Bare(l.Entry))), LinesOf(Store("b.json")).Select(l => (l.Powder, Bare(l.Entry))));
        Assert.Empty(Bnp1UserLinesFile.Changes(read, s));   // its own file changes nothing
        Assert.Empty(Bnp1UserLinesFile.Changes(read, copy));
    }

    [Fact]
    public void AnyBa_ComesBackToTheLastDigit()
    {
        var random = new Random(7);
        for (int i = 0; i < 2000; i++)
        {
            double ba = 0.05 + random.NextDouble() * 3;
            double back = Assert.Single(Bnp1UserLinesFile.Read(Bnp1UserLinesFile.Export([new(N170, Line(ba))]))).Entry.Ba;
            Assert.InRange(back, Math.BitDecrement(ba), Math.BitIncrement(ba));
        }
    }

    /// <summary>A spreadsheet that saves semicolons and decimal commas, with moved and missing columns and empty rows.</summary>
    [Fact]
    public void ASpreadsheetsVersion_Reads()
    {
        var l = Assert.Single(Bnp1UserLinesFile.Read("﻿Ba;Base;User line;Powder;Maker;Heat loss %\r\n" +
            $"{Bnp1BaseCheck.ShowBa(Bnp1Book.ToBookBa(0.5)).Replace('.', ',')};double;Krieger-1;N170;Vihtavuori;12,5\r\n;;;;;\r\n")
            .Select(x => x with { Powder = new(x.Powder.Maker, x.Powder.Name) }));
        Assert.Equal((N170, Bnp1Base.Double, "Krieger-1", "user", 0.125, null), (l.Powder, l.Entry.Base, l.Entry.Name, l.Entry.Source, l.Entry.HeatLoss, l.Entry.Covolume));
        Assert.Equal(0.5, l.Entry.Ba, 4);
    }

    [Fact]
    public void TheTwoFiles_AreToldApart()
    {
        Assert.True(Bnp1UserLinesFile.Is(Bnp1UserLinesFile.Export([])));
        Assert.True(Bnp1UserLinesFile.Is("\r\nMaker;Powder;user line;Base;Ba\r\n"));
        Assert.False(Bnp1UserLinesFile.Is(Bnp1BaseCheck.Export([])));
        Assert.False(Bnp1UserLinesFile.Is(""));
        Assert.False(Bnp1UserLinesFile.Is("not a list"));
    }

    [Theory]
    [InlineData("", "the file is empty")]
    [InlineData("Maker,Powder,User line,Base\r\n", "column")]
    [InlineData("{0}Vihtavuori,,x,Single,0.1\r\n", "line 2: no powder")]
    [InlineData("{0}Vihtavuori,N170,x,Triple,0.1\r\n", "line 2: base \"Triple\"")]
    [InlineData("{0}Vihtavuori,N170,x,Single,0.1\r\nVihtavuori,N170,y,Single,-1\r\n", "line 3: Ba \"-1\"")]
    [InlineData("{0}Vihtavuori,N170,x,Single,\r\n", "line 2: Ba \"\"")]
    public void ABadFile_SaysWhere(string text, string says) =>
        Assert.Contains(says, Assert.Throws<FormatException>(() =>
            Bnp1UserLinesFile.Read(text.Replace("{0}", "Maker,Powder,User line,Base,Ba\r\n"))).Message);

    /// <summary>A file without notes never takes one away, a note alone is a change, and a note written here after the
    /// file's line is not replaced unless ticked.</summary>
    [Fact]
    public void Notes_AreKept_AndANewerOneIsNotReplacedUnasked()
    {
        var s = Store();
        var day = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
        var noted = s.SetLine(N170, Line(0.41, "Noted", 1) with { Note = " lot 7 ", NameDate = day });
        var plain = s.SetLine(N170, Line(0.42, "Plain", 1));
        Assert.Equal("lot 7", noted.Note);
        Assert.Equal("lot 7", Store().Lines(N170)[0].Note);   // saved

        Assert.Empty(Bnp1UserLinesFile.Changes([new(N170, Line(0.41, "Noted", 1))], s));
        var ba = Assert.Single(Bnp1UserLinesFile.Changes([new(N170, Line(0.5, "Noted", 2))], s));
        Assert.Equal(("lot 7", true), (ba.Entry.Note, ba.Suggested));

        var notes = Bnp1UserLinesFile.Changes([new(N170, Line(0.41, "Noted", 1) with { Note = "lot 8" }),
            new(N170, Line(0.42, "Plain", 1) with { Note = "lot 9" })], s);
        Assert.Equal([(noted.Id, "lot 8", false), (plain.Id, "lot 9", true)], notes.Select(c => (c.Entry.Id, c.Entry.Note!, c.Suggested)));
    }

    [Fact]
    public void Changes_ReplaceByName_AddTheRest_AndLeaveEverythingElse()
    {
        var s = Store();
        var kept = s.SetLine(N170, Line(0.41, "Kept", 1));
        var older = s.SetLine(N170, Line(0.42, "Krieger-1", 2));
        var newer = s.SetLine(N170, Line(0.43, "Newer here", 9));
        var defaults = s.Default(N170);
        var changes = Bnp1UserLinesFile.Changes(
            [new(N170, Line(0.52, "krieger-1", 5)), new(N170, Line(0.53, "Newer here", 5)), new(N170, Line(0.54, "Twice", 5)),
             new(N170, Line(0.55, "Twice", 5)), new(N170, Line(0.41, "Kept", 8))], s);
        Assert.Equal([("Krieger-1", older, true), ("Newer here", newer, false), ("Twice", null, true), ("Twice 2", null, true)],
            changes.Select(c => (c.Entry.Name!, c.Old, c.Suggested)));

        Bnp1UserLinesFile.Apply(s, changes.Where(c => c.Suggested));
        var after = Store().Lines(N170);
        Assert.Equal(5, after.Count);
        Assert.Contains(kept, after);
        Assert.Contains(newer, after);
        Assert.Equal(0.52, Assert.Single(after, e => e.Id == older.Id).Ba);
        Assert.Equal(defaults, Store().Default(N170));
        Assert.False(Store().IsDefaultEdited(N170));
    }
}
