// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Grt.Core;

/// <summary>The password of Extras ▸ Edit database…. Only an accident guard (GMP is open source and
/// the plain files can be edited by hand): the code holds a PBKDF2-SHA256 hash of it, never the password.</summary>
public static class DbEditPassword
{
    public const int Rounds = 200_000;
    static readonly byte[] Salt = Convert.FromHexString("e1cee977ed31cfbbaa1e7db34a0abbc6");
    static readonly byte[] Hash = Convert.FromHexString("237cf60e825525252a13b473b2f95c9d2126f8aec9775b73bdae81cc59f63d1b");

    public static bool Check(string password) => Check(password, Salt, Hash);

    /// <summary>The check against any salt and hash (tests bring their own pair).</summary>
    public static bool Check(string password, byte[] salt, byte[] hash) => CryptographicOperations.FixedTimeEquals(
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Rounds, HashAlgorithmName.SHA256, 32), hash);
}

/// <summary>BNP1's password of Extras ▸ Edit database…, a second level that unlocks only the Kolbe powders
/// window (DbEditMode.KolbeOn), never Gordon's side. The same check as <see cref="DbEditPassword"/>; the code holds only
/// its hash.</summary>
public static class KolbeEditPassword
{
    static readonly byte[] Salt = Convert.FromHexString("07ADFCEB96100FC117EFCCF9010696C5");
    static readonly byte[] Hash = Convert.FromHexString("8EDBE47BDEFBAA4204296CFB042485A48D7C41887443B165C59598BD829993A9");

    public static bool Check(string password) => DbEditPassword.Check(password, Salt, Hash);
}

/// <summary>Gordon's side of the database as the plain files in
/// <c>&lt;user folder&gt;/Database</c> (ReloadingDb.PlainFolder), changed through the user database's file code
/// (UserDb): every write re-reads the file, is atomic and keeps the previous file as .bak. Rows are found by their id;
/// an added row gets an id no row of the table uses. A user propellant's own pictures move into image.xml and
/// pictures/. Never writes an encrypted .db. The caller reloads the ReloadingDb (ReloadFolder) after a change.</summary>
public sealed class GordonsSide
{
    /// <summary>Written into the folder by every change, and by Edit database's copy or empty start (MarkEdited):
    /// a folder with it is a tester's own copy and is never moved aside at start (OldImport).</summary>
    public const string EditedMarker = ".gmp-edited";

    static readonly string[] Tables = ["caliber", "projectile", "propellant"];

    readonly UserDb _files;
    readonly Func<DateTime> _clock;

    public GordonsSide(string folder, Func<DateTime>? clock = null)
    {
        Folder = Path.GetFullPath(folder);
        _clock = clock ?? (() => DateTime.Now);
        _files = new UserDb(Folder, _clock);
    }

    public string Folder { get; }

    /// <summary>The undo history of this folder.</summary>
    public GordonsUndo History => new(Folder);

    GordonsUndo.Step? _step;

    /// <summary>Starts an undo step: the following changes keep each file before writing it. The caller commits the
    /// step once the change (with any user file it keeps) is done, also after a failure, so a part written can be undone.</summary>
    public GordonsUndo.Step Begin(string what, string table) => _step = History.Begin(what, Check(table), _clock());

    void Keep(string path) => _step?.Keep(path);

