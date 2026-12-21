// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Security.Cryptography;
using Grt.Delta;

public class PayloadSerializerTests
{
    [Fact]
    public void PayloadRoundTripsPreservingSqliteTypes()
    {
        var set = new DeltaSet();
        var td = new TableDelta { Table = "projectile" };
        byte[] blob = { 1, 2, 3, 250, 0, 99 };
        td.Upserts.Add(new Dictionary<string, object?>
        {
            ["id"] = 4L,                 // INTEGER
            ["pname"] = "D",             // TEXT
            ["gmass"] = 13.0,            // REAL with whole value (regression guard for double->long)
            ["g1bc"] = 0.475,            // REAL
            ["thumb"] = blob,            // BLOB
            ["descr"] = (string?)null,   // NULL
        });
        td.SoftDeletes.Add(3L);
        set.Tables.Add(td);

        byte[] payload = PayloadSerializer.Serialize(set);
        DeltaSet back = PayloadSerializer.Deserialize(payload);
        var row = back.Tables[0].Upserts[0];

        Assert.Equal("projectile", back.Tables[0].Table);
        Assert.IsType<long>(row["id"]);
        Assert.Equal(4L, row["id"]);
        Assert.Equal("D", row["pname"]);
        Assert.IsType<double>(row["gmass"]);            // must NOT be long
        Assert.Equal(13.0, (double)row["gmass"]!);
        Assert.Equal(0.475, (double)row["g1bc"]!);
        Assert.Equal(blob, Assert.IsType<byte[]>(row["thumb"]));
        Assert.Null(row["descr"]);
        Assert.Contains(3L, back.Tables[0].SoftDeletes);
    }

    [Fact]
    public void SerializeIsDeterministicAndHashStable()
    {
        var set = new DeltaSet();
        var td = new TableDelta { Table = "propellant" };
        td.Upserts.Add(new Dictionary<string, object?> { ["id"] = 1L, ["pname"] = "X", ["Qex"] = 4000.0 });
        set.Tables.Add(td);

        byte[] a = PayloadSerializer.Serialize(set);
        byte[] b = PayloadSerializer.Serialize(set);
        Assert.Equal(a, b); // deterministic bytes => stable hash

        string hash = Convert.ToHexString(SHA256.HashData(a));
        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(b)));
    }

    /// <summary>A payload that inflates past the cap (a gzip bomb in a package whose signature was somehow obtained)
    /// is refused while inflating, not after it has filled memory.</summary>
    [Fact]
    public void OversizedPayloadIsRejectedWhileInflating()
    {
        var set = new DeltaSet();
        var td = new TableDelta { Table = "projectile" };
        td.Upserts.Add(new Dictionary<string, object?> { ["id"] = 1L, ["pname"] = new string('x', 200_000) });
        set.Tables.Add(td);
        byte[] small = PayloadSerializer.Serialize(set);   // gzip packs 200 KB of 'x' into a few hundred bytes
        Assert.True(small.Length < 2000);

        var ex = Assert.Throws<InvalidDataException>(() => PayloadSerializer.Deserialize(small, maxInflatedBytes: 50_000));
        Assert.Contains("larger than", ex.Message);
        Assert.Equal(200_000, ((string)PayloadSerializer.Deserialize(small).Tables[0].Upserts[0]["pname"]!).Length);
    }

    [Fact]
    public void NullPayloadIsRejectedWithAClearError()
    {
        using var ms = new MemoryStream();
        using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            gz.Write("null"u8);
        var ex = Assert.Throws<InvalidDataException>(() => PayloadSerializer.Deserialize(ms.ToArray()));
        Assert.Contains("no tables", ex.Message);
    }
}
