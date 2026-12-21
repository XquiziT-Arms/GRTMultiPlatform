// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.App.Services;

/// <summary>Names suggested in a save dialog: the characters Windows and macOS reject become '-'; spaces, periods and
/// brackets stay as written.</summary>
public static class SafeFileName
{
    static readonly HashSet<char> Bad = [.. Path.GetInvalidFileNameChars(), '/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    /// <summary><paramref name="name"/> made safe; <paramref name="fallback"/> when nothing usable is left.</summary>
    public static string Of(string? name, string fallback)
    {
        var s = new string((name ?? "").Select(c => Bad.Contains(c) || char.IsControl(c) ? '-' : c).ToArray()).Trim();
        return s.Length == 0 || s.All(c => c == '.') ? fallback : s;
    }
}
