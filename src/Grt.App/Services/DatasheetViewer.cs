// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;

namespace Grt.App.Services;

/// <summary>Shows a caliber's datasheet as GRT's ShowDatasheet does: from the per-user cache
/// &lt;cache&gt;/&lt;standard&gt;/&lt;file&gt; or the app's own datasheet folder (where GRT's can be copied: its SAAMI
/// booklets and some wildcats have only a file name, no link), else downloaded from its CIP link into the cache with a
/// progress window, then opened in the system's viewer. A link to a web page (Google Drive's picture view) opens
/// in the browser. Used by Load Data ▸ Show caliber datasheet, the toolbar PDF button and the database
/// window's datasheet button.</summary>
public sealed class DatasheetViewer
{
    readonly IDialogs _dialogs;
    readonly HttpClient _http;

    public DatasheetViewer(IDialogs dialogs, string cacheRoot, string? appRoot = null, HttpMessageHandler? handler = null)
    {
        _dialogs = dialogs;
        CacheRoot = cacheRoot;
        AppRoot = appRoot;
        _http = handler == null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(60);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserDb.AppName);
    }

    public string CacheRoot { get; }

    /// <summary>The datasheet folder next to the app (GRT keeps its own beside its exe), or null.</summary>
    public string? AppRoot { get; }

    /// <summary>Opens a file or link in the system's default app; false when nothing could open it. Tests swap it.</summary>
    public Func<string, bool> Open { get; init; } = SystemOpener.Open;

    /// <summary>The app's viewer, set at start (the database windows use it).</summary>
    public static DatasheetViewer? Shared { get; set; }

    /// <summary>True when <paramref name="cippdf"/> names a datasheet (GRT does nothing for an empty one).</summary>
    public static bool Has(string? cippdf) => Datasheet.Resolve(cippdf) != null;

    public async Task ShowAsync(string? cippdf, string? standard)
    {
        if (Datasheet.Resolve(cippdf) is not { } source) return;
        if (source.FileName.Length == 0)
        {
            await OpenAsync(source.Url!.AbsoluteUri, source.Url.AbsoluteUri);
            return;
        }
        var path = Datasheet.CachePath(CacheRoot, standard, source.FileName);
        var local = AppRoot == null ? null : Datasheet.CachePath(AppRoot, standard, source.FileName);
        if (!IsKept(path, source) && local != null && IsKept(local, source)) path = local;
        if (!IsKept(path, source))
        {
            if (source.Url is not { } url)
            {
                var folders = local == null ? path : path + "\n" + local;
                await _dialogs.ShowErrorAsync(Strings.Format("Datasheet_NotFound", source.FileName, folders));
                return;
            }
            if (source.IsUntyped)
            {
                await OpenAsync(url.AbsoluteUri, url.AbsoluteUri);
                return;
            }
            var webPage = false;
            try
            {
                if (!await _dialogs.RunWithProgressAsync(Strings.Get("Datasheet_DownloadTitle"),
                        Strings.Format("Datasheet_Downloading", source.FileName),
                        (progress, ct) => Datasheet.DownloadAsync(_http, url, path, progress, ct)))
                    return;
                webPage = Datasheet.IsWebPage(path);
                if (webPage) File.Delete(path);
            }
            catch (Exception e) when (e is DatasheetException or IOException or UnauthorizedAccessException)
            {
                await _dialogs.ShowErrorAsync(Strings.Format("Datasheet_DownloadFailed", source.FileName, url, e.Message));
                return;
            }
            if (webPage)
            {
                await OpenAsync(url.AbsoluteUri, url.AbsoluteUri);
                return;
            }
        }
        await OpenAsync(path, source.FileName);
    }

    /// <summary>The sheet is already there. Of a link, not when older versions kept a web page under its name, or
    /// when the name can't tell its sheet from another's ("uc?export=download&amp;id=…").</summary>
    static bool IsKept(string path, DatasheetSource source)
    {
        if (!File.Exists(path)) return false;
        if (source.Url is not { } url) return true;
        if (source.IsUntyped && url.Query.Length > 0) return false;
        try { return !Datasheet.IsWebPage(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }   // in use: the viewer may still open it
    }

    async Task OpenAsync(string target, string name)
    {
        if (!Open(target)) await _dialogs.ShowErrorAsync(Strings.Format("Datasheet_OpenFailed", name));
    }
}
