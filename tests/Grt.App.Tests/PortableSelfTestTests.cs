// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

[CollectionDefinition(nameof(PortableSelfTestTests), DisableParallelization = true)]
public sealed class PortableSelfTestCollection;

/// <summary>The selftest reads the same user folder as the app: in portable mode, UserData next to the app.</summary>
[Collection(nameof(PortableSelfTestTests))]
public sealed class PortableSelfTestTests : IDisposable
{
    readonly string _app = Directory.CreateTempSubdirectory("grtapp-portable-").FullName;
    public void Dispose()
    {
        UserDb.UsePortable(null);
        Directory.Delete(_app, recursive: true);
    }

    [SampleFact]
    public void Selftest_InPortableMode_ReadsTheUserDataFolder()
    {
        var user = new UserDb(Directory.CreateDirectory(Path.Combine(_app, UserDb.PortableFolderName)).FullName);
        user.Add("projectile", DbEntry.Blank("projectile").With("pname", "One"));
        var output = new StringWriter();
        SelfTest.Run([Samples.First], _app, output);
        Assert.Contains("userdb: caliber 0, projectile 1,", output.ToString());
    }
}
