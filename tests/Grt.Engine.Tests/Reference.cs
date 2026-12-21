// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.Json;

namespace Grt.Engine.Tests;

/// <summary>GRT's own output for one load.</summary>
public sealed record Reference(string Name, string LoadPath, Dictionary<string, string> Summary, List<Dictionary<string, string>> Points)
{
    public static string RepoRoot
    {
        get
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Grt.sln"))) d = d.Parent;
            return d?.FullName ?? throw new DirectoryNotFoundException("Grt.sln");
        }
    }

    public static IEnumerable<Reference> All()
    {
        var root = RepoRoot;
        foreach (var json in Directory.GetFiles(Path.Combine(root, "validation", "ref"), "*.json").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(json);
            var doc = JsonDocument.Parse(File.ReadAllText(json)).RootElement;
            var summary = doc.GetProperty("summary").EnumerateObject()
                .Where(p => p.Value.ValueKind == JsonValueKind.String)
                .ToDictionary(p => p.Name, p => p.Value.GetString()!);
            var points = doc.GetProperty("points").EnumerateArray()
                .Select(e => e.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!)).ToList();
            yield return new Reference(name, Path.Combine(root, "validation", "loads", name + ".grtload"), summary, points);
        }
    }

    /// <summary>Leading number of a GRT value string ("3948.06 bar" → 3948.06).</summary>
    public static double Num(string s) => double.Parse(s.Split(' ')[0], CultureInfo.InvariantCulture);
}
