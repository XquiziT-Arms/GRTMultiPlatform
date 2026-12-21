// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core;

/// <summary>GRT's messages: Invalid "Invalid input value.", Impossible "Seems physically impossible.", Missing
/// "Missing input value.", Deviation "Deviation appears too large. (Chamber / Cartridge)".</summary>
public enum CaliberProblem { Invalid, Impossible, Missing, Deviation }

/// <summary>A marked row: its column, the problem and GRT's bracketed operands, e.g. "(L2 > L3)" (may be empty).</summary>
public sealed record CaliberIssue(string Column, CaliberProblem Problem, string Detail);

/// <summary>The Cartridge Designer's value checks (GRT's mCheckValue). Nothing here
/// blocks a save. Values are in GRT's units (mm, °); a zero or empty number is "not given" and skips the
/// order, geometry and range checks. The pair list is ours (see Pairs); the rest follows GRT's code.</summary>
public static class CaliberCheck
{
    const double Eps = 1e-9;   // stored decimals vs binary doubles: 9.48 − 9.08 is 0.4000000000000004

    static readonly string[] Lengths = ["L0", "L1", "L2", "L3", "L4", "L5", "L6"];
    static readonly string[] ChamberLengths = ["c_L0", "c_L1", "c_L2", "c_L3"];

    /// <summary>GRT's "Seems physically impossible." checks, row by row: Row is marked when Low &lt; High (Row is one of
    /// the two). Like GRT, the row itself must be &gt; 0 and so must the other one, except where OtherMayBeZero: GRT
    /// does not check P1 on the P2 row, so a P2 without P1 is marked. A row stops at its first failed check. The
    /// chamber H1 row carries GRT's "H2" operands.</summary>
    static readonly (string Row, string Low, string High, bool OtherMayBeZero, string Detail)[] Impossible =
    [
        ("P1", "P1", "P2", false, ""),
        ("P2", "P2", "H1", false, ""), ("P2", "P1", "P2", true, ""),
        ("c_P1", "c_P1", "c_P2", false, ""),
        ("c_P2", "c_P2", "c_H1", false, "(P2 < H1)"), ("c_P2", "c_P1", "c_P2", true, ""),
        ("c_H1", "c_H1", "c_H2", false, "(H1 < H2)"), ("c_H1", "c_P2", "c_H1", false, "(H2 > P2)"),
        ("c_H1", "c_P1", "c_H1", false, "(H2 > P1)"), ("c_H1", "c_R1", "c_H1", false, "(H2 > R1)"),
        ("c_H2", "c_H1", "c_H2", false, "(H2 > H1)"), ("c_H2", "c_P2", "c_H2", false, "(H2 > P2)"),
        ("c_H2", "c_P1", "c_H2", false, "(H2 > P1)"), ("c_H2", "c_R1", "c_H2", false, "(H2 > R1)"),
    ];

    static readonly string[] Angles = ["c_alpha", "c_alpha1"];   // GRT: over 180° is invalid; no other angle is checked

    /// <summary>Cartridge columns and their chamber counterparts. Not paired: L0 (unused), R and δ (the chamber's R
    /// and δ measure other things; GRT's own 8 x 70 Gordon leaves them empty unmarked), r2 (Gordon's differ by 0.5).</summary>
    public static IReadOnlyList<(string Cartridge, string Chamber)> Pairs { get; } =
    [
        ("L1", "c_L1"), ("L2", "c_L2"), ("L3", "c_L3"), ("R1", "c_R1"), ("R3", "c_R3"), ("E", "c_E"), ("P0", "c_P0"),
        ("P1", "c_P1"), ("P2", "c_P2"), ("alpha", "c_alpha"), ("S", "c_S"), ("H1", "c_H1"), ("H2", "c_H2"), ("G1", "c_G1"),
    ];

    /// <summary>Every issue in list order of the checks; a row can have several.</summary>
    public static IReadOnlyList<CaliberIssue> Check(Func<string, string> get)
    {
        var issues = new List<CaliberIssue>();
        var numbers = new Dictionary<string, double>(StringComparer.Ordinal);
        var negative = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in CaliberFields.All)
        {
            if (f.Kind is CaliberValueKind.Text or CaliberValueKind.Date) continue;
            var text = get(f.Column).Trim();
            if (text.Length == 0) { numbers[f.Column] = 0; continue; }
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v < 0)
            {
                if (v < 0) negative.Add(f.Column);
                issues.Add(new(f.Column, CaliberProblem.Invalid, ""));
                v = 0;
            }
            numbers[f.Column] = v;
        }
        double N(string c) => numbers.GetValueOrDefault(c);
        void Both(string a, string b, CaliberProblem p, string detail)
        {
            issues.Add(new(a, p, detail));
            issues.Add(new(b, p, detail));
        }

        foreach (var list in new[] { Lengths, ChamberLengths })
            for (int i = 0; i < list.Length; i++)
                for (int j = i + 1; j < list.Length; j++)
                    if (N(list[i]) > 0 && N(list[j]) > 0 && N(list[i]) > N(list[j]) + Eps)
                        Both(list[i], list[j], CaliberProblem.Invalid, $"({Bare(list[i])} > {Bare(list[j])})");

        var marked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (row, low, high, otherMayBeZero, detail) in Impossible)
        {
            var other = row == low ? high : low;
            if (marked.Contains(row) || N(row) <= 0 || (!otherMayBeZero && N(other) <= 0)) continue;
            if (N(low) < N(high) - Eps && marked.Add(row)) issues.Add(new(row, CaliberProblem.Impossible, detail));
        }

        foreach (var a in Angles)
            if (N(a) > 180 + Eps) issues.Add(new(a, CaliberProblem.Invalid, ""));

        foreach (var (k, c) in Pairs)
        {
            double a = N(k), b = N(c);
            if (negative.Contains(k) || negative.Contains(c))   // GRT: a negative counterpart marks the row too
            {
                foreach (var r in new[] { k, c }) if (!negative.Contains(r)) issues.Add(new(r, CaliberProblem.Invalid, ""));
                continue;
            }
            if (a == 0 && b > 0) issues.Add(new(k, CaliberProblem.Missing, ""));
            else if (b == 0 && a > 0) issues.Add(new(c, CaliberProblem.Missing, ""));
            else if (a > 0 && Math.Abs(a - b) > Math.Clamp(0.03 * a, 0.4, 1.0) + Eps)
                Both(k, c, CaliberProblem.Deviation, "");
        }
        return issues;
    }

    /// <summary>The first issue of each marked row.</summary>
    public static IReadOnlyDictionary<string, CaliberIssue> ByColumn(IEnumerable<CaliberIssue> issues)
    {
        var map = new Dictionary<string, CaliberIssue>(StringComparer.Ordinal);
        foreach (var i in issues) map.TryAdd(i.Column, i);
        return map;
    }

    static string Bare(string column) => column.StartsWith("c_", StringComparison.Ordinal) ? column[2..] : column;
}
