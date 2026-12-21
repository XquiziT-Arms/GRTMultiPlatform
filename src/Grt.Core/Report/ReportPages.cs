// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;

namespace Grt.Core.Report;

/// <summary>GRT's report pages, <c>doku/&lt;lang&gt;/&lt;ns&gt;/&lt;page&gt;.txt</c>, with DokuWiki ids
/// (<c>report:default-full</c>): lowercase, spaces → <c>_</c>, a leading language segment dropped. Pages missing
/// in the UI language come from <c>en</c>. The user's edited copies (<paramref name="userRoot"/>, same layout) come
/// before the shipped pages of the same language. The start page is a load's report-template note, if it has one.</summary>
public sealed class ReportPages(string root, string language, string? userRoot = null)
{
    public const string StartId = "report:start";
    /// <summary>The id the report-template note is shown under.</summary>
    public const string CustomId = "custom-report";

    /// <summary>The pages shipped next to the app (<c>doku/</c>), in the UI language, with the user's edited copies in
    /// GRTMultiPlatform's user folder (<c>doku/</c> there).</summary>
    public static ReportPages Default() =>
        new(Path.Combine(AppContext.BaseDirectory, "doku"), CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
            Path.Combine(UserDb.DefaultFolder(), "doku"));

    public string Normalize(string id)
    {
        var s = id.Trim().ToLowerInvariant().Replace(' ', '_').TrimStart(':');
        var parts = s.Split(':');
        if (parts.Length > 1 && parts[0].Length == 2 && Directory.Exists(Path.Combine(root, parts[0])))
            s = string.Join(':', parts[1..]);
        return s;
    }

    /// <summary>A link target from the page <paramref name="currentId"/>: without a namespace it is a sibling; with
    /// one (a language prefix counts: <c>en:syntax</c>) it is absolute.</summary>
    public string Resolve(string id, string currentId)
    {
        var n = Normalize(id);
        if (id.Contains(':')) return n;
        int ns = currentId.LastIndexOf(':');
        return ns < 0 ? n : currentId[..ns] + ":" + n;
    }

    /// <summary>The page text, or null when it is missing or unreadable.</summary>
    public string? Read(string id)
    {
        if (RelativePath(id) is not { } file) return null;
        string[] roots = userRoot == null ? [root] : [userRoot, root];
        foreach (var lang in new[] { language, "en" }.Distinct())
            foreach (var r in roots)
            {
                try
                {
                    var path = Path.Combine(r, lang, file);
                    if (File.Exists(path)) return File.ReadAllText(path);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        return null;
    }

    /// <summary>Every page id there is in the UI language or in <c>en</c> (shipped pages and the user's copies), sorted;
    /// the ones <see cref="Read"/> can open (the help search).</summary>
    public IReadOnlyList<string> Ids()
    {
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        string[] roots = userRoot == null ? [root] : [userRoot, root];
        foreach (var lang in new[] { language, "en" }.Distinct())
            foreach (var r in roots)
            {
                var dir = Path.Combine(r, lang);
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (var file in Directory.EnumerateFiles(dir, "*.txt", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(dir, file);
                        ids.Add(Normalize(string.Join(':', rel[..^4].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))));
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        return [.. ids];
    }

    /// <summary>Saves the user's copy of the page (UI language), through AtomicFile: a failed write leaves an earlier
    /// copy as it was.</summary>
    public void Write(string id, string text)
    {
        var path = UserPath(id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        AtomicFile.WriteAllText(path, text, new UTF8Encoding(false));
    }

    /// <summary>Deletes the user's copy (UI language), so the shipped page shows again.</summary>
    public void Restore(string id)
    {
        if (IsEdited(id)) File.Delete(UserPath(id));
    }

    /// <summary>True when the user has a copy of the page in the UI language.</summary>
    public bool IsEdited(string id) =>
        userRoot != null && RelativePath(id) is { } file && File.Exists(Path.Combine(userRoot, language, file));

    /// <summary>The page's file below a language folder, or null for an id that is not a safe path.</summary>
    string? RelativePath(string id)
    {
        var segments = Normalize(id).Split(':');
        if (segments.Any(s => s.Length == 0 || s == ".." || s == "." || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            return null;
        return Path.Combine(segments) + ".txt";
    }

    string UserPath(string id) =>
        userRoot == null ? throw new InvalidOperationException("report pages have no user folder")
        : RelativePath(id) is { } file ? Path.Combine(userRoot, language, file)
        : throw new InvalidOperationException($"not a page id: {id}");

    public static string StartPage(IEnumerable<AppendixTab> tabs) => TemplateText(tabs) != null ? CustomId : StartId;

    /// <summary>The first report-template note's text (GRT: <c>reporttemplate="true"</c>).</summary>
    public static string? TemplateText(IEnumerable<AppendixTab> tabs) =>
        tabs.OfType<NoteTab>().FirstOrDefault(n => n.ReportTemplate)?.Text;

    /// <summary>The appendix position of the note <see cref="TemplateText"/> reads, or null when there is none.</summary>
    public static int? TemplatePosition(IEnumerable<AppendixTab> tabs) =>
        tabs.OfType<NoteTab>().FirstOrDefault(n => n.ReportTemplate)?.Position;
}
