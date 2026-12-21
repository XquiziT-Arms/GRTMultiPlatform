// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Engine;

/// <summary>InnerBallistikOBTResult: a node's barrel time (ms), its number (N.5 = half node) and deviation ratio
/// 1 − BLT/time.</summary>
public sealed record ObtNode(double Number, double Time, double Deviation)
{
    public bool IsHalf => Number != Math.Truncate(Number);

    /// <summary>NodeString: "#" + whole node, plus " ½" on half nodes (#4 ½).</summary>
    public string Name => "#" + ((int)Number).ToString(CultureInfo.InvariantCulture) + (IsHalf ? " ½" : "");
}

/// <summary>InnerBallistikOBT (compute_OBT): Christopher Long's barrel time of every node for a
/// barrel, compared with the bullet lead time.</summary>
public static class Obt
{
    /// <summary>OBT.Compute: nodes −6 … 25 (halves too when <paramref name="halfNodes"/>); none unless the lead time
    /// (ms) and barrel length (m) are above 0.</summary>
    public static IReadOnlyList<ObtNode> Nodes(double barrelLength, double bulletLeadTime, bool halfNodes)
    {
        var nodes = new List<ObtNode>();
        if (!(bulletLeadTime > 0 && barrelLength > 0)) return nodes;
        double L = barrelLength / 0.0254;
        double step = halfNodes ? 0.5 : 1;
        for (double N = -6; N <= 25; N += step)
        {
            int n = (int)N; // CInt on half nodes truncates (4.5 -> 4)
            bool odd = (n & 1) != 0;
            double A = odd ? 0.00442642857 : 0.00440803571;
            double B = odd ? 0.0284942857 : 0.0268380952;
            double C = odd ? -0.00318785714 : -0.002401881;
            double D = odd ? 0.0291180952 : 0.0439015873;
            double t = D + N * C + L * (B + N * A);
            nodes.Add(new ObtNode(N, t, 1 - bulletLeadTime / t));
        }
        return nodes;
    }

    /// <summary>The node with the smallest |deviation| (strict &lt;, first wins, start value 1); null when none is
    /// below 1.</summary>
    public static ObtNode? Nearest(IReadOnlyList<ObtNode> nodes)
    {
        ObtNode? best = null;
        double min = 1;
        foreach (var node in nodes)
        {
            if (Math.Abs(node.Deviation) < min)
            {
                min = Math.Abs(node.Deviation);
                best = node;
            }
        }
        return best;
    }
}
