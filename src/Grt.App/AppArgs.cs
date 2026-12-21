// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.App;

/// <summary>Command line: <c>[--db path] [--plugins dir] [--userdb dir] [file.grtload…]</c>. Defaults sit in
/// <see cref="DataDir"/>, where GRT keeps its DB and plugins folder. <c>--userdb</c> overrides the user database folder (UserDb.DefaultFolder).
/// <c>--db</c> takes a GRT database file or a folder of plain database files (Edit database writes one).</summary>
public sealed record AppArgs(string DbPath, string PluginsDir, IReadOnlyList<string> Files, string? UserDbDir = null,
    bool DbGiven = false)
{
    /// <summary>GRT's database file. It is not shipped: the user copies theirs from GRT's folder into <see cref="DataDir"/>.</summary>
    public const string DbFileName = "GordonsReloadingTool.db";

    /// <summary>Where GRT's database is looked for without <c>--db</c>.</summary>
    public static string DefaultDbPath(string baseDir) => Path.Combine(DataDir(baseDir), DbFileName);

    /// <summary>A tester's database that ships with GMP: plain database files in a
    /// Database folder beside the program (inside the .app on macOS, so it goes wherever the app is moved).</summary>
    public static string ShippedDbPath(string baseDir) => Path.Combine(baseDir, Grt.Core.ReloadingDb.PlainFolderName);

    /// <summary>The shipped database folder (<see cref="ShippedDbPath"/>); null when none is looked for.</summary>
    public string? ShippedDbDir { get; init; }

    public static AppArgs Parse(string[] args, string baseDir)
    {
        var dataDir = DataDir(baseDir);
        string db = DefaultDbPath(baseDir), plugins = Path.Combine(dataDir, "plugins");
        string? userDb = null;
        bool dbGiven = false;
        var files = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--db": if (i + 1 < args.Length) { db = args[++i]; dbGiven = true; } break;
                case "--plugins": if (i + 1 < args.Length) plugins = args[++i]; break;
                case "--userdb": if (i + 1 < args.Length) userDb = args[++i]; break;
                default: files.Add(args[i]); break;
            }
        }
        return new(db, plugins, files, userDb, dbGiven) { ShippedDbDir = ShippedDbPath(baseDir) };
    }

    /// <summary>The user database folder: <c>--userdb</c>, else UserDb.DefaultFolder (after UserDb.UsePortable).</summary>
    public string UserFolder => UserDbDir ?? Grt.Core.UserDb.DefaultFolder();

    /// <summary>The one database the app opens: <c>--db</c>; else the plain database files in the user folder's
    /// Database folder when it holds propellant.xml (a tester's copy made with Edit database; an old import was moved
    /// aside by <see cref="MoveOldImport"/>); else the database that ships with the app (<see cref="ShippedDbDir"/>); else <see cref="DbPath"/>
    /// (GRT's database beside the app).</summary>
    public string DatabasePath()
    {
        if (DbGiven) return DbPath;
        var plain = Grt.Core.ReloadingDb.PlainFolder(UserFolder);
        if (Grt.Core.ReloadingDb.HasPlainFiles(plain)) return plain;
        return ShippedDbDir is { } shipped && Grt.Core.ReloadingDb.HasPlainFiles(shipped) ? shipped : DbPath;
    }

    /// <summary>Before the database is opened, an old import in the user folder's Database
    /// folder is moved aside once so a tester's shipped database opens (OldImport.MoveAside; never with <c>--db</c>).
    /// Returns the folder it now is, or null when nothing moved (<see cref="OldImportNotice"/> tells the user).</summary>
    public string? MoveOldImport() => Grt.Core.OldImport.MoveAside(UserFolder, DbGiven ? null : ShippedDbDir);

    /// <summary>The message shown once at start after <see cref="MoveOldImport"/> moved <paramref name="moved"/>
    /// (made after the GUI language is set): it names the folder, which is in the user folder.</summary>
    public static string OldImportNotice(string moved) =>
        Strings.Format("App_OldImportMoved", Path.GetFileName(Path.TrimEndingDirectorySeparator(moved)));

    /// <summary>True when there is no database at all where the app looks: none given with <c>--db</c>, no plain files
    /// and no file beside the app. Only then does Edit database offer to start an empty one (a database that is there
    /// but can't be read is never passed over for an empty one).</summary>
    public bool NoDatabase() => !DbGiven && DatabasePath() == DbPath && !File.Exists(DbPath) && !Directory.Exists(DbPath);

    /// <summary>The options of <paramref name="args"/> with their values, without the files (a restart reopens the
    /// session's files instead).</summary>
    public static List<string> Options(string[] args)
    {
        var options = new List<string>();
        for (int i = 0; i < args.Length; i++)
            if (args[i] is "--db" or "--plugins" or "--userdb" && i + 1 < args.Length)
                options.AddRange([args[i], args[++i]]);
        return options;
    }

    /// <summary>The executable's folder, except inside a macOS bundle (<c>X.app/Contents/MacOS</c>),
    /// where it is the folder holding <c>X.app</c>, so the DB and plugins stay outside the signed bundle.</summary>
    public static string DataDir(string baseDir) => BundleOf(baseDir) is { } app ? Path.GetDirectoryName(app) ?? baseDir : baseDir;

    /// <summary>The macOS bundle (<c>X.app</c>) whose <c>Contents/MacOS</c> is <paramref name="baseDir"/>, or null.</summary>
    public static string? BundleOf(string baseDir)
    {
        var macOS = Path.TrimEndingDirectorySeparator(baseDir);
        var contents = Path.GetDirectoryName(macOS);
        var app = contents == null ? null : Path.GetDirectoryName(contents);
        return Path.GetFileName(macOS) == "MacOS" && Path.GetFileName(contents) == "Contents"
            && app != null && app.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? app : null;
    }

    /// <summary>The message shown once at start when GRT's database is missing or can't be read (otherwise only the
    /// grayed-out pick buttons' tooltips said so). Null when it opened.</summary>
    public static string? DbWarning(Grt.Core.ReloadingDb db) =>
        db.Available ? null : Strings.Format("App_DbUnavailable", db.Reason ?? "");

    /// <summary>macOS runs a quarantined, unmoved .app from a read-only copy under <c>AppTranslocation</c>,
    /// where the DB and plugins beside it can't be seen. Returns how to fix that, or null.</summary>
    public static string? TranslocationWarning(string baseDir) =>
        baseDir.Contains("/AppTranslocation/", StringComparison.Ordinal)
            ? Strings.Format("App_Translocated", "xattr -dr com.apple.quarantine GRTMultiPlatform.app plugins")
            : null;
}
