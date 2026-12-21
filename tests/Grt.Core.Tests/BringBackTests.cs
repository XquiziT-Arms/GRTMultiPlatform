// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Extras ▸ Bring back changes…: a USB copy's new and changed entries, powders, files and loads.</summary>
public sealed class BringBackTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtbringback-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    string Stick => Path.Combine(_tmp, "stick", "GRTMultiPlatform");
    string StickData => Path.Combine(Stick, UserDb.PortableFolderName);
    string Here => Path.Combine(_tmp, "pc", "user");
    string HereLoads => Path.Combine(_tmp, "pc", "Loads");

    static UserEntry Bullet(string name, string mdate = "", string weight = "150") =>
        DbEntry.Blank("projectile").With("mname", "Sierra").With("pname", name).With("cdate", "2026-01-01")
            .With("mdate", mdate).With("mode", "userfile").With("pweight", weight);

    static void Write(string table, string folder, params UserEntry[] entries)
    {
        Directory.CreateDirectory(folder);
        UserDb.WriteFile(table, entries, Path.Combine(folder, table + ".xml"));
    }

    static void Text(string path, string text, DateTime? when = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        if (when is { } w) File.SetLastWriteTimeUtc(path, w);
    }

    [Fact]
    public void Find_TakesTheAppFolder_ItsUserData_OrAUserFolder_NotAnyFolder()
    {
        Write("gun", StickData, DbEntry.Blank("gun").With("name", "Rem 700"));
        Directory.CreateDirectory(Path.Combine(Stick, "Loads"));
        Assert.Equal(new BringBackSource(StickData, Path.Combine(Stick, "Loads")), BringBack.Find(Stick));
        Assert.Equal(new BringBackSource(StickData, Path.Combine(Stick, "Loads")), BringBack.Find(StickData));
        Write("gun", Here, DbEntry.Blank("gun").With("name", "Rem 700"));
        Assert.Equal(new BringBackSource(Here, null), BringBack.Find(Here));
        Assert.Null(BringBack.Find(_tmp));
    }

    [Fact]
    public void Plan_NewChangedAndSame_ByKey_WhoChangedItLaterSaysTheTick()
    {
        Write("projectile", Here, Bullet("Same"), Bullet("Range", weight: "150"), Bullet("Pc", "2026-11-20", "168"), Bullet("OnlyHere"));
        Write("projectile", StickData, Bullet("Same"), Bullet("Range", "2026-11-25", "155"), Bullet("Pc", "2026-11-10", "175"),
            Bullet("New"));
        var items = BringBack.Plan(new(StickData, null), new UserDb(Here), null, null);
        Assert.Equal(["Sierra Range", "Sierra Pc", "Sierra New"], items.Select(i => i.Name));
        Assert.Equal([BringBackChange.Newer, BringBackChange.Older, BringBackChange.New], items.Select(i => i.Change));
        Assert.Equal([true, false, true], items.Select(i => i.Suggested));
        Assert.All(items, i => Assert.Equal("projectile", i.Table));
    }

    [Fact]
    public void Apply_ReplacesByKey_AddsNew_DeletesNothing_KeepsTheStickDates_AndABak()
    {
        Write("projectile", Here, Bullet("Range"), Bullet("OnlyHere"));
        Write("projectile", StickData, Bullet("Range", "2026-11-25", "155"), Bullet("New"));
        var user = new UserDb(Here);
        var changed = new List<string>();
        user.Changed += changed.Add;
        var result = BringBack.Apply(BringBack.Plan(new(StickData, null), user, null, null), user, null);
        Assert.Equal(new BringBackResult(2, 0, []), result with { Failed = [] });
        Assert.Empty(result.Failed);
        var after = user.Entries("projectile");
        Assert.Equal(["Range", "OnlyHere", "New"], after.Select(e => e.Get("pname")));
        Assert.Equal("155", after[0].Get("pweight"));
        Assert.Equal("2026-11-25", after[0].Get("mdate"));
        Assert.Equal(["projectile"], changed);   // one write
        Assert.True(File.Exists(user.PathOf("projectile") + ".bak"));
        Assert.Empty(BringBack.Plan(new(StickData, null), user, null, null));   // nothing left to bring back
    }

    [Fact]
    public void Files_NewAndNewer_SkipSessionRecoveredDatabaseAndBackups_LoadsToo()
    {
        var old = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
        var later = old.AddDays(1);
        Text(Path.Combine(StickData, "reports", "Mine.grtreport"), "range", later);
        Text(Path.Combine(Here, "reports", "Mine.grtreport"), "pc", old);
        Text(Path.Combine(StickData, "Dark.grttheme"), "theme");
        Text(Path.Combine(StickData, "datasheet", "a.pdf"), "same", old);
        Text(Path.Combine(Here, "datasheet", "a.pdf"), "same", old);
        Text(Path.Combine(StickData, "session.json"), "{}");
        Text(Path.Combine(StickData, "Recovered", "x.grtload"), "x");
        Text(Path.Combine(StickData, ReloadingDb.PlainFolderName, "caliber.xml"), "x");
        Text(Path.Combine(StickData, "gun.xml.bak"), "x");
        Text(Path.Combine(Stick, "Loads", "6.5 CM.grtload"), "load");
        Text(Path.Combine(HereLoads, "Old.grtload"), "keep");
        var items = BringBack.Plan(new(StickData, Path.Combine(Stick, "Loads")), new UserDb(Here), HereLoads, null);
        Assert.Equal([("Dark.grttheme", BringBackKind.File, BringBackChange.New),
                (Path.Combine("reports", "Mine.grtreport"), BringBackKind.File, BringBackChange.Newer),
                ("6.5 CM.grtload", BringBackKind.Load, BringBackChange.New)],
            items.Select(i => (i.Name, i.Kind, i.Change)));

        var result = BringBack.Apply(items, new UserDb(Here), null);
        Assert.Equal(3, result.Files);
        Assert.Equal("range", File.ReadAllText(Path.Combine(Here, "reports", "Mine.grtreport")));
        Assert.Equal("pc", File.ReadAllText(Path.Combine(Here, "reports", "Mine.grtreport.bak")));
        Assert.Equal("load", File.ReadAllText(Path.Combine(HereLoads, "6.5 CM.grtload")));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(HereLoads, "Old.grtload")));
        Assert.False(File.Exists(Path.Combine(Here, "session.json")));
        Assert.Empty(BringBack.Plan(new(StickData, Path.Combine(Stick, "Loads")), new UserDb(Here), HereLoads, null));
    }

    [Fact]
    public void Bnp1Powders_MergedByLine_NewerDateWins_StickNeverWritten()
    {
        var day = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc);
        var stickFile = Path.Combine(StickData, "bnp1-powders.json");
        Directory.CreateDirectory(StickData);
        var stick = Bnp1PowderStore.Load(stickFile);
        stick.Set(new PowderName("Hodgdon", "H4350"), new Bnp1Entry(Bnp1Base.Single, 3e-9, "fitted", null, day.AddDays(2)));
        stick.Set(new PowderName("Vihtavuori", "N150"), new Bnp1Entry(Bnp1Base.Single, 4e-9, "fitted", null, day));
        stick.SetLine(new PowderName("Hodgdon", "H4350"), new Bnp1Entry(Bnp1Base.Single, 5e-9, "fitted", null, day.AddDays(2)) { Name = "Krieger-1" });
        var before = File.ReadAllBytes(stickFile);
        var here = Bnp1PowderStore.Load(Path.Combine(Here, "bnp1-powders.json"));
        // the same line (its id), older, and one of this computer's own
        here.SetLine(new PowderName("Hodgdon", "H4350"), stick.Lines(new PowderName("Hodgdon", "H4350"))[0] with { Ba = 2e-9, Date = day });
        here.SetLine(new PowderName("Hodgdon", "H4350"), new Bnp1Entry(Bnp1Base.Single, 6e-9, "user", null, day.AddDays(3)) { Name = "Mine" });
        var items = BringBack.Plan(new(StickData, null), new UserDb(Here), null, here);
        Assert.Equal([("hodgdon h4350", BringBackChange.Newer), ("hodgdon h4350 · Krieger-1", BringBackChange.New), ("vihtavuori n150", BringBackChange.New)],
            items.Select(i => (i.Name, i.Change)));
        Assert.Equal(3, BringBack.Apply(items, new UserDb(Here), here).Entries);
        Assert.Equal([3e-9, 6e-9, 5e-9], here.Lines(new PowderName("Hodgdon", "H4350")).Select(e => e.Ba));
        Assert.Equal(4e-9, Assert.Single(Bnp1PowderStore.Load(Path.Combine(Here, "bnp1-powders.json")).Lines(new PowderName("Vihtavuori", "N150"))).Ba);
        Assert.Equal(before, File.ReadAllBytes(stickFile));
        Assert.False(File.Exists(stickFile + ".bad"));
    }

    /// <summary>A rename is a change like a new Ba: the later one wins, and the line's own day stays.</summary>
    [Fact]
    public void Bnp1Powders_ARenamedLine_IsNewer_TheCopiesAreNoFilesToBringBack()
    {
        var day = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc);
        var p = new PowderName("Hodgdon", "H4350");
        Directory.CreateDirectory(StickData);
        var stick = Bnp1PowderStore.Load(Path.Combine(StickData, "bnp1-powders.json"));
        var line = stick.SetLine(p, new Bnp1Entry(Bnp1Base.Single, 3e-9, "fitted", null, day) { Name = "Old name" });
        var here = Bnp1PowderStore.Load(Path.Combine(Here, "bnp1-powders.json"));
        here.SetLine(p, line);
        Assert.Empty(BringBack.Plan(new(StickData, null), new UserDb(Here), null, here));
        stick.SetLine(p, line with { Name = "New name", NameDate = day.AddDays(1) });
        File.WriteAllText(Path.Combine(StickData, Bnp1PowderStore.BeforeLinesName), "{}");
        var item = Assert.Single(BringBack.Plan(new(StickData, null), new UserDb(Here), null, here));
        Assert.Equal(BringBackChange.Newer, item.Change);
        BringBack.Apply([item], new UserDb(Here), here);
        Assert.Equal(("New name", day), (here.Lines(p)[0].Name, here.Lines(p)[0].Date));
        Assert.Empty(BringBack.Plan(new(StickData, null), new UserDb(Here), null, here));
    }

    [Fact]
    public void Reads_AGmpFolder_UserDataAndLoads_NotTheProgramDatabaseRecoveredOrBackups()
    {
        string[] paths =
        [
            "GRTMultiPlatform/GRTMultiPlatform.dll", "GRTMultiPlatform/UserData/gun.xml", "GRTMultiPlatform/UserData/session.json",
            "GRTMultiPlatform/UserData/bnp1-powders.json", "GRTMultiPlatform/UserData/reports/Mine.grtreport",
            "GRTMultiPlatform/UserData/Database/caliber.xml", "GRTMultiPlatform/UserData/Recovered/x.grtload",
            "GRTMultiPlatform/UserData/portable-declined.txt", "GRTMultiPlatform/UserData/gun.xml.bak",
            "GRTMultiPlatform/UserData/a.tmp-1/b.txt", "GRTMultiPlatform/Loads/6.5 CM.grtload", "GRTMultiPlatform/Loads/6.5 CM.grtload.tmp",
            "GRTMultiPlatform/Database/GordonsReloadingTool.db", "GRTMultiPlatform/loads.txt",
        ];
        Assert.Equal([1, 2, 3, 4, 10], BringBack.Reads(paths));
        Assert.Equal([1, 2], BringBack.Reads([@"Stick\a.dll", @"Stick\USERDATA\gun.xml", @"Stick\loads\x.grtload"]));
    }

    [Fact]
    public void Reads_AUserFolder_AllButDatabaseRecoveredAndBackups_AnyOtherFolderNothing()
    {
        string[] user = ["UserData/caliber.xml", "UserData/datasheet/a.pdf", "UserData/Database/gun.xml", "UserData/Recovered/x.grtload",
            "UserData/caliber.xml.bad"];
        Assert.Equal([0, 1], BringBack.Reads(user));
        Assert.Equal([0, 1], BringBack.Reads(["user/session.json", "user/Dark.grttheme"]));
        Assert.Empty(BringBack.Reads(["Pictures/a.jpg", "Pictures/sub/session.json", "Pictures/UserData"]));
        Assert.Empty(BringBack.Reads([]));
    }

    /// <summary>The files Reads keeps are enough: Find and Plan on a copy of only those give what they give on the whole folder.</summary>
    [Fact]
    public void Reads_ACopyOfWhatItKeeps_FindsAndPlansTheSame()
    {
        Write("gun", StickData, DbEntry.Blank("gun").With("name", "Rem 700"));
        Text(Path.Combine(StickData, "reports", "Mine.grtreport"), "range");
        Text(Path.Combine(StickData, "session.json"), "{}");
        Text(Path.Combine(StickData, "Recovered", "x.grtload"), "x");
        Text(Path.Combine(StickData, ReloadingDb.PlainFolderName, "caliber.xml"), "x");
        Text(Path.Combine(StickData, "gun.xml.bak"), "x");
        Text(Path.Combine(Stick, "Loads", "6.5 CM.grtload"), "load");
        Text(Path.Combine(Stick, "GRTMultiPlatform.dll"), "program");
        var parent = Path.GetDirectoryName(Stick)!;
        var files = Directory.EnumerateFiles(Stick, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
        var copy = Path.Combine(_tmp, "upload");
        foreach (var i in BringBack.Reads(files.Select(f => Path.GetRelativePath(parent, f).Replace('\\', '/')).ToList()))
        {
            var to = Path.Combine(copy, Path.GetRelativePath(parent, files[i]));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(files[i], to);
        }
        var uploaded = Path.Combine(copy, Path.GetFileName(Stick));
        Assert.False(File.Exists(Path.Combine(uploaded, "GRTMultiPlatform.dll")));
        Assert.False(Directory.Exists(Path.Combine(uploaded, UserDb.PortableFolderName, "Recovered")));
        static IEnumerable<(string, BringBackKind, BringBackChange)> Rows(BringBackSource from, string here) =>
            BringBack.Plan(from, new UserDb(here), null, null).Select(i => (i.Name, i.Kind, i.Change));
        Directory.CreateDirectory(Here);
        Assert.Equal(Rows(BringBack.Find(Stick)!, Here), Rows(BringBack.Find(uploaded)!, Here));
        Assert.NotEmpty(Rows(BringBack.Find(uploaded)!, Here));
    }

    [Fact]
    public void SameFolder_IsCaughtSoAFolderIsNeverMergedIntoItself()
    {
        Assert.True(BringBack.SameFolder(Here, Here + Path.DirectorySeparatorChar));
        Assert.False(BringBack.SameFolder(Here, StickData));
    }
}
