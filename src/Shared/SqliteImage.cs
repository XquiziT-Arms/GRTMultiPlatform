// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;

namespace Grt.Shared;

/// <summary>Opens a decrypted SQLite image in memory (sqlite3_deserialize) and reads it back
/// (sqlite3_serialize), so the plain DB never touches disk. Linked into Grt.Core.
/// The connection must be an open ":memory:" one with Pooling=False.</summary>
internal static class SqliteImage
{
    const uint SQLITE_DESERIALIZE_FREEONCLOSE = 1;
    const uint SQLITE_DESERIALIZE_RESIZEABLE = 2;
    const uint SQLITE_DESERIALIZE_READONLY = 4;

    [DllImport("e_sqlite3", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_deserialize(IntPtr db, string schema, IntPtr data, long szDb, long szBuf, uint flags);

    [DllImport("e_sqlite3", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr sqlite3_serialize(IntPtr db, string schema, out long size, uint flags);

    [DllImport("e_sqlite3", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr sqlite3_malloc64(ulong size);

    [DllImport("e_sqlite3", CallingConvention = CallingConvention.Cdecl)]
    static extern void sqlite3_free(IntPtr p);

    static IntPtr Handle(SqliteConnection c) => c.Handle!.DangerousGetHandle();

    /// <summary>Read-only over a caller-owned image, which must outlive the connection.</summary>
    public static void OpenReadOnly(SqliteConnection c, IntPtr image, long size)
    {
        int rc = sqlite3_deserialize(Handle(c), "main", image, size, size, SQLITE_DESERIALIZE_READONLY);
        if (rc != 0) throw new InvalidDataException($"sqlite3_deserialize returned {rc}");
    }

    /// <summary>Writable copy of <paramref name="plain"/> in an sqlite3_malloc buffer that SQLite owns,
    /// grows and frees when the connection closes.</summary>
    public static void OpenWritable(SqliteConnection c, byte[] plain)
    {
        IntPtr buf = sqlite3_malloc64((ulong)Math.Max(plain.Length, 1));
        if (buf == IntPtr.Zero) throw new OutOfMemoryException("sqlite3_malloc64 failed");
        Marshal.Copy(plain, 0, buf, plain.Length);
        // With FREEONCLOSE SQLite frees buf itself, also when deserialize fails.
        int rc = sqlite3_deserialize(Handle(c), "main", buf, plain.Length, plain.Length,
            SQLITE_DESERIALIZE_FREEONCLOSE | SQLITE_DESERIALIZE_RESIZEABLE);
        if (rc != 0) throw new InvalidDataException($"sqlite3_deserialize returned {rc}");
    }

    /// <summary>PRAGMA user_version straight from the file header (offset 60, big-endian); 0 when the bytes are not
    /// a SQLite file.</summary>
    public static int UserVersion(ReadOnlySpan<byte> image)
    {
        if (image.Length < 100 || !image[..16].SequenceEqual("SQLite format 3\0"u8)) return 0;
        return System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(image[60..64]);
    }

    /// <summary>The connection's main database as a file image.</summary>
    public static byte[] Serialize(SqliteConnection c)
    {
        IntPtr p = sqlite3_serialize(Handle(c), "main", out long size, 0);
        if (p == IntPtr.Zero) throw new InvalidOperationException("sqlite3_serialize failed");
        try
        {
            var bytes = new byte[checked((int)size)];
            Marshal.Copy(p, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { sqlite3_free(p); }
    }
}
