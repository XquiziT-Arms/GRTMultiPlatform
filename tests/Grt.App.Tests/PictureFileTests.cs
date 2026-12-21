// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A picture that can't be decoded fails with a clear IOException, never a NullReferenceException.</summary>
public sealed class PictureFileTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grt-picfile-").FullName;

    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    [Theory]
    [InlineData("x.jpg")]
    [InlineData("x.jpeg")]
    [InlineData("x.tif")]
    [InlineData("x.tiff")]
    public void Undecodable_ThrowsIOException_WritesNothing(string name)
    {
        var path = Path.Combine(_tmp, name);
        var e = Assert.Throws<IOException>(() => PictureFile.Write(path, [1, 2, 3, 4]));
        Assert.Equal(Strings.Get("ExpDrw_Failed"), e.Message);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Jpeg_Undecodable_ThrowsIOException() =>
        Assert.Throws<IOException>(() => PictureFile.Jpeg([1, 2, 3], 90));
}
