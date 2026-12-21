// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;
using Grt.Core;
using SkiaSharp;

namespace Grt.App.Services;

/// <summary>Gallery pictures through SkiaSharp, as GRT's UniversalGalleryFile: a picture is stored
/// as JPEG quality 92, scaled down to fit 1600 x 1600 px when larger.</summary>
public static class GalleryImages
{
    public const int MaxSize = 1600;   // UniversalGalleryField AutoScaleMaxWidth / AutoScaleMaxHeight
    public const int JpegQuality = 92;  // mdataJPG(92)
    public const long MaxPixels = 100_000_000;            // 10000 x 10000: decoding more could take gigabytes
    public const long MaxFileBytes = 100L * 1024 * 1024;  // a file is read whole into the load

    /// <summary>True when the picture's header asks for more than <see cref="MaxPixels"/>; read before decoding.</summary>
    public static bool TooLarge(byte[] data)
    {
        try
        {
            using var codec = data.Length == 0 ? null : SKCodec.Create(new MemoryStream(data));
            return codec != null && (long)codec.Info.Width * codec.Info.Height > MaxPixels;
        }
        catch (Exception) { return false; }
    }

    /// <summary>GRT's AddImage: the picture in <paramref name="data"/> as a gallery &lt;picture&gt;, or null when it is
    /// no image SkiaSharp can read.</summary>
    public static XElement? Picture(string name, byte[] data)
    {
        if (TooLarge(data)) return null;
        using var bitmap = Decode(data);
        if (bitmap == null) return null;
        var scale = Math.Min(1.0, Math.Min((double)MaxSize / bitmap.Width, (double)MaxSize / bitmap.Height));
        if (scale >= 1) return Jpeg(name, bitmap);
        var w = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
        var h = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
        // Resize gives null for a color type it can't scale; then try plain RGBA, else it is no usable picture.
        using var scaled = bitmap.Resize(new SKImageInfo(w, h, bitmap.ColorType, bitmap.AlphaType), new SKSamplingOptions(SKCubicResampler.Mitchell))
            ?? bitmap.Resize(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul), new SKSamplingOptions(SKCubicResampler.Mitchell));
        return scaled == null ? null : Jpeg(name, scaled);
    }

    /// <summary>GRT's AddFile (drag &amp; drop): a picture when the file is one, else the file's bytes as a &lt;file&gt;.</summary>
    public static XElement Item(string name, byte[] data) => Picture(name, data) ?? GalleryEdit.File(name, data);

    /// <summary>GRT's Rotate: the picture a quarter turn clockwise (right) or anticlockwise, again JPEG 92; null when
    /// the item is not a readable picture.</summary>
    public static XElement? Rotate(GalleryItem item, bool right)
    {
        if (!item.IsPicture) return null;
        using var src = Decode(item.Data);
        if (src == null) return null;
        using var dst = ShotGroupImages.Turn(src, right);
        return Jpeg(item.Name, dst);
    }

    /// <summary>GRT's Save as..: a picture as JPEG for .jpg/.jpeg/.jpe, PNG for .png, else as stored; a file as stored.</summary>
    public static void Save(GalleryItem item, string path)
    {
        var ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        var format = !item.IsPicture ? (SKEncodedImageFormat?)null : ext switch
        {
            "jpg" or "jpeg" or "jpe" => SKEncodedImageFormat.Jpeg,
            "png" => SKEncodedImageFormat.Png,
            _ => null,
        };
        AtomicFile.WriteAllBytes(path, format is { } f ? Encode(item, f) : item.Data);
    }

    static readonly string TempRoot = Path.Combine(Path.GetTempPath(), "GRTMultiPlatform-gallery");
    static int _shown;
    static int _exitHooked;

    /// <summary>GRT's Show..: the item written to a temporary file for the system viewer, a picture as .jpg (GRT's
    /// GalleryShowFile). Returns the path. The files of a session share one folder, removed when the program ends
    /// (best effort: the viewer may still hold one); a session that ended without that is removed at the next Show.</summary>
    public static string WriteTemp(GalleryItem item)
    {
        if (Interlocked.Exchange(ref _exitHooked, 1) == 0)
            AppDomain.CurrentDomain.ProcessExit += (_, _) => CleanSession(TempRoot);
        return WriteTemp(item, TempRoot);
    }

    internal static string WriteTemp(GalleryItem item, string root)
    {
        var session = SessionFolder(root);
        if (!Directory.Exists(session)) CleanEnded(root);   // the first Show of this session
        // a folder per Show: two items of the same name never overwrite one the viewer has open
        var folder = Directory.CreateDirectory(Path.Combine(session,
            Interlocked.Increment(ref _shown).ToString(CultureInfo.InvariantCulture))).FullName;
        var name = SafeName(item.Name);
        if (item.IsPicture) name = Path.GetFileNameWithoutExtension(name) + ".jpg";
        var path = Path.Combine(folder, name);
        AtomicFile.WriteAllBytes(path, item.IsPicture ? Encode(item, SKEncodedImageFormat.Jpeg) : item.Data);
        if (!item.IsPicture) MarkFromInternet(path, OperatingSystem.IsWindows());   // a picture is our own re-encoded JPEG
        return path;
    }

    /// <summary>Windows' Mark-of-the-Web: the zone a downloaded file gets (3, the internet).</summary>
    internal const string InternetZone = "[ZoneTransfer]\r\nZoneId=3\r\n";

    /// <summary>A file from a load (often shared on the Discord channel) is marked as downloaded from the
    /// internet, as a browser marks it, so Office opens it in Protected View with macros blocked. Only Windows has the
    /// mark (an NTFS stream); elsewhere nothing is written. Best effort: a drive without streams (FAT) still opens.</summary>
    internal static void MarkFromInternet(string path, bool windows)
    {
        if (!windows) return;
        try { File.WriteAllText(path + ":Zone.Identifier", InternetZone); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) { }
    }

    // what Show.. may hand to the system opener besides pictures: documents and data files, never programs or scripts
    static readonly HashSet<string> ShowTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".csv", ".pdf", ".rtf", ".doc", ".docx", ".xls", ".xlsx", ".odt", ".ods", ".ppt", ".pptx", ".odp",
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp",
        // GRT's and its plugins' data files, opened by the program the system associates with them (a .grtrace goes to
        // GRTrace), and the plain data formats they are made of
        ".grtrace", ".ptc", ".grtload", ".gmpload", ".grtproject", ".shotgroup", ".caliber", ".projectile", ".propellant", ".gun",
        ".json", ".xml",
    };

    /// <summary>Whether Show.. may open the item: a picture (written as .jpg), or a file whose name ends in a document,
    /// picture or data type. Anything else (.exe, .bat, scripts, links, web pages…) the opener could run.</summary>
    public static bool CanShow(GalleryItem item) =>
        item.IsPicture || ShowTypes.Contains(Path.GetExtension(SafeName(item.Name)));

    /// <summary>This session's folder under <paramref name="root"/>: named by the process id.</summary>
    internal static string SessionFolder(string root) =>
        Path.Combine(root, Environment.ProcessId.ToString(CultureInfo.InvariantCulture));

    /// <summary>At exit: this session's folder, best effort.</summary>
    internal static void CleanSession(string root) => TryDelete(SessionFolder(root));

    // The folders of sessions whose process is gone (a crash, a file the viewer held at exit).
    static void CleanEnded(string root)
    {
        if (!Directory.Exists(root)) return;
        foreach (var dir in Directory.GetDirectories(root))
            if (int.TryParse(Path.GetFileName(dir), NumberStyles.None, CultureInfo.InvariantCulture, out var pid)
                && pid != Environment.ProcessId && !Running(pid))
                TryDelete(dir);
    }

    static bool Running(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // in use: the next session's Show
    }

    /// <summary>A picture as PNG (for the system clipboard), or null when it is no readable picture.</summary>
    public static byte[]? Png(GalleryItem item)
    {
        if (!item.IsPicture) return null;
        using var bitmap = Decode(item.Data);
        if (bitmap == null) return null;
        return ShotGroupImages.Encoded(bitmap, SKEncodedImageFormat.Png, 100);
    }

    /// <summary>A picture as JPEG, as GRT keeps propellant pictures: JPEG bytes as they are, any other picture
    /// encoded at <see cref="JpegQuality"/>; null when it is too large or no picture SkiaSharp can read.</summary>
    public static byte[]? ToJpeg(byte[] data)
    {
        if (data.Length == 0 || TooLarge(data)) return null;
        try
        {
            if (Format(data) == SKEncodedImageFormat.Jpeg) return data;
        }
        catch (Exception) { return null; }
        using var bitmap = Decode(data);
        if (bitmap == null) return null;
        using var flat = Flatten(bitmap);
        return ShotGroupImages.Encoded(flat, SKEncodedImageFormat.Jpeg, JpegQuality);
    }

    // The stored bytes when they already are in that format, else decoded and encoded again.
    static byte[] Encode(GalleryItem item, SKEncodedImageFormat format)
    {
        var stored = Format(item.Data);
        if (stored == format) return item.Data;
        using var bitmap = Decode(item.Data);
        if (bitmap == null) return item.Data;
        if (format != SKEncodedImageFormat.Jpeg) return ShotGroupImages.Encoded(bitmap, format, 100) ?? item.Data;
        using var flat = Flatten(bitmap);
        return ShotGroupImages.Encoded(flat, format, JpegQuality) ?? item.Data;
    }

    static XElement? Jpeg(string name, SKBitmap bitmap)
    {
        using var flat = Flatten(bitmap);
        var data = ShotGroupImages.Encoded(flat, SKEncodedImageFormat.Jpeg, JpegQuality);
        return data == null ? null : GalleryEdit.Picture(name, flat.Width, flat.Height, data);
    }

    // JPEG has no transparency: a transparent picture goes on white.
    internal static SKBitmap Flatten(SKBitmap src)
    {
        var dst = new SKBitmap(src.Width, src.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var c = new SKCanvas(dst);
        c.Clear(SKColors.White);
        c.DrawBitmap(src, 0, 0);
        return dst;
    }

    internal static SKBitmap? Decode(byte[] data)
    {
        try { return data.Length == 0 ? null : SKBitmap.Decode(data); }
        catch (Exception) { return null; }
    }

    static SKEncodedImageFormat? Format(byte[] data)
    {
        using var codec = data.Length == 0 ? null : SKCodec.Create(new MemoryStream(data));
        return codec?.EncodedFormat;
    }

    static string SafeName(string name)
    {
        var bad = Path.GetInvalidFileNameChars().Append('/').Append('\\').ToHashSet();
        var safe = new string(name.Select(ch => bad.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return safe.Length == 0 || safe is "." or ".." ? "noname" : safe;
    }
}
