// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>An old import in the user folder's Database folder moves aside once, so the
/// shipped database opens; edited or newly imported folders stay.</summary>
public sealed class OldImportTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grt-oldimport-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    string User => Path.Combine(_tmp, "user");
    string Plain => ReloadingDb.PlainFolder(User);
    string Shipped => Path.Combine(_tmp, "app", ReloadingDb.PlainFolderName);
    string Aside => Path.Combine(User, OldImport.AsideName);

    void Make(bool shipped = true)
    {
        ReloadingDb.StartEmpty(Plain);
        File.WriteAllText(Path.Combine(Plain, "note.txt"), "mine");
        if (shipped) ReloadingDb.StartEmpty(Shipped);
    }

    [Fact]
    public void AnOldImport_IsRenamedBesideIt_WithEverythingInIt()
    {
        Make();
        Assert.Equal(Aside, OldImport.MoveAside(User, Shipped));
        Assert.False(Directory.Exists(Plain));
        Assert.True(ReloadingDb.HasPlainFiles(Aside));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Aside, "note.txt")));
        Assert.True(ReloadingDb.HasPlainFiles(Shipped));
        Assert.Null(OldImport.MoveAside(User, Shipped));   // once: nothing is left to move
    }

    [Fact]
    public void AnEditedFolder_StaysWhereItIs()
    {
        Make();
        File.WriteAllText(Path.Combine(Plain, GordonsSide.EditedMarker), "x");
        Assert.Null(OldImport.MoveAside(User, Shipped));
        Assert.True(ReloadingDb.HasPlainFiles(Plain));
    }

    [Fact]
    public void EditDatabasesCopy_MarkedEdited_StaysWhereItIs()
    {
        Make();
        GordonsSide.MarkEdited(Plain, new DateTime(2026, 12, 15));
        Assert.True(GordonsSide.WasEdited(Plain));
        Assert.Null(OldImport.MoveAside(User, Shipped));
        Assert.True(ReloadingDb.HasPlainFiles(Plain));
    }

    /// <summary>What Import from your DB… wrote (SavePlainFiles, no marker) moves aside.</summary>
    [Fact]
    public void WhatTheImportWrote_IsMovedAside()
    {
        var db = TestSupport.GrtTestDb.Create(_tmp, "INSERT INTO caliber(id,cipname,altname,standard,ciptype,mode) VALUES(3,'.308 Win','','CIP','','');");
        using (var open = ReloadingDb.Open(db)) open.SavePlainFiles(Plain, cancel: TestContext.Current.CancellationToken);
        ReloadingDb.StartEmpty(Shipped);
        Assert.Equal(Path.Combine(User, OldImport.AsideName), OldImport.MoveAside(User, Shipped));
        Assert.False(Directory.Exists(Plain));
    }

    [Fact]
    public void NoShippedDatabase_OrDbGiven_NothingMoves()
    {
        Make(shipped: false);
        Assert.Null(OldImport.MoveAside(User, Shipped));   // no shipped files
        Directory.CreateDirectory(Shipped);
        Assert.Null(OldImport.MoveAside(User, Shipped));   // a folder without propellant.xml
        ReloadingDb.StartEmpty(Shipped);
        Assert.Null(OldImport.MoveAside(User, null));      // --db: no shipped database is used
        Assert.True(ReloadingDb.HasPlainFiles(Plain));
    }

    [Fact]
    public void NoPlainFiles_NothingMoves()
    {
        ReloadingDb.StartEmpty(Shipped);
        Assert.Null(OldImport.MoveAside(User, Shipped));
        Directory.CreateDirectory(Plain);
        Assert.Null(OldImport.MoveAside(User, Shipped));
        Assert.True(Directory.Exists(Plain));
    }

    [Fact]
    public void TheUserFolderBeingTheProgramFolder_NothingMoves()
    {
        ReloadingDb.StartEmpty(Shipped);
        Assert.Null(OldImport.MoveAside(Path.GetDirectoryName(Shipped)!, Shipped));
        Assert.True(ReloadingDb.HasPlainFiles(Shipped));
    }

    [Fact]
    public void ATakenName_GetsANumber()
    {
        Make();
        Directory.CreateDirectory(Aside);
        File.WriteAllText(Path.Combine(User, OldImport.AsideName + " 2"), "a file");
        var expected = Path.Combine(User, OldImport.AsideName + " 3");
        Assert.Equal(expected, OldImport.MoveAside(User, Shipped));
        Assert.True(ReloadingDb.HasPlainFiles(expected));
        Assert.Empty(Directory.GetFileSystemEntries(Aside));   // the folder already there is not touched
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARenameThatFails_LeavesEverythingAsItWas(bool denied)
    {
        Make();
        Assert.Null(OldImport.MoveAside(User, Shipped, (_, _) =>
            throw (denied ? new UnauthorizedAccessException("denied") : new IOException("locked"))));
        Assert.True(ReloadingDb.HasPlainFiles(Plain));
        Assert.False(Directory.Exists(Aside));
    }
}
