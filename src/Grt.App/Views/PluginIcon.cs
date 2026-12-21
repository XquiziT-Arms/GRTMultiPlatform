// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.Concurrent;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace Grt.App.Views;

/// <summary>Loads a plugin's icon file for its toolbar button; a file that isn't an image gives no picture.
/// Each file is decoded once (review3 M7: the binding re-evaluates for every window, toolbar size change and
/// plugin refresh) and a changed file is decoded again. A big picture is decoded down to MaxPixels wide.</summary>
public static class PluginIcon
{
    /// <summary>Widest decode: the largest toolbar picture (36 px) at 3x scaling, with room to spare.</summary>
    public const int MaxPixels = 128;

    static readonly ConcurrentDictionary<string, (DateTime Written, Bitmap? Bitmap)> Cache = new(StringComparer.Ordinal);

    public static readonly FuncValueConverter<string?, Bitmap?> Load = new(path =>
    {
        if (path == null) return null;
        DateTime written;
        try { written = File.GetLastWriteTimeUtc(path); }
        catch (Exception) { return null; }
        if (Cache.TryGetValue(path, out var hit) && hit.Written == written) return hit.Bitmap;
        var bitmap = Decode(path);
        Cache[path] = (written, bitmap);
        return bitmap;
    });

    static Bitmap? Decode(string path)
    {
        try
        {
            var full = new Bitmap(path);
            if (full.PixelSize.Width <= MaxPixels) return full;
            full.Dispose();
            using var s = File.OpenRead(path);
            return Bitmap.DecodeToWidth(s, MaxPixels);
        }
        catch (Exception) { return null; }   // the plugin's own file: anything from IO to a bad codec
    }
}
