// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Gallery Show..'s temporary files (review3 M3): one folder for the session, cleaned at exit and, for
/// sessions that ended without it, at the next Show.</summary>
public sealed class GalleryImagesTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("grtgal-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    static GalleryItem File(string name, string text) => new(name, "txt", 0, 0, System.Text.Encoding.UTF8.GetBytes(text));

    [Fact]
    public void WriteTemp_KeepsEveryShowInTheSessionFolder_SameNamesDoNotClash()
    {
        var a = GalleryImages.WriteTemp(File("notes.txt", "one"), _root);
        var b = GalleryImages.WriteTemp(File("notes.txt", "two"), _root);
        Assert.NotEqual(a, b);
        Assert.Equal("one", System.IO.File.ReadAllText(a));
        Assert.Equal("two", System.IO.File.ReadAllText(b));
        var session = GalleryImages.SessionFolder(_root);
        Assert.StartsWith(session + Path.DirectorySeparatorChar, a);
        Assert.StartsWith(session + Path.DirectorySeparatorChar, b);
        Assert.Equal([session], Directory.GetDirectories(_root));
    }

    /// <summary>Show.. marks a file as from the internet (Windows' Zone.Identifier stream, ZoneId 3), so Office
    /// opens it in Protected View; elsewhere nothing besides the file is written.</summary>
    [Fact]
    public void WriteTemp_MarksAFileAsFromTheInternet_OnlyOnWindows()
    {
        var path = GalleryImages.WriteTemp(File("notes.doc", "macro"), _root);
        Assert.Equal("macro", System.IO.File.ReadAllText(path));
        if (OperatingSystem.IsWindows())
            Assert.Equal(GalleryImages.InternetZone, System.IO.File.ReadAllText(path + ":Zone.Identifier"));
        else
            Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));   // no stray "notes.doc:Zone.Identifier"

        // the mark itself, as Windows gets it (here a plain file when not on Windows)
        var other = Path.Combine(_root, "x.rtf");
        System.IO.File.WriteAllText(other, "x");
        GalleryImages.MarkFromInternet(other, windows: false);
        Assert.Equal([other], Directory.GetFiles(_root));
        GalleryImages.MarkFromInternet(other, windows: true);
        Assert.Equal("[ZoneTransfer]\r\nZoneId=3\r\n", System.IO.File.ReadAllText(other + ":Zone.Identifier"));
    }

    [Fact]
    public void Clean_RemovesEndedSessions_KeepsRunningOnes()
    {
        var ended = Directory.CreateDirectory(Path.Combine(_root, "999999999")).FullName;   // no such process
        System.IO.File.WriteAllText(Path.Combine(ended, "x.jpg"), "x");
        var path = GalleryImages.WriteTemp(File("a.txt", "a"), _root);
        Assert.False(Directory.Exists(ended));
        Assert.True(System.IO.File.Exists(path));   // this session's

        GalleryImages.CleanSession(_root);   // at exit
        Assert.Empty(Directory.GetDirectories(_root));
    }

    /// <summary>Show.. hands the file to the system opener: programs and scripts stored in a load are never run.</summary>
    [Theory]
    [InlineData("notes.txt", true)]
    [InlineData("sheet.xls", true)]
    [InlineData("Target.PDF", true)]
    [InlineData("ladder.grtrace", true)]   // GRT's own and its plugins' data files open in their program
    [InlineData("Shot 1.PTC", true)]
    [InlineData("copy.grtload", true)]
    [InlineData("target.shotgroup", true)]
    [InlineData("data.json", true)]
    [InlineData("run.bat", false)]
    [InlineData("setup.exe", false)]
    [InlineData("x.ps1", false)]
    [InlineData("x.sh", false)]
    [InlineData("link.lnk", false)]
    [InlineData("page.html", false)]
    [InlineData("noext", false)]
    [InlineData("trick.txt.exe", false)]
    public void CanShow_OnlyPicturesAndDocuments(string name, bool ok) =>
        Assert.Equal(ok, GalleryImages.CanShow(File(name, "x")));

    [Fact]
    public void CanShow_APictureAlways() =>
        Assert.True(GalleryImages.CanShow(new GalleryItem("run.bat", "png", 1, 1, [])));

    /// <summary>A PNG whose header says <paramref name="w"/> x <paramref name="h"/> px (the pixels need not follow).</summary>
    internal static byte[] PngHeader(int w, int h)
    {
        using var b = new SkiaSharp.SKBitmap(1, 1);
        var png = b.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), w);   // IHDR width, height
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), h);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(29), Crc32(png.AsSpan(12, 17)));
        return png;
    }

    static uint Crc32(ReadOnlySpan<byte> data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            c ^= b;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }
        return ~c;
    }

    /// <summary>A picture whose header asks for more than MaxPixels is refused before it is decoded.</summary>
    [Fact]
    public void Picture_RefusesAHugePictureBeforeDecoding()
    {
        Assert.True(GalleryImages.TooLarge(PngHeader(30000, 30000)));
        Assert.Null(GalleryImages.Picture("huge.png", PngHeader(30000, 30000)));
        Assert.False(GalleryImages.TooLarge(PngHeader(1, 1)));
        Assert.False(GalleryImages.TooLarge([1, 2, 3]));   // no picture: not too large, just not a picture
    }
}
