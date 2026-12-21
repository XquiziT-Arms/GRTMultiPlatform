// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>GRT's File → "Last opened..": the newest file first, ten at most, each once.</summary>
public static class RecentFiles
{
    public const int Max = 10;

    /// <summary>Paths compare as the platform's file system does: case-insensitive on Windows and macOS.</summary>
    public static readonly StringComparison PathComparison =
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static IReadOnlyList<string> Add(IReadOnlyList<string> list, string path)
    {
        var full = Path.GetFullPath(path);
        return [full, .. list.Where(p => !string.Equals(p, full, PathComparison)).Take(Max - 1)];
    }

    public static IReadOnlyList<string> Remove(IReadOnlyList<string> list, string path)
    {
        var full = Path.GetFullPath(path);
        return list.Where(p => !string.Equals(p, full, PathComparison)).ToList();
    }
}
