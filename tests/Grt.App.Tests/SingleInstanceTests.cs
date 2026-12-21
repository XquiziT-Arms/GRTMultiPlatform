// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.Concurrent;
using Xunit;

namespace Grt.App.Tests;

public class SingleInstanceTests
{
    static string UniqueName() => "GMP-test-" + Guid.NewGuid().ToString("N")[..12];

    // a mutex belongs to its thread: a second start is another thread here (another process in the app)
    static T OnOtherThread<T>(Func<T> f)
    {
        T result = default!;
        var t = new Thread(() => result = f());
        t.Start();
        t.Join();
        return result;
    }

    /// <summary>On Linux and macOS an unprefixed name is per Unix session, and a dock launch and a file manager's
    /// double-click can be two sessions: the guard must be seen from any session of the user (Windows: the logon
    /// session, which an unprefixed name already is).</summary>
    [Fact]
    public void TheGuard_IsSeenFromEverySessionOfTheUser()
    {
        var name = UniqueName();
        using var first = new SingleInstance(name);
        Assert.True(first.First);
        Assert.True(OnOtherThread(() =>
        {
            var found = Mutex.TryOpenExisting(OperatingSystem.IsWindows() ? name : "Global\\" + name, out var m);
            m?.Dispose();
            return found;
        }));
    }

    [Fact]
    public void SecondStart_HandsItsFilesToTheFirst()
    {
        var name = UniqueName();
        using var first = new SingleInstance(name);
        Assert.True(first.First);
        var got = new BlockingCollection<IReadOnlyList<string>>();
        first.Listen(got.Add);
        var file = Path.Combine(Path.GetTempPath(), "a b.grtload");
        var (wasFirst, sent) = OnOtherThread(() =>
        {
            using var second = new SingleInstance(name);
            return (second.First, second.TrySend([file, "relative.grtload"]));
        });
        Assert.False(wasFirst);
        Assert.True(sent);
        Assert.True(got.TryTake(out var files, TimeSpan.FromSeconds(10)));
        Assert.Equal([Path.GetFullPath(file), Path.GetFullPath("relative.grtload")], files);
    }

    /// <summary>No files: the first one is only told to come to the front; two starts in a row both get through.</summary>
    [Fact]
    public void SecondStart_WithNoFiles_StillReachesTheFirst_AgainAndAgain()
    {
        var name = UniqueName();
        using var first = new SingleInstance(name);
        var got = new BlockingCollection<IReadOnlyList<string>>();
        first.Listen(got.Add);
        for (var i = 0; i < 2; i++)
        {
            Assert.True(OnOtherThread(() =>
            {
                using var again = new SingleInstance(name);
                return again.TrySend([], timeoutMs: 30000);   // the listener starts on the thread pool, slow in the full suite
            }));
            Assert.True(got.TryTake(out var files, TimeSpan.FromSeconds(10)));
            Assert.Empty(files);
        }
    }

    [Fact]
    public void NobodyListening_TheSendFails_SoTheStartGoesOn()
    {
        using var alone = new SingleInstance(UniqueName());
        Assert.True(alone.First);
        Assert.False(alone.TrySend(["/x.grtload"], timeoutMs: 100));
    }

    /// <summary>The first one quit: the next start is the first again.</summary>
    [Fact]
    public void AfterTheFirstQuits_TheNextStartIsFirst()
    {
        var name = UniqueName();
        new SingleInstance(name).Dispose();
        Assert.True(OnOtherThread(() =>
        {
            using var next = new SingleInstance(name);
            return next.First;
        }));
    }

    [Fact]
    public void Name_IsTheSameForTheSameFolder_AndDiffersForAnother()
    {
        var folder = Path.Combine(Path.GetTempPath(), "GRTMultiPlatform");
        Assert.Equal(SingleInstance.NameFor(folder), SingleInstance.NameFor(folder + Path.DirectorySeparatorChar));
        Assert.NotEqual(SingleInstance.NameFor(folder), SingleInstance.NameFor(folder + "2"));
        Assert.True(SingleInstance.NameFor(folder).Length <= 20);   // a Unix socket path has room for it
    }

    [Fact]
    public void AStartWithOptions_DoesNotTakePart() =>
        Assert.Null(SingleInstance.ForArgs(["--userdb", "/u", "a.grtload"], AppContext.BaseDirectory));
}
