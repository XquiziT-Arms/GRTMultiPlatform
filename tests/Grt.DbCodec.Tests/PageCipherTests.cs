// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Security.Cryptography;
using Grt.DbCodec;

public class PageCipherTests
{
    private static readonly byte[] Key = GrtKey.Derive(GrtKey.DefaultPassphrase);

    [Fact]
    public void EncryptThenDecryptRestoresBody_NonFirstPage()
    {
        var plainPage = new byte[1024];
        RandomNumberGenerator.Fill(plainPage.AsSpan(0, 1012)); // body
        // reserved bytes (1012..1024) are SQLite-unused; leave as-is

        byte[] enc = PageCipher.EncryptPage(Key, plainPage, pageNumber: 7);
        byte[] dec = PageCipher.DecryptPage(Key, enc, pageNumber: 7);

        Assert.Equal(plainPage.AsSpan(0, 1012).ToArray(), dec.AsSpan(0, 1012).ToArray());
        Assert.Equal(1024, enc.Length);
        // nonce is randomized into the reserved region on encrypt
        Assert.NotEqual(plainPage.AsSpan(1012, 12).ToArray(), enc.AsSpan(1012, 12).ToArray());
    }

    [Fact]
    public void FirstPageKeepsBytes16To23Cleartext()
    {
        var plainPage = new byte[1024];
        // emulate a real SQLite header start
        "SQLite format 3\0"u8.CopyTo(plainPage);
        byte[] meta = Convert.FromHexString("040001010c402020");
        meta.CopyTo(plainPage, 16);

        byte[] enc = PageCipher.EncryptPage(Key, plainPage, pageNumber: 1);
        Assert.Equal(meta, enc.AsSpan(16, 8).ToArray()); // cleartext in file

        byte[] dec = PageCipher.DecryptPage(Key, enc, pageNumber: 1);
        Assert.Equal("SQLite format 3\0"u8.ToArray(), dec.AsSpan(0, 16).ToArray());
        Assert.Equal(meta, dec.AsSpan(16, 8).ToArray());
    }

    /// <summary>Encrypt goes through one cipher, in place. Each page it writes is byte for byte
    /// what the per-page EncryptPage writes with the same nonce (taken from the page), page 1's cleartext bytes
    /// included, and it decrypts back.</summary>
    [Fact]
    public void Encrypt_OneCipher_SameBytesAsPagePerPage()
    {
        var plain = new byte[1024 * 40];
        RandomNumberGenerator.Fill(plain);
        var before = (byte[])plain.Clone();
        var enc = DatabaseCodec.Encrypt(Key, plain);
        Assert.Equal(before, plain);   // the input is left as it was
        for (int i = 0; i < 40; i++)
        {
            var page = enc.AsSpan(i * 1024, 1024);
            var nonce = page.Slice(1012, 12).ToArray();
            Assert.Equal(PageCipher.EncryptPage(Key, plain.AsSpan(i * 1024, 1024), (uint)(i + 1), nonce), page.ToArray());
        }
        var dec = DatabaseCodec.Decrypt(Key, enc);
        for (int i = 0; i < 40; i++)
            Assert.Equal(plain.AsSpan(i * 1024, 1012).ToArray(), dec.AsSpan(i * 1024, 1012).ToArray());
    }

    [Fact]
    public void EncryptPage_WithCipher_InPlace_MatchesByteArrayVersion()
    {
        var page = new byte[1024];
        RandomNumberGenerator.Fill(page);
        var nonce = RandomNumberGenerator.GetBytes(12);
        foreach (uint n in new uint[] { 1, 2, 77 })
        {
            var expected = PageCipher.EncryptPage(Key, page, n, nonce);
            var inPlace = (byte[])page.Clone();
            using var cipher = new OfbCipher(Key);
            PageCipher.EncryptPage(cipher, inPlace, n, nonce, inPlace);
            Assert.Equal(expected, inPlace);
        }
    }
}
