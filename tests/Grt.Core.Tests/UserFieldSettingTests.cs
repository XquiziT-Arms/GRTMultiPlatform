// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>The session's user names and formulas for the load's two free fields: kept, and an old or damaged
/// session loses only them.</summary>
public sealed class UserFieldSettingTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), "grt-userfields-" + Guid.NewGuid().ToString("N") + ".json");

    public void Dispose() => File.Delete(_file);

    [Fact]
    public void LastOpen_RoundTripsTheSetups_AndAnOldFileHasNone()
    {
        var setups = new Dictionary<string, UserFieldSetting>
        {
            ["roundcount"] = new("Touch CBTO", "Jump", "-", "projectile/cbto"),
            ["tuner"] = new("Clicks"),
        };
        LastOpen.Write(_file, new LastOpen(["/a.grtload"], 0, UserFields: setups));
        var read = LastOpen.Read(_file).UserFields!;
        Assert.Equal(setups["roundcount"], read["roundcount"]);
        Assert.Equal(setups["tuner"], read["tuner"]);

        LastOpen.Write(_file, new LastOpen(["/a.grtload"], 0));
        Assert.Null(LastOpen.Read(_file).UserFields);
    }

    [Fact]
    public void LastOpen_ABadSetup_LosesOnlyThem()
    {
        File.WriteAllText(_file, """{"Paths":["/a.grtload"],"OnTop":0,"UserFields":["not","a","map"]}""");
        var read = LastOpen.Read(_file);
        Assert.Null(read.UserFields);
        Assert.Equal(["/a.grtload"], read.Paths);
    }
}
