// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.DbCodec;
using Microsoft.Data.Sqlite;

public class RealDbIntegrationTests
{
    private static string? RealDb()
    {
        // Walk up from the test bin directory to find the repo root holding the encrypted DB.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "GordonsReloadingTool.db");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return null;
    }

    [Fact]
    public void DecryptsRealDbToValidSqlite()
    {
        string? path = RealDb();
        if (path is null || !GrtKey.HasGrtPassphrase) return; // skip without the DB or the passphrase

        byte[] key = GrtKey.Derive(GrtKey.DefaultPassphrase);
        byte[] plain = DatabaseCodec.Decrypt(key, File.ReadAllBytes(path));

        // header magic must be present
        Assert.Equal("SQLite format 3\0"u8.ToArray(), plain.AsSpan(0, 16).ToArray());

        string outPath = Path.Combine(Path.GetTempPath(), $"grt_real_{Guid.NewGuid():N}.db");
        File.WriteAllBytes(outPath, plain);
        try
        {
            using var c = new SqliteConnection($"Data Source={outPath};Mode=ReadOnly;Pooling=False");
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA integrity_check;";
            Assert.Equal("ok", (string)cmd.ExecuteScalar()!);
            cmd.CommandText = "SELECT COUNT(*) FROM projectile;";
            Assert.True((long)cmd.ExecuteScalar()! > 6000);
            cmd.CommandText = "SELECT COUNT(*) FROM propellant;";
            Assert.True((long)cmd.ExecuteScalar()! > 600);
            cmd.CommandText = "SELECT COUNT(*) FROM caliber;";
            Assert.True((long)cmd.ExecuteScalar()! > 600);
        }
        finally
        {
            if (File.Exists(outPath)) File.Delete(outPath);
        }
    }
}
