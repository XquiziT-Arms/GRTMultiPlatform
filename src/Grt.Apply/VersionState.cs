// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Apply;

/// <summary>Client-side current data version, stored in a sidecar file next to the DB.</summary>
public sealed class VersionState
{
    private readonly string _path;
    public VersionState(string dbPath) => _path = dbPath + ".version";

    /// <summary>Path to the sidecar version file.</summary>
    public string Path => _path;

    /// <summary>The stored version; 0 when there is no file yet (a fresh DB).</summary>
    /// <exception cref="InvalidDataException">The file exists but does not hold a version number.</exception>
    public int Read()
    {
        if (!File.Exists(_path)) return 0;
        string text = File.ReadAllText(_path).Trim();
        if (int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v))
            return v;
        throw new InvalidDataException($"The version file {_path} is unreadable.");
    }

    /// <summary>Atomic write: never leaves a half-written/empty version file after a crash. The temp name is unique,
    /// so two writers never write into one temp file.</summary>
    public void Write(int version)
    {
        string tmp = _path + $".tmp-{Guid.NewGuid().ToString("N")[..6]}";
        try
        {
            // Flushed to disk before the rename, so a power cut cannot leave a renamed but empty version file.
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(System.Text.Encoding.ASCII.GetBytes(version.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmp, _path, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best effort */ }
        }
    }
}
