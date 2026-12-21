// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Core;
using Grt.Engine;

namespace Grt.PluginHost.Tests;

/// <summary>A real Workspace with a fast, predictable compute, and waiting helpers.</summary>
public static class Fakes
{
    public static readonly Settings S = new() { HalfNodes = true };

    /// <summary>A compute that returns n points (time = index) and MaxPressure = mc·1000.</summary>
    public static Func<XDocument, Settings, ComputeOutcome> Points(int n) => (x, _) =>
    {
        var r = new Result { MaxPressure = GrtLoad.Parse(x).P.mc * 1000 };
        for (int i = 0; i < n; i++) r.Points.Add(new ResultPoint { time = i });
        return new ComputeOutcome(r, Array.Empty<LadderStep>());
    };

    public static Workspace Workspace(int points = 60) => new(S, TimeSpan.FromMilliseconds(30), Points(points));

    /// <summary>Runs workspace mutations inline (tests have no UI thread).</summary>
    public static readonly Func<Action, Task> Inline = a => { a(); return Task.CompletedTask; };

    public static async Task Within(Task t)
    {
        if (await Task.WhenAny(t, Task.Delay(TimeSpan.FromSeconds(10))) != t) throw new TimeoutException();
        await t;
    }

    public static Task NextComputed(Workspace ws)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(LoadDocument _) { ws.Computed -= Handler; tcs.TrySetResult(); }
        ws.Computed += Handler;
        return tcs.Task;
    }

    public static async Task Eventually(Func<bool> cond)
    {
        var end = DateTime.UtcNow.AddSeconds(10);
        while (!cond())
        {
            if (DateTime.UtcNow > end) throw new TimeoutException();
            await Task.Delay(10);
        }
    }
}
