// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;
using Grt.Engine;

namespace Grt.App.Tests;

/// <summary>Repo paths: the sample loads in validation/loads.</summary>
public static class Samples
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

    public const string Ladder = "006 Brux-01 284 Shehane 180 H4831sc-Lapua 8.5T";

    public static string Load(string name) => Path.Combine(Root, "validation", "loads", name + ".grtload");

    /// <summary>A copy of the load at <paramref name="path"/> in <paramref name="dir"/> whose powder name has " (test)"
    /// added, so BNP1 mode seeds it from GRT instead of finding it in Kolbe's book (Bnp1Book).</summary>
    public static string NotInBook(string path, string dir)
    {
        var doc = new LoadDocument(GrtLoadFile.Open(path).Xml);
        doc.Set("propellant", "pname", PowderModel.From(doc.Xml).Key.Name + " (test)");
        var copy = Path.Combine(dir, Path.GetFileName(path));
        GrtLoadFile.Save(doc, copy);
        return copy;
    }

    /// <summary>The first sample load (alphabetical) whose ladder is off, a plain load used by most tests.</summary>
    public static string First => Directory.GetFiles(Path.Combine(Root, "validation", "loads"), "*.grtload")
        .Order(StringComparer.Ordinal)
        .First(f => LadderDriver.Compute(System.Xml.Linq.XDocument.Load(f), new Settings()).Steps.Count == 0);
}
