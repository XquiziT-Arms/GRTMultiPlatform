// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>What a bring-back row is: a user database entry, a BNP1 powder, a file of the user folder, a load.</summary>
public enum BringBackKind { Entry, Bnp1Powder, File, Load }

/// <summary>New: only the other copy has it. Newer: the other copy's was changed later. Older: this copy's was
/// changed later (not ticked). Changed: both changed the same day, or no date tells which is newer.</summary>
public enum BringBackChange { New, Newer, Older, Changed }

/// <summary>One thing the other copy has that this copy lacks or holds differently.</summary>
public sealed class BringBackItem
{
    public required BringBackKind Kind { get; init; }
    /// <summary>The user table (Entry rows), else null.</summary>
    public string? Table { get; init; }
    /// <summary>The entry's or powder's name, or the file's path inside its folder.</summary>
    public required string Name { get; init; }
    public required BringBackChange Change { get; init; }
    /// <summary>Ticked to start with: everything but what this copy changed later.</summary>
    public bool Suggested => Change != BringBackChange.Older;

    internal UserEntry? Entry { get; init; }
    internal string? PowderKey { get; init; }
    internal Bnp1Entry? Powder { get; init; }
    internal string? From { get; init; }
    internal string? To { get; init; }
}

/// <summary>The other copy: its user folder, and its Loads folder when it has one.</summary>
public sealed record BringBackSource(string UserData, string? Loads);

/// <summary>What Apply brought in, and what it could not (with the reason).</summary>
public sealed record BringBackResult(int Entries, int Files, IReadOnlyList<string> Failed);

/// <summary>Extras ▸ Bring back changes…: brings what a portable copy (a USB stick taken to the range) added or changed
/// back into this copy. Entries are matched by their key (maker, name, lot), Kolbe Ba lines by their id, files and
/// loads by their path; nothing is ever deleted, a replaced file keeps a .bak copy, and the other copy is only read.</summary>
public static class BringBack
{
    /// <summary>Two FAT-formatted sticks keep write times to 2 s; closer than this, a file's time doesn't say which is newer.</summary>
    static readonly TimeSpan TimeSlack = TimeSpan.FromSeconds(2);

    /// <summary>Not brought back from the user folder: the session (window places, recent files of the other
    /// computer), crash-recovery copies, the portable question's list, Gordon's side of the database (the Database folder),
    /// and the table files (merged by entry, as the BNP1 powders are, with the two copies GMP keeps beside them).</summary>
    static readonly string[] SkippedTop = [PortableStart.SessionFile, "Recovered", PortableStart.DeclinedFile,
        ReloadingDb.PlainFolderName, Bnp1File, Bnp1PowderStore.CopyName, Bnp1PowderStore.BeforeLinesName];

    const string Bnp1File = "bnp1-powders.json";

    /// <summary>The other copy behind <paramref name="folder"/>: a GMP folder with a UserData folder (and Loads) beside
    /// the app, its UserData folder itself, or an installed user folder. Null when it is none of these.</summary>
    public static BringBackSource? Find(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var portable = Path.Combine(folder, UserDb.PortableFolderName);
        if (Directory.Exists(portable)) return new(portable, Existing(Path.Combine(folder, PortableStart.LoadsFolder)));
        if (!IsUserFolder(folder)) return null;
        var parent = Path.GetDirectoryName(folder);
        var loads = parent != null && string.Equals(Path.GetFileName(folder), UserDb.PortableFolderName, StringComparison.OrdinalIgnoreCase)
            ? Existing(Path.Combine(parent, PortableStart.LoadsFolder)) : null;
        return new(folder, loads);
    }

    static string? Existing(string dir) => Directory.Exists(dir) ? dir : null;

    static bool IsUserFolder(string dir) => UserFolderMarks.Any(f => File.Exists(Path.Combine(dir, f)));

    /// <summary>The files at its top that make a folder a user folder: a table file, the session, the BNP1 powders.</summary>
    static IEnumerable<string> UserFolderMarks => UserDb.Tables.Select(t => t + ".xml").Append(PortableStart.SessionFile).Append(Bnp1File);

    /// <summary>A file Plan never reads: a temporary file or folder (".tmp-"), a .bak / .bad / .tmp file.</summary>
    static bool Skipped(IReadOnlyList<string> parts) =>
        parts.Any(p => p.Contains(".tmp-", StringComparison.Ordinal))
        || Path.GetExtension(parts[^1]).ToLowerInvariant() is ".bak" or ".bad" or ".tmp";

