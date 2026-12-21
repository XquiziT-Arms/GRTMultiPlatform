// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Security.Cryptography;
using Grt.DbCodec;

public class OfbKeystreamTests
{
    private static readonly byte[] Key = Convert.FromHexString("000102030405060708090a0b0c0d0e0f");
    private static readonly byte[] Iv  = Convert.FromHexString("0100000000112233445566778899aabb"); // 16 bytes

    [Fact]
    public void ApplyIsInvolutive()
    {
        var data = new byte[1012];
        RandomNumberGenerator.Fill(data);
        byte[] once = OfbKeystream.Apply(Key, Iv, data);
        byte[] twice = OfbKeystream.Apply(Key, Iv, once);
        Assert.Equal(data, twice);
        Assert.NotEqual(data, once);
    }

    [Fact]
    public void FirstBlockMatchesEcbOfIv()
    {
        byte[] zero16 = new byte[16];
        byte[] ks = OfbKeystream.Apply(Key, Iv, zero16); // XOR with zeros == raw keystream
        using var aes = Aes.Create();
        aes.Key = Key; aes.Mode = CipherMode.ECB; aes.Padding = PaddingMode.None;
        byte[] expected = aes.EncryptEcb(Iv, PaddingMode.None);
        Assert.Equal(expected, ks);
    }
}
