// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

public class AppArgsTests
{
    [Fact]
    public void Defaults_AreNextToTheExe()
    {
        var a = AppArgs.Parse([], "/opt/grt");
        Assert.Equal(Path.Combine("/opt/grt", "GordonsReloadingTool.db"), a.DbPath);
        Assert.Equal(Path.Combine("/opt/grt", "plugins"), a.PluginsDir);
        Assert.Empty(a.Files);
    }

    [Fact]
    public void Overrides_AndFiles()
    {
        var a = AppArgs.Parse(["--db", "/d/x.db", "a.grtload", "--plugins", "/p", "b.grtload"], "/opt/grt");
        Assert.Equal("/d/x.db", a.DbPath);
        Assert.Equal("/p", a.PluginsDir);
        Assert.Equal(new[] { "a.grtload", "b.grtload" }, a.Files);
    }

    [Fact]
    public void DatabasePath_IsDbFlag_ElseTheUserFoldersPlainFiles_ElseTheDbBesideTheApp()
    {
        var user = Directory.CreateTempSubdirectory("grtapp-args-").FullName;
        try
        {
            var plain = Path.Combine(user, "Database");
            var a = AppArgs.Parse(["--userdb", user], "/opt/grt");
            Assert.False(a.DbGiven);
            Assert.Equal(user, a.UserFolder);
            Assert.Equal(Path.Combine("/opt/grt", "GordonsReloadingTool.db"), a.DatabasePath());

            Directory.CreateDirectory(plain);
            Assert.Equal(a.DbPath, a.DatabasePath());   // no propellant.xml yet
            File.WriteAllText(Path.Combine(plain, "propellant.xml"), "");
            Assert.Equal(plain, a.DatabasePath());

            var given = AppArgs.Parse(["--userdb", user, "--db", "/d/x.db"], "/opt/grt");
            Assert.True(given.DbGiven);
            Assert.Equal("/d/x.db", given.DatabasePath());
            Assert.Equal("/d/folder", AppArgs.Parse(["--db", "/d/folder"], "/opt/grt").DatabasePath());
        }
        finally { Directory.Delete(user, recursive: true); }
    }

