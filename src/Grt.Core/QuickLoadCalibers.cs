// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core;

/// <summary>What a QuickLOAD caliber list (.vol) holds: its calibers as user entries, and how many rows were left out
/// for lacking a case capacity, a case length or a bore.</summary>
public sealed record QuickLoadCaliberList(IReadOnlyList<UserEntry> Calibers, int LeftOut);

/// <summary>Reads a QuickLOAD caliber list (.vol) into caliber entries for the user's own database, for the
/// user's own files only; GMP ships none of QuickLOAD's data. Gordon's has a reader for these files but never calls it,
/// so this is GMP's own: the same file steps, the name as QuickLOAD writes it (its "(N)", "(T)" tags keep one
/// cartridge's cases apart), lengths in inches become millimetres and the maximum pressure in MPa becomes bar; the case
/// capacity stays in grains of water, as the caliber database keeps it. The case drawing columns are left out: they are
/// blank on nearly every row and too few to draw a case.</summary>
public static class QuickLoadCalibers
{
    public const string Extension = ".vol";

    /// <summary>The imported caliber's note ({0}: the file's name, {1}: QuickLOAD's pressure method).</summary>
    public const string Note = "Imported from QuickLOAD {0} ({1})";

    const double InchMm = 25.4;

    public static bool IsCaliberList(string path) =>
        string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase);

    public static QuickLoadCaliberList Read(string path, Func<string, bool>? taken = null) =>
        Parse(QuickLoadBullets.Decode(File.ReadAllBytes(path)), Path.GetFileName(path), taken);

    /// <summary>The file's rows of 17 or more fields; <paramref name="taken"/> says whether a caliber key is already used
    /// elsewhere, so a second row of one name is numbered past it. The same row twice is taken once.</summary>
    public static QuickLoadCaliberList Parse(string text, string fileName, Func<string, bool>? taken = null)
    {
        var calibers = new List<UserEntry>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int leftOut = 0;
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';') continue;
            if (line.Length > 1 && line[0] == '"') line = line[1..];
            if (line.Length > 0 && line[^1] == '"') line = line[..^1];
            var f = line.Split("\",\"").Select(v => v.Trim()).ToList();
            if (f.Count < 17) continue;   // the count line at the top, and anything else that isn't a caliber
            if (Caliber(f, fileName) is not { } entry)
            {
                leftOut++;
                continue;
            }
            if (calibers.Any(c => c.SameAs(entry))) continue;
            var named = entry;
            var name = entry.Get("cipname");
            for (int n = 2; !used.Add(DbEntry.Key("caliber", named)) || (taken?.Invoke(DbEntry.Key("caliber", named)) ?? false); n++)
                named = entry.With("cipname", $"{name} ({n})");
            calibers.Add(named);
        }
        return new QuickLoadCaliberList(calibers, leftOut);
    }

    /// <summary>One row as a caliber entry; null without a name, case capacity, case length or bore.</summary>
    static UserEntry? Caliber(IReadOnlyList<string> f, string fileName)
    {
        var name = Collapse(f[0]);
        double? volume = Positive(f[1]), caseLen = Positive(f[2]), bore = Positive(f[3]);
        if (name.Length == 0 || volume == null || caseLen == null || bore == null) return null;
        var method = Collapse(f[7]);
        var entry = DbEntry.Blank("caliber")
            .With("cipname", name)
            .With("standard", Standard(method))
            .With("V", Show(volume.Value, 2))
            .With("L3", Show(caseLen.Value * InchMm, 3))
            .With("c_Z", Show(bore.Value * InchMm, 3))
            .With("status", QuickLoadBullets.Status)
            .With("descr", string.Format(CultureInfo.InvariantCulture, Note, fileName, method.Length > 0 ? method : "–"));
        if (Positive(f[4]) is { } sebert) entry = entry.With("sebert", Show(sebert, 3));
        if (Positive(f[5]) is { } aeff) entry = entry.With("c_Q", Show(aeff, 2));
        if (Positive(f[6]) is { } pmax) entry = entry.With("Pmax", Show(pmax * 10, 0));
        if (Positive(f[8]) is { } oal) entry = entry.With("L6", Show(oal * InchMm, 3));
        return entry;
    }

    /// <summary>QuickLOAD's method as the caliber's standard: "Piezo CIP" → CIP, "Piezo SAAMI" → SAAMI, else none
    /// (a wildcat, black powder or obsolete case).</summary>
    internal static string Standard(string method) =>
        method.Contains("SAAMI", StringComparison.OrdinalIgnoreCase) ? "SAAMI"
        : method.Contains("CIP", StringComparison.OrdinalIgnoreCase) ? "CIP" : "";

    static double? Positive(string text) => QuickLoadBullets.Number(text) is { } v && v > 0 && double.IsFinite(v) ? v : null;

    static string Collapse(string s) => string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    static string Show(double v, int decimals) =>
        Math.Round(v, decimals).ToString("0." + new string('#', Math.Max(decimals, 1)), CultureInfo.InvariantCulture);
}
