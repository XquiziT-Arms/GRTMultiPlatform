// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Headless.XUnit;
using Xunit;

namespace Grt.App.Tests;

public sealed class DispatcherContextTests
{
    // Each headless test gets a new dispatcher, but the test thread can still hold the previous test's
    // synchronization context. Awaits then post to a dispatcher no one runs: Cut never finishes, a background
    // search never reports back, or the whole run hangs.
    [AvaloniaFact]
    public async Task UseThisDispatcher_AwaitsComeBackOnTheTestThread()
    {
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());   // a context left over
        TestAppBuilder.UseThisDispatcher();
        var thread = Environment.CurrentManagedThreadId;
        await Task.Run(() => { });
        Assert.Equal(thread, Environment.CurrentManagedThreadId);
    }
}
