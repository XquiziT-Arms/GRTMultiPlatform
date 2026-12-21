// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core.Report;

/// <summary>Pictures in the handbook (<c>help/en</c>): DokuWiki media ids such as <c>en:media::x.png</c>,
/// <c>media:icon:x.png</c> or <c>en:faq:media:x.png</c>, where every <c>:</c> (and <c>::</c>) is a folder step and a
/// leading language segment is dropped.</summary>
public static class HelpMedia
{
    /// <summary>The picture's file below <paramref name="root"/>, or null when the id is not a safe path or the file
    /// is missing.</summary>
    public static string? Resolve(string root, string name)
    {
        var segments = name.Trim().ToLowerInvariant().Split(':', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (segments.Count > 1 && segments[0].Length == 2) segments.RemoveAt(0);
        if (segments.Count == 0
            || segments.Any(s => s is "." or ".." || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || s.Contains('/') || s.Contains('\\')))
            return null;
        var path = Path.Combine([root, .. segments]);
        return File.Exists(path) ? path : null;
    }
}
