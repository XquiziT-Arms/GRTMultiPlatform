// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.Json;

namespace Grt.Core;

/// <summary>What to ask at start, before any user file is read (<see cref="PortableStart.Plan"/>).</summary>
public enum PortableAsk
{
    None,
    /// <summary>An empty UserData folder: copy the installed data (<see cref="PortablePlan.From"/>) into it?</summary>
    CopyLocal,
    /// <summary>An earlier GMP folder (<see cref="PortablePlan.From"/>) has portable data: copy it here?</summary>
    CarryOver,
    /// <summary>The very first start: keep the data on this computer, or portable next to the app?</summary>
    ChooseMode,
}

public sealed record PortablePlan(PortableAsk Ask, string? From = null);

/// <summary>Portable mode's start-up help: a new empty UserData folder gets the installed
/// data, a newly unzipped GMP finds the UserData + loads of an earlier copy beside it (GRT's users copied those by
/// hand), and the first start asks Local or Portable. Only reads the other folders; never overwrites a file.</summary>
public static class PortableStart
{
    const string DbFile = "GordonsReloadingTool.db";
    public const string SessionFile = "session.json", LoadsFolder = "Loads";

    /// <summary>In the installed folder: GMP folders whose questions were answered "no", one path a line.</summary>
    public const string DeclinedFile = "portable-declined.txt";

    /// <summary>What to ask for the GMP folder <paramref name="appDir"/> (AppArgs.DataDir), with
    /// <paramref name="localFolder"/> the installed (non-portable) user folder.</summary>
    public static PortablePlan Plan(string appDir, string localFolder, Func<string, bool>? canWrite = null)
    {
        var data = Path.Combine(appDir, UserDb.PortableFolderName);
        if (Directory.Exists(data))
        {
            if (HasFiles(data)) return new(PortableAsk.None);
            if (HasFiles(localFolder, DeclinedFile)) return new(PortableAsk.CopyLocal, localFolder);
            return PreviousFolder(appDir) is { } earlier ? new(PortableAsk.CarryOver, earlier) : new(PortableAsk.None);
        }
        if (Declined(appDir, localFolder) || !(canWrite ?? CanWrite)(appDir)) return new(PortableAsk.None);
        if (PreviousFolder(appDir) is { } previous) return new(PortableAsk.CarryOver, previous);
        return File.Exists(Path.Combine(localFolder, SessionFile)) ? new(PortableAsk.None) : new(PortableAsk.ChooseMode);
    }

