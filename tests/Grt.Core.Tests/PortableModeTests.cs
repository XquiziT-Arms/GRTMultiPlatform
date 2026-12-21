// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>Portable mode: a "UserData" folder next to the app holds everything GMP writes (user DB, session,
/// recovery copies, themes, languages, report pages, datasheets), so the app runs from a USB stick.</summary>
[CollectionDefinition(nameof(PortableModeTests), DisableParallelization = true)]
public sealed class PortableCollection;

[Collection(nameof(PortableModeTests))]
public sealed class PortableModeTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtcore-portable-").FullName;
    public void Dispose()
    {
        UserDb.UsePortable(null);
        Directory.Delete(_tmp, recursive: true);
    }

    [Fact]
    public void PortableFolderIn_NoUserDataFolder_IsNull() =>
        Assert.Null(UserDb.PortableFolderIn(_tmp));

    [Fact]
    public void PortableFolderIn_UserDataFolder_IsThatFolder()
    {
        var data = Directory.CreateDirectory(Path.Combine(_tmp, "UserData")).FullName;
        Assert.Equal(data, UserDb.PortableFolderIn(_tmp));
    }

    [Fact]
    public void PortableFolderIn_UserDataFile_IsNull()
    {
        File.WriteAllText(Path.Combine(_tmp, "UserData"), "");
        Assert.Null(UserDb.PortableFolderIn(_tmp));
    }

    [Fact]
    public void UsePortable_MovesOwnFolderAndSession_NotGrts()
    {
        var data = Directory.CreateDirectory(Path.Combine(_tmp, "UserData")).FullName;
        Assert.True(UserDb.UsePortable(_tmp));
        Assert.True(UserDb.Portable);
        Assert.Equal(data, UserDb.DefaultFolder());
        Assert.Equal(Path.Combine(data, "session.json"), LastOpen.DefaultFile());
        Assert.Equal("GordonsReloadingTool", Path.GetFileName(UserDb.DefaultFolder("GordonsReloadingTool")));
    }

    [Fact]
    public void UsePortable_NoUserDataFolder_KeepsTheUsualFolder()
    {
        Assert.False(UserDb.UsePortable(_tmp));
        Assert.False(UserDb.Portable);
        Assert.Equal("GRTMultiPlatform", Path.GetFileName(UserDb.DefaultFolder()));
        Assert.Equal("session.json", Path.GetFileName(LastOpen.DefaultFile()));
        Assert.Equal("GRTMultiPlatform", Path.GetFileName(Path.GetDirectoryName(LastOpen.DefaultFile())));
    }

    [Fact]
    public void Portable_NeverMovesTheOldInstalledFolder()
    {
        Directory.CreateDirectory(Path.Combine(_tmp, "UserData"));
        UserDb.UsePortable(_tmp);
        Assert.False(UserDb.MoveOldFolder());
    }
}
