// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Grt.DbCodec;

public static class PageCipher
{
    public const int PageSize = 1024;
    public const int ReservedBytes = 12;          // per-page nonce length
    public const int BodyLength = PageSize - ReservedBytes; // 1012

    private static void BuildIv(uint pageNumber, ReadOnlySpan<byte> nonce, Span<byte> iv)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(iv, pageNumber);
        nonce.CopyTo(iv.Slice(4));
    }

    public static byte[] DecryptPage(byte[] key, ReadOnlySpan<byte> encPage, uint pageNumber)
    {
        using var cipher = new OfbCipher(key);
        var outPage = new byte[PageSize];
        DecryptPage(cipher, encPage, pageNumber, outPage);
        return outPage;
    }

    /// <summary>Decrypts one page into <paramref name="outPage"/>, which may be the page itself (in place).</summary>
    public static void DecryptPage(OfbCipher cipher, ReadOnlySpan<byte> encPage, uint pageNumber, Span<byte> outPage)
    {
        if (encPage.Length != PageSize) throw new ArgumentException("Page must be 1024 bytes.");
        if (outPage.Length != PageSize) throw new ArgumentException("Output page must be 1024 bytes.");
        Span<byte> iv = stackalloc byte[16];
        BuildIv(pageNumber, encPage.Slice(BodyLength, ReservedBytes), iv);
        // Paired contract: EncryptPage stores plainPage[16..23] as cleartext so DecryptPage can recover them verbatim. Changing one without the other breaks the round-trip.
        Span<byte> meta = stackalloc byte[8];
        encPage.Slice(16, 8).CopyTo(meta);
        cipher.Apply(iv, encPage.Slice(0, BodyLength), outPage);
        encPage.Slice(BodyLength, ReservedBytes).CopyTo(outPage.Slice(BodyLength)); // keep nonce visible
        if (pageNumber == 1) meta.CopyTo(outPage.Slice(16)); // cleartext metadata
    }

    /// <summary>Encrypts one page into <paramref name="outPage"/>, which may be the page itself (in place), with one
    /// keyed cipher for page after page; the same bytes as <see cref="EncryptPage(byte[], ReadOnlySpan{byte}, uint, byte[])"/>
    /// for the same nonce.</summary>
    public static void EncryptPage(OfbCipher cipher, ReadOnlySpan<byte> plainPage, uint pageNumber, ReadOnlySpan<byte> nonce, Span<byte> outPage)
    {
        if (plainPage.Length != PageSize) throw new ArgumentException("Page must be 1024 bytes.");
        if (outPage.Length != PageSize) throw new ArgumentException("Output page must be 1024 bytes.");
        if (nonce.Length != ReservedBytes) throw new ArgumentException("Nonce must be 12 bytes.");
        Span<byte> iv = stackalloc byte[16];
        BuildIv(pageNumber, nonce, iv);
        // Paired contract with DecryptPage: page 1 keeps plainPage[16..23] as cleartext (read before an in-place write)
        Span<byte> meta = stackalloc byte[8];
        plainPage.Slice(16, 8).CopyTo(meta);
        cipher.Apply(iv, plainPage.Slice(0, BodyLength), outPage);
        nonce.CopyTo(outPage.Slice(BodyLength));
        if (pageNumber == 1) meta.CopyTo(outPage.Slice(16));
    }

    public static byte[] EncryptPage(byte[] key, ReadOnlySpan<byte> plainPage, uint pageNumber, byte[]? nonce = null)
    {
        if (plainPage.Length != PageSize) throw new ArgumentException("Page must be 1024 bytes.");
        nonce ??= RandomNumberGenerator.GetBytes(ReservedBytes);
        if (nonce.Length != ReservedBytes) throw new ArgumentException("Nonce must be 12 bytes.");
        var iv = new byte[16];
        BuildIv(pageNumber, nonce, iv);
        byte[] body = OfbKeystream.Apply(key, iv, plainPage.Slice(0, BodyLength));

        var outPage = new byte[PageSize];
        body.CopyTo(outPage, 0);
        nonce.CopyTo(outPage, BodyLength);
        if (pageNumber == 1)
            // Paired contract: EncryptPage stores plainPage[16..23] as cleartext so DecryptPage can recover them verbatim. Changing one without the other breaks the round-trip.
            plainPage.Slice(16, 8).CopyTo(outPage.AsSpan(16)); // write metadata cleartext
        return outPage;
    }
}
