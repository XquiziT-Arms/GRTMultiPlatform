// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;

namespace Grt.Core;

/// <summary>The file is larger than the reader takes. An IOException, so every caller that shows a file error shows it.</summary>
public sealed class FileTooLargeException(string path, long maxBytes)
    : IOException($"{Path.GetFileName(path)} is larger than {maxBytes / (1024 * 1024)} MB; it is not a file this program reads.");

/// <summary>Reads a user-picked file whole, at most <see cref="MaxBytes"/>: a hostile multi-GB file is refused with
/// <see cref="FileTooLargeException"/> instead of running the app out of memory (review3 M4). GRT's own files (user
/// DB tables, locales, projects, shot groups, chronograph exports) are far smaller.</summary>
public static class BoundedFile
{
    public const long MaxBytes = 64L << 20;

    public static byte[] ReadAllBytes(string path, long maxBytes = MaxBytes)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (fs.Length > maxBytes) throw new FileTooLargeException(path, maxBytes);
        var bytes = new byte[fs.Length];
        fs.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>As File.ReadAllText(path, UTF8): a BOM is honored.</summary>
    public static string ReadAllText(string path, long maxBytes = MaxBytes) => Decode(ReadAllBytes(path, maxBytes));

    /// <summary>Bytes as File.ReadAllText(path, UTF8) reads them (a BOM is honored).</summary>
    public static string Decode(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}
