// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Engine.Tests;

public sealed class ShotShellTests
{
    static string Load(string prefix) =>
        Directory.GetFiles(Path.Combine(Reference.RepoRoot, "validation", "loads"), prefix + "*.grtload").Single();

    // GRT's editUpdate_Lv sets Lv = 1.0 for shot shells.
    [SampleFact]
    public void LoadRatio_IsOne()
    {
        var r = Solver.Run(Load("100 shotshell"), new Settings { HalfNodes = true });
        Assert.Equal(1.0, r.LoadRatio);
        Assert.False(r.PropellantChargeTooHigh);
    }
}
