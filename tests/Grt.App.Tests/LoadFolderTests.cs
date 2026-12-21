// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A double-click on the path line shows the load in the system's file manager.</summary>
public sealed class LoadFolderTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt loads ").FullName;
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    string Load()
    {
        var path = Path.Combine(_dir, "65 CM 46.5 gr.grtload");
        File.WriteAllText(path, "");
        return path;
    }

    [Fact]
    public void Windows_ExplorerSelectsTheFile()
    {
        var path = Load();
        var p = LoadFolder.ShowCommand("windows", path)!;
        Assert.Equal("explorer.exe", p.FileName);
        Assert.Equal($"/select,\"{path}\"", p.Arguments);
    }

    [Fact]
    public void MacOS_FinderRevealsTheFile()
    {
        var path = Load();
        var p = LoadFolder.ShowCommand("macos", path)!;
        Assert.Equal("open", p.FileName);
        Assert.Equal(["-R", path], p.ArgumentList);
    }

    [Fact]
    public void Linux_OpensTheFolder()
    {
        var p = LoadFolder.ShowCommand("linux", Load())!;
        Assert.Equal("xdg-open", p.FileName);
        Assert.Equal([_dir], p.ArgumentList);
    }

    [Fact]
    public void DeletedFile_OpensItsFolder()
    {
        var gone = Path.Combine(_dir, "gone.grtload");
        Assert.Equal($"\"{_dir}\"", LoadFolder.ShowCommand("windows", gone)!.Arguments);
        Assert.Equal([_dir], LoadFolder.ShowCommand("macos", gone)!.ArgumentList);
    }

    [Fact]
    public void FolderGoneToo_DoesNothing() =>
        Assert.Null(LoadFolder.ShowCommand("windows", Path.Combine(_dir, "no-such-dir", "x.grtload")));

    [Fact]
    public void StartFor_TheLoadsOwnFolder_ElseTheLoadsFolder_ElseTheSystemsChoice()
    {
        var loads = Directory.CreateDirectory(Path.Combine(_dir, "Loads")).FullName;
        Assert.Equal(_dir, LoadFolder.StartFor(Load(), loads));
        Assert.Equal(loads, LoadFolder.StartFor(null, loads));
        Assert.Equal(loads, LoadFolder.StartFor(Path.Combine(_dir, "no-such-dir", "x.grtload"), loads));
        Assert.Null(LoadFolder.StartFor(null, Path.Combine(_dir, "no-such-loads")));
        Assert.Null(LoadFolder.StartFor(null, null));
    }
}
