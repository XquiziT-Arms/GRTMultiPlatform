// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Threading;
using Xunit;

/// <summary>Waits for work off the UI thread from a headless UI test without blocking the UI thread or awaiting on
/// it: the UI thread keeps running jobs until the work is done. Awaiting in an async headless test hung full App test
/// runs now and then, with the UI thread idle and nothing left to wake it.</summary>
public static class Worker
{
    /// <summary>Runs <paramref name="action"/> on its own thread, so a busy thread pool cannot hold it up.</summary>
    public static void Run(Action action)
    {
        var worker = new Thread(() => action());
        worker.Start();
        var until = DateTime.UtcNow.AddSeconds(30);
        while (!worker.Join(10))
        {
            Dispatcher.UIThread.RunJobs();
            Assert.True(DateTime.UtcNow < until, "the worker did not finish");
        }
    }

    /// <summary>Waits for <paramref name="task"/>, then throws what it threw.</summary>
    public static void Wait(Task task)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            Assert.True(DateTime.UtcNow < until, "the task did not finish");
            Thread.Sleep(10);
        }
        task.GetAwaiter().GetResult();
    }
}
