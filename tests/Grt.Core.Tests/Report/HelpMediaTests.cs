// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

public sealed class HelpMediaTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("grt-helpmedia-").FullName;

    public HelpMediaTests()
    {
        foreach (var f in new[] { "media/x.png", "media/icon/i.png", "faq/media/f.png" })
        {
            var p = Path.Combine(_root, f);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllText(p, "");
        }
    }

    public void Dispose() => Directory.Delete(_root, true);

    string P(string rel) => Path.Combine([_root, .. rel.Split('/')]);

    [Theory]
    [InlineData("en:media::x.png", "media/x.png")]
    [InlineData("media:x.png", "media/x.png")]
    [InlineData(" en:media::X.PNG ", "media/x.png")]
    [InlineData("en:media:icon:i.png", "media/icon/i.png")]
    [InlineData("media:icon:i.png", "media/icon/i.png")]
    [InlineData("en:faq:media:f.png", "faq/media/f.png")]
    [InlineData(":faq:media:f.png", "faq/media/f.png")]
    public void Resolves(string name, string rel) => Assert.Equal(P(rel), HelpMedia.Resolve(_root, name));

    [Theory]
    [InlineData("doku:dokulogo.png")]
    [InlineData("en:media::nope.png")]
    [InlineData("")]
    public void Missing_IsNull(string name) => Assert.Null(HelpMedia.Resolve(_root, name));

    [Theory]
    [InlineData("en:..:..:etc:passwd")]
    [InlineData("media:.:x.png")]
    [InlineData("https://example.com/x.png")]
    [InlineData("file:///etc/passwd")]
    [InlineData("youtube>xxdjvrodyxc")]
    public void Unsafe_IsNull(string name) => Assert.Null(HelpMedia.Resolve(_root, name));
}
