// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Net;
using Grt.App.Services;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A datasheet link to a picture on Google Drive (".../view?usp=sharing") opens in
/// the browser; GMP used to save Drive's web page as view.pdf and open that.</summary>
public sealed class Issue277Tests : IDisposable
{
    const string Drive = "https://drive.google.com/file/d/1rAd9/view?usp=sharing";
    const string Page = "﻿\n<!DOCTYPE html><html><body>a viewer</body></html>";

    readonly string _tmp = Directory.CreateTempSubdirectory("grt277-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly List<string> _opened = new();
    int _requests;

    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    sealed class Handler(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer());
    }

    DatasheetViewer Viewer(string body) => new(_dialogs, _tmp, Path.Combine(_tmp, "app"), new Handler(() =>
    {
        _requests++;
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
    }))
    {
        Open = p => { _opened.Add(p); return true; },
    };

    string Cached(string name, string text)
    {
        var path = Path.Combine(_tmp, "WildCat", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    [Theory]
    [InlineData(Drive)]
    [InlineData("https://drive.google.com/open?id=1rAd9")]
    [InlineData("https://example.org/drawings/277-wolverine")]
    public async Task LinkThatNamesNoFileType_OpensInTheBrowser(string link)
    {
        await Viewer(Page).ShowAsync(link, "WildCat");
        Assert.Equal([link], _opened);
        Assert.Equal(0, _requests);
        Assert.Empty(_dialogs.Errors);
    }

    /// <summary>Every Drive link ends in "view", so a kept view.pdf may be another caliber's, or Drive's page.</summary>
    [Theory]
    [InlineData(Page)]
    [InlineData("%PDF another caliber's")]
    public async Task AViewPdfKeptByAnOlderVersion_IsNotShown(string kept)
    {
        Cached("view.pdf", kept);
        await Viewer(Page).ShowAsync(Drive, "WildCat");
        Assert.Equal([Drive], _opened);
    }

    [Fact]
    public async Task LinkWithoutAFileType_StillOpensTheSheetAlreadyInTheFolder()   // GRT keeps it as <name>.pdf
    {
        var path = Cached("7x64.pdf", "%PDF");
        await Viewer(Page).ShowAsync("https://example.org/sheets/7x64", "WildCat");
        Assert.Equal([path], _opened);
    }

    /// <summary>Dropbox and GitHub links end in the file's name but answer with a page that shows it.</summary>
    [Fact]
    public async Task PictureLinkThatAnswersWithAWebPage_OpensInTheBrowser_AndKeepsNoFile()
    {
        const string link = "https://example.org/s/abc/277.png?dl=0";
        await Viewer(Page).ShowAsync(link, "WildCat");
        Assert.Equal([link], _opened);
        Assert.Equal(1, _requests);
        Assert.Empty(Directory.GetFiles(Path.Combine(_tmp, "WildCat")));
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task AWebPageKeptAsASheet_IsDownloadedAgain()
    {
        var path = Cached("7x64.pdf", Page);
        await Viewer("%PDF-1.4").ShowAsync("https://example.org/7x64.pdf", "WildCat");
        Assert.Equal([path], _opened);
        Assert.Equal("%PDF-1.4", File.ReadAllText(path));
    }

    [Theory]
    [InlineData("png")]
    [InlineData("jpg")]
    [InlineData("jfif")]
    [InlineData("gif")]
    [InlineData("bmp")]
    [InlineData("webp")]
    [InlineData("tif")]
    [InlineData("TIFF")]
    public async Task PictureLink_IsKeptAndOpenedAsThatPicture(string type)
    {
        await Viewer("picture").ShowAsync("https://example.org/277." + type, "WildCat");
        Assert.Equal([Path.Combine(_tmp, "WildCat", "277." + type)], _opened);
        Assert.Equal("picture", File.ReadAllText(_opened[0]));
    }
}
