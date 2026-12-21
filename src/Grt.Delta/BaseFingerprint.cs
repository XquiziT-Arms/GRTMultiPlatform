// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Grt.Delta;

/// <summary>SHA-256 over the synced tables (<see cref="TableSpec.All"/>) of a DB: every row in key order, columns by
/// name, each value with its SQLite storage class. The first published package carries the fingerprint of the DB it
/// was computed from (<see cref="Manifest.BaseSha256"/>), so it is applied only to that same DB.</summary>
public static class BaseFingerprint
{
    public static string Compute(SqliteConnection c)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var spec in TableSpec.All)
        {
            Text(h, 'T', spec.Name);
            var cols = Columns(c, spec.Name);
            if (cols.Count == 0) { Tag(h, 'A'); continue; }   // table absent
            foreach (var col in cols) Text(h, 'C', col);
            using var cmd = c.CreateCommand();
            cmd.CommandText = $"SELECT {string.Join(",", cols.Select(Quote))} FROM {Quote(spec.Name)} ORDER BY {Quote(spec.KeyColumn)};";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                Tag(h, 'R');
                for (int i = 0; i < cols.Count; i++) Value(h, r.IsDBNull(i) ? null : r.GetValue(i));
            }
            Tag(h, 'E');
        }
        return Convert.ToHexString(h.GetHashAndReset());
    }

    /// <summary>Opens <paramref name="dbPath"/> read-only and fingerprints it.</summary>
    public static string Compute(string dbPath)
    {
        using var c = new SqliteConnection($"Data Source={dbPath};Mode=ReadOnly;Pooling=False");
        c.Open();
        return Compute(c);
    }

    static List<string> Columns(SqliteConnection c, string table)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT name FROM pragma_table_info($t);";
        cmd.Parameters.AddWithValue("$t", table);
        using var r = cmd.ExecuteReader();
        var cols = new List<string>();
        while (r.Read()) cols.Add(r.GetString(0));
        cols.Sort(StringComparer.Ordinal);
        return cols;
    }

    static string Quote(string ident) => "\"" + ident.Replace("\"", "\"\"") + "\"";

    static void Tag(IncrementalHash h, char tag) => h.AppendData([(byte)tag]);

    static void Bytes(IncrementalHash h, char tag, ReadOnlySpan<byte> bytes)
    {
        Span<byte> len = stackalloc byte[9];
        len[0] = (byte)tag;
        BinaryPrimitives.WriteInt64BigEndian(len[1..], bytes.Length);
        h.AppendData(len);
        h.AppendData(bytes);
    }

    static void Text(IncrementalHash h, char tag, string s) => Bytes(h, tag, Encoding.UTF8.GetBytes(s));

    static void Value(IncrementalHash h, object? v)
    {
        Span<byte> n = stackalloc byte[8];
        switch (v)
        {
            case null: Tag(h, 'N'); break;
            case long l: BinaryPrimitives.WriteInt64BigEndian(n, l); Bytes(h, 'I', n); break;
            case double d: BinaryPrimitives.WriteInt64BigEndian(n, BitConverter.DoubleToInt64Bits(d)); Bytes(h, 'F', n); break;
            case string s: Text(h, 'S', s); break;
            case byte[] b: Bytes(h, 'B', b); break;
            default: throw new InvalidDataException($"Unexpected SQLite value type {v.GetType().Name}.");
        }
    }
}
