// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Runtime.InteropServices;
using Grt.DbCodec;
using Grt.Shared;
using Microsoft.Data.Sqlite;

namespace Grt.Core;

/// <summary>One picker line. User is set for an entry of the user's own database (UserDb), null for a main-DB row.
/// Info: a caliber's picker columns; Bullet: a projectile's; null for other tables. Image: a propellant's Picture
/// uuid (imageUuid, PropellantPhoto), "" for none and for other tables.</summary>
public sealed record DbItem(long Id, string Maker, string Name, string LotId, string Caliber, UserEntry? User = null,
    CaliberInfo? Info = null, ProjectileInfo? Bullet = null, string Image = "")
{
    public bool IsUser => User != null;
}

/// <summary>A projectile's columns as GRT's Projectile Database lists them: ∅mm (#.00),
/// grain, G1 / G7 BC (#.000), UBCS, created and changed (a date without a real year is blank).</summary>
public sealed record ProjectileInfo(double Diameter, double Grain, double G1, double G7, string Ubcs, string Created, string Changed)
{
    public static IReadOnlyList<string> Columns { get; } = ["gdia", "gmass", "g1bc", "g7bc", "gUBCS", "cdate", "mdate"];

    public string DiameterText => Diameter.ToString("0.00", CultureInfo.InvariantCulture);
    public string GrainText => Grain.ToString("0.0", CultureInfo.InvariantCulture);
    public string G1Text => G1.ToString("0.000", CultureInfo.InvariantCulture);
    public string G7Text => G7.ToString("0.000", CultureInfo.InvariantCulture);

    public static ProjectileInfo From(Func<string, string?> get)
    {
        string Get(string column) => (get(column) ?? "").Trim();
        double Num(string column) =>
            double.TryParse(Get(column), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        string Date(string column) =>
            int.TryParse(Get(column).Split('-')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var y) && y > 1900
                ? Get(column) : "";
        return new(Num("gdia"), Num("gmass"), Num("g1bc"), Num("g7bc"), Get("gUBCS"), Date("cdate"), Date("mdate"));
    }
}

/// <summary>A caliber's columns as GRT's Caliber Database window shows them: the name with its
/// alternative names, the standard (Org.), the type without its sort number, the country (Origin), the revision date
/// ("unknown" without a real year), the user's last change, and the datasheet (cippdf: a web link or, like the SAAMI
/// booklets, a file name in GRT's datasheet folder).</summary>
public sealed record CaliberInfo(string Label, string Org, string Type, string Origin, string Date, string Changed, string Pdf)
{
    public static IReadOnlyList<string> Columns { get; } =
        ["cipname", "altname", "standard", "ciptype", "ciporigin", "ciprevdate", "mdate", "cippdf"];

    public bool HasDatasheet => Datasheet.Resolve(Pdf) != null;

    public static CaliberInfo From(Func<string, string?> get)
    {
        string Get(string column) => (get(column) ?? "").Trim();
        var alt = Get("altname");
        var type = Get("ciptype");
        var space = type.IndexOf(' ');
        if (space > 0 && type[..space].All(char.IsAsciiDigit)) type = type[(space + 1)..];
        var date = Get("ciprevdate");
        if (!int.TryParse(date.Split('-')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var year) || year <= 1900)
            date = "unknown";
        return new(alt.Length > 0 ? $"{Get("cipname")} ({alt})" : Get("cipname"), Get("standard"), type, Get("ciporigin"),
            date, Get("mdate"), Get("cippdf"));
    }
}

/// <summary>GRT's encrypted reloading DB, decrypted into memory and opened read-only
/// (sqlite3_deserialize); the plain DB is never written to disk. Charlie's signed delta
/// updates stay the only writer. A folder of plain database files (SavePlainFiles) opens the same way, without
/// decryption.</summary>
public sealed partial class ReloadingDb : IDisposable
{
    // not readonly: a folder DB swaps in a fresh read after an edit of Gordon's side (ReloadFolder)
    SqliteConnection? _db;
    IntPtr _image;

