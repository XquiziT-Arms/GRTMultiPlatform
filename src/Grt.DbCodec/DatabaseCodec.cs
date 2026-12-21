// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Security.Cryptography;

namespace Grt.DbCodec;

/// <summary>Whole-file GRT encrypted-SQLite codec (1024-byte pages).</summary>
public static class DatabaseCodec
{
    public static byte[] Decrypt(byte[] key, byte[] encrypted)
    {
        CheckPages(encrypted.Length);
        var plain = (byte[])encrypted.Clone();
        using var cipher = new OfbCipher(key);
        DecryptPages(cipher, plain, firstPage: 1);
        return plain;
    }

    public static byte[] Encrypt(byte[] key, byte[] plain)
    {
        CheckPages(plain.Length);
        var output = (byte[])plain.Clone();
        using var cipher = new OfbCipher(key);
        EncryptPages(cipher, output, firstPage: 1);
        return output;
    }

    /// <summary>Encrypts whole pages in place, each with a fresh random nonce, through one keyed cipher (a cipher per
    /// page was a key schedule and three arrays per 1 KB): <paramref name="pages"/> holds the file's pages from number
    /// <paramref name="firstPage"/> on, as <see cref="DecryptPages"/>.</summary>
    public static void EncryptPages(OfbCipher cipher, Span<byte> pages, uint firstPage)
    {
        CheckPages(pages.Length);
        int ps = PageCipher.PageSize;
        Span<byte> nonce = stackalloc byte[PageCipher.ReservedBytes];
        for (int i = 0; i < pages.Length / ps; i++)
        {
            var page = pages.Slice(i * ps, ps);
            RandomNumberGenerator.Fill(nonce);
            PageCipher.EncryptPage(cipher, page, firstPage + (uint)i, nonce, page);
        }
    }

    /// <summary>Decrypts whole pages in place: <paramref name="pages"/> holds the file's pages from number
    /// <paramref name="firstPage"/> on, so a file can be done a slice at a time without holding it all.</summary>
    public static void DecryptPages(OfbCipher cipher, Span<byte> pages, uint firstPage)
    {
        CheckPages(pages.Length);
        int ps = PageCipher.PageSize;
        for (int i = 0; i < pages.Length / ps; i++)
        {
            var page = pages.Slice(i * ps, ps);
            PageCipher.DecryptPage(cipher, page, firstPage + (uint)i, page);
        }
    }

    static void CheckPages(long length)
    {
        if (length % PageCipher.PageSize != 0)
            throw new ArgumentException($"Input length must be a multiple of {PageCipher.PageSize}.");
    }
}