    /// <summary>Of a picked folder's files (their paths relative to the folder's parent, "picked/…", '/' or '\\' between
    /// the parts, as a browser's folder pick names them), the indexes of the ones <see cref="Find"/> and <see cref="Plan"/>
    /// read: of a GMP folder its UserData and Loads folders, of a user folder all of it; never GRT's database, the
    /// recovery copies, the portable question's list or skipped files. A folder that is neither keeps
    /// none. GMP Web uploads only these.</summary>
    public static IReadOnlyList<int> Reads(IReadOnlyList<string> paths)
    {
        var split = paths.Select(p => p.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)).ToList();
        static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        var gmp = split.Any(s => s.Length > 2 && Is(s[1], UserDb.PortableFolderName));
        var user = !gmp && split.Any(s => s.Length == 2 && UserFolderMarks.Any(f => Is(s[1], f)));
        // inside a user folder: the files Plan lists, the table files and BNP1 powders it merges, the session Find looks for
        bool InUser(string[] s, int at) => s.Length > at && !Skipped(s[at..])
            && !SkippedTop.Except([Bnp1File, Bnp1PowderStore.CopyName, PortableStart.SessionFile]).Any(t => Is(s[at], t));
        bool Keep(string[] s) => gmp
            ? s.Length > 2 && (Is(s[1], PortableStart.LoadsFolder) && !Skipped(s[2..]) || Is(s[1], UserDb.PortableFolderName) && InUser(s, 2))
            : user && InUser(s, 1);
        return split.Select((s, i) => Keep(s) ? i : -1).Where(i => i >= 0).ToList();
    }

    /// <summary>Whether two folders are the same one (the user picked this copy's own folder).</summary>
    public static bool SameFolder(string a, string b) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    /// <summary>Everything <paramref name="from"/> has that this copy (<paramref name="user"/>, <paramref name="loads"/>,
    /// <paramref name="bnp1"/>) lacks or holds differently. Reads only. Throws when a table file can't be read.</summary>
    public static IReadOnlyList<BringBackItem> Plan(BringBackSource from, UserDb user, string? loads, Bnp1PowderStore? bnp1)
    {
        var items = new List<BringBackItem>();
        var other = new UserDb(from.UserData);
        foreach (var table in UserDb.Tables)
        {
            var here = new Dictionary<string, UserEntry>();
            foreach (var e in user.Entries(table)) here.TryAdd(DbEntry.RowKey(table, e), e);
            var seen = new HashSet<string>();
            foreach (var e in other.Entries(table))
            {
                var key = DbEntry.RowKey(table, e);
                if (!seen.Add(key)) continue;   // a second entry under the same key: the first one is the entry
                if (here.TryGetValue(key, out var mine) && mine.SameAs(e)) continue;
                items.Add(new()
                {
                    Kind = BringBackKind.Entry, Table = table, Name = NameOf(table, e), Entry = e,
                    Change = mine == null ? BringBackChange.New : Compare(Stamp(e), Stamp(mine)),
                });
            }
        }
        if (bnp1 != null)
            foreach (var (key, e) in Bnp1PowderStore.ReadLines(Path.Combine(from.UserData, Bnp1File)))
            {
                var lines = bnp1.LinesOf(key);
                var mine = lines.FirstOrDefault(x => x.Id == e.Id);
                if (lines.Any(x => x with { Id = e.Id, NameDate = e.NameDate } == e)) continue;   // the same line, also under another id
                items.Add(new()
                {
                    Kind = BringBackKind.Bnp1Powder, Name = key.Replace('|', ' ') + (e.Name is { } name ? $" · {name}" : ""), PowderKey = key, Powder = e,
                    Change = mine == null ? BringBackChange.New : Compare(e.Changed, mine.Changed),
                });
            }
        AddFiles(items, BringBackKind.File, from.UserData, user.Folder, top: true);
        if (from.Loads != null && loads != null && !SameFolder(from.Loads, loads))
            AddFiles(items, BringBackKind.Load, from.Loads, loads, top: false);
        return items;
    }

    static void AddFiles(List<BringBackItem> items, BringBackKind kind, string from, string to, bool top)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(from, file);
            var parts = relative.Split(Path.DirectorySeparatorChar);
            if (top && (SkippedTop.Contains(parts[0], StringComparer.OrdinalIgnoreCase)
                        || parts.Length == 1 && UserDb.Tables.Any(t => relative.Equals(t + ".xml", StringComparison.OrdinalIgnoreCase))))
                continue;
            if (Skipped(parts)) continue;
            var target = Path.Combine(to, relative);
            BringBackChange change;
            if (!File.Exists(target)) change = BringBackChange.New;
            else if (SameFile(file, target)) continue;
            else
            {
                var diff = File.GetLastWriteTimeUtc(file) - File.GetLastWriteTimeUtc(target);
                change = diff > TimeSlack ? BringBackChange.Newer : diff < -TimeSlack ? BringBackChange.Older : BringBackChange.Changed;
            }
            items.Add(new() { Kind = kind, Name = relative, Change = change, From = file, To = target });
        }
    }

    /// <summary>Same bytes. Same size and write time is taken as the same file without reading both (a copied datasheet
    /// cache holds hundreds of drawings).</summary>
    static bool SameFile(string a, string b)
    {
        var (ia, ib) = (new FileInfo(a), new FileInfo(b));
        if (ia.Length != ib.Length) return false;
        if ((ia.LastWriteTimeUtc - ib.LastWriteTimeUtc).Duration() <= TimeSlack) return true;
        return File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
    }

    /// <summary>The day the entry was last changed, else made (yyyy-MM-dd sorts as text).</summary>
    static string Stamp(UserEntry e) => e.Get("mdate") is { Length: > 0 } m ? m : e.Get("cdate");

    static BringBackChange Compare(string theirs, string mine)
    {
        var c = string.CompareOrdinal(theirs, mine);
        return c > 0 ? BringBackChange.Newer : c < 0 ? BringBackChange.Older : BringBackChange.Changed;
    }

    static BringBackChange Compare(DateTime theirs, DateTime mine) =>
        theirs > mine ? BringBackChange.Newer : theirs < mine ? BringBackChange.Older : BringBackChange.Changed;

    static string NameOf(string table, UserEntry e)
    {
        var name = e.Get(DbEntry.NameColumn(table));
        if (table is "caliber" or "gun") return name;
        return string.Join(" ", new[] { e.Get("mname"), name, e.Get("lotid") }.Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    /// <summary>Brings the chosen items in: entries one write per table (an entry under the same key is replaced, with
    /// the other copy's dates kept), BNP1 powders in one save, files copied with the replaced one kept as .bak and the
    /// other copy's write time. What fails is listed and the rest still comes in.</summary>
    public static BringBackResult Apply(IEnumerable<BringBackItem> chosen, UserDb user, Bnp1PowderStore? bnp1)
    {
        var list = chosen.ToList();
        var failed = new List<string>();
        int entries = 0, files = 0;
        foreach (var group in list.Where(i => i.Kind == BringBackKind.Entry).GroupBy(i => i.Table!))
            try { entries += user.BringIn(group.Key, group.Select(i => i.Entry!).ToList()); }
            catch (Exception e) when (IsFileError(e)) { failed.AddRange(group.Select(i => $"{i.Name}: {e.Message}")); }
        var powders = list.Where(i => i.Kind == BringBackKind.Bnp1Powder).ToList();
        if (powders.Count > 0 && bnp1 != null)
            try { entries += bnp1.BringIn(powders.Select(i => (i.PowderKey!, i.Powder!)).ToList()); }
            catch (Exception e) when (IsFileError(e)) { failed.AddRange(powders.Select(i => $"{i.Name}: {e.Message}")); }
        foreach (var item in list.Where(i => i.Kind is BringBackKind.File or BringBackKind.Load))
            try
            {
                Copy(item.From!, item.To!);
                files++;
            }
            catch (Exception e) when (IsFileError(e)) { failed.Add($"{item.Name}: {e.Message}"); }
        return new(entries, files, failed);
    }

    static void Copy(string from, string to)
    {
        var bytes = File.ReadAllBytes(from);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        if (File.Exists(to)) File.Copy(to, to + ".bak", overwrite: true);
        AtomicFile.WriteAllBytes(to, bytes);
        File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(from));
    }

    static bool IsFileError(Exception e) => e is IOException or UnauthorizedAccessException or FormatException;
}
