// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;

namespace Grt.Core;

/// <summary>Saves that never damage the file already on disk: the content goes to a temp file in the same folder,
/// which is then renamed over the target. If anything fails the target is untouched and the temp file is removed;
/// the failure is thrown as is. A symlink stays one (its target gets the content), and an existing file keeps its
/// Unix permissions.</summary>
public static class AtomicFile
{
    public static void Write(string path, Action<Stream> write)
    {
        var full = Path.GetFullPath(path);
        var existing = File.Exists(full);
        if (existing) full = new FileInfo(full).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? full;
        var tmp = Path.Combine(Path.GetDirectoryName(full)!, $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write))
            {
                write(fs);
                fs.Flush(flushToDisk: true);
            }
            if (existing && !OperatingSystem.IsWindows())
                try { File.SetUnixFileMode(tmp, File.GetUnixFileMode(full)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            File.Move(tmp, full, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    public static void WriteAllBytes(string path, byte[] bytes) => Write(path, s => s.Write(bytes));

    /// <summary>Like File.WriteAllText: the encoding's preamble (BOM), if any, then the text.</summary>
    public static void WriteAllText(string path, string text, Encoding encoding) => Write(path, s =>
    {
        s.Write(encoding.GetPreamble());
        s.Write(encoding.GetBytes(text));
    });
}
