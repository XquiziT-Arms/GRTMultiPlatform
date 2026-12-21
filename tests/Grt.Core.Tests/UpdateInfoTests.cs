// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Net;
using System.Text;
using Xunit;

namespace Grt.Core.Tests;

public class UpdateInfoTests
{
    const string Sample = "GRTMultiPlatform 0.1.48 build 1010\n======\n- FX Chronograph import\n- Update check\n";

    [Fact]
    public void Parse_ReadsVersionBuildAndText()
    {
        var info = UpdateInfo.Parse(Sample)!;
        Assert.Equal("0.1.48", info.Version);
        Assert.Equal("1010", info.Build);
        Assert.Equal("- FX Chronograph import\n- Update check", info.Text);
    }

    [Fact]
    public void Parse_WindowsLineEndsAndSpaces()
    {
        var info = UpdateInfo.Parse("\r\n  grtmultiplatform 0.2.0 \r\n======\r\nline one\r\nline two\r\n")!;
        Assert.Equal("0.2.0", info.Version);
        Assert.Null(info.Build);
        Assert.Equal("line one\nline two", info.Text);
    }

    [Fact]
    public void Parse_NoTextAfterTheVersion()
    {
        var info = UpdateInfo.Parse("GRTMultiPlatform 0.1.48 build 1010")!;
        Assert.Equal("0.1.48", info.Version);
        Assert.Equal("", info.Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<!doctype html><html>Sign in</html>")]   // Drive's sign-in page when the file isn't link-readable
    [InlineData("GRT 1.2.3\n======\n")]
    [InlineData("GRTMultiPlatform\n======\n")]
    [InlineData("GRTMultiPlatform 0.1.x\n======\n")]
    [InlineData("GRTMultiPlatform 1..2\n======\n")]
    public void Parse_NotAnUpdateFile_IsNull(string text) => Assert.Null(UpdateInfo.Parse(text));

    const string MovedLine = "GRTMultiPlatform 0.1.48 build 1010 moved https://new.example/gmp/update.info\n======\n- FX Chronograph import\n";

    [Fact]
    public void Parse_Moved_ReadsTheHttpsUrl()
    {
        var info = UpdateInfo.Parse(MovedLine)!;
        Assert.Equal("0.1.48", info.Version);
        Assert.Equal("1010", info.Build);
        Assert.Equal("- FX Chronograph import", info.Text);
        Assert.Equal(new Uri("https://new.example/gmp/update.info"), info.Moved);
        Assert.Null(UpdateInfo.Parse(Sample)!.Moved);
        Assert.Equal(new Uri("https://n.example/u"), UpdateInfo.Parse("GRTMultiPlatform 0.2.0 MOVED https://n.example/u")!.Moved);
    }

    [Theory]
    [InlineData("GRTMultiPlatform 0.1.48 build 1010 moved http://new.example/u\n======\n")]    // not https
    [InlineData("GRTMultiPlatform 0.1.48 build 1010 moved ftp://new.example/u\n======\n")]
    [InlineData("GRTMultiPlatform 0.1.48 build 1010 moved /gmp/update.info\n======\n")]       // not absolute
    [InlineData("GRTMultiPlatform 0.1.48 build 1010 moved\n======\n")]                         // no URL
    [InlineData("GRTMultiPlatform 0.1.48 build 1010\nmoved https://new.example/u\n======\n")] // not on the first line
    [InlineData("GRTMultiPlatform 0.1.48 build 1010\n======\n- moved https://new.example/u\n")] // in the changelog
    public void Parse_Moved_IgnoredUnlessAnHttpsUrlOnTheFirstLine(string text)
    {
        var info = UpdateInfo.Parse(text)!;
        Assert.Equal("0.1.48", info.Version);
        Assert.Equal("1010", info.Build);
        Assert.Null(info.Moved);
    }

    /// <summary>UpdateInfo.Parse as older builds have it, word for word apart from the return type: what they run on
    /// the file.</summary>
    static (string Version, string? Build, string Text)? ShippedParse(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        var cut = text.IndexOf("======", StringComparison.Ordinal);
        var head = (cut < 0 ? text : text[..cut]).Trim();
        var body = cut < 0 ? "" : text[(cut + "======".Length)..].Trim();
        var words = head.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2 || !words[0].Equals("GRTMultiPlatform", StringComparison.OrdinalIgnoreCase)) return null;
        if (!words[1].Split('.').All(p => long.TryParse(p, System.Globalization.NumberStyles.None, null, out _))) return null;
        var build = words.Length >= 4 && words[2].Equals("build", StringComparison.OrdinalIgnoreCase) ? words[3] : null;
        return (words[1], build, body);
    }

    [Theory]
    [InlineData(MovedLine)]
    [InlineData("GRTMultiPlatform 0.1.48 build 1010 moved https://new.example/u\r\n======\r\nline one\r\nline two\r\n")]
    [InlineData("GRTMultiPlatform 0.1.48 build 1010 moved http://not-https.example/u\n======\n- x\n")]
    public void Parse_Moved_OldBuildsReadTheSameVersionBuildAndText(string text)
    {
        var old = ShippedParse(text);
        Assert.NotNull(old);
        Assert.Equal("1010", old.Value.Build);
        var info = UpdateInfo.Parse(text)!;
        Assert.Equal((info.Version, info.Build, info.Text), old.Value);
        // and the same as the file without the pointer
        Assert.Equal(ShippedParse(System.Text.RegularExpressions.Regex.Replace(text, @" moved \S+", "")), old);
    }

    [Theory]
    [InlineData("0.1.48", "0.1.47", true)]
    [InlineData("0.1.100", "0.1.99", true)]   // part by part, not as text
    [InlineData("0.2", "0.1.99", true)]
    [InlineData("0.1.47.1", "0.1.47", true)]
    [InlineData("0.1.47", "0.1.47", false)]
    [InlineData("0.1.47.0", "0.1.47", false)]
    [InlineData("0.1.46", "0.1.47", false)]
    [InlineData("1.0", "0.9.9", true)]
    public void IsNewer_ComparesPartByPart(string latest, string current, bool newer) =>
        Assert.Equal(newer, UpdateInfo.IsNewer(latest, current));

    [Fact]
    public void IsNewer_UnreadableCurrentVersion_IsFalse() => Assert.False(UpdateInfo.IsNewer("0.1.48", "?"));

    // times in Unix seconds
    [Theory]
    [InlineData(null, true)]                      // never checked
    [InlineData(10_000_000L - 86_400, true)]      // a day ago
    [InlineData(10_000_000L - 86_399, false)]     // less than a day ago
    [InlineData(10_000_000L + 3_600, true)]       // in the future (the clock went back): check again
    public void IsDue_OnceADay(long? last, bool due) => Assert.Equal(due, UpdateInfo.IsDue(last, 10_000_000L));

    sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public Uri? Asked;
        public readonly List<Uri> AskedAll = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked = request.RequestUri;
            AskedAll.Add(request.RequestUri!);
            return Task.FromResult(answer(request));
        }
    }

    static HttpResponseMessage Text(string text, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(text)) };

    [Fact]
    public async Task FetchAsync_ReadsTheFile()
    {
        var handler = new Handler(_ => Text(Sample));
        var info = await UpdateInfo.FetchAsync(new HttpClient(handler), new Uri("https://example.test/u"), TestContext.Current.CancellationToken);
        Assert.Equal("0.1.48", info.Version);
        Assert.Equal(new Uri("https://example.test/u"), handler.Asked);
    }

    [Fact]
    public async Task FetchAsync_HttpError_Throws() =>
        await Assert.ThrowsAsync<UpdateCheckException>(() =>
            UpdateInfo.FetchAsync(new HttpClient(new Handler(_ => Text("", HttpStatusCode.NotFound))), new Uri("https://example.test/u"), TestContext.Current.CancellationToken));

    [Fact]
    public async Task FetchAsync_SignInPage_Throws() =>
        await Assert.ThrowsAsync<UpdateCheckException>(() =>
            UpdateInfo.FetchAsync(new HttpClient(new Handler(_ => Text("<html>Sign in</html>"))), new Uri("https://example.test/u"), TestContext.Current.CancellationToken));

    [Fact]
    public async Task FetchAsync_MoreThan64KB_Throws() =>
        await Assert.ThrowsAsync<UpdateCheckException>(() =>
            UpdateInfo.FetchAsync(new HttpClient(new Handler(_ => Text(Sample + new string('x', UpdateInfo.MaxBytes)))),
                new Uri("https://example.test/u"), TestContext.Current.CancellationToken));

    [Fact]
    public async Task FetchAsync_NotHttps_Throws() =>
        await Assert.ThrowsAsync<UpdateCheckException>(() =>
            UpdateInfo.FetchAsync(new HttpClient(new Handler(_ => Text(Sample))), new Uri("http://example.test/u"), TestContext.Current.CancellationToken));

    [Fact]
    public async Task FetchAsync_NoConnection_Throws() =>
        await Assert.ThrowsAsync<UpdateCheckException>(() =>
            UpdateInfo.FetchAsync(new HttpClient(new Handler(_ => throw new HttpRequestException("offline"))),
                new Uri("https://example.test/u"), TestContext.Current.CancellationToken));

    static readonly Uri Old = new("https://old.example/update.info"), New = new("https://new.example/update.info");
    const string OldFile = "GRTMultiPlatform 0.1.48 build 1010 moved https://new.example/update.info\n======\n- old place\n";

    [Fact]
    public async Task FetchAsync_Moved_ReadsTheNewPlaceOneLevelOnly()
    {
        var handler = new Handler(r => Text(r.RequestUri == Old ? OldFile
            : "GRTMultiPlatform 0.1.49 build 1020 moved https://third.example/update.info\n======\n- new place\n"));
        var info = await UpdateInfo.FetchAsync(new HttpClient(handler), Old, TestContext.Current.CancellationToken);
        Assert.Equal(("0.1.49", "1020", "- new place"), (info.Version, info.Build, info.Text));
        Assert.Null(info.Moved);                        // the second "moved" is dropped, never read
        Assert.Equal([Old, New], handler.AskedAll);
    }

    public static TheoryData<string, Func<HttpResponseMessage>> NewPlaceFailures => new()
    {
        { "HTTP error", () => Text("", HttpStatusCode.NotFound) },
        { "sign-in page", () => Text("<html>Sign in</html>") },
        { "too big", () => Text(Sample + new string('x', UpdateInfo.MaxBytes)) },
        { "no connection", () => throw new HttpRequestException("offline") },
    };

    [Theory]
    [MemberData(nameof(NewPlaceFailures))]
    public async Task FetchAsync_Moved_NewPlaceFails_UsesTheFirstFile(string why, Func<HttpResponseMessage> newPlace)
    {
        _ = why;
        var handler = new Handler(r => r.RequestUri == Old ? Text(OldFile) : newPlace());
        var info = await UpdateInfo.FetchAsync(new HttpClient(handler), Old, TestContext.Current.CancellationToken);
        Assert.Equal(("0.1.48", "1010", "- old place"), (info.Version, info.Build, info.Text));
        Assert.Equal([Old, New], handler.AskedAll);
    }

    [Fact]
    public async Task FetchAsync_Moved_NewPlaceStalls_TimesOutAndUsesTheFirstFile()
    {
        var http = new HttpClient(new Handler(r => r.RequestUri == Old ? Text(OldFile)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StalledContent() })) { Timeout = TimeSpan.FromMilliseconds(200) };
        var fetch = UpdateInfo.FetchAsync(http, Old, TestContext.Current.CancellationToken);
        Assert.Same(fetch, await Task.WhenAny(fetch, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)));
        Assert.Equal("0.1.48", (await fetch).Version);
    }

    [Fact]
    public async Task FetchAsync_Moved_ToItself_ReadsOnce()
    {
        var handler = new Handler(_ => Text("GRTMultiPlatform 0.1.48 build 1010 moved https://old.example/update.info\n======\n"));
        await UpdateInfo.FetchAsync(new HttpClient(handler), Old, TestContext.Current.CancellationToken);
        Assert.Equal([Old], handler.AskedAll);
    }

    [Fact]
    public async Task FetchAsync_Moved_CancelledByTheCaller_Throws()
    {
        using var cts = new CancellationTokenSource();
        var handler = new Handler(r =>
        {
            if (r.RequestUri == Old) return Text(OldFile);
            cts.Cancel();
            throw new TaskCanceledException();
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => UpdateInfo.FetchAsync(new HttpClient(handler), Old, cts.Token));
    }

    /// <summary>Headers arrive, then the body never does.</summary>
    sealed class StalledContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context) =>
            throw new NotSupportedException();
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new StalledStream());
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
    }

    sealed class StalledStream : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        { await Task.Delay(Timeout.Infinite, ct); return 0; }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task FetchAsync_StalledBody_TimesOut()
    {
        var http = new HttpClient(new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StalledContent() }))
            { Timeout = TimeSpan.FromMilliseconds(200) };
        var fetch = UpdateInfo.FetchAsync(http, new Uri("https://example.test/u"), TestContext.Current.CancellationToken);
        var done = await Task.WhenAny(fetch, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Same(fetch, done);
        await Assert.ThrowsAsync<UpdateCheckException>(() => fetch);
    }
}
