// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.DbCodec;
using Microsoft.Data.Sqlite;
using SQLitePCL;
using System.Runtime.InteropServices;

public class DatabaseCodecTests
{
    private static readonly byte[] Key = GrtKey.Derive(GrtKey.DefaultPassphrase);

    // P/Invoke to sqlite3_file_control to set SQLITE_FCNTL_RESERVE_BYTES (opcode 38)
    // so the DB is built with actual 12 reserved bytes per page from the start.
    [DllImport("e_sqlite3", CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_file_control")]
    private static extern int sqlite3_file_control_reserve(IntPtr db, string zDbName, int op, ref int pArg);

    private static byte[] MakeSqliteDb()
    {
        Batteries.Init();
        string path = Path.Combine(Path.GetTempPath(), $"grtcodec_{Guid.NewGuid():N}.db");

        // Open via SQLitePCLRaw so we can call file_control before schema creation
        int rc = raw.sqlite3_open_v2(path, out var db, 6 /* READWRITE|CREATE */, null);
        if (rc != 0) throw new InvalidOperationException($"sqlite3_open_v2 failed: {rc}");

        try
        {
            void Exec(string sql)
            {
                int execRc = raw.sqlite3_exec(db, sql, null, null, out var _);
                if (execRc != 0) throw new InvalidOperationException($"sqlite3_exec failed ({execRc}) for: {sql}");
            }

            Exec("PRAGMA page_size=1024;");
            Exec("PRAGMA journal_mode=DELETE;");

            // Set 12 reserved bytes per page BEFORE schema creation
            int reservedBytes = 12;
            int fcRc = sqlite3_file_control_reserve(db.DangerousGetHandle(), "main", 38, ref reservedBytes);
            if (fcRc != 0) throw new InvalidOperationException($"sqlite3_file_control RESERVE_BYTES failed: {fcRc}");

            Exec("CREATE TABLE t(id INTEGER PRIMARY KEY, v TEXT);");
            Exec("BEGIN;");
            for (int i = 0; i < 500; i++)
                Exec($"INSERT INTO t(v) VALUES('row{i}');");
            Exec("COMMIT;");
        }
        finally
        {
            raw.sqlite3_close(db);
        }

        try
        {
            SqliteConnection.ClearAllPools();
            byte[] bytes = File.ReadAllBytes(path);
            // Verify the header reports 12 reserved bytes (offset 20)
            if (bytes[20] != 12)
                throw new InvalidOperationException($"Expected reserved_bytes=12 at offset 20, got {bytes[20]}");
            return bytes;
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void DecryptPages_InPlaceSliceBySlice_MatchesDecrypt()
    {
        byte[] plain = MakeSqliteDb();
        byte[] enc = DatabaseCodec.Encrypt(Key, plain);
        byte[] sliced = (byte[])enc.Clone();
        using var cipher = new OfbCipher(Key);
        const int slice = 3 * PageCipher.PageSize;   // a slice that does not divide the file: the last one is short
        for (int at = 0; at < sliced.Length; at += slice)
        {
            int n = Math.Min(slice, sliced.Length - at);
            DatabaseCodec.DecryptPages(cipher, sliced.AsSpan(at, n), firstPage: (uint)(at / PageCipher.PageSize + 1));
        }
        Assert.Equal(DatabaseCodec.Decrypt(Key, enc), sliced);
        Assert.Equal(plain.AsSpan(0, PageCipher.BodyLength).ToArray(), sliced.AsSpan(0, PageCipher.BodyLength).ToArray());
        Assert.Throws<ArgumentException>(() => DatabaseCodec.DecryptPages(cipher, new byte[PageCipher.PageSize + 1], 1));
    }

    [Fact]
    public void EncryptDecryptRoundTripPreservesData()
    {
        byte[] plain = MakeSqliteDb();
        byte[] enc = DatabaseCodec.Encrypt(Key, plain);
        byte[] dec = DatabaseCodec.Decrypt(Key, enc);

        // header magic + page-1 metadata survive
        Assert.Equal("SQLite format 3\0"u8.ToArray(), dec.AsSpan(0, 16).ToArray());
        Assert.Equal(plain.AsSpan(16, 8).ToArray(), dec.AsSpan(16, 8).ToArray());

        // round-tripped DB is openable and rows intact
        string path = Path.Combine(Path.GetTempPath(), $"grtcodec_rt_{Guid.NewGuid():N}.db");
        File.WriteAllBytes(path, dec);
        try
        {
            using (var c = new SqliteConnection($"Data Source={path}"))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = "PRAGMA integrity_check;";
                Assert.Equal("ok", (string)cmd.ExecuteScalar()!);
                cmd.CommandText = "SELECT COUNT(*) FROM t;";
                Assert.Equal(500L, (long)cmd.ExecuteScalar()!);
            }
            SqliteConnection.ClearAllPools();
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