    /// <summary><see cref="Plan"/> after the rename's move: GRTNextGen's installed folder
    /// (<paramref name="oldLocalFolder"/>) becomes <paramref name="localFolder"/> first, so its data counts as the
    /// installed data (unless the app is portable with its own files). A failed move only means it isn't counted.</summary>
    public static PortablePlan Start(string appDir, string localFolder, string oldLocalFolder)
    {
        if (!HasFiles(Path.Combine(appDir, UserDb.PortableFolderName)))
            try { UserDb.MoveOldFolder(oldLocalFolder, localFolder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return Plan(appDir, localFolder);
    }

    /// <summary>The newest other GMP folder (one holding the DB) with a UserData folder that has files, looked for
    /// beside <paramref name="appDir"/> and one folder deeper from its parent's parent (Windows Extract All puts each
    /// zip in its own folder). Null when there is none. The home folder (<paramref name="home"/>, default the user's)
    /// and anything above it are never searched: macOS asks before an app reads Documents, Desktop or Downloads.</summary>
    public static string? PreviousFolder(string appDir, string? home = null)
    {
        var self = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir));
        if (SearchRoot(appDir, home) is not { } root) return null;
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        IEnumerable<string> Dirs(string dir)
        {
            try { return Directory.EnumerateDirectories(dir, "*", options).ToList(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
        }
        return Dirs(root).SelectMany(d => Dirs(d).Prepend(d))
            .Where(d => !string.Equals(Path.GetFullPath(d), self, StringComparison.Ordinal))
            .Where(d => IsGmpFolder(d) && HasFiles(Path.Combine(d, UserDb.PortableFolderName)))
            .OrderByDescending(d => LastUsed(Path.Combine(d, UserDb.PortableFolderName)))
            .FirstOrDefault();
    }

    /// <summary>The folder <see cref="PreviousFolder"/> searches: <paramref name="appDir"/>'s parent's parent, else
    /// its parent; null when that holds the home folder, or is a filesystem root or /Volumes (every mounted disk).</summary>
    public static string? SearchRoot(string appDir, string? home = null)
    {
        var self = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir));
        if (Path.GetDirectoryName(self) is not { } parent) return null;
        home = Path.TrimEndingDirectorySeparator(Path.GetFullPath(home ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        static string WithSep(string dir) => Path.EndsInDirectorySeparator(dir) ? dir : dir + Path.DirectorySeparatorChar;
        bool HoldsHome(string dir) => home.Length > 0 && (home == Path.TrimEndingDirectorySeparator(dir)
            || home.StartsWith(WithSep(dir), StringComparison.Ordinal));
        static bool IsRoot(string dir) => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(dir)) == null
            || Path.TrimEndingDirectorySeparator(dir) == "/Volumes";
        bool Searchable(string dir) => !HoldsHome(dir) && !IsRoot(dir);
        var root = Path.GetDirectoryName(parent) is { } up && Searchable(up) ? up : parent;
        return Searchable(root) ? root : null;
    }

    static DateTime LastUsed(string data)
    {
        var session = Path.Combine(data, SessionFile);
        return File.Exists(session) ? File.GetLastWriteTimeUtc(session) : Directory.GetLastWriteTimeUtc(data);
    }

    /// <summary>Whether a file can be made in <paramref name="dir"/> (not Program Files, a read-only image…).</summary>
    public static bool CanWrite(string dir)
    {
        var probe = Path.Combine(dir, ".gmp-write-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Remembers that <paramref name="appDir"/>'s question was answered "no" (or Local), so it isn't asked again.</summary>
    public static void Decline(string appDir, string localFolder)
    {
        Directory.CreateDirectory(localFolder);
        File.AppendAllLines(Path.Combine(localFolder, DeclinedFile), [Path.GetFullPath(appDir)]);
    }

    static bool Declined(string appDir, string localFolder)
    {
        var file = Path.Combine(localFolder, DeclinedFile);
        try { return File.Exists(file) && File.ReadLines(file).Contains(Path.GetFullPath(appDir)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>A GMP folder: the app (Windows, Linux, macOS) or GRT's DB beside it. Zips no longer ship the DB,
    /// and older ones did, so either one marks it.</summary>
    static bool IsGmpFolder(string dir) =>
        File.Exists(Path.Combine(dir, DbFile)) || File.Exists(Path.Combine(dir, "GRTMultiPlatform.exe"))
        || File.Exists(Path.Combine(dir, "GRTMultiPlatform")) || Directory.Exists(Path.Combine(dir, "GRTMultiPlatform.app"));

    /// <summary>Portable from now on: makes <paramref name="appDir"/>'s UserData folder.</summary>
    public static void MakePortable(string appDir) => Directory.CreateDirectory(Path.Combine(appDir, UserDb.PortableFolderName));

    /// <summary>Copies the installed data (user DB, session, reports, themes…) into the empty UserData folder.
    /// Done in a folder beside it that takes its place only when every file copied, so a failed copy leaves it as it was.</summary>
    public static void CopyLocal(string localFolder, string userData) => CopyInto(localFolder, userData, [], null);

    /// <summary>Copies <paramref name="oldAppDir"/>'s UserData into <paramref name="appDir"/> and adds its loads
    /// (the new copy's own files win), then points the session's paths at the new folder. GRT's DB comes along
    /// when the new folder has none (it is not in the zip).</summary>
    public static void CarryOver(string oldAppDir, string appDir)
    {
        var copied = new List<string>();
        CopyInto(Path.Combine(oldAppDir, UserDb.PortableFolderName), Path.Combine(appDir, UserDb.PortableFolderName), copied, copy =>
        {
            var loads = Path.Combine(oldAppDir, LoadsFolder);
            if (Directory.Exists(loads)) CopyTree(loads, Path.Combine(appDir, LoadsFolder), [], copied);
            var db = Path.Combine(appDir, DbFile);
            if (File.Exists(Path.Combine(oldAppDir, DbFile)) && !File.Exists(db))
            {
                File.Copy(Path.Combine(oldAppDir, DbFile), db);
                copied.Add(db);
            }
            // only the copied folders move; any other path still points at the old folder, where the file is
            var session = Path.Combine(copy, SessionFile);
            if (File.Exists(session))
            {
                var text = File.ReadAllText(session);
                foreach (var name in new[] { UserDb.PortableFolderName, LoadsFolder })
                    text = text.Replace(Json(Inside(Path.Combine(oldAppDir, name))), Json(Inside(Path.Combine(appDir, name))));
                File.WriteAllText(session, text);
            }
        });
    }

    /// <summary>Not copied from a user folder: crash-recovery copies (they belong to the folder they were made in)
    /// and the declined list. The datasheet folder comes along: besides downloads it holds the sheets Extras ▸ Import
    /// from your DB… copied from GRT's folder, some of which are no longer on the web.</summary>
    static readonly string[] Skipped = ["Recovered", DeclinedFile];

    /// <summary>Copies the user folder <paramref name="from"/> into a new folder beside <paramref name="userData"/>,
    /// runs <paramref name="then"/> on it, and only then puts it in place of the (empty or missing)
    /// <paramref name="userData"/>. On a failure the new folder and the files <paramref name="then"/> listed in
    /// <paramref name="extra"/> are removed again.</summary>
    static void CopyInto(string from, string userData, List<string> extra, Action<string>? then)
    {
        var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(userData)) + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            CopyTree(from, temp, Skipped, copied: null);
            then?.Invoke(temp);
            if (HasFiles(userData))   // not asked for (Plan only offers an empty one): add the missing files as before
            {
                CopyTree(temp, userData, [], copied: null);
                Directory.Delete(temp, recursive: true);
                return;
            }
            if (Directory.Exists(userData)) Directory.Delete(userData, recursive: true);
            Directory.Move(temp, userData);
        }
        catch
        {
            foreach (var path in extra.Prepend(temp))
                try
                {
                    if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                    else File.Delete(path);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>The folder's path with a separator after it, so "GMP" doesn't also match "GMP-old".</summary>
    static string Inside(string dir) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)) + Path.DirectorySeparatorChar;

    /// <summary>A path as it is written inside a JSON string (backslashes doubled), without the quotes.</summary>
    static string Json(string path) => JsonSerializer.Serialize(path)[1..^1];

    /// <summary>Copies every file under <paramref name="from"/> to the same place under <paramref name="to"/>,
    /// skipping files already there and the top-level entries named in <paramref name="skip"/>.</summary>
    static void CopyTree(string from, string to, string[] skip, List<string>? copied)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(from, file);
            if (skip.Contains(relative.Split(Path.DirectorySeparatorChar)[0], StringComparer.OrdinalIgnoreCase)) continue;
            var target = Path.Combine(to, relative);
            if (File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
            copied?.Add(target);
        }
    }

    static bool HasFiles(string dir, string? except = null)
    {
        try
        {
            return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Any(f => except == null || !string.Equals(Path.GetRelativePath(dir, f), except, StringComparison.Ordinal));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
