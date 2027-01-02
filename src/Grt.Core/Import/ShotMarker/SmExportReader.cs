// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core.Import.ShotMarker;

/// <summary>The one entry point for reading a ShotMarker export, whichever way it was saved.
/// It owns no parsing of its own: it just dispatches on the file extension to
/// <see cref="SmTarReader"/> or <see cref="SmCsvReader"/> and surfaces any error through the
/// caller's log rather than throwing.</summary>
public static class SmExportReader
{
    public static IReadOnlyList<SmString> Read(string path, IList<string> log) =>
        Read(Path.GetFileName(path), () => File.OpenRead(path), log);

    /// <summary>A file kept in the load (a gallery file): its name says which reader, its bytes are the export.</summary>
    public static IReadOnlyList<SmString> Read(string name, byte[] data, IList<string> log) =>
        Read(name, () => new MemoryStream(data, writable: false), log);

    static IReadOnlyList<SmString> Read(string name, Func<Stream> open, IList<string> log)
    {
        try
        {
            switch (Path.GetExtension(name).ToLowerInvariant())
            {
                case ".tar":
                    using (Stream fs = open()) return SmTarReader.Read(fs, log);
                case ".csv":
                    using (var sr = new StreamReader(open())) return SmCsvReader.Read(sr, log);
                default:
                    log.Add($"{Path.GetFileName(name)}: not a ShotMarker export (.tar or .csv expected)");
                    return Array.Empty<SmString>();
            }
        }
        catch (Exception ex)
        {
            log.Add($"{Path.GetFileName(name)}: {ex.Message}");
            return Array.Empty<SmString>();
        }
    }
}
