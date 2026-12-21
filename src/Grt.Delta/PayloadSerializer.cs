// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.IO.Compression;
using System.Text.Json;

namespace Grt.Delta;

public static class PayloadSerializer
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = false };

    // Wire form: list of {Table, Upserts:[{col:cell}], SoftDeletes:[id]}.
    private sealed class WireTable
    {
        public string Table { get; set; } = "";
        public List<Dictionary<string, WireCell>> Upserts { get; set; } = new();
        public List<long> SoftDeletes { get; set; } = new();
    }

    // Type-tagged cell so SQLite storage classes survive the round-trip exactly.
    // T: n=null, i=integer, f=real, s=text, b=blob(base64). V is the invariant string form.
    private sealed class WireCell
    {
        public string T { get; set; } = "n";
        public string? V { get; set; }
    }

    public static byte[] Serialize(DeltaSet set)
    {
        var wire = set.Tables.Select(t => new WireTable
        {
            Table = t.Table,
            Upserts = t.Upserts.Select(ToWireRow).ToList(),
            SoftDeletes = t.SoftDeletes.ToList()
        }).ToList();

        byte[] raw = JsonSerializer.SerializeToUtf8Bytes(wire, Json);
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
            gz.Write(raw);
        return ms.ToArray();
    }

    /// <summary>The most a payload may inflate to. The whole projectile table is a few MB of JSON; a signed package
    /// is trusted, but a gzip bomb must still fail here and not in memory.</summary>
    public const long MaxInflatedBytes = 512L << 20;

    public static DeltaSet Deserialize(byte[] gzipped, long maxInflatedBytes = MaxInflatedBytes)
    {
        using var ms = new MemoryStream(gzipped);
        using var gz = new GZipStream(ms, CompressionMode.Decompress);
        using var bounded = new BoundedReadStream(gz, maxInflatedBytes);
        var wire = JsonSerializer.Deserialize<List<WireTable>>(bounded, Json)
                   ?? throw new InvalidDataException("Update payload has no tables.");

        var set = new DeltaSet();
        foreach (var w in wire)
        {
            var td = new TableDelta { Table = w.Table };
            foreach (var u in w.Upserts) td.Upserts.Add(FromWireRow(u));
            td.SoftDeletes.AddRange(w.SoftDeletes);
            set.Tables.Add(td);
        }
        return set;
    }

    /// <summary>Read-only pass-through that throws once more than <c>max</c> bytes have come out of the inner stream.</summary>
    private sealed class BoundedReadStream(Stream inner, long max) : Stream
    {
        long _read;

        public override int Read(Span<byte> buffer)
        {
            int n = inner.Read(buffer);
            _read += n;
            if (_read > max) throw new InvalidDataException($"Update payload is larger than {max >> 20} MB when inflated.");
            return n;
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _read; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static Dictionary<string, WireCell> ToWireRow(IReadOnlyDictionary<string, object?> row)
    {
        var d = new Dictionary<string, WireCell>(StringComparer.Ordinal);
        foreach (var kv in row) d[kv.Key] = ToCell(kv.Value);
        return d;
    }

    private static Dictionary<string, object?> FromWireRow(Dictionary<string, WireCell> row)
    {
        var d = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var kv in row) d[kv.Key] = FromCell(kv.Value);
        return d;
    }

    private static WireCell ToCell(object? value) => value switch
    {
        null     => new WireCell { T = "n", V = null },
        long l   => new WireCell { T = "i", V = l.ToString(CultureInfo.InvariantCulture) },
        int i    => new WireCell { T = "i", V = ((long)i).ToString(CultureInfo.InvariantCulture) },
        double f => new WireCell { T = "f", V = f.ToString("R", CultureInfo.InvariantCulture) },
        string s => new WireCell { T = "s", V = s },
        byte[] b => new WireCell { T = "b", V = Convert.ToBase64String(b) },
        _ => throw new NotSupportedException($"Unsupported cell value type: {value.GetType()}")
    };

    private static object? FromCell(WireCell c) => c.T switch
    {
        "n" => null,
        "i" => long.Parse(c.V!, CultureInfo.InvariantCulture),
        "f" => double.Parse(c.V!, NumberStyles.Float, CultureInfo.InvariantCulture),
        "s" => c.V,
        "b" => Convert.FromBase64String(c.V!),
        _ => throw new NotSupportedException($"Unknown cell type tag: '{c.T}'.")
    };
}