    [Fact]
    public void DatabasePath_TheShippedDatabase_ComesAfterTheUsersOwn_AndBeforeTheDbBesideTheApp()
    {
        var dir = Directory.CreateTempSubdirectory("grt-shipped-").FullName;
        try
        {
            var user = Path.Combine(dir, "user");
            var shipped = AppArgs.ShippedDbPath(dir);
            File.WriteAllText(Path.Combine(dir, AppArgs.DbFileName), "x");
            var a = AppArgs.Parse(["--userdb", user], dir);
            Assert.Equal(shipped, a.ShippedDbDir);
            Assert.Equal(a.DbPath, a.DatabasePath());   // no shipped files: GRT's database beside the app

            ReloadingDb.StartEmpty(shipped);
            Assert.Equal(shipped, a.DatabasePath());
            Assert.False(a.NoDatabase());

            ReloadingDb.StartEmpty(ReloadingDb.PlainFolder(user));   // imported or edited: the user's own comes first
            Assert.Equal(ReloadingDb.PlainFolder(user), a.DatabasePath());
            Assert.Equal("/d/x.db", AppArgs.Parse(["--userdb", user, "--db", "/d/x.db"], dir).DatabasePath());
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    /// <summary>An import from an older version no longer beats the shipped database:
    /// it moves aside once, the notice says where, and the shipped database is the one opened.</summary>
    [Fact]
    public void MoveOldImport_MovesItAsideOnce_AndTheShippedDatabaseOpens()
    {
        var dir = Directory.CreateTempSubdirectory("grt-oldimport-").FullName;
        try
        {
            var user = Path.Combine(dir, "user");
            var shipped = AppArgs.ShippedDbPath(dir);
            ReloadingDb.StartEmpty(shipped);
            ReloadingDb.StartEmpty(ReloadingDb.PlainFolder(user));   // imported by an older version: no marker
            var a = AppArgs.Parse(["--userdb", user], dir);

            Assert.Null(AppArgs.Parse(["--userdb", user, "--db", "/d/x.db"], dir).MoveOldImport());   // never with --db
            Assert.Equal(ReloadingDb.PlainFolder(user), a.DatabasePath());

            var moved = a.MoveOldImport();
            Assert.Equal(Path.Combine(user, OldImport.AsideName), moved);
            Assert.Equal(shipped, a.DatabasePath());
            var notice = AppArgs.OldImportNotice(moved!);
            Assert.Contains($"“{OldImport.AsideName}”", notice);   // the name, in the user folder
            Assert.DoesNotContain(dir, notice);
            Assert.Contains("Charlie", notice);
            Assert.DoesNotContain("Import", notice);   // no way back to the import (it is gone)
            Assert.DoesNotContain("GRT ", notice);

            Assert.Null(a.MoveOldImport());   // the next start: nothing to move, no notice
            Assert.Equal(shipped, a.DatabasePath());
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void MoveOldImport_KeepsCharliesEditedDatabase()
    {
        var dir = Directory.CreateTempSubdirectory("grt-oldimport-").FullName;
        try
        {
            var user = Path.Combine(dir, "user");
            var plain = ReloadingDb.PlainFolder(user);
            ReloadingDb.StartEmpty(AppArgs.ShippedDbPath(dir));
            ReloadingDb.StartEmpty(plain);
            var a = AppArgs.Parse(["--userdb", user], dir);
            GordonsSide.MarkEdited(plain, DateTime.Now);
            Assert.Null(a.MoveOldImport());
            Assert.Equal(plain, a.DatabasePath());
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void NoDatabase_IsFalse_WithOnlyTheShippedDatabase()
    {
        var dir = Directory.CreateTempSubdirectory("grt-shipped-").FullName;
        try
        {
            ReloadingDb.StartEmpty(AppArgs.ShippedDbPath(dir));
            Assert.False(AppArgs.Parse(["--userdb", Path.Combine(dir, "user")], dir).NoDatabase());
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void NoDatabase_IsTrue_OnlyWhenNothingIsThere()
    {
        var dir = Directory.CreateTempSubdirectory("grt-nodb-").FullName;
        try
        {
            var user = Path.Combine(dir, "user");
            Assert.True(AppArgs.Parse(["--userdb", user], dir).NoDatabase());
            Assert.False(AppArgs.Parse(["--userdb", user, "--db", Path.Combine(dir, "x.db")], dir).NoDatabase());   // a wrong --db is told, not replaced
            var db = Path.Combine(dir, AppArgs.DbFileName);
            File.WriteAllText(db, "not readable");
            Assert.False(AppArgs.Parse(["--userdb", user], dir).NoDatabase());
            File.Delete(db);
            ReloadingDb.StartEmpty(ReloadingDb.PlainFolder(user));
            Assert.False(AppArgs.Parse(["--userdb", user], dir).NoDatabase());
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void FlagWithoutValue_IsIgnored() =>
        Assert.Equal(Path.Combine("/opt/grt", "GordonsReloadingTool.db"), AppArgs.Parse(["--db"], "/opt/grt").DbPath);

    static readonly string Root = Path.Combine(Path.GetTempPath(), "GRTMultiPlatform");

    [Fact]
    public void Defaults_InsideMacBundle_AreBesideTheApp()
    {
        var exeDir = Path.Combine(Root, "GRTMultiPlatform.app", "Contents", "MacOS") + Path.DirectorySeparatorChar;
        var a = AppArgs.Parse([], exeDir);
        Assert.Equal(Path.Combine(Root, "GordonsReloadingTool.db"), a.DbPath);
        Assert.Equal(Path.Combine(Root, "plugins"), a.PluginsDir);
    }

    [Fact]
    public void DataDir_PlainFolder_IsUnchanged()
    {
        var dir = Path.Combine(Root, "bin");
        Assert.Equal(dir, AppArgs.DataDir(dir));
    }

    [Fact]
    public void DataDir_MacOSFolderOutsideABundle_IsUnchanged()
    {
        var dir = Path.Combine(Root, "Contents", "MacOS");
        Assert.Equal(dir, AppArgs.DataDir(dir));
    }

    [Fact]
    public void TranslocatedBundle_GetsAWarning()
    {
        var exe = "/private/var/folders/xy/T/AppTranslocation/0A1B2C3D/d/GRTMultiPlatform.app/Contents/MacOS/";
        var warning = AppArgs.TranslocationWarning(exe);
        Assert.NotNull(warning);
        Assert.Contains("xattr -dr com.apple.quarantine", warning);
        Assert.Equal(Strings.Format("App_Translocated", "xattr -dr com.apple.quarantine GRTMultiPlatform.app plugins"), warning);
    }

    [Fact]
    public void NormalLocation_GetsNoTranslocationWarning()
    {
        Assert.Null(AppArgs.TranslocationWarning("/Users/me/GRTMultiPlatform/GRTMultiPlatform.app/Contents/MacOS/"));
        Assert.Null(AppArgs.TranslocationWarning(@"C:\Users\me\GRTMultiPlatform\"));
    }

    [Fact]
    public void MissingDb_GetsOneClearWarning_WithTheReason()
    {
        var path = Path.Combine(Path.GetTempPath(), "no-such-grt-" + Guid.NewGuid().ToString("N") + ".db");
        using var db = Grt.Core.ReloadingDb.Open(path);
        Assert.Equal(Strings.Format("App_DbUnavailable", db.Reason!), AppArgs.DbWarning(db));
        Assert.Contains(path, AppArgs.DbWarning(db));
    }

    [Fact]
    public void UserDb_Option()
    {
        Assert.Equal("/u", AppArgs.Parse(["--userdb", "/u", "a.grtload"], "/base").UserDbDir);
        Assert.Null(AppArgs.Parse(["a.grtload"], "/base").UserDbDir);
    }

    [Fact]
    public void Options_KeepTheOptionsWithTheirValues_NotTheFiles() =>
        Assert.Equal(["--db", "/x.db", "--userdb", "/u"],
            AppArgs.Options(["a.grtload", "--db", "/x.db", "b.grtload", "--userdb", "/u", "--plugins"]));

    [Fact]
    public void BundleOf_IsTheAppAroundContentsMacOS()
    {
        var app = Path.Combine(Path.GetTempPath(), "GRTMultiPlatform.app");
        Assert.Equal(app, AppArgs.BundleOf(Path.Combine(app, "Contents", "MacOS")));
        Assert.Null(AppArgs.BundleOf(Path.Combine(Path.GetTempPath(), "GRTMultiPlatform")));
    }

    [Fact]
    public void Relaunch_OfABundle_OpensANewCopyOfIt()
    {
        var app = Path.Combine(Path.GetTempPath(), "GRTMultiPlatform.app");
        var info = Relaunch.StartInfo(Path.Combine(app, "Contents", "MacOS", "GRTMultiPlatform"), null, ["--db", "/x.db"]);
        Assert.Equal("/usr/bin/open", info.FileName);
        Assert.Equal(["-n", app, "--args", "--db", "/x.db"], info.ArgumentList);
        Assert.Equal(["-n", app], Relaunch.StartInfo(Path.Combine(app, "Contents", "MacOS", "GRTMultiPlatform"), null, []).ArgumentList);
    }

    [Fact]
    public void Relaunch_OfAProgram_StartsItWithTheOptions()
    {
        var exe = Path.Combine(Path.GetTempPath(), "GMP", "GRTMultiPlatform.exe");
        var info = Relaunch.StartInfo(exe, "/bin/GRTMultiPlatform.dll", ["--userdb", "/u"]);
        Assert.Equal(exe, info.FileName);
        Assert.Equal(["--userdb", "/u"], info.ArgumentList);
        Assert.False(info.UseShellExecute);
    }

    [Fact]
    public void Relaunch_UnderTheDotnetHost_GivesItTheProgram()
    {
        var host = Path.Combine(Path.GetTempPath(), "dotnet", "dotnet");
        Assert.Equal(["/bin/GRTMultiPlatform.dll"], Relaunch.StartInfo(host, "/bin/GRTMultiPlatform.dll", []).ArgumentList);
    }
}
