// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;
using Grt.DbCodec;

namespace TestSupport;

/// <summary>A small encrypted GRT-shaped DB: the caliber, projectile, propellant and gun tables with GRT's
/// columns (DbEntry.Columns) plus id and geloescht, all columns untyped, and GRT's image table. Synthetic rows only.</summary>
public static class GrtTestDb
{
    /// <summary>Runs <paramref name="insertSql"/> after creating the tables; returns the encrypted file's path.</summary>
    public static string Create(string dir, params string[] insertSql)
    {
        var schema = string.Concat(DbEntry.Columns.Select(t =>
            $"CREATE TABLE {t.Key}(id INTEGER PRIMARY KEY, {string.Join(", ", t.Value)}, geloescht INTEGER NOT NULL DEFAULT 0);"))
            + "CREATE TABLE image(id INTEGER PRIMARY KEY, uuid, name, descr, scale, scaleunit, data, cdate, cby, type, mode, status, "
            + "geloescht INTEGER NOT NULL DEFAULT 0);";
        return Encrypted(dir, schema + string.Concat(insertSql));
    }

    /// <summary>An encrypted database of whatever <paramref name="sql"/> builds (a trimmed or odd schema); returns its path.</summary>
    public static string Encrypted(string dir, string sql)
    {
        Directory.CreateDirectory(dir);
        var plain = Path.Combine(dir, "plain-test.db");
        SqliteFixtures.CreateDb(plain, sql);
        var path = Path.Combine(dir, "test.db");
        File.WriteAllBytes(path, DatabaseCodec.Encrypt(GrtKey.Derive(GrtKey.DefaultPassphrase), File.ReadAllBytes(plain)));
        File.Delete(plain);
        return path;
    }
}
