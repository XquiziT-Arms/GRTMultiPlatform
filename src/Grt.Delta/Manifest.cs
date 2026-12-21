// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Delta;

public sealed class Manifest
{
    public int PackageFormatVersion { get; set; } = 1;
    /// <summary>Data version this delta builds upon. 0 = a DB never updated; null = a package from before the first
    /// publish was labeled 0 (or a full baseline from grtupd), applied to version 0 only.</summary>
    public int? FromVersion { get; set; }
    /// <summary><see cref="BaseFingerprint"/> of the DB this delta was computed from, set for the first package
    /// (FromVersion 0): an Updater refuses it on a DB with other data. Optional: an Updater that doesn't know it
    /// ignores it, and packages without it are applied as before.</summary>
    public string? BaseSha256 { get; set; }
    public int ToVersion { get; set; }
    /// <summary>GRT DB schema version this delta targets.</summary>
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset CreatedUtc { get; set; }
    public required string PayloadSha256 { get; set; }
    public Dictionary<string, TableCounts> Tables { get; set; } = new();

    /// <summary>Throws unless the versions are an order an Updater can accept: ToVersion at least 1 and, for a delta,
    /// a FromVersion of 0 or more that is below ToVersion.</summary>
    public static void CheckVersions(int? fromVersion, int toVersion)
    {
        if (toVersion < 1) throw new ArgumentException($"to-version must be 1 or more, not {toVersion}.");
        if (fromVersion is int f && (f < 0 || toVersion <= f))
            throw new ArgumentException($"to-version {toVersion} must be greater than from-version {f}.");
    }

    public sealed class TableCounts { public int Upserts { get; set; } public int SoftDeletes { get; set; } }
}
