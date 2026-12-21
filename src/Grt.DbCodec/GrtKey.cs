// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;

namespace Grt.DbCodec;

/// <summary>Derives the 16-byte AES-128 key from a GRT passphrase
/// (Latin1 bytes repeated cyclically to 16 bytes).</summary>
public static class GrtKey
{
    /// <summary>True when this build has GRT's database passphrase compiled in (GrtSecret.targets).</summary>
    public static bool HasGrtPassphrase => GrtSecret.Packed.Length > 0;

    /// <summary>GRT's database passphrase, unscrambled when asked for. A build without it gives a stand-in that opens
    /// no GRT database, so test databases still round-trip.</summary>
    public static string DefaultPassphrase =>
        HasGrtPassphrase ? Encoding.Latin1.GetString(Unpack(GrtSecret.Packed)) : "no GRT passphrase in this build";

    /// <summary>Undoes GrtSecret.targets' packing: reverse, then pairs (b ^ m ^ salt, m).</summary>
    internal static byte[] Unpack(byte[] packed)
    {
        var r = (byte[])packed.Clone();
        Array.Reverse(r);
        var b = new byte[r.Length / 2];
        for (int i = 0; i < b.Length; i++)
            b[i] = (byte)(r[2 * i] ^ r[2 * i + 1] ^ (byte)(0xA5 + 13 * i));
        return b;
    }

    public static byte[] Derive(string passphrase)
    {
        byte[] p = Encoding.Latin1.GetBytes(passphrase);
        if (p.Length == 0) throw new ArgumentException("Passphrase must not be empty.", nameof(passphrase));
        var key = new byte[16];
        for (int i = 0; i < 16; i++) key[i] = p[i % p.Length];
        return key;
    }
}
