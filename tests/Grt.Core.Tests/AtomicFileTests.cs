// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using Xunit;

namespace Grt.Core.Tests;

public sealed class AtomicFileTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-atomic-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Write_FailingMidWrite_KeepsTheOldFileAndLeavesNoTemp()
    {
        var path = Path.Combine(_dir, "data.txt");
        File.WriteAllText(path, "old");
        Assert.Throws<IOException>(() => AtomicFile.Write(path, s =>
        {
            s.Write("half"u8);
            throw new IOException("disk full");
        }));
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFileSystemEntries(_dir));
    }

    [Fact]
    public void WriteAllText_ReplacesTheFile_NoBomNoTemp()
    {
        var path = Path.Combine(_dir, "data.txt");
        File.WriteAllText(path, "a much longer old content");
        AtomicFile.WriteAllText(path, "nü", new UTF8Encoding(false));
        Assert.Equal("nü"u8.ToArray(), File.ReadAllBytes(path));
        Assert.Equal([path], Directory.GetFileSystemEntries(_dir));
    }

    /// <summary>A symlink (a load kept in a synced folder) stays a symlink: the file it points to gets the content.</summary>
    [Fact]
    public void Write_ThroughASymlink_WritesTheTarget_AndKeepsTheLink()
    {
        if (OperatingSystem.IsWindows()) return;   // needs a privilege there
        var target = Path.Combine(_dir, "real.txt");
        var link = Path.Combine(_dir, "link.txt");
        File.WriteAllText(target, "old");
        File.CreateSymbolicLink(link, target);
        AtomicFile.WriteAllText(link, "new", new UTF8Encoding(false));
        Assert.Equal("new", File.ReadAllText(target));
        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Equal(2, Directory.GetFileSystemEntries(_dir).Length);
    }

    /// <summary>The file keeps its permissions (a user's 0600 load stays private).</summary>
    [Fact]
    public void Write_KeepsTheFileMode()
    {
        if (OperatingSystem.IsWindows()) return;
        var path = Path.Combine(_dir, "private.txt");
        File.WriteAllText(path, "old");
        var mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        File.SetUnixFileMode(path, mode);
        AtomicFile.WriteAllText(path, "new", new UTF8Encoding(false));
        Assert.Equal(mode, File.GetUnixFileMode(path));
        Assert.Equal("new", File.ReadAllText(path));
    }

    [Fact]
    public void WriteAllBytes_NewFile()
    {
        var path = Path.Combine(_dir, "new.bin");
        AtomicFile.WriteAllBytes(path, [1, 2, 3]);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(path));
        Assert.Equal([path], Directory.GetFileSystemEntries(_dir));
    }
}

/// <summary>Checks that a save replaces the file instead of rewriting it in place: a reader that had the old file open
/// still sees the old bytes (Unix), so a save that fails half way can never have damaged them. No temp file is left.</summary>
public static class Atomic
{
    public static void AssertReplaced(string path, Action save)
    {
        var old = File.ReadAllBytes(path);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var before = Directory.GetFileSystemEntries(dir).Order().ToArray();
        if (OperatingSystem.IsWindows()) save();
        else
        {
            using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            save();
            var seen = new byte[old.Length + 1];
            var n = held.Read(seen, 0, seen.Length);
            Assert.Equal(old, seen[..n]);
        }
        Assert.NotEqual(old, File.ReadAllBytes(path));
        Assert.Equal(before, Directory.GetFileSystemEntries(dir).Order().ToArray());
    }
}
