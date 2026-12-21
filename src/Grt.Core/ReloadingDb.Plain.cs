// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Grt.Core;

/// <summary>What SavePlainFiles wrote: rows of caliber.xml, projectile.xml, propellant.xml and picture files.</summary>
public sealed record PlainDbCounts(int Calibers, int Bullets, int Powders, int Pictures);

/// <summary>The plain database files: a folder with caliber.xml, projectile.xml and propellant.xml in the user-file
/// format (each entry's first field is its id), image.xml (the image rows without their data) and
/// pictures/&lt;uuid&gt;.jpg.</summary>
public sealed partial class ReloadingDb
{
    /// <summary>The plain files' folder inside the user folder.</summary>
    public const string PlainFolderName = "Database";

    static readonly string[] PlainTables = ["caliber", "projectile", "propellant", "image"];
    const string PicturesFolder = "pictures";

    readonly string? _folder;

    ReloadingDb(SqliteConnection db, string folder) { _db = db; _folder = folder; Source = folder; }

    public static string PlainFolder(string userFolder) => Path.Combine(userFolder, PlainFolderName);

    /// <summary>The folder holds plain database files (its propellant.xml).</summary>
    public static bool HasPlainFiles(string folder) => File.Exists(Path.Combine(folder, "propellant.xml"));

    static string PlainFile(string folder, string table) => Path.Combine(folder, table + ".xml");

