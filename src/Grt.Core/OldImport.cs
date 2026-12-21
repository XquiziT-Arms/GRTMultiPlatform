// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>Extras ▸ Import from your DB… used to be the only way to get a database, so users of an older version hold
/// an old imported copy in <c>&lt;user folder&gt;/Database</c>, which comes before the database that ships with GMP. At
/// start, before the database is opened, such a copy is moved aside once (renamed, never deleted). The import is gone
/// (GMP ships its own database), so only a copy made with Edit database (GordonsSide.EditedMarker) stays where it
/// is.</summary>
public static class OldImport
{
    /// <summary>The folder an old import is renamed to, beside it in the user folder (" 2", " 3"… when taken).</summary>
    public const string AsideName = "Database imported before 0.1.439";

    /// <summary>Moves the user folder's Database aside when it holds plain files, has no
    /// GordonsSide.EditedMarker (Edit database), and <paramref name="shippedFolder"/> holds plain files (null: no shipped database is used, as
    /// with <c>--db</c>). Returns the folder it now is, or null when nothing moved; a rename that fails (locked,
    /// permissions) leaves everything as it was. <paramref name="move"/> renames a folder (Directory.Move; tests).</summary>
    public static string? MoveAside(string userFolder, string? shippedFolder, Action<string, string>? move = null)
    {
        if (shippedFolder == null || !ReloadingDb.HasPlainFiles(shippedFolder)) return null;
        var plain = Path.GetFullPath(ReloadingDb.PlainFolder(userFolder));
        if (!ReloadingDb.HasPlainFiles(plain) || GordonsSide.WasEdited(plain)) return null;
        if (string.Equals(Path.TrimEndingDirectorySeparator(plain), Path.TrimEndingDirectorySeparator(Path.GetFullPath(shippedFolder)),
                OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
            return null;   // the user folder is the program's folder: that is the shipped database itself
        var parent = Path.GetDirectoryName(plain)!;
        var target = Path.Combine(parent, AsideName);
        for (var n = 2; Directory.Exists(target) || File.Exists(target); n++)
            target = Path.Combine(parent, $"{AsideName} {n}");
        try
        {
            (move ?? Directory.Move)(plain, target);
            return target;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
