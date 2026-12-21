// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;

namespace Grt.Core;

/// <summary>Help ▸ Check for new version/update..'s file (GRT's update.info), written by
/// release.sh: a first line "GRTMultiPlatform &lt;version&gt; build &lt;n&gt;", a "======" line, then that release's
/// changelog. As in GRT the text is split on "======" and the version compared part by part on '.'.
/// <para>The first line may end with "moved &lt;https URL&gt;" (release.sh's UPDATE_MOVED_TO): the file now lives
/// there, and <see cref="FetchAsync"/> reads that one instead, one level only. Builds without this field read only the
/// first four words, so they ignore it and use this file's own version and text; keep both files current until those
/// builds are gone. <see cref="Moved"/> is null when the pointer is missing or not an absolute https
/// URL.</para></summary>
public sealed record UpdateInfo(string Version, string? Build, string Text, Uri? Moved = null)
{
    /// <summary>The most the check reads; the real file is a few hundred bytes.</summary>
    public const int MaxBytes = 64 * 1024;

    const string Separator = "======";

    /// <summary>Null unless the text starts with "GRTMultiPlatform &lt;version&gt;" (a sign-in or error page is not an
    /// update file).</summary>
    public static UpdateInfo? Parse(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        var cut = text.IndexOf(Separator, StringComparison.Ordinal);
        var head = (cut < 0 ? text : text[..cut]).Trim();
        var body = cut < 0 ? "" : text[(cut + Separator.Length)..].Trim();
        var words = head.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2 || !words[0].Equals(UserDb.AppName, StringComparison.OrdinalIgnoreCase)) return null;
        if (Parts(words[1]) == null) return null;
        var build = words.Length >= 4 && words[2].Equals("build", StringComparison.OrdinalIgnoreCase) ? words[3] : null;
        return new UpdateInfo(words[1], build, body, MovedTo(head, build == null ? 2 : 4));
    }

    /// <summary>"moved &lt;https URL&gt;" on the first line after the version (and build), else null.</summary>
    static Uri? MovedTo(string head, int from)
    {
        var line = head.Split('\n', 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        for (int i = from; i + 1 < line.Length; i++)
            if (line[i].Equals("moved", StringComparison.OrdinalIgnoreCase))
                return Uri.TryCreate(line[i + 1], UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps ? url : null;
        return null;
    }

    /// <summary>True when <paramref name="latest"/> is a higher version than <paramref name="current"/>; missing parts
    /// count as 0. False when either can't be read.</summary>
    public static bool IsNewer(string latest, string current)
    {
        if (Parts(latest) is not { } a || Parts(current) is not { } b) return false;
        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var x = i < a.Length ? a[i] : 0;
            var y = i < b.Length ? b[i] : 0;
            if (x != y) return x > y;
        }
        return false;
    }

    static long[]? Parts(string version)
    {
        var parts = version.Split('.');
        var numbers = new long[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!long.TryParse(parts[i], System.Globalization.NumberStyles.None, null, out numbers[i])) return null;
        return numbers;
    }

    /// <summary>The automatic check runs at most once a day (Unix seconds); a last check in the future (the clock went
    /// back) counts as due.</summary>
    public static bool IsDue(long? lastCheck, long now) =>
        lastCheck is not { } last || last > now || now - last >= 86_400;

    /// <summary>Reads the update file over HTTPS, at most <see cref="MaxBytes"/>. Throws UpdateCheckException for no
    /// connection, an HTTP error, a timeout or a file that isn't an update file. When the file has a
    /// <see cref="Moved"/> pointer, reads that file too (same rules, its own timeout) and returns it with its own
    /// pointer dropped, so a second "moved" is never followed; if that read fails, returns the first file.</summary>
    public static async Task<UpdateInfo> FetchAsync(HttpClient http, Uri url, CancellationToken ct)
    {
        var info = await FetchOneAsync(http, url, ct);
        if (info.Moved is not { } moved || moved == url) return info;
        try { return await FetchOneAsync(http, moved, ct) with { Moved = null }; }
        catch (UpdateCheckException) { return info; }   // the new place isn't up (yet): this file still holds the release
    }

    static async Task<UpdateInfo> FetchOneAsync(HttpClient http, Uri url, CancellationToken ct)
    {
        if (url.Scheme != Uri.UriSchemeHttps) throw new UpdateCheckException("not https: " + url);
        // HttpClient.Timeout only covers the headers; the body read gets the same limit here.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (http.Timeout != Timeout.InfiniteTimeSpan) cts.CancelAfter(http.Timeout);
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if (!response.IsSuccessStatusCode) throw new UpdateCheckException($"HTTP {(int)response.StatusCode}");
            await using var stream = await response.Content.ReadAsStreamAsync(cts.Token);
            var buffer = new byte[MaxBytes + 1];
            int read = 0, n;
            while (read < buffer.Length && (n = await stream.ReadAsync(buffer.AsMemory(read), cts.Token)) > 0) read += n;
            if (read > MaxBytes) throw new UpdateCheckException("the update file is too big");
            return Parse(Encoding.UTF8.GetString(buffer, 0, read)) ?? throw new UpdateCheckException("not an update file");
        }
        catch (Exception e) when (e is HttpRequestException or IOException
                                      || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new UpdateCheckException(e.Message, e);   // no connection, or HttpClient's timeout
        }
    }
}

/// <summary>The update file couldn't be read: GRT's "Can't gather update informations".</summary>
public sealed class UpdateCheckException(string message, Exception? inner = null) : Exception(message, inner);