    ReloadingDb(string reason) => Reason = reason;
    ReloadingDb(SqliteConnection db, IntPtr image, string path) { _db = db; _image = image; Source = path; }

    public bool Available => _db != null;
    public string? Reason { get; }

    /// <summary>The file or folder that opened; null when none did.</summary>
    public string? Source { get; }

    /// <summary>Never throws: a missing, unreadable or undecryptable file gives
    /// Available = false and a Reason for the UI. A folder opens its plain database files (OpenFolder).</summary>
    public static ReloadingDb Open(string path, string? passphrase = null)
    {
        if (Directory.Exists(path)) return OpenFolder(path);
        IntPtr image;
        long size;
        // a build without GRT's passphrase (GrtSecret.targets) still opens databases made with its stand-in
        bool standIn = passphrase is null && !GrtKey.HasGrtPassphrase;
        try
        {
            if (!File.Exists(path)) return new($"Database not found: {path}");
            passphrase ??= GrtKey.DefaultPassphrase;
            (image, size) = DecryptToImage(path, GrtKey.Derive(passphrase));
        }
        catch (Exception e)
        {
            return new($"Cannot read database {path}: {e.Message}");
        }

        // Pooling off: Dispose must really close the handle before the image is freed.
        var db = new SqliteConnection("Data Source=:memory:;Pooling=False");
        try
        {
            db.Open();
            SqliteImage.OpenReadOnly(db, image, size);
            using var check = db.CreateCommand();
            foreach (var table in new[] { "caliber", "projectile", "propellant" })   // the lists' tables, with the columns every query filters on
            {
                check.CommandText = $"SELECT geloescht, mode FROM {table} LIMIT 1";
                check.ExecuteScalar();
            }
            return new(db, image, path);
        }
        catch (Exception e)
        {
            db.Dispose();
            Marshal.FreeHGlobal(image);
            // SQLITE_ERROR (1) from the check is "no such table/column": a real database that lacks them, whatever the key
            if (standIn && e is not SqliteException { SqliteErrorCode: 1 })
                return new($"This build can't open the database of Gordon's Reloading Tool (built without its passphrase): {path}");
            return new($"Not a database of Gordon's Reloading Tool (wrong key or damaged): {path}: {e.Message}");
        }
    }

    /// <summary>The file's pages decrypted straight into the unmanaged image SQLite reads, a slice at a time: the
    /// 100 MB file is never held in managed memory (it used to be, twice: ciphertext and plaintext).</summary>
    static (IntPtr Image, long Size) DecryptToImage(string path, byte[] key)
    {
        using var file = File.OpenRead(path);
        long size = file.Length;
        if (size % PageCipher.PageSize != 0) throw new ArgumentException($"Input length must be a multiple of {PageCipher.PageSize}.");
        var image = Marshal.AllocHGlobal((nint)size);
        try
        {
            using var cipher = new OfbCipher(key);
            var slice = new byte[256 * PageCipher.PageSize];
            for (long done = 0; done < size;)
            {
                int n = (int)Math.Min(slice.Length, size - done);
                file.ReadExactly(slice, 0, n);
                DatabaseCodec.DecryptPages(cipher, slice.AsSpan(0, n), firstPage: (uint)(done / PageCipher.PageSize + 1));
                Marshal.Copy(slice, 0, image + (nint)done, n);
                done += n;
            }
            return (image, size);
        }
        catch
        {
            Marshal.FreeHGlobal(image);
            throw;
        }
    }

    public IReadOnlyList<DbItem> SearchPropellants(string text, int limit = 200) =>
        Query("propellant", "SELECT id, mname, pname, lotid, '', imageUuid FROM propellant", text, null, limit);

    public IReadOnlyList<DbItem> SearchProjectiles(string text, string? caliber = null, int limit = 200) =>
        Query("projectile", $"SELECT id, mname, pname, lotid, caliber, {string.Join(", ", ProjectileInfo.Columns)} FROM projectile",
            text, caliber, limit);

