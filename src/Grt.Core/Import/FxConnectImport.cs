// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;

namespace Grt.Core.Import;

/// <summary>FX Connect CSV from the FX Chronograph Pro. Ours: GRT has no FX reader. The first line
/// is a header naming its columns (date,time,string_id,string,gun,ammo,shot,fps,mps,…,weight_gr,excluded,exclude_reason,
/// tag,simulated,manual,notes); columns are found by name, so order and extra columns do not matter. Split on ',' unless
/// the header splits on ';' (which also takes a ',' decimal). One group per string_id in file order, named after the ammo;
/// when two groups share an ammo the string is added; with no ammo the string, else the file without its extension.
/// Velocity is mps, else fps converted. A row with no velocity is skipped. excluded=yes keeps the shot but leaves it out
/// of the summary. Shot note = time, tag, "excluded: reason", simulated, manual, notes; group note = file, gun, string
/// and weight.</summary>
public static class FxConnectImport
{
    const string Source = "FX Chronograph";

    /// <summary>The first non-empty line is an FX Connect header: string_id and shot, with fps or mps.</summary>
    public static bool Detect(string text) => Header(ImportText.Lines(text.Replace("﻿", "")).FirstOrDefault(), out _) is not null;

    public static ImportResult Read(string text, string fileName)
    {
        var lines = ImportText.Lines(text.Replace("﻿", "")).ToList();
        if (lines.Count == 0 || Header(lines[0], out var sep) is not { } col) return new([]);

        var groups = new List<(string Id, List<List<string>> Rows)>();
        foreach (var line in lines.Skip(1))
        {
            var f = ImportText.Fields(line, sep);
            if (Velocity(f, col, sep) is null) continue;
            var id = Get(f, col, "string_id");
            var g = groups.FindIndex(x => x.Id == id);
            if (g < 0) groups.Add((id, [f]));
            else groups[g].Rows.Add(f);
        }

        string Ammo(List<List<string>> rows) => Get(rows[0], col, "ammo");
        var charges = new List<XElement>();
        foreach (var (_, rows) in groups)
        {
            var first = rows[0];
            var ammo = Ammo(rows);
            var str = Get(first, col, "string");
            var shared = ammo.Length > 0 && groups.Count(x => Ammo(x.Rows) == ammo) > 1;
            var name = ammo.Length == 0 ? (str.Length > 0 ? str : Path.GetFileNameWithoutExtension(fileName))
                : shared && str.Length > 0 ? $"{ammo} {str}" : ammo;
            var weight = Get(first, col, "weight_gr");
            var note = string.Join(" – ", new[] { $"{Source} \"{fileName}\"", Get(first, col, "gun"), str,
                weight.Length > 0 ? weight + " gr" : "" }.Where(s => s.Length > 0));
            var charge = MeasurementEdit.NewCharge(name, Source, note);
            var count = 0;
            foreach (var f in rows)
            {
                count++;
                var shot = MeasurementEdit.NewShot(
                    $"Shot #{(ImportText.TryInt(Get(f, col, "shot"), out var n) ? n : count)}", Velocity(f, col, sep)!.Value, ShotNote(f, col));
                if (Yes(Get(f, col, "excluded"))) shot.SetAttributeValue("excludefromsummary", "true");
                charge.Add(shot);
            }
            charges.Add(charge);
        }
        return new(charges);
    }

    // Column name → index, or null when the line is not an FX header. ';' when that split names the columns, else ','.
    static Dictionary<string, int>? Header(string? line, out char sep)
    {
        sep = ',';
        if (line is null) return null;
        foreach (var s in new[] { ';', ',' })
        {
            var cols = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var fields = ImportText.Fields(line, s);
            for (var i = 0; i < fields.Count; i++) cols.TryAdd(fields[i], i);
            if (cols.ContainsKey("string_id") && cols.ContainsKey("shot") && (cols.ContainsKey("mps") || cols.ContainsKey("fps")))
            {
                sep = s;
                return cols;
            }
        }
        return null;
    }

    static string Get(List<string> f, Dictionary<string, int> col, string name) =>
        col.TryGetValue(name, out var i) && i < f.Count ? f[i] : "";

    static double? Velocity(List<string> f, Dictionary<string, int> col, char sep) =>
        ImportText.TryNumber(Get(f, col, "mps"), sep, out var ms) && ms > 0 ? ms
        : ImportText.TryNumber(Get(f, col, "fps"), sep, out var fps) && fps > 0 ? fps * ImportText.FtToM
        : null;

    static bool Yes(string s) => ImportText.Is(s, "yes") || ImportText.Is(s, "true") || s == "1";

    static string ShotNote(List<string> f, Dictionary<string, int> col)
    {
        var reason = Get(f, col, "exclude_reason");
        return string.Join(", ", new[]
        {
            Get(f, col, "time"),
            Get(f, col, "tag"),
            Yes(Get(f, col, "excluded")) ? (reason.Length > 0 ? $"excluded: {reason}" : "excluded") : "",
            Yes(Get(f, col, "simulated")) ? "simulated" : "",
            Yes(Get(f, col, "manual")) ? "manual" : "",
            Get(f, col, "notes"),
        }.Where(s => s.Length > 0));
    }
}