    /// <summary>Gordon's side can be edited: <paramref name="db"/> runs from the plain files in the user folder,
    /// not from an encrypted .db beside the app or given by --db.</summary>
    public static bool CanEdit(ReloadingDb db, string userFolder) =>
        db.Available && db.Folder is { } folder && string.Equals(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(ReloadingDb.PlainFolder(userFolder)).TrimEnd(Path.DirectorySeparatorChar),
            OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    /// <summary>The folder is an Edit database copy, or a change was made here (EditedMarker).</summary>
    public static bool WasEdited(string folder) => File.Exists(Path.Combine(folder, EditedMarker));

    /// <summary>Edit database's copy over an edited folder keeps it first. Copies the whole folder beside it as
    /// "Database before import yyyy-MM-dd HHmmss" (a number added
    /// when taken) and returns the copy's path; null when there is no folder.</summary>
    public static string? KeepCopy(string folder, DateTime now)
    {
        folder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        if (!Directory.Exists(folder)) return null;
        var baseName = $"{folder} before import {now.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture)}";
        var copy = baseName;
        for (int n = 2; Directory.Exists(copy) || File.Exists(copy); n++) copy = $"{baseName} {n}";
        CopyFolder(folder, copy);
        return copy;
    }

    static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(from)) CopyFolder(dir, Path.Combine(to, Path.GetFileName(dir)));
    }

    /// <summary>The path is one of this folder's table files (or another live table file, as UserDb.IsLiveFile): an
    /// export there would overwrite Gordon's side.</summary>
    public bool IsLiveFile(string path) => _files.IsLiveFile(path);

    /// <summary>The table's rows in file order (each with its id first).</summary>
    public IReadOnlyList<UserEntry> Rows(string table) => _files.Entries(Check(table));

    /// <summary>Adds the entries (user entries being moved or copied) to Gordon's side in one write, each with a new
    /// id no row of the table uses and without the user file's mode; a propellant's nested pictures go to image.xml
    /// and pictures/. Returns the rows as stored.</summary>
    public IReadOnlyList<UserEntry> Add(string table, IEnumerable<UserEntry> entries)
    {
        Check(table);
        var incoming = entries.Select(PicturesOut).ToList();
        var added = new List<UserEntry>();
        Keep(_files.PathOf(table));
        _files.Rewrite(table, list =>
        {
            added.Clear();
            var next = list.Where(e => e.Table == table).Select(e => Id(e.Entry)).DefaultIfEmpty(0).Max() + 1;
            foreach (var e in incoming)
            {
                var row = WithId(e, next++);
                list.Add((table, row));
                added.Add(row);
            }
            return added.Count > 0;
        });
        Edited();
        return added;
    }

    /// <summary>Replaces row <paramref name="id"/> with <paramref name="updated"/> (the editor's entry, without id),
    /// stamped changed today; its own pictures go to image.xml and pictures/. Throws UserEntryGoneException when the row
    /// is no longer in the file.</summary>
    public UserEntry Update(string table, long id, UserEntry updated)
    {
        Check(table);
        var row = WithId(PicturesOut(updated).With("mdate", _clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), id);
        Keep(_files.PathOf(table));
        _files.Rewrite(table, list =>
        {
            var i = list.FindIndex(e => e.Table == table && Id(e.Entry) == id);
            if (i < 0) throw new UserEntryGoneException($"{table} id {id} is no longer in {_files.PathOf(table)}");
            list[i] = (table, row);
            return true;
        });
        Edited();
        return row;
    }

    /// <summary>Changes the rows with these ids in one write (a link for all listed), each stamped changed today; a row
    /// that <paramref name="change"/> leaves as it is stays untouched. The number changed; 0 writes nothing.</summary>
    public int Change(string table, IEnumerable<long> ids, Func<UserEntry, UserEntry> change)
    {
        Check(table);
        var wanted = ids.ToHashSet();
        var today = _clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        int changed = 0;
        Keep(_files.PathOf(table));
        _files.Rewrite(table, list =>
        {
            for (int i = 0; i < list.Count; i++)
            {
                var (t, row) = list[i];
                if (t != table || !wanted.Contains(Id(row))) continue;
                var updated = change(row);
                if (updated.SameAs(row)) continue;
                list[i] = (table, WithId(updated.With("mdate", today), Id(row)));
                changed++;
            }
            return changed > 0;
        });
        if (changed > 0) Edited();
        return changed;
    }

    /// <summary>Removes the rows with these ids in one write (the .bak then holds them all); the number removed.</summary>
    public int Delete(string table, IEnumerable<long> ids)
    {
        Check(table);
        var gone = ids.ToHashSet();
        int removed = 0;
        Keep(_files.PathOf(table));
        _files.Rewrite(table, list =>
        {
            removed = list.RemoveAll(e => e.Table == table && gone.Contains(Id(e.Entry)));
            return removed > 0;
        });
        if (removed > 0) Edited();
        return removed;
    }

    static long Id(UserEntry e) => long.TryParse(e.Get("id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0;

    /// <summary>The entry as a row: id first, then its fields without id, geloescht and the user file's mode
    /// ("userfile" rows are left out of Gordon's lists). A field listed twice keeps only its first, as
    /// UserEntry.Get reads it.</summary>
    static UserEntry WithId(UserEntry e, long id) => UserEntry.FromRaw(
        e.Fields.Where(f => !f.Name.Equals("id", StringComparison.OrdinalIgnoreCase)
                            && !f.Name.Equals("geloescht", StringComparison.OrdinalIgnoreCase))
            .DistinctBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(f => f.Name.Equals("mode", StringComparison.OrdinalIgnoreCase)
                         && Uri.UnescapeDataString(f.Raw) is "userfile" or "hidden" ? (f.Name, "") : f)
            .Prepend(("id", id.ToString(CultureInfo.InvariantCulture))),
        e.Children);

    /// <summary>A propellant's nested pictures (Picture, Detail picture) written to pictures/&lt;uuid&gt;.jpg with a row in
    /// image.xml, as SavePlainFiles keeps GRT's; the entry keeps only their uuids.</summary>
    UserEntry PicturesOut(UserEntry e)
    {
        foreach (var tag in new[] { PropellantPhoto.Picture, PropellantPhoto.Detail })
        {
            if (e.Child(tag) is not { } own) continue;
            var jpeg = PropellantPhoto.Decode(own.Get("data"));
            var uuid = e.Get(PropellantPhoto.UuidVar(tag)).Trim();
            if (jpeg != null)
            {
                if (!SafeName(uuid)) e = e.With(PropellantPhoto.UuidVar(tag), uuid = Guid.NewGuid().ToString("N"));
                AddImage(uuid, own, jpeg);
            }
            e = e.WithChild(tag, null);
        }
        return e;
    }

    void AddImage(string uuid, UserEntry picture, byte[] jpeg)
    {
        var pictures = Path.Combine(Folder, "pictures");
        Directory.CreateDirectory(pictures);
        Keep(Path.Combine(pictures, uuid + ".jpg"));
        AtomicFile.WriteAllBytes(Path.Combine(pictures, uuid + ".jpg"), jpeg);
        var file = Path.Combine(Folder, "image.xml");
        Keep(file);
        var rows = File.Exists(file) ? UserDbFile.Read(file).ToList() : [];
        rows.RemoveAll(r => r.Entry.Get("uuid") == uuid);
        var id = rows.Select(r => Id(r.Entry)).DefaultIfEmpty(0).Max() + 1;
        var row = UserEntry.FromRaw(picture.Fields
            .Where(f => f.Name is not ("id" or "uuid" or "data" or "geloescht"))
            .Prepend(("uuid", Uri.EscapeDataString(uuid)))
            .Prepend(("id", id.ToString(CultureInfo.InvariantCulture))));
        rows.Add(("image", row));
        if (File.Exists(file)) AtomicFile.WriteAllBytes(file + ".bak", File.ReadAllBytes(file));
        AtomicFile.WriteAllBytes(file, UserDbFile.Encode(UserDbFile.Write(rows)));
    }

    static bool SafeName(string uuid) =>
        uuid.Length is > 0 and <= 100 && uuid.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    void Edited() => MarkEdited(Folder, _clock());

    /// <summary>Writes <see cref="EditedMarker"/> into <paramref name="folder"/> (an error is ignored).</summary>
    public static void MarkEdited(string folder, DateTime now)
    {
        try { File.WriteAllText(Path.Combine(folder, EditedMarker), now.ToString("O", CultureInfo.InvariantCulture)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static string Check(string table) =>
        Tables.Contains(table) ? table : throw new ArgumentException($"no Gordon's side table '{table}'", nameof(table));
}
