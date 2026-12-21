// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;

namespace Grt.App.Tests;

public static class TestUserDb
{
    /// <summary>A user DB in a folder that is never created: no entries, and nothing written unless a test writes.</summary>
    public static UserDb Unused() => new(Path.Combine(Path.GetTempPath(), "grt-userdb-" + Guid.NewGuid().ToString("N")));
}

/// <summary>A user DB in a fresh temp folder, deleted on Dispose. Today is.</summary>
public sealed class TempUserDb : IDisposable
{
    public readonly string Dir = Directory.CreateTempSubdirectory("grt-userdb-").FullName;
    public TempUserDb() => Db = new UserDb(Dir, () => new DateTime(2026, 10, 9));
    public UserDb Db { get; }
    public void Dispose() => Directory.Delete(Dir, recursive: true);
}
