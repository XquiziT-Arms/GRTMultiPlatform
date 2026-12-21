// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.IO.Compression;
using Grt.Delta;

public class GrtUpdPackageTests
{
    private static readonly Manifest M = new()
    {
        FromVersion = 5, ToVersion = 6, SchemaVersion = 1,
        CreatedUtc = DateTimeOffset.UnixEpoch, PayloadSha256 = "ABCD"
    };

    [Fact]
    public void WriteThenReadReturnsSameContents()
    {
        byte[] payload = "fake-gzip-payload"u8.ToArray();
        byte[] signature = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

        byte[] file = GrtUpdPackage.Write(M, payload, signature);
        GrtUpdPackage pkg = GrtUpdPackage.Read(file);

        Assert.Equal(6, pkg.Manifest.ToVersion);
        Assert.Equal(payload, pkg.Payload);
        Assert.Equal(signature, pkg.Signature);
        // signed bytes = manifest.json ++ payload.gz, deterministic
        Assert.Equal(pkg.SignedBytes, GrtUpdPackage.Read(file).SignedBytes);
    }

    [Theory]
    [InlineData(63)]
    [InlineData(65)]
    public void RejectsSignatureThatIsNot64Bytes(int length)
    {
        byte[] file = GrtUpdPackage.Write(M, "p"u8.ToArray(), new byte[length]);
        Assert.Throws<InvalidDataException>(() => GrtUpdPackage.Read(file));
    }

    [Fact]
    public void RejectsDeflateBombEntryBeforeInflatingItAll()
    {
        // A small file whose deflated manifest.json inflates past the 1 MB cap.
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var s = zip.CreateEntry("manifest.json", CompressionLevel.SmallestSize).Open())
                s.Write(new byte[GrtUpdPackage.MaxManifestBytes + 1]);
            using (var s = zip.CreateEntry("payload.gz").Open()) s.Write("p"u8);
            using (var s = zip.CreateEntry("signature.bin").Open()) s.Write(new byte[64]);
        }
        Assert.True(ms.Length < 64 * 1024);

        var e = Assert.Throws<InvalidDataException>(() => GrtUpdPackage.Read(ms.ToArray()));
        Assert.Contains("manifest.json", e.Message);
    }
}
