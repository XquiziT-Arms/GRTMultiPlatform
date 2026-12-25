// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core;

/// <summary>The edited entry is no longer in the file (GRT saved over it, or it was deleted).</summary>
public sealed class UserEntryGoneException(string message) : InvalidOperationException(message);

/// <summary>An export was pointed at one of the user database's own table files (UserDb.IsLiveFile); nothing was written.</summary>
/// <summary>An import was pointed at one of Gordon's side's plain database files (ReloadingDb.PlainFolder;
/// its entries carry Gordon's row id, a user file's never do). Taking it would copy the whole table into the user's own
/// entries, mostly as "… Copy1"; nothing was written.</summary>
public sealed class GordonsSideFileException(string path)
    : FormatException($"{Path.GetFileName(path)} is a file of Gordon's side of the database, not a user file; nothing was imported.")
{
    public string File { get; } = path;
}

public sealed class UserDbLiveFileException(string path)
    : IOException($"{Path.GetFileName(path)} is the user database's own file; choose another file to export to.")
{
    public string LiveFile { get; } = path;
}

/// <summary>Added: entries written (Renamed of them as "… CopyN"). Skipped: identical entries already there.</summary>
public sealed record ImportSummary(int Added, int Skipped, int Renamed);

/// <summary>An import whose write of <see cref="FailedTable"/> failed after the tables in <see cref="Imported"/> were
/// saved: <see cref="Summary"/> counts what was imported. The message says both, so a plain error box still tells the
/// user what happened.</summary>
public sealed class UserDbImportException(ImportSummary summary, IReadOnlyList<string> imported, string failedTable, Exception inner)
    : IOException($"{summary.Added} entries were imported into {string.Join(", ", imported)} ({summary.Skipped} skipped, " +
                  $"{summary.Renamed} renamed), then saving {failedTable} failed: {inner.Message}", inner)
{
    public ImportSummary Summary { get; } = summary;
    public IReadOnlyList<string> Imported { get; } = imported;
    public string FailedTable { get; } = failedTable;
}

/// <summary>The user's own database: XML user files in GRT's format in one folder (%APPDATA%\GRTMultiPlatform on
/// Windows), one file per table. GRT keeps its own in %APPDATA%\GordonsReloadingTool; GRTMultiPlatform copies them once
/// (SeedFrom) and never writes there. Nothing is cached: every call re-reads the file. Writes re-read, change,
/// write a temp file and replace the file keeping a .bak; an unreadable file is never overwritten.</summary>
public sealed class UserDb
{
    public static IReadOnlyList<string> Tables { get; } = ["caliber", "projectile", "propellant", "gun"];
    public const string UserName = "grtuser";

    readonly Func<DateTime> _clock;

    public UserDb(string folder, Func<DateTime>? clock = null)
    {
        Folder = folder;
        _clock = clock ?? (() => DateTime.Now);
    }

    public string Folder { get; }
    public string PathOf(string table) => Path.Combine(Folder, Check(table) + ".xml");

    /// <summary>The app's folder name; before 0.2 it was <see cref="OldAppName"/>.</summary>
    public const string AppName = "GRTMultiPlatform", OldAppName = "GRTNextGen";

    /// <summary>Portable mode: a folder of this name next to the app (beside the DB and plugins) is used as
    /// GRTMultiPlatform's own user folder, so everything it writes stays with the app (a USB stick).</summary>
    public const string PortableFolderName = "UserData";

    static string? _portable;

    /// <summary>Whether <see cref="UsePortable"/> found a <see cref="PortableFolderName"/> folder.</summary>
    public static bool Portable => _portable != null;

    /// <summary>The portable user folder in <paramref name="appDir"/>, or null when there is none.</summary>
    public static string? PortableFolderIn(string appDir)
    {
        var folder = Path.Combine(appDir, PortableFolderName);
        return Directory.Exists(folder) ? folder : null;
    }

    /// <summary>Called once at start, before any user file is read: turns portable mode on when
    /// <paramref name="appDir"/> holds a <see cref="PortableFolderName"/> folder (null turns it off).</summary>
    public static bool UsePortable(string? appDir) => (_portable = appDir == null ? null : PortableFolderIn(appDir)) != null;

