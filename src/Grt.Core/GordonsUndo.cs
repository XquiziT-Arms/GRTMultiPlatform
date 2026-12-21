// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Grt.Core;

/// <summary>The undo history of Gordon's side, in <c>&lt;Database&gt;/.gmp-undo</c>. Each change (a
/// Step) keeps the files it is about to write as they were (Gordon's table, image.xml, a new picture, the user file a
/// Move takes from); Undo puts the last step's files back and drops it. The history lives in the Database folder, so it
/// survives a restart and goes with the folder. The last <see cref="Kept"/> steps
/// are kept.</summary>
public sealed class GordonsUndo(string databaseFolder)
{
    public const string FolderName = ".gmp-undo";
    public const int Kept = 50;
    const string StepFile = "step.json";

    public string Folder { get; } = Path.Combine(Path.GetFullPath(databaseFolder), FolderName);
    string Database => Path.GetDirectoryName(Folder)!;

    /// <summary>A change that can be undone: what it was (the command and the entries), its table and when.</summary>
    public sealed record Change(string What, string Table, DateTime When);

    sealed record FileState(string Path, bool Had, string? After);
    sealed record Manifest(string What, string Table, DateTime When, List<FileState> Files);

    /// <summary>The change Undo would take back; null when there is none.</summary>
    public Change? Last => LastStep() is { } dir && Read(dir) is { } m ? new Change(m.What, m.Table, m.When) : null;

    /// <summary>Starts keeping the files of a change; call Keep before each file is written, Commit once it is done.
    /// Disposed without Commit (the change failed or wrote nothing), the step is dropped.</summary>
    public Step Begin(string what, string table, DateTime when) => new(this, what, table, when);

    /// <summary>The files of the last change that were changed since (by hand, or the user file by a later edit):
    /// Undo puts them back too, so those later changes are lost. Paths relative to the Database folder.</summary>
    public IReadOnlyList<string> ChangedSince()
    {
        if (LastStep() is not { } dir || Read(dir) is not { } m) return [];
        return m.Files.Where(f => Hash(Full(f.Path)) != f.After).Select(f => f.Path).ToList();
    }

    /// <summary>Puts the last change's files back as they were before it and drops the step; the change undone, or
    /// null when there was none. A file of <paramref name="user"/> goes back through it, so its windows re-read.</summary>
    public Change? Undo(UserDb? user = null)
    {
        if (LastStep() is not { } dir || Read(dir) is not { } m) return null;
        for (int i = 0; i < m.Files.Count; i++)
        {
            var path = Full(m.Files[i].Path);
            var before = m.Files[i].Had ? File.ReadAllBytes(Path.Combine(dir, Copy(i))) : null;
            if (user != null && UserDb.Tables.FirstOrDefault(t => SamePath(user.PathOf(t), path)) is { } table)
                user.Restore(table, before);
            else if (before != null)
                AtomicFile.WriteAllBytes(path, before);
            else if (File.Exists(path))
                File.Delete(path);
        }
        Directory.Delete(dir, recursive: true);
        return new Change(m.What, m.Table, m.When);
    }

    public sealed class Step : IDisposable
    {
        readonly GordonsUndo _undo;
        readonly string _dir;
        readonly long _number;
        readonly Manifest _m;
        bool _done;

        internal Step(GordonsUndo undo, string what, string table, DateTime when)
        {
            _undo = undo;
            _m = new Manifest(what, table, when, []);
            Directory.CreateDirectory(undo.Folder);
            _number = Directory.GetDirectories(undo.Folder).Select(d => Number(d) ?? 0).DefaultIfEmpty(0).Max() + 1;
            _dir = Path.Combine(undo.Folder, _number.ToString("D6", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(_dir);
        }

        /// <summary>Keeps the file as it is now (or that there is none), once per step: call before writing it.</summary>
        public void Keep(string path)
        {
            if (_done) throw new InvalidOperationException("the step is done");
            var rel = Path.GetRelativePath(_undo.Database, Path.GetFullPath(path));
            if (_m.Files.Any(f => f.Path == rel)) return;
            var had = File.Exists(path);
            if (had) File.Copy(path, Path.Combine(_dir, Copy(_m.Files.Count)));
            _m.Files.Add(new FileState(rel, had, null));
        }

        /// <summary>The change is written: records each file as it is now, so Undo can tell a later change; a step
        /// that changed nothing is dropped. Only the last Kept steps stay.</summary>
        public void Commit()
        {
            if (_done) return;
            _done = true;
            var files = _m.Files.Select(f => f with { After = Hash(_undo.Full(f.Path)) }).ToList();
            bool changed = files.Select((f, i) => f.After != (f.Had ? Hash(Path.Combine(_dir, Copy(i))) : null)).Any(c => c);
            if (!changed) { Drop(); return; }
            AtomicFile.WriteAllBytes(Path.Combine(_dir, StepFile), JsonSerializer.SerializeToUtf8Bytes(_m with { Files = files }));
            foreach (var old in _undo.Steps().SkipLast(Kept)) Directory.Delete(old, recursive: true);
            _undo.DropDead(_number);
        }

        public void Dispose()
        {
            if (_done) return;
            _done = true;
            Drop();
        }

        void Drop()
        {
            try { Directory.Delete(_dir, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>How long a step folder without its step.json may sit before it counts as left by a crash.</summary>
    internal static readonly TimeSpan DeadAfter = TimeSpan.FromMinutes(10);

    /// <summary>A step whose app died before Commit or Dispose leaves its folder (copies of the tables it
    /// kept) without step.json, which Steps never lists, so the prune never reached it. Each commit deletes such
    /// folders numbered below its own and untouched for <see cref="DeadAfter"/> (a step lasts one edit, so an older
    /// one can't still be written, even by another instance sharing the folder).</summary>
    void DropDead(long below)
    {
        var cutoff = DateTime.UtcNow - DeadAfter;
        foreach (var dir in Directory.GetDirectories(Folder))
        {
            if (Number(dir) is not { } n || n >= below || File.Exists(Path.Combine(dir, StepFile))) continue;
            try
            {
                if (Directory.GetLastWriteTimeUtc(dir) < cutoff) Directory.Delete(dir, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    static long? Number(string dir) =>
        long.TryParse(Path.GetFileName(dir), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>The finished steps, oldest first (a step without its step.json is still being written, or broken).</summary>
    List<string> Steps() => Directory.Exists(Folder)
        ? Directory.GetDirectories(Folder).Where(d => File.Exists(Path.Combine(d, StepFile)))
            .OrderBy(d => Path.GetFileName(d), StringComparer.Ordinal).ToList()
        : [];

    string? LastStep() => Steps().LastOrDefault();

    static Manifest? Read(string dir)
    {
        try { return JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(Path.Combine(dir, StepFile))); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    string Full(string rel) => Path.GetFullPath(Path.Combine(Database, rel));
    static string Copy(int i) => i.ToString(CultureInfo.InvariantCulture) + ".bin";

    static string? Hash(string path) => File.Exists(path) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) : null;

    static bool SamePath(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
