// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>The drawing export's TIFF (GRT's Picture.Save 0x193): baseline little-endian
/// RGB, 8 bits a sample, PackBits, one row a strip, the resolution in dpi and a Software tag. SkiaSharp writes no
/// TIFF.</summary>
public static class TiffWriter
{
    /// <summary>The TIFF of <paramref name="width"/> × <paramref name="height"/> unpremultiplied RGBA pixels,
    /// translucent pixels laid over white.</summary>
    public static byte[] Encode(int width, int height, ReadOnlySpan<byte> rgba, double dpi, string software)
    {
        if (width < 1 || height < 1 || rgba.Length != (long)width * height * 4)
            throw new ArgumentException("The pixels do not match the size.", nameof(rgba));
        using var o = new MemoryStream();
        using var w = new BinaryWriter(o);
        w.Write("II*\0"u8);
        w.Write(0u);   // the IFD offset, set at the end

        var offsets = new uint[height];
        var counts = new uint[height];
        var row = new byte[width * 3];
        for (int y = 0; y < height; y++)
        {
            var src = rgba.Slice(y * width * 4, width * 4);
            for (int x = 0; x < width; x++)
            {
                int a = src[4 * x + 3];
                for (int c = 0; c < 3; c++)
                    row[3 * x + c] = (byte)((src[4 * x + c] * a + 255 * (255 - a) + 127) / 255);
            }
            offsets[y] = (uint)o.Position;
            PackBits(row, o);
            counts[y] = (uint)(o.Position - offsets[y]);
        }

        uint Here() { if ((o.Position & 1) != 0) w.Write((byte)0); return (uint)o.Position; }
        uint bits = Here();
        w.Write((ushort)8); w.Write((ushort)8); w.Write((ushort)8);
        uint res = Here();
        uint num = double.IsFinite(dpi) ? (uint)Math.Clamp(Math.Round(dpi), 1, uint.MaxValue) : 1;
        w.Write(num); w.Write(1u); w.Write(num); w.Write(1u);
        var name = System.Text.Encoding.ASCII.GetBytes(software + "\0");
        // TIFF 6: a value of up to 4 bytes sits inline in the tag instead of at an offset
        uint sw;
        if (name.Length <= 4)
        {
            var inline = new byte[4];
            name.CopyTo(inline, 0);
            sw = BitConverter.ToUInt32(inline);
        }
        else
        {
            sw = Here();
            w.Write(name);
        }
        uint offs = Here();
        foreach (var v in offsets) w.Write(v);
        uint cnts = Here();
        foreach (var v in counts) w.Write(v);

        var tags = new List<(ushort Tag, ushort Type, uint Count, uint Value)>
        {
            (256, 4, 1, (uint)width), (257, 4, 1, (uint)height), (258, 3, 3, bits), (259, 3, 1, 32773),
            (262, 3, 1, 2), (273, 4, (uint)height, height == 1 ? offsets[0] : offs), (277, 3, 1, 3),
            (278, 4, 1, 1), (279, 4, (uint)height, height == 1 ? counts[0] : cnts), (282, 5, 1, res),
            (283, 5, 1, res + 8), (284, 3, 1, 1), (296, 3, 1, 2), (305, 2, (uint)name.Length, sw),
        };
        uint ifd = Here();
        w.Write((ushort)tags.Count);
        foreach (var (tag, type, count, value) in tags)
        {
            w.Write(tag); w.Write(type); w.Write(count);
            if (type == 3 && count == 1) { w.Write((ushort)value); w.Write((ushort)0); }
            else w.Write(value);
        }
        w.Write(0u);
        o.Position = 4;
        w.Write(ifd);
        return o.ToArray();
    }

    /// <summary>One row in PackBits: runs of 2–128 equal bytes as (1 − n, byte), else literals of up to 128.</summary>
    static void PackBits(ReadOnlySpan<byte> s, Stream o)
    {
        for (int i = 0; i < s.Length;)
        {
            int run = 1;
            while (i + run < s.Length && run < 128 && s[i + run] == s[i]) run++;
            if (run >= 2)
            {
                o.WriteByte((byte)(1 - run));
                o.WriteByte(s[i]);
                i += run;
                continue;
            }
            int j = i;
            while (j < s.Length && j - i < 128 && !(j + 2 < s.Length && s[j] == s[j + 1] && s[j] == s[j + 2])) j++;
            o.WriteByte((byte)(j - i - 1));
            o.Write(s[i..j]);
            i = j;
        }
    }
}
