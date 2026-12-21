// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.App.Services;

/// <summary>Fire and forget with a trace: a task nobody awaits still has its fault written
/// to the trace, instead of being dropped as an unobserved exception.</summary>
public static class TaskForget
{
    /// <summary>Lets <paramref name="task"/> run on; a fault (not a cancel) is traced and marked observed.</summary>
    public static void Forget(this Task task)
    {
        if (task.IsCompleted) { Trace(task); return; }
        task.ContinueWith(Trace, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    static void Trace(Task t)
    {
        if (t.Exception is { } e) System.Diagnostics.Trace.TraceError($"GMP background task failed: {e.GetBaseException()}");
    }
}
