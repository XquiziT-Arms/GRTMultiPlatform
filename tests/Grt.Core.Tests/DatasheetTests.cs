// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Net;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Load Data ▸ Show caliber datasheet: GRT's Caliber.GetDatasheetURL (link + file name), the per-user cache
/// path and the download. No real network: a fake HTTP handler answers.</summary>
public sealed class DatasheetTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtsheet-").FullName;

    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    [Theory]
    [InlineData("https://bobp.cip-bobp.org/uploads/tdcc/tab-i/7x64-en.pdf", "7x64-en.pdf")]
    [InlineData("  https://example.org/a/b/sheet.PDF  ", "sheet.PDF")]
    [InlineData("https://example.org/img/case.png", "case.png")]
    [InlineData("https://example.org/img/case.jpeg", "case.jpeg")]
    [InlineData("https://example.org/get.php?id=7", "get.php.pdf")]
    [InlineData("https://example.org/sheets/7x64", "7x64.pdf")]
    [InlineData("https://example.org/sheets/7%20x%2064.pdf", "7 x 64.pdf")]
    [InlineData("https://example.org/sheets/name=x.pdf", "name.pdf")]
    public void Resolve_WebLink_GivesTheLinkAndGrtsFileName(string cippdf, string file)
    {
        var s = Datasheet.Resolve(cippdf)!;
        Assert.Equal(new Uri(cippdf.Trim()), s.Url);
        Assert.Equal(file, s.FileName);
    }

    [Theory]
    [InlineData("https://example.org/a.pdf", false)]
    [InlineData("https://example.org/a.WebP?x=1", false)]
    [InlineData("https://example.org/a.tif", false)]
    [InlineData("https://drive.google.com/file/d/1rAd9/view?usp=sharing", true)]
    [InlineData("https://example.org/sheets/7x64", true)]
    [InlineData("https://example.org/sheets/", false)]
    [InlineData("7x64", false)]
    public void Resolve_SaysWhenALinkNamesNoFileType(string cippdf, bool untyped) =>
        Assert.Equal(untyped, Datasheet.Resolve(cippdf)!.IsUntyped);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ftp://example.org/a.pdf")]
    [InlineData("javascript://x")]
    [InlineData("file:///etc/passwd")]
    public void Resolve_NothingUsable_IsNull(string? cippdf) => Assert.Null(Datasheet.Resolve(cippdf));

    [Fact]
    public void Resolve_LinkWithoutAFileName_OpensTheLinkItself()   // GRT: empty file name → browser
    {
        var s = Datasheet.Resolve("https://example.org/sheets/")!;
        Assert.Equal("", s.FileName);
        Assert.Equal(new Uri("https://example.org/sheets/"), s.Url);
    }

    [Theory]
    [InlineData("7x64.pdf", "7x64.pdf")]
    [InlineData("../../evil.pdf", "evil.pdf")]
    [InlineData(@"..\..\evil.pdf", "evil.pdf")]
    public void Resolve_PlainName_IsALocalFileOnly(string cippdf, string file)
    {
        var s = Datasheet.Resolve(cippdf)!;
        Assert.Null(s.Url);
        Assert.Equal(file, s.FileName);
    }

    [Theory]
    [InlineData("CIP", "a.pdf", "CIP/a.pdf")]
    [InlineData("  SAAMI ", "a.pdf", "SAAMI/a.pdf")]
    [InlineData("", "a.pdf", "a.pdf")]
    [InlineData(null, "a.pdf", "a.pdf")]
    [InlineData("..", "a.pdf", "_/a.pdf")]
    [InlineData("A/B", "a.pdf", "A_B/a.pdf")]
    public void CachePath_IsRootStandardFile(string? standard, string file, string rel) =>
        Assert.Equal(Path.Combine([_tmp, .. rel.Split('/')]), Datasheet.CachePath(_tmp, standard, file));

    [Fact]
    public void DefaultCacheRoot_IsTheUsersAppFolder() =>
        Assert.Equal(Path.Combine(UserDb.DefaultFolder(), "datasheet"), Datasheet.DefaultCacheRoot());

    sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(answer(request));
        }
    }

    sealed class Recorder : IProgress<double>
    {
        public List<double> Values { get; } = new();
        public void Report(double value) => Values.Add(value);
    }

    static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    [Fact]
    public async Task Download_WritesTheFile_CreatingItsFolders_AndReportsProgress()
    {
        var body = Enumerable.Range(0, 200_000).Select(i => (byte)i).ToArray();
        var handler = new FakeHandler(_ => Ok(body));
        var path = Path.Combine(_tmp, "cache", "CIP", "7x64.pdf");
        var progress = new Recorder();
        using var http = new HttpClient(handler);
        await Datasheet.DownloadAsync(http, new Uri("https://example.org/7x64.pdf"), path, progress, CancellationToken.None);
        Assert.Equal(body, File.ReadAllBytes(path));
        Assert.Equal([new Uri("https://example.org/7x64.pdf")], handler.Requests);
        Assert.Equal(1.0, progress.Values[^1]);
        Assert.All(progress.Values, v => Assert.InRange(v, 0, 1));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.part"));
    }

    /// <summary>Streams more than it says, or says nothing: the cap applies to what arrives.</summary>
    sealed class EndlessContent : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            var chunk = new byte[1 << 20];
            for (var i = 0; i < 70; i++) await stream.WriteAsync(chunk);   // 70 MB
        }
        protected override bool TryComputeLength(out long length) { length = -1; return false; }
    }

    /// <summary>A stream that breaks after its first bytes, as a connection reset mid-download does.</summary>
    sealed class BrokenStream : MemoryStream
    {
        int reads;
        public BrokenStream() : base(new byte[4096]) { }
        public override int Read(Span<byte> buffer) => ++reads > 1 ? throw new IOException("Connection reset by peer") : base.Read(buffer);
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => new(Read(buffer.Span));
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => Task.FromResult(Read(buffer, offset, count));
    }

    /// <summary>An I/O failure while the sheet streams is a DatasheetException with its message, and leaves no
    /// file and no temp file.</summary>
    [Fact]
    public async Task Download_AnIoFailureMidStream_IsADatasheetException_AndLeavesNoFile()
    {
        var path = Path.Combine(_tmp, "cache", "CIP", "reset.pdf");
        using var http = new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BrokenStream()) }));
        var e = await Assert.ThrowsAsync<DatasheetException>(() =>
            Datasheet.DownloadAsync(http, new Uri("https://example.org/reset.pdf"), path, null, CancellationToken.None));
        Assert.Contains("Connection reset by peer", e.Message);
        Assert.False(File.Exists(path));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    /// <summary>A datasheet larger than BoundedFile.MaxBytes is refused like every other file, by the announced
    /// size first and while it streams otherwise; nothing is left in the cache.</summary>
    [Fact]
    public async Task Download_TooBig_IsRefused_AndLeavesNoFile()
    {
        var path = Path.Combine(_tmp, "cache", "CIP", "big.pdf");
        var announced = Ok([1, 2, 3]);
        announced.Content.Headers.ContentLength = BoundedFile.MaxBytes + 1;
        using (var http = new HttpClient(new FakeHandler(_ => announced)))
            await Assert.ThrowsAsync<DatasheetException>(() =>
                Datasheet.DownloadAsync(http, new Uri("https://example.org/big.pdf"), path, null, CancellationToken.None));
        using (var http = new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new EndlessContent() })))
            await Assert.ThrowsAsync<DatasheetException>(() =>
                Datasheet.DownloadAsync(http, new Uri("https://example.org/big.pdf"), path, null, CancellationToken.None));
        Assert.False(File.Exists(path));
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)) && Directory.GetFiles(Path.GetDirectoryName(path)!).Length > 0);
    }

    [Fact]
    public async Task Download_HttpError_SaysGrtsHttpError_AndLeavesNoFile()
    {
        using var http = new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        var path = Path.Combine(_tmp, "CIP", "x.pdf");
        var e = await Assert.ThrowsAsync<DatasheetException>(() =>
            Datasheet.DownloadAsync(http, new Uri("https://example.org/x.pdf"), path, null, CancellationToken.None));
        Assert.Equal("HTTP-Error 404", e.Message);
        Assert.False(File.Exists(path));
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)) && Directory.EnumerateFiles(Path.GetDirectoryName(path)!).Any());
    }

    [Fact]
    public async Task Download_ConnectionError_SaysConnectionError()
    {
        using var http = new HttpClient(new FakeHandler(_ => throw new HttpRequestException("no route")));
        var path = Path.Combine(_tmp, "x.pdf");
        var e = await Assert.ThrowsAsync<DatasheetException>(() =>
            Datasheet.DownloadAsync(http, new Uri("https://example.org/x.pdf"), path, null, CancellationToken.None));
        Assert.StartsWith("Connection error", e.Message);
        Assert.Contains("no route", e.Message);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Download_Cancelled_LeavesNoFile()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var http = new HttpClient(new FakeHandler(_ => Ok([1, 2, 3])));
        var path = Path.Combine(_tmp, "x.pdf");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Datasheet.DownloadAsync(http, new Uri("https://example.org/x.pdf"), path, null, cts.Token));
        Assert.False(File.Exists(path));
        Assert.Empty(Directory.GetFiles(_tmp));
    }
    string Grt(params string[] files)
    {
        var grt = Path.Combine(_tmp, "grt", "datasheet");
        foreach (var f in files)
        {
            var path = Path.Combine(grt, f);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, f);
        }
        return grt;
    }

    [Fact]
    public void ImportFolder_CopiesGrtsSheets_IntoTheStandardFolders()
    {
        var grt = Grt("CIP/7x64-en.pdf", "WildCat/.22 Spitfire.pdf", "SAAMI/booklet.PDF", "case.png", "WildCat/notes.txt");
        var root = Path.Combine(_tmp, "cache");

        Assert.Equal(4, Datasheet.ImportFolder(grt, root));

        Assert.Equal("CIP/7x64-en.pdf", File.ReadAllText(Datasheet.CachePath(root, "CIP", "7x64-en.pdf")));
        Assert.Equal("WildCat/.22 Spitfire.pdf", File.ReadAllText(Datasheet.CachePath(root, "WildCat", ".22 Spitfire.pdf")));
        Assert.True(File.Exists(Datasheet.CachePath(root, "SAAMI", "booklet.PDF")));
        Assert.True(File.Exists(Datasheet.CachePath(root, "", "case.png")));
        Assert.False(File.Exists(Datasheet.CachePath(root, "WildCat", "notes.txt")));   // not a datasheet
        Assert.Empty(Directory.EnumerateFiles(root, "*.part", SearchOption.AllDirectories));
    }

    [Fact]
    public void ImportFolder_KeepsASheetOfTheSameSize_AndReplacesAnother()
    {
        var grt = Grt("CIP/a.pdf", "CIP/b.pdf");
        var root = Path.Combine(_tmp, "cache");
        Directory.CreateDirectory(Path.Combine(root, "CIP"));
        File.WriteAllText(Datasheet.CachePath(root, "CIP", "a.pdf"), "same size");   // as long as "CIP/a.pdf"
        File.WriteAllText(Datasheet.CachePath(root, "CIP", "b.pdf"), "old");

        Assert.Equal(2, Datasheet.ImportFolder(grt, root));

        Assert.Equal("same size", File.ReadAllText(Datasheet.CachePath(root, "CIP", "a.pdf")));
        Assert.Equal("CIP/b.pdf", File.ReadAllText(Datasheet.CachePath(root, "CIP", "b.pdf")));
    }

    [Fact]
    public void ImportFolder_NoFolder_CopiesNothing()
    {
        var root = Path.Combine(_tmp, "cache");
        Assert.Equal(0, Datasheet.ImportFolder(Path.Combine(_tmp, "none"), root));
        Assert.False(Directory.Exists(root));
    }
}
