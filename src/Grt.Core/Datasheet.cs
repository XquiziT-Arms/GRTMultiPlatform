// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>Where a caliber's datasheet comes from: the web link (null for a plain local file name) and the file name
/// it is kept under ("" when the link has none: GRT then opens the link itself).</summary>
public sealed record DatasheetSource(Uri? Url, string FileName)
{
    /// <summary>The link's name says no file type (Google Drive's ".../view?usp=sharing"), so it is shown in the
    /// browser instead of being downloaded as a ".pdf" it may not be.</summary>
    public bool IsUntyped { get; init; }
}

/// <summary>A datasheet download that failed, with GRT's DownloadWin text ("HTTP-Error n", "Connection error …").</summary>
public sealed class DatasheetException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Load Data ▸ Show caliber datasheet (GRT's Caliber.GetDatasheetURL and ShowDatasheet): the
/// caliber's cippdf as a link and file name, the cache path &lt;cache&gt;/&lt;standard&gt;/&lt;file&gt; and the download.
/// The cache is per user (GRT keeps it beside the exe, which is read-only once installed).</summary>
public static class Datasheet
{
    /// <summary>GRT's types, and the other common pictures.</summary>
    static readonly string[] Extensions = ["pdf", "jpg", "jpe", "jpeg", "png", "bmp", "gif", "jfif", "webp", "tif", "tiff"];

    /// <summary>GRT's GetDatasheetURL: empty → null (nothing to show). With "://" a web link (http/https only; other
    /// schemes → null) whose file name is the last '/' part without its "?…" and "=…" parts, ".pdf" appended (and
    /// <see cref="DatasheetSource.IsUntyped"/> set) unless it ends in one of <see cref="Extensions"/>. Without "://" a
    /// local file name (folders stripped).</summary>
    public static DatasheetSource? Resolve(string? cippdf)
    {
        var text = (cippdf ?? "").Trim();
        if (text.Length == 0) return null;
        if (!text.Contains("://", StringComparison.Ordinal))
            return Safe(text.Replace('\\', '/').Split('/')[^1]) is { Length: > 0 } local ? new(null, local) : null;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
            return null;
        var name = text.Split('/')[^1];
        foreach (var cut in new[] { '?', '#', '=' })
            if (name.IndexOf(cut) is >= 0 and var at) name = name[..at];
        name = Safe(Uri.UnescapeDataString(name));
        var untyped = name.Length > 0 && !Extensions.Contains(Path.GetExtension(name).TrimStart('.').ToLowerInvariant());
        if (untyped) name += ".pdf";
        return new(url, name) { IsUntyped = untyped };
    }

    /// <summary>The file is a web page, not a sheet: a share link (Dropbox, GitHub) answers with the page that
    /// shows the picture. No PDF or picture type above starts with '&lt;'.</summary>
    public static bool IsWebPage(string path)
    {
        using var reader = new StreamReader(path);   // skips a byte order mark
        int c;
        do c = reader.Read(); while (c >= 0 && char.IsWhiteSpace((char)c));
        return c == '<';
    }

    /// <summary>&lt;root&gt;/&lt;standard&gt;/&lt;file&gt;; an empty standard puts the file in the root.</summary>
    public static string CachePath(string root, string? standard, string fileName) =>
        Path.Combine(root, Safe((standard ?? "").Trim()), fileName);   // Combine skips an empty part

    /// <summary>The datasheet folder in GRTMultiPlatform's per-user folder.</summary>
    public static string DefaultCacheRoot() => Path.Combine(UserDb.DefaultFolder(), "datasheet");

    /// <summary>Edit database's copy from GRT's .db: copies GRT's datasheet folder (the one beside its exe and database) into
    /// <paramref name="root"/>, its files and its standard subfolders (CIP, SAAMI, WildCat, …) as GRT keeps them. Only
    /// datasheets (pdf and the picture types above, at most <see cref="BoundedFile.MaxBytes"/>) are copied; one already
    /// there with the same size is kept. A file or folder that can't be read or written is skipped. Returns how many of
    /// the folder's datasheets are in <paramref name="root"/> afterwards; 0 when there is no such folder.</summary>
    public static int ImportFolder(string source, string root)
    {
        if (!Directory.Exists(source)) return 0;
        var count = 0;
        foreach (var dir in new[] { source }.Concat(Folders(source)))
        {
            var standard = dir == source ? "" : Path.GetFileName(dir);
            foreach (var file in Files(dir))
                if (Copy(file, CachePath(root, standard, Safe(Path.GetFileName(file))))) count++;
        }
        return count;
    }

    static IEnumerable<string> Folders(string dir)
    {
        try { return Directory.GetDirectories(dir).Where(d => new DirectoryInfo(d).LinkTarget == null); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    static IEnumerable<string> Files(string dir)
    {
        try { return Directory.GetFiles(dir).Where(f => Extensions.Contains(Path.GetExtension(f).TrimStart('.').ToLowerInvariant())); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    static bool Copy(string file, string target)
    {
        var part = PartOf(target);
        try
        {
            var from = new FileInfo(file);
            if (from.LinkTarget != null || from.Length > BoundedFile.MaxBytes) return false;
            if (new FileInfo(target) is { Exists: true } have && have.Length == from.Length) return true;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, part, overwrite: true);
            File.Move(part, target, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(part); }
            catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }

    /// <summary>A temp name of its own beside <paramref name="path"/>, so two copies or downloads of the same sheet never
    /// write into each other's file.</summary>
    static string PartOf(string path) => path + "." + Guid.NewGuid().ToString("N") + ".part";

    /// <summary>One path part: no folder separators or invalid characters, and never "." or "..".</summary>
    public static string Safe(string part)
    {
        var bad = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var s = new string(part.Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim();
        return s is "." or ".." ? "_" : s;
    }

    /// <summary>Downloads <paramref name="url"/> to <paramref name="path"/> (folders created), reporting 0…1 when the
    /// size is known. The file appears only when complete; a failure throws DatasheetException and a cancel
    /// OperationCanceledException, both leaving no file. More than <see cref="BoundedFile.MaxBytes"/> (announced, or
    /// as it arrives) is refused like any other oversized file.</summary>
    static readonly string TooBig = $"The file is larger than {BoundedFile.MaxBytes >> 20} MB; not downloaded.";

    public static async Task DownloadAsync(HttpClient http, Uri url, string path, IProgress<double>? progress, CancellationToken ct)
    {
        var part = PartOf(path);
        try
        {
            ct.ThrowIfCancellationRequested();
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) throw new DatasheetException($"HTTP-Error {(int)response.StatusCode}");
            var total = response.Content.Headers.ContentLength;
            if (total > BoundedFile.MaxBytes) throw new DatasheetException(TooBig);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using (var source = await response.Content.ReadAsStreamAsync(ct))
            await using (var target = File.Create(part))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    if (done > BoundedFile.MaxBytes) throw new DatasheetException(TooBig);
                    if (total > 0) progress?.Report(Math.Min(1, (double)done / total.Value));
                }
            }
            File.Move(part, path, overwrite: true);
            progress?.Report(1);
        }
        catch (HttpRequestException e)
        {
            throw new DatasheetException($"Connection error: {e.Message}", e);
        }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested)   // HttpClient's timeout
        {
            throw new DatasheetException($"Connection error: {e.Message}", e);
        }
        catch (IOException e) when (!ct.IsCancellationRequested)   // a reset mid-read, a full disk
        {
            throw new DatasheetException(e.Message, e);
        }
        finally
        {
            try { if (File.Exists(part)) File.Delete(part); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
