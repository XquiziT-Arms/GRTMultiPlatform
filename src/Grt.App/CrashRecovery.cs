// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Core;

namespace Grt.App;

/// <summary>When the app crashes, each changed load is written to a recovery copy: "&lt;name&gt;.recovered.grtload"
/// (or "&lt;name&gt; 2.recovered.grtload" when taken) next to its file, or in the session's Recovered folder for a load never saved (or whose folder can't be written).
/// An existing file is never overwritten. The copies are listed in a notice the next start shows once.
/// GMP Web writes its recovery copies with <see cref="Write"/> and reads the notice with <see cref="TakeNotice"/>.</summary>
public static class CrashRecovery
{
    const string Suffix = ".recovered", Notice = "recovered.txt";
    /// <summary>The folder for the copies of loads never saved, beside the session (GMP Web: in its loads folder).</summary>
    public const string FolderName = "Recovered";
    static int _installed;

    internal static string DefaultFolder() => Path.Combine(Path.GetDirectoryName(LastOpen.DefaultFile())!, FolderName);

    /// <summary>Writes the recovery copies when the process dies of an unhandled exception (once per process).
    /// Unobserved task exceptions are marked observed so they never end the app.</summary>
    internal static void Install(Func<IEnumerable<LoadDocument>> docs, string folder)
    {
        if (Interlocked.Exchange(ref _installed, 1) == 1) return;
        AppDomain.CurrentDomain.UnhandledException += (_, _) =>
        {
            // off this thread with a time limit: a load locked by the crashed thread must not hang the exit
            try { Task.Run(() => Save(docs(), folder)).Wait(TimeSpan.FromSeconds(10)); }
            catch { }   // the process is ending: a failed or timed-out save has no one left to tell
        };
        TaskScheduler.UnobservedTaskException += (_, e) => e.SetObserved();
    }

    /// <summary>Writes every changed load's copy and adds them to the notice. Never throws; returns the copies.</summary>
    public static IReadOnlyList<string> Save(IEnumerable<LoadDocument> docs, string folder)
    {
        try
        {
            var all = docs.ToList();
            var copies = new List<Copy>();
            foreach (var doc in all.Where(d => d.Changed))
                try { copies.Add(new Copy(doc.Snapshot(), doc.Path, doc.Caption)); }
                catch { }   // the next load still gets its copy
            return Write(copies, folder, all.Where(d => d.Path != null).Select(d => d.Path!));
        }
        catch { return []; }   // never throws (it runs while the app crashes)
    }

    /// <summary>A changed load's recovery copy: its XML, its file (null for a load never saved) and its caption, the
    /// copy's name in the recovery folder then.</summary>
    public sealed record Copy(XDocument Xml, string? LoadFile, string Caption);

    /// <summary>Writes each copy next to its load's file, else (never saved, or that folder can't be written) in
    /// <paramref name="folder"/>, and adds them to the notice; <paramref name="open"/> are files never written over
    /// besides the ones that exist. Never throws; returns the copies written.</summary>
    public static IReadOnlyList<string> Write(IEnumerable<Copy> copies, string folder, IEnumerable<string> open)
    {
        var written = new List<string>();
        try
        {
            // never written over: any open load's own file
            var taken = new HashSet<string>(open.Select(Full), StringComparer.OrdinalIgnoreCase);
            foreach (var c in copies)
            {
                try
                {
                    if (c.LoadFile is { } path && TryWrite(c.Xml, Path.GetDirectoryName(Full(path))!, Path.GetFileNameWithoutExtension(path), taken) is { } next)
                        written.Add(next);
                    else if (TryWrite(c.Xml, folder, SafeName(c.Caption), taken, create: true) is { } inFolder)
                        written.Add(inFolder);
                }
                catch { }   // the next load still gets its copy
            }
            if (written.Count == 0) return written;
            Directory.CreateDirectory(folder);
            File.AppendAllLines(Path.Combine(folder, Notice), written);
        }
        catch { }   // never throws (it runs while the app crashes): the copies written so far are returned
        return written;
    }

    /// <summary>The copies listed since the last start that still exist; the notice is removed. Never throws.</summary>
    public static IReadOnlyList<string> TakeNotice(string folder)
    {
        try
        {
            var file = Path.Combine(folder, Notice);
            if (!File.Exists(file)) return [];
            var lines = File.ReadAllLines(file).Where(l => l.Length > 0 && File.Exists(l)).Distinct().ToList();
            File.Delete(file);
            return lines;
        }
        catch { return []; }
    }

    /// <summary>Runs the start-up; an exception is shown as App_StartFailed instead of ending the app.</summary>
    internal static async Task GuardAsync(Func<Task> body, Func<string, Task> showError)
    {
        try { await body(); }
        catch (Exception e)
        {
            try { await showError(Strings.Format("App_StartFailed", e.Message)); }
            catch { }   // the error dialog itself failed: nothing is left to show it with
        }
    }

    static string? TryWrite(XDocument xml, string dir, string name, HashSet<string> taken, bool create = false)
    {
        try
        {
            if (create) Directory.CreateDirectory(dir);
            if (!Directory.Exists(dir)) return null;
            for (var i = 1; i < 1000; i++)
            {
                var target = Full(Path.Combine(dir, name + (i > 1 ? " " + i : "") + Suffix + ".grtload"));
                if (taken.Contains(target) || File.Exists(target)) continue;
                GrtLoadFile.Write(xml, target);
                taken.Add(target);
                return target;
            }
        }
        catch { }   // a failure means "not written here" (null): the caller tries the Recovered folder or the next load
        return null;
    }

    static string Full(string path) => Path.GetFullPath(path);

    static string SafeName(string caption)
    {
        var bad = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var name = new string(caption.Select(c => bad.Contains(c) || char.IsControl(c) ? '-' : c).ToArray()).Trim();
        return name.Length == 0 || name.All(c => c == '.') ? LoadDocument.NoName : name;
    }
}
