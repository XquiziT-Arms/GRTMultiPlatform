// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public sealed class RecentFilesTests
{
    static readonly string Dir = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "recent"));
    static string P(string name) => Path.Combine(Dir, name);

    [Fact]
    public void Add_PutsNewestFirst_AndMovesAKnownOneUp()
    {
        var l = RecentFiles.Add(RecentFiles.Add(RecentFiles.Add([], P("a")), P("b")), P("a"));
        Assert.Equal([P("a"), P("b")], l);
    }

    [Fact]
    public void Add_KeepsTen()
    {
        IReadOnlyList<string> l = [];
        for (var i = 0; i < 12; i++) l = RecentFiles.Add(l, P($"{i}"));
        Assert.Equal(RecentFiles.Max, l.Count);
        Assert.Equal(P("11"), l[0]);
        Assert.DoesNotContain(P("1"), l);
    }

    [Fact]
    public void Add_StoresTheFullPath()
    {
        var l = RecentFiles.Add([], Path.Combine(Dir, "x", "..", "a"));
        Assert.Equal([P("a")], l);
    }

    [Fact]
    public void Dedupe_FollowsThePlatformsCase()
    {
        var l = RecentFiles.Add(RecentFiles.Add([], P("a")), P("A"));
        Assert.Equal(OperatingSystem.IsLinux() ? 2 : 1, l.Count);
    }

    [Fact]
    public void Remove_DropsThePath()
    {
        var l = RecentFiles.Remove([P("a"), P("b")], P("a"));
        Assert.Equal([P("b")], l);
    }
}
