// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Reflection;
using System.Xml.Linq;

namespace Grt.Core.Tests;

/// <summary>Paths to the repo's sample loads and small comparison helpers.</summary>
public static class Repo
{
    public static string Root
    {
        get
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Grt.sln"))) d = d.Parent;
            return d?.FullName ?? throw new DirectoryNotFoundException("Grt.sln");
        }
    }

    public static string LoadsDir => Path.Combine(Root, "validation", "loads");

    public static IEnumerable<string> SampleLoads() =>
        Directory.GetFiles(LoadsDir, "*.grtload").Order(StringComparer.Ordinal);

    public static IEnumerable<object[]> SampleLoadData() =>
        SampleLoads().Select(p => new object[] { Path.GetFileName(p) });

    /// <summary>The one sample load whose file name starts with <paramref name="prefix"/>.</summary>
    public static string Load(string prefix) =>
        SampleLoads().Single(p => Path.GetFileName(p).StartsWith(prefix, StringComparison.Ordinal));

    /// <summary>A copy of <paramref name="load"/> whose powder is <paramref name="maker"/> <paramref name="name"/>
    /// (the propellant's own values are kept).</summary>
    public static XDocument WithPowder(XDocument load, string maker, string name)
    {
        var copy = new XDocument(load);
        var prop = copy.Descendants("propellant").First();
        prop.Elements("input").First(e => (string?)e.Attribute("name") == "mname").SetAttributeValue("value", Uri.EscapeDataString(maker));
        prop.Elements("input").First(e => (string?)e.Attribute("name") == "pname").SetAttributeValue("value", Uri.EscapeDataString(name));
        return copy;
    }

    /// <summary>A copy of <paramref name="load"/> whose powder is not in Kolbe's book list, so BNP1 mode seeds it from GRT.</summary>
    public static XDocument NotInBook(XDocument load)
    {
        var key = Grt.Core.PowderModel.From(load).Key;
        return WithPowder(load, key.Maker, key.Name + " (test)");
    }

    /// <summary>Names of public instance fields whose values differ (doubles compared bitwise; lists such as
    /// Work.Leakage item by item, their objects field by field).</summary>
    public static IEnumerable<string> FieldDiffs(object a, object b) =>
        a.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Where(f => !Same(f.GetValue(a), f.GetValue(b)))
            .Select(f => $"{a.GetType().Name}.{f.Name}: {f.GetValue(a)} vs {f.GetValue(b)}");

    static bool Same(object? x, object? y)
    {
        if (x is System.Collections.IList a && y is System.Collections.IList b)
            return a.Count == b.Count && Enumerable.Range(0, a.Count).All(i => Same(a[i], b[i]));
        if (x is null || y is null || x is string || x.GetType().IsValueType) return Equals(x, y);
        return x.GetType() == y.GetType() && !FieldDiffs(x, y).Any();
    }
}
