// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;

namespace Grt.App.Services;

/// <summary>The system clipboard as format names and a reader per name, the shape the paste code works on. Copied
/// files are <see cref="Files"/> (the storage items), a picture Avalonia decodes itself is
/// <see cref="ClipboardImages.Bitmap"/> (PNG bytes), any other format is its platform name with its bytes.</summary>
public static class ClipboardReader
{
    public const string Files = "Files";

    public static async Task<(IReadOnlyList<string> Names, Func<string, Task<object?>> Read)> OpenAsync(IClipboard clip)
    {
        var formats = await clip.GetDataFormatsAsync();
        var names = formats.Select(f => f == DataFormat.File ? Files : f == DataFormat.Bitmap ? ClipboardImages.Bitmap : f.Identifier).ToList();
        async Task<object?> Read(string name)
        {
            switch (name)
            {
                case Files: return await clip.TryGetFilesAsync();
                case ClipboardImages.Bitmap: return Png(await clip.TryGetBitmapAsync());
            }
            return formats.FirstOrDefault(f => f.Identifier == name && f.Kind is DataFormatKind.Platform or DataFormatKind.Application) is { } format
                ? await clip.TryGetValueAsync(format as DataFormat<byte[]> ?? DataFormat.CreateBytesPlatformFormat(name))
                : null;
        }
        return (names, Read);
    }

    static byte[]? Png(Bitmap? bitmap)
    {
        if (bitmap == null) return null;
        using (bitmap)
        {
            using var png = new MemoryStream();
            bitmap.Save(png, PngBitmapEncoderOptions.Default);
            return png.ToArray();
        }
    }
}
