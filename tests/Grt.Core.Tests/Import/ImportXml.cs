// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Xunit;

namespace Grt.Core.Tests.Import;

/// <summary>Reads imported elements back as GRT stores them: escaped text, invariant numbers.</summary>
static class ImportXml
{
    public static string Attr(XElement e, string name) => Uri.UnescapeDataString((string?)e.Attribute(name) ?? "");
    public static double Num(XElement e, string name) => double.Parse((string)e.Attribute(name)!, CultureInfo.InvariantCulture);
    public static List<XElement> Shots(XElement charge) => charge.Elements("shot").ToList();
    public static double[] Velocities(XElement charge) => Shots(charge).Select(s => Num(s, "velocity")).ToArray();

    public static void Near(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++) Assert.Equal(expected[i], actual[i], 9);
    }
}