    public IReadOnlyList<DbItem> SearchCalibers(string text, int limit = 200) =>
        Query("caliber", $"SELECT id, standard, cipname, altname, cipname, {string.Join(", ", CaliberInfo.Columns)} FROM caliber",
            text, null, limit);

    public IReadOnlyList<DbItem> Search(string table, string text, int limit = 200) => table switch
    {
        "caliber" => SearchCalibers(text, limit),
        "projectile" => SearchProjectiles(text, null, limit),
        "propellant" => SearchPropellants(text, limit),
        _ => throw new ArgumentException($"no search for '{table}'", nameof(table)),
    };

    /// <summary>Every word must match one of the table's search columns (DbSearch: case-insensitive, '*' and '?'
    /// wildcards); deleted rows (geloescht) are skipped.</summary>
    IReadOnlyList<DbItem> Query(string table, string select, string text, string? caliber, int limit)
    {
        if (_db == null) return [];
        lock (_gate) return _db == null ? [] : QueryLocked(table, select, text, caliber, limit);   // re-checked: a Dispose may have come between
    }

    IReadOnlyList<DbItem> QueryLocked(string table, string select, string text, string? caliber, int limit)
    {
        using var cmd = _db!.CreateCommand();
        // GRT's own lists skip hidden rows and its cached copies of the user files (mode 'userfile').
        var where = new List<string> { "geloescht = 0", "IFNULL(mode, '') NOT IN ('hidden', 'userfile')" };
        var words = DbSearch.Words(text);
        for (int i = 0; i < words.Length; i++)
        {
            where.Add($"({DbSearch.SqlHaystack(table)}) LIKE $t{i} ESCAPE '\\'");
            cmd.Parameters.AddWithValue($"$t{i}", DbSearch.Like(words[i]));
        }
        if (caliber != null)
        {
            where.Add("caliber = $cal COLLATE NOCASE");
            cmd.Parameters.AddWithValue("$cal", caliber);
        }
        cmd.CommandText = $"{select} WHERE {string.Join(" AND ", where)} ORDER BY 2, 3, 4 LIMIT $limit";
        cmd.Parameters.AddWithValue("$limit", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<DbItem>();
        while (r.Read())
            list.Add(new(r.GetInt64(0), Str(r.GetValue(1)), Str(r.GetValue(2)), Str(r.GetValue(3)), Str(r.GetValue(4)),
                Info: table == "caliber" ? CaliberInfo.From(c => Str(r[c])) : null,
                Bullet: table == "projectile" ? ProjectileInfo.From(c => Str(r[c])) : null,
                Image: table == "propellant" ? Str(r["imageUuid"]).Trim() : ""));
        return list;
    }

    /// <summary>Every propellant GRT's lists show (not deleted, not hidden, not a cached user-file copy), in id order,
    /// as the given columns' text; [] without a DB.</summary>
    public IReadOnlyList<IReadOnlyDictionary<string, string>> PropellantRows(params string[] columns)
    {
        if (_db == null) return [];
        lock (_gate) return _db == null ? [] : PropellantRowsLocked(columns);
    }

    IReadOnlyList<IReadOnlyDictionary<string, string>> PropellantRowsLocked(string[] columns)
    {
        foreach (var c in columns)
            if (!DbEntry.Columns["propellant"].Contains(c)) throw new ArgumentException($"unknown propellant column '{c}'", nameof(columns));
        using var cmd = _db!.CreateCommand();
        cmd.CommandText = $"SELECT {string.Join(", ", columns)} FROM propellant " +
            "WHERE geloescht = 0 AND IFNULL(mode, '') NOT IN ('hidden', 'userfile') ORDER BY id";
        using var r = cmd.ExecuteReader();
        var rows = new List<IReadOnlyDictionary<string, string>>();
        while (r.Read())
        {
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < columns.Length; i++) row[columns[i]] = Str(r.GetValue(i));
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>Fills the load from row <paramref name="id"/> (DbEntry.Apply; <paramref name="only"/> as there).</summary>
    public void Apply(string table, long id, LoadDocument doc, Func<string, bool>? only = null)
    {
        var row = Row(table, id).ToDictionary(c => c.Name, c => Str(c.Value), StringComparer.OrdinalIgnoreCase);
        DbEntry.Apply(table, c => row.TryGetValue(c, out var v) ? v : "", doc, only);
    }

    /// <summary>The row as a user-file entry: every column in DB order except id and geloescht.</summary>
    public UserEntry Entry(string table, long id) =>
        UserEntry.FromValues(Row(table, id).Where(c => c.Name is not ("id" or "geloescht")).Select(c => (c.Name, Str(c.Value))));

    /// <summary>The JPEG bytes of GRT's image <paramref name="uuid"/> (a propellant's imageUuid or imageDetailUuid),
    /// or null when there is none, it is deleted, or its data is not base64. GRT has 8 propellants pointing at
    /// missing images.</summary>
    public byte[]? Image(string uuid)
    {
        if (_db == null || uuid.Length == 0) return null;
        if (_folder != null) return FolderImage(uuid);
        string? data;
        try
        {
            lock (_gate)
            {
                if (_db == null) return null;
                using var cmd = _db.CreateCommand();
                cmd.CommandText = "SELECT data FROM image WHERE uuid = $u AND geloescht = 0";
                cmd.Parameters.AddWithValue("$u", uuid);
                data = cmd.ExecuteScalar() as string;
            }
        }
        catch (SqliteException) { return null; }   // a DB without the image table
        return PropellantPhoto.Decode(data);
    }

    /// <summary>GRT's pictures by name, for "Select picture" (GRT: select uuid,name from image where geloescht=0
    /// order by name).</summary>
    public IReadOnlyList<(string Uuid, string Name)> Images()
    {
        if (_db == null) return [];
        var list = new List<(string, string)>();
        try
        {
            lock (_gate)
            {
                if (_db == null) return [];
                using var cmd = _db.CreateCommand();
                cmd.CommandText = "SELECT uuid, name FROM image WHERE geloescht = 0 ORDER BY name";
                using var r = cmd.ExecuteReader();
                while (r.Read()) list.Add((Str(r.GetValue(0)), Str(r.GetValue(1))));
            }
        }
        catch (SqliteException) { return []; }
        return list;
    }

    /// <summary>table must be one of DbEntry.Columns' keys; it is never user input.</summary>
    List<(string Name, object Value)> Row(string table, long id)
    {
        if (_db == null) throw new InvalidOperationException(Reason);
        if (!DbEntry.Columns.ContainsKey(table)) throw new ArgumentException($"unknown table '{table}'", nameof(table));
        lock (_gate) return _db == null ? throw new InvalidOperationException(Reason) : RowLocked(table, id);
    }

    List<(string Name, object Value)> RowLocked(string table, long id)
    {
        using var cmd = _db!.CreateCommand();
        cmd.CommandText = $"SELECT * FROM {table} WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) throw new KeyNotFoundException($"{table} id {id}");
        var row = new List<(string, object)>();
        for (int i = 0; i < r.FieldCount; i++) row.Add((r.GetName(i), r.GetValue(i)));
        return row;
    }

    /// <summary>A column's text; JSON escapes in GRT's text (Berry's) decoded (JsonEscapes).</summary>
    static string Str(object v) => v is string s ? JsonEscapes.Decode(s) : Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";

    // The one SqliteConnection is not thread-safe: every read goes through this lock.
    readonly object _gate = new();

    public void Dispose()
    {
        // _db goes to null under the lock, so a later query sees Available = false and returns nothing
        // instead of throwing ObjectDisposedException; the image is freed under the same lock, after the connection.
        lock (_gate)
        {
            _db?.Dispose();
            _db = null;
            if (_image != IntPtr.Zero) { Marshal.FreeHGlobal(_image); _image = IntPtr.Zero; }
        }
    }
}
