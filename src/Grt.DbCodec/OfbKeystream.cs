// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Security.Cryptography;

namespace Grt.DbCodec;

/// <summary>AES-128 OFB. OFB keystream: O_0 = E(IV), O_n = E(O_{n-1});
/// output = input XOR keystream. Symmetric (encrypt == decrypt).</summary>
public static class OfbKeystream
{
    public static byte[] Apply(byte[] key, byte[] iv, ReadOnlySpan<byte> input)
    {
        using var cipher = new OfbCipher(key);
        var output = new byte[input.Length];
        cipher.Apply(iv, input, output);
        return output;
    }
}

/// <summary>The keystream's block cipher keyed once for page after page (a file's 100 000 pages); one per thread.
/// (The one-shot Aes.EncryptEcb makes a cipher per call: 16 bytes at a time, that was most of the work.)</summary>
public sealed class OfbCipher : IDisposable
{
    readonly Aes _aes;
    readonly ICryptoTransform _encrypt;
    readonly byte[] _feedback = new byte[16], _block = new byte[16];

    public OfbCipher(byte[] key)
    {
        _aes = Aes.Create();
        _aes.Key = key; _aes.Mode = CipherMode.ECB; _aes.Padding = PaddingMode.None;
        _encrypt = _aes.CreateEncryptor();
    }

    /// <summary>input XOR keystream into <paramref name="output"/>, which may be <paramref name="input"/> itself.</summary>
    public void Apply(ReadOnlySpan<byte> iv, ReadOnlySpan<byte> input, Span<byte> output)
    {
        if (iv.Length != 16) throw new ArgumentException("IV must be 16 bytes.", nameof(iv));
        if (output.Length < input.Length) throw new ArgumentException("Output is shorter than the input.", nameof(output));
        iv.CopyTo(_feedback);
        for (int offset = 0; offset < input.Length; offset += 16)
        {
            _encrypt.TransformBlock(_feedback, 0, 16, _block, 0); // block = E(feedback)
            _block.CopyTo(_feedback, 0);                           // OFB feedback = keystream block
            int n = Math.Min(16, input.Length - offset);
            for (int i = 0; i < n; i++) output[offset + i] = (byte)(input[offset + i] ^ _block[i]);
        }
    }

    public void Dispose()
    {
        _encrypt.Dispose();
        _aes.Dispose();
    }
}
