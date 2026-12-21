// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>The drawing export's TIFF (GRT's Picture.Save 0x193): baseline RGB, PackBits, one row a strip, dpi.</summary>
public class TiffWriterTests
{
    static (Dictionary<int, uint[]> Tags, byte[] File) Read(byte[] f)
    {
        Assert.Equal("II*\0", System.Text.Encoding.ASCII.GetString(f, 0, 4));
        int ifd = (int)BitConverter.ToUInt32(f, 4), n = BitConverter.ToUInt16(f, ifd);
        var tags = new Dictionary<int, uint[]>();
        int last = 0;
        for (int i = 0; i < n; i++)
        {
            int e = ifd + 2 + 12 * i, tag = BitConverter.ToUInt16(f, e), type = BitConverter.ToUInt16(f, e + 2);
            Assert.True(tag > last);   // tags ascending
            last = tag;
            int count = (int)BitConverter.ToUInt32(f, e + 4), size = type switch { 2 => 1, 3 => 2, 4 => 4, 5 => 8, _ => 0 };
            int at = size * count <= 4 ? e + 8 : (int)BitConverter.ToUInt32(f, e + 8);
            tags[tag] = type switch
            {
                3 => Enumerable.Range(0, count).Select(k => (uint)BitConverter.ToUInt16(f, at + 2 * k)).ToArray(),
                4 => Enumerable.Range(0, count).Select(k => BitConverter.ToUInt32(f, at + 4 * k)).ToArray(),
                5 => [BitConverter.ToUInt32(f, at), BitConverter.ToUInt32(f, at + 4)],
                _ => f.Skip(at).Take(count).Select(b => (uint)b).ToArray(),
            };
        }
        Assert.Equal(0u, BitConverter.ToUInt32(f, ifd + 2 + 12 * n));   // one image
        return (tags, f);
    }

    static byte[] UnPackBits(ReadOnlySpan<byte> s)
    {
        var o = new List<byte>();
        for (int i = 0; i < s.Length;)
        {
            int n = (sbyte)s[i++];
            if (n >= 0) { o.AddRange(s.Slice(i, n + 1).ToArray()); i += n + 1; }
            else if (n != -128) { o.AddRange(Enumerable.Repeat(s[i], 1 - n)); i++; }
        }
        return o.ToArray();
    }

    [Fact]
    public void Encode_BaselineRgb_PackBits_RowStrips_AtTheDpi()
    {
        const int w = 300, h = 3;
        var rgba = new byte[w * h * 4];
        var rnd = new Random(7);
        for (int i = 0; i < rgba.Length; i += 4)
        {
            // runs of white with noisy bits, so both PackBits run kinds occur
            bool white = i / 4 % w < 150;
            rgba[i] = white ? (byte)255 : (byte)rnd.Next(256);
            rgba[i + 1] = white ? (byte)255 : (byte)rnd.Next(256);
            rgba[i + 2] = white ? (byte)255 : (byte)rnd.Next(256);
            rgba[i + 3] = 255;
        }
        var (t, f) = Read(TiffWriter.Encode(w, h, rgba, 300, "GRTMultiPlatform"));
        Assert.Equal([(uint)w], t[256]);
        Assert.Equal([(uint)h], t[257]);
        Assert.Equal([8u, 8u, 8u], t[258]);
        Assert.Equal([32773u], t[259]);   // PackBits
        Assert.Equal([2u], t[262]);       // RGB
        Assert.Equal([3u], t[277]);
        Assert.Equal([1u], t[278]);
        Assert.Equal([300u, 1u], t[282]);
        Assert.Equal([300u, 1u], t[283]);
        Assert.Equal([1u], t[284]);
        Assert.Equal([2u], t[296]);       // inch
        Assert.Equal("GRTMultiPlatform\0", new string(t[305].Select(b => (char)b).ToArray()));
        Assert.Equal(h, t[273].Length);
        Assert.Equal(h, t[279].Length);
        for (int y = 0; y < h; y++)
        {
            var row = UnPackBits(f.AsSpan((int)t[273][y], (int)t[279][y]));
            var want = Enumerable.Range(0, w).SelectMany(x => rgba.Skip((y * w + x) * 4).Take(3)).ToArray();
            Assert.Equal(want, row);
        }
        Assert.True(t[279][0] < w * 3);   // the white half packs
    }

    [Fact]
    public void Encode_Translucent_OverWhite()
    {
        var (t, f) = Read(TiffWriter.Encode(2, 1, [0, 0, 0, 0, 255, 0, 0, 128], 300, "x"));
        Assert.Equal([255, 255, 255, 255, 127, 127], UnPackBits(f.AsSpan((int)t[273][0], (int)t[279][0])));
    }

    [Fact]
    public void Encode_OneRow_StripOffsetInline()
    {
        var (t, _) = Read(TiffWriter.Encode(1, 1, [1, 2, 3, 255], 96, "x"));
        Assert.Single(t[273]);
        Assert.Equal([96u, 1u], t[282]);
    }

    [Fact]
    public void Encode_WrongBuffer_Throws() =>
        Assert.Throws<ArgumentException>(() => TiffWriter.Encode(2, 2, new byte[4], 300, "x"));

    [Fact]
    public void ShortSoftwareName_SitsInlineInTheTag()
    {
        var (t, _) = Read(TiffWriter.Encode(1, 1, [1, 2, 3, 255], 96, "ab"));
        Assert.Equal([(uint)'a', (uint)'b', 0u], t[305]);
    }

    [Fact]
    public void NonFiniteDpi_WritesOne()
    {
        var (t, _) = Read(TiffWriter.Encode(1, 1, [1, 2, 3, 255], double.NaN, "x"));
        Assert.Equal(1u, t[282][0]);
    }
}
