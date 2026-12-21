// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>Start-up questions for portable mode: fill an empty UserData folder from the
/// installed data, carry an earlier copy's UserData + loads into a new GMP folder, and ask Local or Portable on
/// the very first start.</summary>
public sealed class PortableStartTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtcore-pstart-").FullName;
    readonly string _local;

    public PortableStartTests() => _local = Path.Combine(_tmp, "profile", "GRTMultiPlatform");

    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    /// <summary>A GMP folder from an older zip: the DB beside the app (newer zips have only the app; see below).</summary>
    string App(params string[] parts)
    {
        var dir = Directory.CreateDirectory(Path.Combine([_tmp, .. parts])).FullName;
        File.WriteAllText(Path.Combine(dir, "GordonsReloadingTool.db"), "db");
        return dir;
    }

    static void Write(string file, string text = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    [Fact]
    public void Plan_UserDataWithFiles_AsksNothing()
    {
        var app = App("usb", "GMP");
        Write(Path.Combine(app, "UserData", "session.json"));
        Write(Path.Combine(_local, "session.json"));
        Assert.Equal(PortableAsk.None, PortableStart.Plan(app, _local).Ask);
    }

    [Fact]
    public void Plan_EmptyUserData_OffersTheInstalledData()
    {
        var app = App("usb", "GMP");
        Directory.CreateDirectory(Path.Combine(app, "UserData"));
        Write(Path.Combine(_local, "report", "Basic Range Data.txt"));
        var plan = PortableStart.Plan(app, _local);
        Assert.Equal(PortableAsk.CopyLocal, plan.Ask);
        Assert.Equal(_local, plan.From);
    }

    [Fact]
    public void Plan_EmptyUserData_NothingInstalled_OffersAnEarlierCopy()
    {
        var old = App("usb", "GMP-0.1.124");
        Write(Path.Combine(old, "UserData", "session.json"));
        var app = App("usb", "GMP-0.1.125");
        Directory.CreateDirectory(Path.Combine(app, "UserData"));
        var plan = PortableStart.Plan(app, _local);
        Assert.Equal(PortableAsk.CarryOver, plan.Ask);
        Assert.Equal(old, plan.From);
    }

    [Fact]
    public void Plan_EmptyUserData_NothingAnywhere_AsksNothing()
    {
        var app = App("usb", "GMP");
        Directory.CreateDirectory(Path.Combine(app, "UserData"));
        Assert.Equal(PortableAsk.None, PortableStart.Plan(app, _local).Ask);
    }

    [Fact]
    public void Plan_NoUserData_EarlierCopyBeside_OffersToCarryItOver()
    {
        var old = App("usb", "GMP-old");
        Write(Path.Combine(old, "UserData", "user.xml"));
        var app = App("usb", "GMP-new");
        Write(Path.Combine(_local, "session.json"));
        var plan = PortableStart.Plan(app, _local);
        Assert.Equal(PortableAsk.CarryOver, plan.Ask);
        Assert.Equal(old, plan.From);
    }

    [Fact]
    public void Plan_WindowsExtractAll_FindsTheCopyOneFolderDeeper()
    {
        // Extract All puts each zip in a folder named after it: X\GRTMultiPlatform-0.1.124-…\GRTMultiPlatform
        var old = App("dl", "GRTMultiPlatform-0.1.124", "GRTMultiPlatform");
        Write(Path.Combine(old, "UserData", "session.json"));
        var app = App("dl", "GRTMultiPlatform-0.1.125", "GRTMultiPlatform");
        Assert.Equal(old, PortableStart.Plan(app, _local).From);
    }

    [Fact]
    public void PreviousFolder_PicksTheNewestUserData()
    {
        var older = App("usb", "a");
        Write(Path.Combine(older, "UserData", "session.json"));
        File.SetLastWriteTimeUtc(Path.Combine(older, "UserData", "session.json"), new DateTime(2026, 1, 1));
        var newer = App("usb", "b");
        Write(Path.Combine(newer, "UserData", "session.json"));
        var app = App("usb", "c");
        Assert.Equal(newer, PortableStart.PreviousFolder(app));
    }

    [Fact]
    public void PreviousFolder_IgnoresFoldersThatArentGmp_AndEmptyUserData()
    {
        Write(Path.Combine(_tmp, "usb", "notgmp", "UserData", "session.json"));   // no DB: not a GMP folder
        Directory.CreateDirectory(Path.Combine(App("usb", "empty"), "UserData"));
        var app = App("usb", "GMP");
        Assert.Null(PortableStart.PreviousFolder(app));
    }

    [Theory]
    [InlineData("GRTMultiPlatform.exe")]
    [InlineData("GRTMultiPlatform")]
    [InlineData("GRTMultiPlatform.app/")]
    public void PreviousFolder_FindsAGmpFolderWithoutTheDb_ByTheApp(string app)
    {
        // zips no longer ship GRT's DB, so the app itself marks a GMP folder
        var old = Directory.CreateDirectory(Path.Combine(_tmp, "usb", "GMP-old")).FullName;
        if (app.EndsWith('/')) Directory.CreateDirectory(Path.Combine(old, app));
        else Write(Path.Combine(old, app));
        Write(Path.Combine(old, "UserData", "session.json"));
        Assert.Equal(old, PortableStart.PreviousFolder(App("usb", "GMP-new")));
    }

    [Fact]
    public void PreviousFolder_NeverLooksThroughTheHomeFolder()
    {
        // macOS asks the user before an app reads Documents, Desktop… so the home folder is never searched
        var home = Path.Combine(_tmp, "home");
        Write(Path.Combine(App("home", "Documents", "GMP-old"), "UserData", "session.json"));
        Assert.Null(PortableStart.PreviousFolder(App("home", "Downloads", "GMP"), home));
        Write(Path.Combine(App("home", "GMP-old"), "UserData", "session.json"));
        Assert.Null(PortableStart.PreviousFolder(App("home", "GMP"), home));
        Assert.NotNull(PortableStart.PreviousFolder(App("home", "Documents", "GMP-new"), home));   // its own folder is fine
    }

    [Fact]
    public void Plan_FirstStartEver_AsksLocalOrPortable()
    {
        var app = App("usb", "GMP");
        Assert.Equal(PortableAsk.ChooseMode, PortableStart.Plan(app, _local).Ask);
    }

    [Fact]
    public void Plan_InstalledSessionExists_AsksNothing()
    {
        var app = App("usb", "GMP");
        Write(Path.Combine(_local, "session.json"));
        Assert.Equal(PortableAsk.None, PortableStart.Plan(app, _local).Ask);
    }

    [Fact]
    public void Plan_Declined_AsksNothingAgainForThatFolder()
    {
        var old = App("usb", "GMP-old");
        Write(Path.Combine(old, "UserData", "session.json"));
        var app = App("usb", "GMP-new");
        PortableStart.Decline(app, _local);
        Assert.Equal(PortableAsk.None, PortableStart.Plan(app, _local).Ask);
        Assert.Equal(PortableAsk.CarryOver, PortableStart.Plan(App("usb", "GMP-other"), _local).Ask);
    }

    [Fact]
    public void Plan_AppFolderNotWritable_AsksNothing()
    {
        var app = App("usb", "GMP");
        Assert.Equal(PortableAsk.None, PortableStart.Plan(app, _local, canWrite: _ => false).Ask);
    }

    [Fact]
    public void CanWrite_TempFolder_IsTrue_AndLeavesNothing()
    {
        var app = App("usb", "GMP");
        Assert.True(PortableStart.CanWrite(app));
        Assert.Single(Directory.GetFileSystemEntries(app));
    }

    [Fact]
    public void CopyLocal_CopiesEverything_IntoUserData()
    {
        Write(Path.Combine(_local, "session.json"), "{}");
        Write(Path.Combine(_local, "report", "Basic Range Data.txt"), "page");
        var data = Directory.CreateDirectory(Path.Combine(App("usb", "GMP"), "UserData")).FullName;
        PortableStart.CopyLocal(_local, data);
        Assert.Equal("{}", File.ReadAllText(Path.Combine(data, "session.json")));
        Assert.Equal("page", File.ReadAllText(Path.Combine(data, "report", "Basic Range Data.txt")));
        Assert.True(File.Exists(Path.Combine(_local, "session.json")));   // the installed data is only read
    }

    [Fact]
    public void CarryOver_CopiesUserData_AndAddsLoads_KeepingTheNewOnes()
    {
        var old = App("usb", "GMP-old");
        Write(Path.Combine(old, "UserData", "projectile.xml"), "mine");
        Write(Path.Combine(old, "Loads", "My 308.grtload"), "load");
        Write(Path.Combine(old, "Loads", "Template.grtload"), "old template");
        var app = App("usb", "GMP-new");
        Write(Path.Combine(app, "Loads", "Template.grtload"), "new template");
        PortableStart.CarryOver(old, app);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(app, "UserData", "projectile.xml")));
        Assert.Equal("load", File.ReadAllText(Path.Combine(app, "Loads", "My 308.grtload")));
        Assert.Equal("new template", File.ReadAllText(Path.Combine(app, "Loads", "Template.grtload")));
    }

    [Fact]
    public void CarryOver_BringsGrtsDb_OnlyWhenTheNewFolderHasNone()
    {
        var old = App("usb", "GMP-old");
        Write(Path.Combine(old, "UserData", "gun.xml"));
        var app = Directory.CreateDirectory(Path.Combine(_tmp, "usb", "GMP-new")).FullName;   // a new zip: no DB
        PortableStart.CarryOver(old, app);
        Assert.Equal("db", File.ReadAllText(Path.Combine(app, "GordonsReloadingTool.db")));

        var other = App("usb", "GMP-other");
        File.WriteAllText(Path.Combine(other, "GordonsReloadingTool.db"), "newer db");
        PortableStart.CarryOver(old, other);
        Assert.Equal("newer db", File.ReadAllText(Path.Combine(other, "GordonsReloadingTool.db")));
    }

    [Fact]
    public void CarryOver_PointsTheSessionAtTheNewFolder()
    {
        var old = App("usb", "GMP-old");
        var app = App("usb", "GMP-new");
        var oldLoad = Path.Combine(old, "Loads", "My 308.grtload");
        var json = System.Text.Json.JsonSerializer.Serialize(new { Recent = new[] { oldLoad } });
        Write(Path.Combine(old, "UserData", "session.json"), json);
        PortableStart.CarryOver(old, app);
        var text = File.ReadAllText(Path.Combine(app, "UserData", "session.json"));
        Assert.Contains(System.Text.Json.JsonSerializer.Serialize(Path.Combine(app, "Loads", "My 308.grtload")), text);
        Assert.DoesNotContain("GMP-old", text);
    }

    [Fact]
    public void MakePortable_CreatesTheUserDataFolder()
    {
        var app = App("usb", "GMP");
        PortableStart.MakePortable(app);
        Assert.True(Directory.Exists(Path.Combine(app, "UserData")));
    }

    [Fact]
    public void CopyLocal_FailsPartway_LeavesNoUserData_AndAsksAgain()
    {
        // P1: a copy that fails (a locked file, a full stick) must not leave a half-filled UserData behind
        if (OperatingSystem.IsWindows()) return;
        Write(Path.Combine(_local, "a.xml"), "a");
        var locked = Path.Combine(_local, "z", "locked.xml");
        Write(locked, "z");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        var app = App("usb", "GMP");
        var data = Directory.CreateDirectory(Path.Combine(app, "UserData")).FullName;
        try
        {
            Assert.ThrowsAny<Exception>(() => PortableStart.CopyLocal(_local, data));
            Assert.Empty(Directory.GetFileSystemEntries(data));
            Assert.Single(Directory.GetFileSystemEntries(app, "UserData*"));
            Assert.Equal(PortableAsk.CopyLocal, PortableStart.Plan(app, _local).Ask);
        }
        finally { File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
    }

    [Fact]
    public void CarryOver_FailsPartway_LeavesNoUserData()
    {
        if (OperatingSystem.IsWindows()) return;
        var old = App("usb", "GMP-old");
        Write(Path.Combine(old, "UserData", "session.json"), "{}");
        var locked = Path.Combine(old, "UserData", "zz.xml");
        Write(locked, "z");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        var app = App("usb", "GMP-new");
        try
        {
            Assert.ThrowsAny<Exception>(() => PortableStart.CarryOver(old, app));
            Assert.Empty(Directory.GetDirectories(app));
        }
        finally { File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
    }

    [Fact]
    public void CarryOver_LeavesPathsOutsideUserDataAndLoads_PointingAtTheOldFolder()
    {
        // P2: only UserData and Loads are copied, so only their paths move to the new folder
        var old = App("usb", "GMP-old");
        var app = App("usb", "GMP-new");
        var other = Path.Combine(old, "MyLoads", "a.grtload");
        var load = Path.Combine(old, "Loads", "b.grtload");
        var json = System.Text.Json.JsonSerializer.Serialize(new { Recent = new[] { other, load } });
        Write(Path.Combine(old, "UserData", "session.json"), json);
        PortableStart.CarryOver(old, app);
        var text = File.ReadAllText(Path.Combine(app, "UserData", "session.json"));
        Assert.Contains(System.Text.Json.JsonSerializer.Serialize(other), text);
        Assert.Contains(System.Text.Json.JsonSerializer.Serialize(Path.Combine(app, "Loads", "b.grtload")), text);
    }

    [Fact]
    public void Start_OldGrtNextGenData_IsMovedBeforeAsking()
    {
        // P3: GRTNextGen's folder becomes GRTMultiPlatform's first, so it counts as the installed data
        var oldLocal = Path.Combine(_tmp, "profile", "GRTNextGen");
        Write(Path.Combine(oldLocal, "session.json"), "{}");
        var app = App("usb", "GMP");
        Assert.Equal(PortableAsk.None, PortableStart.Start(app, _local, oldLocal).Ask);
        Assert.Equal("{}", File.ReadAllText(Path.Combine(_local, "session.json")));
        Assert.False(Directory.Exists(oldLocal));
    }

    [Fact]
    public void Start_EmptyUserData_OffersTheMovedGrtNextGenData()
    {
        var oldLocal = Path.Combine(_tmp, "profile", "GRTNextGen");
        Write(Path.Combine(oldLocal, "session.json"), "{}");
        var app = App("usb", "GMP");
        Directory.CreateDirectory(Path.Combine(app, "UserData"));
        var plan = PortableStart.Start(app, _local, oldLocal);
        Assert.Equal(PortableAsk.CopyLocal, plan.Ask);
        Assert.Equal(_local, plan.From);
    }

    [Fact]
    public void Start_PortableWithFiles_LeavesTheOldFolderAlone()
    {
        var oldLocal = Path.Combine(_tmp, "profile", "GRTNextGen");
        Write(Path.Combine(oldLocal, "session.json"), "{}");
        var app = App("usb", "GMP");
        Write(Path.Combine(app, "UserData", "session.json"));
        Assert.Equal(PortableAsk.None, PortableStart.Start(app, _local, oldLocal).Ask);
        Assert.True(Directory.Exists(oldLocal));
    }

    [Fact]
    public void SearchRoot_NeverAFilesystemRoot_OrVolumes()
    {
        // P4: a drive root (or /Volumes on macOS, every mounted disk) is never searched
        if (OperatingSystem.IsWindows()) return;
        Assert.Equal("/opt", PortableStart.SearchRoot("/opt/GMP", "/home/x"));
        Assert.Equal("/opt/x", PortableStart.SearchRoot("/opt/x/y/GMP", "/home/x"));
        Assert.Null(PortableStart.SearchRoot("/GMP", "/home/x"));
        Assert.Equal("/Volumes/STICK", PortableStart.SearchRoot("/Volumes/STICK/GMP", "/Users/x"));
        Assert.Null(PortableStart.SearchRoot("/Volumes/STICK", "/Users/x"));
        Assert.Null(PortableStart.SearchRoot("/Users/x/GMP", "/Users/x"));
    }

    [Fact]
    public void Plan_LocalHoldsOnlyTheDeclinedList_DoesNotOfferToCopyIt()
    {
        // P7: portable-declined.txt alone is not data to copy
        PortableStart.Decline(App("usb", "GMP-other"), _local);
        var app = App("stick", "GMP");
        Directory.CreateDirectory(Path.Combine(app, "UserData"));
        Assert.NotEqual(PortableAsk.CopyLocal, PortableStart.Plan(app, _local).Ask);
    }

    [Fact]
    public void CopyLocal_SkipsRecoveryCopies_AndKeepsTheDatasheets()
    {
        // P8; the datasheet folder holds the sheets imported from GRT's folder, so it comes along
        Write(Path.Combine(_local, "session.json"), "{}");
        Write(Path.Combine(_local, "Recovered", "x.grtload"));
        Write(Path.Combine(_local, "datasheet", "CIP", "a.pdf"), "sheet");
        var data = Directory.CreateDirectory(Path.Combine(App("usb", "GMP"), "UserData")).FullName;
        PortableStart.CopyLocal(_local, data);
        Assert.True(File.Exists(Path.Combine(data, "session.json")));
        Assert.False(Directory.Exists(Path.Combine(data, "Recovered")));
        Assert.Equal("sheet", File.ReadAllText(Path.Combine(data, "datasheet", "CIP", "a.pdf")));
    }

    [Fact]
    public void CarryOver_BringsTheImportedDatasheets()
    {
        var old = App("usb", "GMP-old");
        Write(Path.Combine(old, "UserData", "session.json"), "{}");
        Write(Path.Combine(old, "UserData", "datasheet", "CIP", "x.pdf"), "sheet");
        Write(Path.Combine(old, "UserData", "datasheet", "loose.png"), "picture");
        var app = App("usb", "GMP-new");
        PortableStart.CarryOver(old, app);
        Assert.Equal("sheet", File.ReadAllText(Path.Combine(app, "UserData", "datasheet", "CIP", "x.pdf")));
        Assert.Equal("picture", File.ReadAllText(Path.Combine(app, "UserData", "datasheet", "loose.png")));
        Assert.True(File.Exists(Path.Combine(old, "UserData", "datasheet", "CIP", "x.pdf")));   // the old copy is only read
    }
}
