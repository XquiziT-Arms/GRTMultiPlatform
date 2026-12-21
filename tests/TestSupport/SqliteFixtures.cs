// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Runtime.InteropServices;
using SQLitePCL;

namespace TestSupport;

/// <summary>Builds small GRT-shaped SQLite databases (1024-byte pages, 12 reserved
/// bytes per page, matching the real GRT DB) for tests.</summary>
public static class SqliteFixtures
{
    // Minimal subset of the real projectile schema sufficient for delta/apply tests.
    public const string ProjectileSchema = @"
CREATE TABLE projectile(
  id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
  pname TEXT NOT NULL, caliber TEXT NOT NULL, gmass FLOAT NOT NULL,
  mdate TEXT NOT NULL, mby TEXT NOT NULL,
  status TEXT NOT NULL, geloescht INTEGER NOT NULL);";

    // SQLITE_FCNTL_RESERVE_BYTES = 38. Build the DB with 12 reserved bytes per page
    // from creation; the naive header byte[20]=12 hack yields a corrupt DB.
    [DllImport("e_sqlite3", CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_file_control")]
    private static extern int sqlite3_file_control_reserve(IntPtr db, string zDbName, int op, ref int pArg);

    /// <summary>Creates a SQLite file at <paramref name="path"/> with the given rows.
    /// rows: (id, pname, caliber, gmass, mdate, geloescht). status='GRT', mby='dev'.</summary>
    public static void CreateProjectileDb(string path,
        IEnumerable<(int id, string pname, string caliber, double gmass, string mdate, int geloescht)> rows)
    {
        Batteries.Init();
        if (File.Exists(path)) File.Delete(path);

        int rc = raw.sqlite3_open_v2(path, out var db, 6 /* READWRITE|CREATE */, null);
        if (rc != 0) throw new InvalidOperationException($"sqlite3_open_v2 failed: {rc}");
        try
        {
            void Exec(string sql)
            {
                int r = raw.sqlite3_exec(db, sql, null, null, out var _);
                if (r != 0) throw new InvalidOperationException($"sqlite3_exec failed ({r}) for: {sql}");
            }

            Exec("PRAGMA page_size=1024;");
            int reserved = 12;
            int fc = sqlite3_file_control_reserve(db.DangerousGetHandle(), "main", 38, ref reserved);
            if (fc != 0) throw new InvalidOperationException($"file_control RESERVE_BYTES failed: {fc}");

            Exec(ProjectileSchema);
            Exec("BEGIN;");
            foreach (var row in rows)
            {
                string p = row.pname.Replace("'", "''");
                string cal = row.caliber.Replace("'", "''");
                string m = row.gmass.ToString("R", CultureInfo.InvariantCulture);
                string d = row.mdate.Replace("'", "''");
                Exec($"INSERT INTO projectile(id,pname,caliber,gmass,mdate,mby,status,geloescht) " +
                     $"VALUES({row.id},'{p}','{cal}',{m},'{d}','dev','GRT',{row.geloescht});");
            }
            Exec("COMMIT;");
        }
        finally
        {
            raw.sqlite3_close(db);
        }

        // Sanity: header must report 12 reserved bytes (offset 20).
        byte[] header = new byte[24];
        using (var fs = File.OpenRead(path))
        {
            if (fs.Read(header, 0, 24) != 24 || header[20] != 12)
                throw new InvalidOperationException($"Expected reserved_bytes=12 at offset 20, got {header[20]}");
        }
    }

    /// <summary>Creates a SQLite file at <paramref name="path"/> (1024-byte pages, 12 reserved bytes, as GRT's DB)
    /// and runs <paramref name="sql"/> in it.</summary>
    public static void CreateDb(string path, string sql)
    {
        Batteries.Init();
        if (File.Exists(path)) File.Delete(path);
        int rc = raw.sqlite3_open_v2(path, out var db, 6 /* READWRITE|CREATE */, null);
        if (rc != 0) throw new InvalidOperationException($"sqlite3_open_v2 failed: {rc}");
        try
        {
            void Exec(string s)
            {
                int r = raw.sqlite3_exec(db, s, null, null, out var err);
                if (r != 0) throw new InvalidOperationException($"sqlite3_exec failed ({r}: {err}) for: {s}");
            }
            Exec("PRAGMA page_size=1024;");
            int reserved = 12;
            int fc = sqlite3_file_control_reserve(db.DangerousGetHandle(), "main", 38, ref reserved);
            if (fc != 0) throw new InvalidOperationException($"file_control RESERVE_BYTES failed: {fc}");
            Exec(sql);
        }
        finally
        {
            raw.sqlite3_close(db);
        }
    }
}