    /// <summary>GRTMultiPlatform's own user folder (the portable folder in portable mode); <paramref name="app"/>
    /// "GordonsReloadingTool" gives GRT's.</summary>
    public static string DefaultFolder(string app = AppName) => app == AppName && _portable is { } portable ? portable : FolderFor(
        OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux",
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"), app);

    /// <summary>The rename: when <paramref name="now"/> doesn't exist yet, moves <paramref name="old"/> (user files,
    /// session, report pages) there. Returns whether it moved; an existing <paramref name="now"/> is never touched.</summary>
    public static bool MoveOldFolder(string old, string now)
    {
        if (Directory.Exists(now) || !Directory.Exists(old)) return false;
        Directory.Move(old, now);
        return true;
    }

    /// <summary><see cref="MoveOldFolder(string, string)"/> for the default folders.
    /// In portable mode the installed folder stays where it is.</summary>
    public static bool MoveOldFolder() => !Portable && MoveOldFolder(DefaultFolder(OldAppName), DefaultFolder());

    /// <summary>First run: when this folder holds no table file yet, copies GRT's table files from
    /// <paramref name="grtFolder"/>. Returns how many were copied; GRT's files are only read.</summary>
    public int SeedFrom(string grtFolder)
    {
        if (Tables.Any(t => File.Exists(PathOf(t)))) return 0;
        var found = Tables.Select(t => (From: Path.Combine(grtFolder, t + ".xml"), To: PathOf(t)))
            .Where(f => File.Exists(f.From)).ToList();
        if (found.Count > 0) Directory.CreateDirectory(Folder);
        foreach (var f in found) File.Copy(f.From, f.To);
        return found.Count;
    }

    public static string FolderFor(string os, string home, string appData, string? xdgConfig, string app = "GordonsReloadingTool") => os switch
    {
        "windows" => Path.Combine(appData, app),
        "macos" => Path.Combine(home, "Library", "Application Support", app),
        _ => Path.Combine(string.IsNullOrEmpty(xdgConfig) ? Path.Combine(home, ".config") : xdgConfig, app),
    };

    /// <summary>The table's entries in file order; [] when there is no file. Throws when the file can't be read.</summary>
    public IReadOnlyList<UserEntry> Entries(string table) =>
        ReadAll(table).Where(e => e.Table == table).Select(e => e.Entry).ToList();

    /// <summary>Why the table's file can't be read, or null.</summary>
    public string? Error(string table)
    {
        try { ReadAll(table); return null; }
        catch (Exception e) when (IsFileError(e)) { return e.Message; }
    }

    /// <summary>Entries matching the search (DbSearch, as GRT's DB is searched), sorted by maker, name, lot. [] when
    /// the file can't be read (Error says why).</summary>
    public IReadOnlyList<DbItem> Search(string table, string text)
    {
        IReadOnlyList<UserEntry> entries;
        try { entries = Entries(table); }
        catch (Exception e) when (IsFileError(e)) { return []; }
        return entries.Where(e => DbSearch.Matches(table, e.Get, text))
            .Select(e => Item(table, e))
            .OrderBy(i => i.Maker, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.LotId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    static DbItem Item(string table, UserEntry e) => table switch
    {
        "caliber" => new(0, e.Get("standard"), e.Get("cipname"), e.Get("altname"), e.Get("cipname"), e, CaliberInfo.From(e.Get)),
        "gun" => new(0, "", e.Get("name"), "", "", e),
        "projectile" => new(0, e.Get("mname"), e.Get("pname"), e.Get("lotid"), e.Get("caliber"), e, Bullet: ProjectileInfo.From(e.Get)),
        "propellant" => new(0, e.Get("mname"), e.Get("pname"), e.Get("lotid"), "", e, Image: e.Get("imageUuid").Trim()),
        _ => new(0, e.Get("mname"), e.Get("pname"), e.Get("lotid"), "", e),
    };

    /// <summary>Adds a new entry, renamed "… CopyN" when its key is taken in the file or in
    /// <paramref name="takenKeys"/> (e.g. the main DB's). Stamped as created by grtuser today.
    /// <paramref name="adding"/>, when given, finishes the entry once its stored name is known (in the same write).</summary>
    public UserEntry Add(string table, UserEntry entry, IReadOnlyCollection<string>? takenKeys = null,
        Func<UserEntry, UserEntry>? adding = null)
    {
        UserEntry added = entry;
        Change(table, list =>
        {
            var unique = Unique(table, entry, list, takenKeys);
            added = Created(adding == null ? unique : adding(unique));
            list.Add((table, added));
            return true;
        });
        return added;
    }

    /// <summary>Adds a copy of each of these entries, named "… CopyN" as Add does for one whose own key is taken, in one
    /// write. The entries added, in the same order.</summary>
    public IReadOnlyList<UserEntry> AddCopies(string table, IReadOnlyCollection<UserEntry> sources)
    {
        var added = new List<UserEntry>();
        Change(table, list =>
        {
            foreach (var source in sources)
            {
                var copy = Created(Unique(table, source, list, [DbEntry.Key(table, source)]));
                list.Add((table, copy));
                added.Add(copy);
            }
            return added.Count > 0;
        });
        return added;
    }

    /// <summary>Replaces <paramref name="old"/> (the first entry with the same fields) and stamps it modified.
    /// Throws UserEntryGoneException when it is no longer in the file.</summary>
    public UserEntry Update(string table, UserEntry old, UserEntry updated)
    {
        var stamped = updated.With("mdate", Today()).With("mby", UserName);
        Change(table, list =>
        {
            var i = list.FindIndex(e => e.Table == table && e.Entry.SameAs(old));
            if (i < 0) throw new UserEntryGoneException($"'{old.Get(DbEntry.NameColumn(table))}' is no longer in {PathOf(table)}");
            list[i] = (table, stamped);
            return true;
        });
        return stamped;
    }

    /// <summary>Puts <paramref name="original"/> back in place of <paramref name="current"/> (the first entry with the
    /// same fields) as it is, its dates included (an undo). False, and nothing written, when current is no longer there.</summary>
    public bool Restore(string table, UserEntry current, UserEntry original)
    {
        bool found = false;
        Change(table, list =>
        {
            var i = list.FindIndex(e => e.Table == table && e.Entry.SameAs(current));
            if (i < 0) return false;
            list[i] = (table, original);
            return found = true;
        });
        return found;
    }

    /// <summary>Extras ▸ Bring back changes…: each entry replaces the entry under its row key (maker, name, lot), or is added
    /// when there is none, as it is (its dates and maker stay: they tell when the other copy changed it). One write;
    /// the number brought in.</summary>
    public int BringIn(string table, IReadOnlyCollection<UserEntry> entries)
    {
        if (entries.Count == 0) return 0;
        Change(table, list =>
        {
            // the first entry under each key, by index: one pass, not a search per entry
            var at = new Dictionary<string, int>();
            for (int j = 0; j < list.Count; j++)
                if (list[j].Table == table) at.TryAdd(DbEntry.RowKey(table, list[j].Entry), j);
            foreach (var entry in entries)
            {
                var key = DbEntry.RowKey(table, entry);
                if (at.TryGetValue(key, out var i)) list[i] = (table, entry);
                else { at.Add(key, list.Count); list.Add((table, entry)); }
            }
            return true;
        });
        return entries.Count;
    }

    /// <summary>Removes the first entry with the same fields; false (and nothing written) when there is none.</summary>
    public bool Delete(string table, UserEntry entry)
    {
        bool found = false;
        Change(table, list =>
        {
            var i = list.FindIndex(e => e.Table == table && e.Entry.SameAs(entry));
            if (i < 0) return false;
            list.RemoveAt(i);
            return found = true;
        });
        return found;
    }

    /// <summary>Removes each entry as Delete does, in one write (a group delete): the backup then holds them all.
    /// The number removed; 0 writes nothing.</summary>
    public int DeleteMany(string table, IEnumerable<UserEntry> entries)
    {
        int removed = 0;
        Change(table, list =>
        {
            foreach (var entry in entries)
            {
                var i = list.FindIndex(e => e.Table == table && e.Entry.SameAs(entry));
                if (i < 0) continue;
                list.RemoveAt(i);
                removed++;
            }
            return removed > 0;
        });
        return removed;
    }

    /// <summary>Changes each of these entries in one write (a link for all listed), stamped modified as Update does. One
    /// that is no longer there, or that <paramref name="change"/> leaves as it is, is passed over. The number changed; 0
    /// writes nothing.</summary>
    public int UpdateMany(string table, IEnumerable<UserEntry> entries, Func<UserEntry, UserEntry> change)
    {
        int changed = 0;
        Change(table, list =>
        {
            foreach (var entry in entries)
            {
                var updated = change(entry);
                if (updated.SameAs(entry)) continue;
                var i = list.FindIndex(e => e.Table == table && e.Entry.SameAs(entry));
                if (i < 0) continue;
                list[i] = (table, updated.With("mdate", Today()).With("mby", UserName));
                changed++;
            }
            return changed > 0;
        });
        return changed;
    }

    /// <summary>Merges a GRT user file (ours or GRT's export) into this database, one write per table: identical
    /// entries are skipped, a taken key is added as "… CopyN", entries of unknown tables are ignored. Imported
    /// entries become mode=userfile and keep their dates. With <paramref name="table"/>, only that table's entries are taken.
    /// <paramref name="adding"/>, when given, finishes each entry being added once its stored name is known (skipped
    /// and existing entries are never passed to it). Every table taking entries is read first, so an unreadable one stops
    /// the import before anything is written; a write failing after an earlier table was saved throws
    /// UserDbImportException with what was imported. A plain file of Gordon's side (its entries have an id) throws
    /// GordonsSideFileException before anything is read or written. <paramref name="takenKeys"/>, when given, names the keys taken
    /// elsewhere for a table and entry name (GRT's database): an entry with one of them is renamed too.</summary>
    public ImportSummary Import(string path, string? table = null, Func<UserEntry, UserEntry>? adding = null,
        Func<string, string, IEnumerable<string>>? takenKeys = null)
    {
        var incoming = UserDbFile.Read(path);
        if (incoming.Any(e => e.Entry.Has("id"))) throw new GordonsSideFileException(path);
        return Import(incoming, table, adding, takenKeys);
    }

    /// <summary>Imports entries read some other way (a QuickLOAD bullet list) as <see cref="Import(string, string?,
    /// Func{UserEntry, UserEntry}?, Func{string, string, IEnumerable{string}}?)"/> does a file's: the same entry again is
    /// skipped, a taken key gets "… CopyN", each table in one write.</summary>
    public ImportSummary Import(IReadOnlyList<(string Table, UserEntry Entry)> incoming, string? table = null,
        Func<UserEntry, UserEntry>? adding = null, Func<string, string, IEnumerable<string>>? takenKeys = null)
    {
        var tables = (table == null ? Tables : [Check(table)]).Where(t => incoming.Any(e => e.Table == t)).ToList();
        foreach (var t in tables) ReadAll(t);
        int added = 0, skipped = 0, renamed = 0;
        var done = new List<string>();
        foreach (var t in tables)
        {
            var entries = incoming.Where(e => e.Table == t).Select(e => e.Entry.With("mode", "userfile")).ToList();
            int a = 0, s = 0, r = 0;
            try
            {
                Change(t, list =>
                {
                    a = s = r = 0;
                    // the table's keys and its entries by key, built once and kept up to date as entries are added
                    // (a scan of the list per incoming entry made a big import O(n·m));
                    // identical entries have the same key, so the same-entry check looks only under it
                    var keys = new HashSet<string>();
                    var byKey = new Dictionary<string, List<UserEntry>>();
                    void Index(UserEntry x)
                    {
                        var k = DbEntry.RowKey(t, x);
                        keys.Add(k);
                        if (!byKey.TryGetValue(k, out var same)) byKey[k] = same = [];
                        same.Add(x);
                    }
                    foreach (var x in list) if (x.Table == t) Index(x.Entry);
                    foreach (var e in entries)
                    {
                        if (byKey.TryGetValue(DbEntry.RowKey(t, e), out var same) && same.Any(x => x.SameAs(e))) { s++; continue; }
                        var unique = Unique(t, e, keys, takenKeys?.Invoke(t, e.Get(DbEntry.NameColumn(t))).ToList());
                        if (!ReferenceEquals(unique, e)) r++;
                        a++;
                        var stored = adding == null ? unique : adding(unique);
                        list.Add((t, stored));
                        Index(stored);
                    }
                    return a > 0;
                });
            }
            catch (Exception e) when (done.Count > 0 && IsFileError(e))
            {
                throw new UserDbImportException(new(added, skipped, renamed), done, t, e);
            }
            added += a;
            skipped += s;
            renamed += r;
            if (a > 0) done.Add(t);
        }
        return new(added, skipped, renamed);
    }

    /// <summary>Whether <paramref name="path"/> is one of this database's own table files or GRT's (any table, in any
    /// spelling of the path): an export there would replace the user's entries with the exported ones.</summary>
    public bool IsLiveFile(string path)
    {
        var full = Path.GetFullPath(path);
        var grt = DefaultFolder("GordonsReloadingTool");
        return Tables.Any(t => new[] { PathOf(t), Path.Combine(grt, t + ".xml") }
            .Any(live => string.Equals(full, Path.GetFullPath(live), StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Every export: writes <paramref name="entries"/> to <paramref name="path"/> in GRT's format. A live table
    /// file (<see cref="IsLiveFile"/>) is refused with UserDbLiveFileException and nothing is written.</summary>
    public void Export(string table, IEnumerable<UserEntry> entries, string path)
    {
        if (IsLiveFile(path)) throw new UserDbLiveFileException(path);
        WriteFile(table, entries, path);
    }

    /// <summary>Writes <paramref name="entries"/> to <paramref name="path"/> in GRT's format, wherever it is (exports go
    /// through <see cref="Export"/>).</summary>
    public static void WriteFile(string table, IEnumerable<UserEntry> entries, string path) =>
        AtomicFile.WriteAllBytes(path, UserDbFile.Encode(UserDbFile.Write(entries.Select(e => (Check(table), e)))));

    /// <summary>Each table's decoded file, reused while the file's size and write time are unchanged (the pickers
    /// search on every keystroke; a file of thousands of entries would be parsed each time). A write here
    /// (<see cref="Change"/>) or by another program re-reads it. Callers only read the list.</summary>
    readonly Dictionary<string, CachedFile> _read = new();

    /// <param name="ReadAt">When the read began.</param>
    /// <param name="Hash">SHA-256 of the bytes read; null for no file.</param>
    sealed record CachedFile(long Length, DateTime Written, DateTime ReadAt, byte[]? Hash, List<(string Table, UserEntry Entry)> Entries);

    /// <summary>A file written this close to its read may change again with the same size and write time (FAT keeps
    /// times to 2 s, network shares vary): until a read is this much newer than the write, the bytes are compared.</summary>
    static readonly TimeSpan WriteTimeResolution = TimeSpan.FromSeconds(2);

    /// <summary>How many times a table file was read and parsed (tests).</summary>
    internal int FileReads { get; private set; }

    List<(string Table, UserEntry Entry)> ReadAll(string table)
    {
        var info = new FileInfo(PathOf(table));
        var (length, written) = info.Exists ? (info.Length, info.LastWriteTimeUtc) : (-1L, DateTime.MinValue);
        CachedFile? have;
        lock (_read) _read.TryGetValue(table, out have);
        bool same = have != null && have.Length == length && have.Written == written;
        if (same && (have!.Hash == null || have.ReadAt - written >= WriteTimeResolution)) return have.Entries;
        var readAt = DateTime.UtcNow;
        var bytes = ReadBytes(table);
        var hash = bytes == null ? null : System.Security.Cryptography.SHA256.HashData(bytes);
        var entries = same && hash != null && have!.Hash.AsSpan().SequenceEqual(hash) ? have.Entries : null;
        if (entries == null)
        {
            entries = Decode(bytes);
            FileReads++;
        }
        lock (_read) _read[table] = new(length, written, readAt, hash, entries);
        return entries;
    }

    /// <summary>The table file's bytes, null when there is none.</summary>
    byte[]? ReadBytes(string table)
    {
        var path = PathOf(table);
        return File.Exists(path) ? BoundedFile.ReadAllBytes(path) : null;
    }

    static List<(string Table, UserEntry Entry)> Decode(byte[]? bytes) =>
        bytes == null ? [] : UserDbFile.Parse(BoundedFile.Decode(bytes)).ToList();

    /// <summary>After every write to a table's file (Add, Update, Delete, Import), with the table: open database
    /// windows re-read their lists when another window (the Cartridge Designer, the load's picker) changed it.</summary>
    public event Action<string>? Changed;

    /// <summary>Re-reads the file (an unreadable one throws and is never overwritten), applies
    /// <paramref name="edit"/>, and when it reports a change writes a temp file and swaps it in (AtomicFile), keeping the previous file as .bak.
    /// When another program (a second GRTMultiPlatform, GRT) saved the file since it was read, IOException and nothing
    /// is written, so its entries are never silently dropped (the window left is the check-to-rename moment).</summary>
    void Change(string table, Func<List<(string Table, UserEntry Entry)>, bool> edit)
    {
        var before = ReadBytes(table);
        var list = Decode(before);
        if (!edit(list)) return;
        var path = PathOf(table);
        Directory.CreateDirectory(Folder);
        var bytes = UserDbFile.Encode(UserDbFile.Write(list));
        var previous = ReadBytes(table);
        if (before == null ? previous != null : previous == null || !before.AsSpan().SequenceEqual(previous))
            throw new IOException($"{Path.GetFileName(path)} was changed by another program while saving; nothing was written. Try again.");
        AtomicFile.WriteAllBytes(path, bytes);
        lock (_read) _read.Remove(table);
        if (previous != null)
            try { AtomicFile.WriteAllBytes(path + ".bak", previous); } catch (Exception e) when (IsFileError(e)) { }   // the save itself is done
        Changed?.Invoke(table);
    }

    /// <summary><see cref="Change"/> for GordonsSide, which keeps Gordon's side (the plain database files) in this
    /// file format: the same re-read, atomic write and .bak backup.</summary>
    internal void Rewrite(string table, Func<List<(string Table, UserEntry Entry)>, bool> edit) => Change(table, edit);

    /// <summary>GordonsUndo puts a table's file back as it was before a Move (null: there was none).</summary>
    internal void Restore(string table, byte[]? bytes)
    {
        var path = PathOf(table);
        if (bytes != null) AtomicFile.WriteAllBytes(path, bytes);
        else if (File.Exists(path)) File.Delete(path);
        lock (_read) _read.Remove(table);
        Changed?.Invoke(table);
    }

    static UserEntry Unique(string table, UserEntry entry, IEnumerable<(string Table, UserEntry Entry)> list,
        IReadOnlyCollection<string>? takenKeys) =>
        Unique(table, entry, new HashSet<string>(list.Where(e => e.Table == table).Select(e => DbEntry.RowKey(table, e.Entry))), takenKeys);

    /// <summary>The entry, or its first "… CopyN" whose key is in neither <paramref name="keys"/> (the table's, left
    /// as they are) nor <paramref name="takenKeys"/>. The table's are row keys; the taken ones may be either kind: a
    /// caliber's name alone is then taken whatever its Org.</summary>
    static UserEntry Unique(string table, UserEntry entry, IReadOnlySet<string> keys, IReadOnlyCollection<string>? takenKeys)
    {
        var taken = takenKeys == null ? null : new HashSet<string>(takenKeys);
        bool Taken(UserEntry e) => DbEntry.RowKey(table, e) is var row
            && (keys.Contains(row) || taken != null && (taken.Contains(row) || taken.Contains(DbEntry.Key(table, e))));
        if (!Taken(entry)) return entry;
        var column = DbEntry.NameColumn(table);
        var name = entry.Get(column);
        for (int n = 1; ; n++)
        {
            var copy = entry.With(column, $"{name} Copy{n}");
            if (!Taken(copy)) return copy;
        }
    }

    /// <summary>An entry as the user's own new one: today's date and the user as its author.</summary>
    public UserEntry Created(UserEntry e) =>
        e.With("cdate", Today()).With("cby", UserName).With("mdate", "").With("mby", "").With("mode", "userfile");

    string Today() => _clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    static string Check(string table) =>
        Tables.Contains(table) ? table : throw new ArgumentException($"no user file for '{table}'", nameof(table));

    static bool IsFileError(Exception e) => e is FormatException or IOException or UnauthorizedAccessException;
}
