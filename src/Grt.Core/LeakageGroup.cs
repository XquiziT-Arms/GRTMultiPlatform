// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>A load's or gun's &lt;leakagegroup&gt;: read with the engine's reader, written in
/// GRT's layout (six vars per leak, lengths in mm).</summary>
public static class LeakageGroup
{
    public static IReadOnlyList<Leak> Read(XElement group) => GrtLoad.ReadLeakage(group);

    public static XElement Write(IEnumerable<Leak> leaks) =>
        new("leakagegroup", leaks.Select(l => new XElement("leakage",
            Var("type", Num(l.Type), "", "number"),
            Var("name", l.Name, "", "string"),
            Var("descr", l.Descr, "", "string"),
            Var("position", Num(l.Position * 1000), "mm", "decimal"),
            Var("width", Num(l.Width * 1000), "mm", "decimal"),
            Var("height", Num(l.Height * 1000), "mm", "decimal"))));

    static XElement Var(string name, string value, string unit, string type) =>
        new("var", new XAttribute("name", name), new XAttribute("value", value), new XAttribute("unit", unit),
            new XAttribute("type", type), new XAttribute("descr", ""));

    static string Num(double x) => x.ToString("0.###############", CultureInfo.InvariantCulture);
}
