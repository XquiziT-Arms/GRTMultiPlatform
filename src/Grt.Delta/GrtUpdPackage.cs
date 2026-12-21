// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Grt.Delta;

public sealed class GrtUpdPackage
{
    public required Manifest Manifest { get; init; }
    public required byte[] ManifestBytes { get; init; }
    public required byte[] Payload { get; init; }
    public required byte[] Signature { get; init; }

    /// <summary>Bytes covered by the Ed25519 signature: manifest.json ‖ payload.gz, built once. The format has
    /// no length prefix and stays so, since every shipped Updater verifies exactly these bytes; the manifest must
    /// parse as JSON and pins the payload's SHA-256, so no other split verifies. A future package format should sign
    /// len(manifest) ‖ manifest ‖ payload.</summary>
    public byte[] SignedBytes => _signedBytes ??= ComputeSignedBytes(ManifestBytes, Payload);
    private byte[]? _signedBytes;

    private static readonly JsonSerializerOptions Json =
        new() { WriteIndented = false, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never };

    public static byte[] ComputeSignedBytes(byte[] manifestBytes, byte[] payload)
    {
        var b = new byte[manifestBytes.Length + payload.Length];
        manifestBytes.CopyTo(b, 0); payload.CopyTo(b, manifestBytes.Length); return b;
    }

    public static byte[] SerializeManifest(Manifest m) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(m, Json));

    public static byte[] Write(byte[] manifestBytes, byte[] payload, byte[] signature)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, "manifest.json", manifestBytes);
            WriteEntry(zip, "payload.gz", payload);
            WriteEntry(zip, "signature.bin", signature);
        }
        return ms.ToArray();
    }

    public static byte[] Write(Manifest manifest, byte[] payload, byte[] signature) =>
        Write(SerializeManifest(manifest), payload, signature);

    public static GrtUpdPackage Read(byte[] file)
    {
        using var ms = new MemoryStream(file);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        // Read runs before the signature check, so every entry is capped (a deflate bomb must not exhaust memory).
        byte[] manifestBytes = ReadEntry(zip, "manifest.json", MaxManifestBytes);
        byte[] payload = ReadEntry(zip, "payload.gz", MaxPayloadBytes);
        byte[] signature = ReadEntry(zip, "signature.bin", SignatureBytes);
        if (signature.Length != SignatureBytes)
            throw new InvalidDataException($"signature.bin must be {SignatureBytes} bytes.");
        var manifest = JsonSerializer.Deserialize<Manifest>(manifestBytes, Json)
                       ?? throw new InvalidDataException("manifest.json is empty/invalid.");
        return new GrtUpdPackage
        {
            Manifest = manifest, ManifestBytes = manifestBytes,
            Payload = payload, Signature = signature
        };
    }

    private static void WriteEntry(ZipArchive zip, string name, byte[] data)
    {
        var e = zip.CreateEntry(name, CompressionLevel.NoCompression); // payload already gzipped
        using var s = e.Open(); s.Write(data);
    }

    public const int SignatureBytes = 64;              // Ed25519
    public const int MaxManifestBytes = 1 << 20;       // 1 MB
    public const int MaxPayloadBytes = 256 << 20;      // 256 MB

    private static byte[] ReadEntry(ZipArchive zip, string name, int maxBytes)
    {
        var e = zip.GetEntry(name) ?? throw new InvalidDataException($"Missing entry '{name}'.");
        // Count the bytes actually inflated; the entry header's declared length can lie.
        using var s = e.Open(); using var ms = new MemoryStream();
        var buf = new byte[81920];
        int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0)
        {
            if (ms.Length + n > maxBytes)
                throw new InvalidDataException($"Entry '{name}' is larger than {maxBytes} bytes.");
            ms.Write(buf, 0, n);
        }
        return ms.ToArray();
    }
}