    /// <summary>An empty database to fill with Edit database on, for someone who has none: plain
    /// files without entries in <paramref name="folder"/>. Files already there are kept. The propellant file comes
    /// last: it is what makes the folder a database (HasPlainFiles).</summary>
    public static void StartEmpty(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var table in new[] { "caliber", "projectile", "image", "propellant" })
            if (PlainFile(folder, table) is var file && !File.Exists(file))
                AtomicFile.WriteAllBytes(file, UserDbFile.Encode(UserDbFile.Write([])));
    }

    /// <summary>The plain files' folder this DB was opened from, null for an encrypted .db (or none).</summary>
    public string? Folder => _folder;

    /// <summary>re-reads the plain files after an edit of Gordon's side, in place, so every window holding this
    /// DB lists the change. False (the DB stays as it was) for an encrypted .db or files that can't be read.</summary>
    public bool ReloadFolder()
    {
        if (_folder == null || _db == null) return false;
        var fresh = OpenFolder(_folder);
        if (fresh._db == null) return false;
        SqliteConnection? old;
        lock (_gate)
        {
            old = _db;
            if (old == null) { fresh.Dispose(); return false; }   // Disposed while the files were read
            _db = fresh._db;
            fresh._db = null;
        }
        old.Dispose();
        return true;
    }

    /// <summary>Writes the rows the lists show (geloescht = 0, mode not hidden/userfile) of caliber, projectile and
    /// propellant in id order, every active image row and its picture into <paramref name="folder"/>. Everything
    /// goes into a new folder beside it first, which then replaces it; an error or cancel leaves the folder as it
    /// was.</summary>
    public PlainDbCounts SavePlainFiles(string folder, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        if (_db == null) throw new InvalidOperationException(Reason);
        folder = Path.GetFullPath(folder);
        var parent = Path.GetDirectoryName(folder)!;
        var name = Path.GetFileName(folder);
        Directory.CreateDirectory(parent);
        var temp = Path.Combine(parent, $".{name}.new-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(temp);
            var counts = WritePlainFiles(temp, progress, cancel);
            cancel.ThrowIfCancellationRequested();
            Swap(temp, folder, Path.Combine(parent, $".{name}.old-{Guid.NewGuid():N}"));
            progress?.Report(1);
            return counts;
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    PlainDbCounts WritePlainFiles(string temp, IProgress<double>? progress, CancellationToken cancel)
    {
        var rows = new Dictionary<string, int>();
        double done = 0;
        foreach (var (table, share) in new[] { ("caliber", 0.05), ("projectile", 0.25), ("propellant", 0.3) })
        {
            cancel.ThrowIfCancellationRequested();
            var entries = ListedRows(table);
            UserDb.WriteFile(table, entries, PlainFile(temp, table));
            rows[table] = entries.Count;
            progress?.Report(done += share);
        }

        cancel.ThrowIfCancellationRequested();
        var images = ImageRows();
        AtomicFile.WriteAllBytes(PlainFile(temp, "image"), UserDbFile.Encode(UserDbFile.Write(images.Select(e => ("image", e)))));
        var pictures = Path.Combine(temp, PicturesFolder);
        Directory.CreateDirectory(pictures);
        int written = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < images.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var uuid = images[i].Get("uuid");
            if (SafeName(uuid) && seen.Add(uuid) && Image(uuid) is { } jpeg)
            {
                File.WriteAllBytes(Path.Combine(pictures, uuid + ".jpg"), jpeg);
                written++;
            }
            progress?.Report(done + (0.95 - done) * (i + 1) / images.Count);
        }
        return new(rows["caliber"], rows["projectile"], rows["propellant"], written);
    }

    /// <summary>The rows the lists show, id first, then every column except geloescht.</summary>
    List<UserEntry> ListedRows(string table) => Rows(
        $"SELECT * FROM {table} WHERE geloescht = 0 AND IFNULL(mode, '') NOT IN ('hidden', 'userfile') ORDER BY id", "geloescht");

    /// <summary>Every active image row without its data; [] for a DB without the image table.</summary>
    List<UserEntry> ImageRows()
    {
        try { return Rows("SELECT * FROM image WHERE geloescht = 0 ORDER BY id", "geloescht", "data"); }
        catch (SqliteException) { return []; }
    }

    List<UserEntry> Rows(string sql, params string[] skip)
    {
        lock (_gate)
        {
            if (_db == null) return [];   // Disposed meanwhile
            using var cmd = _db.CreateCommand();
            cmd.CommandText = sql;
            using var r = cmd.ExecuteReader();
            var columns = Enumerable.Range(0, r.FieldCount)
                .Where(i => !skip.Contains(r.GetName(i), StringComparer.OrdinalIgnoreCase))
                .OrderBy(i => r.GetName(i).Equals("id", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ToArray();
            var list = new List<UserEntry>();
            while (r.Read()) list.Add(UserEntry.FromValues(columns.Select(i => (r.GetName(i), Str(r.GetValue(i))))));
            return list;
        }
    }

    /// <summary>Moves <paramref name="temp"/> to <paramref name="folder"/>; an existing folder is moved aside first,
    /// moved back when that fails, and deleted after.</summary>
    static void Swap(string temp, string folder, string old)
    {
        if (!Directory.Exists(folder))
        {
            Directory.Move(temp, folder);
            return;
        }
        Directory.Move(folder, old);
        try { Directory.Move(temp, folder); }
        catch
        {
            Directory.Move(old, folder);
            throw;
        }
        TryDelete(old);
    }

    static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A uuid usable as a file name: ASCII letters, digits, '-' and '_'.</summary>
    static bool SafeName(string uuid) =>
        uuid.Length is > 0 and <= 100 && uuid.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>The tables from the plain files, in memory; a missing file is an empty table. Never throws: a file
    /// that can't be read gives Available = false and a Reason naming it.</summary>
    static ReloadingDb OpenFolder(string folder)
    {
        folder = Path.GetFullPath(folder);
        var db = new SqliteConnection("Data Source=:memory:;Pooling=False");
        var file = folder;
        try
        {
            db.Open();
            using var tx = db.BeginTransaction();
            foreach (var table in PlainTables)
            {
                file = PlainFile(folder, table);
                var entries = File.Exists(file) ? UserDbFile.Read(file) : [];
                if (entries.Select(e => e.Table).FirstOrDefault(t => t != table) is { } other)
                    throw new FormatException($"<{other}file> in the {table} file");
                Load(db, tx, table, entries.Select(e => e.Entry).ToList());
            }
            tx.Commit();
            return new(db, folder);
        }
        catch (Exception e)
        {
            db.Dispose();
            return new($"Cannot read database file {file}: {e.Message}");
        }
    }

    /// <summary>Creates <paramref name="table"/> (id, its known columns, the files' fields, mode, geloescht; text
    /// columns collate as in GRT's DB: NOCASE for projectile and propellant) and inserts the entries.</summary>
    static void Load(SqliteConnection db, SqliteTransaction tx, string table, List<UserEntry> entries)
    {
        var collate = table is "projectile" or "propellant" ? " COLLATE NOCASE" : "";
        IEnumerable<string> known = table == "image" ? ["uuid", "name"] : DbEntry.Columns[table];
        var columns = known.Concat(entries.SelectMany(e => e.Names)).Append("mode")
            .Where(c => !c.Equals("id", StringComparison.OrdinalIgnoreCase) && !c.Equals("geloescht", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        using (var create = db.CreateCommand())
        {
            create.Transaction = tx;
            create.CommandText = $"CREATE TABLE {table}(id INTEGER PRIMARY KEY, " +
                string.Concat(columns.Select(c => $"{Quote(c)} TEXT{collate}, ")) + "geloescht INTEGER NOT NULL DEFAULT 0)";
            create.ExecuteNonQuery();
        }

        var all = columns.Prepend("id").Append("geloescht").ToList();
        var index = all.Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i, StringComparer.OrdinalIgnoreCase);
        using var insert = db.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = $"INSERT INTO {table}({string.Join(", ", all.Select(Quote))}) " +
            $"VALUES({string.Join(", ", all.Select((_, i) => $"$p{i}"))})";
        var p = all.Select((_, i) => insert.Parameters.Add($"$p{i}", SqliteType.Text)).ToArray();
        p[0].SqliteType = SqliteType.Integer;
        p[^1].SqliteType = SqliteType.Integer;
        insert.Prepare();
        foreach (var entry in entries)
        {
            foreach (var x in p) x.Value = DBNull.Value;
            p[^1].Value = 0;
            var seen = new HashSet<int>();
            foreach (var (name, raw) in entry.Fields)
            {
                var i = index[name];
                if (!seen.Add(i)) continue;   // A field listed twice: the first wins, as UserEntry.Get
                var value = JsonEscapes.Decode(Uri.UnescapeDataString(raw));
                if (i == 0 || i == p.Length - 1)
                    p[i].Value = long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : i == 0 ? DBNull.Value : 0;
                else
                    p[i].Value = value;
            }
            try { insert.ExecuteNonQuery(); }
            catch (SqliteException e) when (e.SqliteErrorCode == 19 /* constraint */ && p[0].Value is not DBNull)
            {
                // an id a hand-edited file uses twice is treated like a missing one: the row gets the next free id
                p[0].Value = DBNull.Value;
                insert.ExecuteNonQuery();
            }
        }
    }

    static string Quote(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    /// <summary>pictures/&lt;uuid&gt;.jpg for an active row of the image table (its own uuid, matched exactly).</summary>
    byte[]? FolderImage(string uuid)
    {
        string? stored;
        lock (_gate)
        {
            if (_db == null) return null;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT uuid FROM image WHERE uuid = $u COLLATE BINARY AND geloescht = 0";
            cmd.Parameters.AddWithValue("$u", uuid);
            stored = cmd.ExecuteScalar() as string;
        }
        if (stored == null || !SafeName(stored)) return null;
        try { return BoundedFile.ReadAllBytes(Path.Combine(_folder!, PicturesFolder, stored + ".jpg")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
